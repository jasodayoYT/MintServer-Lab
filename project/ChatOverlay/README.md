# ChatOverlay

Minecraft Java版のプレイヤーチャットとYouTubeライブチャットを、OBS Studioのブラウザソース1枚に統合表示するWindows向け軽量ツールです。

## ダウンロード

[ChatOverlay-Windows.zip](ChatOverlay-Windows.zip) をダウンロードして展開してください。中に完全なソースコード、設定例、テスト、READMEが含まれています。

## 主な仕様

- MinecraftはPaperサーバーの `logs/latest.log` を監視。サーバープラグイン不要です。
- `.uoh178` のような先頭ドット付きプレイヤー名を保持します。
- YouTubeは公式YouTube Data API v3の `liveChatMessages.streamList` を使用し、切断後はpageTokenで再接続します。
- OBS URL: `http://127.0.0.1:6876/overlay`
- OBS推奨サイズ: 420 × 320
- 最新20件のみをDOMに保持します。
- Node.js 20.11以上。npm依存パッケージはありません。

詳細な初期設定・APIキー設定・24時間運用の制限は、ZIP内の `ChatOverlay/README.md` を参照してください。
