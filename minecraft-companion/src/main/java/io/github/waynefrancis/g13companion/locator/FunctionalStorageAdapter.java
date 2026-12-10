package io.github.waynefrancis.g13companion.locator;

import com.mojang.logging.LogUtils;
import net.minecraft.core.registries.BuiltInRegistries;
import net.minecraft.world.level.block.entity.BlockEntity;
import net.neoforged.neoforge.items.IItemHandler;
import java.lang.reflect.Method;
import java.util.*;

/** Read only the client-side drawer data used by Functional Storage's
 * own renderer. No capabilities, packet requests or inventory mutations.
 */
final class FunctionalStorageAdapter {
    private static final String TILE = "com.buuz135.functionalstorage.block.tile.";
    private record Access(String layout, int forms, Method storage, Method creative) {}
    private static boolean warned;
    private FunctionalStorageAdapter() {}

    private static final ClassValue<Optional<Access>> ACCESS = new ClassValue<>() {
        @Override protected Optional<Access> computeValue(Class<?> type) {
            String layout;
            int forms;
            switch (type.getName()) {
                case TILE+"DrawerTile", TILE+"FramedDrawerTile" -> { layout="drawer"; forms=0; }
                case TILE+"CompactingDrawerTile", TILE+"CompactingFramedDrawerTile" -> { layout="compacting"; forms=3; }
                case TILE+"SimpleCompactingDrawerTile", TILE+"FramedSimpleCompactingDrawerTile" -> { layout="compacting"; forms=2; }
                default -> { return Optional.empty(); }
            }
            try {
                return Optional.of(new Access("functional:"+layout, forms, type.getMethod("getStorage"),
                    type.getMethod("isCreative")));
            } catch (ReflectiveOperationException | LinkageError | RuntimeException e) {
                warn(e); return Optional.empty();
            }
        }
    };

    private static void warn(Throwable e) {
        if (!warned) {
            warned=true;
            LogUtils.getLogger().warn("G13Reborn storage: unsupported Functional Storage drawer API; skipping observation",e);
        }
    }

    static String layout(BlockEntity tile) {
        if (tile == null || tile.isRemoved() || tile.getLevel() == null || !tile.getLevel().isClientSide()) return null;
        return ACCESS.get(tile.getClass()).map(Access::layout).orElse(null);
    }

    /** null = unknown/unusable; empty map = observed no finite stored items. */
    static Map<String,Long> counts(BlockEntity tile) {
        if (layout(tile)==null) return null;
        try {
            var a=ACCESS.get(tile.getClass()).orElseThrow();
            if ((boolean)a.creative().invoke(tile)) return Map.of();
            if (!(a.storage().invoke(tile) instanceof IItemHandler handler)) return null;
            int n=handler.getSlots();
            // A void upgrade can add one empty sink slot. Renderer uses
            // getStackInSlot, not templates, capacity or upgrade inventory.
            if (!StorageIndex.validDrawerSlots(a.forms(),n)) return null;
            Map<String,Long> counts=new HashMap<>();
            int limit=a.forms()==0?n:a.forms();
            for (int i=0;i<limit;i++) {
                var stack=handler.getStackInSlot(i);
                if (stack==null) return null;
                if (!stack.isEmpty()) StorageIndex.addDrawerCount(counts,
                    BuiltInRegistries.ITEM.getKey(stack.getItem()).toString(),stack.getCount(),a.forms()!=0);
            }
            return counts;
        } catch (ReflectiveOperationException | LinkageError | RuntimeException e) {
            warn(e); return null;
        }
    }
}
