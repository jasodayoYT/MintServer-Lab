package com.mintserver.imagerotate.selection;

import org.bukkit.block.BlockFace;

import java.util.UUID;

public record SelectionPoint(
        UUID worldId,
        String worldName,
        BlockFace facing,
        FramePlane plane,
        int blockX,
        int blockY,
        int blockZ,
        int u,
        int v,
        int normal,
        UUID frameId
) {
}
