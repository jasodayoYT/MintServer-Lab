# ImageRotate

ImageFrameで設置した1つの画像マップを、指定した額縁範囲のまま一定時間ごとに切り替えるPaperプラグインです。

## 対応環境

- Paper 26.1.2（`26.1.2.build.74-stable` API）
- Java 25
- ImageFrame 2026.1.7.0
- Gradle 9.2.1

ImageFrameは必須依存です。`plugins` フォルダーにImageFrameとImageRotateの両方を配置してください。

## 範囲の指定

1. `/imagerotate wand` で専用ワンドを受け取ります。
2. 対象画像の左上など、範囲の角にある額縁を左クリックしてPOS1を設定します。
3. 対角にある額縁を右クリックしてPOS2を設定します。
4. `/imagerotate create <id>` でローテーションを登録します。
5. `/imagerotate add <id> <url>` で2枚目以降の画像URLを追加します。

ワンドの左クリックはPOS1、右クリックはPOS2です。専用ワンドはメインハンドに持って使用してください。保護プラグインが通常操作をキャンセルする保護エリア内でも選択を受け付けるため、選択判定はキャンセル済みイベントも確認し、ワンド操作を検出した場合はイベントをキャンセルします。

### 縦横の検証

- 北・南向きの壁はX/Y、東・西向きの壁はZ/Y、床・天井はX/Zを2次元座標として扱います。
- POS1とPOS2は同じワールド・向き・平面で、範囲の対角になる額縁を選択してください。
- 選択範囲の幅・高さ・面積を計算し、ImageFrameの画像幅・高さ・マップID順序と照合します。
- 額縁の不足、重複、範囲外マップ、異なる画像マップの混在、縦横の不一致を検出した場合は登録を拒否します。
- 対象チャンクが未読み込みの場合は登録を拒否します。チャンクを強制ロードしません。
- 水平面（床・天井）は視点方向によるImageFrameのマップ順序の違いを考慮し、縦横を入れ替えた配置も検証します。

## コマンド

| コマンド | 内容 |
|---|---|
| `/imagerotate wand` | 専用ワンドを取得 |
| `/imagerotate pos1` | 見ている額縁をPOS1に設定 |
| `/imagerotate pos2` | 見ている額縁をPOS2に設定 |
| `/imagerotate create <id>` | 選択した画像範囲を登録 |
| `/imagerotate add <id> <url>` | 画像URLを追加 |
| `/imagerotate remove <id> <番号>` | 画像を削除 |
| `/imagerotate interval <id> <秒>` | 切り替え時間を設定 |
| `/imagerotate next <id>` | 次の画像へ切り替え |
| `/imagerotate pause <id>` | 一時停止 |
| `/imagerotate resume <id>` | 再開 |
| `/imagerotate status <id>` | 状態を表示 |
| `/imagerotate list` | 登録一覧 |
| `/imagerotate delete <id>` | ローテーション登録を削除（ImageFrame画像は残す） |
| `/imagerotate reload` | 設定を再読み込み |

## 画像のルール

- 登録時点のImageFrame画像URLを最初の画像として自動登録します。
- 自動切り替えには2枚以上の画像が必要です。
- 元画像が静止画なら静止画URL、GIFならGIF URLを追加してください。
- URLはHTTP/HTTPSのみです。ImageFrameのURL許可設定を尊重します。
- ImageFrameの既存マップIDを保持したままURLを更新するため、額縁を置き直す必要はありません。
- 元画像と追加画像の静止画/GIF種別が異なる場合は切り替え時に拒否し、問題発生時はローテーションを停止します。
- 1つのローテーション範囲には、1つのImageFrame画像だけを登録できます。別々の画像は別IDで登録してください。

## 負荷対策

- 毎Tickの範囲検索は行いません。
- 額縁検索はローテーション登録時だけ実施します。
- 画像取得・再描画はImageFrameの更新処理を非同期タスクから呼び出します。
- 同じ画像マップに複数のローテーションを登録できないようにします。
- 更新中の重複実行を防止し、URLエラー時は元URLに戻して安全のため該当ローテーションを停止します。
- 未読み込みチャンクは強制ロードしません。

## ビルド

Java 25とGradle 9.2.1を使用します。

```bash
gradle clean test build
```

成果物は `build/libs/ImageRotate.jar` です。GitHub Actionsでも同じテスト・ビルドを実行し、JARとSHA-256をArtifactsとして保存します。

## 権限

- `imagerotate.admin`：全コマンド・範囲設定（デフォルトはOP）

## 注意

このリポジトリの自動テストはクリックイベントの振り分け、額縁の向きごとの座標投影、縦横のマップID配置検証を対象にします。実サーバー上のクリック感・保護プラグインとの優先順位・画像配信元ごとの挙動は、Paper + ImageFrame環境での最終確認も必要です。
