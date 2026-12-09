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
