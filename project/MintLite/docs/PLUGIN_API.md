# MintLite プラグイン API v1 (MintLite 2.8.0)

## 2種類のプラグイン
| 種類 | 見分け方 | 実行場所 |
|---|---|---|
| 従来型 | `apiVersion` なし | ページと同じ場所(2.3.1 と同じ動き)。`mint` は使えない |
| API型 | `"apiVersion": 1` | プラグインごとの隔離ワールド。ページや他のプラグインから `mint` は呼べない |

API型は、設定 → プラグインでスイッチを入れ、権限を許可すると動きます。シークレットウィンドウでは動きません。

## manifest.json
```json
{
  "id": "my-plugin", "name": "名前", "version": "1.0.0", "description": "説明",
  "apiVersion": 1, "enabled": false,
  "matches": ["https://example.com/*"],
  "js": ["content.js"], "css": ["style.css"], "background": "background.js",
  "permissions": ["storage", "tabs", "notifications", "alarms"],
  "quotaKb": 1024, "author": "", "license": "",
  "settings": [
    { "key": "on",    "label": "有効",   "type": "toggle", "default": true },
    { "key": "color", "label": "色",     "type": "select", "default": "blue", "options": [{"value":"blue","label":"青"},{"value":"red","label":"赤"}] },
    { "key": "name",  "label": "名前",   "type": "text",   "default": "", "description": "説明文" },
    { "key": "n",     "label": "秒",     "type": "number", "default": 5, "min": 1, "max": 60 },
    { "key": "run",   "label": "実行",   "type": "button" }
  ]
}
```
- ID は半角英数と `. _ -`、64文字まで。ファイルは1個2MB、合計6MBまで。
- `settings` を書くと、設定 → プラグインに設定欄が自動で作られ、変更はすぐ保存されます。
- 保存容量は既定 1MB(最大 5MB)。

## API(どれも Promise を返します)
### 設定(権限不要)
`mint.settings.get(key?)` / `set(key, value)` / `reset()` / `onChanged(fn(all))` / `onButton(fn({key}))`
```js
const all = await mint.settings.get();
mint.settings.onChanged(all => console.log(all.color));
```
### 保存(`storage`)
`mint.storage.local.get(key|[keys]|なし)` / `set(obj)` / `remove(key|[keys])` / `clear()` / `getBytesInUse()`
```js
const { count = 0 } = await mint.storage.local.get('count');
await mint.storage.local.set({ count: count + 1 });
```
### タブ(`getCurrent` 以外は `tabs`)
`query({active:true})` / `getCurrent()` / `get(id)` / `create({url, active})` / `update(id, {url, muted, pinned, active})` / `reload(id)` / `remove(id)` / `activate(id)`
タブ: `id, active, pinned, loading, audible, muted, discarded, suspended`。`url, title` は `tabs` 権限がある時だけ。
### イベント
`mint.events.` `onTabCreated` `onTabUpdated` `onTabRemoved` `onNavigation` `onPageReady` `onUrlChanged` `onVisibilityChanged` `onWindowStateChanged` `onBeforeClose`
タブに関するイベントは `{ tab, detail }`。ページ内のスクリプトには自分のタブの分だけ、background には全タブの分(`tabs` 権限が必要)が届きます。YouTube などのSPAのURL変化は `onUrlChanged` で分かります。`onBeforeClose` は完了を待ちません。
### background と通信(権限不要)
`mint.runtime.sendMessage(obj)`(ページ → background、返事を10秒まで待つ) / `onMessage(fn)`(返り値が返事) / `onStartup` / `onSuspend`(最小化) / `onResume`
background は必要な時だけ起き、30秒何もないと停止します。メモリ上の変数は残る前提にせず、`storage` に保存してください。
### 定期実行(`alarms`)
`mint.alarms.create(name, {delayInMinutes, periodInMinutes})`(最短0.5分、20個まで) / `clear(name?)` / `onAlarm(fn({name}))`
停止中のタブは起こしません。定期処理は background に書くのが確実です。
### 通知(`notifications`)
`mint.notifications.show({title, message, type:'info'|'warning'|'error', duration, id})` / `update` / `clear()` / `onClicked(fn({id}))`
1秒に1回まで、同じ内容は5秒間まとめます。表示時間は Windows の設定が優先されることがあります。
### その他
`mint.permissions.contains(name)`、`mint.debug.log/warn/error/getLogs/clearLogs`、`mint.plugin.getManifest/getVersion/onLoad/onUnload`

## エラーコード
| code | 意味 |
|---|---|
| PERMISSION_DENIED | 権限がない |
| NOT_IMPLEMENTED | 未実装の API |
| BAD_ARGUMENT / BAD_VALUE / BAD_URL | 引数の誤り |
| UNKNOWN_SETTING | manifest にない設定 |
| QUOTA_EXCEEDED / LIMIT / RATE_LIMITED | 上限超え(呼び出しは10秒に300回まで) |
| NO_TAB / NO_RECEIVER / TIMEOUT / DISABLED / INTERNAL | 対象なし・返事なし・無効・内部エラー |

## 無効にした時の注意
無効にすると API は使えなくなり、`onUnload` が呼ばれます。プラグインが自分で作ったタイマーや要素は、`onUnload` で片づけるか、ページを再読み込みしてください。

## 開発者モード
設定 → プラグイン →「プラグイン開発者モード」→ `Ctrl+Shift+D`。ログ、権限、検査(manifest・ファイル・JS構文)、イベントモニター、データのバックアップ/復元が使えます。

## 2.8.0 で追加した API
`manifest.json` の `permissions` に書いた権限が必要です(表の「権限」)。後から許可を求めたい権限は `optionalPermissions` に書き、`mint.permissions.request(name)` を呼びます。

| API | 権限 | 内容 |
|---|---|---|
| `ui.showToast({message, duration})` / `ui.confirm({title, message})` | 不要 | 画面下のお知らせ / OK・キャンセルの確認(5秒に1回まで) |
| `contextMenus.create({id, title, contexts})` / `remove(id)` / `removeAll()` / `onClicked(fn)` | 不要 | 右クリックメニュー(10個まで)。`contexts` は `page` `selection` `link` `image`。`matches` に合うページにだけ出ます |
| `commands.register({name, shortcut, title})` / `unregister(name)` / `getAll()` / `onCommand(fn)` | 不要 | `Alt+Shift+英数字` か `Ctrl+Shift+英数字`(本体が使うキーは不可) |
| `media.list()` / `getState(tabId?)` / `setMuted(tabId, bool)` / `play(tabId?)` / `pause` / `toggle` / `onChanged(fn)` | `media` | 音や動画 |
| `bookmarks.getAll()` / `search(q)` / `create({url, title})` / `remove(url)` / `onChanged(fn)` | `bookmarks` | ブックマーク |
| `history.search({query, maxResults})` / `deleteUrl(url)` / `onVisited(fn)` | `history` | 履歴 |
| `downloads.search({query})` / `pause(id)` / `resume(id)` / `cancel(id)` / `onCreated(fn)` / `onChanged(fn)` | `downloads` | ダウンロード(保存先のパスは渡しません。開始はできません) |
| `network.setBlockRules([...])` / `getBlockRules()` | `network` | URL に一致する通信を止める(`*` は任意の文字、100個まで)。ページ本体の移動は止めません |
| `tabs.keepAlive(tabId, bool)` / `tabs.setPriority(tabId, 'low'|'normal'|'high')` | `tabs` | 自動停止・スリープの調整 |
| `plugin.getState()` / `permissions.request(name)` | 不要 | 状態 / 追加の許可 |

`contextMenus` と `commands` の登録はブラウザを閉じると消えるので、スクリプトの先頭で毎回登録してください。

## まだない API
ダウンロードの開始、開発者コンソールでのコード実行。

## 2.9.0 で追加
### ツールバーボタン
```json
"action": { "title": "説明", "icon": "字" }
```
`icon` は2文字まで。ボタンは4個まで表示します。
| API | 内容 |
|---|---|
| `action.onClicked(fn)` | 押された時。表示中のタブの content script か background が受け取ります。受け取り手がなければ設定画面を開きます |
| `action.setBadge(text)` | ボタンの横の短い文字(4文字まで) |
| `action.setTitle(text)` | マウスを乗せた時の説明 |
| `action.openSettingsPage()` | 自分の設定画面を開く |

### 独自の設定画面
```json
"settingsPage": "settings.html", "settingsScript": "settings.js"
```
- ID は半角の小文字・数字・`-` だけにしてください(ホスト名に使うため)。
- 画面は `https://<ID>.mintplugin.example/` で開きます。
- `mint` を使えるのは `settingsScript` だけです。HTML に `<script>` で書いたものからは使えません。
- このページには、ほかのプラグインは入りません。

### 配布一覧
`project/MintLite/plugin-catalog/` に置き、`index.json` に各ファイルの SHA-256 を書きます。main に入ると設定 → プラグイン → 配布一覧に出ます。追加した直後は無効で、有効にする時に権限の許可を求めます。

## 2.3.1 からの移行
従来のプラグインは変更なしで動きます。API を使う場合は `apiVersion` と `permissions` を足してください。
