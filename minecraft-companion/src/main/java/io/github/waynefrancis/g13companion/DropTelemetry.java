package io.github.waynefrancis.g13companion;

import com.google.gson.Gson;
import net.minecraft.client.Minecraft;
import net.minecraft.client.multiplayer.ClientPacketListener;
import net.minecraft.core.registries.BuiltInRegistries;
import net.minecraft.world.item.ItemStack;
import java.nio.charset.StandardCharsets;
import java.util.UUID;

/** Game-thread observations only; the HTTP worker reads a bounded immutable journal copy. */
public final class DropTelemetry {
    private static final DropLedger LEDGER = new DropLedger();
    private static final Gson GSON = new Gson();
    private static ClientPacketListener connection;
    private static String world;
    private static String dimension;
    private static long nextSample;

    private DropTelemetry() {}
    static boolean allowed() { return LEDGER.allowed(); }
    static void grant() { LEDGER.grant(); nextSample = 0; }
    static void revoke() { LEDGER.revoke(); nextSample = 0; }
    static byte[] read(String stream, long after) {
        return GSON.toJson(LEDGER.read(stream, after)).getBytes(StandardCharsets.UTF_8);
    }

    private static DropLedger.Position current(Minecraft mc) {
        var now = mc.getConnection();
        if (mc.player == null || mc.level == null || now == null) {
            connection = null; world = null; dimension = null; return null;
        }
        if (connection != now || world == null) {
            connection = now; world = UUID.randomUUID().toString(); dimension = null;
        }
        return new DropLedger.Position(world, mc.level.dimension().location().toString(),
            mc.player.getX(), mc.player.getY(), mc.player.getZ(), System.currentTimeMillis());
    }

    static void tick(Minecraft mc) {
        if (!allowed()) { connection = null; world = null; dimension = null; return; }
        var p = current(mc);
        if (p == null) { LEDGER.position(null); nextSample = 0; return; }
        long now = System.nanoTime();
        if (!p.dimension().equals(dimension) || nextSample == 0 || now - nextSample >= 0) {
            dimension = p.dimension(); nextSample = now + 1_000_000_000L;
            LEDGER.position(p);
        }
    }

    /** A local user drop attempt, not proof of server acceptance or actual landing. */
    public static void record(ItemStack stack, int count, String source) {
        if (!allowed() || stack.isEmpty() || count <= 0) return;
        Minecraft mc = Minecraft.getInstance();
        if (!mc.isSameThread() || mc.player == null || mc.player.isSpectator()) return;
        var at = current(mc);
        if (at == null) return;
        String item = BuiltInRegistries.ITEM.getKey(stack.getItem()).toString();
        String name = stack.getHoverName().getString().replaceAll("[\\p{Cntrl}]", " ").trim();
        if (name.isEmpty()) name = item;
        if (name.length() > 256) name = name.substring(0,256);
        if (item.length() > 256) return;
        LEDGER.add(at, item, name, Math.min(count, stack.getCount()), source);
    }
}
