using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace MintLite
{
    partial class MainForm
    {
        // ======================================================= 全画面(F11 / 動画の全画面)

        bool htmlFs, f11Fs, fsActive;
        FormWindowState fsPrevState;
        Rectangle fsPrevBounds;

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        const int GWL_STYLE = -16;
        const int WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000;

        /// <summary>
        /// 全画面は「動画の全画面(htmlFs)」と「F11(f11Fs)」を別々に覚え、どちらかが立っていれば全画面。
        /// FormBorderStyle は触らない(ハンドルが作り直されて WebView2 が壊れるため)。
        /// 代わりにウィンドウの枠スタイルだけを外し、モニター全体にサイズを合わせる。
        /// こうするとタスクバーが隠れ、戻すときは元のサイズ/最大化状態に戻る。
        /// </summary>
        void UpdateFs()
        {
            bool want = htmlFs || f11Fs;
            if (want && !fsActive) EnterFs();
            else if (!want && fsActive) ExitFs();
        }

        void EnterFs()
        {
            if (fsActive || !IsHandleCreated) return;
            fsActive = true;
            fsPrevState = WindowState;
            fsPrevBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            SuspendLayout();
            bar.Visible = toolbar.Visible = bmBar.Visible = false;
            if (sidePanel != null) sidePanel.Visible = false;
            suggest.Visible = false;
            Padding = Padding.Empty;
            if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
            int st = GetWindowLong(Handle, GWL_STYLE);
            SetWindowLong(Handle, GWL_STYLE, st & ~(WS_CAPTION | WS_THICKFRAME));
            SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0037);
            Bounds = Screen.FromControl(this).Bounds;
            ResumeLayout(true);
            LayoutViews();
        }

        void ExitFs()
        {
            if (!fsActive) return;
            fsActive = false;
            SuspendLayout();
            int st = GetWindowLong(Handle, GWL_STYLE);
            SetWindowLong(Handle, GWL_STYLE, st | WS_CAPTION | WS_THICKFRAME);
            SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0037);
            Bounds = fsPrevBounds;
            if (fsPrevState == FormWindowState.Maximized) WindowState = FormWindowState.Maximized;
            bar.Visible = toolbar.Visible = true;
            bmBar.Visible = S.ShowBookmarksBar;
            ResumeLayout(true);
            LayoutBar();
            if (sidePanel != null) sidePanel.Visible = sideVisible;
            LayoutViews();
            if (cur != null && cur.Ctl != null) { try { cur.Ctl.Bounds = cur.Host.ClientRectangle; } catch { } }
        }

        void ToggleF11()
        {
            if (fsActive)
            {
                f11Fs = false;
                if (htmlFs)
                {
                    htmlFs = false;
                    try { if (cur != null && cur.Web != null) Fire(cur.Web.ExecuteScriptAsync("document.fullscreenElement&&document.exitFullscreen()")); } catch { }
                }
            }
            else f11Fs = true;
            UpdateFs();
        }

        // ======================================================= 表示まわり

        void SetLock(string kind)
        {
            if (AppFonts.HasIcons)
            {
                lockIcon.Font = AppFonts.Icon(10f);
                lockIcon.Text = kind == "lock" ? "\uE72E" : kind == "info" ? "\uE946" : "\uE721";
            }
            else
            {
                lockIcon.Font = AppFonts.UI(9f);
                lockIcon.Text = kind == "info" ? "i" : "";
            }
            lockIcon.ForeColor = kind == "info" ? Color.FromArgb(217, 48, 37) : theme == null ? Color.Gray : theme.TextSub;
        }

        void ApplyColorScheme(Tab t)
        {
            try
            {
                if (t.Web == null) return;
                bool dark = theme != null && theme.IsDark;
                t.Web.Profile.PreferredColorScheme = S.ThemeMode == "system" && !inPrivate ? CoreWebView2PreferredColorScheme.Auto
                    : dark ? CoreWebView2PreferredColorScheme.Dark : CoreWebView2PreferredColorScheme.Light;
                t.Ctl.DefaultBackgroundColor = dark ? Color.FromArgb(32, 33, 36) : Color.White;
            }
            catch { }
        }

        void ShowZoom()
        {
            if (cur == null || cur.Ctl == null) return;
            ShowToast("ズーム " + (int)Math.Round(cur.Ctl.ZoomFactor * 100) + "%", 1600);
        }

        // ======================================================= 裏で再生しているメディアを止めない

        bool MediaRecent(Tab t)
        {
            if (t == null || !S.KeepMediaAlive) return false;
            if (t.AudibleUntil > DateTime.Now) return true;
            try { return t.Web != null && t.Web.IsDocumentPlayingAudio; } catch { return false; }
        }

        // ======================================================= 検索・アドレスバー

        static string ApplyKeyword(string s)
        {
            int i = s.IndexOf(' ');
            if (i <= 0) return null;
            string k = s.Substring(0, i).ToLowerInvariant(), rest = s.Substring(i + 1).Trim();
            if (rest.Length == 0) return null;
            string q = Uri.EscapeDataString(rest);
            switch (k)
            {
                case "g": return "https://www.google.com/search?q=" + q;
                case "yt": return "https://www.youtube.com/results?search_query=" + q;
                case "w": return "https://ja.wikipedia.org/w/index.php?search=" + q;
                case "gh": return "https://github.com/search?q=" + q;
                case "map": return "https://www.google.com/maps/search/" + q;
                case "img": return "https://www.google.com/search?tbm=isch&q=" + q;
                case "tr": return "https://translate.google.com/?sl=auto&tl=ja&text=" + q + "&op=translate";
                default: return null;
            }
        }

        static readonly HttpClient SugHttp = MakeSugHttp();
        static HttpClient MakeSugHttp()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
            c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 MintLite");
            return c;
        }

        public static async Task<List<string>> GoogleSuggestAsync(string q)
        {
            var res = new List<string>();
            try
            {
                string txt = await SugHttp.GetStringAsync("https://suggestqueries.google.com/complete/search?client=firefox&hl=ja&q=" + Uri.EscapeDataString(q));
                var root = Store.J.DeserializeObject(txt) as IEnumerable;
                if (root == null) return res;
                int idx = 0;
                foreach (var part in root)
                {
                    if (idx++ == 1)
                    {
                        var arr = part as IEnumerable;
                        if (arr != null) foreach (var x in arr) { string sx = Convert.ToString(x); if (!string.IsNullOrWhiteSpace(sx)) res.Add(sx); }
                        break;
                    }
                }
            }
            catch { }
            return res;
        }

        Timer sugTimer;
        int sugSeq;
        string sugText = "";

        static bool LooksLikeUrl(string s)
        {
            return s.IndexOf(' ') < 0 && (s.Contains(".") || s.Contains("://") || s.StartsWith("localhost"));
        }

        static bool Has(string s, string q) { return s != null && s.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0; }

        List<KeyValuePair<string, string>> LocalHits(string q, int max)
        {
            return BM.Where(b => Has(b.Title, q) || Has(b.Url, q))
                     .Select(b => new KeyValuePair<string, string>(string.IsNullOrEmpty(b.Title) ? b.Url : b.Title, b.Url))
                     .Concat(HIST.Where(h => Has(h.Title, q) || Has(h.Url, q))
                                 .Select(h => new KeyValuePair<string, string>(string.IsNullOrEmpty(h.Title) ? h.Url : h.Title, h.Url)))
                     .GroupBy(x => x.Value).Select(g => g.First()).Take(max).ToList();
        }

        void UpdateSuggest()
        {
            string raw = (addr.Text ?? "").Trim();
            string q = raw.ToLowerInvariant();
            if (q.Length == 0 || q.StartsWith("mint://")) { suggest.Visible = false; return; }
            string calc;
            ShowSuggest(LocalHits(q, 5), null, TryCalculate(raw, out calc) ? calc : null);
            if (S.SuggestGoogle && raw.Length >= 2 && !LooksLikeUrl(raw))
            {
                if (sugTimer == null)
                {
                    sugTimer = new Timer { Interval = 220 };
                    sugTimer.Tick += (s, e) => { sugTimer.Stop(); Fire(FetchSuggestAsync(sugText, sugSeq)); };
                }
                sugText = raw; sugSeq++;
                sugTimer.Stop(); sugTimer.Start();
            }
        }

        async Task FetchSuggestAsync(string text, int seq)
        {
            var g = await GoogleSuggestAsync(text);
            if (seq != sugSeq || !addr.Focused || g.Count == 0) return;
            ShowSuggest(LocalHits(text.ToLowerInvariant(), 3), g.Take(6).ToList(), null);
        }

        void ShowSuggest(List<KeyValuePair<string, string>> local, List<string> google, string calc)
        {
            suggest.Items.Clear();
            suggestUrls.Clear();
            if (calc != null) { suggest.Items.Add("= " + calc + "   (クリックでコピー)"); suggestUrls.Add("calc:" + calc); }
            foreach (var h in local)
            {
                string t = h.Key ?? h.Value;
                if (t.Length > 40) t = t.Substring(0, 40) + "…";
                string u = h.Value ?? "";
                if (u.Length > 50) u = u.Substring(0, 50) + "…";
                suggest.Items.Add(t + "  —  " + u);
                suggestUrls.Add(h.Value);
            }
            if (google != null)
                foreach (var g in google) { suggest.Items.Add(g); suggestUrls.Add(S.BuildSearchUrl(g)); }
            if (suggest.Items.Count == 0) { suggest.Visible = false; return; }
            var pt = PointToClient(toolbar.PointToScreen(new Point(pill.Left, pill.Bottom + 2)));
            int ih = suggest.GetItemHeight(0);
            int height = Math.Min(9, suggest.Items.Count) * ih + 6;
            bool opening = !suggest.Visible;
            suggest.IntegralHeight = false;
            suggest.BackColor = theme.MenuBg; suggest.ForeColor = theme.TextActive;
            suggest.SetBounds(pt.X, pt.Y, pill.Width, opening && Anim.Enabled ? ih : height);
            suggest.Visible = true; suggest.BringToFront();
            if (opening) Anim.Run(suggest, 140, k => suggest.Height = ih + (int)((height - ih) * k));
            else { Anim.Cancel(suggest); suggest.Height = height; }
        }

        // ======================================================= 設定の保存(許可リスト方式)

        static readonly HashSet<string> SettingKeys = new HashSet<string>
        {
            "ThemeMode","VerticalTabs","VerticalNarrow","ShowBookmarksBar","Search","NewTabMode","NewTabUrl","Home","Restore","HoverPrefetch","MouseGestures",
            "SuggestGoogle","Sleep","SuspendSeconds","SleepMinutes","RendererLimit","HardwareAccel","KeepMediaAlive","Block","CosmeticBlock",
            "StripTracking","TrackingLevel","SavePasswords","AutoFillPasswords","NeverSaveSites","CacheMb","MusicMode","MemoryKeeper","ClearOnExit","ClearWhitelist","AskDownload","DownloadDir","AutoTranslate","TranslateLang",
            "CheckUpdates","LightMode","MemoryTargetMb","VideoQuality","MaxLiveTabs","DevMode",
            "ShowHomeButton","Animations","BackgroundDim"
        };

        void SaveSettingsFrom(Tab t, Dictionary<string, object> msg)
        {
            var warn = new List<string>();
            bool prevVert = S.VerticalTabs, prevNarrow = S.VerticalNarrow;
            bool pLight = S.LightMode; int pCache = S.CacheMb; int pLimit = S.RendererLimit; bool pHw = S.HardwareAccel, pKeep = S.KeepMediaAlive; string pLang = S.TranslateLang;
            foreach (var kv in msg)
            {
                if (!SettingKeys.Contains(kv.Key)) continue;
                var f = typeof(Settings).GetField(kv.Key);
                if (f == null) continue;
                try
                {
                    object v;
                    if (f.FieldType == typeof(string)) v = Convert.ToString(kv.Value) ?? "";
                    else v = Convert.ChangeType(kv.Value, f.FieldType, CultureInfo.InvariantCulture);
                    if (kv.Key == "Search" && !Settings.IsValidSearch((string)v)) { warn.Add("検索URLは {0} を含む http(s) のURLにしてください。初期値(Google)に戻しました。"); v = Settings.DefaultSearch; }
                    if ((kv.Key == "NewTabUrl" || kv.Key == "Home") && !Settings.IsValidPageUrl((string)v)) { warn.Add("ページURLが空/無効なので初期値に戻しました。"); v = Settings.DefaultNewTab; }
                    f.SetValue(S, v);
                }
                catch { }
            }
            Anim.UserEnabled = S.Animations;
            if (msg.ContainsKey("ShowHomeButton")) LayoutBar();
            if (msg.ContainsKey("ShowBookmarksBar")) SetBookmarkBar(S.ShowBookmarksBar);
            if (msg.ContainsKey("BackgroundDim")) { S.BackgroundDim = Math.Max(0, Math.Min(80, S.BackgroundDim)); BackgroundChanged(null); }
            if (msg.ContainsKey("clearToken") && Convert.ToBoolean(msg["clearToken"])) { S.GitHubToken = ""; UpdateChecker.Token = ""; }
            if (msg.ContainsKey("GitHubToken"))
            {
                string gt = (Convert.ToString(msg["GitHubToken"]) ?? "").Trim();
                if (gt.Length > 0) { S.GitHubTokenPlain = gt; UpdateChecker.Token = gt; }
            }
            if (msg.ContainsKey("clearWebhook") && Convert.ToBoolean(msg["clearWebhook"])) S.DiscordWebhook = "";
            if (msg.ContainsKey("DiscordWebhook"))
            {
                string w = (Convert.ToString(msg["DiscordWebhook"]) ?? "").Trim();
                Uri wu;
                if (w.Length > 0)
                {
                    if (Uri.TryCreate(w, UriKind.Absolute, out wu) && wu.Scheme == Uri.UriSchemeHttps) S.WebhookPlain = w;
                    else warn.Add("Webhook URL は https:// で始まるURLにしてください。");
                }
            }
            S.Repair();
            if (!inPrivate) Store.Save("settings.json", S);
            bmBar.Visible = S.ShowBookmarksBar && !fsActive;
            if (prevVert != S.VerticalTabs || prevNarrow != S.VerticalNarrow) ApplyTabLayout();
            ApplyTheme();
            ApplyBlockAll();
            UpdateMusicMode();
            SchedulePower();
            EnforceTabLimit();
            bool restart = pLight != S.LightMode || pCache != S.CacheMb || pLimit != S.RendererLimit || pHw != S.HardwareAccel || pKeep != S.KeepMediaAlive || pLang != S.TranslateLang;
            try { if (t.Web != null) t.Web.PostWebMessageAsJson(Store.J.Serialize(new { cmd = "saved", warnings = warn, restart = restart, isDark = theme.IsDark })); } catch { }
        }

        // ======================================================= 新しいタブ用データ(ui.json)

        object uiData = new Dictionary<string, object>();

        void LoadUi()
        {
            try
            {
                string p = Path.Combine(Store.Dir, "ui.json");
                if (File.Exists(p)) { var o = Store.J.DeserializeObject(File.ReadAllText(p, Encoding.UTF8)); if (o != null) uiData = o; }
            }
            catch { uiData = new Dictionary<string, object>(); }
        }

        void SaveUi(object o)
        {
            try
            {
                string json = Store.J.Serialize(o);
                if (json.Length > 300000) return;
                uiData = Store.J.DeserializeObject(json);
                Directory.CreateDirectory(Store.Dir);
                string p = Path.Combine(Store.Dir, "ui.json"), tmp = p + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(p)) File.Delete(p);
                File.Move(tmp, p);
            }
            catch { }
        }

        // ======================================================= 追加のWebメッセージ

        bool HandleExtraMessage(Tab t, string cmd, Dictionary<string, object> msg)
        {
            var web = t.Web;
            if (web == null) return false;
            switch (cmd)
            {
                case "getUi":
                    web.PostWebMessageAsJson(Store.J.Serialize(new { cmd = "uiData", ui = uiData, isDark = theme.IsDark, suggest = S.SuggestGoogle, search = S.Search }));
                    return true;
                case "saveUi":
                    if (msg.ContainsKey("ui")) SaveUi(msg["ui"]);
                    return true;
                case "suggest":
                    {
                        string q = Convert.ToString(msg["q"]) ?? "";
                        if (S.SuggestGoogle && q.Trim().Length >= 1)
                            Fire(SuggestForPageAsync(web, q));
                        return true;
                    }
                case "testWebhook":
                    {
                        if (msg.ContainsKey("url") && !string.IsNullOrWhiteSpace(Convert.ToString(msg["url"]))) { S.WebhookPlain = Convert.ToString(msg["url"]); if (!inPrivate) Store.Save("settings.json", S); }
                        Fire(TestWebhookAsync(web));
                        return true;
                    }
                case "revealPassword":
                    if (VaultMatches(Convert.ToInt32(msg["index"]), msg)) Fire(RevealPasswordAsync(web, Convert.ToInt32(msg["index"]), Convert.ToString(msg["mode"])));
                    else SendAccountToWeb(web, null);
                    return true;
                case "chooseDataDir": ChooseFolder(web, "data"); return true;
                case "chooseDownloadDir": ChooseFolder(web, "download"); return true;
                case "resetDownloadDir": S.DownloadDir = ""; if (!inPrivate) Store.Save("settings.json", S); SendSettingsToWeb(web); Fire(SendStorageInfoAsync(web)); return true;
                case "resetDataDir": ScheduleMove(Store.DefaultDir, web); return true;
                case "getStorageInfo": Fire(SendStorageInfoAsync(web)); return true;
                case "clearCache": Fire(ClearCacheAsync(web)); return true;
                case "installUpdate":
                    Fire(CheckGitHubUpdateAsync(true, web, true));
                    return true;
                case "chooseBackground": ChooseBackground(web); SendSettingsToWeb(web); return true;
                case "clearBackground": ClearBackground(web); SendSettingsToWeb(web); return true;
                case "setBackgroundDim":
                    S.BackgroundDim = Math.Max(0, Math.Min(80, Convert.ToInt32(msg["value"])));
                    if (!inPrivate) Store.Save("settings.json", S);
                    BackgroundChanged(web);
                    return true;
                case "resetSearch":
                    S.Search = Settings.DefaultSearch; S.NewTabUrl = Settings.DefaultNewTab; S.NewTabMode = "mint";
                    if (!inPrivate) Store.Save("settings.json", S);
                    SendSettingsToWeb(web);
                    return true;
                case "openUrlNewTab":
                    { string u = Convert.ToString(msg["url"]); var nt = AddTab(Resolve(u), null, true); Fire(SelectTabAsync(nt)); return true; }
                case "setThemeMode":
                    { string m = Convert.ToString(msg["mode"]); if (m == "light" || m == "dark" || m == "system") { S.ThemeMode = m; if (!inPrivate) Store.Save("settings.json", S); ApplyTheme(); } return true; }
            }
            return false;
        }

        async Task SuggestForPageAsync(CoreWebView2 web, string q)
        {
            var items = await GoogleSuggestAsync(q);
            try { web.PostWebMessageAsJson(Store.J.Serialize(new { cmd = "suggestResults", q = q, items = items.Take(6).ToList() })); } catch { }
        }

        // ======================================================= ダウンロード先

        internal static string UniquePath(string path)
        {
            if (!File.Exists(path)) return path;
            string dir = Path.GetDirectoryName(path), name = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
            for (int i = 1; i < 1000; i++)
            {
                string p = Path.Combine(dir, name + " (" + i + ")" + ext);
                if (!File.Exists(p)) return p;
            }
            return Path.Combine(dir, name + " " + DateTime.Now.Ticks + ext);
        }

        void PrepareDownload(CoreWebView2DownloadStartingEventArgs e)
        {
            try
            {
                string name = Path.GetFileName(e.ResultFilePath);
                if (string.IsNullOrEmpty(name)) name = "download";
                if (!string.IsNullOrWhiteSpace(S.DownloadDir) && Directory.Exists(S.DownloadDir))
                    e.ResultFilePath = UniquePath(Path.Combine(S.DownloadDir, name));
                if (S.AskDownload)
                {
                    using (var d = new SaveFileDialog { FileName = name, InitialDirectory = Path.GetDirectoryName(e.ResultFilePath) })
                    {
                        if (d.ShowDialog(this) == DialogResult.OK) e.ResultFilePath = d.FileName; else e.Cancel = true;
                    }
                }
            }
            catch { }
        }

        // ======================================================= 右クリックメニュー

        void OnContextMenuRequested(Tab t, CoreWebView2ContextMenuRequestedEventArgs e)
        {
            try
            {
                if (env == null) return;
                var items = e.MenuItems;
                var tg = e.ContextMenuTarget;
                int pos = 0;
                bool internalPage = (t.Url ?? "").StartsWith("https://mint.example/", StringComparison.OrdinalIgnoreCase);
                if (tg.HasSelection && !string.IsNullOrWhiteSpace(tg.SelectionText))
                {
                    string sel = tg.SelectionText.Trim();
                    string shown = sel.Length > 18 ? sel.Substring(0, 18) + "…" : sel;
                    var it = env.CreateContextMenuItem("「" + shown + "」をGoogleで検索", null, CoreWebView2ContextMenuItemKind.Command);
                    it.CustomItemSelected += (s2, e2) => { var nt = AddTab(S.BuildSearchUrl(sel), null, true); Fire(SelectTabAsync(nt)); };
                    items.Insert(pos++, it);
                    var tr = env.CreateContextMenuItem("選択範囲をGoogle翻訳で開く", null, CoreWebView2ContextMenuItemKind.Command);
                    tr.CustomItemSelected += (s2, e2) => { var nt = AddTab("https://translate.google.com/?sl=auto&tl=" + Uri.EscapeDataString(S.TranslateLang) + "&text=" + Uri.EscapeDataString(sel) + "&op=translate", null, true); Fire(SelectTabAsync(nt)); };
                    items.Insert(pos++, tr);
                    items.Insert(pos++, env.CreateContextMenuItem("", null, CoreWebView2ContextMenuItemKind.Separator));
                }
                else if (tg.Kind == CoreWebView2ContextMenuTargetKind.Image && !string.IsNullOrEmpty(tg.SourceUri) && tg.SourceUri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                {
                    string src = tg.SourceUri;
                    var it = env.CreateContextMenuItem("Googleレンズで画像を検索", null, CoreWebView2ContextMenuItemKind.Command);
                    it.CustomItemSelected += (s2, e2) => { var nt = AddTab("https://lens.google.com/uploadbyurl?url=" + Uri.EscapeDataString(src), null, true); Fire(SelectTabAsync(nt)); };
                    items.Insert(pos++, it);
                    items.Insert(pos++, env.CreateContextMenuItem("", null, CoreWebView2ContextMenuItemKind.Separator));
                }
                else if (!internalPage && !tg.HasSelection && !tg.IsEditable && tg.Kind == CoreWebView2ContextMenuTargetKind.Page)
                {
                    var it = env.CreateContextMenuItem(t.Translated ? "原文に戻す(再読み込み)" : "このページを翻訳", null, CoreWebView2ContextMenuItemKind.Command);
                    it.CustomItemSelected += (s2, e2) => { if (t.Translated) t.Web.Reload(); else Fire(TranslateCurrentAsync()); };
                    items.Insert(pos++, it);
                    items.Insert(pos++, env.CreateContextMenuItem("", null, CoreWebView2ContextMenuItemKind.Separator));
                }
                AddPluginMenuItems(t, items, tg);
            }
            catch (Exception ex) { Log.Error("context-menu", ex); }
        }

        // ======================================================= GitHub リリースの確認・自己更新

        async Task CheckGitHubUpdateAsync(bool manual, CoreWebView2 web, bool installNow = false)
        {
            ReleaseInfo r = null;
            string err = null;
            try { r = await UpdateChecker.GetLatestAsync(Settings.UpdateRepo, Settings.UpdateTag); }
            catch (Exception ex) { err = ex.Message; }
            S.LastUpdateCheck = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            if (r == null)
            {
                if (manual) ToastTo(web, err != null ? "更新の確認に失敗しました: " + err : "リリースが見つかりませんでした (" + Settings.UpdateRepo + " / " + Settings.UpdateTag + "*)");
                if (!inPrivate) Store.Save("settings.json", S);
                return;
            }
            bool newer = UpdateChecker.IsNewer(r, Settings.UpdateTag, UpdateChecker.CurrentVersion);
            if (!newer)
            {
                if (manual) ToastTo(web, "最新バージョンです (v" + UpdateChecker.CurrentVersion + ")");
                if (!inPrivate) Store.Save("settings.json", S);
                return;
            }
            string webhook = S.WebhookPlain;
            if (!string.IsNullOrWhiteSpace(webhook) && S.LastNotifiedTag != r.Tag)
            {
                bool sent = await UpdateChecker.SendDiscordEmbedAsync(webhook, "Tsubame 新しいリリース: v" + r.Version, r.Body, r.Url);
                if (sent) S.LastNotifiedTag = r.Tag;
                if (manual) ToastTo(web, sent ? "Discord に新バージョンを通知しました" : "Discord への通知に失敗しました");
            }
            if (!inPrivate) Store.Save("settings.json", S);
            if (!manual && S.LastPromptedTag == r.Tag) return;
            S.LastPromptedTag = r.Tag;
            if (!installNow)
            {
                var dr = MessageBox.Show(this, "新しいバージョン v" + r.Version + " があります(現在 v" + UpdateChecker.CurrentVersion + ")。\n\n今すぐ更新しますか？\n(ダウンロード → SHA-256検証 → 自動で入れ替えて再起動します)", "Tsubame アップデート", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (dr != DialogResult.Yes) return;
            }
            await ApplyUpdateAsync(r, web);
        }

        async Task ApplyUpdateAsync(ReleaseInfo r, CoreWebView2 web)
        {
            string oldTitle = Text;
            try
            {
                string zip = await Updater.DownloadAsync(r, pct => { try { BeginInvoke((Action)(() => Text = "更新をダウンロード中… " + pct + "%")); } catch { } });
                Text = oldTitle;
                string dir = Updater.Extract(zip);
                if (!Updater.CanWriteAppDir())
                {
                    MessageBox.Show(this, "インストール先に書き込めないため自動更新できません。\nダウンロードページを開きます: " + r.Url + "\n(ダウンロードしたZIPは " + zip + " にあります)", "Tsubame", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    if (!string.IsNullOrEmpty(r.Url)) Go(r.Url);
                    return;
                }
                if (Updater.OtherInstanceRunning())
                {
                    MessageBox.Show(this, "Tsubame の別のウィンドウ(シークレットを含む)が開いています。\n閉じてから、もう一度「最新版をインストール」を押してください。", "Tsubame", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Updater.StartApply(dir);
                Close();
            }
            catch (Exception ex)
            {
                Text = oldTitle;
                MessageBox.Show(this, "更新に失敗しました: " + ex.Message, "Tsubame", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void ToastTo(CoreWebView2 web, string text)
        {
            try { if (web != null) web.PostWebMessageAsJson(Store.J.Serialize(new { cmd = "toast", text = text })); } catch { }
        }

        // ======================================================= メニュー類

        ToolStripMenuItem Item(ContextMenuStrip m, string text, string keys, EventHandler h, bool check = false)
        {
            var it = new ToolStripMenuItem(text) { ShortcutKeyDisplayString = keys, Checked = check };
            if (h != null) it.Click += h;
            m.Items.Add(it);
            return it;
        }

        void ShowTabContextMenu(int index, Point pt)
        {
            if (index < 0 || index >= tabs.Count) return;
            var t = tabs[index];
            var m = MenuStyle.New(theme);
            Item(m, "新しいタブ", "Ctrl+T", (s, e) => NewBlank());
            if (!string.IsNullOrEmpty(t.Url)) Item(m, "URLをコピー", "", (s, e) => { try { Clipboard.SetText(t.Url); } catch { } });
            Item(m, "タブを複製", "", (s, e) => { var nt = AddTab(t.Url, t.Title, true); Fire(SelectTabAsync(nt)); });
            Item(m, t.Pinned ? "タブの固定を解除" : "タブを固定", "", (s, e) => TogglePin(t));
            if (t.Web != null) Item(m, t.Web.IsMuted ? "サイトのミュートを解除" : "サイトをミュート", "", (s, e) => { t.Web.IsMuted = !t.Web.IsMuted; RefreshBar(); });
            if (!IsShown(t) && t.Ctl != null) Item(m, "このタブのメモリを解放", "", (s, e) => { if (!IsShown(t)) { DisposeWebView(t); RefreshBar(); } });
            AddGroupMenu(m, t);
            AddViewMenu(m, t);
            if (IsBookmarkUrl(t.Url)) Item(m, "あとで読むに追加", "", (x, y) => AddReadLater(t));
            m.Items.Add(new ToolStripSeparator());
            Item(m, "タブを閉じる", "Ctrl+W", (s, e) => CloseTab(t));
            Item(m, "他のタブを閉じる", "", (s, e) => { foreach (var x in tabs.ToList()) if (x != t && !x.Pinned) CloseTab(x); });
            Item(m, "右側のタブを閉じる", "", (s, e) => { int i = tabs.IndexOf(t); foreach (var x in tabs.Skip(i + 1).ToList()) if (!x.Pinned) CloseTab(x); });
            if (closed.Count > 0) Item(m, "閉じたタブを開き直す", "Ctrl+Shift+T", (s, e) => { var nt = AddTab(closed.Pop(), null, true); Fire(SelectTabAsync(nt)); });
            m.Show(bar, pt);
        }

        void TogglePin(Tab t)
        {
            t.Pinned = !t.Pinned;
            tabs.Remove(t);
            int firstUnpinned = tabs.Count(x => x.Pinned);
            tabs.Insert(t.Pinned ? firstUnpinned : firstUnpinned, t);
            RefreshBar();
        }

        void ShowTabSearch()
        {
            var m = MenuStyle.New(theme);
            foreach (var t in tabs.ToList())
            {
                var tt = t;
                string title = string.IsNullOrEmpty(tt.Title) ? tt.Url : tt.Title;
                if (title.Length > 46) title = title.Substring(0, 46) + "…";
                Item(m, title, tt == cur ? "(表示中)" : "", (s, e) => Fire(SelectTabAsync(tt)), tt == cur);
            }
            m.Show(this, new Point(Math.Max(10, ClientSize.Width / 2 - 160), toolbar.Visible ? toolbar.Bottom + 6 : 40));
        }

        void ShowMenu()
        {
            var m = MenuStyle.New(theme);
            Item(m, "新しいタブ", "Ctrl+T", (s, e) => NewBlank());
            Item(m, "新しいウィンドウ", "Ctrl+N", (s, e) => Process.Start(Application.ExecutablePath));
            Item(m, "シークレットウィンドウ", "Ctrl+Shift+N", (s, e) => Process.Start(Application.ExecutablePath, "--inprivate"));
            Item(m, "タブを検索", "Ctrl+Shift+A", (s, e) => ShowTabSearch());
            Item(m, "サイドパネル", "Ctrl+Shift+E", (s, e) => ToggleSidePanel(), sideVisible);
            if (!inPrivate) m.Items.Add(WorkspaceMenu());
            if (cur != null) AddViewMenu(m, cur);
            m.Items.Add(new ToolStripSeparator());

            var bm = new ToolStripMenuItem("ブックマーク");
            if (BM.Count == 0) bm.DropDownItems.Add(new ToolStripMenuItem("(まだありません。☆で追加)") { Enabled = false });
            foreach (var b in BM.ToList())
            {
                var bb = b;
                string title = string.IsNullOrEmpty(bb.Title) ? bb.Url : bb.Title;
                if (title.Length > 50) title = title.Substring(0, 50) + "…";
                bm.DropDownItems.Add(title, null, (s, e) => Go(bb.Url));
            }
            bm.DropDownItems.Add(new ToolStripSeparator());
            bm.DropDownItems.Add("ブックマーク マネージャー (Ctrl+Shift+O)", null, (s, e) => OpenOrFocusPage(BookmarksUrl, "ブックマーク"));
            var bmToggle = new ToolStripMenuItem("ブックマークバーを表示") { Checked = S.ShowBookmarksBar, ShortcutKeyDisplayString = "Ctrl+Shift+B" };
            bmToggle.Click += (s, e) => { S.ShowBookmarksBar = !S.ShowBookmarksBar; SetBookmarkBar(S.ShowBookmarksBar); };
            bm.DropDownItems.Add(bmToggle);
            m.Items.Add(bm);
            m.Items.Add(ReadLaterMenu());

            if (closed.Count > 0)
            {
                var recent = new ToolStripMenuItem("最近閉じたタブ");
                foreach (var url in closed.Distinct().Take(10).ToList())
                {
                    string u = url;
                    recent.DropDownItems.Add(u.Length > 60 ? u.Substring(0, 60) + "…" : u, null, (s, e) => Fire(SelectTabAsync(AddTab(u, null, true))));
                }
                m.Items.Add(recent);
            }
            Item(m, "ダウンロード", "Ctrl+J", (s, e) => OpenOrFocusPage("https://mint.example/downloads.html", "ダウンロード"));
            Item(m, "履歴", "Ctrl+H", (s, e) => OpenOrFocusPage("https://mint.example/history.html", "履歴"));
            Item(m, "タスクマネージャー", "Shift+Esc", (s, e) => OpenOrFocusPage("https://mint.example/tasks.html", "タスク管理"));
            Item(m, "アカウントとパスワード保管庫", "", (s, e) => OpenOrFocusPage("https://mint.example/account.html", "アカウント"));
            m.Items.Add(new ToolStripSeparator());

            var theme2 = new ToolStripMenuItem("テーマ");
            foreach (var kv in new[] { new[] { "system", "システムに合わせる" }, new[] { "light", "ライト" }, new[] { "dark", "ダーク" } })
            {
                string mode = kv[0];
                var ti = new ToolStripMenuItem(kv[1]) { Checked = S.ThemeMode == mode };
                ti.Click += (s, e) => { S.ThemeMode = mode; if (!inPrivate) Store.Save("settings.json", S); ApplyTheme(); };
                theme2.DropDownItems.Add(ti);
            }
            m.Items.Add(theme2);

            var zoom = new ToolStripMenuItem("ズーム");
            zoom.DropDownItems.Add("拡大", null, (s, e) => HandleKey(Keys.Oemplus, true));
            zoom.DropDownItems.Add("縮小", null, (s, e) => HandleKey(Keys.OemMinus, true));
            zoom.DropDownItems.Add("100% に戻す", null, (s, e) => HandleKey(Keys.D0, true));
            m.Items.Add(zoom);
            m.Items.Add(new ToolStripSeparator());

            Item(m, "このページを翻訳", "", (s, e) => Fire(TranslateCurrentAsync()));
            Item(m, "このページのQRコードを作成", "", (s, e) => ShowQr());
            Item(m, "リーダーモード", "", (s, e) => { if (cur != null && cur.Web != null) Fire(cur.Web.ExecuteScriptAsync(WebScripts.ReaderModeScript)); });
            Item(m, "ピクチャーインピクチャー", "", (s, e) => { if (cur != null && cur.Web != null) Fire(cur.Web.ExecuteScriptAsync(WebScripts.PipScript)); });
            var tools = new ToolStripMenuItem("その他のツール");
            tools.DropDownItems.Add("ページを保存 (Ctrl+S)", null, (s, e) => Fire(SavePageAsync()));
            tools.DropDownItems.Add("ファイルを開く (Ctrl+O)", null, (s, e) => OpenFile());
            tools.DropDownItems.Add("印刷", null, (s, e) => { if (cur != null && cur.Web != null) cur.Web.ShowPrintUI(); });
            tools.DropDownItems.Add("PDFとして保存", null, (s, e) => Fire(SaveAsPdfAsync()));
            tools.DropDownItems.Add("スクリーンショットを保存", null, (s, e) => Fire(ScreenshotAsync()));
            tools.DropDownItems.Add("ページ全体のスクリーンショット", null, (s, e) => Fire(FullScreenshotAsync()));
            tools.DropDownItems.Add("ページのソースを表示 (Ctrl+U)", null, (s, e) => ViewSource());
            tools.DropDownItems.Add("デベロッパーツール (F12)", null, (s, e) => { if (cur != null && cur.Web != null) cur.Web.OpenDevToolsWindow(); });
            tools.DropDownItems.Add("閲覧データを消去", null, (s, e) => { if (cur != null && cur.Web != null) ClearBrowsingDataAsync(cur.Web); });
            m.Items.Add(tools);
            Item(m, "全画面表示", "F11", (s, e) => ToggleF11(), fsActive);
            m.Items.Add(new ToolStripSeparator());
            Item(m, "設定", "Ctrl+,", (s, e) => OpenOrFocusPage("https://mint.example/settings.html", "設定"));
            Item(m, "アップデートを確認", "", (s, e) => Fire(CheckGitHubUpdateAsync(true, cur != null ? cur.Web : null)));
            Item(m, "終了", "", (s, e) => Close());
            foreach (ToolStripItem i in m.Items) MenuStyle.Style(i, theme);
            m.Show(menu, new Point(menu.Width - m.PreferredSize.Width, menu.Height));
        }

        bool HandleKey(Keys k, bool ctrlForced)
        {
            if (cur == null || cur.Ctl == null) return true;
            if (k == Keys.Oemplus) cur.Ctl.ZoomFactor = Math.Min(3.0, cur.Ctl.ZoomFactor + 0.1);
            else if (k == Keys.OemMinus) cur.Ctl.ZoomFactor = Math.Max(0.3, cur.Ctl.ZoomFactor - 0.1);
            else if (k == Keys.D0) cur.Ctl.ZoomFactor = 1.0;
            ShowZoom();
            return true;
        }

        async Task SaveAsPdfAsync()
        {
            if (cur == null || cur.Web == null) return;
            using (var d = new SaveFileDialog { Filter = "PDF (*.pdf)|*.pdf", FileName = SafeName(cur.Title) + ".pdf" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { await cur.Web.PrintToPdfAsync(d.FileName); }
                catch (Exception ex) { MessageBox.Show(this, "PDFの保存に失敗しました: " + ex.Message, "Tsubame"); }
            }
        }

        async Task ScreenshotAsync()
        {
            if (cur == null || cur.Web == null) return;
            using (var d = new SaveFileDialog { Filter = "PNG (*.png)|*.png", FileName = SafeName(cur.Title) + ".png" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { using (var fs = File.Create(d.FileName)) await cur.Web.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs); }
                catch (Exception ex) { MessageBox.Show(this, "保存に失敗しました: " + ex.Message, "Tsubame"); }
            }
        }

        static string SafeName(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "page";
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Length > 60 ? s.Substring(0, 60) : s;
        }

        async void ViewSource()
        {
            if (cur == null || cur.Web == null) return;
            try
            {
                string json = await cur.Web.ExecuteScriptAsync("document.documentElement.outerHTML");
                string html = Store.J.Deserialize<string>(json) ?? "";
                string p = Path.Combine(Path.GetTempPath(), "mintlite-source-" + DateTime.Now.ToString("HHmmss") + ".txt");
                File.WriteAllText(p, "<!-- " + cur.Url + " -->\r\n" + html, new UTF8Encoding(true));
                Process.Start("notepad.exe", "\"" + p + "\"");
            }
            catch { }
        }
    }
}
