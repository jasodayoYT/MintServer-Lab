using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace MintLite
{
    partial class MainForm
    {
        const string DevUrl = "https://mint.local/dev.html";
        bool devEvents;
        readonly LinkedList<object> devEventLog = new LinkedList<object>();

        void AddDevEvent(string name, Tab t)
        {
            devEventLog.AddFirst(new { time = DateTime.Now.ToString("HH:mm:ss"), name, tab = t == null ? 0 : t.Id });
            while (devEventLog.Count > 200) devEventLog.RemoveLast();
        }

        void OpenDevPage()
        {
            if (!S.DevMode) return;
            var open = tabs.FirstOrDefault(x => x.Url == DevUrl);
            Fire(SelectTabAsync(open ?? AddTab(DevUrl, "開発者モード", true)));
        }

        List<object> PluginList(bool detail)
        {
            return Plugins.List.Select(p =>
            {
                var m = p.Manifest;
                var granted = PluginData.Granted(m.id);
                return (object)new
                {
                    id = m.id, name = m.name, version = m.version, description = m.description, author = m.author, license = m.license,
                    enabled = m.enabled, api = p.IsApi, apiVersion = m.apiVersion,
                    permissions = m.permissions ?? new string[0], granted = granted.ToArray(),
                    needsApproval = p.IsApi && m.enabled && !PluginData.HasGrantRecord(m.id),
                    settings = p.IsApi ? m.settings : new PluginSetting[0],
                    values = p.IsApi ? PluginData.Settings(m.id, m.settings) : new Dictionary<string, object>(),
                    error = p.Error,
                    matches = detail ? m.matches : null, js = detail ? m.js : null, css = detail ? m.css : null, background = detail ? m.background : null,
                    storageBytes = detail && p.IsApi ? PluginData.StorageBytes(m.id) : 0,
                    scriptBytes = (p.CombinedJs ?? "").Length + (p.BackgroundJs ?? "").Length + (p.CombinedCss ?? "").Length,
                    contexts = detail ? AllContexts().Count(c => c.Plugin == p) : 0,
                    errors = detail ? PluginData.Logs.Count(l => l.plugin == m.id && l.level == "ERROR") : 0
                };
            }).ToList();
        }

        /// <summary>内部ページ(mint.local)からのプラグイン操作。処理したら true。</summary>
        bool HandlePluginMessage(Tab t, string cmd, Dictionary<string, object> msg)
        {
            Func<string, string> s = k => msg.ContainsKey(k) ? Convert.ToString(msg[k]) : "";
            var p = Plugins.List.FirstOrDefault(x => x.Manifest.id == s("id"));
            switch (cmd)
            {
                case "togglePlugin":
                    bool on = Convert.ToBoolean(msg["enabled"]);
                    if (p != null && on && p.IsApi)
                    {
                        var perms = p.Manifest.permissions ?? new string[0];
                        var labels = new Dictionary<string, string> { { "storage", "データの保存" }, { "tabs", "タブの一覧・URL・操作" }, { "notifications", "通知の表示" }, { "alarms", "定期的な実行" } };
                        string list = perms.Length == 0 ? "(追加の権限なし)" : string.Join("\n", perms.Select(x => "・" + (labels.ContainsKey(x) ? labels[x] : x + "(未対応)")));
                        if (MessageBox.Show(this, p.Manifest.name + " を有効にしますか？\n\n一致するページの内容を読み書きできます。\n\n使う権限:\n" + list, "プラグインの許可", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                        { SendSettingsToWeb(t.Web); return true; }
                        PluginData.Grant(p.Manifest.id, perms);
                    }
                    Plugins.Toggle(s("id"), on);
                    PluginsChanged();
                    Emit(on ? "plugin.load" : "plugin.unload", null);
                    SendSettingsToWeb(t.Web);
                    return true;
                case "reloadPlugins": Plugins.Load(); PluginsChanged(); SendSettingsToWeb(t.Web); return true;
                case "createSamplePlugin": Plugins.CreateSamplePlugin(); Plugins.CreateApiSample(); PluginsChanged(); SendSettingsToWeb(t.Web); return true;
                case "setPluginSetting":
                    if (p == null) return true;
                    try { PluginData.SetSetting(p.Manifest.id, p.Manifest.settings, s("key"), msg["value"]); SettingsChanged(p.Manifest.id); }
                    catch (PluginError ex) { ToastTo(t.Web, ex.Message); }
                    return true;
                case "resetPluginSettings": if (p != null) { PluginData.ResetSettings(p.Manifest.id); SettingsChanged(p.Manifest.id); SendSettingsToWeb(t.Web); } return true;
                case "pluginButton": if (p != null) foreach (var c in AllContexts().Where(x => x.Plugin == p && x.Events.Contains("settings.onButton"))) Send(c, "settings.onButton", new { key = s("key") }); return true;
                case "removePlugin": RemovePlugin(p); SendSettingsToWeb(t.Web); return true;
            }
            if (!cmd.StartsWith("dev", StringComparison.Ordinal)) return false;
            if (!S.DevMode) return true;
            switch (cmd)
            {
                case "devData": SendDevData(t.Web); break;
                case "devEvents": devEvents = Convert.ToBoolean(msg["on"]); if (!devEvents) devEventLog.Clear(); SendDevData(t.Web); break;
                case "devClearLogs": PluginData.Logs.Clear(); SendDevData(t.Web); break;
                case "devExport": ExportLogs(t.Web, s("format")); break;
                case "devValidate": Fire(ValidateAsync(t.Web, p)); break;
                case "devBackup": if (p != null) Backup(t.Web, p); break;
                case "devRestore": if (p != null) Restore(t.Web, p); break;
            }
            return true;
        }

        void RemovePlugin(LoadedPlugin p)
        {
            if (p == null) return;
            var r = MessageBox.Show(this, p.Manifest.name + " を削除します。\n\n保存データも削除しますか？\n「はい」: プラグインとデータを削除\n「いいえ」: データは残す", "プラグインの削除", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
            if (r == DialogResult.Cancel) return;
            try
            {
                System.IO.Directory.Delete(p.Dir, true);
                if (r == DialogResult.Yes) PluginData.DeleteData(p.Manifest.id);
                PluginData.Revoke(p.Manifest.id);
            }
            catch (Exception ex) { Log.Error("plugin-remove", ex); MessageBox.Show(this, "削除できませんでした", "MintLite"); }
            Plugins.Load();
            PluginsChanged();
        }

        void SendDevData(CoreWebView2 web)
        {
            MeasureMemory();
            Post(web, new { cmd = "devData", app = UpdateChecker.CurrentVersion, api = Plugins.ApiVersion, plugins = PluginList(true), logs = PluginData.Logs.ToList(), events = devEventLog.ToList(), watching = devEvents, notices = notifyHistory.ToList(), alarms = alarms.Select(a => new { plugin = a.Key.Split('\n')[0], name = a.Key.Split('\n')[1], at = a.Value.ToString("HH:mm:ss") }).ToList(), memMb = memWs, privateMb = memPrivate, processes = MintPids().Length });
        }

        void ExportLogs(CoreWebView2 web, string format)
        {
            bool json = format == "json";
            using (var d = new SaveFileDialog { FileName = "mintlite-plugin-log." + (json ? "json" : "txt"), Filter = json ? "JSON|*.json" : "テキスト|*.txt" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string body = json ? Store.J.Serialize(PluginData.Logs.ToList())
                        : string.Join("\r\n", PluginData.Logs.Select(l => l.time + " " + l.level + " [" + l.plugin + "] " + l.action + " " + l.code + " " + l.message));
                    File.WriteAllText(d.FileName, body, Encoding.UTF8);
                    ToastTo(web, "書き出しました");
                }
                catch (Exception ex) { ToastTo(web, "失敗しました: " + ex.Message); }
            }
        }

        void Backup(CoreWebView2 web, LoadedPlugin p)
        {
            using (var d = new SaveFileDialog { FileName = p.Manifest.id + "-data.json", Filter = "JSON|*.json" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(d.FileName, Store.J.Serialize(new { storage = PluginData.StorageGet(p.Manifest.id, null), settings = PluginData.Settings(p.Manifest.id, p.Manifest.settings) }), Encoding.UTF8);
                    ToastTo(web, "バックアップしました");
                }
                catch (Exception ex) { ToastTo(web, "失敗しました: " + ex.Message); }
            }
        }

        void Restore(CoreWebView2 web, LoadedPlugin p)
        {
            using (var d = new OpenFileDialog { Filter = "JSON|*.json" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    if (new FileInfo(d.FileName).Length > 6 * 1024 * 1024) throw new PluginError("LIMIT", "ファイルが大きすぎます");
                    var o = (Dictionary<string, object>)Store.J.DeserializeObject(File.ReadAllText(d.FileName, Encoding.UTF8));
                    if (o.ContainsKey("storage")) PluginData.StorageSet(p.Manifest.id, o["storage"], p.Manifest.quotaKb);
                    var set = o.ContainsKey("settings") ? o["settings"] as Dictionary<string, object> : null;
                    if (set != null) foreach (var kv in set) { try { if (kv.Value != null) PluginData.SetSetting(p.Manifest.id, p.Manifest.settings, kv.Key, kv.Value); } catch (PluginError) { } }
                    SettingsChanged(p.Manifest.id);
                    ToastTo(web, "復元しました");
                }
                catch (Exception ex) { ToastTo(web, "復元できませんでした: " + ex.Message); }
            }
        }

        /// <summary>manifest・ファイル・権限・JS構文を調べる。JS は実行せずにコンパイルだけする。</summary>
        async Task ValidateAsync(CoreWebView2 web, LoadedPlugin p)
        {
            if (p == null || web == null) return;
            var r = new List<object>();
            Action<bool, string, string> add = (ok, name, fix) => r.Add(new { ok, name, fix = ok ? "" : fix });
            try
            {
                var m = p.Manifest;
                add(p.Error.Length == 0, "manifest.json", p.Error);
                add(!p.IsApi || PluginData.IsValidId(m.id), "プラグインID", "半角英数と . _ - だけ、64文字までにしてください");
                add(!p.IsApi || m.apiVersion == Plugins.ApiVersion, "API バージョン", "apiVersion は " + Plugins.ApiVersion + " にしてください");
                foreach (var perm in m.permissions ?? new string[0]) add(PluginData.KnownPermissions.Contains(perm), "権限 " + perm, "未対応の権限です");
                foreach (var pat in m.matches ?? new string[0]) add(pat == "<all_urls>" || pat.Contains("://"), "URL条件 " + pat, "例: https://example.com/*");
                var files = (m.js ?? new string[0]).Concat(m.css ?? new string[0]).Concat(string.IsNullOrEmpty(m.background) ? new string[0] : new[] { m.background });
                foreach (var rel in files)
                {
                    string fp = Plugins.SafePath(p.Dir, rel);
                    bool ok = fp != null && File.Exists(fp) && new FileInfo(fp).Length <= 2 * 1024 * 1024;
                    add(ok, "ファイル " + rel, "フォルダ内にあり、2MB以下か確認してください");
                    if (!ok || !rel.EndsWith(".js", StringComparison.OrdinalIgnoreCase)) continue;
                    await Cdp(web, "Runtime.enable", null);
                    var res = (Dictionary<string, object>)Store.J.DeserializeObject(await Cdp(web, "Runtime.compileScript", new { expression = File.ReadAllText(fp, Encoding.UTF8), sourceURL = "plugin-check.js", persistScript = false }));
                    object ex;
                    string detail = "";
                    if (res.TryGetValue("exceptionDetails", out ex))
                    {
                        var d = (Dictionary<string, object>)ex;
                        detail = (Convert.ToInt32(d["lineNumber"]) + 1) + " 行目の構文を確認してください";
                    }
                    add(detail.Length == 0, "JS構文 " + rel, detail);
                }
            }
            catch (Exception ex) { Log.Error("plugin-validate", ex); add(false, "検査", "検査に失敗しました"); }
            Post(web, new { cmd = "devValidation", id = p.Manifest.id, results = r });
        }
    }
}
