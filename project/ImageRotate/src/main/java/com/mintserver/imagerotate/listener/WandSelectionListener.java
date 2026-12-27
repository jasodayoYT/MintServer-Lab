package com.mintserver.imagerotate.listener;

import org.bukkit.event.EventHandler;
import org.bukkit.event.EventPriority;
import org.bukkit.event.Listener;
import org.bukkit.event.entity.EntityDamageByEntityEvent;
import org.bukkit.event.player.PlayerInteractAtEntityEvent;
import org.bukkit.event.player.PlayerInteractEntityEvent;

public final class WandSelectionListener implements Listener {
    private final WandClickProcessor processor;

    public WandSelectionListener(WandClickProcessor processor) {
        this.processor = processor;
    }

    /**
     * Handles the general right-click event. Paper versions may route positional
     * interactions through PlayerInteractAtEntityEvent, which has its own handler list.
     */
    @EventHandler(priority = EventPriority.HIGHEST, ignoreCancelled = false)
    public void onRightClick(PlayerInteractEntityEvent event) {
        // Avoid processing the same subclass through this parent handler if a server
        // dispatches inherited handlers as well as the subclass's own handler list.
        if (event instanceof PlayerInteractAtEntityEvent) {
            return;
        }
        if (processor.handleRightClick(event.getPlayer(), event.getRightClicked(), event.getHand())) {
            event.setCancelled(true);
        }
    }

    /** Explicit listener for Paper's positional right-click event. */
    @EventHandler(priority = EventPriority.HIGHEST, ignoreCancelled = false)
    public void onRightClickAtEntity(PlayerInteractAtEntityEvent event) {
        if (processor.handleRightClick(event.getPlayer(), event.getRightClicked(), event.getHand())) {
            event.setCancelled(true);
        }
    }

    /** EntityDamageByEntityEvent is Bukkit's direct left-click hit event. */
    @EventHandler(priority = EventPriority.HIGHEST, ignoreCancelled = false)
    public void onLeftClick(EntityDamageByEntityEvent event) {
        if (event.getDamager() instanceof org.bukkit.entity.Player player
                && processor.handleLeftClick(player, event.getEntity())) {
            // Prevent damage/breaking of the selected item frame.
            event.setCancelled(true);
        }
    }
}
