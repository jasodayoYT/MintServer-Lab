package com.mintserver.imagerotate.selection;

import org.bukkit.block.BlockFace;

/**
 * A 2D coordinate system embedded in the plane of an item-frame wall.
 * U is the horizontal axis and V is the vertical axis (or the second
 * horizontal axis for frames attached to floors/ceilings).
 */
public enum FramePlane {
    WALL_Z,
    WALL_X,
    HORIZONTAL;

    public static FramePlane from(BlockFace face) {
        return switch (face) {
            case NORTH, SOUTH -> WALL_Z;
            case EAST, WEST -> WALL_X;
            case UP, DOWN -> HORIZONTAL;
            default -> null;
        };
    }

    public GridPoint project(int blockX, int blockY, int blockZ) {
        return switch (this) {
            case WALL_Z -> new GridPoint(blockX, blockY, blockZ);
            case WALL_X -> new GridPoint(blockZ, blockY, blockX);
            case HORIZONTAL -> new GridPoint(blockX, blockZ, blockY);
        };
    }

    public int blockX(int u, int v, int normal) {
        return switch (this) {
            case WALL_Z, HORIZONTAL -> u;
            case WALL_X -> normal;
        };
    }

    public int blockY(int u, int v, int normal) {
        return switch (this) {
            case WALL_Z, WALL_X -> v;
            case HORIZONTAL -> normal;
        };
    }

    public int blockZ(int u, int v, int normal) {
        return switch (this) {
            case WALL_Z -> normal;
            case WALL_X -> u;
            case HORIZONTAL -> v;
        };
    }

    public record GridPoint(int u, int v, int normal) {
        public GridPoint twoDimensional() {
            return new GridPoint(u, v, 0);
        }
    }
}
