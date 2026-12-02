package io.github.waynefrancis.g13companion;

import net.minecraft.client.KeyMapping;
import net.minecraft.client.Minecraft;
import net.minecraft.client.multiplayer.ClientLevel;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.gui.screens.inventory.InventoryScreen;
import org.lwjgl.glfw.GLFW;
import java.nio.ByteBuffer;
import java.util.*;

/** Multiple independent, targeted one-click bindings. Session only; explicit arm
 * for each private singleplayer world. Only binding plans are persisted. */
final class MultiClickTrial {
    private static final class Binding {
        final int button;
        final String id;
        final KeyMapping mapping;
        final NeutralPressGate gate = new NeutralPressGate();
        final NeutralPressGate rawGate = new NeutralPressGate();
        final NeutralHoldGate holdGate = new NeutralHoldGate();
        final Kind kind;
        int cleared, skipped, rawPresses, heldTicks, inventoryCloses;
        String disabled;
        Binding(int button, String id, KeyMapping mapping, Kind kind) {
            this.button = button; this.id = id; this.mapping = mapping; this.kind = kind;
        }
    }

    private enum Kind { CLICK, HOLD, INVENTORY }

    private static Kind kind(Minecraft mc, KeyMapping mapping) {
        if (mapping == mc.options.keyUp || mapping == mc.options.keyDown ||
            mapping == mc.options.keyLeft || mapping == mc.options.keyRight ||
            mapping == mc.options.keyJump || mapping == mc.options.keyShift ||
            mapping == mc.options.keySprint) return Kind.HOLD;
        if (mapping == mc.options.keyInventory) return Kind.INVENTORY;
        return Kind.CLICK;
    }

    private static Kind effectiveKind(Minecraft mc, KeyMapping mapping, ClickAssignmentPlan.Mode mode) {
        return switch (mode) {
            case AUTO -> kind(mc, mapping);
            case CLICK -> Kind.CLICK;
            case HOLD -> Kind.HOLD;
        };
    }

    static String modeLabel(Minecraft mc, ClickAssignmentPlan.Assignment assignment) {
        KeyMapping mapping = InventoryButtonTrial.findUnique(mc, assignment.id());
        if (!InventoryButtonTrial.supportedMapping(mapping)) return "unavailable";
        return effectiveKind(mc, mapping, assignment.mode()).name().toLowerCase(Locale.ROOT);
    }

    private JoystickObservation.Identity device;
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
                .append(" | mode: ").append(b.kind)
                .append(" | mapping class: ").append(b.mapping.getClass().getName())
                .append(" | raw presses: ").append(b.rawPresses)
                .append(" | held ticks: ").append(b.heldTicks)
                .append(" | inventory closes: ").append(b.inventoryCloses)
                .append(" | queue cleared: ").append(b.cleared)
                .append(" | skipped: ").append(b.skipped)
                .append(b.disabled == null ? "" : " | disabled: " + b.disabled).append('\n');
        return out.toString();
    }

    private static JoystickBindingStore store(JoystickObservation.Identity identity) {
        return new JoystickBindingStore(Minecraft.getInstance().gameDirectory.toPath(), identity);
    }

    Map<Integer, ClickAssignmentPlan.Assignment> draftFor(JoystickObservation.Identity identity) throws java.io.IOException {
        return store(identity).load();
    }

    boolean saveDraft(JoystickObservation.Identity identity, Map<Integer, ClickAssignmentPlan.Assignment> assignments) {
        Minecraft mc = Minecraft.getInstance();
        if (armed() || mc.level != null || mc.getConnection() != null) {
            status = "Not saved: stop the trial and disconnect first.";
            return false;
        }
        try {
            if (InventoryButtonTrial.uniqueSlot(identity) != identity.slot())
                throw new IllegalArgumentException("Select a unique readable joystick.");
            store(identity).save(assignments);
            status = "Saved " + assignments.size() + " bindings. Not armed.";
            return true;
        } catch (java.io.IOException | RuntimeException e) {
            status = "Not saved: " + e.getMessage();
            return false;
        }
    }

    boolean arm(JoystickObservation.Identity identity, Map<Integer, ClickAssignmentPlan.Assignment> assignments) {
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
            var plan = ClickAssignmentPlan.validateAssignments(assignments, identity.buttons());
            var next = new ArrayList<Binding>();
            for (var e : plan.entrySet()) {
                var assignment = e.getValue();
                KeyMapping mapping = InventoryButtonTrial.findUnique(mc, assignment.id());
                if (!InventoryButtonTrial.supportedMapping(mapping))
                    throw new IllegalArgumentException("Missing, ambiguous or unsupported action: " + assignment.id());
                next.add(new Binding(e.getKey(), assignment.id(), mapping, effectiveKind(mc, mapping, assignment.mode())));
            }
            // Validate all mappings before saving; do not arm if saving fails.
            store(identity).save(plan);
            bindings.clear();
            bindings.addAll(next);
            pending.clear();
            device = identity;
            world = null;
            previousScreen = null;
            status = "Saved and armed " + bindings.size() + " bindings. Enter a private singleplayer world.";
            return true;
        } catch (java.io.IOException | RuntimeException e) {
            status = "Not armed: " + e.getMessage();
            return false;
        }
    }

    private void resetGates() {
        HeldInputOverlay.clear();
        for (Binding b : bindings) { b.gate.reset(); b.holdGate.reset(); }
    }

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
        HeldInputOverlay.clear();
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
            boolean vanillaInventory = mc.screen != null && mc.screen.getClass() == InventoryScreen.class;
            boolean baseEligible = mc.player != null && mc.player.isAlive() &&
                !mc.player.isSpectator() && !mc.player.isPassenger() &&
                mc.player.containerMenu == mc.player.inventoryMenu && mc.isWindowActive();
            boolean gameplay = baseEligible && mc.screen == null && !mc.isPaused();
            for (Binding b : bindings) {
                boolean down = held.get(b.button - 1);
                if (b.rawGate.sample(true, down)) b.rawPresses++;
                if (b.disabled != null) continue;
                try {
                    if (InventoryButtonTrial.findUnique(mc, b.id) != b.mapping ||
                        !InventoryButtonTrial.supportedMapping(b.mapping)) {
                        b.disabled = "registered mapping changed";
                        b.gate.reset(); b.holdGate.reset();
                        continue;
                    }
                    if (b.kind == Kind.HOLD) {
                        // Movement reads isDown, not consumeClick. Merge only
                        // during this tick, preserving the keyboard's native state.
                        if (b.holdGate.sample(gameplay && b.mapping.getKeyConflictContext().isActive(), down)) {
                            HeldInputOverlay.add(mc.level, b.mapping);
                            b.heldTicks++;
                        }
                        continue;
                    }
                    boolean closingInventory = b.kind == Kind.INVENTORY && baseEligible && vanillaInventory;
                    boolean eligible = closingInventory || (gameplay && b.mapping.getKeyConflictContext().isActive());
                    if (!b.gate.sample(eligible, down)) continue;
                    if (closingInventory) {
                        mc.screen.onClose();
                        if (mc.screen == null) b.inventoryCloses++;
                        else b.disabled = "inventory close refused";
                        resetGates();
                        // Do not dispatch any other button in this screen-transition tick.
                        break;
                    }
                    if (b.mapping.clickCount != 0 || b.mapping.isDown()) {
                        b.skipped++; continue;
                    }
                    b.mapping.clickCount++;
                    pending.add(b);
                } catch (RuntimeException e) {
                    b.disabled = "mapping query failed: " + e.getClass().getSimpleName();
                    b.holdGate.reset();
                    HeldInputOverlay.clear();
                }
            }
        } catch (RuntimeException e) {
            cancel("Multiple actions cancelled: " + e.getClass().getSimpleName());
        }
    }

    void postTick(Minecraft mc) {
        HeldInputOverlay.clear();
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
        int enabled = 0, cleared = 0, holdTicks = 0;
        for (Binding b : bindings) {
            if (b.disabled == null) enabled++;
            cleared += b.cleared;
            holdTicks += b.heldTicks;
        }
        status = "Multiple actions: " + enabled + "/" + bindings.size() + " enabled; " +
            cleared + " clicks cleared; " + holdTicks + " held ticks (effects not verified).";
        if (enabled == 0) cancel("Multiple actions stopped: all bindings disabled. Copy report.");
    }
}
