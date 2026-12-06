package io.github.waynefrancis.g13companion.mixin;

import io.github.waynefrancis.g13companion.DropTelemetry;
import net.minecraft.client.multiplayer.MultiPlayerGameMode;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.inventory.ClickType;
import net.minecraft.world.item.ItemStack;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

@Mixin(MultiPlayerGameMode.class)
public abstract class InventoryDropMixin {
    @Inject(method = "handleInventoryMouseClick", at = @At("HEAD"), require = 0)
    private void g13companion$recordInventoryDrop(int container, int slot, int button,
            ClickType type, Player player, CallbackInfo ci) {
        if (player.containerMenu.containerId != container || (button != 0 && button != 1)) return;
        if (type == ClickType.THROW && slot >= 0 && slot < player.containerMenu.slots.size()) {
            var selected = player.containerMenu.getSlot(slot);
            if (!selected.mayPickup(player)) return;
            ItemStack stack = selected.getItem();
            DropTelemetry.record(stack, button == 0 ? 1 : stack.getCount(), "slot");
        } else if (type == ClickType.PICKUP && slot == -999) {
            ItemStack stack = player.containerMenu.getCarried();
            DropTelemetry.record(stack, button == 0 ? stack.getCount() : 1, "cursor");
        }
    }
}
