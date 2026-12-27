package com.mintserver.imagerotate.selection;

import org.bukkit.Location;
import org.bukkit.World;
import org.bukkit.block.BlockFace;
import org.bukkit.entity.ItemFrame;
import org.bukkit.entity.Player;
import org.junit.jupiter.api.Test;

import java.util.UUID;

import static org.junit.jupiter.api.Assertions.*;
import static org.mockito.Mockito.*;

class SelectionServiceTest {
    @Test
    void storesPos1AndPos2AndReportsBothGridDimensions() {
        SelectionService service = new SelectionService();
        UUID playerId = UUID.randomUUID();
        Player player = mock(Player.class);
        when(player.getUniqueId()).thenReturn(playerId);

        ItemFrame topLeft = frame(BlockFace.NORTH, 10, 80, 5);
        ItemFrame bottomRight = frame(BlockFace.NORTH, 13, 78, 5);

        SelectionService.SelectionResult pos1Result = service.setPos1(player, topLeft);
        SelectionService.SelectionResult pos2Result = service.setPos2(player, bottomRight);

        assertTrue(pos1Result.success());
        assertTrue(pos2Result.success());
        assertTrue(pos2Result.message().contains("横 4 / 縦 3"));
        SelectionService.PlayerSelection selection = service.getSelection(playerId);
        assertNotNull(selection);
        assertEquals(10, selection.pos1().u());
        assertEquals(80, selection.pos1().v());
        assertEquals(13, selection.pos2().u());
        assertEquals(78, selection.pos2().v());
    }

    @Test
    void refusesPos2OnDifferentFacingPlane() {
        SelectionService service = new SelectionService();
        Player player = mock(Player.class);
        when(player.getUniqueId()).thenReturn(UUID.randomUUID());
        service.setPos1(player, frame(BlockFace.NORTH, 10, 80, 5));

        SelectionService.SelectionResult result = service.setPos2(player, frame(BlockFace.EAST, 10, 80, 5));

        assertFalse(result.success());
        assertTrue(result.message().contains("同じ向き"));
        assertNull(service.getSelection(player.getUniqueId()).pos2());
    }

    @Test
    void refusesPos2BeforePos1() {
        SelectionService service = new SelectionService();
        Player player = mock(Player.class);
        when(player.getUniqueId()).thenReturn(UUID.randomUUID());

        SelectionService.SelectionResult result = service.setPos2(player, frame(BlockFace.SOUTH, 2, 3, 4));

        assertFalse(result.success());
        assertTrue(result.message().contains("先にPOS1"));
    }

    private ItemFrame frame(BlockFace face, int x, int y, int z) {
        World world = mock(World.class);
        when(world.getUID()).thenReturn(UUID.fromString("00000000-0000-0000-0000-000000000001"));
        when(world.getName()).thenReturn("world");
        Location location = mock(Location.class);
        when(location.getBlockX()).thenReturn(x);
        when(location.getBlockY()).thenReturn(y);
        when(location.getBlockZ()).thenReturn(z);
        ItemFrame frame = mock(ItemFrame.class);
        when(frame.isValid()).thenReturn(true);
        when(frame.getFacing()).thenReturn(face);
        when(frame.getLocation()).thenReturn(location);
        when(frame.getWorld()).thenReturn(world);
        when(frame.getUniqueId()).thenReturn(UUID.randomUUID());
        return frame;
    }
}
