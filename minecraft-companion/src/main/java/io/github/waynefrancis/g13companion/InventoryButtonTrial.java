package io.github.waynefrancis.g13companion;

import net.minecraft.client.Minecraft;
import net.minecraft.client.CameraType;
import net.minecraft.client.KeyMapping;
import net.neoforged.neoforge.client.settings.KeyModifier;
import net.minecraft.client.gui.screens.inventory.InventoryScreen;
import net.minecraft.client.multiplayer.ClientLevel;
import net.minecraft.client.gui.screens.Screen;
import org.lwjgl.glfw.GLFW;
import java.nio.ByteBuffer;

/** Explicit local-world-only trials: inventory adapter and targeted perspective click.
 * No keyboard injection, binding changes, held action or persistence. */
final class InventoryButtonTrial {
    private final NeutralPressGate gate = new NeutralPressGate();
    private JoystickObservation.Identity device;
    private int button;
    private ClientLevel world;
    private Screen previousScreen;
    enum Mode { INVENTORY_ONCE, INVENTORY_TOGGLE, PERSPECTIVE }
    private Mode mode = Mode.INVENTORY_ONCE;
    private KeyMapping pendingClick;
    private CameraType beforeCamera;
    private int perspectiveChanges;
    private int opened, closed;
    private String status = "Not armed.";

    boolean armed() { return device != null; }
    String status() { return status; }

    boolean arm(JoystickObservation.Identity identity, int oneBasedButton, Mode mode) {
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
        previousScreen = null;
        this.mode = mode;
        pendingClick = null;
        beforeCamera = null;
        opened = closed = perspectiveChanges = 0;
        gate.reset();
        status = "Armed: button " + button + " (" + mode + "); enter a private singleplayer world.";
        return true;
    }

    void cancel(String reason) {
        device = null;
        world = null;
        previousScreen = null;
        gate.reset();
        status = reason + " Opened: " + opened + "; closed: " + closed +
            "; perspective changes: " + perspectiveChanges + ".";
    }

    // GUID/name are model identifiers, not serial numbers. Require exactly one
    // matching device and keep its original slot for the entire trial.
    static int uniqueSlot(JoystickObservation.Identity expected) {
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

    // Queue only the specific vanilla mapping at tick start. Never call the
    // static KeyMapping.click(key), which could affect other shared mappings.
    void preTick(Minecraft mc) {
        if (mode == Mode.PERSPECTIVE) tick(mc);
    }

    void postTick(Minecraft mc) {
        if (pendingClick != null) {
            var mapping = pendingClick;
            pendingClick = null;
            boolean changed = mc.options.getCameraType() != beforeCamera;
            beforeCamera = null;
            if (mapping.clickCount != 0 || !changed) {
                // We queued only when count was zero. Remove at most one
                // unconsumed count on failure; never reset the whole queue.
                if (!changed && mapping.clickCount > 0) mapping.clickCount--;
                cancel("Perspective trial cancelled: queued action not verified.");
                return;
            }
            perspectiveChanges++;
            status = "Perspective button " + button + " active. Verified changes: " + perspectiveChanges + ".";
        }
        if (mode != Mode.PERSPECTIVE) tick(mc);
    }

    private void tick(Minecraft mc) {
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
            // A screen transition invalidates any previous neutral sample.
            if (mc.screen != previousScreen) {
                previousScreen = mc.screen;
                gate.reset();
            }
            boolean vanillaInventory = mc.screen != null && mc.screen.getClass() == InventoryScreen.class;
            boolean eligible = mc.player != null && mc.player.isAlive() &&
                !mc.player.isSpectator() && !mc.player.isPassenger() &&
                mc.player.containerMenu == mc.player.inventoryMenu &&
                (mc.screen == null || (mode == Mode.INVENTORY_TOGGLE && vanillaInventory)) &&
                mc.isWindowActive() && !mc.isPaused();
            if (!gate.sample(eligible, state == GLFW.GLFW_PRESS)) return;
            if (mode == Mode.PERSPECTIVE) {
                KeyMapping mapping = mc.options.keyTogglePerspective;
                if (mapping.getKeyModifier() != KeyModifier.NONE ||
                    !mapping.getKeyConflictContext().isActive()) {
                    cancel("Perspective trial cancelled: mapping context or modifier unsupported.");
                    return;
                }
                if (mapping.clickCount != 0) {
                    status = "Perspective press skipped: keyboard action already queued. Release and retry.";
                    return;
                }
                beforeCamera = mc.options.getCameraType();
                pendingClick = mapping;
                mapping.clickCount++;
                return;
            }
            boolean closing = vanillaInventory;
            if (closing) mc.screen.onClose();
            else mc.setScreen(new InventoryScreen(mc.player));
            gate.reset();
            previousScreen = mc.screen;
            boolean verified = closing ? mc.screen == null : mc.screen != null && mc.screen.getClass() == InventoryScreen.class;
            if (!verified) {
                cancel("Trial cancelled: inventory transition refused or replaced.");
                return;
            }
            if (closing) closed++; else opened++;
            if (mode == Mode.INVENTORY_ONCE) cancel("One-shot trial completed: inventory opened.");
            else status = "Repeatable button " + button + " active. Opened: " + opened + "; closed: " + closed + ".";
        } catch (RuntimeException ex) {
            cancel("Trial cancelled: " + ex.getClass().getSimpleName());
        }
    }
}
