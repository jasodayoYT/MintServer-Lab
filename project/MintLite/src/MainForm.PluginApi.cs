using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace MintLite
{
    /// <summary>1つの WebView(タブ、または裏の実行ページ)に作った隔離ワールドの一覧</summary>
    class PluginWorlds
    {
        public CoreWebView2 Web;
        public Tab Tab; // 裏の実行ページは null
        public bool Ready;
        public readonly Dictionary<int, PluginContext> Contexts = new Dictionary<int, PluginContext>();
    }

    class PluginContext
    {
        public int Id;
        public LoadedPlugin Plugin;
        public PluginWorlds Host;
        public readonly HashSet<string> Events = new HashSet<string>();
        public DateTime WindowStart = DateTime.Now;
        public int Calls;
    }

    partial class MainForm
    {
        readonly Dictionary<CoreWebView2, PluginWorlds> worlds = new Dictionary<CoreWebView2, PluginWorlds>();
        readonly Dictionary<int, TaskCompletionSource<object>> messages = new Dictionary<int, TaskCompletionSource<object>>();
        readonly Dictionary<string, DateTime> alarms = new Dictionary<string, DateTime>();   // "id\nname" → 次の時刻
        readonly Dictionary<string, double> alarmEvery = new Dictionary<string, double>();  // 繰り返し(分)
        readonly LinkedList<object> notifyHistory = new LinkedList<object>();
        Timer alarmTimer, bgIdleTimer;
        Panel bgHost;
        CoreWebView2Controller bgCtl;
        PluginWorlds bgWorlds;
        bool bgStarting;
        NotifyIcon trayIcon;
        string trayOwner, trayId, lastNotice;
        DateTime lastNoticeAt;
        int messageSeq;

        static bool Has(LoadedPlugin p, string perm) { return ((p.Manifest.permissions ?? new string[0]).Contains(perm) || (p.Manifest.optionalPermissions ?? new string[0]).Contains(perm)) && PluginData.Granted(p.Manifest.id).Contains(perm); }

        static void Need(LoadedPlugin p, string perm)
        {
            if (!Has(p, perm)) throw new PluginError("PERMISSION_DENIED", "権限がありません: " + perm);
        }

        /// <summary>有効で、利用者が設定画面で許可した API プラグインか</summary>
        static bool Active(LoadedPlugin p) { return p.Manifest.enabled && p.IsApi && PluginData.HasGrantRecord(p.Manifest.id); }

        async Task<string> Cdp(CoreWebView2 web, string method, object args)
        {
            return await web.CallDevToolsProtocolMethodAsync(method, Store.J.Serialize(args ?? new { }));
        }

        async Task<PluginWorlds> PrepareWorldsAsync(CoreWebView2 web, Tab tab)
        {
            PluginWorlds w;
            if (!worlds.TryGetValue(web, out w)) worlds[web] = w = new PluginWorlds { Web = web, Tab = tab };
            if (!w.Ready)
            {
                web.GetDevToolsProtocolEventReceiver("Runtime.bindingCalled").DevToolsProtocolEventReceived += (s, e) => OnBinding(w, e.ParameterObjectAsJson);
                await Cdp(web, "Runtime.enable", null);
                w.Ready = true;
            }
            return w;
        }

        async Task AddWorldAsync(PluginWorlds w, LoadedPlugin p, string frameId, string code, string css)
        {
            string name = "mint." + p.Manifest.id;
            await Cdp(w.Web, "Runtime.addBinding", new { name = "__mintCall", executionContextName = name });
            var r = (Dictionary<string, object>)Store.J.DeserializeObject(await Cdp(w.Web, "Page.createIsolatedWorld", new { frameId, worldName = name }));
            int ctx = Convert.ToInt32(r["executionContextId"]);
            w.Contexts[ctx] = new PluginContext { Id = ctx, Plugin = p, Host = w };
            await Eval(w.Web, ctx, PluginShim.Source);
            if (!string.IsNullOrEmpty(css)) await Eval(w.Web, ctx, "__mintStyle(" + Store.J.Serialize(css) + ")");
            if (!string.IsNullOrEmpty(code)) await Eval(w.Web, ctx, code);
        }

        Task Eval(CoreWebView2 web, int contextId, string expression) { return Cdp(web, "Runtime.evaluate", new { expression, contextId, silent = true }); }

        static async Task<string> MainFrameId(Func<Task<string>> getTree)
        {
            var tree = (Dictionary<string, object>)Store.J.DeserializeObject(await getTree());
            var frame = (Dictionary<string, object>)((Dictionary<string, object>)tree["frameTree"])["frame"];
            return Convert.ToString(frame["id"]);
        }

        /// <summary>ページの読み込み時: URL が一致する API プラグインだけを隔離ワールドで動かす</summary>
        async Task InjectApiPluginsAsync(Tab t)
        {
            var web = t.Web;
            if (web == null) return;
            PluginWorlds old;
            if (worlds.TryGetValue(web, out old)) old.Contexts.Clear(); // 前の文書のワールドは消えている
            if (inPrivate) return;
            string pageId = Plugins.PageId(t.Url); // プラグイン自身の設定画面では、そのプラグインの settingsScript だけを動かす
            var list = Plugins.List.Where(p => Active(p) && (pageId != null
                ? string.Equals(p.Manifest.id, pageId, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(p.SettingsJs)
                : Plugins.Matches(p, t.Url) && !string.IsNullOrEmpty(p.CombinedJs))).ToList();
            if (list.Count == 0) return;
            try
            {
                var w = await PrepareWorldsAsync(web, t);
                string frame = await MainFrameId(() => Cdp(web, "Page.getFrameTree", null));
                foreach (var p in list)
                {
                    if (t.Web != web) return;
                    try { await AddWorldAsync(w, p, frame, pageId != null ? p.SettingsJs : p.CombinedJs, pageId != null ? null : p.CombinedCss); }
                    catch (Exception ex) { PluginData.AddLog(p.Manifest.id, "ERROR", "load", ex.GetType().Name, ex.Message); }
                }
                Emit("events.onPageReady", new { url = t.Url }, t);
            }
            catch (Exception ex) { Log.Error("plugin-inject", ex); }
        }

        void ForgetWorlds(CoreWebView2 web) { if (web != null) worlds.Remove(web); }

        IEnumerable<PluginContext> AllContexts() { return worlds.Values.SelectMany(w => w.Contexts.Values).ToList(); }

        void Send(PluginContext c, string name, object data)
        {
            if (closing && name != "events.onBeforeClose") return;
            try
            {
                if (c.Host == bgWorlds) WakeBackground();
                Fire(Eval(c.Host.Web, c.Id, "globalThis.__mintEvent&&__mintEvent(" + Store.J.Serialize(name) + "," + Store.J.Serialize(data) + ")"));
            }
            catch (Exception ex) { Log.Error("plugin-event", ex); }
        }

        /// <summary>購読しているプラグインにだけ届ける。タブ内では自分のタブ、裏の実行ページは全タブ(tabs 権限が必要)。</summary>
        void Emit(string name, object data, Tab tab = null)
        {
            if (devEvents) AddDevEvent(name, tab);
            if (worlds.Count == 0) return;
            foreach (var c in AllContexts())
            {
                if (!c.Events.Contains(name)) continue;
                if (tab != null && c.Host.Tab != null && c.Host.Tab != tab) continue;
                object d = data;
                if (tab != null)
                {
                    if (c.Host.Tab == null && !Has(c.Plugin, name.StartsWith("media.", StringComparison.Ordinal) ? "media" : "tabs")) continue;
                    d = new { tab = TabInfo(tab, c.Plugin), detail = data };
                }
                Send(c, name, d);
            }
        }

        Dictionary<string, object> TabInfo(Tab t, LoadedPlugin p)
        {
            bool muted = false;
            try { muted = t.Web != null && t.Web.IsMuted; } catch { }
            var d = new Dictionary<string, object> { { "id", t.Id }, { "active", t == cur }, { "pinned", t.Pinned }, { "loading", t.Busy }, { "audible", IsAudible(t) }, { "muted", muted }, { "discarded", t.Ctl == null }, { "suspended", t.Suspended } };
            if (Has(p, "tabs")) { d["url"] = t.Url; d["title"] = t.Title; }
            return d;
        }

        void OnBinding(PluginWorlds w, string json)
        {
            PluginContext c = null;
            int id = 0;
            string api = "";
            try
            {
                var ev = (Dictionary<string, object>)Store.J.DeserializeObject(json);
                // 呼び出し元はホストが知っているワールド番号で決める(プラグイン側の申告は使わない)
                if (!w.Contexts.TryGetValue(Convert.ToInt32(ev["executionContextId"]), out c)) return;
                string payload = Convert.ToString(ev["payload"]);
                if (payload.Length > 256 * 1024) return;
                var m = (Dictionary<string, object>)Store.J.DeserializeObject(payload);
                id = Convert.ToInt32(m["id"]);
                api = Convert.ToString(m["api"]);
                var args = m["args"] as object[] ?? new object[0];
                if (!Active(c.Plugin)) throw new PluginError("DISABLED", "プラグインは無効です");
                if ((DateTime.Now - c.WindowStart).TotalSeconds >= 10) { c.WindowStart = DateTime.Now; c.Calls = 0; }
                if (++c.Calls > 300) throw new PluginError("RATE_LIMITED", "呼び出しが多すぎます(10秒に300回まで)");
                Fire(ReplyAsync(c, id, api, args));
            }
            catch (PluginError ex) { if (c != null) Reply(c, id, false, new { code = ex.Code, message = ex.Message }); PluginData.AddLog(c == null ? "" : c.Plugin.Manifest.id, "WARN", api, ex.Code, ex.Message); }
            catch (Exception ex) { Log.Error("plugin-call", ex); }
        }

        async Task ReplyAsync(PluginContext c, int id, string api, object[] args)
        {
            try { Reply(c, id, true, await ApiAsync(c, api, args)); }
            catch (PluginError ex) { PluginData.AddLog(c.Plugin.Manifest.id, "WARN", api, ex.Code, ex.Message); Reply(c, id, false, new { code = ex.Code, message = ex.Message }); }
            catch (Exception ex) { PluginData.AddLog(c.Plugin.Manifest.id, "ERROR", api, ex.GetType().Name, "内部エラー"); Log.Error("plugin-api", ex); Reply(c, id, false, new { code = "INTERNAL", message = "内部エラー" }); }
        }

        void Reply(PluginContext c, int id, bool ok, object value)
        {
            Fire(Eval(c.Host.Web, c.Id, "globalThis.__mintReply&&__mintReply(" + id + "," + (ok ? "true" : "false") + "," + Store.J.Serialize(value) + ")"));
        }

        static string WebUrl(object o)
        {
            Uri u;
            if (!Uri.TryCreate(Convert.ToString(o), UriKind.Absolute, out u) || (u.Scheme != "http" && u.Scheme != "https") || u.Host.Equals("mint.example", StringComparison.OrdinalIgnoreCase))
                throw new PluginError("BAD_URL", "http / https の URL だけ指定できます");
            return u.AbsoluteUri;
        }

        Tab FindTab(object id)
        {
            var t = tabs.FirstOrDefault(x => x.Id == Convert.ToInt32(id));
            if (t == null) throw new PluginError("NO_TAB", "タブがありません");
            return t;
        }

        static object Arg(object[] a, int i) { return i < a.Length ? a[i] : null; }

        async Task<object> ApiAsync(PluginContext c, string api, object[] a)
        {
            var p = c.Plugin;
            var mf = p.Manifest;
            string id = mf.id;
            switch (api)
            {
                case "subscribe":
                    string name = Convert.ToString(Arg(a, 0));
                    string need = EventPermission(name);
                    if (need != null) Need(p, need);
                    c.Events.Add(name);
                    if (name == "runtime.onStartup" && c.Host == bgWorlds) Send(c, name, null);
                    return null;
                case "settings.registerPage": return true; // 設定画面は manifest.json の settings から作る
                case "settings.get":
                    var all = PluginData.Settings(id, mf.settings);
                    if (Arg(a, 0) == null) return all;
                    object v; all.TryGetValue(Convert.ToString(a[0]), out v); return v;
                case "settings.set": PluginData.SetSetting(id, mf.settings, Convert.ToString(Arg(a, 0)), Arg(a, 1)); SettingsChanged(id); return true;
                case "settings.reset": PluginData.ResetSettings(id); SettingsChanged(id); return true;
                case "storage.get": Need(p, "storage"); return PluginData.StorageGet(id, Arg(a, 0));
                case "storage.set": Need(p, "storage"); PluginData.StorageSet(id, Arg(a, 0), mf.quotaKb); return true;
                case "storage.remove": Need(p, "storage"); PluginData.StorageRemove(id, Arg(a, 0)); return true;
                case "storage.clear": Need(p, "storage"); PluginData.StorageClear(id); return true;
                case "storage.getBytesInUse": Need(p, "storage"); return PluginData.StorageBytes(id);
                case "tabs.getCurrent": var mine = c.Host.Tab ?? cur; return mine == null ? null : TabInfo(mine, p);
                case "tabs.query":
                    Need(p, "tabs");
                    var q = Arg(a, 0) as IDictionary<string, object>;
                    var list = tabs.Select(t => TabInfo(t, p)).ToList();
                    if (q != null) list = list.Where(d => q.All(kv => d.ContainsKey(kv.Key) && Equals(Convert.ToString(d[kv.Key]), Convert.ToString(kv.Value)))).ToList();
                    return list;
                case "tabs.get": Need(p, "tabs"); return TabInfo(FindTab(Arg(a, 0)), p);
                case "tabs.create":
                    Need(p, "tabs");
                    if (tabs.Count >= 50) throw new PluginError("LIMIT", "タブが多すぎます");
                    var o = Arg(a, 0) as IDictionary<string, object>;
                    if (o == null || !o.ContainsKey("url")) throw new PluginError("BAD_ARGUMENT", "{url} を指定してください");
                    var nt = AddTab(WebUrl(o["url"]), null, true);
                    if (!o.ContainsKey("active") || Convert.ToBoolean(o["active"])) await SelectTabAsync(nt);
                    return TabInfo(nt, p);
                case "tabs.update":
                    Need(p, "tabs");
                    var ut = FindTab(Arg(a, 0));
                    var u = Arg(a, 1) as IDictionary<string, object>;
                    if (u == null) throw new PluginError("BAD_ARGUMENT", "変更内容を指定してください");
                    if (u.ContainsKey("url")) { ut.Url = WebUrl(u["url"]); if (ut.Web != null) { ShowIfCurrent(ut); ut.Web.Navigate(ut.Url); } }
                    if (u.ContainsKey("muted") && ut.Web != null) ut.Web.IsMuted = Convert.ToBoolean(u["muted"]);
                    if (u.ContainsKey("pinned")) ut.Pinned = Convert.ToBoolean(u["pinned"]);
                    if (u.ContainsKey("active") && Convert.ToBoolean(u["active"])) await SelectTabAsync(ut);
                    RefreshBar();
                    return TabInfo(ut, p);
                case "tabs.reload": Need(p, "tabs"); var rt = FindTab(Arg(a, 0)); if (rt.Web != null) { if (rt.Suspended) { rt.Web.Resume(); rt.Suspended = false; } rt.Web.Reload(); } return true;
                case "tabs.remove": Need(p, "tabs"); var del = FindTab(Arg(a, 0)); var ignore = BeginInvoke((Action)(() => CloseTab(del))); return true;
                case "tabs.activate": Need(p, "tabs"); await SelectTabAsync(FindTab(Arg(a, 0))); return true;
                case "runtime.sendMessage": return await SendToBackgroundAsync(c, Arg(a, 0));
                case "runtime.respond":
                    TaskCompletionSource<object> tcs;
                    if (c.Host == bgWorlds && messages.TryGetValue(Convert.ToInt32(Arg(a, 0)), out tcs)) tcs.TrySetResult(Arg(a, 1));
                    return null;
                case "alarms.create": Need(p, "alarms"); CreateAlarm(id, Convert.ToString(Arg(a, 0)), Arg(a, 1) as IDictionary<string, object>); return true;
                case "alarms.clear": Need(p, "alarms"); ClearAlarms(id, Arg(a, 0) == null ? null : Convert.ToString(a[0])); return true;
                case "notifications.show":
                case "notifications.update": Need(p, "notifications"); return ShowNotice(p, Arg(a, 0) as IDictionary<string, object>);
                case "notifications.clear": Need(p, "notifications"); if (trayOwner == id) HideTray(); return true;
                case "permissions.contains": return Has(p, Convert.ToString(Arg(a, 0)));
                case "debug.log":
                    string level = Convert.ToString(Arg(a, 0)).ToUpperInvariant();
                    PluginData.AddLog(id, level == "ERROR" || level == "WARN" ? level : "INFO", "debug", "", Convert.ToString(Arg(a, 1)));
                    return true;
                case "debug.getLogs": return PluginData.Logs.Where(l => l.plugin == id).ToList();
                case "debug.clearLogs": foreach (var l in PluginData.Logs.Where(l => l.plugin == id).ToList()) PluginData.Logs.Remove(l); return true;
                case "plugin.getManifest": return mf;
                case "plugin.getVersion": return mf.version;
                case "action.setBadge":
                case "action.setTitle":
                case "action.openSettingsPage": return ActionApi(p, api, a);
                default: return await ApiExtraAsync(c, api, a);
            }
        }

        void ShowIfCurrent(Tab t) { if (t == cur) ShowTab(t); else if (t.Suspended && t.Web != null) { t.Web.Resume(); t.Suspended = false; } }

        void SettingsChanged(string id)
        {
            foreach (var c in AllContexts().Where(x => x.Plugin.Manifest.id == id && x.Events.Contains("settings.onChanged")))
                Send(c, "settings.onChanged", PluginData.Settings(id, c.Plugin.Manifest.settings));
        }

        // ---------------------------------------------------------- 裏の実行ページ(background を持つプラグインがある時だけ作る)

        static bool NeedsBackground() { return Plugins.List.Any(p => Active(p) && !string.IsNullOrEmpty(p.BackgroundJs)); }

        async Task EnsureBackgroundAsync()
        {
            if (inPrivate || closing || env == null || bgStarting || bgCtl != null || !NeedsBackground()) return;
            bgStarting = true;
            try
            {
                bgHost = new Panel { Visible = false, Size = new Size(1, 1) };
                Controls.Add(bgHost);
                bgCtl = await env.CreateCoreWebView2ControllerAsync(bgHost.Handle);
                bgCtl.IsVisible = false;
                var web = bgCtl.CoreWebView2;
                web.SetVirtualHostNameToFolderMapping("mint.example", Store.PagesDir, CoreWebView2HostResourceAccessKind.Allow);
                var loaded = new TaskCompletionSource<bool>();
                web.NavigationCompleted += (s, e) => loaded.TrySetResult(e.IsSuccess);
                web.Navigate("https://mint.example/bg.html");
                await loaded.Task;
                bgWorlds = await PrepareWorldsAsync(web, null);
                string frame = await MainFrameId(() => Cdp(web, "Page.getFrameTree", null));
                foreach (var p in Plugins.List.Where(x => Active(x) && !string.IsNullOrEmpty(x.BackgroundJs)).ToList())
                {
                    try { await AddWorldAsync(bgWorlds, p, frame, p.BackgroundJs, null); }
                    catch (Exception ex) { PluginData.AddLog(p.Manifest.id, "ERROR", "background", ex.GetType().Name, ex.Message); }
                }
                WakeBackground();
            }
            catch (Exception ex) { Log.Error("plugin-background", ex); }
            finally { bgStarting = false; }
        }

        /// <summary>使う時だけ起こし、30秒何もなければ停止する</summary>
        void WakeBackground()
        {
            if (bgCtl == null || closing) return;
            try { if (bgCtl.CoreWebView2.IsSuspended) bgCtl.CoreWebView2.Resume(); } catch { }
            if (bgIdleTimer == null)
            {
                bgIdleTimer = new Timer { Interval = 30000 };
                bgIdleTimer.Tick += async (s, e) =>
                {
                    bgIdleTimer.Stop();
                    try { if (bgCtl != null && !closing && messages.Count == 0) await bgCtl.CoreWebView2.TrySuspendAsync(); } catch (Exception ex) { Log.Error("bg-suspend", ex); }
                };
            }
            bgIdleTimer.Stop(); bgIdleTimer.Start();
        }

        void StopBackground()
        {
            if (bgIdleTimer != null) bgIdleTimer.Stop();
            if (bgCtl != null) { ForgetWorlds(bgCtl.CoreWebView2); try { bgCtl.Close(); } catch { } }
            bgCtl = null; bgWorlds = null;
            if (bgHost != null) { Controls.Remove(bgHost); bgHost.Dispose(); bgHost = null; }
        }

        async Task<object> SendToBackgroundAsync(PluginContext from, object message)
        {
            await EnsureBackgroundAsync();
            for (int i = 0; bgStarting && i < 100; i++) await Task.Delay(50);
            var to = bgWorlds == null ? null : bgWorlds.Contexts.Values.FirstOrDefault(x => x.Plugin == from.Plugin && x.Events.Contains("runtime.onMessage"));
            if (to == null) throw new PluginError("NO_RECEIVER", "受け取る background がありません");
            int n = ++messageSeq;
            var tcs = messages[n] = new TaskCompletionSource<object>();
            try
            {
                Send(to, "runtime.onMessage", new { id = n, message });
                if (await Task.WhenAny(tcs.Task, Task.Delay(10000)) != tcs.Task) throw new PluginError("TIMEOUT", "返事がありません");
                return tcs.Task.Result;
            }
            finally { messages.Remove(n); }
        }

        /// <summary>有効/無効・許可・再読み込みのあと。古いワールドは後片づけし、裏のページを作り直す。</summary>
        void PluginsChanged()
        {
            foreach (var c in AllContexts())
            {
                var now = Plugins.List.FirstOrDefault(p => p.Manifest.id == c.Plugin.Manifest.id);
                if (now == c.Plugin && Active(now)) continue;
                Fire(Eval(c.Host.Web, c.Id, "globalThis.__mintUnload&&__mintUnload()"));
                c.Host.Contexts.Remove(c.Id);
            }
            foreach (var key in alarms.Keys.ToList())
                if (!Plugins.List.Any(p => Active(p) && key.StartsWith(p.Manifest.id + "\n", StringComparison.Ordinal))) { alarms.Remove(key); alarmEvery.Remove(key); }
            ScheduleAlarms();
            CleanPluginRegistrations();
            StopBackground();
            RebuildPluginButtons();
            foreach (var t in tabs) if (t.Web != null) MapPluginPages(t.Web);
            Fire(EnsureBackgroundAsync());
        }

        // ---------------------------------------------------------- アラーム(ホスト側の1つのタイマー。次の時刻まで眠る)

        void CreateAlarm(string id, string name, IDictionary<string, object> info)
        {
            if (info == null || string.IsNullOrEmpty(name) || name.Length > 100) throw new PluginError("BAD_ARGUMENT", "名前と {delayInMinutes, periodInMinutes} を指定してください");
            double every = info.ContainsKey("periodInMinutes") ? Convert.ToDouble(info["periodInMinutes"]) : 0;
            double delay = info.ContainsKey("delayInMinutes") ? Convert.ToDouble(info["delayInMinutes"]) : every;
            delay = Math.Max(0.5, Math.Min(10080, delay));
            string key = id + "\n" + name;
            if (!alarms.ContainsKey(key) && alarms.Keys.Count(k => k.StartsWith(id + "\n", StringComparison.Ordinal)) >= 20) throw new PluginError("LIMIT", "アラームは20個までです");
            alarms[key] = DateTime.Now.AddMinutes(delay);
            if (every > 0) alarmEvery[key] = Math.Max(0.5, Math.Min(10080, every)); else alarmEvery.Remove(key);
            ScheduleAlarms();
        }

        void ClearAlarms(string id, string name)
        {
            foreach (var key in alarms.Keys.Where(k => name == null ? k.StartsWith(id + "\n", StringComparison.Ordinal) : k == id + "\n" + name).ToList()) { alarms.Remove(key); alarmEvery.Remove(key); }
            ScheduleAlarms();
        }

        void SaveAlarms()
        {
            if (inPrivate) return;
            Store.Save("plugin-alarms.json", alarms.Select(kv => new AlarmRecord { key = kv.Key, at = kv.Value.ToString("o"), every = alarmEvery.ContainsKey(kv.Key) ? alarmEvery[kv.Key] : 0 }).ToList());
        }

        void LoadAlarms()
        {
            if (inPrivate) return;
            foreach (var r in Store.Load<List<AlarmRecord>>("plugin-alarms.json"))
            {
                DateTime at;
                if (r.key == null || !DateTime.TryParse(r.at, null, System.Globalization.DateTimeStyles.RoundtripKind, out at)) continue;
                if (!Plugins.List.Any(p => Active(p) && r.key.StartsWith(p.Manifest.id + "\n", StringComparison.Ordinal))) continue;
                alarms[r.key] = at;
                if (r.every > 0) alarmEvery[r.key] = r.every;
            }
        }

        void ScheduleAlarms()
        {
            SaveAlarms();
            if (alarmTimer != null) alarmTimer.Stop();
            if (closing || alarms.Count == 0) return;
            if (alarmTimer == null) { alarmTimer = new Timer(); alarmTimer.Tick += (s, e) => Fire(FireAlarmsAsync()); }
            alarmTimer.Interval = (int)Math.Max(1000, Math.Min(3600000, (alarms.Values.Min() - DateTime.Now).TotalMilliseconds));
            alarmTimer.Start();
        }

        async Task FireAlarmsAsync()
        {
            alarmTimer.Stop();
            await EnsureBackgroundAsync();
            var now = DateTime.Now;
            foreach (var key in alarms.Where(kv => kv.Value <= now.AddSeconds(1)).Select(kv => kv.Key).ToList())
            {
                var parts = key.Split('\n');
                var targets = AllContexts().Where(c => c.Plugin.Manifest.id == parts[0] && c.Events.Contains("alarms.onAlarm")).ToList();
                var bg = targets.Where(c => c.Host == bgWorlds).ToList();
                foreach (var c in bg.Count > 0 ? bg : targets)
                {
                    if (c.Host.Tab != null && c.Host.Tab.Suspended) continue; // 停止中のタブは起こさない
                    Send(c, "alarms.onAlarm", new { name = parts[1] });
                }
                if (alarmEvery.ContainsKey(key)) alarms[key] = now.AddMinutes(alarmEvery[key]);
                else alarms.Remove(key);
            }
            ScheduleAlarms();
        }

        // ---------------------------------------------------------- 通知(出すときだけトレイアイコンを作る)

        object ShowNotice(LoadedPlugin p, IDictionary<string, object> o)
        {
            if (o == null) throw new PluginError("BAD_ARGUMENT", "{title, message} を指定してください");
            Func<string, int, string> get = (k, max) => { string s = o.ContainsKey(k) ? Convert.ToString(o[k]) : ""; return s.Length > max ? s.Substring(0, max) : s; };
            string title = get("title", 60), body = get("message", 200), type = get("type", 10), nid = get("id", 60);
            if (body.Length == 0) throw new PluginError("BAD_ARGUMENT", "message が必要です");
            string sig = p.Manifest.id + "\n" + title + "\n" + body;
            if (sig == lastNotice && (DateTime.Now - lastNoticeAt).TotalSeconds < 5) return nid; // 重複は出さない
            if ((DateTime.Now - lastNoticeAt).TotalSeconds < 1) throw new PluginError("RATE_LIMITED", "通知は1秒に1回までです");
            lastNotice = sig; lastNoticeAt = DateTime.Now;
            notifyHistory.AddFirst(new { time = DateTime.Now.ToString("HH:mm"), plugin = p.Manifest.id, title, message = body });
            while (notifyHistory.Count > 50) notifyHistory.RemoveLast();
            if (trayIcon == null)
            {
                trayIcon = new NotifyIcon { Icon = Icon ?? SystemIcons.Information, Text = "Tsubame" };
                trayIcon.BalloonTipClosed += (s, e) => HideTray();
                trayIcon.BalloonTipClicked += (s, e) =>
                {
                    foreach (var c in AllContexts().Where(x => x.Plugin.Manifest.id == trayOwner && x.Events.Contains("notifications.onClicked"))) Send(c, "notifications.onClicked", new { id = trayId });
                    HideTray();
                };
            }
            trayOwner = p.Manifest.id; trayId = nid;
            trayIcon.Visible = true;
            int ms = o.ContainsKey("duration") ? Math.Max(1000, Math.Min(30000, Convert.ToInt32(o["duration"]))) : 5000;
            trayIcon.ShowBalloonTip(ms, (title.Length > 0 ? title : p.Manifest.name), body, type == "error" ? ToolTipIcon.Error : type == "warning" ? ToolTipIcon.Warning : ToolTipIcon.Info);
            return nid;
        }

        void HideTray() { if (trayIcon != null) trayIcon.Visible = false; }

        void ClosePluginHost()
        {
            foreach (var tm in new[] { alarmTimer, bgIdleTimer }) if (tm != null) { tm.Stop(); tm.Dispose(); }
            if (trayIcon != null) { trayIcon.Visible = false; trayIcon.Dispose(); trayIcon = null; }
            if (bgCtl != null) { try { bgCtl.Close(); } catch { } bgCtl = null; }
            worlds.Clear();
        }
    }

    public class AlarmRecord { public string key; public string at; public double every; }
}
