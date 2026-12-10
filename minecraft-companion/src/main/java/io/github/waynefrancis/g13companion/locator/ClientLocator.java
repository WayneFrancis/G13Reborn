package io.github.waynefrancis.g13companion.locator;

import com.mojang.blaze3d.platform.InputConstants;
import com.mojang.blaze3d.vertex.PoseStack;
import com.mojang.logging.LogUtils;
import net.minecraft.client.gui.screens.Screen;
import net.neoforged.fml.loading.FMLPaths;
import java.io.IOException;
import java.nio.file.Path;
import net.minecraft.client.KeyMapping;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.screens.inventory.AbstractContainerScreen;
import net.minecraft.client.multiplayer.ClientLevel;
import net.minecraft.client.renderer.LevelRenderer;
import net.minecraft.client.renderer.RenderType;
import net.minecraft.core.BlockPos;
import net.minecraft.network.chat.Component;
import net.minecraft.world.entity.item.ItemEntity;
import net.minecraft.world.item.BlockItem;
import net.minecraft.world.item.Item;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.phys.AABB;
import net.minecraft.world.phys.Vec3;
import net.neoforged.bus.api.IEventBus;
import net.neoforged.neoforge.client.event.ClientTickEvent;
import net.neoforged.neoforge.client.event.RegisterKeyMappingsEvent;
import net.neoforged.neoforge.client.event.RenderGuiEvent;
import net.neoforged.neoforge.client.event.RenderLevelStageEvent;
import net.neoforged.neoforge.client.event.ScreenEvent;
import net.neoforged.neoforge.client.settings.KeyConflictContext;
import net.neoforged.neoforge.common.NeoForge;
import org.lwjgl.glfw.GLFW;

import java.util.*;

/**
 * Client-only locator. All state and world access stay on the client thread.
 * Never requests chunks, inventory data, packets, or changes block/entity state.
 */
public final class ClientLocator {
    private enum Mode { BLOCK, DROP, ALL_DROPS, CLEAR, SETTINGS, STORAGE, CLEAR_STORAGE }
    private record Mark(BlockPos block, ItemEntity entity, StorageIndex.Location storage) {
        Mark(BlockPos block, ItemEntity entity) { this(block,entity,null); }
        Vec3 position() { return block != null ? Vec3.atCenterOf(block) : entity.position(); }
        AABB box() {
            if (block == null) return entity.getBoundingBox().inflate(.18);
            AABB box = new AABB(block);
            if (storage != null && storage.second() != null)
                box = new AABB(ClientStorage.pos(storage.first())).minmax(new AABB(ClientStorage.pos(storage.second())));
            return box.inflate(.006);
        }
    }

    private static final String CATEGORY = "key.categories.g13companion.locator";
    private final EnumMap<Mode, KeyMapping> keys = new EnumMap<>(Mode.class);
    private final Set<Integer> heldScreenKeys = new HashSet<>();
    private Object lastScreen;
    private ClientLevel world;
    private Mode mode;
    private Block targetBlock;
    private Item targetItem;
    private String storageItem;
    private String name = "";
    private long started;
    private LocatorSearch.Cursor cursor;
    private LocatorSearch.Nearest<Mark> blockMatches;
    private List<Mark> marks = List.of();
    private long found;
    private int dropRefresh;
    private boolean incomplete;
    private final Path settingsPath = FMLPaths.CONFIGDIR.get().resolve("g13companion-locator.properties");
    private LocatorSettings settings = LocatorSettings.DEFAULT;
    private LocatorHudWireframe wireframe;
    private int radius;
    private long lifetimeNanos;

    public ClientLocator(IEventBus modBus) {
        try { settings = LocatorSettings.load(settingsPath); }
        catch (IOException | IllegalArgumentException e) {
            LogUtils.getLogger().warn("G13Reborn locator: invalid settings; using defaults", e);
        }
        for (Mode value : Mode.values())
            keys.put(value, new KeyMapping("key.g13companion.locator." + value.name().toLowerCase(Locale.ROOT),
                KeyConflictContext.UNIVERSAL, InputConstants.Type.KEYSYM, GLFW.GLFW_KEY_UNKNOWN, CATEGORY));
        modBus.addListener(this::registerKeys);
        NeoForge.EVENT_BUS.addListener(this::screenKey);
        NeoForge.EVENT_BUS.addListener(this::screenRelease);
        NeoForge.EVENT_BUS.addListener(this::tick);
        NeoForge.EVENT_BUS.addListener(this::renderWorld);
        NeoForge.EVENT_BUS.addListener(this::renderHud);
    }

    LocatorSettings settings() { return settings; }

    void applySettings(LocatorSettings pending) throws IOException {
        pending.save(settingsPath);
        settings = pending;
        clear(); // range/duration changes apply to the next search
    }

    public Screen settingsScreen(Screen parent) { return new LocatorSettingsScreen(parent, this); }

    private void registerKeys(RegisterKeyMappingsEvent event) {
        keys.values().forEach(event::register);
    }

    private void screenKey(ScreenEvent.KeyPressed.Pre event) {
        Minecraft mc = Minecraft.getInstance();
        if (!(event.getScreen() instanceof AbstractContainerScreen<?> container) || !ready(mc)) return;
        if (lastScreen != event.getScreen()) { heldScreenKeys.clear(); lastScreen = event.getScreen(); }
        var input = InputConstants.getKey(event.getKeyCode(), event.getScanCode());
        for (var entry : keys.entrySet()) {
            if (!entry.getValue().isActiveAndMatches(input)) continue;
            event.setCanceled(true);
            if (!heldScreenKeys.add(event.getKeyCode())) return;
            // Search/clear all never depends on a hovered ingredient. For
            // targeted searches use the visible JEI ingredient first, then
            // actual inventory slots. No fallback to main hand in a GUI.
            Mode requested = entry.getKey();
            ItemStack stack = requested == Mode.BLOCK || requested == Mode.DROP || requested == Mode.STORAGE
                ? LocatorHover.select(() -> {
                    var slot = container.getSlotUnderMouse();
                    return slot == null ? ItemStack.EMPTY : slot.getItem();
                }) : ItemStack.EMPTY;
            start(mc, requested, stack);
            return;
        }
    }

    private void screenRelease(ScreenEvent.KeyReleased.Pre event) {
        heldScreenKeys.remove(event.getKeyCode());
    }

    private static boolean ready(Minecraft mc) {
        return mc.level != null && mc.player != null && mc.getConnection() != null;
    }

    private void start(Minecraft mc, Mode requested, ItemStack stack) {
        if (requested == Mode.SETTINGS) { mc.setScreen(settingsScreen(mc.screen)); return; }
        if (requested == Mode.CLEAR) { clear(); message(mc, "Locator cleared."); return; }
        if (!ready(mc)) return;
        if (requested == Mode.CLEAR_STORAGE) {
            boolean saved = ClientStorage.clear(mc);
            if (mode == Mode.STORAGE) clear();
            message(mc,saved ? "Locator: storage history cleared for this world/dimension." :
                "Locator: memory cleared; saved cache could not be cleared. See log.");
            return;
        }
        if (requested == Mode.STORAGE && stack.isEmpty()) {
            message(mc,"Locator: hover over an item in inventory or JEI, or hold one.");
            return;
        }
        if (requested == Mode.BLOCK && !(stack.getItem() instanceof BlockItem)) {
            message(mc, "Locator: hover over a block item in inventory or JEI, or hold one."); return;
        }
        if (requested == Mode.DROP && stack.isEmpty()) {
            message(mc, "Locator: hover over an item in inventory or JEI, hold one, or use Find all dropped items."); return;
        }
        clear();
        mode = requested;
        world = mc.level;
        started = System.nanoTime();
        radius = settings.radius();
        lifetimeNanos = settings.lifetimeNanos();
        name = requested == Mode.ALL_DROPS ? "all dropped items" : stack.getHoverName().getString();
        if (requested == Mode.BLOCK) {
            targetBlock = ((BlockItem)stack.getItem()).getBlock();
            BlockPos pos = mc.player.blockPosition();
            cursor = new LocatorSearch.Cursor(new LocatorSearch.Cell(pos.getX(), pos.getY(), pos.getZ()),
                radius, world.getMinBuildHeight(), world.getMaxBuildHeight());
            blockMatches = new LocatorSearch.Nearest<>(LocatorSearch.MAX_MARKERS);
        } else if (requested == Mode.STORAGE) {
            storageItem = net.minecraft.core.registries.BuiltInRegistries.ITEM.getKey(stack.getItem()).toString();
            ClientStorage.scanDrawers(mc,radius);
            scanStorage(mc);
        } else {
            targetItem = requested == Mode.DROP ? stack.getItem() : null;
            scanDrops(mc);
        }
        message(mc, "Locator: finding " + name + " within " + radius + " blocks." +
            (requested == Mode.STORAGE ? " Observed containers only." : ""));
    }

    private void clear() {
        ClientStorage.endDrawerScan();
        world = null; mode = null; targetBlock = null; targetItem = null; storageItem = null; name = "";
        cursor = null; blockMatches = null; marks = List.of(); found = 0;
        dropRefresh = 0; incomplete = false;
        wireframe = null;
    }

    private static void message(Minecraft mc, String text) {
        if (mc.player != null) mc.player.displayClientMessage(Component.literal(text), true);
    }

    private void tick(ClientTickEvent.Post event) {
        Minecraft mc = Minecraft.getInstance();
        ClientStorage.tick(mc);
        if (lastScreen != mc.screen) { heldScreenKeys.clear(); lastScreen = mc.screen; }
        heldScreenKeys.removeIf(k -> k >= 0 && !InputConstants.isKeyDown(mc.getWindow().getWindow(), k));
        if (!ready(mc) || (world != null && world != mc.level)) clear();

        // Drain clicks during menus; the GUI event above is the only GUI
        // selection path. Avoid accidental repeat or main-hand fallback.
        for (var entry : keys.entrySet()) {
            boolean clicked = false;
            while (entry.getValue().consumeClick()) clicked = true;
            if (clicked && ready(mc) && mc.screen == null && mc.isWindowActive())
                start(mc, entry.getKey(), mc.player.getMainHandItem());
        }

        if (world == null) return;
        if (LocatorSearch.expired(started, System.nanoTime(), lifetimeNanos)) { clear(); return; }
        if (mode == Mode.STORAGE) ClientStorage.scanDrawers(mc,radius);
        if (mode == Mode.BLOCK) {
            if (cursor != null) {
                cursor.advance(LocatorSearch.BLOCKS_PER_TICK, cell -> {
                    if (!world.hasChunk(cell.x() >> 4, cell.z() >> 4)) { incomplete = true; return; }
                    BlockPos pos = new BlockPos(cell.x(), cell.y(), cell.z());
                    if (world.getBlockState(pos).is(targetBlock))
                        blockMatches.add(new Mark(pos, null), pos.distSqr(mc.player.blockPosition()));
                });
                found = blockMatches.seen();
                marks = blockMatches.values();
                if (cursor.done()) cursor = null;
            }
            // Removed/changed blocks and unloaded chunks cannot remain visible.
            marks = marks.stream().filter(mark -> validBlock(mark.block())).toList();
        } else if (++dropRefresh >= 5) {
            dropRefresh = 0;
            if (mode == Mode.STORAGE) scanStorage(mc);
            else scanDrops(mc);
        }
    }

    private void scanStorage(Minecraft mc) {
        Vec3 player = mc.player.position();
        var nearest = new LocatorSearch.Nearest<Mark>(LocatorSearch.MAX_MARKERS);
        for (var e : ClientStorage.entries()) {
            var l = e.location();
            if (e.count(storageItem) <= 0 || !ClientStorage.valid(l)) continue;
            BlockPos first = ClientStorage.pos(l.first());
            double distance = Vec3.atCenterOf(first).distanceToSqr(player);
            if (l.second() != null) {
                BlockPos other = ClientStorage.pos(l.second());
                double otherDistance = Vec3.atCenterOf(other).distanceToSqr(player);
                // One logical marker and one combined outline for a double chest.
                if (otherDistance < distance) { first = other; distance = otherDistance; }
            }
            if (distance <= radius*radius) nearest.add(new Mark(first,null,l),distance);
        }
        found = nearest.seen(); marks = nearest.values();
    }

    private boolean validBlock(BlockPos pos) {
        return world.hasChunk(pos.getX() >> 4, pos.getZ() >> 4) && world.getBlockState(pos).is(targetBlock);
    }

    private boolean validDrop(ItemEntity entity) {
        return !entity.isRemoved() && world.getEntity(entity.getId()) == entity &&
            !entity.getItem().isEmpty() && (targetItem == null || entity.getItem().is(targetItem));
    }

    private void scanDrops(Minecraft mc) {
        Vec3 center = mc.player.position();
        var nearest = new LocatorSearch.Nearest<Mark>(LocatorSearch.MAX_MARKERS);
        for (ItemEntity entity : world.getEntitiesOfClass(ItemEntity.class, new AABB(center, center).inflate(radius))) {
            if (!validDrop(entity)) continue;
            double distance = entity.position().distanceToSqr(center);
            if (distance <= radius * radius) nearest.add(new Mark(null, entity), distance);
        }
        found = nearest.seen();
        marks = nearest.values();
    }

    private boolean visibleSession(Minecraft mc) {
        return world != null && world == mc.level && ready(mc) && !mc.options.hideGui &&
            !LocatorSearch.expired(started, System.nanoTime(), lifetimeNanos);
    }

    private boolean valid(Mark mark) {
        if (mark.storage() != null) {
            var e = ClientStorage.get(mark.storage());
            return e != null && e.count(storageItem) > 0 && ClientStorage.valid(mark.storage());
        }
        return mark.block() != null ? validBlock(mark.block()) : validDrop(mark.entity());
    }

    private void renderWorld(RenderLevelStageEvent event) {
        Minecraft mc = Minecraft.getInstance();
        if (settings.throughWalls()) {
            // Only sample the camera transform. The actual wireframe is
            // drawn in RenderGuiEvent.Post after world compositing.
            if (event.getStage() != RenderLevelStageEvent.Stage.AFTER_LEVEL) return;
            wireframe = visibleSession(mc) && !marks.isEmpty()
                ? new LocatorHudWireframe(event.getModelViewMatrix(), event.getProjectionMatrix(),
                    event.getCamera().getPosition()) : null;
            return;
        }
        if (event.getStage() != RenderLevelStageEvent.Stage.AFTER_PARTICLES ||
            !visibleSession(mc) || marks.isEmpty()) return;
        drawMarks(mc, event.getPoseStack(), event.getCamera().getPosition(), RenderType.lines());
    }

    private void drawMarks(Minecraft mc, PoseStack pose, Vec3 camera, RenderType type) {
        if (pose == null) return;
        var buffers = mc.renderBuffers().bufferSource();
        var lines = buffers.getBuffer(type);
        float r = mode == Mode.BLOCK ? .12f : mode == Mode.STORAGE ? .36f : 1f;
        float g = mode == Mode.BLOCK ? .95f : mode == Mode.STORAGE ? 1f : .72f;
        float b = mode == Mode.BLOCK ? 1f : mode == Mode.STORAGE ? .35f : .12f;
        pose.pushPose();
        try {
            pose.translate(-camera.x, -camera.y, -camera.z);
            for (Mark mark : marks) {
                if (!valid(mark)) continue;
                AABB box = mark.box();
                LevelRenderer.renderLineBox(pose, lines, box.minX, box.minY, box.minZ,
                    box.maxX, box.maxY, box.maxZ, r, g, b, 1f);
                // Taller column makes small dropped entities easier to spot.
                if (mark.entity() != null) {
                    Vec3 p = mark.position();
                    LevelRenderer.renderLineBox(pose, lines, p.x-.06, p.y, p.z-.06,
                        p.x+.06, p.y+2.0, p.z+.06, r, g, b, 1f);
                }
            }
            buffers.endBatch(type);
        } finally { pose.popPose(); }
    }

    private void renderHud(RenderGuiEvent.Post event) {
        Minecraft mc = Minecraft.getInstance();
        if (!visibleSession(mc) || mc.screen != null) return;
        var graphics = event.getGuiGraphics();
        List<Mark> valid = marks.stream().filter(this::valid).toList();
        Vec3 player = mc.player.position();
        Mark nearest = valid.stream().min(Comparator.comparingDouble(m -> m.position().distanceToSqr(player))).orElse(null);
        int color = mode == Mode.BLOCK ? 0xFF55FFFF : mode == Mode.STORAGE ? 0xFF66FF66 : 0xFFFFC455;
        if (settings.throughWalls() && wireframe != null) {
            for (Mark mark : valid) {
                wireframe.box(graphics, mark.box(), color);
                if (mark.entity() != null) {
                    Vec3 p = mark.position();
                    wireframe.box(graphics, new AABB(p.x-.06,p.y,p.z-.06,p.x+.06,p.y+2,p.z+.06), color);
                }
            }
        }
        String status = "Locator: " + name + " | " + valid.size() + " markers";
        if (mode == Mode.STORAGE) {
            status += " | observed cache: " + ClientStorage.size() + " | " +
                ClientStorage.persistenceStatus() + " | not live";
            if (ClientStorage.drawerLimited()) status += " | drawer scan limited";
        }
        if (cursor != null) status += " | scanning " + cursor.percent() + "%";
        if (found > LocatorSearch.MAX_MARKERS) status += " (nearest " + LocatorSearch.MAX_MARKERS + ")";
        if (incomplete) status += " | loaded chunks only";
        if (settings.throughWalls()) status += wireframe == null && !valid.isEmpty()
            ? " | HUD camera unavailable" : " | through-wall (HUD)";
        graphics.drawString(mc.font, status, 6, 32, color, true);
        if (nearest != null) {
            Vec3 p = nearest.position();
            double distance = p.distanceTo(player);
            String item = nearest.entity() == null ? "" :
                nearest.entity().getItem().getHoverName().getString() + " x" + nearest.entity().getItem().getCount() + " | ";
            if (nearest.storage() != null) {
                var e = ClientStorage.get(nearest.storage());
                if (e != null) item = (nearest.storage().layout().equals("functional:compacting")
                    ? "Last seen available as x" : "Last seen x") + e.count(storageItem) + " (" +
                    Math.max(0,(System.currentTimeMillis()-e.observed())/1000) + "s ago) | ";
            }
            String bearing = LocatorSearch.compass(p.x-player.x, p.z-player.z);
            String detail = String.format(Locale.ROOT, "%s%.1fm %s | X %d Y %d Z %d | %+.0f vertical",
                item, distance, bearing, (int)Math.floor(p.x), (int)Math.floor(p.y), (int)Math.floor(p.z), p.y-player.y);
            graphics.drawString(mc.font, detail, 6, 44, color, true);
        }
    }
}
