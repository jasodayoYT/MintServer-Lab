# MintLite Utility Plugin Pack 1.0.0

MintLite 2.4.0以降のプラグインAPI v1向けに作成した、独立プラグイン4本のセットです。MintLite本体のソース・設定・更新処理は変更しません。

## 収録プラグイン

| フォルダー | プラグイン | 主な機能 |
|---|---|---|
| tab-manager | TabManager | 同一URLの重複タブ検出、タブ数の警告 |
| focus-timer | FocusTimer | 集中・休憩タイマー、通知 |
| web-customizer | WebCustomizer | サイト別ダーク表示、文字サイズ・行間、要素調整、追加CSS |
| translate-assistant | TranslateAssistant | 選択した文章をGoogle翻訳で開く |

## インストール

1. ZIPを展開します。
2. 収録されている4つのフォルダーをそれぞれ %AppData%\MintLite\plugins\ にコピーします。
3. MintLiteを再起動します。
4. 設定 → プラグインで、必要なプラグインを個別に有効化します。
5. 各プラグインの設定を必要に応じて変更します。

プラグインは初期状態で無効です。必要なものだけ有効化してください。

## API・権限

MintLite Plugin API v1を使用します。必要なプラグインだけに権限を宣言しています。

- TabManager: tabs / notifications
- FocusTimer: storage / alarms / notifications
- WebCustomizer: storage
- TranslateAssistant: tabs

## 制限

- MintLiteの ui、network、contextMenus APIは未実装のため使用していません。
- TranslateAssistantは選択文字列をGoogle翻訳のURLに含めて新しいタブで開きます。翻訳はGoogle翻訳側で行われます。選択内容がGoogleへ送信されることを理解したうえで使用してください。
- WebCustomizerはページDOMへCSSを適用するため、サイト側のデザインによっては表示が崩れる場合があります。設定を無効にするか対象ドメインを限定してください。
- 実際のWebサイトとWindows上のMintLiteを使った実機E2Eテストは実施していません。CIではmanifest・ファイル構成・JavaScript構文を検証します。

作成にはAIを使用しています。
