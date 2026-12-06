package io.github.waynefrancis.g13companion.locator;

import java.util.*;
import java.util.function.Consumer;

/** Pure bounded search primitives; no Minecraft or rendering dependencies. */
public final class LocatorSearch {
    public static final int RADIUS = 32; // default radius, retained for existing smoke tests
    public static final int MAX_MARKERS = 64;
    public static final int BLOCKS_PER_TICK = 8192;
    public static final long LIFETIME_NANOS = 60_000_000_000L;

    private LocatorSearch() {}

    public record Cell(int x, int y, int z) {}
    public static double distanceSquared(double x, double y, double z) {
        return x*x + y*y + z*z;
    }

    /** Absolute eight-point horizontal bearing: +X east, +Z south.
     * Within one horizontal block, suppress unstable compass directions.
     */
    public static String compass(double dx, double dz) {
        if (!Double.isFinite(dx) || !Double.isFinite(dz) || Math.hypot(dx, dz) < 1.0)
            return "Here";
        double degrees = Math.toDegrees(Math.atan2(dx, -dz));
        int sector = Math.floorMod((int)Math.floor((degrees + 22.5) / 45.0), 8);
        return switch (sector) {
            case 0 -> "N";
            case 1 -> "NE";
            case 2 -> "E";
            case 3 -> "SE";
            case 4 -> "S";
            case 5 -> "SW";
            case 6 -> "W";
            default -> "NW";
        };
    }

    public static boolean expired(long started, long now) {
        return expired(started, now, LIFETIME_NANOS);
    }

    public static boolean expired(long started, long now, long lifetimeNanos) {
        return now - started >= lifetimeNanos;
    }

    /** One pass through the enclosing cube; only visits cells in the sphere.
     * Budget counts even rejected cells, and no full-volume allocation is needed.
     */
    public static final class Cursor {
        private final int radius, side, volume;
        private final Cell origin;
        private final int minY, maxY;
        private int next;

        public Cursor(Cell origin, int radius, int minY, int maxYExclusive) {
            if (radius < 1 || radius > LocatorSettings.MAX_RADIUS || minY >= maxYExclusive)
                throw new IllegalArgumentException("Invalid search bounds");
            this.origin = Objects.requireNonNull(origin);
            this.radius = radius;
            this.side = radius * 2 + 1;
            this.volume = side * side * side;
            this.minY = minY;
            this.maxY = maxYExclusive;
        }

        public boolean done() { return next == volume; }
        public int percent() { return next * 100 / volume; }

        public int advance(int budget, Consumer<Cell> visit) {
            if (budget < 1) throw new IllegalArgumentException("Positive budget required");
            int used = 0;
            while (!done() && used < budget) {
                int i = next++;
                used++;
                int x = i % side - radius;
                int z = i / side % side - radius;
                int y = i / (side * side) - radius;
                int worldY = origin.y() + y;
                if (worldY >= minY && worldY < maxY &&
                    distanceSquared(x, y, z) <= radius * radius)
                    visit.accept(new Cell(origin.x() + x, worldY, origin.z() + z));
            }
            return used;
        }
    }

    /** Keep closest N, not first N. Stable order for tied distances. */
    public static final class Nearest<T> {
        private record Entry<T>(T value, double distance, long order) {}
        private final int limit;
        private long seen;
        private final Comparator<Entry<T>> ascending = Comparator
            .comparingDouble((Entry<T> e) -> e.distance()).thenComparingLong(Entry::order);
        private final PriorityQueue<Entry<T>> entries = new PriorityQueue<>(ascending.reversed());

        public Nearest(int limit) {
            if (limit < 1 || limit > MAX_MARKERS) throw new IllegalArgumentException("Invalid marker limit");
            this.limit = limit;
        }

        public void add(T value, double distance) {
            if (!Double.isFinite(distance) || distance < 0) throw new IllegalArgumentException("Invalid distance");
            var entry = new Entry<>(Objects.requireNonNull(value), distance, seen++);
            if (entries.size() < limit) entries.add(entry);
            else if (ascending.compare(entry, entries.element()) < 0) {
                entries.remove();
                entries.add(entry);
            }
        }
        public long seen() { return seen; }
        public List<T> values() { return entries.stream().sorted(ascending).map(Entry::value).toList(); }
    }
}
