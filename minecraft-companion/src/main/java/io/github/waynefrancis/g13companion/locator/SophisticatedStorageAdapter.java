package io.github.waynefrancis.g13companion.locator;

import com.mojang.logging.LogUtils;
import net.minecraft.client.Minecraft;
import net.minecraft.core.BlockPos;
import net.minecraft.world.inventory.AbstractContainerMenu;
import net.minecraft.world.inventory.Slot;
import net.minecraft.world.level.block.Block;
import java.lang.reflect.Method;
import java.util.Optional;

/** Optional 1.21.1 Sophisticated Storage/Core bridge. No class loading or
 * dependency on the mods when absent. Exact menu and block classes only;
 * public read-only methods, and no access to unopened inventory handlers.
 */
final class SophisticatedStorageAdapter {
    private static final String STORAGE = "net.p3pp3rf1y.sophisticatedstorage.";
    private static final String CORE = "net.p3pp3rf1y.sophisticatedcore.";
    private static final String MENU = STORAGE + "common.gui.StorageContainerMenu";
    private static final String SLOT = CORE + "common.gui.StorageInventorySlot";
    private static boolean warned;
    private SophisticatedStorageAdapter() {}

    static boolean chest(Block block) {
        return block.getClass().getName().equals(STORAGE + "block.ChestBlock");
    }
    static boolean barrel(Block block) {
        return block.getClass().getName().equals(STORAGE + "block.BarrelBlock");
    }
    static boolean location(StorageIndex.Location loc) {
        return loc.kind().startsWith("sophisticatedstorage:") &&
            loc.layout().startsWith("sophisticated:");
    }
    private record Methods(Method position, Method storageCount, Method totalCount, Method linkedGroup) {}
    private static Method optional(Class<?> type, String name) {
        try { return type.getMethod(name); }
        catch (NoSuchMethodException ignored) { return null; }
    }
    private static final ClassValue<Optional<Methods>> MENU_METHODS = new ClassValue<>() {
        @Override protected Optional<Methods> computeValue(Class<?> type) {
            if (!type.getName().equals(MENU)) return Optional.empty();
            try {
                return Optional.of(new Methods(type.getMethod("getBlockPosition"),
                    type.getMethod("getNumberOfStorageInventorySlots"),
                    type.getMethod("getTotalSlotsNumber"), optional(type,"getLinkedStorageGroupId")));
            } catch (ReflectiveOperationException | LinkageError | RuntimeException e) {
                warn(e); return Optional.empty();
            }
        }
    };
    private static final ClassValue<Optional<Method>> SLOT_METHODS = new ClassValue<>() {
        @Override protected Optional<Method> computeValue(Class<?> type) {
            for (Class<?> parent=type; parent!=null; parent=parent.getSuperclass()) {
                if (parent.getName().equals(SLOT)) {
                    try { return Optional.of(parent.getMethod("isInfinite")); }
                    catch (ReflectiveOperationException | LinkageError | RuntimeException e) {
                        warn(e); return Optional.empty();
                    }
                }
            }
            return Optional.empty();
        }
    };
    private static void warn(Throwable e) {
        if (warned) return;
        warned = true;
        LogUtils.getLogger().warn("G13Reborn storage: unsupported Sophisticated Storage API; skipping incompatible menu",e);
    }

    static int storageSlots(StorageIndex.Location loc, AbstractContainerMenu menu, int received) {
        if (!location(loc)) return 0;
        try {
            var methods = MENU_METHODS.get(menu.getClass());
            if (methods.isEmpty()) return 0;
            var m = methods.get();
            Object value = m.position().invoke(menu);
            if (!(value instanceof Optional<?> p) || !(p.orElse(null) instanceof BlockPos at) ||
                !loc.contains(new LocatorSearch.Cell(at.getX(),at.getY(),at.getZ()))) return 0;
            // A linked storage group is a shared/remote inventory, not proof
            // that items physically reside in this chest. Skip such menus.
            if (m.linkedGroup()!=null) {
                Object group=m.linkedGroup().invoke(menu);
                if (!(group instanceof Optional<?> g) || g.isPresent()) return 0;
            }
            int n = (int)m.storageCount().invoke(menu);
            int total = (int)m.totalCount().invoke(menu);
            if (!StorageIndex.validSophisticatedLayout(n,menu.slots.size(),total,received)) return 0;
            for (int i=0;i<n;i++) {
                if (SLOT_METHODS.get(menu.getSlot(i).getClass()).isEmpty()) return 0;
            }
            return n;
        } catch (ReflectiveOperationException | LinkageError | RuntimeException e) {
            warn(e); return 0;
        }
    }

    /** Infinite slots do not have an ordinary finite quantity. Skip these
     * rather than interpreting their sentinel count as real inventory.
     * null means the slot API failed: reject the whole snapshot.
     */
    static Boolean finite(Slot slot) {
        try {
            var method = SLOT_METHODS.get(slot.getClass());
            return method.isPresent() ? !(boolean)method.get().invoke(slot) : null;
        } catch (ReflectiveOperationException | LinkageError | RuntimeException e) {
            warn(e); return null;
        }
    }
}
