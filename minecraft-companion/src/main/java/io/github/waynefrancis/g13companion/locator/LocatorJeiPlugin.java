package io.github.waynefrancis.g13companion.locator;

import mezz.jei.api.IModPlugin;
import mezz.jei.api.JeiPlugin;
import mezz.jei.api.runtime.IJeiRuntime;
import net.minecraft.resources.ResourceLocation;
import net.minecraft.world.item.ItemStack;

/** Discovered by JEI only. No mod constructor or core locator links this class. */
@JeiPlugin
public final class LocatorJeiPlugin implements IModPlugin {
    @Override
    public ResourceLocation getPluginUid() {
        return ResourceLocation.fromNamespaceAndPath("g13companion", "locator");
    }

    @Override
    public void onRuntimeAvailable(IJeiRuntime runtime) {
        LocatorHover.install(() -> {
            var list = runtime.getIngredientListOverlay();
            if (list.isListDisplayed()) {
                var ingredient = list.getIngredientUnderMouse();
                if (ingredient.isPresent())
                    return LocatorHover.Selection.of(ingredient.get().getItemStack().orElse(ItemStack.EMPTY));
            }
            var bookmarks = runtime.getBookmarkOverlay();
            var ingredient = bookmarks.getIngredientUnderMouse();
            if (ingredient.isPresent())
                return LocatorHover.Selection.of(ingredient.get().getItemStack().orElse(ItemStack.EMPTY));
            return LocatorHover.Selection.none();
        });
    }

    @Override
    public void onRuntimeUnavailable() {
        LocatorHover.remove();
    }
}
