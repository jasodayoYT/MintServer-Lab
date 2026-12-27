package com.mintserver.imagerotate.listener;

import org.bukkit.event.EventHandler;
import org.bukkit.event.EventPriority;
import org.bukkit.event.Listener;
import org.bukkit.event.entity.EntityDamageByEntityEvent;
import org.bukkit.event.player.PlayerInteractEntityEvent;

public final class WandSelectionListener implements Listener {
    private final WandClickProcessor processor;

    public WandSelectionListener(WandClickProcessor processor) {
        this.processor = processor;
    }

    /** PlayerInteractEntityEvent also covers PlayerInteractAtEntityEvent. */
    @EventHandler(priority = EventPriority.HIGHEST, ignoreCancelled = false)
    public void onRightClick(PlayerInteractEntityEvent event) {
        if (processor.handleRightClick(event.getPlayer(), event.getRightClicked(), event.getHand())) {
            // Do not rotate a map or manipulate the frame after a selection click.
            event.setCancelled(true);
        }
    }

    /** EntityDamageByEntityEvent is the Bukkit event for a direct left-click hit. */
    @EventHandler(priority = EventPriority.HIGHEST, ignoreCancelled = false)
    public void onLeftClick(EntityDamageByEntityEvent event) {
        if (event.getDamager() instanceof org.bukkit.entity.Player player
                && processor.handleLeftClick(player, event.getEntity())) {
            // Prevent damage/breaking of the selected item frame.
            event.setCancelled(true);
        }
    }
}
