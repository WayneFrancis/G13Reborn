package io.github.waynefrancis.g13companion;

import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.screens.inventory.InventoryScreen;
import net.minecraft.client.multiplayer.ClientLevel;
import net.minecraft.network.chat.Component;
import org.lwjgl.glfw.GLFW;
import java.nio.ByteBuffer;

/** Explicit, one-shot, local-world-only experiment. No keyboard injection,
 * key mapping mutation, held action, configuration file or generic dispatch. */
final class InventoryButtonTrial {
    private final NeutralPressGate gate = new NeutralPressGate();
    private JoystickObservation.Identity device;
    private int button;
    private ClientLevel world;
    private String status = "Not armed.";

    boolean armed() { return device != null; }
    String status() { return status; }

    boolean arm(JoystickObservation.Identity identity, int oneBasedButton) {
        Minecraft mc = Minecraft.getInstance();
        if (mc.level != null || mc.getConnection() != null ||
            identity == null || identity.buttons() < oneBasedButton || oneBasedButton < 1 ||
            identity.guid().isBlank() || identity.guid().equals("(unknown)") ||
            identity.name().isBlank() || identity.name().equals("(unknown)") ||
            uniqueSlot(identity) != identity.slot()) {
            status = "Not armed: requires disconnected client and unique readable device.";
            return false;
        }
        device = identity;
        button = oneBasedButton;
        world = null;
        gate.reset();
        status = "Armed: button " + button + "; enter a private singleplayer world.";
        return true;
    }

    void cancel(String reason) {
        device = null;
        world = null;
        gate.reset();
        status = reason;
    }

    // GUID/name are model identifiers, not serial numbers. Require exactly one
    // matching device and keep its original slot for the entire trial.
    private static int uniqueSlot(JoystickObservation.Identity expected) {
        int match = -1;
        for (int slot = GLFW.GLFW_JOYSTICK_1; slot <= GLFW.GLFW_JOYSTICK_LAST; slot++) {
            if (!GLFW.glfwJoystickPresent(slot)) continue;
            if (!expected.name().equals(GLFW.glfwGetJoystickName(slot)) ||
                !expected.guid().equals(GLFW.glfwGetJoystickGUID(slot))) continue;
            if (match != -1) return -1;
            match = slot;
        }
        return match;
    }

    void tick(Minecraft mc) {
        if (device == null) return;
        try {
            if (uniqueSlot(device) != device.slot()) {
                cancel("Trial cancelled: selected device missing, moved or ambiguous.");
                return;
            }
            ByteBuffer raw = GLFW.glfwGetJoystickButtons(device.slot());
            if (raw == null || raw.remaining() != device.buttons()) {
                cancel("Trial cancelled: button array changed or unavailable.");
                return;
            }
            byte state = raw.get(raw.position() + button - 1);
            if (state != GLFW.GLFW_PRESS && state != GLFW.GLFW_RELEASE) {
                cancel("Trial cancelled: invalid button state.");
                return;
            }
            if (mc.level == null) {
                if (world != null) cancel("Trial cancelled: left test world.");
                else gate.reset();
                return;
            }
            var server = mc.getSingleplayerServer();
            if (server == null || server.isPublished()) {
                cancel("Trial cancelled: not a private local singleplayer world.");
                return;
            }
            if (world == null) world = mc.level;
            if (world != mc.level) {
                cancel("Trial cancelled: world changed.");
                return;
            }
            // Do not open over a menu, while unfocused, dead, riding, or in
            // spectator mode. Require release again after any suspension.
            boolean eligible = mc.player != null && mc.player.isAlive() &&
                !mc.player.isSpectator() && !mc.player.isPassenger() &&
                mc.player.containerMenu == mc.player.inventoryMenu &&
                mc.screen == null && mc.isWindowActive() && !mc.isPaused();
            if (!gate.sample(eligible, state == GLFW.GLFW_PRESS)) return;
            // Disarm before dispatch. One observed edge can open at most once.
            cancel("Trial completed: inventory opening requested.");
            mc.setScreen(new InventoryScreen(mc.player));
            if (mc.screen instanceof InventoryScreen) {
                status = "Trial completed: inventory opened.";
            } else {
                status = "Trial completed: inventory screen was replaced or refused.";
            }
        } catch (RuntimeException ex) {
            cancel("Trial cancelled: " + ex.getClass().getSimpleName());
        }
    }
}
