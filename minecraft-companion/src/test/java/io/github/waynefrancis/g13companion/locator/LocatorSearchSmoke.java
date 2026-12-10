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
        var a = new LocatorProjection.Point(-.5, .5, 0, 1);
        var b = new LocatorProjection.Point(.5, -.5, 0, 1);
        check(LocatorProjection.clip(a,b,200,100).equals(new LocatorProjection.Segment(50,25,150,75)),
            "screen mapping and inverted Y");
        var clipped = LocatorProjection.clip(new LocatorProjection.Point(-2,0,0,1),
            new LocatorProjection.Point(2,0,0,1),200,100);
        check(clipped.equals(new LocatorProjection.Segment(0,50,200,50)), "viewport clipping");
        check(LocatorProjection.clip(new LocatorProjection.Point(0,0,0,-1),
            new LocatorProjection.Point(0,0,0,-2),200,100)==null, "behind camera");
        var crossing = LocatorProjection.clip(new LocatorProjection.Point(0,0,-2,1),b,200,100);
        check(crossing!=null && crossing.x1()>=0 && crossing.x1()<=200 && crossing.y1()>=0 &&
            crossing.y1()<=100, "near-plane clipping");
        check(LocatorProjection.clip(new LocatorProjection.Point(Double.NaN,0,0,1),b,200,100)==null,
            "reject invalid coordinate");
        double[][] directions = {{0,-10},{10,-10},{10,0},{10,10},{0,10},{-10,10},{-10,0},{-10,-10}};
        String[] names = {"N","NE","E","SE","S","SW","W","NW"};
        for (int i=0; i<names.length; i++)
            check(LocatorSearch.compass(directions[i][0], directions[i][1]).equals(names[i]), "compass " + names[i]);
        check(LocatorSearch.compass(0,0).equals("Here") &&
            LocatorSearch.compass(.5,-.5).equals("Here"), "suppress close horizontal direction");
        check(LocatorSearch.compass(0,-1).equals("N"), "one block threshold");
        check(LocatorSearch.compass(4,-10).equals("N") &&
            LocatorSearch.compass(5,-10).equals("NE") &&
            LocatorSearch.compass(-4,-10).equals("N") &&
            LocatorSearch.compass(-5,-10).equals("NW"), "octant boundaries");
        var storage = new StorageIndex();
        var left = new LocatorSearch.Cell(1,64,2);
        var right = new LocatorSearch.Cell(2,64,2);
        var doubleChest = new StorageIndex.Location(left,right,"minecraft:chest","double:north");
        check(doubleChest.equals(new StorageIndex.Location(right,left,"minecraft:chest","double:north")),
            "Double chest identity independent of clicked half");
        storage.observe(doubleChest,Map.of("minecraft:stone",128L),100);
        storage.observe(doubleChest,Map.of("minecraft:stone",64L),200);
        check(storage.size()==1 && storage.get(doubleChest).count("minecraft:stone")==64 &&
            storage.get(doubleChest).observed()==200,"Reopen replaces snapshot");
        storage.observe(doubleChest,Map.of(),300);
        check(storage.get(doubleChest).count("minecraft:stone")==0,"Removed item no longer matches");
        var single = new StorageIndex.Location(left,null,"minecraft:chest","chest:north");
        storage.observe(single,Map.of("minecraft:stone",1L),400);
        check(storage.size()==1 && storage.get(doubleChest)==null,"Changed layout invalidates overlapping record");
        storage.clear();
        for (int i=0;i<=StorageIndex.CAPACITY;i++)
            storage.observe(new StorageIndex.Location(new LocatorSearch.Cell(i,64,0),null,"minecraft:barrel","barrel"),
                Map.of(),i);
        check(storage.size()==StorageIndex.CAPACITY &&
            storage.get(new StorageIndex.Location(new LocatorSearch.Cell(0,64,0),null,"minecraft:barrel","barrel"))==null,
            "Storage cache bounded, oldest evicted");
        storage.clear();
        check(storage.size()==0,"World/explicit clear");
        check(doubleChest.contains(left) && doubleChest.contains(right) &&
            !doubleChest.contains(new LocatorSearch.Cell(3,64,2)), "Menu position must match either chest half");
        check(StorageIndex.validSophisticatedLayout(180,216,228,228) &&
            StorageIndex.validSophisticatedLayout(180,216,228,-1), "Variable storage size and separated upgrade slots");
        check(!StorageIndex.validSophisticatedLayout(180,215,228,228) &&
            !StorageIndex.validSophisticatedLayout(180,216,228,216) &&
            !StorageIndex.validSophisticatedLayout(180,216,215,-1) &&
            !StorageIndex.validSophisticatedLayout(1025,1061,1061,1061) &&
            !StorageIndex.validSophisticatedLayout(0,36,36,36), "Reject incomplete or unknown menu layouts");
        var upgraded = new StorageIndex.Location(left,null,"sophisticatedstorage:diamond_chest","sophisticated:chest:north");
        storage.observe(upgraded,Map.of("minecraft:stone",2L*Integer.MAX_VALUE),500);
        check(storage.get(upgraded).count("minecraft:stone")==4294967294L, "Large upgraded-stack totals remain long");
        check(StorageIndex.validDrawerSlots(0,1) && StorageIndex.validDrawerSlots(0,5) &&
            StorageIndex.validDrawerSlots(2,3) && StorageIndex.validDrawerSlots(3,4) &&
            !StorageIndex.validDrawerSlots(3,2) && !StorageIndex.validDrawerSlots(0,6),
            "Bounded drawer and compacting layouts, including void sink");
        var drawerCounts = new java.util.HashMap<String,Long>();
        StorageIndex.addDrawerCount(drawerCounts,"minecraft:iron_ingot",4096,false);
        StorageIndex.addDrawerCount(drawerCounts,"minecraft:iron_ingot",8192,false);
        StorageIndex.addDrawerCount(drawerCounts,"minecraft:diamond",0,false);
        check(drawerCounts.get("minecraft:iron_ingot")==12288L && !drawerCounts.containsKey("minecraft:diamond"),
            "Independent compartments sum; locked empty template ignored");
        drawerCounts.clear();
        StorageIndex.addDrawerCount(drawerCounts,"minecraft:iron_ingot",81,true);
        StorageIndex.addDrawerCount(drawerCounts,"minecraft:iron_block",9,true);
        StorageIndex.addDrawerCount(drawerCounts,"minecraft:iron_ingot",81,true);
        check(drawerCounts.get("minecraft:iron_ingot")==81L && drawerCounts.get("minecraft:iron_block")==9L,
            "Compacting forms independent queries; duplicate equivalent form not added");
        var chunks = StorageIndex.drawerChunks(-2,3,64);
        check(chunks.size()==81 && chunks.getFirst().equals(new StorageIndex.ChunkCell(-2,3)) &&
            new java.util.HashSet<>(chunks).size()==81 &&
            chunks.contains(new StorageIndex.ChunkCell(-6,7)), "Bounded nearest-first loaded chunk candidates");
        System.out.println("Locator search smoke tests passed.");
    }
}
