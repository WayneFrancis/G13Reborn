package io.github.waynefrancis.g13companion.mixin;

import io.github.waynefrancis.g13companion.locator.ClientStorage;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.inventory.AbstractContainerMenu;
import net.minecraft.world.item.ItemStack;
import java.util.List;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

@Mixin(AbstractContainerMenu.class)
public abstract class StorageMenuMixin {
    @Inject(method="initializeContents", at=@At("RETURN"), require=0)
    private void g13companion$contents(int state, List<ItemStack> items, ItemStack carried, CallbackInfo ci) {
        ClientStorage.initialized((AbstractContainerMenu)(Object)this,items.size());
    }
    @Inject(method="removed", at=@At("HEAD"), require=0)
    private void g13companion$removed(Player player, CallbackInfo ci) {
        // Integrated server uses this class too. Do not access client state
        // from its thread; the observer checks Minecraft.isSameThread().
        ClientStorage.closing((AbstractContainerMenu)(Object)this);
    }
}
