package com.mintserver.imagerotate.selection;

import org.bukkit.block.BlockFace;
import org.junit.jupiter.api.Test;

import static org.junit.jupiter.api.Assertions.*;

class FramePlaneTest {
    @Test
    void northAndSouthWallsUseXAndYAsHorizontalAndVertical() {
        FramePlane north = FramePlane.from(BlockFace.NORTH);
        FramePlane.GridPoint point = north.project(12, 80, 5);
        assertEquals(new FramePlane.GridPoint(12, 80, 5), point);
        assertEquals(12, north.blockX(point.u(), point.v(), point.normal()));
        assertEquals(80, north.blockY(point.u(), point.v(), point.normal()));
        assertEquals(5, north.blockZ(point.u(), point.v(), point.normal()));
        assertSame(north, FramePlane.from(BlockFace.SOUTH));
    }

    @Test
    void eastAndWestWallsUseZAndYAsHorizontalAndVertical() {
        FramePlane east = FramePlane.from(BlockFace.EAST);
        FramePlane.GridPoint point = east.project(5, 80, 12);
        assertEquals(new FramePlane.GridPoint(12, 80, 5), point);
        assertEquals(5, east.blockX(point.u(), point.v(), point.normal()));
        assertEquals(80, east.blockY(point.u(), point.v(), point.normal()));
        assertEquals(12, east.blockZ(point.u(), point.v(), point.normal()));
        assertSame(east, FramePlane.from(BlockFace.WEST));
    }

    @Test
    void floorAndCeilingUseXAndZAsTheTwoGridAxes() {
        FramePlane floor = FramePlane.from(BlockFace.UP);
        FramePlane.GridPoint point = floor.project(12, 5, 18);
        assertEquals(new FramePlane.GridPoint(12, 18, 5), point);
        assertEquals(12, floor.blockX(point.u(), point.v(), point.normal()));
        assertEquals(5, floor.blockY(point.u(), point.v(), point.normal()));
        assertEquals(18, floor.blockZ(point.u(), point.v(), point.normal()));
        assertSame(floor, FramePlane.from(BlockFace.DOWN));
    }

    @Test
    void unsupportedFacesAreRejected() {
        assertNull(FramePlane.from(BlockFace.SELF));
    }
}
