package io.github.waynefrancis.g13companion.locator;

import net.minecraft.client.gui.GuiGraphics;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.network.chat.Component;
import java.io.IOException;

final class LocatorSettingsScreen extends Screen {
    private final Screen parent;
    private final ClientLocator locator;
    private LocatorSettings pending;
    private String status = "";
    private Button radius, duration, walls;

    LocatorSettingsScreen(Screen parent, ClientLocator locator) {
        super(Component.literal("G13Reborn locator settings"));
        this.parent = parent;
        this.locator = locator;
        this.pending = locator.settings();
    }

    @Override protected void init() {
        int x = width / 2 - 110;
        int y = height / 2 - 55;
        radius = addRenderableWidget(Button.builder(Component.empty(), b -> {
            pending = pending.nextRadius(); refresh();
        }).bounds(x, y, 220, 20).build());
        duration = addRenderableWidget(Button.builder(Component.empty(), b -> {
            pending = pending.nextDuration(); refresh();
        }).bounds(x, y + 24, 220, 20).build());
        walls = addRenderableWidget(Button.builder(Component.empty(), b -> {
            pending = pending.toggleWalls(); refresh();
        }).bounds(x, y + 48, 220, 20).build());
        addRenderableWidget(Button.builder(Component.literal("Defaults"), b -> {
            pending = LocatorSettings.DEFAULT; refresh();
        }).bounds(x, y + 80, 72, 20).build());
        addRenderableWidget(Button.builder(Component.literal("Save"), b -> {
            try { locator.applySettings(pending); onClose();
                if (minecraft.player != null)
                    minecraft.player.displayClientMessage(Component.literal("Locator settings saved. Start a new search."), true);
            }
            catch (IOException e) { status = "Unable to save settings. Changes not applied."; }
        }).bounds(x + 74, y + 80, 72, 20).build());
        addRenderableWidget(Button.builder(Component.literal("Cancel"), b -> onClose())
            .bounds(x + 148, y + 80, 72, 20).build());
        refresh();
    }

    private void refresh() {
        radius.setMessage(Component.literal("Search radius: " + pending.radius() + " blocks"));
        duration.setMessage(Component.literal("Highlight duration: " + pending.seconds() + " seconds"));
        walls.setMessage(Component.literal("Through-wall outlines: " + (pending.throughWalls() ? "ON" : "OFF")));
        status = "";
    }

    @Override public void render(GuiGraphics graphics, int mouseX, int mouseY, float partialTick) {
        super.render(graphics, mouseX, mouseY, partialTick);
        int center = width / 2;
        int y = height / 2 - 55;
        graphics.drawCenteredString(font, title, center, Math.max(4, y - 36), 0xffffff);
        graphics.drawCenteredString(font, "Larger ranges take longer. Loaded client data only.", center, y - 20, 0xcccccc);
        graphics.drawCenteredString(font, "Through-wall outlines: only where server rules permit.", center, y + 105, 0xffcc77);
        graphics.drawCenteredString(font, status, center, y + 118, 0xff7777);
    }

    @Override public void onClose() { minecraft.setScreen(parent); }
    @Override public boolean isPauseScreen() { return false; }
}
