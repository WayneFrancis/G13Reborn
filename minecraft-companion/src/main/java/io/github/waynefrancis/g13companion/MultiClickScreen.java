package io.github.waynefrancis.g13companion;

import net.minecraft.client.gui.GuiGraphics;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.resources.language.I18n;
import net.minecraft.network.chat.Component;
import org.lwjgl.glfw.GLFW;
import java.nio.ByteBuffer;
import java.util.*;

final class MultiClickScreen extends Screen {
    private final Screen parent;
    private final InventoryButtonTrial controller;
    private final JoystickObservation.Identity device;
    private final Map<Integer, ClickAssignmentPlan.Assignment> draft;
    private final int limit;
    private final SingleButtonCapture capture = new SingleButtonCapture();
    private final List<Button> rows = new ArrayList<>();
    private int selected = 1, page;
    private boolean capturing;
    private Button previous, next, choose, remove, captureButton, arm, save, mode;
    private boolean loadFailed;
    private String message = "";

    MultiClickScreen(Screen parent, InventoryButtonTrial controller, JoystickObservation.Identity device) {
        super(Component.literal("Multiple joystick assignments"));
        this.parent = parent;
        this.controller = controller;
        this.device = device;
        this.limit = Math.min(ClickAssignmentPlan.MAX_BUTTONS, device.buttons());
        this.draft = new TreeMap<>();
        try {
            draft.putAll(controller.multi().draftFor(device));
            message = "Loaded " + draft.size() + " saved bindings. Not armed.";
        } catch (java.io.IOException | RuntimeException e) {
            loadFailed = true;
            message = "Load failed; original file retained: " + e.getMessage();
        }
    }

    @Override protected void init() {
        int x = 12, w = Math.max(40, width - 24);
        int count = Math.max(1, Math.min(12, (height - 132) / 22));
        rows.clear();
        for (int i = 0; i < count; i++) {
            final int index = i;
            rows.add(addRenderableWidget(Button.builder(Component.empty(), b -> {
                selected = page * rows.size() + index + 1;
                capturing = false; capture.reset(); refresh();
            }).bounds(x, 40 + i * 22, w, 20).build()));
        }
        int c = width / 2;
        previous = addRenderableWidget(Button.builder(Component.literal("Previous"), b -> { page--; refresh(); })
            .bounds(c - 150, height - 90, 72, 20).build());
        next = addRenderableWidget(Button.builder(Component.literal("Next"), b -> { page++; refresh(); })
            .bounds(c - 75, height - 90, 72, 20).build());
        captureButton = addRenderableWidget(Button.builder(Component.literal("Capture button"), b -> {
            capturing = !capturing; capture.reset();
            message = capturing ? "Release all buttons, then press one." : "Capture cancelled.";
            refresh();
        }).bounds(c, height - 90, 150, 20).build());
        choose = addRenderableWidget(Button.builder(Component.literal("Choose action..."), b -> {
            capturing = false; capture.reset();
            int button = selected;
            minecraft.setScreen(new RegisteredActionPicker(this, id -> {
                for (var e : draft.entrySet()) {
                    if (e.getKey() != button && e.getValue().id().equals(id)) {
                        message = "Already assigned to button " + e.getKey() + ". Remove that assignment first.";
                        return;
                    }
                }
                var old = draft.get(button);
                if (old == null || !old.id().equals(id))
                    draft.put(button, ClickAssignmentPlan.Assignment.auto(id));
                message = "Draft button " + button + " assigned. Not armed.";
            }));
        }).bounds(c - 150, height - 66, 100, 20).build());
        mode = addRenderableWidget(Button.builder(Component.literal("Mode: Auto"), b -> {
            var old = draft.get(selected);
            if (old == null) return;
            var modes = ClickAssignmentPlan.Mode.values();
            var nextMode = modes[(old.mode().ordinal() + 1) % modes.length];
            draft.put(selected, new ClickAssignmentPlan.Assignment(old.id(), nextMode));
            message = "Draft mode changed. Save to keep it.";
            refresh();
        }).bounds(c - 47, height - 66, 100, 20).build());
        remove = addRenderableWidget(Button.builder(Component.literal("Remove"), b -> {
            draft.remove(selected); message = "Draft assignment removed."; refresh();
        }).bounds(c + 56, height - 66, 94, 20).build());
        save = addRenderableWidget(Button.builder(Component.literal("Save bindings"), b -> {
            controller.multi().saveDraft(device, draft);
            message = controller.multi().status();
        }).bounds(c - 150, height - 24, 100, 20).build());
        arm = addRenderableWidget(Button.builder(Component.literal("Save and arm"), b -> {
            if (controller.armMultiple(device, draft)) onClose();
            else message = controller.status();
        }).bounds(c - 47, height - 24, 120, 20).build());
        addRenderableWidget(Button.builder(Component.literal("Cancel"), b -> onClose())
            .bounds(c + 76, height - 24, 74, 20).build());
        if (selected > limit) selected = Math.max(1, limit);
        page = (selected - 1) / rows.size();
        refresh();
    }

    private void refresh() {
        int pages = Math.max(1, (limit + rows.size() - 1) / rows.size());
        page = Math.max(0, Math.min(page, pages - 1));
        for (int i = 0; i < rows.size(); i++) {
            int button = page * rows.size() + i + 1;
            Button row = rows.get(i);
            row.visible = row.active = button <= limit;
            var assignment = draft.get(button);
            String label = (button == selected ? "> " : "") + "Button " + button + " | " +
                (assignment == null ? "(unassigned)" : I18n.get(assignment.id()) + " [" +
                    assignment.mode().name().toLowerCase(Locale.ROOT) + ": " +
                    MultiClickTrial.modeLabel(minecraft, assignment) + "] | " + assignment.id());
            row.setMessage(Component.literal(font.plainSubstrByWidth(label, Math.max(1, width - 38))));
        }
        previous.active = page > 0;
        next.active = page + 1 < pages;
        captureButton.active = limit > 0 && !loadFailed;
        captureButton.setMessage(Component.literal(capturing ? "Cancel capture" : "Capture button"));
        choose.active = limit > 0 && !capturing && !loadFailed;
        remove.active = !capturing && !loadFailed && draft.containsKey(selected);
        mode.active = remove.active;
        var assignment = draft.get(selected);
        mode.setMessage(Component.literal("Mode: " + (assignment == null ? "-" :
            switch (assignment.mode()) { case AUTO -> "Auto"; case CLICK -> "Click"; case HOLD -> "Hold"; })));
        save.active = !capturing && !loadFailed;
        arm.active = !capturing && !loadFailed && !draft.isEmpty();
        arm.setMessage(Component.literal("Save + arm (" + draft.size() + ")"));
    }

    @Override public void tick() {
        if (!capturing) return;
        try {
            if (!minecraft.isWindowActive()) { capture.reset(); return; }
            if (InventoryButtonTrial.uniqueSlot(device) != device.slot())
                throw new IllegalStateException("Joystick missing, moved or ambiguous.");
            ByteBuffer raw = GLFW.glfwGetJoystickButtons(device.slot());
            if (raw == null || raw.remaining() != device.buttons())
                throw new IllegalStateException("Joystick button array changed.");
            BitSet held = new BitSet();
            for (int i = 0; i < raw.remaining(); i++) {
                byte state = raw.get(raw.position() + i);
                if (state == GLFW.GLFW_PRESS) held.set(i);
                else if (state != GLFW.GLFW_RELEASE) throw new IllegalStateException("Invalid button state.");
            }
            int button = capture.sample(held);
            if (button > 0) {
                if (button > limit) { message = "Only raw buttons 1–" + limit + " supported."; return; }
                selected = button;
                page = (button - 1) / rows.size();
                capturing = false;
                message = "Captured button " + button + ". Choose its action.";
                refresh();
            } else if (held.cardinality() > 1) message = "Multiple buttons held. Release all and retry.";
        } catch (RuntimeException e) {
            capturing = false;
            message = "Capture stopped: " + e.getMessage();
            refresh();
        }
    }

    private void line(GuiGraphics g, String text, int y) {
        g.drawString(font, font.plainSubstrByWidth(text, Math.max(1, width - 24)), 12, y, 0xffffff);
    }
    @Override public void render(GuiGraphics g, int mx, int my, float partial) {
        super.render(g, mx, my, partial);
        g.drawCenteredString(font, title, width / 2, 8, 0xffffff);
        line(g, device.name() + " | " + draft.size() + "/" + limit + " assigned | singleplayer / multiplayer", 24);
        line(g, "Selected button " + selected + " | Page " + (page + 1) + " | Auto / Click / Hold", height - 43);
        line(g, message, height - 32);
    }
    @Override public void onClose() { minecraft.setScreen(parent); }
}
