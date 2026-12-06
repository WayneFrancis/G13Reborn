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
    private Button managed;
    private Button telemetry;
    private String status = "";

    PairingScreen(Screen parent, CompanionMod mod) {
        super(Component.literal("G13Reborn companion"));
        this.parent = parent;
        this.mod = mod;
    }

    @Override protected void init() {
        int x = width / 2 - 110;
        int y = height / 2 - 82;
        startStop = addRenderableWidget(Button.builder(Component.literal("Start local pairing"), b -> {
            if (mod.server() != null) {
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
        edits = addRenderableWidget(Button.builder(Component.literal("Allow desktop editing"), b -> {
            boolean enable = !mod.liveJoystickEditsEnabled();
            mod.toggleLiveJoystickEdits();
            status = enable && mod.liveJoystickEditsEnabled() ? "Desktop editing enabled for this pairing." : "Desktop editing disabled.";
            updateButtons();
        }).bounds(x, y + 48, 220, 20).build());
        managed = addRenderableWidget(Button.builder(Component.literal("Allow profile-managed input"), b -> {
            mod.toggleManaged();
            status = mod.managedAllowed() ? "Profile-managed input authorized for this pairing." : "Managed input authorization off.";
            updateButtons();
        }).bounds(x, y + 72, 220, 20).build());
        telemetry = addRenderableWidget(Button.builder(Component.empty(), b -> {
            mod.toggleTelemetry();
            status = mod.telemetryAllowed() ? "Position/drop telemetry enabled for this pairing." :
                "Position/drop telemetry stopped and journal cleared.";
            updateButtons();
        }).bounds(x, y + 96, 220, 20).build());
        addRenderableWidget(Button.builder(Component.literal("Joystick diagnostics..."), b ->
            minecraft.setScreen(new JoystickDiagnosticsScreen(this, mod.inventoryTrial())))
            .bounds(x, y + 120, 220, 20).build());
        addRenderableWidget(Button.builder(Component.literal("Locator settings..."), b ->
            minecraft.setScreen(mod.locator().settingsScreen(this)))
            .bounds(x, y + 144, 130, 20).build());
        addRenderableWidget(Button.builder(Component.literal("Done"), b -> onClose())
            .bounds(x + 134, y + 144, 86, 20).build());
        updateButtons();
    }

    private void updateButtons() {
        boolean running = mod.server() != null;
        startStop.setMessage(Component.literal(running ? "Stop local pairing" : "Start local pairing"));
        copy.active = running;
        telemetry.active = running;
        telemetry.setMessage(Component.literal(mod.telemetryAllowed() ?
            "Stop drop / position telemetry" : "Allow drop / position telemetry"));
        edits.active = running && (mod.liveJoystickEditsEnabled() ||
            (minecraft.level == null && minecraft.getConnection() == null));
        edits.setMessage(Component.literal(mod.liveJoystickEditsEnabled() ?
            "Disable desktop editing" : "Allow desktop editing"));
        managed.active = running && (mod.managedAllowed() ||
            (!mod.inventoryTrial().armed() && minecraft.level == null && minecraft.getConnection() == null));
        managed.setMessage(Component.literal(mod.managedAllowed() ?
            "Revoke profile-managed input" : "Allow profile-managed input"));
    }

    boolean editsAllowed() {
        return mod.liveJoystickEditsEnabled() && minecraft.level == null && minecraft.getConnection() == null;
    }

    @Override public void tick() { updateButtons(); }
    @Override public void removed() {
        super.removed();
    }

    @Override public void render(GuiGraphics graphics, int mouseX, int mouseY, float partialTick) {
        super.render(graphics, mouseX, mouseY, partialTick);
        var server = mod.server();
        int center = width / 2;
        graphics.drawCenteredString(font, title, center, 12, 0xffffff);
        graphics.drawCenteredString(font, mod.liveJoystickEditsEnabled() ? "Desktop editing enabled; keyboard edits menu-only." :
            "Read-only by default. Local computer only.", center, height / 2 - 120, 0xffffff);
        graphics.drawCenteredString(font, server == null ? "Listener disabled" :
            "Port: " + server.port() + " (127.0.0.1)", center, height / 2 - 104, 0xffffff);
        graphics.drawCenteredString(font, status, center, height / 2 + 88, 0xffffff);
    }

    @Override public void onClose() { minecraft.setScreen(parent); }
}
