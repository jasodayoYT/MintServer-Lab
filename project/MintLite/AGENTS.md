# MintLite 開発メモ(人間・AI共通)

> 作成にはAIを使用しています。どのAIでも、このファイルの手順で更新できます。

## 構成
- `src/` C#(.NET Framework 4.8 / WinForms / WebView2)。`MainForm*.cs` が本体(partial)、`Features.cs` に更新・テーマ・各種スクリプト、`Store.cs` に設定と保存先、`Translator.cs` に翻訳。
- `pages/` 内部ページ(HTML/CSS/JS)。ビルド時にexeへ埋め込まれ、`%AppData%\MintLite\pages` に展開される。インラインJS禁止(CSPで `script-src 'self'`)。画面に出す文字は `textContent` で入れる(`innerHTML` にデータを入れない)。
- `fonts/` 丸ゴシック(Zen Maru Gothic, OFL)。
- `MintLite.csproj` の `<Version>` が配布バージョン。

## 更新手順(これだけでリリースされる)
1. `main` から作業ブランチを作る(例 `mintlite-2.4.0`)。
2. コードを直し、`MintLite.csproj` の `<Version>` を上げ、`CHANGELOG.md` の先頭に追記する。
3. push する。GitHub Actions(`.github/workflows/mintlite.yml`)が Windows でビルド → 自己テスト → 実機操作テストと性能比較(`tests/e2e.py`)。
4. 成功を確認してから `main` にマージする。リリース `mintlite-vX.Y.Z`(zip と `.sha256`)は `main` でだけ作成される(既にある版は上書きしない)。
- ローカルにWindows環境がなくてもCIだけでビルドできる。コンパイルエラーは Actions のログで確認する。

## 守ること
- 更新の確認先は `Settings.UpdateRepo`(`jasodayoYT/MintServer-Lab`)とタグ `mintlite-v` に**固定**。設定画面から変更できるようにしない。
- Discord Webhook・GitHubトークン・パスワードは暗号化(DPAPI)して保存し、画面・ログ・リポジトリに出さない。Webhookの値をコードやドキュメントに書かない(CIでは Secret `DISCORD_WEBHOOK_URL`)。
- タブの停止は `TrySuspendAsync`/`Resume` だけを使う(`MemoryUsageTargetLevel` と併用しない)。ワーキングセットの解放は手動ボタンのみ。
- SmartScreen や部品更新を止める起動引数は追加しない。
- 検索の初期値はGoogle(`Settings.DefaultSearch`)。独自検索は削除済み。
- 実機(Windows)で確認できていないことは「未確認」と書く。READMEには「作成にはAIを使用しています」の一文を残す。

## 自己テスト(CIで実行)
`MintLite.exe --selftest-settings|--selftest-translate|--selftest-update|--selftest-discord <出力ファイル>`
