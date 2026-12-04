package io.github.waynefrancis.g13companion.mixin;

import io.github.waynefrancis.g13companion.AnalogMovementOverlay;
import net.minecraft.client.player.Input;
import net.minecraft.client.player.KeyboardInput;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

@Mixin(KeyboardInput.class)
public abstract class KeyboardInputAnalogMixin {
    @Inject(method = "tick(ZF)V", at = @At("RETURN"), require = 1)
    private void g13companion$analogMovement(boolean slowDown, float multiplier, CallbackInfo ci) {
        AnalogMovementOverlay.merge((Input)(Object)this, slowDown, multiplier);
    }
}
