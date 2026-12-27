package com.mintserver.imagerotate.listener;

import com.mintserver.imagerotate.selection.SelectionService;
import org.bukkit.entity.Entity;
import org.bukkit.entity.ItemFrame;
import org.bukkit.entity.Player;
import org.bukkit.inventory.EquipmentSlot;
import org.bukkit.inventory.ItemStack;

import java.util.Objects;
import java.util.function.Predicate;

/** Maps actual Bukkit interaction events to the two selection operations. */
public final class WandClickProcessor {
    private final SelectionService selections;
    private final Predicate<ItemStack> isSelectionWand;

    public WandClickProcessor(SelectionService selections, Predicate<ItemStack> isSelectionWand) {
        this.selections = Objects.requireNonNull(selections, "selections");
        this.isSelectionWand = Objects.requireNonNull(isSelectionWand, "isSelectionWand");
    }

    /** Left-click on an item frame always means POS1. */
    public boolean handleLeftClick(Player player, Entity clickedEntity) {
        if (!(clickedEntity instanceof ItemFrame frame) || !isWandInMainHand(player)) {
            return false;
        }
        SelectionService.SelectionResult result = selections.setPos1(player, frame);
        player.sendMessage(result.message());
        return true;
    }

    /** Main-hand right-click on an item frame always means POS2. */
    public boolean handleRightClick(Player player, Entity clickedEntity, EquipmentSlot hand) {
        if (hand != EquipmentSlot.HAND || !(clickedEntity instanceof ItemFrame frame) || !isWandInMainHand(player)) {
            return false;
        }
        SelectionService.SelectionResult result = selections.setPos2(player, frame);
        player.sendMessage(result.message());
        return true;
    }

    private boolean isWandInMainHand(Player player) {
        if (player == null || player.getInventory() == null) {
            return false;
        }
        ItemStack item = player.getInventory().getItemInMainHand();
        return item != null && isSelectionWand.test(item);
    }
}
