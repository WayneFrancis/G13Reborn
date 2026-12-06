package io.github.waynefrancis.g13companion.locator;

import com.mojang.blaze3d.platform.InputConstants;
import com.mojang.blaze3d.vertex.PoseStack;
import com.mojang.blaze3d.systems.RenderSystem;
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
    private enum Mode { BLOCK, DROP, ALL_DROPS, CLEAR, SETTINGS }
    private record Mark(BlockPos block, ItemEntity entity) {
        Vec3 position() { return block != null ? Vec3.atCenterOf(block) : entity.position(); }
        AABB box() { return block != null ? new AABB(block).inflate(.006) : entity.getBoundingBox().inflate(.18); }
    }

    private static final String CATEGORY = "key.categories.g13companion.locator";
    private final EnumMap<Mode, KeyMapping> keys = new EnumMap<>(Mode.class);
    private final Set<Integer> heldScreenKeys = new HashSet<>();
    private Object lastScreen;
    private ClientLevel world;
    private Mode mode;
    private Block targetBlock;
    private Item targetItem;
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
    private boolean throughWallFailed;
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
        throughWallFailed = false;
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
            ItemStack stack = requested == Mode.BLOCK || requested == Mode.DROP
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
        } else {
            targetItem = requested == Mode.DROP ? stack.getItem() : null;
            scanDrops(mc);
        }
        message(mc, "Locator: finding " + name + " within " + radius + " blocks.");
    }

    private void clear() {
        world = null; mode = null; targetBlock = null; targetItem = null; name = "";
        cursor = null; blockMatches = null; marks = List.of(); found = 0;
        dropRefresh = 0; incomplete = false;
    }

    private static void message(Minecraft mc, String text) {
        if (mc.player != null) mc.player.displayClientMessage(Component.literal(text), true);
    }

    private void tick(ClientTickEvent.Post event) {
        Minecraft mc = Minecraft.getInstance();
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
            scanDrops(mc);
        }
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
        return mark.block() != null ? validBlock(mark.block()) : validDrop(mark.entity());
    }

    private void renderWorld(RenderLevelStageEvent event) {
        boolean late = settings.throughWalls() && !throughWallFailed;
        // The particle event can occur on a separate framebuffer before
        // transparency compositing. Draw the optional overlay after that
        // composition, with the world camera matrix and main framebuffer.
        var requiredStage = late ? RenderLevelStageEvent.Stage.AFTER_LEVEL :
            RenderLevelStageEvent.Stage.AFTER_PARTICLES;
        if (event.getStage() != requiredStage) return;
        Minecraft mc = Minecraft.getInstance();
        if (!visibleSession(mc) || marks.isEmpty()) return;
        if (!late) {
            drawMarks(mc, event.getPoseStack(), event.getCamera().getPosition(), RenderType.lines());
            return;
        }
        RenderType type;
        try { type = LocatorRenderTypes.THROUGH_WALLS; }
        catch (LinkageError | RuntimeException e) {
            throughWallFailed = true;
            LogUtils.getLogger().warn("G13Reborn locator: through-wall render type unavailable; using normal lines next frame", e);
            return;
        }

        // AFTER_LEVEL has a fresh pose stack and the level renderer has
        // finished its own model-view scope. Explicitly install the event
        // camera transform, then restore the caller's matrix even on error.
        // MAIN_TARGET's render-state shard does not itself bind a framebuffer.
        var modelView = RenderSystem.getModelViewStack();
        modelView.pushMatrix();
        try {
            modelView.set(event.getModelViewMatrix());
            RenderSystem.applyModelViewMatrix();
            mc.getMainRenderTarget().bindWrite(false);
            drawMarks(mc, new PoseStack(), event.getCamera().getPosition(), type);
        } finally {
            modelView.popMatrix();
            RenderSystem.applyModelViewMatrix();
        }
    }

    private void drawMarks(Minecraft mc, PoseStack pose, Vec3 camera, RenderType type) {
        if (pose == null) return;
        var buffers = mc.renderBuffers().bufferSource();
        var lines = buffers.getBuffer(type);
        float r = mode == Mode.BLOCK ? .12f : 1f;
        float g = mode == Mode.BLOCK ? .95f : .72f;
        float b = mode == Mode.BLOCK ? 1f : .12f;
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
        int color = mode == Mode.BLOCK ? 0xFF55FFFF : 0xFFFFC455;
        String status = "Locator: " + name + " | " + valid.size() + " markers";
        if (cursor != null) status += " | scanning " + cursor.percent() + "%";
        if (found > LocatorSearch.MAX_MARKERS) status += " (nearest " + LocatorSearch.MAX_MARKERS + ")";
        if (incomplete) status += " | loaded chunks only";
        if (settings.throughWalls()) status += throughWallFailed ? " | normal fallback" : " | through-wall (late)";
        graphics.drawString(mc.font, status, 6, 32, color, true);
        if (nearest != null) {
            Vec3 p = nearest.position();
            double distance = p.distanceTo(player);
            String item = nearest.entity() == null ? "" :
                nearest.entity().getItem().getHoverName().getString() + " x" + nearest.entity().getItem().getCount() + " | ";
            String detail = String.format(Locale.ROOT, "%s%.1fm | X %d Y %d Z %d | %+.0f vertical",
                item, distance, (int)Math.floor(p.x), (int)Math.floor(p.y), (int)Math.floor(p.z), p.y-player.y);
            graphics.drawString(mc.font, detail, 6, 44, color, true);
        }
    }
}
