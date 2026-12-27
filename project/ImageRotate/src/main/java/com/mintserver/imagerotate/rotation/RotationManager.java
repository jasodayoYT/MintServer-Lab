package com.mintserver.imagerotate.rotation;

import com.loohp.imageframe.ImageFrame;
import com.loohp.imageframe.objectholders.ImageMap;
import com.loohp.imageframe.objectholders.URLImageMap;
import com.mintserver.imagerotate.ImageRotatePlugin;
import com.mintserver.imagerotate.selection.FrameAreaResolver;
import com.mintserver.imagerotate.util.UrlValidator;
import org.bukkit.Bukkit;
import org.bukkit.configuration.ConfigurationSection;
import org.bukkit.configuration.file.FileConfiguration;
import org.bukkit.scheduler.BukkitTask;

import java.util.ArrayList;
import java.util.Collection;
import java.util.List;
import java.util.Map;
import java.util.Locale;
import java.util.UUID;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.atomic.AtomicBoolean;

public final class RotationManager {
    private static final long MAX_INTERVAL_SECONDS = 604_800L;

    private final ImageRotatePlugin plugin;
    private final Map<String, RotationEntry> rotations = new ConcurrentHashMap<>();

    public RotationManager(ImageRotatePlugin plugin) {
        this.plugin = plugin;
    }

    public void load() {
        stopAllTasks();
        rotations.clear();
        ConfigurationSection root = plugin.getConfig().getConfigurationSection("rotations");
        if (root == null) {
            return;
        }
        for (String id : root.getKeys(false)) {
            try {
                ConfigurationSection section = root.getConfigurationSection(id);
                if (section == null) continue;
                ConfigurationSection pos1 = section.getConfigurationSection("pos1");
                ConfigurationSection pos2 = section.getConfigurationSection("pos2");
                List<String> images = section.getStringList("images");
                if (pos1 == null || pos2 == null || images.isEmpty()) {
                    plugin.getLogger().warning("[" + id + "] 設定が不完全なため読み込みをスキップしました。");
                    continue;
                }
                RotationData data = new RotationData(
                        id,
                        UUID.fromString(section.getString("world-uuid", "")),
                        section.getString("world-name", "world"),
                        org.bukkit.block.BlockFace.valueOf(section.getString("facing", "NORTH")),
                        pos1.getInt("x"), pos1.getInt("y"), pos1.getInt("z"),
                        pos2.getInt("x"), pos2.getInt("y"), pos2.getInt("z"),
                        section.getInt("image-index"),
                        section.getString("image-name", ""),
                        UUID.fromString(section.getString("creator", "")),
                        section.getInt("width", 1),
                        section.getInt("height", 1),
                        images,
                        section.getLong("interval-seconds", plugin.getDefaultIntervalSeconds()),
                        Math.max(0, Math.min(section.getInt("current-index", 0), images.size() - 1)),
                        section.getBoolean("enabled", true)
                );
                rotations.put(id.toLowerCase(Locale.ROOT), new RotationEntry(data));
            } catch (Exception exception) {
                plugin.getLogger().warning("[" + id + "] 設定の読み込みに失敗しました: " + exception.getMessage());
            }
        }
    }

    public void startAll() {
        for (RotationEntry entry : rotations.values()) {
            if (entry.data.enabled() && entry.data.images().size() >= 2) {
                scheduleNext(entry, entry.data.intervalSeconds() * 20L);
            }
        }
    }

    public OperationResult create(String id, FrameAreaResolver.Resolution selection) {
        if (!id.matches("[A-Za-z0-9_-]{1,32}")) {
            return OperationResult.failure("IDは半角英数字・_・-の1～32文字で指定してください。");
        }
        String key = id.toLowerCase(Locale.ROOT);
        if (rotations.containsKey(key)) {
            return OperationResult.failure("そのIDは既に登録されています。");
        }
        int imageIndex = selection.imageMap().getImageIndex();
        if (rotations.values().stream().anyMatch(entry -> entry.data.imageIndex() == imageIndex)) {
            return OperationResult.failure("このImageFrame画像は既に別のローテーションに登録されています。");
        }
        RotationData data = RotationData.fromSelection(key, selection, selection.imageMap().getUrl(), plugin.getDefaultIntervalSeconds());
        rotations.put(key, new RotationEntry(data));
        saveAll();
        return OperationResult.success("ローテーション「" + key + "」を登録しました。最初の画像は現在表示中の画像です。次の画像を /imagerotate add で追加してください。");
    }

    public OperationResult addImage(String id, String url) {
        RotationEntry entry = getEntry(id);
        if (entry == null) return OperationResult.failure("登録が見つかりません。");
        try {
            UrlValidator.validateSyntax(url);
        } catch (Exception exception) {
            return OperationResult.failure(exception.getMessage());
        }
        synchronized (entry) {
            if (entry.updating.get()) {
                return OperationResult.failure("画像更新中は画像一覧を変更できません。更新完了後に再実行してください。");
            }
            entry.data.addImage(url.trim());
        }
        saveAll();
        if (entry.data.enabled() && entry.data.images().size() >= 2) {
            scheduleNext(entry, entry.data.intervalSeconds() * 20L);
        }
        return OperationResult.success("画像を追加しました。登録画像数: " + entry.data.images().size());
    }

    public OperationResult removeImage(String id, int oneBasedIndex) {
        RotationEntry entry = getEntry(id);
        if (entry == null) return OperationResult.failure("登録が見つかりません。");
        synchronized (entry) {
            if (entry.updating.get()) {
                return OperationResult.failure("画像更新中は画像一覧を変更できません。更新完了後に再実行してください。");
            }
            if (!entry.data.removeImage(oneBasedIndex - 1)) {
                return OperationResult.failure("削除できません。番号を確認するか、最後の1枚以外を指定してください。");
            }
        }
        if (entry.data.images().size() < 2) cancelTask(entry);
        saveAll();
        return OperationResult.success("画像を削除しました。登録画像数: " + entry.data.images().size());
    }

    public OperationResult setInterval(String id, long seconds) {
        RotationEntry entry = getEntry(id);
        if (entry == null) return OperationResult.failure("登録が見つかりません。");
        long min = plugin.getMinimumIntervalSeconds();
        if (seconds < min || seconds > MAX_INTERVAL_SECONDS) {
            return OperationResult.failure("切り替え時間は " + min + "～" + MAX_INTERVAL_SECONDS + " 秒で指定してください。");
        }
        synchronized (entry) {
            if (entry.updating.get()) {
                return OperationResult.failure("画像更新中は切り替え時間を変更できません。更新完了後に再実行してください。");
            }
            entry.data.setIntervalSeconds(seconds);
        }
        saveAll();
        if (entry.data.enabled() && entry.data.images().size() >= 2) {
            scheduleNext(entry, seconds * 20L);
        }
        return OperationResult.success("切り替え時間を " + seconds + " 秒に設定しました。");
    }

    public OperationResult pause(String id) {
        RotationEntry entry = getEntry(id);
        if (entry == null) return OperationResult.failure("登録が見つかりません。");
        entry.data.setEnabled(false);
        cancelTask(entry);
        saveAll();
        return OperationResult.success("ローテーションを一時停止しました。");
    }

    public OperationResult resume(String id) {
        RotationEntry entry = getEntry(id);
        if (entry == null) return OperationResult.failure("登録が見つかりません。");
        entry.data.setEnabled(true);
        saveAll();
        if (entry.data.images().size() >= 2) {
            scheduleNext(entry, entry.data.intervalSeconds() * 20L);
            return OperationResult.success("ローテーションを再開しました。");
        }
        return OperationResult.success("再開しました。自動切り替えには2枚以上の画像が必要です。");
    }

    public OperationResult next(String id) {
        RotationEntry entry = getEntry(id);
        if (entry == null) return OperationResult.failure("登録が見つかりません。");
        if (entry.data.images().size() < 2) return OperationResult.failure("切り替えには2枚以上の画像が必要です。");
        if (entry.updating.get()) return OperationResult.failure("現在、画像を更新中です。");
        cancelTask(entry);
        startUpdate(entry, true);
        return OperationResult.success("次の画像への切り替えを開始しました。");
    }

    public OperationResult delete(String id) {
        RotationEntry entry = getEntry(id);
        if (entry == null) return OperationResult.failure("登録が見つかりません。");
        cancelTask(entry);
        rotations.remove(entry.data.id(), entry);
        entry.retired.set(true);
        saveAll();
        return OperationResult.success("ローテーション「" + entry.data.id() + "」を削除しました。ImageFrame画像自体は削除していません。");
    }

    public RotationData get(String id) {
        RotationEntry entry = getEntry(id);
        return entry == null ? null : entry.data;
    }

    public Collection<RotationData> getAll() {
        return rotations.values().stream().map(entry -> entry.data).toList();
    }

    public void reload() {
        load();
        startAll();
    }

    public void shutdown() {
        stopAllTasks();
    }

    private RotationEntry getEntry(String id) {
        if (id == null) return null;
        return rotations.get(id.toLowerCase(Locale.ROOT));
    }

    private void scheduleNext(RotationEntry entry, long delayTicks) {
        if (!entry.data.enabled() || entry.data.images().size() < 2 || entry.updating.get()) return;
        cancelTask(entry);
        long safeDelay = Math.max(1L, Math.min(delayTicks, Long.MAX_VALUE / 2));
        entry.task = Bukkit.getScheduler().runTaskLaterAsynchronously(plugin,
                () -> startUpdate(entry, false), safeDelay);
    }

    private void startUpdate(RotationEntry entry, boolean manual) {
        final int nextIndex;
        final String nextUrl;
        synchronized (entry) {
            if ((!manual && !entry.data.enabled()) || !isCurrent(entry)) return;
            List<String> images = entry.data.images();
            if (images.size() < 2 || !entry.updating.compareAndSet(false, true)) return;
            nextIndex = (entry.data.currentIndex() + 1) % images.size();
            nextUrl = images.get(nextIndex);
        }
        ImageMap map = ImageFrame.imageMapManager == null ? null
                : ImageFrame.imageMapManager.getFromImageId(entry.data.imageIndex());
        if (!(map instanceof URLImageMap urlImageMap) || !map.isValid()) {
            finishFailure(entry, null, null, new IllegalStateException("ImageFrame画像が見つからないか、URL画像ではありません。"), true);
            return;
        }

        String previousUrl = urlImageMap.getUrl();
        try {
            UrlValidator.validateForMap(nextUrl, urlImageMap,
                    plugin.getUrlConnectTimeoutMs(), plugin.getUrlReadTimeoutMs());
            urlImageMap.setUrl(nextUrl);
            // ImageFrame's own refresh command runs ImageMap.update() asynchronously.
            // This preserves the existing map IDs and all frames holding those map IDs.
            urlImageMap.update();
            if (plugin.isEnabled()) {
                Bukkit.getScheduler().runTask(plugin, () -> finishSuccess(entry, nextIndex));
            }
        } catch (Exception exception) {
            urlImageMap.setUrl(previousUrl);
            finishFailure(entry, urlImageMap, previousUrl, exception, false);
        }
    }

    private void finishSuccess(RotationEntry entry, int nextIndex) {
        synchronized (entry) {
            if (!isCurrent(entry)) {
                entry.updating.set(false);
                return;
            }
            entry.data.setCurrentIndex(nextIndex);
            entry.updating.set(false);
        }
        saveAll();
        if (entry.data.enabled()) {
            scheduleNext(entry, entry.data.intervalSeconds() * 20L);
        }
        plugin.getLogger().info("[" + entry.data.id() + "] 画像を " + (nextIndex + 1) + "/" + entry.data.images().size() + " に切り替えました。");
    }

    private void finishFailure(RotationEntry entry, URLImageMap map, String oldUrl, Throwable throwable, boolean missingMap) {
        if (map != null && oldUrl != null) {
            map.setUrl(oldUrl);
        }
        if (!plugin.isEnabled()) {
            return;
        }
        Bukkit.getScheduler().runTask(plugin, () -> {
            synchronized (entry) {
                entry.updating.set(false);
                if (!isCurrent(entry)) {
                    return;
                }
            }
            if (!missingMap) {
                entry.data.setEnabled(false);
                saveAll();
            } else if (entry.data.enabled()) {
                // ImageFrame loads its persistent maps asynchronously during startup.
                scheduleNext(entry, Math.max(40L, entry.data.intervalSeconds() * 20L));
            }
            plugin.getLogger().warning("[" + entry.data.id() + "] 画像切り替えに失敗しました: " + throwable.getMessage()
                    + (missingMap ? "（ImageFrameの読み込み完了後に再試行します）" : "。安全のため停止しました。"));
        });
    }

    private boolean isCurrent(RotationEntry entry) {
        return !entry.retired.get() && rotations.get(entry.data.id()) == entry;
    }

    private void cancelTask(RotationEntry entry) {
        if (entry.task != null) {
            entry.task.cancel();
            entry.task = null;
        }
    }

    private void stopAllTasks() {
        for (RotationEntry entry : rotations.values()) {
            cancelTask(entry);
        }
    }

    private void saveAll() {
        FileConfiguration config = plugin.getConfig();
        config.set("rotations", null);
        for (RotationEntry entry : rotations.values()) {
            RotationData data = entry.data;
            String path = "rotations." + data.id();
            config.set(path + ".enabled", data.enabled());
            config.set(path + ".world-uuid", data.worldId().toString());
            config.set(path + ".world-name", data.worldName());
            config.set(path + ".facing", data.facing().name());
            config.set(path + ".pos1.x", data.pos1X());
            config.set(path + ".pos1.y", data.pos1Y());
            config.set(path + ".pos1.z", data.pos1Z());
            config.set(path + ".pos2.x", data.pos2X());
            config.set(path + ".pos2.y", data.pos2Y());
            config.set(path + ".pos2.z", data.pos2Z());
            config.set(path + ".image-index", data.imageIndex());
            config.set(path + ".image-name", data.imageName());
            config.set(path + ".creator", data.creator().toString());
            config.set(path + ".width", data.width());
            config.set(path + ".height", data.height());
            config.set(path + ".interval-seconds", data.intervalSeconds());
            config.set(path + ".current-index", data.currentIndex());
            config.set(path + ".images", data.images());
        }
        plugin.saveConfig();
    }

    private static final class RotationEntry {
        private final RotationData data;
        private final AtomicBoolean updating = new AtomicBoolean(false);
        private final AtomicBoolean retired = new AtomicBoolean(false);
        private volatile BukkitTask task;

        private RotationEntry(RotationData data) {
            this.data = data;
        }
    }

    public record OperationResult(boolean success, String message) {
        public static OperationResult success(String message) { return new OperationResult(true, message); }
        public static OperationResult failure(String message) { return new OperationResult(false, message); }
    }
}
