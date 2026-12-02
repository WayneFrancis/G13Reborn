package io.github.waynefrancis.g13companion.mixin;

import io.github.waynefrancis.g13companion.HeldInputOverlay;
import io.github.waynefrancis.g13companion.ModActionPolicy;
import net.minecraft.client.KeyMapping;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfoReturnable;

/** Add joystick state only to a false native result; leave all native input intact. */
@Mixin(KeyMapping.class)
public abstract class KeyMappingHeldMixin {
    @Inject(method = "isDown()Z", at = @At("RETURN"), cancellable = true, require = 1)
    private void g13companion$mergeHeld(CallbackInfoReturnable<Boolean> cir) {
        if (!cir.getReturnValueZ() && HeldInputOverlay.isHeld((KeyMapping)(Object)this))
            cir.setReturnValue(true);
    }

    // Iron Jetpacks selects vanilla Jump/Sneak when these dedicated keys
    // are unbound. Present a virtual binding only for the active held tick.
    // Never mutate the saved keyboard binding or global key map.
    @Inject(method = "isUnbound()Z", at = @At("RETURN"), cancellable = true, require = 1)
    private void g13companion$virtualBinding(CallbackInfoReturnable<Boolean> cir) {
        KeyMapping mapping = (KeyMapping)(Object)this;
        if (cir.getReturnValueZ() && ModActionPolicy.autoHold(mapping.getName()) &&
            HeldInputOverlay.isHeld(mapping))
            cir.setReturnValue(false);
    }
}
