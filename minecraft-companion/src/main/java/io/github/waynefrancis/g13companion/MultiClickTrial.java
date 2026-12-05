package io.github.waynefrancis.g13companion;

import net.minecraft.client.KeyMapping;
import net.minecraft.client.Minecraft;
import net.minecraft.client.multiplayer.ClientLevel;
import net.minecraft.client.multiplayer.ClientPacketListener;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.gui.screens.inventory.InventoryScreen;
import org.lwjgl.glfw.GLFW;
import java.nio.ByteBuffer;
import java.util.*;

/** Multiple independent targeted bindings. Explicit arm per world/connection;
 * only saved plans are persisted. Client-side singleplayer, LAN and server input. */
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
        if (ModActionPolicy.autoHold(mapping.getName())) return Kind.HOLD;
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
    private Map<Integer, ClickAssignmentPlan.Assignment> activePlan = Map.of();
    private final List<Binding> bindings = new ArrayList<>();
    private final List<Binding> pending = new ArrayList<>();
    private ClientLevel world;
    private ClientPacketListener connection;
    private Screen previousScreen;
    private boolean analogEnabled;
    private final ManagedActivationLease managed = new ManagedActivationLease();
    ManagedActivationLease managed() { return managed; }
    boolean renewManaged(Minecraft mc, AnalogArmRequest request) {
        if (!armed() || world == null || world != mc.level || connection != mc.getConnection() ||
            InventoryButtonTrial.uniqueSlot(device) != device.slot()) {
            cancel("Managed input stopped: world or device changed.");
            return false;
        }
        long now = System.nanoTime();
        boolean wasActive = managed.active(now);
        if (!managed.renew(request, now)) return false;
        if (!wasActive) resetGates();
        return true;
    }
    void suspendManaged() {
        managed.suspend();
        resetGates();
    }
    private final AnalogMovementGate analogGate = new AnalogMovementGate();
    private int analogTicks;
    private float lastX, lastY;
    private String analogStatus = "Not sampled";
    boolean analogEnabled() { return analogEnabled; }
    void setAnalogEnabled(boolean enabled) { analogEnabled = enabled; analogGate.reset(); AnalogMovementOverlay.clear(); }
    private String status = "Multiple actions not armed.";

    boolean armed() { return device != null; }
    boolean activeFor(JoystickObservation.Identity identity) { return armed() && device.equals(identity); }

    String activeRevision(JoystickObservation.Identity identity) throws java.io.IOException {
        return activeFor(identity) ? JoystickBindingStore.digest(store(identity).encode(activePlan)) : "";
    }

    private static List<Binding> prepare(Minecraft mc, JoystickObservation.Identity identity,
                                        Map<Integer, ClickAssignmentPlan.Assignment> plan) {
        var next = new ArrayList<Binding>();
        for (var e : plan.entrySet()) {
            var assignment = e.getValue();
            KeyMapping mapping = InventoryButtonTrial.findUnique(mc, assignment.id());
            if (!InventoryButtonTrial.supportedMapping(mapping))
                throw new IllegalArgumentException("Missing, ambiguous or unsupported action: " + assignment.id());
            next.add(new Binding(e.getKey(), assignment.id(), mapping, effectiveKind(mc, mapping, assignment.mode())));
        }
        return next;
    }

    // Called only by authorized game-thread live saves. Never activates an unarmed device.
    int saveAndReplace(Minecraft mc, JoystickObservation.Identity identity,
                       JoystickBindingStore store, Map<Integer, ClickAssignmentPlan.Assignment> plan) throws java.io.IOException {
        if (managed.managed() || !activeFor(identity) || !pending.isEmpty() ||
            InventoryButtonTrial.uniqueSlot(identity) != identity.slot() ||
            (world != null && (world != mc.level || connection != mc.getConnection()))) return 409;
        List<Binding> next;
        try { next = prepare(mc, identity, plan); }
        catch (IllegalArgumentException e) { return 409; }
        // All live mappings are resolved before touching disk or the runtime.
        // On write failure, stop the active plan rather than risk a disk/runtime mismatch.
        try { store.save(plan); }
        catch (java.io.IOException | RuntimeException e) {
            cancel("Live save failed; active plan stopped. Inspect saved bindings.");
            throw e;
        }
        resetGates();
        bindings.clear();
        bindings.addAll(next);
        activePlan = Map.copyOf(plan);
        previousScreen = mc.screen;
        if (next.isEmpty()) cancel("All bindings removed; joystick stopped.");
        else status = "Saved and replaced active plan; release buttons before using new assignments.";
        return 200;
    }
    String status() { return managed.managed() && !managed.active(System.nanoTime()) ?
        "Managed input suspended; waiting for forwarding." : status; }
    String report() {
        var out = new StringBuilder(status()).append('\n')
            .append("Analog movement: ").append(analogEnabled ? "enabled" : "disabled")
            .append(" | active samples: ").append(analogTicks)
            .append(" | merged movement samples: ").append(AnalogMovementOverlay.mergedSamples())
            .append(" | last gameplay axes: ").append(lastX).append(", ").append(lastY)
            .append(" | ").append(analogStatus)
            .append(" | requires neutral: ").append(analogGate.requiresNeutral()).append('\n');
        for (Binding b : bindings)
            out.append("Button ").append(b.button).append(" | ").append(b.id)
                .append(" | mode: ").append(b.kind)
                .append(ModActionPolicy.eventClick(b.id) && b.kind == Kind.CLICK ? " | dispatch: Iron Jetpacks adapter" : "")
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
            var next = prepare(mc, identity, plan);
            // Validate all mappings before saving; do not arm if saving fails.
            store(identity).save(plan);
            install(mc, identity, plan, next);
            return true;
        } catch (java.io.IOException | RuntimeException e) {
            status = "Not armed: " + e.getMessage();
            return false;
        }
    }

    // Explicit desktop arm uses saved bindings, never an unsaved draft.
    boolean armSaved(Minecraft mc, JoystickObservation.Identity identity,
                     Map<Integer, ClickAssignmentPlan.Assignment> assignments) {
        if (armed() || InventoryButtonTrial.uniqueSlot(identity) != identity.slot() ||
            (mc.level == null ? mc.getConnection() != null : mc.getConnection() == null || mc.player == null)) return false;
        try {
            var plan = ClickAssignmentPlan.validateAssignments(assignments, identity.buttons());
            var next = prepare(mc, identity, plan);
            install(mc, identity, plan, next);
            return true;
        } catch (RuntimeException e) {
            status = "Not armed: " + e.getMessage();
            return false;
        }
    }

    private void install(Minecraft mc, JoystickObservation.Identity identity,
                         Map<Integer, ClickAssignmentPlan.Assignment> plan, List<Binding> next) {
        resetGates();
        bindings.clear();
        bindings.addAll(next);
        pending.clear();
        device = identity;
        activePlan = Map.copyOf(plan);
        world = mc.level;
        connection = world == null ? null : mc.getConnection();
        previousScreen = mc.screen;
        analogTicks = 0;
        AnalogMovementOverlay.resetCounters();
        analogStatus = "Waiting for gameplay";
        status = "Armed " + bindings.size() + " bindings. Release buttons before gameplay.";
    }

    private void resetGates() {
        HeldInputOverlay.clear();
        analogGate.reset();
        AnalogMovementOverlay.clear();
        for (Binding b : bindings) { b.gate.reset(); b.holdGate.reset(); }
    }

    void cancel(String reason) {
        // Pending counters were zero when queued. At most one count per
        // mapping belongs to the trial; concurrent changes are ambiguous.
        for (Binding b : pending)
            if (b.mapping.clickCount > 0) b.mapping.clickCount--;
        pending.clear();
        managed.revoke();
        analogEnabled = false;
        resetGates();
        device = null;
        activePlan = Map.of();
        world = null;
        connection = null;
        previousScreen = null;
        status = reason;
    }

    void preTick(Minecraft mc) {
        HeldInputOverlay.clear();
        AnalogMovementOverlay.clear();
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
            var currentConnection = mc.getConnection();
            if (currentConnection == null) {
                cancel("Multiple actions cancelled: connection unavailable."); return;
            }
            if (world == null) { world = mc.level; connection = currentConnection; }
            if (world != mc.level || connection != currentConnection) {
                cancel("Multiple actions cancelled: world or connection changed."); return;
            }
            if (managed.managed() && !managed.active(System.nanoTime())) {
                resetGates();
                return;
            }
            if (mc.screen != previousScreen) {
                previousScreen = mc.screen;
                resetGates();
            }
            boolean vanillaInventory = mc.screen != null && mc.screen.getClass() == InventoryScreen.class;
            boolean baseEligible = mc.player != null && mc.player.isAlive() &&
                !mc.player.isSpectator() && !mc.player.isPassenger() &&
                mc.player.containerMenu == mc.player.inventoryMenu && mc.isWindowActive();
            boolean gameplay = baseEligible && mc.screen == null && !mc.isPaused();
            sampleAnalog(mc, gameplay);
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
                    if (ModActionPolicy.eventClick(b.id)) {
                        // Invoke only the existing mod handler, not a fabricated
                        // keyboard event on the global event bus.
                        if (IronJetpacksClickAdapter.dispatch(mc, b.mapping)) b.cleared++;
                        else b.skipped++;
                        continue;
                    }
                    b.mapping.clickCount++;
                    pending.add(b);
                } catch (RuntimeException e) {
                    b.disabled = "dispatch failed: " + e.getClass().getSimpleName() +
                        (e.getMessage() == null ? "" : ": " + e.getMessage());
                    b.holdGate.reset();
                    HeldInputOverlay.clear();
                }
            }
        } catch (RuntimeException e) {
            cancel("Multiple actions cancelled: " + e.getClass().getSimpleName());
        }
    }

    private void sampleAnalog(Minecraft mc, boolean gameplay) {
        if (!analogEnabled || !gameplay || !device.name().equals("vJoy Device") || device.axes() < 2) {
            // Retain the last gameplay sample/status when a diagnostic screen opens.
            analogGate.reset();
            return;
        }
        var axes = GLFW.glfwGetJoystickAxes(device.slot());
        if (axes == null || axes.remaining() != device.axes()) {
            analogStatus = "Axis array missing or changed";
            analogGate.reset();
            return;
        }
        lastX = axes.get(axes.position());
        lastY = axes.get(axes.position() + 1);
        var movement = analogGate.sample(true, lastX, lastY);
        analogStatus = analogGate.requiresNeutral() ? "Waiting for centre" : "Gameplay axis samples valid";
        if (movement.left() != 0 || movement.forward() != 0) {
            AnalogMovementOverlay.set(mc, movement);
            analogTicks++;
        }
    }

    void postTick(Minecraft mc) {
        HeldInputOverlay.clear();
        AnalogMovementOverlay.clear();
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
