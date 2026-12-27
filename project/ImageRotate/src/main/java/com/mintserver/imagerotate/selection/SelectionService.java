package com.mintserver.imagerotate.selection;

import org.bukkit.Location;
import org.bukkit.block.BlockFace;
import org.bukkit.entity.ItemFrame;
import org.bukkit.entity.Player;

import java.util.Map;
import java.util.UUID;
import java.util.concurrent.ConcurrentHashMap;

public final class SelectionService {
    private final Map<UUID, PlayerSelection> selections = new ConcurrentHashMap<>();

    public SelectionResult setPos1(Player player, ItemFrame frame) {
        SelectionPoint point = toPoint(frame);
        if (point == null) {
            return SelectionResult.failure("額縁の位置を取得できませんでした。");
        }
        selections.put(player.getUniqueId(), new PlayerSelection(point, null));
        return SelectionResult.success("POS1を設定しました。座標: " + point.blockX() + ", "
                + point.blockY() + ", " + point.blockZ() + " / 向き: " + point.facing());
    }

    public SelectionResult setPos2(Player player, ItemFrame frame) {
        SelectionPoint point = toPoint(frame);
        if (point == null) {
            return SelectionResult.failure("額縁の位置を取得できませんでした。");
        }
        PlayerSelection current = selections.get(player.getUniqueId());
        if (current == null || current.pos1() == null) {
            return SelectionResult.failure("先にPOS1を設定してください。");
        }
        SelectionPoint first = current.pos1();
        if (!first.worldId().equals(point.worldId())) {
            return SelectionResult.failure("POS1とPOS2は同じワールドで設定してください。");
        }
        if (first.facing() != point.facing() || first.normal() != point.normal()) {
            return SelectionResult.failure("POS1とPOS2は同じ向き・同じ平面の額縁を選択してください。");
        }
        selections.put(player.getUniqueId(), new PlayerSelection(first, point));
        int width = Math.abs(first.u() - point.u()) + 1;
        int height = Math.abs(first.v() - point.v()) + 1;
        return SelectionResult.success("POS2を設定しました。選択範囲: 横 " + width + " / 縦 " + height);
    }

    public PlayerSelection getSelection(UUID playerId) {
        return selections.get(playerId);
    }

    public void clear(UUID playerId) {
        selections.remove(playerId);
    }

    private SelectionPoint toPoint(ItemFrame frame) {
        if (frame == null || !frame.isValid()) {
            return null;
        }
        BlockFace facing = frame.getFacing();
        FramePlane plane = FramePlane.from(facing);
        if (plane == null) {
            return null;
        }
        Location location = frame.getLocation();
        int blockX = location.getBlockX();
        int blockY = location.getBlockY();
        int blockZ = location.getBlockZ();
        FramePlane.GridPoint projected = plane.project(blockX, blockY, blockZ);
        return new SelectionPoint(
                frame.getWorld().getUID(),
                frame.getWorld().getName(),
                facing,
                plane,
                blockX,
                blockY,
                blockZ,
                projected.u(),
                projected.v(),
                projected.normal(),
                frame.getUniqueId()
        );
    }

    public record PlayerSelection(SelectionPoint pos1, SelectionPoint pos2) {
    }

    public record SelectionResult(boolean success, String message) {
        public static SelectionResult success(String message) {
            return new SelectionResult(true, message);
        }

        public static SelectionResult failure(String message) {
            return new SelectionResult(false, message);
        }
    }
}
