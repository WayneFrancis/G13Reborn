package io.github.waynefrancis.g13companion;

import net.minecraft.client.Minecraft;
import net.minecraft.client.multiplayer.ClientLevel;
import net.minecraft.client.player.Input;

/** Tick-scoped movement only; never mutates native key mappings or sends packets. */
public final class AnalogMovementOverlay {
    private static ClientLevel world;
    private static AnalogMovementGate.Movement movement;
    private static int mergedSamples;
    static int mergedSamples() { return mergedSamples; }
    static void resetCounters() { mergedSamples = 0; }
    private AnalogMovementOverlay() {}

    static void set(Minecraft mc, AnalogMovementGate.Movement next) {
        world = mc.level;
        movement = next;
    }

    static void clear() { world = null; movement = null; }

    public static void merge(Input input, boolean slowDown, float multiplier) {
        Minecraft mc = Minecraft.getInstance();
        if (movement == null || mc == null || !mc.isSameThread() || world == null || mc.level != world ||
            mc.getConnection() == null || mc.screen != null || mc.isPaused() || !mc.isWindowActive() ||
            mc.player == null || mc.player.input != input || !mc.player.isAlive() ||
            mc.player.isSpectator() || mc.player.isPassenger() ||
            mc.player.containerMenu != mc.player.inventoryMenu) return;
        float scale = slowDown ? multiplier : 1;
        if (!Float.isFinite(scale) || scale < 0 || scale > 1) return;
        // Native keyboard or button-held input takes precedence per axis,
        // including two opposing keys deliberately pressed together.
        boolean merged = false;
        if (!input.left && !input.right && input.leftImpulse == 0 && movement.left() != 0) {
            input.leftImpulse = movement.left() * scale;
            input.left = movement.left() > 0;
            input.right = movement.left() < 0;
            merged = true;
        }
        if (!input.up && !input.down && input.forwardImpulse == 0 && movement.forward() != 0) {
            input.forwardImpulse = movement.forward() * scale;
            input.up = movement.forward() > 0;
            input.down = movement.forward() < 0;
            merged = true;
        }
        if (merged) mergedSamples++;
    }
}
