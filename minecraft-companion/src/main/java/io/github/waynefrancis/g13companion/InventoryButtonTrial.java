package io.github.waynefrancis.g13companion;

import net.minecraft.client.Minecraft;
import net.minecraft.client.CameraType;
import net.minecraft.client.KeyMapping;
import net.neoforged.neoforge.client.settings.KeyModifier;
import net.neoforged.neoforge.client.settings.KeyConflictContext;
import net.minecraft.client.gui.screens.inventory.InventoryScreen;
import net.minecraft.client.gui.screens.inventory.AbstractContainerScreen;
import net.minecraft.client.gui.screens.ChatScreen;
import net.minecraft.client.multiplayer.ClientLevel;
import net.minecraft.client.gui.screens.Screen;
import org.lwjgl.glfw.GLFW;
import java.nio.ByteBuffer;

/** Explicit local-world-only trials: inventory adapter and targeted registered clicks.
 * No keyboard injection, binding changes, held action or persistence. */
final class InventoryButtonTrial {
    private final NeutralPressGate gate = new NeutralPressGate();
    private final MultiClickTrial multi = new MultiClickTrial();
    private boolean multiSelected;
    private JoystickObservation.Identity device;
    private int button;
    private ClientLevel world;
    private Screen previousScreen;
    enum Mode { INVENTORY_ONCE, INVENTORY_TOGGLE, PERSPECTIVE, REGISTERED_CLICK, REGISTERED_SCREEN_TOGGLE }
    private Mode mode = Mode.INVENTORY_ONCE;
    private KeyMapping pendingClick;
    private CameraType beforeCamera;
    private int perspectiveChanges, consumedClicks;
    private KeyMapping target;
    private final OpenedScreenTracker<Screen> openedScreen = new OpenedScreenTracker<>();
    private int screenOpens, screenCloses;
    private String lastScreenClass = "none";
    private int opened, closed;
    private String status = "Not armed.";

    boolean armed() { return device != null || multi.armed(); }
    String status() { return multiSelected ? multi.status() : status; }
    String report() { return multiSelected ? multi.report() : status; }
    MultiClickTrial multi() { return multi; }

    boolean armSaved(Minecraft mc, JoystickObservation.Identity identity,
                     java.util.Map<Integer, ClickAssignmentPlan.Assignment> assignments) {
        if (armed()) return false;
        multiSelected = true;
        return multi.armSaved(mc, identity, assignments);
    }

    boolean armMultiple(JoystickObservation.Identity identity, java.util.Map<Integer, ClickAssignmentPlan.Assignment> assignments) {
        if (device != null) return false;
        multiSelected = true;
        return multi.arm(identity, assignments);
    }

    boolean arm(JoystickObservation.Identity identity, int oneBasedButton, Mode mode, String actionId) {
        Minecraft mc = Minecraft.getInstance();
        if (armed()) return false;
        multiSelected = false;
        if (mc.level != null || mc.getConnection() != null ||
            identity == null || identity.buttons() < oneBasedButton || oneBasedButton < 1 ||
            identity.guid().isBlank() || identity.guid().equals("(unknown)") ||
            identity.name().isBlank() || identity.name().equals("(unknown)") ||
            uniqueSlot(identity) != identity.slot()) {
            status = "Not armed: requires disconnected client and unique readable device.";
            return false;
        }
        boolean registered = mode == Mode.REGISTERED_CLICK || mode == Mode.REGISTERED_SCREEN_TOGGLE;
        KeyMapping selected = registered ? findUnique(mc, actionId) :
            mode == Mode.PERSPECTIVE ? mc.options.keyTogglePerspective : null;
        if (registered && !supportedMapping(selected)) {
            status = "Not armed: action missing, ambiguous or unsupported context/modifier.";
            return false;
        }
        target = selected;
        device = identity;
        button = oneBasedButton;
        world = null;
        previousScreen = null;
        this.mode = mode;
        pendingClick = null;
        beforeCamera = null;
        opened = closed = perspectiveChanges = consumedClicks = screenOpens = screenCloses = 0;
        lastScreenClass = "none";
        openedScreen.clear();
        gate.reset();
        status = "Armed: button " + button + " (" + mode + ")" +
            (target == null ? "" : " " + target.getName()) + "; enter a private singleplayer world.";
        return true;
    }

    void cancel(String reason) {
        HeldInputOverlay.clear();
        if (multiSelected) { multi.cancel(reason); return; }
        multi.managed().revoke();
        if (pendingClick != null) {
            if (pendingClick.clickCount > 0) pendingClick.clickCount--;
            pendingClick = null;
            beforeCamera = null;
        }
        device = null;
        target = null;
        openedScreen.clear();
        world = null;
        previousScreen = null;
        gate.reset();
        status = reason + " Opened: " + opened + "; closed: " + closed +
            "; perspective changes: " + perspectiveChanges + "; registered clicks cleared: " + consumedClicks +
            "; screens observed: " + screenOpens + "; screens closed: " + screenCloses +
            "; last screen class: " + lastScreenClass + ".";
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

    static KeyMapping findUnique(Minecraft mc, String id) {
        if (id == null || id.isBlank()) return null;
        KeyMapping result = null;
        for (KeyMapping mapping : mc.options.keyMappings) {
            if (!id.equals(mapping.getName())) continue;
            if (result != null) return null;
            result = mapping;
        }
        return result;
    }

    static boolean supportedMapping(KeyMapping mapping) {
        if (mapping == null || mapping.getKeyModifier() != KeyModifier.NONE) return false;
        var context = mapping.getKeyConflictContext();
        return context == KeyConflictContext.IN_GAME || context == KeyConflictContext.UNIVERSAL;
    }

    private boolean clickMode() { return mode == Mode.PERSPECTIVE || mode == Mode.REGISTERED_CLICK ||
        mode == Mode.REGISTERED_SCREEN_TOGGLE; }

    // Queue only the selected mapping at tick start. Never route by its
    // keyboard key or call the static KeyMapping.click(key).
    void preTick(Minecraft mc) {
        if (multiSelected) { multi.preTick(mc); return; }
        if (pendingClick != null) {
            cancel("Trial cancelled: previous tick did not complete.");
            return;
        }
        if (clickMode()) tick(mc);
    }

    void postTick(Minecraft mc) {
        if (multiSelected) { multi.postTick(mc); return; }
        if (pendingClick != null) {
            var mapping = pendingClick;
            pendingClick = null;
            boolean changed = mode != Mode.PERSPECTIVE || mc.options.getCameraType() != beforeCamera;
            beforeCamera = null;
            if (mapping.clickCount != 0 || !changed) {
                // Do not leave an unconsumed trial click for a future menu or tick.
                // Concurrent keyboard/mod changes to this counter are ambiguous.
                if (mapping.clickCount > 0) mapping.clickCount--;
                cancel("Trial cancelled: click remained queued or expected camera change not verified.");
                return;
            }
            if (mode == Mode.PERSPECTIVE) {
                perspectiveChanges++;
                status = "Perspective button " + button + " active. Verified changes: " + perspectiveChanges + ".";
            } else {
                consumedClicks++;
                status = "Button " + button + ": " + mapping.getName() +
                    " | queue cleared: " + consumedClicks + " (effect not verified).";
                if (mode == Mode.REGISTERED_SCREEN_TOGGLE) {
                    // Only adopt the actual screen appearing in this tick,
                    // and never a container/chat screen or a later replacement.
                    Screen current = mc.screen;
                    if (current != null) lastScreenClass = current.getClass().getName();
                    if (current != null && !(current instanceof AbstractContainerScreen<?>) &&
                        !(current instanceof ChatScreen) && mc.player != null &&
                        mc.player.containerMenu == mc.player.inventoryMenu) {
                        openedScreen.remember(current);
                        screenOpens++;
                        gate.reset();
                        previousScreen = current;
                        status = "Screen observed: " + lastScreenClass + ". Release and press to close.";
                    } else {
                        openedScreen.clear();
                        status += " No eligible screen appeared in the dispatch tick.";
                    }
                }
            }
        }
        if (!clickMode()) tick(mc);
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
            openedScreen.observe(mc.screen);
            boolean owned = mode == Mode.REGISTERED_SCREEN_TOGGLE && openedScreen.owns(mc.screen);
            boolean vanillaInventory = mc.screen != null && mc.screen.getClass() == InventoryScreen.class;
            boolean eligible = mc.player != null && mc.player.isAlive() &&
                !mc.player.isSpectator() && !mc.player.isPassenger() &&
                mc.player.containerMenu == mc.player.inventoryMenu &&
                (mc.screen == null || (mode == Mode.INVENTORY_TOGGLE && vanillaInventory) || owned) &&
                mc.isWindowActive() && (!mc.isPaused() || owned);
            if (!gate.sample(eligible, state == GLFW.GLFW_PRESS)) return;
            if (owned) {
                // Close via the screen's normal API, not a synthetic key
                // event and never force setScreen(null). The mapping need
                // not have an active gameplay context while its screen is up.
                if (target == null || findUnique(mc, target.getName()) != target || !supportedMapping(target)) {
                    cancel("Screen toggle cancelled: selected action changed.");
                    return;
                }
                Screen current = mc.screen;
                openedScreen.clear();
                gate.reset();
                current.onClose();
                previousScreen = mc.screen;
                if (mc.screen != null) {
                    cancel("Screen toggle cancelled: close did not return to gameplay.");
                    return;
                }
                screenCloses++;
                status = "Screen toggle button " + button + ": observed " + screenOpens +
                    "; closed " + screenCloses + ".";
                return;
            }
            if (clickMode()) {
                KeyMapping mapping = target;
                if (mapping == null || findUnique(mc, mapping.getName()) != mapping ||
                    !supportedMapping(mapping) || !mapping.getKeyConflictContext().isActive()) {
                    cancel("Trial cancelled: selected mapping changed, or context/modifier unsupported.");
                    return;
                }
                if (mapping.clickCount != 0 || mapping.isDown()) {
                    status = "Press skipped: selected mapping already active. Release and retry.";
                    return;
                }
                beforeCamera = mode == Mode.PERSPECTIVE ? mc.options.getCameraType() : null;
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
