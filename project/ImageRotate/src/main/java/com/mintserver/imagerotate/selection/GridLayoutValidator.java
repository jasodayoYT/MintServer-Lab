package com.mintserver.imagerotate.selection;

import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;

/** Pure geometry validation, deliberately independent from Bukkit. */
public final class GridLayoutValidator {
    private GridLayoutValidator() {
    }

    public static Validation validate(
            int mapWidth,
            int mapHeight,
            List<Integer> mapIds,
            Map<Integer, GridSelection.GridPoint> frameCells,
            GridSelection selection
    ) {
        if (mapWidth < 1 || mapHeight < 1) {
            return Validation.failure("ImageFrame画像の幅・高さが不正です。");
        }
        long expectedCount = (long) mapWidth * mapHeight;
        if (expectedCount != mapIds.size()) {
            return Validation.failure("ImageFrameのマップID数と縦横サイズが一致しません。");
        }
        if (selection.area() != expectedCount) {
            return Validation.failure("POS1・POS2の範囲サイズとImageFrame画像の縦横サイズが一致しません。");
        }
        if (!selection.hasOppositeCorners()) {
            return Validation.failure("POS1とPOS2は画像範囲の対角にある額縁を選択してください。");
        }
        if (new HashSet<>(mapIds).size() != mapIds.size()) {
            return Validation.failure("ImageFrameのマップIDに重複があります。");
        }
        if (frameCells.size() != mapIds.size()) {
            return Validation.failure("範囲内の額縁数がImageFrame画像のマップ数と一致しません。");
        }

        Set<GridSelection.GridPoint> occupied = new HashSet<>();
        for (Integer mapId : mapIds) {
            GridSelection.GridPoint point = frameCells.get(mapId);
            if (point == null) {
                return Validation.failure("範囲内にImageFrame画像の一部が見つかりません。");
            }
            if (!selection.contains(point)) {
                return Validation.failure("範囲外にImageFrame画像のマップがあります。");
            }
            if (!occupied.add(point)) {
                return Validation.failure("同じ位置に複数の額縁があるため登録できません。");
            }
        }
        if (occupied.size() != selection.area()) {
            return Validation.failure("額縁の縦横に空きがあります。範囲内をすべて埋めてください。");
        }

        GridSelection.GridPoint firstCell = frameCells.get(mapIds.getFirst());
        if (!matchesMapOrder(mapWidth, mapHeight, mapIds, frameCells, firstCell, false)
                && !matchesMapOrder(mapWidth, mapHeight, mapIds, frameCells, firstCell, true)) {
            return Validation.failure("額縁の縦横配置とImageFrame内部のマップ順序が一致しません。");
        }
        return Validation.success();
    }

    private static boolean matchesMapOrder(
            int mapWidth,
            int mapHeight,
            List<Integer> mapIds,
            Map<Integer, GridSelection.GridPoint> frameCells,
            GridSelection.GridPoint origin,
            boolean swapAxes
    ) {
        for (int signU : new int[]{-1, 1}) {
            for (int signV : new int[]{-1, 1}) {
                boolean matches = true;
                for (int index = 0; index < mapIds.size(); index++) {
                    int column = index % mapWidth;
                    int row = index / mapWidth;
                    int deltaU = swapAxes ? row : column;
                    int deltaV = swapAxes ? column : row;
                    GridSelection.GridPoint expected = new GridSelection.GridPoint(
                            origin.u() + signU * deltaU,
                            origin.v() + signV * deltaV
                    );
                    if (!expected.equals(frameCells.get(mapIds.get(index)))) {
                        matches = false;
                        break;
                    }
                }
                if (matches) {
                    return true;
                }
            }
        }
        return false;
    }

    public record Validation(boolean valid, String message) {
        public static Validation success() {
            return new Validation(true, "OK");
        }

        public static Validation failure(String message) {
            return new Validation(false, message);
        }
    }
}
