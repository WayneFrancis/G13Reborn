package io.github.waynefrancis.g13companion;

import net.minecraft.client.KeyMapping;
import net.minecraft.client.Minecraft;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.item.ItemStack;
import net.neoforged.fml.ModList;
import java.lang.reflect.Method;
import java.lang.reflect.Modifier;

/**
 * Optional, narrowly scoped compatibility with the Iron Jetpacks 1.21 handler.
 * Uses the mod's normal input handler (including its own network handling);
 * never posts a synthetic input event or creates a network packet itself.
 */
final class IronJetpacksClickAdapter {
    private static final String PREFIX = "com.blakebr0.ironjetpacks.";
    private static Method equipped, handle;
    private static Class<?> jetpackType;

    private IronJetpacksClickAdapter() {}

    private static void resolve() throws ReflectiveOperationException {
        if (handle != null) return;
        if (!ModList.get().isLoaded("ironjetpacks"))
            throw new IllegalStateException("Iron Jetpacks is not loaded");
        Class<?> utils = Class.forName(PREFIX + "util.JetpackUtils");
        Class<?> item = Class.forName(PREFIX + "item.JetpackItem");
        Class<?> handler = Class.forName(PREFIX + "client.handler.KeybindHandler");
        Method get = utils.getMethod("getEquippedJetpack", Player.class);
        Method call = handler.getDeclaredMethod("handleInput", Player.class, ItemStack.class);
        if (!Modifier.isStatic(get.getModifiers()) || get.getReturnType() != ItemStack.class ||
            !Modifier.isStatic(call.getModifiers()) || call.getReturnType() != void.class ||
            !call.trySetAccessible())
            throw new IllegalStateException("Unsupported Iron Jetpacks input handler");
        equipped = get;
        jetpackType = item;
        handle = call;
    }

    /** True only when the selected click was consumed. False means safe skip. */
    static boolean dispatch(Minecraft mc, KeyMapping target) {
        if (!mc.isSameThread() || mc.player == null || !ModActionPolicy.eventClick(target.getName()) ||
            target.clickCount != 0 || target.isDown()) return false;
        // The upstream handler checks all five of these mappings. Never let
        // our invocation consume a queued click for another action.
        for (String id : ModActionPolicy.eventIds()) {
            KeyMapping other = InventoryButtonTrial.findUnique(mc, id);
            if (other == null) throw new IllegalStateException("Missing Iron Jetpacks action: " + id);
            if (other.clickCount != 0) return false;
        }
        try {
            resolve();
            ItemStack stack = (ItemStack) equipped.invoke(null, mc.player);
            if (stack == null || stack.isEmpty() || !jetpackType.isInstance(stack.getItem())) return false;
            target.clickCount++;
            try {
                handle.invoke(null, mc.player, stack);
                if (target.clickCount != 0)
                    throw new IllegalStateException("Iron Jetpacks did not consume selected click");
                return true;
            } finally {
                // No deferred or stuck click on failure.
                if (target.clickCount > 0) target.clickCount--;
            }
        } catch (ReflectiveOperationException | LinkageError e) {
            Throwable cause = e instanceof java.lang.reflect.InvocationTargetException invocation &&
                invocation.getCause() != null ? invocation.getCause() : e;
            throw new IllegalStateException("Iron Jetpacks adapter: " + cause.getClass().getSimpleName(), cause);
        }
    }
}
