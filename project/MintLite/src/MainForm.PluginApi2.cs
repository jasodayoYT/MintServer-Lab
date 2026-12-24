using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace MintLite
{
    class PluginMenuItem { public string PluginId, Id, Title; public string[] Contexts; }
    class PluginCommand { public string PluginId, Name, Title, Shortcut; public Keys Keys; }

    // 2.8.0 で追加した API: ui / media / contextMenus / commands / network / downloads / bookmarks / history / tabs.keepAlive ほか
    partial class MainForm
    {
        readonly List<PluginMenuItem> pluginMenus = new List<PluginMenuItem>();
        readonly List<PluginCommand> pluginCommands = new List<PluginCommand>();
        readonly Dictionary<string, List<Regex>> pluginRules = new Dictionary<string, List<Regex>>();
        readonly Dictionary<int, CoreWebView2DownloadOperation> downloadOps = new Dictionary<int, CoreWebView2DownloadOperation>();
        DateTime lastConfirm = DateTime.MinValue;
        bool confirmOpen;

        /// <summary>イベントを受け取るのに権限が必要な名前空間</summary>
        static string EventPermission(string name)
        {
            foreach (var ns in new[] { "bookmarks", "history", "downloads", "media" })
                if (name.StartsWith(ns + ".", StringComparison.Ordinal)) return ns;
            return null;
        }

        static IDictionary<string, object> Obj(object[] a, int i)
        {
            var o = Arg(a, i) as IDictionary<string, object>;
            if (o == null) throw new PluginError("BAD_ARGUMENT", "オブジェクトを指定してください");
            return o;
        }

        static string Str(IDictionary<string, object> o, string key, int max, string fallback = "")
        {
            object v;
            string s = o != null && o.TryGetValue(key, out v) && v != null ? Convert.ToString(v) : fallback;
            return s.Length > max ? s.Substring(0, max) : s;
        }

        async Task<object> ApiExtraAsync(PluginContext c, string api, object[] a)
        {
            var p = c.Plugin;
            string id = p.Manifest.id;
            int dot = api.IndexOf('.');
            string space = dot > 0 ? api.Substring(0, dot) : api;
            if (space == "media" || space == "bookmarks" || space == "history" || space == "downloads" || space == "network") Need(p, space);

            switch (api)
            {
                // ---------------- plugin / permissions
                case "plugin.getState":
                    return new { id, version = p.Manifest.version, apiVersion = p.Manifest.apiVersion, enabled = p.Manifest.enabled, permissions = PluginData.Granted(id).ToArray() };
                case "permissions.request":
                    return await RequestPermissionAsync(p, Convert.ToString(Arg(a, 0)));

                // ---------------- tabs
                case "tabs.keepAlive":
                    {
                        Need(p, "tabs");
                        var t = FindTab(Arg(a, 0));
                        if (Arg(a, 1) == null || Convert.ToBoolean(a[1])) t.KeepAlive.Add(id); else t.KeepAlive.Remove(id);
                        SchedulePower();
                        return true;
                    }
                case "tabs.setPriority":
                    {
                        Need(p, "tabs");
                        var t = FindTab(Arg(a, 0));
                        string level = Convert.ToString(Arg(a, 1));
                        if (level != "low" && level != "normal" && level != "high") throw new PluginError("BAD_ARGUMENT", "low / normal / high を指定してください");
                        t.Priority = level == "low" ? -1 : level == "high" ? 1 : 0;
                        SchedulePower();
                        return true;
                    }

                // ---------------- ui
                case "ui.showToast":
                    {
                        var o = Arg(a, 0) as IDictionary<string, object>;
                        string text = o != null ? Str(o, "message", 120) : Convert.ToString(Arg(a, 0));
                        if (string.IsNullOrEmpty(text)) throw new PluginError("BAD_ARGUMENT", "message が必要です");
                        if (text.Length > 120) text = text.Substring(0, 120);
                        int ms = 2500;
                        if (o != null && o.ContainsKey("duration")) ms = Math.Max(1000, Math.Min(10000, Convert.ToInt32(o["duration"])));
                        ShowToast(p.Manifest.name + ": " + text, ms);
                        return true;
                    }
                case "ui.confirm":
                    {
                        var o = Obj(a, 0);
                        string title = Str(o, "title", 60), body = Str(o, "message", 300);
                        if (body.Length == 0) throw new PluginError("BAD_ARGUMENT", "message が必要です");
                        if (confirmOpen || (DateTime.Now - lastConfirm).TotalSeconds < 5) throw new PluginError("RATE_LIMITED", "確認画面は5秒に1回までです");
                        confirmOpen = true;
                        try
                        {
                            await Task.Yield(); // WebView2 のイベントの中では画面を開かない
                            return MessageBox.Show(this, body, "プラグイン「" + p.Manifest.name + "」" + (title.Length > 0 ? " - " + title : ""), MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
                        }
                        finally { confirmOpen = false; lastConfirm = DateTime.Now; }
                    }

                // ---------------- media
                case "media.list": return tabs.Where(IsAudible).Select(MediaState).ToList();
                case "media.getState": return MediaState(Arg(a, 0) == null ? c.Host.Tab ?? cur : FindTab(a[0]));
                case "media.setMuted":
                    {
                        var t = FindTab(Arg(a, 0));
                        if (t.Web == null) throw new PluginError("NO_TAB", "タブはスリープ中です");
                        t.Web.IsMuted = Convert.ToBoolean(Arg(a, 1));
                        RefreshBar();
                        return true;
                    }
                case "media.play":
                case "media.pause":
                case "media.toggle":
                    {
                        var t = Arg(a, 0) == null ? c.Host.Tab ?? cur : FindTab(a[0]);
                        if (t == null || t.Web == null || t.Suspended) throw new PluginError("NO_TAB", "タブは停止中です");
                        string op = api.Substring(6);
                        string js = "(function(op){var m=Array.prototype.slice.call(document.querySelectorAll('video,audio'));m.forEach(function(e){if(op==='pause'||(op==='toggle'&&!e.paused))e.pause();else{var r=e.play();if(r)r.catch(function(){})}});return m.length})(" + Store.J.Serialize(op) + ")";
                        int n;
                        int.TryParse(await t.Web.ExecuteScriptAsync(js), out n);
                        return n;
                    }

                // ---------------- contextMenus
                case "contextMenus.create":
                    {
                        var o = Obj(a, 0);
                        string mid = Str(o, "id", 60), title = Str(o, "title", 60);
                        if (mid.Length == 0 || title.Length == 0) throw new PluginError("BAD_ARGUMENT", "{id, title} が必要です");
                        var list = o.ContainsKey("contexts") ? o["contexts"] as object[] : null;
                        var contexts = list == null ? new[] { "page" } : list.Select(Convert.ToString).Where(x => x == "page" || x == "selection" || x == "link" || x == "image").ToArray();
                        if (contexts.Length == 0) throw new PluginError("BAD_ARGUMENT", "contexts は page / selection / link / image です");
                        pluginMenus.RemoveAll(m => m.PluginId == id && m.Id == mid);
                        if (pluginMenus.Count(m => m.PluginId == id) >= 10) throw new PluginError("LIMIT", "メニューは10個までです");
                        pluginMenus.Add(new PluginMenuItem { PluginId = id, Id = mid, Title = title, Contexts = contexts });
                        return true;
                    }
                case "contextMenus.remove": pluginMenus.RemoveAll(m => m.PluginId == id && m.Id == Convert.ToString(Arg(a, 0))); return true;
                case "contextMenus.removeAll": pluginMenus.RemoveAll(m => m.PluginId == id); return true;

                // ---------------- commands
                case "commands.register":
                    {
                        var o = Obj(a, 0);
                        string name = Str(o, "name", 60), title = Str(o, "title", 60), shortcut = Str(o, "shortcut", 30);
                        if (name.Length == 0) throw new PluginError("BAD_ARGUMENT", "{name, shortcut} が必要です");
                        Keys keys;
                        if (!TryParseShortcut(shortcut, out keys)) throw new PluginError("BAD_ARGUMENT", "ショートカットは Ctrl+Shift+英数字 か Alt+Shift+英数字 です(予約済みのキーは不可)");
                        if (pluginCommands.Any(x => x.Keys == keys && !(x.PluginId == id && x.Name == name))) throw new PluginError("CONFLICT", "そのキーは他の命令が使っています");
                        pluginCommands.RemoveAll(x => x.PluginId == id && x.Name == name);
                        if (pluginCommands.Count(x => x.PluginId == id) >= 10) throw new PluginError("LIMIT", "命令は10個までです");
                        pluginCommands.Add(new PluginCommand { PluginId = id, Name = name, Title = title, Shortcut = shortcut, Keys = keys });
                        return true;
                    }
                case "commands.unregister": pluginCommands.RemoveAll(x => x.PluginId == id && x.Name == Convert.ToString(Arg(a, 0))); return true;
                case "commands.getAll": return pluginCommands.Where(x => x.PluginId == id).Select(x => new { name = x.Name, title = x.Title, shortcut = x.Shortcut }).ToList();

                // ---------------- network
                case "network.setBlockRules":
                    {
                        var list = Arg(a, 0) as object[];
                        if (list == null) throw new PluginError("BAD_ARGUMENT", "文字列の配列を指定してください");
                        var rules = list.Select(Convert.ToString).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
                        if (rules.Count > 100) throw new PluginError("LIMIT", "ルールは100個までです");
                        if (rules.Any(x => x.Length > 200 || x.Replace("*", "").Length < 4)) throw new PluginError("BAD_ARGUMENT", "ルールは * を除いて4文字以上、200文字以下にしてください");
                        PluginData.SetRules(id, rules);
                        LoadPluginRules();
                        ApplyBlockAll();
                        return rules.Count;
                    }
                case "network.getBlockRules": return PluginData.Rules(id);

                // ---------------- downloads
                case "downloads.search":
                    {
                        var o = Arg(a, 0) as IDictionary<string, object>;
                        string q = Str(o, "query", 200);
                        return DOWNLOADS.Where(d => q.Length == 0 || Has(d.FileName, q) || Has(d.Url, q)).Take(100).Select(DownloadInfo).ToList();
                    }
                case "downloads.pause":
                case "downloads.resume":
                case "downloads.cancel":
                    {
                        CoreWebView2DownloadOperation op;
                        if (!downloadOps.TryGetValue(Convert.ToInt32(Arg(a, 0)), out op)) throw new PluginError("NOT_FOUND", "そのダウンロードはありません");
                        if (api == "downloads.pause") op.Pause();
                        else if (api == "downloads.cancel") op.Cancel();
                        else if (op.CanResume) op.Resume();
                        else throw new PluginError("NOT_RESUMABLE", "再開できません");
                        return true;
                    }

                // ---------------- bookmarks
                case "bookmarks.getAll": return BM.Select(b => new { title = b.Title, url = b.Url }).ToList();
                case "bookmarks.search":
                    {
                        string q = Convert.ToString(Arg(a, 0)) ?? "";
                        return BM.Where(b => Has(b.Title, q) || Has(b.Url, q)).Select(b => new { title = b.Title, url = b.Url }).ToList();
                    }
                case "bookmarks.create":
                    {
                        var o = Obj(a, 0);
                        string url = WebUrl(Str(o, "url", 2000)), title = Str(o, "title", 200);
                        if (BM.Any(b => b.Url == url)) return false;
                        if (BM.Count >= 2000) throw new PluginError("LIMIT", "ブックマークが多すぎます");
                        BM.Add(new Bookmark { Title = title.Length == 0 ? url : title, Url = url });
                        SaveBookmarks();
                        return true;
                    }
                case "bookmarks.remove":
                    {
                        bool removed = BM.RemoveAll(b => b.Url == Convert.ToString(Arg(a, 0))) > 0;
                        if (removed) SaveBookmarks();
                        return removed;
                    }

                // ---------------- history
                case "history.search":
                    {
                        var o = Arg(a, 0) as IDictionary<string, object>;
                        string q = Str(o, "query", 200);
                        int max = o != null && o.ContainsKey("maxResults") ? Math.Max(1, Math.Min(200, Convert.ToInt32(o["maxResults"]))) : 50;
                        return HIST.Where(h => q.Length == 0 || Has(h.Title, q) || Has(h.Url, q)).Take(max).Select(h => new { title = h.Title, url = h.Url, time = h.Time }).ToList();
                    }
                case "history.deleteUrl":
                    {
                        int n = HIST.RemoveAll(h => h.Url == Convert.ToString(Arg(a, 0)));
                        if (n > 0 && !inPrivate) Store.Save("history.json", HIST);
                        return n;
                    }

                default: throw new PluginError("NOT_IMPLEMENTED", "この API は未実装です: " + api);
            }
        }

        async Task<object> RequestPermissionAsync(LoadedPlugin p, string perm)
        {
            if (Has(p, perm)) return true;
            if (!PluginData.KnownPermissions.Contains(perm) || !(p.Manifest.optionalPermissions ?? new string[0]).Contains(perm))
                throw new PluginError("PERMISSION_DENIED", "manifest.json の optionalPermissions にない権限です: " + perm);
            if (confirmOpen || (DateTime.Now - lastConfirm).TotalSeconds < 5) throw new PluginError("RATE_LIMITED", "確認画面は5秒に1回までです");
            confirmOpen = true;
            try
            {
                await Task.Yield();
                if (MessageBox.Show(this, p.Manifest.name + " が追加の権限を求めています。\n\n・" + PermissionLabel(perm) + "\n\n許可しますか？", "プラグインの許可", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return false;
                PluginData.Grant(p.Manifest.id, PluginData.Granted(p.Manifest.id).Concat(new[] { perm }));
                return true;
            }
            finally { confirmOpen = false; lastConfirm = DateTime.Now; }
        }

        static string PermissionLabel(string perm)
        {
            switch (perm)
            {
                case "storage": return "データの保存";
                case "tabs": return "タブの一覧・URL・操作";
                case "notifications": return "通知の表示";
                case "alarms": return "定期的な実行";
                case "media": return "音や動画の再生・ミュートの操作";
                case "bookmarks": return "ブックマークの読み取り・変更";
                case "history": return "閲覧履歴の読み取り・削除";
                case "downloads": return "ダウンロードの一覧と中断";
                case "network": return "指定した通信のブロック";
                default: return perm + "(未対応)";
            }
        }

        object MediaState(Tab t)
        {
            if (t == null) return null;
            bool muted = false;
            try { muted = t.Web != null && t.Web.IsMuted; } catch { }
            return new { tabId = t.Id, audible = IsAudible(t), muted };
        }

        static object DownloadInfo(DownloadItem d) { return new { id = d.Id, fileName = d.FileName, url = d.Url, state = d.State, received = d.Received, total = d.Total }; }

        static bool TryParseShortcut(string s, out Keys keys)
        {
            keys = Keys.None;
            var m = Regex.Match(s ?? "", @"^(Ctrl|Alt)\+Shift\+([A-Z0-9])$", RegexOptions.IgnoreCase);
            if (!m.Success) return false;
            bool ctrl = m.Groups[1].Value.Equals("Ctrl", StringComparison.OrdinalIgnoreCase);
            char ch = char.ToUpperInvariant(m.Groups[2].Value[0]);
            if (ctrl && "ABCDIJMNOSTW".IndexOf(ch) >= 0) return false; // 本体とページの開発者ツールが使う
            keys = (char.IsDigit(ch) ? Keys.D0 + (ch - '0') : Keys.A + (ch - 'A')) | Keys.Shift | (ctrl ? Keys.Control : Keys.Alt);
            return true;
        }

        /// <summary>プラグインの命令のショートカット。処理したら true。</summary>
        bool RunPluginCommand(Keys keys)
        {
            var cmd = pluginCommands.FirstOrDefault(x => x.Keys == keys);
            if (cmd == null) return false;
            DeliverToPlugin(cmd.PluginId, cur, "commands.onCommand", new { name = cmd.Name, tab = cur == null ? 0 : cur.Id });
            return true;
        }

        /// <summary>background が受け取っていればそちら、無ければそのタブのページ内スクリプトへ届ける</summary>
        void DeliverToPlugin(string pluginId, Tab tab, string name, object data)
        {
            var list = AllContexts().Where(x => x.Plugin.Manifest.id == pluginId && x.Events.Contains(name) && (x.Host.Tab == null || x.Host.Tab == tab)).ToList();
            var bg = list.FirstOrDefault(x => x.Host.Tab == null);
            var to = bg ?? list.FirstOrDefault();
            if (to != null) Send(to, name, data);
        }

        void AddPluginMenuItems(Tab t, IList<CoreWebView2ContextMenuItem> items, CoreWebView2ContextMenuTarget tg)
        {
            if (pluginMenus.Count == 0 || inPrivate) return;
            bool separated = false;
            foreach (var m in pluginMenus.ToList())
            {
                var p = Plugins.List.FirstOrDefault(x => x.Manifest.id == m.PluginId);
                if (p == null || !Active(p) || !Plugins.Matches(p, t.Url)) continue;
                string kind = tg.HasSelection && m.Contexts.Contains("selection") ? "selection"
                    : tg.HasLinkUri && m.Contexts.Contains("link") ? "link"
                    : tg.Kind == CoreWebView2ContextMenuTargetKind.Image && m.Contexts.Contains("image") ? "image"
                    : m.Contexts.Contains("page") ? "page" : null;
                if (kind == null) continue;
                var data = new
                {
                    menuItemId = m.Id, context = kind, tab = t.Id, pageUrl = t.Url,
                    selectionText = kind == "selection" ? tg.SelectionText : null,
                    linkUrl = kind == "link" ? tg.LinkUri : null,
                    srcUrl = kind == "image" ? tg.SourceUri : null
                };
                if (!separated) { items.Add(env.CreateContextMenuItem("", null, CoreWebView2ContextMenuItemKind.Separator)); separated = true; }
                var it = env.CreateContextMenuItem(m.Title, null, CoreWebView2ContextMenuItemKind.Command);
                string pid = m.PluginId;
                it.CustomItemSelected += (s, e) => DeliverToPlugin(pid, t, "contextMenus.onClicked", data);
                items.Add(it);
            }
        }

        void LoadPluginRules()
        {
            pluginRules.Clear();
            if (inPrivate) return;
            foreach (var p in Plugins.List.Where(x => Active(x) && Has(x, "network")))
            {
                var list = PluginData.Rules(p.Manifest.id).Select(x => new Regex(Regex.Escape(x).Replace("\\*", ".*"), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50))).ToList();
                if (list.Count > 0) pluginRules[p.Manifest.id] = list;
            }
        }

        bool PluginBlocked(string url)
        {
            if (pluginRules.Count == 0 || url.StartsWith("https://mint.example/", StringComparison.OrdinalIgnoreCase)) return false;
            if (url.Length > 4000) url = url.Substring(0, 4000);
            try { return pluginRules.Values.Any(l => l.Any(r => r.IsMatch(url))); }
            catch (RegexMatchTimeoutException) { return false; }
        }

        /// <summary>無効になったプラグインが登録したものを片づける</summary>
        void CleanPluginRegistrations()
        {
            Func<string, bool> gone = id => !Plugins.List.Any(p => p.Manifest.id == id && Active(p));
            pluginMenus.RemoveAll(m => gone(m.PluginId));
            pluginCommands.RemoveAll(x => gone(x.PluginId));
            foreach (var t in tabs) t.KeepAlive.RemoveWhere(x => gone(x));
            LoadPluginRules();
            ApplyBlockAll();
        }
    }
}
