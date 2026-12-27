package com.mintserver.imagerotate;

import com.mintserver.imagerotate.selection.SelectionService;
import org.bukkit.event.EventHandler;
import org.bukkit.event.Listener;
import org.bukkit.event.player.PlayerQuitEvent;

public final class PlayerLifecycleListener implements Listener {
    private final SelectionService selections;

    public PlayerLifecycleListener(SelectionService selections) {
        this.selections = selections;
    }

    @EventHandler
    public void onQuit(PlayerQuitEvent event) {
        selections.clear(event.getPlayer().getUniqueId());
    }
}
