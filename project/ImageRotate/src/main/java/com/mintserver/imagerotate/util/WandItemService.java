package com.mintserver.imagerotate.util;

import org.bukkit.Material;
import org.bukkit.NamespacedKey;
import org.bukkit.inventory.ItemStack;
import org.bukkit.inventory.meta.ItemMeta;
import org.bukkit.persistence.PersistentDataType;
import org.bukkit.plugin.java.JavaPlugin;

import net.kyori.adventure.text.Component;
import net.kyori.adventure.text.format.NamedTextColor;

import java.util.List;

public final class WandItemService {
    private final NamespacedKey key;

    public WandItemService(JavaPlugin plugin) {
        this.key = new NamespacedKey(plugin, "selection_wand");
    }

    public ItemStack create() {
        ItemStack item = new ItemStack(Material.BLAZE_ROD);
        ItemMeta meta = item.getItemMeta();
        meta.displayName(Component.text("画像範囲設定ワンド", NamedTextColor.AQUA));
        meta.lore(List.of(
                Component.text("左クリック: POS1", NamedTextColor.GRAY),
                Component.text("右クリック: POS2", NamedTextColor.GRAY),
                Component.text("ImageRotate 専用", NamedTextColor.DARK_GRAY)
        ));
        meta.getPersistentDataContainer().set(key, PersistentDataType.BYTE, (byte) 1);
        item.setItemMeta(meta);
        return item;
    }

    public boolean isSelectionWand(ItemStack item) {
        if (item == null || item.getType() != Material.BLAZE_ROD || !item.hasItemMeta()) {
            return false;
        }
        Byte value = item.getItemMeta().getPersistentDataContainer().get(key, PersistentDataType.BYTE);
        return value != null && value == (byte) 1;
    }
}
