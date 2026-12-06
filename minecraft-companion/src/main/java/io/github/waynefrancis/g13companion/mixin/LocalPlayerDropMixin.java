package io.github.waynefrancis.g13companion.mixin;

import io.github.waynefrancis.g13companion.DropTelemetry;
import net.minecraft.client.player.LocalPlayer;
import net.minecraft.world.item.ItemStack;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfoReturnable;

@Mixin(LocalPlayer.class)
public abstract class LocalPlayerDropMixin {
    @Inject(method = "drop(Z)Z", at = @At("HEAD"), require = 0)
    private void g13companion$recordDrop(boolean all, CallbackInfoReturnable<Boolean> cir) {
        LocalPlayer player = (LocalPlayer)(Object)this;
        ItemStack stack = player.getMainHandItem();
        DropTelemetry.record(stack, all ? stack.getCount() : 1, "held");
    }
}
