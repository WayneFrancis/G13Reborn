package io.github.waynefrancis.g13companion;

import net.minecraft.client.KeyMapping;
import net.minecraft.client.Minecraft;
import net.minecraft.client.multiplayer.ClientLevel;
import java.util.Collections;
import java.util.IdentityHashMap;
import java.util.Set;

/** Client-thread-only, tick-scoped additive held state. Never writes isDown,
 * never calls setDown (including toggle mappings), never changes keyboard state. */
public final class HeldInputOverlay {
    private static final Set<KeyMapping> held = Collections.newSetFromMap(new IdentityHashMap<>());
    private static ClientLevel world;
    private HeldInputOverlay() {}

    static void add(ClientLevel level, KeyMapping mapping) {
        world = level;
        held.add(mapping);
    }

    static void clear() {
        held.clear();
        world = null;
    }

    public static boolean isHeld(KeyMapping mapping) {
        Minecraft mc = Minecraft.getInstance();
        if (mc == null || !mc.isSameThread() || world == null || mc.level != world ||
            !held.contains(mapping) || mc.screen != null || !mc.isWindowActive() ||
            mc.isPaused() || mc.player == null || !mc.player.isAlive() ||
            mc.player.isSpectator() || mc.player.isPassenger() ||
            mc.player.containerMenu != mc.player.inventoryMenu) return false;
        var server = mc.getSingleplayerServer();
        return server != null && !server.isPublished() &&
            InventoryButtonTrial.supportedMapping(mapping) && mapping.getKeyConflictContext().isActive();
    }
}
