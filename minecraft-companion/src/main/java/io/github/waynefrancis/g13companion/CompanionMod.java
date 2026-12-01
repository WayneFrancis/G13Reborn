package io.github.waynefrancis.g13companion;

import com.google.gson.*;
import net.minecraft.SharedConstants;
import net.minecraft.client.KeyMapping;
import net.minecraft.client.Minecraft;
import net.minecraft.client.resources.language.I18n;
import net.neoforged.api.distmarker.Dist;
import net.neoforged.fml.ModContainer;
import net.neoforged.fml.ModList;
import net.neoforged.fml.common.Mod;
import net.neoforged.neoforge.client.gui.IConfigScreenFactory;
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
    private LocalActionServer server;
    private final String version;

    public CompanionMod(ModContainer container) {
        version = container.getModInfo().getVersion().toString();
        container.registerExtensionPoint(IConfigScreenFactory.class,
            (mc, parent) -> new PairingScreen(parent, this));
        NeoForge.EVENT_BUS.addListener(this::shutdown);
    }

    private void shutdown(GameShuttingDownEvent event) { stop(); }

    LocalActionServer server() { return server != null && server.running() ? server : null; }

    void start() throws IOException {
        stop();
        Minecraft client = Minecraft.getInstance();
        server = new LocalActionServer(() -> requestSnapshot(client));
    }

    void stop() {
        if (server != null) { server.close(); server = null; }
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
            var modifier = mapping.getKeyModifier();
            row.addProperty("modifier", modifier == null ? "unknown" :
                modifier == KeyModifier.NONE ? "" : field(modifier.name(), 128, false));
            var context = mapping.getKeyConflictContext();
            row.addProperty("context", context instanceof KeyConflictContext known
                ? known.name().toLowerCase(Locale.ROOT) : "unknown");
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
