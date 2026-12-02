package io.github.waynefrancis.g13companion.mixin;

import io.github.waynefrancis.g13companion.HeldInputOverlay;
import net.minecraft.client.KeyMapping;
import net.minecraft.client.ToggleKeyMapping;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfoReturnable;

/** NeoForge 21.1 overrides isDown in ToggleKeyMapping. Merge the same
 * momentary joystick overlay at that return without touching toggle state. */
@Mixin(ToggleKeyMapping.class)
public abstract class ToggleKeyMappingHeldMixin {
    @Inject(method = "isDown()Z", at = @At("RETURN"), cancellable = true, require = 1)
    private void g13companion$mergeToggleHeld(CallbackInfoReturnable<Boolean> cir) {
        if (!cir.getReturnValueZ() && HeldInputOverlay.isHeld((KeyMapping)(Object)this))
            cir.setReturnValue(true);
    }
}
