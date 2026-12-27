package com.mintserver.imagerotate.command;

import com.mintserver.imagerotate.ImageRotatePlugin;
import com.mintserver.imagerotate.rotation.RotationData;
import com.mintserver.imagerotate.rotation.RotationManager;
import com.mintserver.imagerotate.selection.FrameAreaResolver;
import com.mintserver.imagerotate.selection.SelectionService;
import com.mintserver.imagerotate.util.WandItemService;
import org.bukkit.Bukkit;
import org.bukkit.Location;
import org.bukkit.command.Command;
import org.bukkit.command.CommandExecutor;
import org.bukkit.command.CommandSender;
import org.bukkit.command.TabCompleter;
import org.bukkit.entity.Entity;
import org.bukkit.entity.ItemFrame;
import org.bukkit.entity.Player;
import org.bukkit.inventory.ItemStack;
import org.bukkit.util.RayTraceResult;

import java.util.ArrayList;
import java.util.List;
import java.util.Locale;

public final class ImageRotateCommand implements CommandExecutor, TabCompleter {
    private final ImageRotatePlugin plugin;
    private final SelectionService selections;
    private final FrameAreaResolver areaResolver;
    private final WandItemService wandItems;
    private final RotationManager rotations;

    public ImageRotateCommand(ImageRotatePlugin plugin, SelectionService selections,
                              FrameAreaResolver areaResolver, WandItemService wandItems,
                              RotationManager rotations) {
        this.plugin = plugin;
        this.selections = selections;
        this.areaResolver = areaResolver;
        this.wandItems = wandItems;
        this.rotations = rotations;
    }

    @Override
    public boolean onCommand(CommandSender sender, Command command, String label, String[] args) {
        if (!sender.hasPermission("imagerotate.admin")) {
            sender.sendMessage("権限がありません。");
            return true;
        }
        if (args.length == 0 || args[0].equalsIgnoreCase("help")) {
            sendHelp(sender);
            return true;
        }

        String sub = args[0].toLowerCase(Locale.ROOT);
        switch (sub) {
            case "wand" -> giveWand(sender);
            case "pos1" -> setPosition(sender, true);
            case "pos2" -> setPosition(sender, false);
            case "create" -> createRotation(sender, args);
            case "add" -> addImage(sender, args);
            case "remove" -> removeImage(sender, args);
            case "interval" -> setInterval(sender, args);
            case "next" -> operate(sender, args, rotations::next);
            case "pause" -> operate(sender, args, rotations::pause);
            case "resume" -> operate(sender, args, rotations::resume);
            case "delete" -> operate(sender, args, rotations::delete);
            case "status" -> showStatus(sender, args);
            case "list" -> showList(sender);
            case "reload" -> {
                plugin.reloadConfig();
                rotations.reload();
                sender.sendMessage("設定を再読み込みしました。");
            }
            default -> sendHelp(sender);
        }
        return true;
    }

    private void giveWand(CommandSender sender) {
        if (!(sender instanceof Player player)) {
            sender.sendMessage("このコマンドはゲーム内で実行してください。");
            return;
        }
        ItemStack wand = wandItems.create();
        var leftovers = player.getInventory().addItem(wand);
        if (!leftovers.isEmpty()) {
            leftovers.values().forEach(item -> player.getWorld().dropItemNaturally(player.getLocation(), item));
        }
        player.sendMessage("画像範囲設定ワンドを渡しました。左クリック=POS1、右クリック=POS2です。");
    }

    private void setPosition(CommandSender sender, boolean first) {
        if (!(sender instanceof Player player)) {
            sender.sendMessage("このコマンドはゲーム内で実行してください。");
            return;
        }
        ItemFrame target = getTargetItemFrame(player);
        if (target == null) {
            player.sendMessage("6ブロック以内にあるImageFrameの額縁を見てから実行してください。");
            return;
        }
        SelectionService.SelectionResult result = first
                ? selections.setPos1(player, target)
                : selections.setPos2(player, target);
        player.sendMessage(result.message());
    }

    private ItemFrame getTargetItemFrame(Player player) {
        Location eye = player.getEyeLocation();
        RayTraceResult result = player.getWorld().rayTraceEntities(
                eye,
                eye.getDirection(),
                6.0,
                0.2,
                entity -> entity instanceof ItemFrame
        );
        if (result == null) return null;
        Entity entity = result.getHitEntity();
        return entity instanceof ItemFrame frame ? frame : null;
    }

    private void createRotation(CommandSender sender, String[] args) {
        if (!(sender instanceof Player player)) {
            sender.sendMessage("このコマンドはゲーム内で実行してください。");
            return;
        }
        if (args.length < 2) {
            sender.sendMessage("使用方法: /imagerotate create <id>");
            return;
        }
        FrameAreaResolver.Resolution resolution = areaResolver.resolve(selections.getSelection(player.getUniqueId()));
        if (!resolution.success()) {
            sender.sendMessage("登録できません: " + resolution.message());
            return;
        }
        RotationManager.OperationResult result = rotations.create(args[1], resolution);
        sender.sendMessage(result.message());
        if (result.success()) {
            selections.clear(player.getUniqueId());
            sender.sendMessage("画像サイズ: " + resolution.imageMap().getWidth() + " × " + resolution.imageMap().getHeight()
                    + " / ImageFrame名: " + resolution.imageMap().getName());
        }
    }

    private void addImage(CommandSender sender, String[] args) {
        if (args.length < 3) {
            sender.sendMessage("使用方法: /imagerotate add <id> <url>");
            return;
        }
        RotationManager.OperationResult result = rotations.addImage(args[1], args[2]);
        sender.sendMessage(result.message());
    }

    private void removeImage(CommandSender sender, String[] args) {
        if (args.length < 3) {
            sender.sendMessage("使用方法: /imagerotate remove <id> <番号>");
            return;
        }
        try {
            RotationManager.OperationResult result = rotations.removeImage(args[1], Integer.parseInt(args[2]));
            sender.sendMessage(result.message());
        } catch (NumberFormatException exception) {
            sender.sendMessage("画像番号は数字で指定してください。");
        }
    }

    private void setInterval(CommandSender sender, String[] args) {
        if (args.length < 3) {
            sender.sendMessage("使用方法: /imagerotate interval <id> <秒>");
            return;
        }
        try {
            RotationManager.OperationResult result = rotations.setInterval(args[1], Long.parseLong(args[2]));
            sender.sendMessage(result.message());
        } catch (NumberFormatException exception) {
            sender.sendMessage("秒数は数字で指定してください。");
        }
    }

    private void operate(CommandSender sender, String[] args, RotationOperation operation) {
        if (args.length < 2) {
            sender.sendMessage("使用方法: /imagerotate " + args[0] + " <id>");
            return;
        }
        RotationManager.OperationResult result = operation.apply(args[1]);
        sender.sendMessage(result.message());
    }

    private void showStatus(CommandSender sender, String[] args) {
        if (args.length < 2) {
            sender.sendMessage("使用方法: /imagerotate status <id>");
            return;
        }
        RotationData data = rotations.get(args[1]);
        if (data == null) {
            sender.sendMessage("登録が見つかりません。");
            return;
        }
        sender.sendMessage("--- ImageRotate: " + data.id() + " ---");
        sender.sendMessage("状態: " + (data.enabled() ? "稼働" : "停止"));
        sender.sendMessage("ImageFrame: " + data.imageName() + " (ID " + data.imageIndex() + ")");
        sender.sendMessage("範囲サイズ: 横 " + data.width() + " / 縦 " + data.height() + " / 向き " + data.facing());
        sender.sendMessage("切り替え間隔: " + data.intervalSeconds() + " 秒");
        sender.sendMessage("画像: " + data.images().size() + " 枚 / 現在 " + (data.currentIndex() + 1) + " 枚目");
    }

    private void showList(CommandSender sender) {
        List<RotationData> list = new ArrayList<>(rotations.getAll());
        if (list.isEmpty()) {
            sender.sendMessage("ローテーションは登録されていません。");
            return;
        }
        sender.sendMessage("--- ImageRotate 登録一覧 ---");
        for (RotationData data : list) {
            sender.sendMessage(data.id() + " | " + (data.enabled() ? "稼働" : "停止")
                    + " | " + data.width() + "×" + data.height()
                    + " | " + data.images().size() + "枚 | " + data.intervalSeconds() + "秒");
        }
    }

    private void sendHelp(CommandSender sender) {
        sender.sendMessage("--- ImageRotate コマンド ---");
        sender.sendMessage("/imagerotate wand - 範囲設定ワンドを取得");
        sender.sendMessage("ワンド左クリック=POS1 / 右クリック=POS2");
        sender.sendMessage("/imagerotate pos1|pos2 - 見ている額縁を指定");
        sender.sendMessage("/imagerotate create <id> - 選択範囲を登録");
        sender.sendMessage("/imagerotate add <id> <url> - 画像を追加");
        sender.sendMessage("/imagerotate remove <id> <番号> - 画像を削除");
        sender.sendMessage("/imagerotate interval <id> <秒> - 間隔を変更");
        sender.sendMessage("/imagerotate next|pause|resume|delete <id>");
        sender.sendMessage("/imagerotate status <id> / list / reload");
    }

    @Override
    public List<String> onTabComplete(CommandSender sender, Command command, String alias, String[] args) {
        if (!sender.hasPermission("imagerotate.admin")) return List.of();
        if (args.length == 1) {
            return List.of("help", "wand", "pos1", "pos2", "create", "add", "remove", "interval",
                    "next", "pause", "resume", "status", "list", "delete", "reload").stream()
                    .filter(value -> value.startsWith(args[0].toLowerCase(Locale.ROOT))).toList();
        }
        if (args.length == 2 && List.of("add", "remove", "interval", "next", "pause", "resume", "status", "delete").contains(args[0].toLowerCase(Locale.ROOT))) {
            return rotations.getAll().stream().map(RotationData::id)
                    .filter(id -> id.startsWith(args[1].toLowerCase(Locale.ROOT))).toList();
        }
        return List.of();
    }

    @FunctionalInterface
    private interface RotationOperation {
        RotationManager.OperationResult apply(String id);
    }
}
