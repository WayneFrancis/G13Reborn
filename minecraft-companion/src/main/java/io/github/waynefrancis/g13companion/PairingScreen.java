package io.github.waynefrancis.g13companion;

import net.minecraft.client.gui.GuiGraphics;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.network.chat.Component;
import java.io.IOException;

final class PairingScreen extends Screen {
    private final Screen parent;
    private final CompanionMod mod;
    private Button startStop;
    private Button copy;
    private Button edits;
    private Button joystickEdits;
    private Button analog;
    private boolean allowEdits;
    private LocalActionServer editSession;
    private String status = "";

    PairingScreen(Screen parent, CompanionMod mod) {
        super(Component.literal("G13Reborn companion"));
        this.parent = parent;
        this.mod = mod;
    }

    @Override protected void init() {
        int x = width / 2 - 110;
        int y = height / 2 - 72;
        startStop = addRenderableWidget(Button.builder(Component.literal("Start local pairing"), b -> {
            if (mod.server() != null) {
                allowEdits = false;
                editSession = null;
                mod.stop();
                status = "Pairing stopped; previous token is invalid.";
            } else {
                try { mod.start(); status = "Local pairing enabled."; }
                catch (IOException e) { status = "Unable to open local listener."; }
            }
            updateButtons();
        }).bounds(x, y, 220, 20).build());
        copy = addRenderableWidget(Button.builder(Component.literal("Copy pairing token"), b -> {
            var server = mod.server();
            if (server != null) {
                minecraft.keyboardHandler.setClipboard(server.token());
                status = "Token copied. Paste into G13Reborn; keep it private.";
            }
        }).bounds(x, y + 24, 220, 20).build());
        edits = addRenderableWidget(Button.builder(Component.literal("Enable keybinding edits"), b -> {
            allowEdits = !editsAllowed();
            editSession = allowEdits ? mod.server() : null;
            status = allowEdits ? "Edits enabled while this screen stays open." : "Read-only mode.";
            updateButtons();
        }).bounds(x, y + 48, 220, 20).build());
        joystickEdits = addRenderableWidget(Button.builder(Component.literal("Enable live joystick edits"), b -> {
            mod.toggleLiveJoystickEdits();
            status = mod.liveJoystickEditsEnabled() ? "Live joystick edits enabled for this pairing." : "Live joystick edits disabled.";
            updateButtons();
        }).bounds(x, y + 72, 220, 20).build());
        addRenderableWidget(Button.builder(Component.literal("Joystick diagnostics..."), b ->
            minecraft.setScreen(new JoystickDiagnosticsScreen(this, mod.inventoryTrial())))
            .bounds(x, y + 96, 220, 20).build());
        analog = addRenderableWidget(Button.builder(Component.literal("Analog movement: Off"), b -> {
            mod.inventoryTrial().multi().toggleAnalog();
            status = "Analog movement option changed. Centre stick before gameplay.";
            updateButtons();
        }).bounds(x, y + 120, 220, 20).build());
        addRenderableWidget(Button.builder(Component.literal("Done"), b -> onClose())
            .bounds(x, y + 144, 220, 20).build());
        updateButtons();
    }

    private void updateButtons() {
        boolean running = mod.server() != null;
        analog.setMessage(Component.literal("Analog movement: " + (mod.inventoryTrial().multi().analogEnabled() ? "On" : "Off")));
        startStop.setMessage(Component.literal(running ? "Stop local pairing" : "Start local pairing"));
        copy.active = running;
        edits.active = running && minecraft.level == null && minecraft.getConnection() == null;
        edits.setMessage(Component.literal(editsAllowed() ? "Disable keybinding edits" : "Enable keybinding edits"));
        joystickEdits.active = running && (mod.liveJoystickEditsEnabled() || (minecraft.level == null && minecraft.getConnection() == null));
        joystickEdits.setMessage(Component.literal(mod.liveJoystickEditsEnabled() ? "Disable live joystick edits" : "Enable live joystick edits"));
    }

    boolean editsAllowed() {
        return allowEdits && editSession != null && editSession == mod.server();
    }

    @Override public void tick() { updateButtons(); }
    @Override public void removed() {
        allowEdits = false;
        editSession = null;
        super.removed();
    }

    @Override public void render(GuiGraphics graphics, int mouseX, int mouseY, float partialTick) {
        super.render(graphics, mouseX, mouseY, partialTick);
        var server = mod.server();
        int center = width / 2;
        graphics.drawCenteredString(font, title, center, 12, 0xffffff);
        graphics.drawCenteredString(font, editsAllowed() ? "Keybinding edits enabled — disconnected only." :
            "Read-only by default. Local computer only.", center, height / 2 - 110, 0xffffff);
        graphics.drawCenteredString(font, server == null ? "Listener disabled" :
            "Port: " + server.port() + " (127.0.0.1)", center, height / 2 - 94, 0xffffff);
        graphics.drawCenteredString(font, status, center, height / 2 + 100, 0xffffff);
    }

    @Override public void onClose() { minecraft.setScreen(parent); }
}
