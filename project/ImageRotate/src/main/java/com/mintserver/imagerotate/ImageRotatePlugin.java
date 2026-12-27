package com.mintserver.imagerotate;

import com.mintserver.imagerotate.command.ImageRotateCommand;
import com.mintserver.imagerotate.listener.WandClickProcessor;
import com.mintserver.imagerotate.listener.WandSelectionListener;
import com.mintserver.imagerotate.rotation.RotationManager;
import com.mintserver.imagerotate.selection.FrameAreaResolver;
import com.mintserver.imagerotate.selection.SelectionService;
import com.mintserver.imagerotate.util.WandItemService;
import org.bukkit.Bukkit;
import org.bukkit.plugin.java.JavaPlugin;

public final class ImageRotatePlugin extends JavaPlugin {
    private SelectionService selectionService;
    private FrameAreaResolver frameAreaResolver;
    private WandItemService wandItemService;
    private RotationManager rotationManager;

    @Override
    public void onEnable() {
        saveDefaultConfig();
        if (Bukkit.getPluginManager().getPlugin("ImageFrame") == null
                || !Bukkit.getPluginManager().isPluginEnabled("ImageFrame")) {
            getLogger().severe("ImageFrameが見つからないか、有効になっていません。プラグインを停止します。");
            Bukkit.getPluginManager().disablePlugin(this);
            return;
        }

        selectionService = new SelectionService();
        frameAreaResolver = new FrameAreaResolver(
                getConfig().getInt("settings.max-area-width", 64),
                getConfig().getInt("settings.max-area-height", 64),
                getConfig().getInt("settings.max-area-frames", 256)
        );
        wandItemService = new WandItemService(this);
        rotationManager = new RotationManager(this);
        rotationManager.load();

        WandClickProcessor processor = new WandClickProcessor(selectionService, wandItemService::isSelectionWand);
        Bukkit.getPluginManager().registerEvents(new WandSelectionListener(processor), this);
        Bukkit.getPluginManager().registerEvents(new PlayerLifecycleListener(selectionService), this);

        ImageRotateCommand command = new ImageRotateCommand(this, selectionService, frameAreaResolver, wandItemService, rotationManager);
        if (getCommand("imagerotate") != null) {
            getCommand("imagerotate").setExecutor(command);
            getCommand("imagerotate").setTabCompleter(command);
        }

        // ImageFrame restores its persisted maps asynchronously during startup.
        // Start rotations after a short delay so those maps are available first.
        Bukkit.getScheduler().runTaskLater(this, rotationManager::startAll, 40L);
        getLogger().info("ImageRotate 1.0.0 を有効化しました。");
    }

    @Override
    public void onDisable() {
        if (rotationManager != null) {
            rotationManager.shutdown();
        }
        getLogger().info("ImageRotateを停止しました。");
    }

    public long getDefaultIntervalSeconds() {
        return Math.max(10L, getConfig().getLong("settings.default-interval-seconds", 300L));
    }

    public long getMinimumIntervalSeconds() {
        return Math.max(1L, getConfig().getLong("settings.minimum-interval-seconds", 10L));
    }

    public int getUrlConnectTimeoutMs() {
        return Math.max(1000, getConfig().getInt("settings.url-connect-timeout-ms", 5000));
    }

    public int getUrlReadTimeoutMs() {
        return Math.max(1000, getConfig().getInt("settings.url-read-timeout-ms", 5000));
    }

    public SelectionService getSelectionService() {
        return selectionService;
    }

    public FrameAreaResolver getFrameAreaResolver() {
        return frameAreaResolver;
    }

    public RotationManager getRotationManager() {
        return rotationManager;
    }
}
