package com.mintserver.imagerotate.selection;

import com.loohp.imageframe.ImageFrame;
import com.loohp.imageframe.objectholders.ImageMap;
import com.loohp.imageframe.objectholders.URLImageMap;
import org.bukkit.Bukkit;
import org.bukkit.Chunk;
import org.bukkit.World;
import org.bukkit.entity.Entity;
import org.bukkit.entity.ItemFrame;
import org.bukkit.Material;
import org.bukkit.inventory.ItemStack;
import org.bukkit.inventory.meta.MapMeta;
import org.bukkit.map.MapView;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;

/** Resolves the selected rectangle without loading any chunks. */
public final class FrameAreaResolver {
    private final int maxWidth;
    private final int maxHeight;
    private final int maxFrames;

    public FrameAreaResolver(int maxWidth, int maxHeight, int maxFrames) {
        this.maxWidth = Math.max(1, maxWidth);
        this.maxHeight = Math.max(1, maxHeight);
        this.maxFrames = Math.max(1, maxFrames);
    }

    public Resolution resolve(SelectionService.PlayerSelection playerSelection) {
        if (playerSelection == null || playerSelection.pos1() == null || playerSelection.pos2() == null) {
            return Resolution.failure("POS1とPOS2を両方設定してください。");
        }
        SelectionPoint first = playerSelection.pos1();
        SelectionPoint second = playerSelection.pos2();
        if (!first.worldId().equals(second.worldId())) {
            return Resolution.failure("POS1とPOS2のワールドが異なります。");
        }
        if (first.facing() != second.facing() || first.normal() != second.normal()) {
            return Resolution.failure("POS1とPOS2は同じ向き・同じ平面に設定してください。");
        }

        int minU = Math.min(first.u(), second.u());
        int maxU = Math.max(first.u(), second.u());
        int minV = Math.min(first.v(), second.v());
        int maxV = Math.max(first.v(), second.v());
        GridSelection bounds = new GridSelection(
                minU, maxU, minV, maxV,
                new GridSelection.GridPoint(first.u(), first.v()),
                new GridSelection.GridPoint(second.u(), second.v())
        );

        if (bounds.width() > maxWidth || bounds.height() > maxHeight || bounds.area() > maxFrames) {
            return Resolution.failure("選択範囲が上限を超えています。上限: 横 " + maxWidth
                    + " / 縦 " + maxHeight + " / 額縁 " + maxFrames);
        }

        World world = Bukkit.getWorld(first.worldId());
        if (world == null) {
            return Resolution.failure("選択したワールドが読み込まれていません。");
        }
        if (ImageFrame.imageMapManager == null) {
            return Resolution.failure("ImageFrameの画像管理機能を利用できません。");
        }

        int minBlockX = first.plane().blockX(minU, minV, first.normal());
        int maxBlockX = first.plane().blockX(maxU, maxV, first.normal());
        int minBlockZ;
        int maxBlockZ;
        if (first.plane() == FramePlane.WALL_Z) {
            minBlockZ = first.normal();
            maxBlockZ = first.normal();
        } else if (first.plane() == FramePlane.WALL_X) {
            minBlockZ = minU;
            maxBlockZ = maxU;
        } else {
            minBlockZ = minV;
            maxBlockZ = maxV;
        }

        int minChunkX = Math.floorDiv(Math.min(minBlockX, maxBlockX), 16);
        int maxChunkX = Math.floorDiv(Math.max(minBlockX, maxBlockX), 16);
        int minChunkZ = Math.floorDiv(Math.min(minBlockZ, maxBlockZ), 16);
        int maxChunkZ = Math.floorDiv(Math.max(minBlockZ, maxBlockZ), 16);
        List<Chunk> chunks = new ArrayList<>();
        for (int chunkX = minChunkX; chunkX <= maxChunkX; chunkX++) {
            for (int chunkZ = minChunkZ; chunkZ <= maxChunkZ; chunkZ++) {
                if (!world.isChunkLoaded(chunkX, chunkZ)) {
                    return Resolution.failure("選択範囲に未読み込みチャンクがあります。範囲全体を読み込んでから再実行してください。\n"
                            + "チャンクを強制ロードすることはありません。");
                }
                chunks.add(world.getChunkAt(chunkX, chunkZ));
            }
        }

        Map<Integer, GridSelection.GridPoint> frameCells = new HashMap<>();
        Set<ImageMap> imageMaps = new HashSet<>();
        int framesInSelection = 0;
        for (Chunk chunk : chunks) {
            for (Entity entity : chunk.getEntities()) {
                if (!(entity instanceof ItemFrame frame) || !frame.isValid()) {
                    continue;
                }
                if (frame.getFacing() != first.facing()) {
                    continue;
                }
                FramePlane.GridPoint point = first.plane().project(
                        frame.getLocation().getBlockX(),
                        frame.getLocation().getBlockY(),
                        frame.getLocation().getBlockZ()
                );
                if (point.normal() != first.normal()
                        || point.u() < minU || point.u() > maxU
                        || point.v() < minV || point.v() > maxV) {
                    continue;
                }
                framesInSelection++;
                ItemStack item = frame.getItem();
                if (item.getType() != Material.FILLED_MAP
                        || !(item.getItemMeta() instanceof MapMeta mapMeta)) {
                    return Resolution.failure("選択範囲にImageFrame以外、または空の額縁があります。");
                }
                MapView mapView = mapMeta.getMapView();
                if (mapView == null) {
                    return Resolution.failure("範囲内の額縁からマップ情報を取得できません。");
                }
                ImageMap imageMap = ImageFrame.imageMapManager.getFromMapId(mapView.getId());
                if (imageMap == null) {
                    return Resolution.failure("範囲内にImageFrame以外のマップがあります。");
                }
                imageMaps.add(imageMap);
                if (imageMaps.size() > 1) {
                    return Resolution.failure("1つの範囲には1つのImageFrame画像だけを登録できます。画像ごとに範囲を分けてください。");
                }
                GridSelection.GridPoint gridPoint = new GridSelection.GridPoint(point.u(), point.v());
                if (frameCells.put(mapView.getId(), gridPoint) != null) {
                    return Resolution.failure("同じマップIDが複数の額縁で検出されました。");
                }
            }
        }

        if (framesInSelection != bounds.area()) {
            return Resolution.failure("指定範囲の額縁数が縦横サイズと一致しません。検出: " + framesInSelection
                    + " / 必要: " + bounds.area());
        }
        if (imageMaps.size() != 1) {
            return Resolution.failure("範囲内にImageFrame画像が見つかりません。");
        }
        ImageMap imageMap = imageMaps.iterator().next();
        if (!(imageMap instanceof URLImageMap urlImageMap)) {
            return Resolution.failure("URLから作成されたImageFrame画像だけが対象です。");
        }
        if (!imageMap.isValid()) {
            return Resolution.failure("ImageFrame画像が無効な状態です。");
        }

        GridLayoutValidator.Validation validation = GridLayoutValidator.validate(
                imageMap.getWidth(),
                imageMap.getHeight(),
                imageMap.getMapIds(),
                frameCells,
                bounds
        );
        if (!validation.valid()) {
            return Resolution.failure(validation.message());
        }

        return Resolution.success(urlImageMap, first, second, bounds);
    }

    public record Resolution(
            boolean success,
            String message,
            URLImageMap imageMap,
            SelectionPoint pos1,
            SelectionPoint pos2,
            GridSelection bounds
    ) {
        public static Resolution failure(String message) {
            return new Resolution(false, message, null, null, null, null);
        }

        public static Resolution success(URLImageMap map, SelectionPoint pos1, SelectionPoint pos2, GridSelection bounds) {
            return new Resolution(true, "OK", map, pos1, pos2, bounds);
        }
    }
}
