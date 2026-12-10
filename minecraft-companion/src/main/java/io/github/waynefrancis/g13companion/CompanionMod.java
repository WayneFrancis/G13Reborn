package io.github.waynefrancis.g13companion;

import com.google.gson.*;
import com.mojang.blaze3d.platform.InputConstants;
import net.minecraft.SharedConstants;
import net.minecraft.client.KeyMapping;
import net.minecraft.client.Minecraft;
import net.minecraft.client.resources.language.I18n;
import net.neoforged.api.distmarker.Dist;
import net.neoforged.bus.api.EventPriority;
import net.neoforged.bus.api.IEventBus;
import io.github.waynefrancis.g13companion.locator.ClientLocator;
import net.neoforged.fml.ModContainer;
import net.neoforged.fml.ModList;
import net.neoforged.fml.common.Mod;
import net.neoforged.neoforge.client.gui.IConfigScreenFactory;
import net.neoforged.neoforge.client.event.ClientTickEvent;
import net.neoforged.neoforge.client.event.MovementInputUpdateEvent;
import net.minecraft.world.entity.ai.attributes.Attributes;
import net.neoforged.neoforge.client.settings.KeyConflictContext;
import net.neoforged.neoforge.client.settings.KeyModifier;
import net.neoforged.neoforge.common.NeoForge;
import net.neoforged.neoforge.event.GameShuttingDownEvent;

import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.util.*;
import java.util.concurrent.CompletableFuture;

@Mod(value = "g13companion", dist = Dist.CLIENT)
public final class CompanionMod {
    private volatile LocalActionServer server;
    private LocalActionServer joystickEditSession;
    private final String version;
    private final InventoryButtonTrial inventoryTrial = new InventoryButtonTrial();
    private final ClientLocator locator;

    public CompanionMod(ModContainer container, IEventBus modBus) {
        locator = new ClientLocator(modBus);
        version = container.getModInfo().getVersion().toString();
        container.registerExtensionPoint(IConfigScreenFactory.class,
            (mc, parent) -> new PairingScreen(parent, this));
        NeoForge.EVENT_BUS.addListener(this::shutdown);
        NeoForge.EVENT_BUS.addListener(EventPriority.HIGHEST, this::clientPreTick);
        NeoForge.EVENT_BUS.addListener(EventPriority.LOWEST, this::clientTick);
        NeoForge.EVENT_BUS.addListener(EventPriority.LOWEST, this::movementInput);
    }

    private void shutdown(GameShuttingDownEvent event) {
        io.github.waynefrancis.g13companion.locator.ClientStorage.shutdown();
        inventoryTrial.cancel("Game shutdown."); stop();
    }

    private void clientPreTick(ClientTickEvent.Pre event) {
        Minecraft client = Minecraft.getInstance();
        if (inventoryTrial.multi().managed().granted() && server() == null) revokeManaged();
        inventoryTrial.preTick(client);
    }
    private void clientTick(ClientTickEvent.Post event) {
        Minecraft mc = Minecraft.getInstance();
        inventoryTrial.postTick(mc);
        if (server() == null && DropTelemetry.allowed()) DropTelemetry.revoke();
        DropTelemetry.tick(mc);
    }

    private void movementInput(MovementInputUpdateEvent event) {
        Minecraft mc = Minecraft.getInstance();
        if (mc.player == null || event.getEntity() != mc.player) return;
        AnalogMovementOverlay.merge(event.getInput(), mc.player.isMovingSlowly(),
            (float)mc.player.getAttributeValue(Attributes.SNEAKING_SPEED));
    }

    InventoryButtonTrial inventoryTrial() { return inventoryTrial; }
    ClientLocator locator() { return locator; }

    LocalActionServer server() { return server != null && server.running() ? server : null; }

    void start() throws IOException {
        stop();
        Minecraft client = Minecraft.getInstance();
        server = new LocalActionServer(() -> requestSnapshot(client), (session, body) -> requestRebind(client, session, body),
            (session, body) -> requestJoystickSave(client, session, body),
            (session, body) -> requestJoystickActivation(client, session, body), DropTelemetry::read);
    }

    void stop() {
        revokeManaged();
        DropTelemetry.revoke();
        joystickEditSession = null;
        if (server != null) { server.close(); server = null; }
    }

    boolean telemetryAllowed() { return server() != null && DropTelemetry.allowed(); }

    void toggleTelemetry() {
        if (DropTelemetry.allowed()) DropTelemetry.revoke();
        else if (server() != null) DropTelemetry.grant();
    }

    boolean managedAllowed() { return server() != null && inventoryTrial.multi().managed().granted(); }

    void revokeManaged() {
        if (inventoryTrial.multi().managed().managed())
            inventoryTrial.cancel("Managed pairing permission revoked.");
        else inventoryTrial.multi().managed().revoke();
    }

    void toggleManaged() {
        Minecraft client = Minecraft.getInstance();
        if (managedAllowed()) revokeManaged();
        else if (server() != null && !inventoryTrial.armed() &&
            client.level == null && client.getConnection() == null && client.screen instanceof PairingScreen)
            inventoryTrial.multi().managed().grant();
    }

    boolean liveJoystickEditsEnabled() {
        return joystickEditSession != null && joystickEditSession == server();
    }

    void toggleLiveJoystickEdits() {
        Minecraft client = Minecraft.getInstance();
        if (liveJoystickEditsEnabled()) joystickEditSession = null;
        else if (client.level == null && client.getConnection() == null && client.screen instanceof PairingScreen)
            joystickEditSession = server();
    }

    private static boolean connectedWorld(Minecraft client) {
        return client.level != null && client.player != null && client.getConnection() != null;
    }

    private boolean joystickEditAllowed(Minecraft client) {
        return LiveJoystickEditGate.allows(server() != null, liveJoystickEditsEnabled(),
            editPermission(client).equals("enabled"), client.level != null, client.getConnection() != null,
            connectedWorld(client), !client.isWindowActive() || client.screen != null || client.isPaused())
            && (!inventoryTrial.armed() || inventoryTrial.multi().armed());
    }

    private CompletableFuture<byte[]> requestSnapshot(Minecraft client) {
        var future = new CompletableFuture<byte[]>();
        client.execute(() -> {
            if (future.isDone()) return;
            try { future.complete(snapshot(client)); }
            catch (RuntimeException e) { future.completeExceptionally(e); }
        });
        return future;
    }

    private CompletableFuture<Integer> requestRebind(Minecraft client, LocalActionServer session, byte[] body) {
        var future = new CompletableFuture<Integer>();
        // The accepting listener supplies its own identity, not the mutable
        // current server field. A stale request cannot inherit a new pairing.
        client.execute(() -> {
            if (future.isDone()) return;
            try {
                if (session == null || server != session || !session.running() ||
                    !editPermission(client).equals("enabled")) {
                    future.complete(403); return;
                }
                var request = RebindRequest.parse(body);
                KeyMapping selected = null;
                var mappings = client.options.keyMappings;
                for (KeyMapping mapping : mappings) {
                    if (!mapping.getName().equals(request.id())) continue;
                    if (selected != null) { future.complete(409); return; }
                    selected = mapping;
                }
                if (selected == null || selected.getKeyModifier() != KeyModifier.NONE ||
                    !input(selected).equals(request.expected())) {
                    future.complete(409); return;
                }
                // Legacy requests require unique old/new keys. New requests
                // explicitly confirm the exact set of shared inputs displayed
                // by the desktop. Never change any of the other mappings.
                var shared = new ArrayList<String>();
                for (KeyMapping mapping : mappings) {
                    if (mapping == selected || mapping.isUnbound()) continue;
                    String key = input(mapping);
                    if (key.equals(request.expected()) || key.equals(request.replacement()))
                        shared.add(field(mapping.getName(), 512, false) + "\t" + key +
                            "\t" + modifier(mapping) + "\t" + context(mapping));
                }
                if (!request.permits(shared)) { future.complete(409); return; }
                InputConstants.Key replacement = request.replacement().isEmpty() ?
                    InputConstants.UNKNOWN : InputConstants.getKey(request.replacement());
                if (!request.replacement().isEmpty() && !replacement.getName().equals(request.replacement())) {
                    future.complete(400); return;
                }
                if (future.isDone() || !session.running()) return;
                // No simulated press. Use the same mapping API as the game and
                // save through Options; no external options.txt writes.
                var old = selected.getKey();
                try {
                    selected.setKeyModifierAndCode(KeyModifier.NONE, replacement);
                    KeyMapping.resetMapping();
                    client.options.save();
                } catch (RuntimeException e) {
                    selected.setKeyModifierAndCode(KeyModifier.NONE, old);
                    KeyMapping.resetMapping();
                    throw e;
                }
                future.complete(200);
            } catch (IllegalArgumentException e) { future.complete(400); }
            catch (RuntimeException e) { future.completeExceptionally(e); }
        });
        return future;
    }

    private CompletableFuture<Integer> requestJoystickSave(Minecraft client, LocalActionServer session, byte[] body) {
        var future = new CompletableFuture<Integer>();
        client.execute(() -> {
            if (future.isDone()) return;
            try {
                if (server != session || !session.running() || !joystickEditAllowed(client)) {
                    future.complete(403); return;
                }
                future.complete(LiveJoystickBindings.save(client, inventoryTrial.multi(), body));
            } catch (IOException | RuntimeException e) { future.completeExceptionally(e); }
        });
        return future;
    }

    private CompletableFuture<Integer> requestJoystickActivation(Minecraft client, LocalActionServer session, byte[] body) {
        var future = new CompletableFuture<Integer>();
        client.execute(() -> {
            if (future.isDone()) return;
            try {
                if (server != session || !session.running()) {
                    future.complete(403); return;
                }
                String command = new String(body, java.nio.charset.StandardCharsets.US_ASCII);
                if (command.startsWith("managed-")) {
                    future.complete(LiveJoystickBindings.manage(client, inventoryTrial, command));
                    return;
                }
                if (!joystickEditAllowed(client)) { future.complete(403); return; }
                future.complete(LiveJoystickBindings.activate(client, inventoryTrial, body));
            } catch (IOException | RuntimeException e) { future.completeExceptionally(e); }
        });
        return future;
    }

    // Only called on the game thread. Reporting and enforcement use the same gate.
    private String editPermission(Minecraft client) {
        if (client.level != null || client.getConnection() != null) return "connected";
        if (!(client.screen instanceof PairingScreen screen)) return "screen_closed";
        if (!screen.editsAllowed()) return "disabled";
        return "enabled";
    }

    private static String input(KeyMapping mapping) {
        return mapping.isUnbound() ? "" : mapping.getKey().getName();
    }

    private static String modifier(KeyMapping mapping) {
        var modifier = mapping.getKeyModifier();
        return modifier == null ? "unknown" :
            modifier == KeyModifier.NONE ? "" : field(modifier.name(), 128, false);
    }

    private static String context(KeyMapping mapping) {
        var context = mapping.getKeyConflictContext();
        return context instanceof KeyConflictContext known
            ? known.name().toLowerCase(Locale.ROOT) : "unknown";
    }

    private byte[] snapshot(Minecraft client) {
        // Only invoked on the client game thread. Never mutate mappings or call Options.save().
        KeyMapping[] mappings = client.options.keyMappings;
        if (mappings.length > 10000) throw new IllegalStateException("Too many key mappings");
        JsonObject root = new JsonObject();
        root.addProperty("protocol", 1);
        root.addProperty("minecraftVersion", field(SharedConstants.getCurrentVersion().getName(), 100, false));
        String loader = ModList.get().getModContainerById("neoforge")
            .map(c -> c.getModInfo().getVersion().toString()).orElse("unknown");
        root.addProperty("loaderVersion", field(loader, 100, false));
        root.addProperty("companionVersion", field(version, 100, false));
        root.addProperty("editPermission", editPermission(client));
        root.addProperty("sharedConflictConfirmation", true);
        root.addProperty("joystickBindingEdits", true);
        root.addProperty("joystickEditAllowed", joystickEditAllowed(client));
        root.addProperty("liveJoystickEdits", true);
        root.addProperty("liveJoystickEditsEnabled", liveJoystickEditsEnabled());
        root.addProperty("joystickActivation", true);
        root.addProperty("analogArmOption", true);
        root.addProperty("managedActivation", true);
        root.addProperty("managedAllowed", managedAllowed());
        root.addProperty("managedArmed", inventoryTrial.multi().managed().managed());
        root.addProperty("managedActive", inventoryTrial.multi().managed().active(System.nanoTime()));
        root.addProperty("managedWorldReady", connectedWorld(client));
        root.addProperty("analogMovementEnabled", inventoryTrial.multi().armed() && inventoryTrial.multi().analogEnabled());
        root.addProperty("joystickTrialArmed", inventoryTrial.armed());
        root.addProperty("joystickTrialStatus", display(inventoryTrial.status(), "Unknown", 1024));
        root.add("joystickDevices", (client.level == null && client.getConnection() == null) || connectedWorld(client)
            ? LiveJoystickBindings.snapshot(client, inventoryTrial.multi()) : new JsonArray());
        JsonArray actions = new JsonArray();
        Set<String> ids = new HashSet<>();
        for (KeyMapping mapping : mappings) {
            String id = field(mapping.getName(), 512, false);
            if (!ids.add(id)) throw new IllegalStateException("Duplicate key mapping ID");
            JsonObject row = new JsonObject();
            row.addProperty("id", id);
            row.addProperty("description", display(I18n.get(id), id, 1024));
            row.addProperty("category", display(I18n.get(mapping.getCategory()), "unknown", 512));
            boolean bound = !mapping.isUnbound();
            row.addProperty("input", bound ? field(mapping.getKey().getName(), 512, false) : "");
            row.addProperty("modifier", modifier(mapping));
            row.addProperty("context", context(mapping));
            row.addProperty("bound", bound);
            actions.add(row);
        }
        root.add("actions", actions);
        byte[] body = root.toString().getBytes(StandardCharsets.UTF_8);
        if (body.length > LocalActionServer.MAX_BYTES) throw new IllegalStateException("Snapshot too large");
        return body;
    }

    private static String field(String value, int max, boolean empty) {
        if (value == null || value.length() > max || (!empty && value.isBlank()) ||
            value.chars().anyMatch(Character::isISOControl))
            throw new IllegalStateException("Invalid mapping metadata");
        return value;
    }

    private static String display(String value, String fallback, int max) {
        String cleaned = value == null ? "" : value.replaceAll("\\p{Cntrl}", " ").trim();
        if (cleaned.isBlank()) cleaned = fallback;
        return cleaned.length() > max ? cleaned.substring(0, max) : cleaned;
    }
}
