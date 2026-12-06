package io.github.waynefrancis.g13companion.locator;

import com.mojang.logging.LogUtils;
import net.minecraft.world.item.ItemStack;
import java.util.Objects;
import java.util.function.Supplier;

/** The core locator never links JEI classes. Its optional plugin supplies a
 * synchronous query for the current mouse position only while JEI is available.
 */
public final class LocatorHover {
    public record Selection(boolean present, ItemStack stack) {
        public Selection {
            Objects.requireNonNull(stack);
        }
        public static Selection none() { return new Selection(false, ItemStack.EMPTY); }
        public static Selection of(ItemStack stack) { return new Selection(true, stack.copy()); }
    }

    private static volatile Supplier<Selection> overlay;
    private LocatorHover() {}

    static void install(Supplier<Selection> query) { overlay = query; }
    static void remove() { overlay = null; }

    static ItemStack select(Supplier<ItemStack> inventory) {
        var query = overlay;
        if (query != null) {
            try {
                Selection hovered = query.get();
                // Non-item ingredients (e.g. fluids) are explicitly empty;
                // never fall through to a hidden inventory slot beneath them.
                if (hovered.present()) return hovered.stack();
            } catch (RuntimeException | LinkageError e) {
                if (overlay == query) overlay = null;
                LogUtils.getLogger().warn("G13Reborn locator: JEI hover unavailable; using inventory slots", e);
            }
        }
        return inventory.get();
    }
}
