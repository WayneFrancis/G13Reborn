package io.github.waynefrancis.g13companion.locator;

import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.screens.inventory.AbstractContainerScreen;
import net.minecraft.client.multiplayer.ClientLevel;
import net.minecraft.client.multiplayer.ClientPacketListener;
import net.minecraft.core.BlockPos;
import net.minecraft.core.registries.BuiltInRegistries;
import net.minecraft.world.inventory.AbstractContainerMenu;
import net.minecraft.world.inventory.ChestMenu;
import net.minecraft.world.inventory.ShulkerBoxMenu;
import net.minecraft.world.level.block.Blocks;
import net.minecraft.world.level.block.ChestBlock;
import net.minecraft.world.level.block.ShulkerBoxBlock;
import net.minecraft.world.level.block.state.properties.ChestType;
import net.minecraft.world.level.chunk.status.ChunkStatus;
import net.neoforged.fml.ModList;
import net.minecraft.world.phys.Vec3;
import java.util.*;

/** Observes ordinary, explicitly opened client menus. Never reads a closed
 * block entity's inventory, requests packets, opens menus or changes items.
 */
public final class ClientStorage {
    private static final StorageIndex INDEX = new StorageIndex();
    // Separate transient drawer observations cannot evict opened-menu history.
    private static final StorageIndex DRAWERS = new StorageIndex();
    private static List<StorageIndex.ChunkCell> drawerChunks = List.of();
    private static int drawerCursor, drawerCenterX, drawerCenterZ, drawerRadius;
    private static boolean drawerLimited;
    private static final int DRAWER_CHUNKS_PER_TICK = 4;
    private static final int MAX_BLOCK_ENTITIES_PER_CHUNK = 4096;
    private static final long OPEN_WINDOW = 3_000_000_000L;
    private static ClientLevel level;
    private static ClientPacketListener connection;
    private record Pending(StorageIndex.Location location, long started) {}
    private record Open(StorageIndex.Location location, AbstractContainerMenu menu) {}
    private static Pending pending;
    private static Open open;

    private ClientStorage() {}

    private static boolean context(Minecraft mc) {
        if (!mc.isSameThread()) return false;
        if (mc.level != level || mc.getConnection() != connection || mc.player == null) {
            INDEX.clear(); endDrawerScan(); pending = null; open = null;
            level = mc.level; connection = mc.getConnection();
        }
        return level != null && connection != null && mc.player != null;
    }

    static BlockPos pos(LocatorSearch.Cell cell) { return new BlockPos(cell.x(), cell.y(), cell.z()); }
    private static LocatorSearch.Cell cell(BlockPos p) { return new LocatorSearch.Cell(p.getX(),p.getY(),p.getZ()); }
    private static boolean loaded(BlockPos p) { return level.hasChunk(p.getX() >> 4, p.getZ() >> 4); }
    private static StorageIndex.Location describe(BlockPos p) {
        if (level == null || !loaded(p)) return null;
        var state = level.getBlockState(p);
        var block = state.getBlock();
        String kind = BuiltInRegistries.BLOCK.getKey(block).toString();
        boolean sophisticated = kind.startsWith("sophisticatedstorage:") && SophisticatedStorageAdapter.chest(block);
        if (block == Blocks.CHEST || block == Blocks.TRAPPED_CHEST || sophisticated) {
            if (!state.hasProperty(ChestBlock.TYPE) || !state.hasProperty(ChestBlock.FACING)) return null;
            String prefix = sophisticated ? "sophisticated:" : "";
            var type = state.getValue(ChestBlock.TYPE);
            var facing = state.getValue(ChestBlock.FACING);
            if (type == ChestType.SINGLE) return new StorageIndex.Location(cell(p), null, kind, prefix+"chest:"+facing);
            BlockPos other = p.relative(ChestBlock.getConnectedDirection(state));
            if (!loaded(other)) return null;
            var mate = level.getBlockState(other);
            if (mate.getBlock() != block || !mate.hasProperty(ChestBlock.TYPE) || !mate.hasProperty(ChestBlock.FACING) ||
                mate.getValue(ChestBlock.FACING) != facing ||
                mate.getValue(ChestBlock.TYPE) == ChestType.SINGLE || mate.getValue(ChestBlock.TYPE) == type ||
                !other.relative(ChestBlock.getConnectedDirection(mate)).equals(p)) return null;
            return new StorageIndex.Location(cell(p),cell(other),kind,prefix+"double:"+facing);
        }
        if (block == Blocks.BARREL) return new StorageIndex.Location(cell(p),null,kind,"barrel");
        if (kind.startsWith("sophisticatedstorage:") && SophisticatedStorageAdapter.barrel(block))
            return new StorageIndex.Location(cell(p),null,kind,"sophisticated:barrel");
        if (kind.startsWith("functionalstorage:")) {
            String layout = FunctionalStorageAdapter.layout(level.getBlockEntity(p));
            if (layout != null) return new StorageIndex.Location(cell(p),null,kind,layout);
        }
        if (block instanceof ShulkerBoxBlock && kind.startsWith("minecraft:"))
            return new StorageIndex.Location(cell(p),null,kind,"shulker");
        return null;
    }

    public static void interactionStarted() {
        if (context(Minecraft.getInstance())) pending = null;
    }

    public static void interacted(BlockPos p) {
        Minecraft mc = Minecraft.getInstance();
        if (!context(mc) || mc.screen != null || mc.player.isSpectator() ||
            mc.player.containerMenu != mc.player.inventoryMenu || mc.player.isSecondaryUseActive()) return;
        var location = describe(p);
        if (location != null && Vec3.atCenterOf(p).distanceToSqr(mc.player.position()) <= 100)
            pending = new Pending(location,System.nanoTime());
    }

    private static int slotCount(StorageIndex.Location loc, AbstractContainerMenu menu, int received) {
        if (loc.layout().startsWith("functional:")) return 0; // drawer settings are not storage menus
        if (SophisticatedStorageAdapter.location(loc))
            return SophisticatedStorageAdapter.storageSlots(loc,menu,received);
        int count = loc.second() == null ? 27 : 54;
        boolean match = loc.layout().equals("shulker") ? menu.getClass() == ShulkerBoxMenu.class :
            menu.getClass() == ChestMenu.class && ((ChestMenu)menu).getRowCount() == count / 9;
        return match && menu.slots.size() == count+36 &&
            (received == -1 || received == menu.slots.size()) ? count : 0;
    }

    private static boolean currentMenu(Minecraft mc, AbstractContainerMenu menu) {
        return mc.player.containerMenu == menu && mc.screen instanceof AbstractContainerScreen<?> screen &&
            screen.getMenu() == menu;
    }

    /** Initial server content synchronization binds a recent matching interaction.
     * Never bind merely because a generic menu happens to be open.
     */
    public static void initialized(AbstractContainerMenu menu, int receivedSlots) {
        Minecraft mc = Minecraft.getInstance();
        if (!context(mc) || !currentMenu(mc,menu)) return;
        if (open != null && open.menu() == menu) {
            snapshot(mc,open); return;
        }
        Pending candidate = pending;
        pending = null; open = null;
        if (candidate == null || System.nanoTime()-candidate.started() >= OPEN_WINDOW ||
            !valid(candidate.location()) || !near(mc,candidate.location())) return;
        int n = slotCount(candidate.location(),menu,receivedSlots);
        if (n == 0) return;
        open = new Open(candidate.location(),menu);
        snapshot(mc,open);
    }

    private static boolean near(Minecraft mc, StorageIndex.Location loc) {
        Vec3 player = mc.player.position();
        return Vec3.atCenterOf(pos(loc.first())).distanceToSqr(player) <= 100 ||
            (loc.second() != null && Vec3.atCenterOf(pos(loc.second())).distanceToSqr(player) <= 100);
    }
    private static void snapshot(Minecraft mc, Open active) {
        if (!valid(active.location()) || !near(mc,active.location())) return;
        int n = slotCount(active.location(),active.menu(),-1);
        if (n == 0) return;
        boolean sophisticated = SophisticatedStorageAdapter.location(active.location());
        Map<String,Long> counts = new HashMap<>();
        for (int i=0;i<n;i++) {
            var slot = active.menu().getSlot(i);
            // Exact known menu layout plus explicit exclusion of local inventory.
            if (slot.container == mc.player.getInventory()) return;
            if (sophisticated) {
                Boolean finite = SophisticatedStorageAdapter.finite(slot);
                if (finite == null) return;
                if (!finite) continue;
            }
            var stack = slot.getItem();
            if (!stack.isEmpty()) counts.merge(BuiltInRegistries.ITEM.getKey(stack.getItem()).toString(),
                (long)stack.getCount(), Long::sum);
        }
        INDEX.observe(active.location(),counts,System.currentTimeMillis());
    }

    public static void closing(AbstractContainerMenu menu) {
        Minecraft mc = Minecraft.getInstance();
        if (!context(mc) || open == null || open.menu() != menu) return;
        if (mc.player.containerMenu == menu) snapshot(mc,open);
        open = null;
    }

    static void tick(Minecraft mc) {
        if (!context(mc)) return;
        if (pending != null && System.nanoTime()-pending.started() >= OPEN_WINDOW) pending = null;
        if (open != null) {
            if (currentMenu(mc,open.menu())) snapshot(mc,open);
            else open = null;
        }
    }

    static void endDrawerScan() {
        DRAWERS.clear(); drawerChunks=List.of(); drawerCursor=0; drawerRadius=0; drawerLimited=false;
    }
    static boolean drawerScanning() { return !drawerChunks.isEmpty() && drawerCursor < drawerChunks.size(); }
    static boolean drawerLimited() { return drawerLimited; }

    static void scanDrawers(Minecraft mc, int radius) {
        if (!ModList.get().isLoaded("functionalstorage") || !context(mc)) return;
        int cx=mc.player.blockPosition().getX()>>4, cz=mc.player.blockPosition().getZ()>>4;
        if (drawerChunks.isEmpty() || drawerCenterX!=cx || drawerCenterZ!=cz || drawerRadius!=radius) {
            drawerChunks=StorageIndex.drawerChunks(cx,cz,radius);
            drawerCenterX=cx; drawerCenterZ=cz; drawerRadius=radius; drawerCursor=0; drawerLimited=false;
        } else if (drawerCursor>=drawerChunks.size()) {
            drawerCursor=0;
        }
        // Work only in already loaded chunks and only during storage search.
        // No world-volume scan and no chunk loads/requests.
        Vec3 player=mc.player.position();
        for (int step=0; step<DRAWER_CHUNKS_PER_TICK && drawerCursor<drawerChunks.size(); step++) {
            var c=drawerChunks.get(drawerCursor++);
            var chunk=level.getChunkSource().getChunk(c.x(),c.z(),ChunkStatus.FULL,false);
            if (chunk==null) continue;
            int checked=0;
            for (var tile:chunk.getBlockEntities().values()) {
                if (++checked>MAX_BLOCK_ENTITIES_PER_CHUNK) { drawerLimited=true; break; }
                BlockPos p=tile.getBlockPos();
                if (Vec3.atCenterOf(p).distanceToSqr(player)>radius*radius) continue;
                String layout=FunctionalStorageAdapter.layout(tile);
                if (layout==null) continue;
                String kind=BuiltInRegistries.BLOCK.getKey(level.getBlockState(p).getBlock()).toString();
                if (!kind.startsWith("functionalstorage:")) continue;
                var l=new StorageIndex.Location(cell(p),null,kind,layout);
                var counts=FunctionalStorageAdapter.counts(tile);
                if (counts==null || counts.isEmpty()) DRAWERS.remove(l);
                else DRAWERS.observe(l,counts,System.currentTimeMillis());
            }
        }
    }

    static boolean valid(StorageIndex.Location loc) {
        return level != null && loc.equals(describe(pos(loc.first())));
    }

    static List<StorageIndex.Entry> entries() {
        // Drop known changed topology. Retain unloaded observations but don't
        // highlight them until their block layout is visible and valid again.
        for (var e : INDEX.entries()) {
            var l=e.location();
            if (loaded(pos(l.first())) && (l.second()==null || loaded(pos(l.second()))) && !valid(l))
                INDEX.remove(l);
        }
        List<StorageIndex.Entry> combined = new ArrayList<>(INDEX.entries());
        for (var e : DRAWERS.entries()) {
            if (!valid(e.location())) DRAWERS.remove(e.location());
            else combined.add(e);
        }
        return combined;
    }
    static StorageIndex.Entry get(StorageIndex.Location loc) {
        return loc.layout().startsWith("functional:") ? DRAWERS.get(loc) : INDEX.get(loc);
    }
    static int size() { return INDEX.size()+DRAWERS.size(); }
    static void clear() { INDEX.clear(); endDrawerScan(); pending = null; open = null; }
}
