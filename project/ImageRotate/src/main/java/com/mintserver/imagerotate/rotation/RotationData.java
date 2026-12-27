package com.mintserver.imagerotate.rotation;

import com.mintserver.imagerotate.selection.FrameAreaResolver;
import com.mintserver.imagerotate.selection.SelectionPoint;
import org.bukkit.block.BlockFace;

import java.util.ArrayList;
import java.util.List;
import java.util.UUID;

public final class RotationData {
    private final String id;
    private final UUID worldId;
    private final String worldName;
    private final BlockFace facing;
    private final int pos1X;
    private final int pos1Y;
    private final int pos1Z;
    private final int pos2X;
    private final int pos2Y;
    private final int pos2Z;
    private final int imageIndex;
    private final String imageName;
    private final UUID creator;
    private final int width;
    private final int height;
    private final List<String> images;
    private volatile long intervalSeconds;
    private volatile int currentIndex;
    private volatile boolean enabled;

    public RotationData(
            String id,
            UUID worldId,
            String worldName,
            BlockFace facing,
            int pos1X,
            int pos1Y,
            int pos1Z,
            int pos2X,
            int pos2Y,
            int pos2Z,
            int imageIndex,
            String imageName,
            UUID creator,
            int width,
            int height,
            List<String> images,
            long intervalSeconds,
            int currentIndex,
            boolean enabled
    ) {
        this.id = id;
        this.worldId = worldId;
        this.worldName = worldName;
        this.facing = facing;
        this.pos1X = pos1X;
        this.pos1Y = pos1Y;
        this.pos1Z = pos1Z;
        this.pos2X = pos2X;
        this.pos2Y = pos2Y;
        this.pos2Z = pos2Z;
        this.imageIndex = imageIndex;
        this.imageName = imageName;
        this.creator = creator;
        this.width = width;
        this.height = height;
        this.images = new ArrayList<>(images);
        this.intervalSeconds = intervalSeconds;
        this.currentIndex = currentIndex;
        this.enabled = enabled;
    }

    public static RotationData fromSelection(String id, FrameAreaResolver.Resolution selection, String originalUrl, long intervalSeconds) {
        SelectionPoint first = selection.pos1();
        SelectionPoint second = selection.pos2();
        return new RotationData(
                id,
                first.worldId(),
                first.worldName(),
                first.facing(),
                first.blockX(), first.blockY(), first.blockZ(),
                second.blockX(), second.blockY(), second.blockZ(),
                selection.imageMap().getImageIndex(),
                selection.imageMap().getName(),
                selection.imageMap().getCreator(),
                selection.imageMap().getWidth(),
                selection.imageMap().getHeight(),
                List.of(originalUrl),
                intervalSeconds,
                0,
                true
        );
    }

    public String id() { return id; }
    public UUID worldId() { return worldId; }
    public String worldName() { return worldName; }
    public BlockFace facing() { return facing; }
    public int pos1X() { return pos1X; }
    public int pos1Y() { return pos1Y; }
    public int pos1Z() { return pos1Z; }
    public int pos2X() { return pos2X; }
    public int pos2Y() { return pos2Y; }
    public int pos2Z() { return pos2Z; }
    public int imageIndex() { return imageIndex; }
    public String imageName() { return imageName; }
    public UUID creator() { return creator; }
    public int width() { return width; }
    public int height() { return height; }
    public List<String> images() { return List.copyOf(images); }
    public long intervalSeconds() { return intervalSeconds; }
    public int currentIndex() { return currentIndex; }
    public boolean enabled() { return enabled; }

    public synchronized void addImage(String url) { images.add(url); }
    public synchronized boolean removeImage(int index) {
        if (index < 0 || index >= images.size() || images.size() <= 1) return false;
        images.remove(index);
        if (currentIndex >= images.size()) currentIndex = 0;
        else if (index <= currentIndex && currentIndex > 0) currentIndex--;
        return true;
    }
    public void setIntervalSeconds(long intervalSeconds) { this.intervalSeconds = intervalSeconds; }
    public void setCurrentIndex(int currentIndex) { this.currentIndex = currentIndex; }
    public void setEnabled(boolean enabled) { this.enabled = enabled; }
}
