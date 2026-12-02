package io.github.waynefrancis.g13companion;

import net.minecraft.client.KeyMapping;
import net.minecraft.client.Minecraft;
import net.minecraft.client.multiplayer.ClientLevel;
import net.minecraft.client.gui.screens.Screen;
import org.lwjgl.glfw.GLFW;
import java.nio.ByteBuffer;
import java.util.*;

/** Multiple independent, targeted one-click bindings. Session only; explicit arm
 * for each private singleplayer world. No GUI dispatch, synthetic keys or held state. */
final class MultiClickTrial {
    private static final class Binding {
        final int button;
        final String id;
        final KeyMapping mapping;
        final NeutralPressGate gate = new NeutralPressGate();
        int cleared, skipped;
        String disabled;
        Binding(int button, String id, KeyMapping mapping) {
            this.button = button; this.id = id; this.mapping = mapping;
        }
    }

    private JoystickObservation.Identity device, draftDevice;
    private Map<Integer, String> draft = Map.of();
    private final List<Binding> bindings = new ArrayList<>();
    private final List<Binding> pending = new ArrayList<>();
    private ClientLevel world;
    private Screen previousScreen;
    private String status = "Multiple actions not armed.";

    boolean armed() { return device != null; }
    String status() { return status; }
    String report() {
        var out = new StringBuilder(status).append('\n');
        for (Binding b : bindings)
            out.append("Button ").append(b.button).append(" | ").append(b.id)
                .append(" | queue cleared: ").append(b.cleared)
                .append(" | skipped: ").append(b.skipped)
                .append(b.disabled == null ? "" : " | disabled: " + b.disabled).append('\n');
        return out.toString();
    }

    Map<Integer, String> draftFor(JoystickObservation.Identity identity) {
        return identity.equals(draftDevice) ? new TreeMap<>(draft) : new TreeMap<>();
    }

    boolean arm(JoystickObservation.Identity identity, Map<Integer, String> assignments) {
        Minecraft mc = Minecraft.getInstance();
        if (armed() || mc.level != null || mc.getConnection() != null) {
            status = "Not armed: stop the previous trial and disconnect first.";
            return false;
        }
        try {
            if (identity == null || identity.name().isBlank() || identity.guid().isBlank() ||
                identity.name().equals("(unknown)") || identity.guid().equals("(unknown)") ||
                InventoryButtonTrial.uniqueSlot(identity) != identity.slot())
                throw new IllegalArgumentException("Select a unique readable joystick.");
            var plan = ClickAssignmentPlan.validate(assignments, identity.buttons());
            var next = new ArrayList<Binding>();
            for (var e : plan.entrySet()) {
                KeyMapping mapping = InventoryButtonTrial.findUnique(mc, e.getValue());
                if (!InventoryButtonTrial.supportedMapping(mapping))
                    throw new IllegalArgumentException("Missing, ambiguous or unsupported action: " + e.getValue());
                next.add(new Binding(e.getKey(), e.getValue(), mapping));
            }
            // All-or-nothing arm; no changes to the previous saved draft on failure.
            bindings.clear();
            bindings.addAll(next);
            pending.clear();
            device = draftDevice = identity;
            draft = plan;
            world = null;
            previousScreen = null;
            status = "Armed " + bindings.size() + " click bindings. Enter a private singleplayer world.";
            return true;
        } catch (RuntimeException e) {
            status = "Not armed: " + e.getMessage();
            return false;
        }
    }

    private void resetGates() { for (Binding b : bindings) b.gate.reset(); }

    void cancel(String reason) {
        // Pending counters were zero when queued. At most one count per
        // mapping belongs to the trial; concurrent changes are ambiguous.
        for (Binding b : pending)
            if (b.mapping.clickCount > 0) b.mapping.clickCount--;
        pending.clear();
        resetGates();
        device = null;
        world = null;
        previousScreen = null;
        status = reason;
    }

    void preTick(Minecraft mc) {
        if (!armed()) return;
        if (!pending.isEmpty()) { cancel("Multiple actions cancelled: previous tick incomplete."); return; }
        try {
            if (InventoryButtonTrial.uniqueSlot(device) != device.slot()) {
                cancel("Multiple actions cancelled: joystick missing, moved or ambiguous."); return;
            }
            ByteBuffer raw = GLFW.glfwGetJoystickButtons(device.slot());
            if (raw == null || raw.remaining() != device.buttons()) {
                cancel("Multiple actions cancelled: joystick button array changed."); return;
            }
            // Copy before invoking any mapping/context code.
            BitSet held = new BitSet();
            for (int i = 0; i < raw.remaining(); i++) {
                byte state = raw.get(raw.position() + i);
                if (state == GLFW.GLFW_PRESS) held.set(i);
                else if (state != GLFW.GLFW_RELEASE) {
                    cancel("Multiple actions cancelled: invalid button state."); return;
                }
            }
            if (mc.level == null) {
                if (world != null) cancel("Multiple actions stopped: left test world.");
                else resetGates();
                return;
            }
            var server = mc.getSingleplayerServer();
            if (server == null || server.isPublished()) {
                cancel("Multiple actions cancelled: private singleplayer only."); return;
            }
            if (world == null) world = mc.level;
            if (world != mc.level) { cancel("Multiple actions cancelled: world changed."); return; }
            if (mc.screen != previousScreen) {
                previousScreen = mc.screen;
                resetGates();
            }
            boolean eligible = mc.player != null && mc.player.isAlive() &&
                !mc.player.isSpectator() && !mc.player.isPassenger() &&
                mc.player.containerMenu == mc.player.inventoryMenu && mc.screen == null &&
                mc.isWindowActive() && !mc.isPaused();
            if (!eligible) { resetGates(); return; }

            for (Binding b : bindings) {
                if (b.disabled != null) continue;
                try {
                    if (InventoryButtonTrial.findUnique(mc, b.id) != b.mapping ||
                        !InventoryButtonTrial.supportedMapping(b.mapping)) {
                        b.disabled = "registered mapping changed";
                        b.gate.reset();
                        continue;
                    }
                    if (!b.gate.sample(b.mapping.getKeyConflictContext().isActive(), held.get(b.button - 1)))
                        continue;
                    if (b.mapping.clickCount != 0 || b.mapping.isDown()) {
                        b.skipped++; continue;
                    }
                    // Multiple independent edges may queue in the same tick.
                    // Never repeat a held button or enqueue a delayed click.
                    b.mapping.clickCount++;
                    pending.add(b);
                } catch (RuntimeException e) {
                    b.disabled = "mapping query failed: " + e.getClass().getSimpleName();
                }
            }
        } catch (RuntimeException e) {
            cancel("Multiple actions cancelled: " + e.getClass().getSimpleName());
        }
    }

    void postTick(Minecraft mc) {
        if (!armed()) return;
        for (Binding b : pending) {
            if (b.mapping.clickCount == 0) b.cleared++;
            else {
                b.mapping.clickCount--;
                b.disabled = "click not cleared in dispatch tick";
                b.gate.reset();
            }
        }
        pending.clear();
        int enabled = 0, cleared = 0;
        for (Binding b : bindings) {
            if (b.disabled == null) enabled++;
            cleared += b.cleared;
        }
        status = "Multiple actions: " + enabled + "/" + bindings.size() + " enabled; " +
            cleared + " clicks cleared (effects not verified).";
        if (enabled == 0) cancel("Multiple actions stopped: all bindings disabled. Copy report.");
    }
}
