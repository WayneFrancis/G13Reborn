package io.github.waynefrancis.g13companion;

import net.minecraft.client.gui.GuiGraphics;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.network.chat.Component;
import org.lwjgl.glfw.GLFW;

import java.nio.ByteBuffer;
import java.nio.FloatBuffer;
import java.util.*;

/** Poll only while this explicitly opened screen is active. GLFW calls stay
 * on the Minecraft client thread; no callbacks, mapping changes or injection. */
final class JoystickDiagnosticsScreen extends Screen {
    private final Screen parent;
    private final InventoryButtonTrial trial;
    private final TreeMap<Integer, JoystickObservation> observations = new TreeMap<>();
    private final Map<Integer, String> axesText = new HashMap<>();
    private final Map<Integer, Boolean> gamepad = new HashMap<>();
    private final TreeMap<Integer, String> skipped = new TreeMap<>();
    private int detected;
    private int selected = -1;
    private String status = "";
    private Button previous, next, reset, copy, arm, cancelTrial, multiple;

    JoystickDiagnosticsScreen(Screen parent, InventoryButtonTrial trial) {
        super(Component.literal("Joystick diagnostics / action trial"));
        this.parent = parent;
        this.trial = trial;
    }

    @Override protected void init() {
        int x = width / 2 - 155;
        int y = height - 72;
        previous = addRenderableWidget(Button.builder(Component.literal("Previous"), b -> move(-1))
            .bounds(x, y, 75, 20).build());
        next = addRenderableWidget(Button.builder(Component.literal("Next"), b -> move(1))
            .bounds(x + 78, y, 75, 20).build());
        reset = addRenderableWidget(Button.builder(Component.literal("Reset seen"), b -> {
            observations.values().forEach(JoystickObservation::reset);
            status = "Observation history cleared.";
        }).bounds(x + 156, y, 75, 20).build());
        copy = addRenderableWidget(Button.builder(Component.literal("Copy report"), b -> {
            minecraft.keyboardHandler.setClipboard(report());
            status = "Read-only report copied.";
        }).bounds(x + 234, y, 78, 20).build());
        arm = addRenderableWidget(Button.builder(Component.literal("Configure action trial..."), b -> {
            var o = observations.get(selected);
            if (o != null) minecraft.setScreen(new InventoryTrialScreen(this, trial, o.identity()));
        }).bounds(width / 2 - 155, height - 48, 180, 20).build());
        cancelTrial = addRenderableWidget(Button.builder(Component.literal("Cancel trial"), b -> {
            trial.cancel("Trial cancelled by user.");
        }).bounds(width / 2 + 28, height - 48, 127, 20).build());
        multiple = addRenderableWidget(Button.builder(Component.literal("Multiple assignments..."), b -> {
            var o = observations.get(selected);
            if (o != null) minecraft.setScreen(new MultiClickScreen(this, trial, o.identity()));
        }).bounds(width / 2 - 155, height - 24, 180, 20).build());
        addRenderableWidget(Button.builder(Component.literal("Done"), b -> onClose())
            .bounds(width / 2 + 28, height - 24, 127, 20).build());
        poll();
    }

    @Override public void tick() { poll(); }

    private void poll() {
        Set<Integer> present = new HashSet<>();
        detected = 0;
        skipped.clear();
        try {
            for (int slot = GLFW.GLFW_JOYSTICK_1; slot <= GLFW.GLFW_JOYSTICK_LAST; slot++) {
                if (!GLFW.glfwJoystickPresent(slot)) continue;
                detected++;
                String name = Objects.toString(GLFW.glfwGetJoystickName(slot), "(unknown)");
                String guid = Objects.toString(GLFW.glfwGetJoystickGUID(slot), "(unknown)");
                // Copy each native array immediately. The API owns its memory.
                ByteBuffer buttons = GLFW.glfwGetJoystickButtons(slot);
                if (buttons == null || buttons.remaining() > 512) {
                    skipped.put(slot, clean(name) + ": button array unavailable or exceeds diagnostic limit");
                    continue;
                }
                int count = buttons.remaining();
                BitSet held = new BitSet(count);
                for (int i = 0; i < count; i++)
                    if (buttons.get(buttons.position() + i) == GLFW.GLFW_PRESS) held.set(i);
                FloatBuffer axes = GLFW.glfwGetJoystickAxes(slot);
                int axisCount = axes == null ? 0 : axes.remaining();
                if (axisCount > 64) { skipped.put(slot, clean(name) + ": axis count exceeds diagnostic limit"); continue; }
                StringJoiner axisValues = new StringJoiner(", ");
                for (int i = 0; i < axisCount; i++)
                    axisValues.add(String.format(Locale.ROOT, "%.2f", axes.get(axes.position() + i)));
                ByteBuffer hats = GLFW.glfwGetJoystickHats(slot);
                int hatCount = hats == null ? 0 : hats.remaining();
                if (hatCount > 64 || !GLFW.glfwJoystickPresent(slot)) {
                    skipped.put(slot, clean(name) + ": hat count exceeds limit or device disappeared during query");
                    continue;
                }
                var id = new JoystickObservation.Identity(slot, clean(name), clean(guid), count, axisCount, hatCount);
                var observed = observations.get(slot);
                if (observed == null || !observed.identity().equals(id)) {
                    observed = new JoystickObservation(id);
                    observations.put(slot, observed);
                }
                observed.sample(held);
                axesText.put(slot, axisValues.toString());
                gamepad.put(slot, GLFW.glfwJoystickIsGamepad(slot));
                present.add(slot);
            }
            observations.keySet().retainAll(present);
            axesText.keySet().retainAll(present);
            gamepad.keySet().retainAll(present);
        } catch (RuntimeException e) {
            observations.clear();
            axesText.clear();
            gamepad.clear();
            status = "Joystick query failed: " + e.getClass().getSimpleName();
            skipped.put(-1, status);
        }
        if (!observations.containsKey(selected))
            selected = observations.isEmpty() ? -1 : observations.firstKey();
        previous.active = next.active = observations.size() > 1;
        reset.active = !observations.isEmpty();
        copy.active = true;
        arm.active = !trial.armed() && observations.containsKey(selected) && minecraft.level == null && minecraft.getConnection() == null;
        multiple.active = arm.active && observations.get(selected).identity().buttons() > 0;
        cancelTrial.active = trial.armed();
    }

    private static String clean(String value) {
        String cleaned = value.replaceAll("\\p{Cntrl}", " ");
        return cleaned.substring(0, Math.min(256, cleaned.length()));
    }

    private void move(int offset) {
        if (observations.isEmpty()) return;
        var slots = new ArrayList<>(observations.keySet());
        selected = slots.get(Math.floorMod(slots.indexOf(selected) + offset, slots.size()));
    }

    private String report() {
        var out = new StringBuilder("G13Reborn Minecraft joystick diagnostics (read only)\n");
        out.append("GLFW version: ").append(GLFW.glfwGetVersionString()).append('\n');
        out.append("GLFW present slots: ").append(detected).append(" | Readable samples: ").append(observations.size()).append('\n');
        for (var entry : skipped.entrySet()) out.append("Incomplete slot ").append(entry.getKey()).append(": ").append(entry.getValue()).append('\n');
        out.append("Button numbers below are 1-based raw GLFW array positions, not confirmed vJoy IDs.\n");
        out.append("GLFW may include hat directions as buttons. History is sampled, not an event log.\n");
        for (var entry : observations.entrySet()) {
            int slot = entry.getKey();
            var o = entry.getValue();
            var id = o.identity();
            out.append("\nGLFW slot: ").append(slot).append(" | ").append(id.name()).append('\n');
            out.append("GUID: ").append(id.guid()).append('\n');
            out.append("Raw buttons: ").append(id.buttons()).append(" | Axes: ").append(id.axes())
                .append(" | Hats: ").append(id.hats()).append(" | Mapped gamepad: ").append(gamepad.get(slot)).append('\n');
            out.append("Held: ").append(JoystickObservation.numbers(o.held())).append('\n');
            out.append("Observed pressed: ").append(JoystickObservation.numbers(o.seen())).append('\n');
            out.append("Observed released: ").append(JoystickObservation.numbers(o.released())).append('\n');
            out.append("Current axes: ").append(axesText.get(slot)).append('\n');
        }
        if (!status.isEmpty()) out.append("\nStatus: ").append(status).append('\n');
        out.append("Action trial: ").append(trial.report()).append('\n');
        return out.toString();
    }

    private void line(GuiGraphics graphics, String text, int y, int color) {
        graphics.drawString(font, font.plainSubstrByWidth(text, Math.max(1, width - 20)), 10, y, color);
    }

    @Override public void render(GuiGraphics graphics, int mouseX, int mouseY, float partialTick) {
        super.render(graphics, mouseX, mouseY, partialTick);
        graphics.drawCenteredString(font, title, width / 2, 8, 0xffffff);
        line(graphics, "GLFW present: " + detected + " | Readable: " + observations.size() + " | Diagnostics", 24, 0xffffff);
        var o = observations.get(selected);
        if (o == null) {
            line(graphics, detected == 0 && skipped.isEmpty() ? "No joystick currently visible to Minecraft." :
                "No complete sample. Copy report for incomplete slots.", 39, 0xffcc66);
        } else {
            var id = o.identity();
            line(graphics, "Slot " + selected + ": " + id.name(), 39, 0xffffff);
            line(graphics, "Raw buttons: " + id.buttons() + " | Axes: " + id.axes() +
                " | Hats: " + id.hats() + " | Gamepad: " + gamepad.get(selected), 52, 0xffffff);
            line(graphics, "Held: " + JoystickObservation.numbers(o.held()), 65, 0x88ff88);
            line(graphics, "Observed pressed: " + o.seen().cardinality() + "/" + id.buttons() +
                " | released: " + o.released().cardinality(), 78, 0xffffff);
            line(graphics, "Axes: " + axesText.get(selected), 91, 0xffffff);
            // A compact first-32 indicator fits the common vJoy test case.
            // Full arrays and observations are available in Copy report.
            int x = 10, y = 106;
            BitSet held = o.held(), seen = o.seen();
            for (int i = 0; i < Math.min(id.buttons(), 32); i++) {
                int xx = x + (i % 16) * 18, yy = y + (i / 16) * 16;
                if (xx + 17 > width || yy + 15 > height - 110) break;
                graphics.fill(xx, yy, xx + 16, yy + 14, held.get(i) ? 0xff287a35 :
                    seen.get(i) ? 0xff355d85 : 0xff444444);
                graphics.drawCenteredString(font, Integer.toString(i + 1), xx + 8, yy + 3, 0xffffff);
            }
        }
        line(graphics, "Green = held; blue = seen. Hold each button briefly.", height - 108, 0xcccccc);
        line(graphics, status.isEmpty() ? "Copy report for details. Raw indices may include hats." : status,
            height - 97, 0xcccccc);
        line(graphics, trial.status(), height - 86, 0xffdd88);
    }

    @Override public void onClose() { minecraft.setScreen(parent); }

    @Override public void removed() {
        observations.clear();
        axesText.clear();
        gamepad.clear();
        skipped.clear();
        detected = 0;
        super.removed();
    }
}
