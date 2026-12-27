package com.mintserver.imagerotate.listener;

import com.mintserver.imagerotate.selection.SelectionService;
import org.bukkit.entity.ItemFrame;
import org.bukkit.entity.Player;
import org.bukkit.event.EventHandler;
import org.bukkit.event.entity.EntityDamageByEntityEvent;
import org.bukkit.event.player.PlayerInteractEntityEvent;
import org.bukkit.event.player.PlayerInteractAtEntityEvent;
import org.bukkit.inventory.EquipmentSlot;
import org.bukkit.inventory.ItemStack;
import org.bukkit.inventory.PlayerInventory;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

import static org.junit.jupiter.api.Assertions.*;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.*;

class WandSelectionListenerTest {
    private SelectionService selections;
    private WandSelectionListener listener;
    private Player player;
    private ItemFrame frame;

    @BeforeEach
    void setUp() {
        selections = mock(SelectionService.class);
        player = mock(Player.class);
        frame = mock(ItemFrame.class);
        PlayerInventory inventory = mock(PlayerInventory.class);
        when(player.getInventory()).thenReturn(inventory);
        when(inventory.getItemInMainHand()).thenReturn(mock(ItemStack.class));
        when(selections.setPos1(any(), any())).thenReturn(SelectionService.SelectionResult.success("POS1"));
        when(selections.setPos2(any(), any())).thenReturn(SelectionService.SelectionResult.success("POS2"));
        WandClickProcessor processor = new WandClickProcessor(selections, item -> true);
        listener = new WandSelectionListener(processor);
    }

    @Test
    void leftClickEventSetsPos1AndCancelsFrameDamage() {
        EntityDamageByEntityEvent event = mock(EntityDamageByEntityEvent.class);
        when(event.getDamager()).thenReturn(player);
        when(event.getEntity()).thenReturn(frame);

        listener.onLeftClick(event);

        verify(selections).setPos1(player, frame);
        verify(event).setCancelled(true);
        verify(selections, never()).setPos2(any(), any());
    }

    @Test
    void rightClickMainHandEventSetsPos2AndCancelsFrameInteraction() {
        PlayerInteractEntityEvent event = mock(PlayerInteractEntityEvent.class);
        when(event.getPlayer()).thenReturn(player);
        when(event.getRightClicked()).thenReturn(frame);
        when(event.getHand()).thenReturn(EquipmentSlot.HAND);

        listener.onRightClick(event);

        verify(selections).setPos2(player, frame);
        verify(event).setCancelled(true);
        verify(selections, never()).setPos1(any(), any());
    }

    @Test
    void rightClickAtEntityEventAlsoSetsPos2() {
        PlayerInteractAtEntityEvent event = mock(PlayerInteractAtEntityEvent.class);
        when(event.getPlayer()).thenReturn(player);
        when(event.getRightClicked()).thenReturn(frame);
        when(event.getHand()).thenReturn(EquipmentSlot.HAND);

        listener.onRightClickAtEntity(event);

        verify(selections).setPos2(player, frame);
        verify(event).setCancelled(true);
    }

    @Test
    void cancelledProtectionEventsAreStillHandledByTheSelectionListener() throws Exception {
        EventHandler left = WandSelectionListener.class
                .getMethod("onLeftClick", EntityDamageByEntityEvent.class)
                .getAnnotation(EventHandler.class);
        EventHandler right = WandSelectionListener.class
                .getMethod("onRightClick", PlayerInteractEntityEvent.class)
                .getAnnotation(EventHandler.class);
        EventHandler rightAt = WandSelectionListener.class
                .getMethod("onRightClickAtEntity", PlayerInteractAtEntityEvent.class)
                .getAnnotation(EventHandler.class);

        assertNotNull(left);
        assertNotNull(right);
        assertNotNull(rightAt);
        assertFalse(left.ignoreCancelled(), "保護プラグインがキャンセルした左クリックもPOS1として処理する");
        assertFalse(right.ignoreCancelled(), "保護プラグインがキャンセルした右クリックもPOS2として処理する");
        assertFalse(rightAt.ignoreCancelled(), "保護プラグインがキャンセルした位置付き右クリックもPOS2として処理する");
    }

    @Test
    void leftClickWithoutSelectionWandDoesNotConsumeTheEvent() {
        WandSelectionListener noWandListener = new WandSelectionListener(
                new WandClickProcessor(selections, item -> false));
        EntityDamageByEntityEvent event = mock(EntityDamageByEntityEvent.class);
        when(event.getDamager()).thenReturn(player);
        when(event.getEntity()).thenReturn(frame);

        noWandListener.onLeftClick(event);

        verify(selections, never()).setPos1(any(), any());
        verify(event, never()).setCancelled(true);
    }

    @Test
    void offhandRightClickIsIgnored() {
        PlayerInteractEntityEvent event = mock(PlayerInteractEntityEvent.class);
        when(event.getPlayer()).thenReturn(player);
        when(event.getRightClicked()).thenReturn(frame);
        when(event.getHand()).thenReturn(EquipmentSlot.OFF_HAND);

        listener.onRightClick(event);

        verify(selections, never()).setPos2(any(), any());
        verify(event, never()).setCancelled(true);
    }

    @Test
    void offhandRightClickAtEntityIsIgnored() {
        PlayerInteractAtEntityEvent event = mock(PlayerInteractAtEntityEvent.class);
        when(event.getPlayer()).thenReturn(player);
        when(event.getRightClicked()).thenReturn(frame);
        when(event.getHand()).thenReturn(EquipmentSlot.OFF_HAND);

        listener.onRightClickAtEntity(event);

        verify(selections, never()).setPos2(any(), any());
        verify(event, never()).setCancelled(true);
    }
}
