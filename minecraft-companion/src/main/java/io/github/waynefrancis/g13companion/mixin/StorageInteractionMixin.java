package io.github.waynefrancis.g13companion.mixin;

import io.github.waynefrancis.g13companion.locator.ClientStorage;
import net.minecraft.client.multiplayer.MultiPlayerGameMode;
import net.minecraft.client.player.LocalPlayer;
import net.minecraft.world.InteractionHand;
import net.minecraft.world.InteractionResult;
import net.minecraft.world.phys.BlockHitResult;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfoReturnable;

@Mixin(MultiPlayerGameMode.class)
public abstract class StorageInteractionMixin {
    @Inject(method="useItemOn", at=@At("HEAD"), require=0)
    private void g13companion$begin(LocalPlayer player, InteractionHand hand, BlockHitResult hit,
            CallbackInfoReturnable<InteractionResult> cir) {
        ClientStorage.interactionStarted();
    }
    @Inject(method="useItemOn", at=@At("RETURN"), require=0)
    private void g13companion$used(LocalPlayer player, InteractionHand hand, BlockHitResult hit,
            CallbackInfoReturnable<InteractionResult> cir) {
        if (cir.getReturnValue().consumesAction()) ClientStorage.interacted(hit.getBlockPos());
    }
}
