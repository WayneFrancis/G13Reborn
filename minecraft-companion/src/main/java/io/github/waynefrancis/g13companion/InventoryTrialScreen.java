package io.github.waynefrancis.g13companion;

import net.minecraft.client.gui.GuiGraphics;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.network.chat.Component;

final class InventoryTrialScreen extends Screen {
    private final Screen parent;
    private final InventoryButtonTrial trial;
    private final JoystickObservation.Identity device;
    private int button = 1;
    private Button choice;
    private String message = "";

    InventoryTrialScreen(Screen parent, InventoryButtonTrial trial, JoystickObservation.Identity device) {
        super(Component.literal("One-shot inventory trial"));
        this.parent = parent;
        this.trial = trial;
        this.device = device;
    }

    @Override protected void init() {
        int x = width / 2 - 110, y = height / 2 - 8;
        addRenderableWidget(Button.builder(Component.literal("-"), b -> change(-1))
            .bounds(x, y, 30, 20).build());
        choice = addRenderableWidget(Button.builder(Component.literal("Raw button " + button), b -> change(1))
            .bounds(x + 34, y, 152, 20).build());
        addRenderableWidget(Button.builder(Component.literal("+"), b -> change(1))
            .bounds(x + 190, y, 30, 20).build());
        var arm = addRenderableWidget(Button.builder(Component.literal("Arm one-shot trial"), b -> {
            if (trial.arm(device, button)) onClose();
            else message = trial.status();
        }).bounds(x, y + 24, 220, 20).build());
        arm.active = device.buttons() > 0;
        addRenderableWidget(Button.builder(Component.literal("Cancel"), b -> onClose())
            .bounds(x, y + 48, 220, 20).build());
    }

    private void change(int delta) {
        if (device.buttons() <= 0) return;
        button = Math.floorMod(button - 1 + delta, device.buttons()) + 1;
        choice.setMessage(Component.literal("Raw button " + button));
    }

    private void line(GuiGraphics graphics, String text, int y) {
        graphics.drawCenteredString(font, font.plainSubstrByWidth(text, Math.max(1, width - 20)),
            width / 2, y, 0xffffff);
    }

    @Override public void render(GuiGraphics graphics, int mx, int my, float partial) {
        super.render(graphics, mx, my, partial);
        line(graphics, "One-shot local inventory trial: " + device.name(), height / 2 - 66);
        line(graphics, "Arms a raw button. Enter a disposable private singleplayer world.", height / 2 - 52);
        line(graphics, "Release the button in gameplay, then press it to open inventory once.", height / 2 - 40);
        line(graphics, "No keyboard binding changes. No multiplayer or LAN dispatch.", height / 2 - 28);
        line(graphics, message, height / 2 + 76);
    }

    @Override public void onClose() { minecraft.setScreen(parent); }
}
