package io.github.waynefrancis.g13companion.locator;

import java.util.*;

/** Bounded current-world cache of observed menu contents, not live inventories. */
final class StorageIndex {
    static final int CAPACITY = 1024;
    record Location(LocatorSearch.Cell first, LocatorSearch.Cell second, String kind, String layout) {
        Location {
            Objects.requireNonNull(first);
            Objects.requireNonNull(kind);
            Objects.requireNonNull(layout);
            if (second != null) {
                if (first.equals(second)) throw new IllegalArgumentException("Duplicate half");
                if (Comparator.comparingInt(LocatorSearch.Cell::x).thenComparingInt(LocatorSearch.Cell::y)
                    .thenComparingInt(LocatorSearch.Cell::z).compare(first, second) > 0) {
                    var temp = first; first = second; second = temp;
                }
            }
        }
        boolean contains(LocatorSearch.Cell cell) {
            return first.equals(cell) || cell.equals(second);
        }
        boolean overlaps(Location other) {
            return first.equals(other.first) || first.equals(other.second) ||
                (second != null && (second.equals(other.first) || second.equals(other.second)));
        }
    }
    record Entry(Location location, Map<String,Long> counts, long observed) {
        long count(String item) { return counts.getOrDefault(item, 0L); }
    }
    /** Sophisticated Core keeps storage then 36 player slots in slots,
     * and upgrade/settings slots in a separate list included in total.
     * received=-1 means revalidation of a previously initialized menu.
     */
    static boolean validSophisticatedLayout(int count, int inventorySlots, int total, int received) {
        return count > 0 && count <= 1024 && inventorySlots == count + 36 &&
            total >= inventorySlots && total <= 4096 && (received == -1 || received == total);
    }
    static boolean validDrawerSlots(int forms, int slots) {
        return forms == 0 ? slots >= 1 && slots <= 5 :
            (forms == 2 || forms == 3) && (slots == forms || slots == forms+1);
    }
    static void addDrawerCount(Map<String,Long> counts, String item, long amount, boolean compacting) {
        if (amount <= 0) return;
        // Ordinary compartments are independent. Compacting slots are
        // alternative representations of one pool, never additive.
        counts.merge(item, amount, compacting ? Math::max : Long::sum);
    }

    record ChunkCell(int x, int z) {}
    static List<ChunkCell> drawerChunks(int centerX, int centerZ, int radius) {
        int reach = (radius+15)/16;
        List<ChunkCell> chunks = new ArrayList<>();
        for (int dx=-reach;dx<=reach;dx++)
            for (int dz=-reach;dz<=reach;dz++)
                chunks.add(new ChunkCell(centerX+dx,centerZ+dz));
        chunks.sort(Comparator.comparingInt(c -> (c.x()-centerX)*(c.x()-centerX)+(c.z()-centerZ)*(c.z()-centerZ)));
        return List.copyOf(chunks);
    }

    private final LinkedHashMap<Location, Entry> entries = new LinkedHashMap<>();

    void observe(Location location, Map<String,Long> counts, long now) {
        // Reopening replaces an old snapshot, including removed items. A
        // changed single/double layout invalidates overlapping old records.
        entries.keySet().removeIf(old -> old.overlaps(location));
        while (entries.size() >= CAPACITY) entries.remove(entries.keySet().iterator().next());
        entries.put(location, new Entry(location, Map.copyOf(counts), now));
    }
    List<Entry> entries() { return List.copyOf(entries.values()); }
    Entry get(Location location) { return entries.get(location); }
    int size() { return entries.size(); }
    void remove(Location location) { entries.remove(location); }
    void clear() { entries.clear(); }
}
