package io.github.waynefrancis.g13companion.locator;

import java.util.*;

public final class LocatorSearchSmoke {
    private static void check(boolean value, String message) {
        if (!value) throw new AssertionError(message);
    }
    public static void main(String[] args) {
        var center = new LocatorSearch.Cell(-16, 10, 17);
        var cursor = new LocatorSearch.Cursor(center, 2, 10, 12);
        Set<LocatorSearch.Cell> visited = new HashSet<>();
        int total = 0;
        while (!cursor.done()) {
            int used = cursor.advance(3, cell -> {
                check(visited.add(cell), "duplicate cell");
                check(cell.y() >= 10 && cell.y() < 12, "height bound");
                check(LocatorSearch.distanceSquared(cell.x()-center.x(), cell.y()-center.y(),
                    cell.z()-center.z()) <= 4, "sphere bound");
            });
            check(used <= 3, "work budget");
            total += used;
        }
        check(total == 125 && cursor.percent() == 100 && visited.contains(center), "complete cube cursor");
        check(visited.size() == 22, "exact clipped sphere");
        var nearest = new LocatorSearch.Nearest<String>(2);
        nearest.add("far", 80); nearest.add("near", 2); nearest.add("closest", 1); nearest.add("tied", 2);
        check(nearest.seen() == 4 && nearest.values().equals(List.of("closest", "near")), "bounded nearest and stable ties");
        check(!LocatorSearch.expired(100, 100 + LocatorSearch.LIFETIME_NANOS - 1), "not expired early");
        check(LocatorSearch.expired(100, 100 + LocatorSearch.LIFETIME_NANOS), "expiry");
        var full = new LocatorSearch.Cursor(new LocatorSearch.Cell(0, 64, 0), LocatorSearch.RADIUS, -64, 320);
        int ticks = 0;
        while (!full.done()) {
            full.advance(LocatorSearch.BLOCKS_PER_TICK, ignored -> {});
            ticks++;
        }
        check(ticks == 34, "bounded 32-block scan duration");
        var largest = new LocatorSearch.Cursor(new LocatorSearch.Cell(0, 64, 0),
            LocatorSettings.MAX_RADIUS, -64, 320);
        int largeTicks = 0;
        while (!largest.done()) {
            check(largest.advance(LocatorSearch.BLOCKS_PER_TICK, ignored -> {}) <= LocatorSearch.BLOCKS_PER_TICK, "large budget");
            largeTicks++;
        }
        check(largeTicks == 263 && largest.percent() == 100, "64-block bounded scan");
        check(LocatorSettings.DEFAULT.radius() == 32 && LocatorSettings.DEFAULT.seconds() == 60 &&
            !LocatorSettings.DEFAULT.throughWalls(), "safe defaults");
        var configured = LocatorSettings.DEFAULT.nextRadius().nextRadius().nextDuration().toggleWalls();
        check(configured.radius() == 64 && configured.seconds() == 120 && configured.throughWalls(), "settings cycle");
        check(configured.nextRadius().radius() == 16 && configured.nextDuration().nextDuration().seconds() == 30, "wrap");
        check(!LocatorSearch.expired(0, configured.lifetimeNanos()-1, configured.lifetimeNanos()) &&
            LocatorSearch.expired(0, configured.lifetimeNanos(), configured.lifetimeNanos()), "configured expiry");
        try {
            var folder = java.nio.file.Files.createTempDirectory("locator-settings-test");
            var file = folder.resolve("settings.properties");
            try {
                check(LocatorSettings.load(file).equals(LocatorSettings.DEFAULT), "missing defaults");
                configured.save(file);
                check(LocatorSettings.load(file).equals(configured), "persist round trip");
                java.nio.file.Files.writeString(file, "radius=9999\nseconds=0\nthroughWalls=garbage\n");
                check(LocatorSettings.load(file).equals(LocatorSettings.DEFAULT), "invalid settings bounded");
            } finally { java.nio.file.Files.deleteIfExists(file); java.nio.file.Files.deleteIfExists(folder); }
        } catch (java.io.IOException e) { throw new AssertionError(e); }
        System.out.println("Locator search smoke tests passed.");
    }
}
