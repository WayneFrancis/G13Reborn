package io.github.waynefrancis.g13companion;

import net.minecraft.client.gui.GuiGraphics;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.network.chat.Component;
import org.lwjgl.glfw.GLFW;
import java.nio.ByteBuffer;
import java.util.BitSet;

final class InventoryTrialScreen extends Screen {
    private final Screen parent;
    private final InventoryButtonTrial trial;
    private final JoystickObservation.Identity device;
    private int button = 1;
    private boolean capturing;
    private InventoryButtonTrial.Mode trialMode = InventoryButtonTrial.Mode.INVENTORY_ONCE;
    private final SingleButtonCapture capture = new SingleButtonCapture();
    private Button choice, mode, captureButton, arm, pickAction;
    private String actionId;
    private String message = "";

    InventoryTrialScreen(Screen parent, InventoryButtonTrial trial, JoystickObservation.Identity device) {
        super(Component.literal("Local joystick action trial"));
        this.parent = parent;
        this.trial = trial;
        this.device = device;
    }

    @Override protected void init() {
        int x = width / 2 - 110, y = height / 2 - 42;
        addRenderableWidget(Button.builder(Component.literal("-"), b -> change(-1))
            .bounds(x, y, 30, 20).build());
        choice = addRenderableWidget(Button.builder(Component.literal("Raw button " + button), b -> change(1))
            .bounds(x + 34, y, 152, 20).build());
        addRenderableWidget(Button.builder(Component.literal("+"), b -> change(1))
            .bounds(x + 190, y, 30, 20).build());
        captureButton = addRenderableWidget(Button.builder(Component.literal("Capture joystick button"), b -> {
            capturing = !capturing;
            capture.reset();
            message = capturing ? "Release all buttons, then press one." : "Capture cancelled.";
            updateButtons();
        }).bounds(x, y + 24, 220, 20).build());
        mode = addRenderableWidget(Button.builder(Component.literal("Mode: one shot"), b -> {
            var modes = InventoryButtonTrial.Mode.values();
            trialMode = modes[(trialMode.ordinal() + 1) % modes.length];
            updateButtons();
        }).bounds(x, y + 48, 220, 20).build());
        pickAction = addRenderableWidget(Button.builder(Component.literal("Choose registered action..."), b -> {
            capturing = false;
            capture.reset();
            minecraft.setScreen(new RegisteredActionPicker(this, id -> {
                actionId = id;
                message = "Selected: " + id;
            }));
        }).bounds(x, y + 72, 220, 20).build());
        arm = addRenderableWidget(Button.builder(Component.literal("Arm trial"), b -> {
            if (trial.arm(device, button, trialMode, actionId)) onClose();
            else message = trial.status();
        }).bounds(x, y + 96, 220, 20).build());
        addRenderableWidget(Button.builder(Component.literal("Cancel"), b -> onClose())
            .bounds(x, y + 120, 220, 20).build());
        updateButtons();
    }

    private void updateButtons() {
        choice.setMessage(Component.literal("Raw button " + button));
        captureButton.setMessage(Component.literal(capturing ? "Cancel capture" : "Capture joystick button"));
        captureButton.active = device.buttons() > 0;
        mode.setMessage(Component.literal(switch (trialMode) {
            case INVENTORY_ONCE -> "Mode: inventory once";
            case INVENTORY_TOGGLE -> "Mode: inventory toggle";
            case PERSPECTIVE -> "Mode: camera perspective";
            case REGISTERED_CLICK -> "Mode: registered action click";
            case REGISTERED_SCREEN_TOGGLE -> "Mode: registered screen toggle";
        }));
        arm.setMessage(Component.literal(trialMode == InventoryButtonTrial.Mode.INVENTORY_ONCE ?
            "Arm one-shot trial" : "Arm repeatable trial"));
        pickAction.active = registeredMode() && !capturing;
        pickAction.setMessage(Component.literal(actionId == null ? "Choose registered action..." : "Change selected action..."));
        arm.active = !capturing && device.buttons() > 0 &&
            (!registeredMode() || actionId != null);
    }

    private boolean registeredMode() {
        return trialMode == InventoryButtonTrial.Mode.REGISTERED_CLICK ||
            trialMode == InventoryButtonTrial.Mode.REGISTERED_SCREEN_TOGGLE;
    }

    private void change(int delta) {
        if (device.buttons() <= 0) return;
        capturing = false;
        capture.reset();
        button = Math.floorMod(button - 1 + delta, device.buttons()) + 1;
        updateButtons();
    }

    @Override public void tick() {
        if (!capturing) return;
        try {
            if (!minecraft.isWindowActive()) { capture.reset(); return; }
            if (InventoryButtonTrial.uniqueSlot(device) != device.slot()) {
                capturing = false;
                message = "Device missing, moved or ambiguous. Return to diagnostics.";
                updateButtons(); return;
            }
            ByteBuffer raw = GLFW.glfwGetJoystickButtons(device.slot());
            if (raw == null || raw.remaining() != device.buttons()) {
                capturing = false; message = "Device button array changed.";
                updateButtons(); return;
            }
            BitSet down = new BitSet();
            for (int i = 0; i < raw.remaining(); i++) {
                byte state = raw.get(raw.position() + i);
                if (state == GLFW.GLFW_PRESS) down.set(i);
                else if (state != GLFW.GLFW_RELEASE) {
                    capture.reset(); message = "Invalid button state. Release all buttons."; return;
                }
            }
            int selected = capture.sample(down);
            if (selected > 0) {
                button = selected; capturing = false;
                message = "Captured raw button " + button + ". Review and arm explicitly.";
                updateButtons();
            } else if (down.cardinality() > 1) message = "Multiple buttons held; release all and try one.";
        } catch (RuntimeException ex) {
            capturing = false; message = "Capture failed: " + ex.getClass().getSimpleName();
            updateButtons();
        }
    }

    private void line(GuiGraphics graphics, String text, int y) {
        graphics.drawCenteredString(font, font.plainSubstrByWidth(text, Math.max(1, width - 20)),
            width / 2, y, 0xffffff);
    }

    @Override public void render(GuiGraphics graphics, int mx, int my, float partial) {
        super.render(graphics, mx, my, partial);
        line(graphics, "Joystick trial: " + device.name(), height / 2 - 90);
        line(graphics, "Select/capture a button; choose a harmless click action.", height / 2 - 76);
        line(graphics, "Private singleplayer only; no keyboard changes.", height / 2 - 64);
        line(graphics, registeredMode() ?
            (actionId == null ? "Choose a registered action first." : "Selected: " + actionId) :
            "Release before each new press.", height / 2 - 52);
        if (trialMode == InventoryButtonTrial.Mode.REGISTERED_SCREEN_TOGGLE)
            line(graphics, "Only closes the screen opened by this trial; no other GUI dispatch.", height / 2 + 114);
        line(graphics, message, height / 2 + 103);
    }

    @Override public void onClose() { minecraft.setScreen(parent); }
}
