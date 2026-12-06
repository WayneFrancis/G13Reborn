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
        System.out.println("Locator search smoke tests passed.");
    }
}
