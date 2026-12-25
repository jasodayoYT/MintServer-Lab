using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace MintLite
{
    class Tab
    {
        static int lastId;
        public readonly int Id = ++lastId;
        public Panel Host;
        public CoreWebView2Controller Ctl;
        public CoreWebView2 Web;
        public string Url = "";
        public string HostName = "";
        public string Title = "新しいタブ";
        public int Blocked;
        public bool Busy, Creating, Closed, Suspended, Translated, Pinned, NoNav;
        public DateTime AudibleUntil = DateTime.MinValue;
        public DateTime Last = DateTime.Now;
        public bool Suspending, Filtered, Translating;
        public bool SiteMuted; // サイトごとの設定で消音した
        public bool HasInput; // 停止する直前に、入力中の内容があったか
        public DateTime RetrySuspendAt = DateTime.MinValue;
        public string CosmeticId;
        public bool FilteredExtra;
        public string Group = "", ZoomHost = "";
        public int GroupColor;
        public int Priority; // -1: 早めにスリープ / 1: スリープしない
        public readonly HashSet<string> KeepAlive = new HashSet<string>(); // 停止しないよう指定したプラグイン
        public System.Threading.CancellationTokenSource TransCts;
    }

    partial class MainForm : Form
    {
        CoreWebView2Environment env;
        readonly List<Tab> tabs = new List<Tab>();
        Tab cur;
        Settings S;
        List<Bookmark> BM;
        List<HistoryItem> HIST;
        List<SitePermission> PERMS;
        List<VaultEntry> VAULT;
        readonly List<DownloadItem> DOWNLOADS = new List<DownloadItem>();
        readonly Stack<string> closed = new Stack<string>();
        readonly string startUrl;
        readonly bool inPrivate;
        long totalBlocked;
        ThemePalette theme;

        readonly TabBar bar = new TabBar();
        readonly CaptionPanel toolbar = new CaptionPanel();
        readonly BookmarkBar bmBar = new BookmarkBar();
        readonly Panel content = new Panel();
        readonly IconButton back = new IconButton("←", 11f, "\uE72B"), fwd = new IconButton("→", 11f, "\uE72A"), reload = new IconButton("↻", 11f, "\uE72C");
        readonly Label lockIcon = new Label();
        readonly IconButton star = new IconButton("☆", 11f, "\uE734");
        readonly IconButton transBtn = new IconButton("翻訳", 9f);
        readonly IconButton shield = new IconButton("", 9f) { Painter = Gfx.Shield };
        readonly IconButton pipBtn = new IconButton("PiP", 9f) { Painter = Gfx.Pip };
        readonly IconButton dlBtn = new IconButton("↓", 11f, "\uE896");
        readonly IconButton accBtn = new IconButton("●", 11f, "\uE77B");
        readonly IconButton menu = new IconButton("⋮", 12f, "\uE712");
        readonly IconButton vMin = new IconButton("—", 8.5f, "\uE921"), vMax = new IconButton("□", 8.5f, "\uE922"), vClose = new IconButton("✕", 8.5f, "\uE8BB");
        readonly Pill pill = new Pill();
        readonly TextBox addr = new TextBox();
        readonly ListBox suggest = new ListBox();
        readonly List<string> suggestUrls = new List<string>();
        readonly Timer powerTimer = new Timer();

        public MainForm(string url, bool privateMode = false)
        {
            startUrl = url;
            inPrivate = privateMode;
            S = Store.Load<Settings>("settings.json");

            bool fixedS = S.Repair();
            if (!string.IsNullOrEmpty(S.DiscordWebhook) && !S.DiscordWebhook.StartsWith("dpapi:")) { S.WebhookPlain = S.DiscordWebhook; fixedS = true; }
            UpdateChecker.Token = S.GitHubTokenPlain;
            if (S.Ver < 7)
            {
                S.Ver = 7;
                if (S.SleepMinutes == 5) S.SleepMinutes = 15;
                if (S.SuspendSeconds == 15) S.SuspendSeconds = 30;
                fixedS = true;
            }
            if (S.Ver < 8)
            {
                S.Ver = 8;
                // 以前の標準値のままの人だけ、新しい標準値にする
                if (S.SleepMinutes == 15) S.SleepMinutes = 5;
                if (S.CacheMb == 64) S.CacheMb = 256;
                fixedS = true;
            }
            if (MigratePerformanceSettings(S)) fixedS = true;

            // 起動引数が決まったら、残りのデータを読む前に WebView2 の起動を始める(表示までの時間を縮める)
            envTask = CreateEnvironmentAsync();

            BM = Store.Load<List<Bookmark>>("bookmarks.json");
            HIST = Store.Load<List<HistoryItem>>("history.json");
            PERMS = Store.Load<List<SitePermission>>("permissions.json");
            VAULT = Store.Load<List<VaultEntry>>("vault.json");
            if (S.Ver < 10)
            {
                S.Ver = 10;
                S.Home = Settings.MoveInternalUrl(S.Home);
                S.NewTabUrl = Settings.MoveInternalUrl(S.NewTabUrl);
                if (S.Tabs != null) foreach (var st in S.Tabs) st.Url = Settings.MoveInternalUrl(st.Url);
                foreach (var b in BM) b.Url = Settings.MoveInternalUrl(b.Url);
                if (!inPrivate) Store.Save("bookmarks.json", BM);
                fixedS = true;
            }
            if (fixedS && !inPrivate) Store.Save("settings.json", S);
            LoadUi();
            Anim.UserEnabled = S.Animations;

            // 内部ページの展開とブロックリストの読み込みは別のスレッドで行い、最初のページを開く前に待つ
            prepTask = Task.Run(() =>
            {
                PageResources.EnsureAll();
                Blocker.EnsureUserFile();
                Blocker.Load();
            });
            Plugins.Load();
            LoadPluginRules();

            Text = inPrivate ? "Tsubame (シークレット)" : "Tsubame";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            Size = new Size(1280, 820);
            MinimumSize = new Size(520, 340);
            StartPosition = FormStartPosition.CenterScreen;
            Font = AppFonts.UI(9f);
            KeyPreview = true;

            content.Dock = DockStyle.Fill; content.BackColor = Color.White;
            toolbar.Dock = DockStyle.Top; toolbar.Height = 54;
            toolbar.Controls.AddRange(new Control[] { back, fwd, reload, homeBtn, pill, transBtn, shield, pipBtn, dlBtn, accBtn, menu, vMin, vMax, vClose });
            pill.Controls.Add(lockIcon); pill.Controls.Add(addr); pill.Controls.Add(star);
            SetLock("search");
            lockIcon.TextAlign = ContentAlignment.MiddleCenter;
            lockIcon.BackColor = Color.Transparent;
            addr.Font = AppFonts.UI(11f);
            addr.BorderStyle = BorderStyle.None;
            toolbar.Paint += PaintToolbar;
            vMax.NonClient = true;
            toolbar.PassThrough = p => vMax.Visible && vMax.Bounds.Contains(p);

            bmBar.Items = BM;
            bmBar.Visible = S.ShowBookmarksBar;
            bmBar.Navigate += u => Go(u);
            bmBar.OpenInNewTab += u => Fire(SelectTabAsync(AddTab(u, null, true)));

            Controls.Add(content);
            Controls.Add(bmBar);
            Controls.Add(bar);
            Controls.Add(toolbar);
            suggest.Visible = false;
            suggest.BorderStyle = BorderStyle.None;
            suggest.DrawMode = DrawMode.OwnerDrawFixed;
            suggest.ItemHeight = 34;
            suggest.DrawItem += DrawSuggestItem;
            suggest.SizeChanged += (s, e) =>
            {
                if (suggest.Width < 20 || suggest.Height < 20) return;
                using (var p = Gfx.Round(new Rectangle(0, 0, suggest.Width, suggest.Height), 14)) suggest.Region = new Region(p);
            };
            suggest.Font = AppFonts.UI(10f);
            suggest.Click += (s, e) => PickSuggest();
            Controls.Add(suggest);
            suggest.BringToFront();

            ApplyTabLayout();
            ApplyTheme();

            toolbar.Resize += (s, e) => LayoutBar();
            SizeChanged += (s, e) =>
            {
                bar.IsMaximized = WindowState == FormWindowState.Maximized;
                // 縦型タブの時は上端をつかめる余白を残す
                Padding = WindowState == FormWindowState.Normal && S.VerticalTabs && !fsActive ? new Padding(0, 4, 0, 0) : Padding.Empty;
                bar.Invalidate();
            };
            LayoutBar();

            back.Click += (s, e) => { if (cur != null && cur.Web != null && cur.Web.CanGoBack) cur.Web.GoBack(); };
            fwd.Click += (s, e) => { if (cur != null && cur.Web != null && cur.Web.CanGoForward) cur.Web.GoForward(); };
            reload.Click += (s, e) => { if (cur != null && cur.Web != null) { if (cur.Busy) cur.Web.Stop(); else cur.Web.Reload(); } };
            star.Click += (s, e) => ToggleBookmark();
            transBtn.Click += (s, e) => Fire(TranslateCurrentAsync());
            shield.Click += (s, e) => { S.Block = !S.Block; ApplyBlockAll(); UpdateShield(); };
            pipBtn.Click += (s, e) => { if (cur != null && cur.Web != null) Fire(cur.Web.ExecuteScriptAsync(WebScripts.PipScript)); };
            dlBtn.Click += (s, e) => OpenOrFocusPage("https://mint.example/downloads.html", "ダウンロード");
            accBtn.Click += (s, e) => OpenOrFocusPage("https://mint.example/account.html", "アカウント");
            menu.Click += (s, e) => ShowMenu();
            lockIcon.Cursor = Cursors.Hand;
            lockIcon.Click += (s, e) => ShowSiteMenu(lockIcon);
            homeBtn.Click += (s, e) => GoHome();
            bar.HoverTab += OnTabHover;
            InitAddressMenu();

            vMin.Click += (s, e) => WindowState = FormWindowState.Minimized;
            vMax.Click += (s, e) => WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
            vClose.Click += (s, e) => Close();

            addr.TextChanged += (s, e) => { if (addr.Focused) UpdateSuggest(); };
            addr.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Down && suggest.Visible && suggest.Items.Count > 0) { e.Handled = true; suggest.SelectedIndex = Math.Min(suggest.Items.Count - 1, suggest.SelectedIndex + 1); }
                else if (e.KeyCode == Keys.Up && suggest.Visible && suggest.Items.Count > 0) { e.Handled = true; suggest.SelectedIndex = Math.Max(0, suggest.SelectedIndex - 1); }
                else if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    if (suggest.Visible && suggest.SelectedIndex >= 0 && suggest.SelectedIndex < suggestUrls.Count)
                    {
                        PickSuggest();
                    }
                    else { suggest.Visible = false; Go(addr.Text); }
                }
                else if (e.KeyCode == Keys.Escape) { suggest.Visible = false; UpdateAddr(true); }
            };
            addr.GotFocus += (s, e) => { pill.Active = true; addr.BackColor = theme.PillFocusBg; BeginInvoke((Action)(() => addr.SelectAll())); };
            addr.LostFocus += (s, e) => { pill.Active = false; addr.BackColor = theme.PillBg; BeginInvoke((Action)(() => { if (!suggest.Focused) suggest.Visible = false; })); };

            bar.MoveTab += MoveTab;
            InitViews();
            LocationChanged += (s, e) =>
            {
                if (cur != null && cur.Ctl != null) { try { cur.Ctl.NotifyParentWindowPositionChanged(); } catch { } }
                if (sideVisible && sideTab != null && sideTab.Ctl != null) { try { sideTab.Ctl.NotifyParentWindowPositionChanged(); } catch { } }
            };
            bar.SelectTab += i => { if (i >= 0 && i < tabs.Count) Fire(SelectTabAsync(tabs[i])); };
            bar.CloseTab += i => { if (i >= 0 && i < tabs.Count) CloseTab(tabs[i]); };
            bar.RightClickTab += ShowTabContextMenu;
            bar.NewTab += () => NewBlank();
            bar.MinimizeWin += () => WindowState = FormWindowState.Minimized;
            bar.MaximizeWin += () => WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
            bar.CloseWin += () => Close();

            powerTimer.Tick += (s, e) => { powerTimer.Stop(); Fire(PowerTickAsync()); };

            Load += (s, e) => { InitMem(); StartLinkListener(); Fire(InitAsync()); };
            FormClosing += (s, e) => { Emit("events.onBeforeClose", null); SaveAll(); closing = true; };
        }

        static async void Fire(Task t) { try { await t; } catch (Exception ex) { Log.Error("task", ex); } }

        void ApplyTheme()
        {
            theme = ThemePalette.For(S, inPrivate);
            ThemePalette.Current = theme;
            BackColor = theme.StripBg;
            content.BackColor = theme.IsDark ? Color.FromArgb(32, 33, 36) : Color.White;
            bar.ApplyTheme(theme);
            toolbar.BackColor = theme.ToolbarBg;
            bmBar.BackColor = theme.ToolbarBg;
            pill.ApplyTheme(theme);
            addr.BackColor = pill.Active ? theme.PillFocusBg : theme.PillBg;
            addr.ForeColor = theme.TextActive;
            lockIcon.ForeColor = theme.TextSub;
            foreach (var b in new[] { back, fwd, reload, homeBtn, star, pipBtn, dlBtn, accBtn, menu, vMin, vMax, vClose })
                b.ForeColor = theme.TextNormal;
            foreach (var b in pluginButtons) b.ForeColor = theme.TextNormal;
            suggest.BackColor = theme.MenuBg; suggest.ForeColor = theme.TextActive;
            foreach (var t in tabs) { t.Host.BackColor = content.BackColor; ApplyColorScheme(t); }
            ApplySideTheme();
            UpdateShield();
            UpdateTransBtn();
            UpdateAccountBtn();
            toolbar.Invalidate(true); bmBar.Invalidate(); bar.Invalidate();
        }

        void ApplyTabLayout()
        {
            SuspendLayout();
            Controls.Clear();
            bar.Narrow = S.VerticalNarrow;
            bar.SetVertical(S.VerticalTabs);
            if (S.VerticalTabs)
            {
                Controls.Add(content);
                if (sidePanel != null) Controls.Add(sidePanel);
                Controls.Add(bar);
                Controls.Add(bmBar);
                Controls.Add(toolbar);
            }
            else
            {
                Controls.Add(content);
                if (sidePanel != null) Controls.Add(sidePanel);
                Controls.Add(bmBar);
                Controls.Add(toolbar);
                Controls.Add(bar);
            }
            Controls.Add(suggest); suggest.BringToFront();
            // Controls.Clear で外れるお知らせとプレビューを戻す
            if (toast != null) { Controls.Add(toast); toast.BringToFront(); }
            if (card != null) Controls.Add(card);
            vMin.Visible = vMax.Visible = vClose.Visible = S.VerticalTabs;
            ResumeLayout();
            LayoutBar();
        }

        void LayoutBar()
        {
            int h = toolbar.Height, bw = 36, y = (h - bw) / 2, x = 10;
            foreach (var b in new[] { back, fwd, reload }) { b.SetBounds(x, y, bw, bw); x += bw + 2; }
            homeBtn.Visible = S.ShowHomeButton;
            if (S.ShowHomeButton) { homeBtn.SetBounds(x, y, bw, bw); x += bw + 2; }
            int rightEdge = toolbar.Width - 10;
            if (S.VerticalTabs)
            {
                vClose.SetBounds(rightEdge - 40, y, 40, bw);
                vMax.SetBounds(vClose.Left - 40, y, 40, bw);
                vMin.SetBounds(vMax.Left - 40, y, 40, bw);
                rightEdge = vMin.Left - 6;
            }
            menu.SetBounds(rightEdge - bw, y, bw, bw);
            accBtn.SetBounds(menu.Left - bw - 2, y, bw, bw);
            dlBtn.SetBounds(accBtn.Left - bw - 2, y, bw, bw);
            pipBtn.SetBounds(dlBtn.Left - bw - 2, y, bw, bw);
            int sw = shield.PreferredWidth(40);
            shield.SetBounds(pipBtn.Left - sw - 4, y, sw, bw);
            int tw = transBtn.PreferredWidth(48);
            transBtn.SetBounds(shield.Left - tw - 2, y, tw, bw);
            int left = transBtn.Left;
            foreach (var b in pluginButtons)
            {
                int pw = b.Badge.Length > 0 || b.Painter != null ? b.PreferredWidth(bw) : bw;
                left -= pw + 2;
                b.SetBounds(left, y, pw, bw);
            }
            int pl = x + 6, pr = left - 8;
            pill.SetBounds(pl, (h - 40) / 2, Math.Max(120, pr - pl), 40);
            lockIcon.SetBounds(12, 5, 24, 30);
            star.SetBounds(pill.Width - 40, 3, 34, 34);
            int ah = addr.PreferredHeight;
            addr.SetBounds(42, (40 - ah) / 2, Math.Max(50, pill.Width - 42 - 46), ah);
        }

        [StructLayout(LayoutKind.Sequential)] struct NcRect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hWnd);

        protected override void WndProc(ref Message m)
        {
            const int WM_NCCALCSIZE = 0x0083;
            const int WM_NCHITTEST = 0x0084;
            if (HandleMaxButton(ref m)) return;
            if (m.Msg == WM_NCCALCSIZE && m.WParam != IntPtr.Zero)
            {
                if (fsActive) { m.Result = IntPtr.Zero; return; }
                var before = (NcRect)Marshal.PtrToStructure(m.LParam, typeof(NcRect));
                base.WndProc(ref m);
                var after = (NcRect)Marshal.PtrToStructure(m.LParam, typeof(NcRect));
                // 最大化中は画面外にはみ出る枠の分だけ上を下げる
                after.Top = before.Top + (IsZoomed(Handle) ? after.Left - before.Left : 0);
                Marshal.StructureToPtr(after, m.LParam, false);
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_NCHITTEST)
            {
                base.WndProc(ref m);
                if (WindowState != FormWindowState.Maximized && !fsActive && (int)m.Result == 1)
                {
                    Point pt = PointToClient(ScreenPoint(m.LParam));
                    const int grip = 8;
                    bool l = pt.X < grip, r = pt.X >= Width - grip, t = pt.Y < grip, b = pt.Y >= Height - grip;
                    if (t && l) { m.Result = (IntPtr)13; return; }
                    if (t && r) { m.Result = (IntPtr)14; return; }
                    if (b && l) { m.Result = (IntPtr)16; return; }
                    if (b && r) { m.Result = (IntPtr)17; return; }
                    if (l) { m.Result = (IntPtr)10; return; }
                    if (r) { m.Result = (IntPtr)11; return; }
                    if (t) { m.Result = (IntPtr)12; return; }
                    if (b) { m.Result = (IntPtr)15; return; }
                    if (!S.VerticalTabs && pt.Y < bar.Height) { m.Result = (IntPtr)2; return; }
                }
                else if (WindowState == FormWindowState.Maximized && (int)m.Result == 1 && !S.VerticalTabs)
                {
                    Point pt = PointToClient(ScreenPoint(m.LParam));
                    if (pt.Y < bar.Height + Padding.Top) { m.Result = (IntPtr)2; return; }
                }
                return;
            }
            base.WndProc(ref m);
        }

        Task<CoreWebView2Environment> envTask;
        Task prepTask;
        bool sessionReady; // 前回のタブを開き終える前に閉じた場合は、保存したタブを上書きしない

        // 起動引数は自己テストからも確認できるようにまとめる。
        // JavaScript は実行速度優先、音声 MSE は Chromium の標準上限を使う。
        internal static string BuildBrowserArgs(Settings settings)
        {
            var s = settings ?? new Settings();
            int limit = Math.Max(1, Math.Min(8, s.RendererLimit));
            string args =
                "--renderer-process-limit=" + limit +
                " --disk-cache-size=" + (Math.Max(16, Math.Min(1024, s.CacheMb)) * 1048576L) +
                " --media-cache-size=16777216" +
                " --disable-domain-reliability" +
                " --no-pings" +
                " --disable-speech-api" +
                " --autoplay-policy=document-user-activation-required" +
                " --enable-features=UseEcoQoSForBackgroundProcess" +
                " --disable-features=BackForwardCache,OptimizationHints,InterestFeedV2,Translate,msWebOOUI,msPdfOOUI" + (s.LightMode ? ",SpareRendererForSitePerProcess" : "");

            // 明示的に設定された場合だけ、メモリ優先のJS最適化を使用する。
            if (s.LightMode && s.JsSizeFirst) args += " --js-flags=--optimize-for-size";
            if (s.LightMode)
                args += " --process-per-site --mse-video-buffer-size-limit-mb=96";
            if (!s.HardwareAccel) args += " --disable-gpu";
            return args;
        }

        internal static bool MigratePerformanceSettings(Settings settings)
        {
            if (settings == null || settings.Ver >= 9) return false;
            settings.Ver = 9;
            // 旧版はサイズ優先JSが既定だった。通常のブラウジングと音楽再生の応答性を優先する。
            settings.JsSizeFirst = false;
            return true;
        }

        Task<CoreWebView2Environment> CreateEnvironmentAsync()
        {
            try
            {
                // SmartScreen・部品更新(証明書失効リストなど)は止めない。
                var opts = new CoreWebView2EnvironmentOptions(BuildBrowserArgs(S), S.TranslateLang);
                return CoreWebView2Environment.CreateAsync(null, Path.Combine(Store.Dir, "WebView2"), opts);
            }
            catch (Exception ex) { return Task.FromException<CoreWebView2Environment>(ex); }
        }

        async Task InitAsync()
        {
            try
            {
                await prepTask;
                env = await envTask;

                if (!inPrivate && S.Restore && S.Tabs.Count > 0)
                {
                    foreach (var st in S.Tabs) RestoreTab(st);
                    RefreshBar();
                    await SelectTabAsync(tabs[Math.Max(0, Math.Min(S.Active, tabs.Count - 1))]);
                }
                else
                {
                    S.Workspace = ""; // 前のタブを開いていないので、ワークスペースを上書きしないように外す
                    NewHome();
                }
                sessionReady = true;
                foreach (var link in pendingLinks) Fire(SelectTabAsync(AddTab(link, null, true)));
                pendingLinks.Clear();
                Fire(Task.Run((Action)WindowsIntegration.RefreshPaths));
                RebuildPluginButtons();

                if (!string.IsNullOrEmpty(startUrl))
                {
                    var t = AddTab(Resolve(startUrl), null, true);
                    await SelectTabAsync(t);
                }

                LoadAlarms();
                ScheduleAlarms();
                if (NeedsBackground()) Fire(Task.Delay(1500).ContinueWith(_ => { if (!closing && IsHandleCreated) BeginInvoke((Action)(() => Fire(EnsureBackgroundAsync()))); }));

                if (S.CheckUpdates)
                    Fire(CheckGitHubUpdateAsync(false, null));
            }
            catch (Exception ex)
            {
                MessageBox.Show("起動に失敗しました: " + ex.Message, "Tsubame", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
            }
        }

        string GetNewTabUrl()
        {
            if (S.NewTabMode == "blank") return "about:blank";
            if (S.NewTabMode == "custom" && Settings.IsValidPageUrl(S.NewTabUrl)) return S.NewTabUrl.Trim();
            return "https://mint.example/newtab.html";
        }

        // ---------------------------------------------------------- タブ

        Tab AddTab(string url, string title, bool afterCurrent)
        {
            var t = new Tab { Url = url ?? "" };
            t.HostName = Blocker.ExtractHost(t.Url);
            if (!string.IsNullOrEmpty(title)) t.Title = title;
            t.Host = new Panel { Dock = DockStyle.Fill, Visible = false, BackColor = Color.White };
            t.Host.Resize += (s, e) => { if (t.Ctl != null) t.Ctl.Bounds = t.Host.ClientRectangle; };
            content.Controls.Add(t.Host);
            int idx = afterCurrent && cur != null ? tabs.IndexOf(cur) + 1 : tabs.Count;
            tabs.Insert(idx, t);
            RefreshBar();
            Emit("events.onTabCreated", null, t);
            return t;
        }

        void NewHome() { var t = AddTab("", null, false); Fire(SelectTabAsync(t)); }

        void NewBlank()
        {
            var t = AddTab(GetNewTabUrl(), null, true);
            Fire(SelectTabAsync(t));
            FocusAddr();
        }

        async Task SelectTabAsync(Tab t)
        {
            if (t == null || t.Closed) return;
            if (cur != t && cur != null && !cur.Closed) Emit("events.onVisibilityChanged", new { visible = false }, cur);
            bool changedTab = cur != t;
            if (changedTab && cur != null) cur.Last = DateTime.Now; // 裏に回った時刻から数える
            cur = t; t.Last = DateTime.Now;
            if (changedTab) Emit("events.onVisibilityChanged", new { visible = true }, t);
            RefreshBar(); UpdateAddr(true); UpdateShield(); UpdateTransBtn();
            LayoutViews();
            await EnsureAsync(t);
            if (cur == t && t.Ctl != null)
            {
                if (WindowState != FormWindowState.Minimized) ShowTab(t);
                LayoutViews();
                if (!addr.Focused) { try { t.Ctl.MoveFocus(CoreWebView2MoveFocusReason.Programmatic); } catch { } }
                htmlFs = t.Web.ContainsFullScreenElement; UpdateFs();
                EnforceTabLimit();
            }
        }

        async Task EnsureAsync(Tab t)
        {
            if (t.Ctl != null || t.Creating || t.Closed || env == null) return;
            t.Creating = true;
            try
            {
                CoreWebView2Controller c;
                if (inPrivate)
                {
                    var co = env.CreateCoreWebView2ControllerOptions();
                    co.IsInPrivateModeEnabled = true;
                    c = await env.CreateCoreWebView2ControllerAsync(t.Host.Handle, co);
                }
                else c = await env.CreateCoreWebView2ControllerAsync(t.Host.Handle);

                if (t.Closed || closing) { c.Close(); return; }
                t.Ctl = c; t.Web = c.CoreWebView2;
                c.Bounds = t.Host.ClientRectangle;
                c.IsVisible = IsOnScreen(t);
                c.ZoomFactorChanged += (s, e) => RememberZoom(t);
                c.GotFocus += (s, e) => OnViewFocused(t);
                MapPluginPages(c.CoreWebView2);

                var w = t.Web;
                w.Settings.IsStatusBarEnabled = false;
                w.Settings.IsGeneralAutofillEnabled = false;
                w.Settings.IsPasswordAutosaveEnabled = false;
                try { w.Profile.PreferredTrackingPreventionLevel = S.TrackingLevel == "strict" ? CoreWebView2TrackingPreventionLevel.Strict : S.TrackingLevel == "basic" ? CoreWebView2TrackingPreventionLevel.Basic : CoreWebView2TrackingPreventionLevel.Balanced; } catch { }
                ApplyColorScheme(t);
                try { c.DefaultBackgroundColor = theme.IsDark ? Color.FromArgb(32, 33, 36) : Color.White; } catch { }
                w.SetVirtualHostNameToFolderMapping("mint.example", Store.PagesDir, CoreWebView2HostResourceAccessKind.Allow);

                // まとめて登録して、最初のページを開くまでの往復の待ちを減らす(登録の順番は変わらない)
                var scripts = new List<Task>();
                if (S.HoverPrefetch)
                    scripts.Add(w.AddScriptToExecuteOnDocumentCreatedAsync(WebScripts.HoverPrefetchScript));
                if (!inPrivate && (S.SavePasswords || S.AutoFillPasswords))
                    scripts.Add(w.AddScriptToExecuteOnDocumentCreatedAsync(PwScript.Script));
                if (S.MouseGestures)
                    scripts.Add(w.AddScriptToExecuteOnDocumentCreatedAsync(WebScripts.GestureScript));
                await Task.WhenAll(scripts);

                if (t.Closed || t.Web != w) return;

                w.SourceChanged += (s, e) =>
                {
                    t.Url = w.Source;
                    t.HostName = Blocker.ExtractHost(t.Url);
                    t.Translated = false;
                    ApplySiteZoom(t);
                    ApplySiteMute(t);
                    if (t == cur) { UpdateAddr(false); UpdateTransBtn(); }
                    NotifyTasks();
                    Emit("events.onUrlChanged", new { url = t.Url }, t);
                };

                w.DocumentTitleChanged += (s, e) =>
                {
                    string nt = string.IsNullOrEmpty(w.DocumentTitle) ? "新しいタブ" : w.DocumentTitle;
                    if (t.Title != nt) { t.Title = nt; UpdateHistoryTitle(t.Url, w.DocumentTitle); RefreshBar(); Emit("events.onTabUpdated", new { change = "title" }, t); }
                };

                w.NavigationStarting += (s, e) =>
                {
                    // 以前の版で保存した内部ページのURLは、今の名前に直して開く
                    string moved = Settings.MoveInternalUrl(e.Uri);
                    if (moved != e.Uri) { e.Cancel = true; w.Navigate(moved); return; }
                    if (S.StripTracking)
                    {
                        string cleaned = Blocker.IsAuthUrl(e.Uri) ? e.Uri : TrackingCleaner.CleanUrl(e.Uri);
                        if (cleaned != e.Uri && !e.IsRedirected) { e.Cancel = true; w.Navigate(cleaned); return; }
                    }
                    CancelTranslation(t);
                    t.Busy = true; t.Blocked = 0; t.Translated = false;
                    if (t == cur) UpdateProgress();
                    t.HostName = Blocker.ExtractHost(e.Uri);
                    if (t == cur) { UpdateShield(); UpdateTransBtn(); reload.Text = "×"; reload.Glyph = "\uE711"; }
                    Emit("events.onNavigation", new { url = e.Uri }, t);
                };

                w.DOMContentLoaded += async (s, e) =>
                {
                    string pScript = Plugins.BuildInjectionScript(t.Url);
                    if (!string.IsNullOrEmpty(pScript))
                    {
                        try { await w.ExecuteScriptAsync(pScript); } catch { }
                    }
                    await CapVideoAsync(t);
                    await InjectApiPluginsAsync(t);
                };

                w.NavigationCompleted += async (s, e) =>
                {
                    t.Busy = false;
                    ApplySiteZoom(t);
                    if (!Anim.Enabled && w.Source.StartsWith("https://mint.example/", StringComparison.OrdinalIgnoreCase))
                        Fire(w.ExecuteScriptAsync("document.documentElement.classList.add('noanim')"));
                    t.HostName = Blocker.ExtractHost(w.Source); // ダウンロードなどで移動しなかった場合に戻す
                    if (t == cur) UpdateProgress();
                    if (t == cur) { reload.Text = "↻"; reload.Glyph = "\uE72C"; UpdateNav(); UpdateShield(); }
                    if (e.IsSuccess || e.HttpStatusCode >= 400) RecordHistory(t.Title, t.Url); // つながらなかったページは残さない
                    Emit("events.onTabUpdated", new { change = "loaded" }, t);

                    if (S.AutoTranslate && e.IsSuccess &&
                        t.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase) &&
                        !t.Url.StartsWith("https://mint.example/", StringComparison.OrdinalIgnoreCase))
                    {
                        string lang = await Translator.DetectPageLangAsync(w);
                        if (!t.Closed && t.Web == w && !string.IsNullOrEmpty(lang) && !S.TranslateLang.StartsWith(lang, StringComparison.OrdinalIgnoreCase))
                            await TranslateTabAsync(t);
                    }
                };

                w.PermissionRequested += (s, e) => HandlePermission(e);
                w.DownloadStarting += (s, e) => HandleDownload(e);
                // 再生の権利確認(DRM)の結果だけを記録する(接続先と状態番号のみ。原因を調べるため)
                w.WebResourceResponseReceived += (s, e) =>
                {
                    try
                    {
                        Uri u;
                        if (IsSpotifyProtectedHost(t.HostName) && Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out u) && u.AbsolutePath.IndexOf("license", StringComparison.OrdinalIgnoreCase) >= 0 && e.Request.Method == "POST")
                            Log.Info("drm-license " + u.Host + " " + e.Response.StatusCode);
                    }
                    catch (Exception ex) { Log.Error("drm-log", ex); }
                };
                w.HistoryChanged += (s, e) => { if (t == cur) UpdateNav(); };
                w.NewWindowRequested += async (s, e) =>
                {
                    bool popup = e.WindowFeatures.HasSize || e.WindowFeatures.HasPosition || string.IsNullOrEmpty(e.Uri) || e.Uri == "about:blank";
                    if (!popup) { e.Handled = true; var nt0 = AddTab(e.Uri, null, true); Fire(SelectTabAsync(nt0)); return; }
                    if (!e.IsUserInitiated) { e.Handled = true; return; }
                    // ログイン用のポップアップは window.opener が必要なので、同じ環境の新しいタブをそのまま渡す
                    var def = e.GetDeferral();
                    try
                    {
                        var nt = AddTab("", "新しいウィンドウ", true);
                        nt.NoNav = true;
                        await SelectTabAsync(nt);
                        if (nt.Web != null) e.NewWindow = nt.Web;
                        nt.NoNav = false;
                        e.Handled = true;
                    }
                    catch { e.Handled = true; }
                    finally { def.Complete(); }
                };
                w.WindowCloseRequested += (s, e) => CloseTab(t);
                w.ContainsFullScreenElementChanged += (s, e) => { if (t == cur) { htmlFs = w.ContainsFullScreenElement; UpdateFs(); } };
                // 鳴り始め・鳴り終わりのどちらでも猶予を延ばす(曲間やバッファ中に止めないため)
                w.IsDocumentPlayingAudioChanged += (s, e) => { t.AudibleUntil = DateTime.Now.AddMinutes(3); RefreshBar(); UpdateMusicMode(); Emit("events.onTabUpdated", new { change = "audio" }, t); Emit("media.onChanged", new { audible = IsAudible(t) }, t); };
                w.FrameNavigationStarting += (s, e) =>
                {
                    if (BlockOn(t) && t.Url.IndexOf("mint.example", StringComparison.OrdinalIgnoreCase) < 0 && Blocker.IsBlocked(e.Uri, t.HostName)) { e.Cancel = true; t.Blocked++; totalBlocked++; }
                };
                w.ContextMenuRequested += (s, e) => OnContextMenuRequested(t, e);
                w.WebMessageReceived += (s, e) => HandleWebMessage(t, e);

                w.WebResourceRequested += (s, e) =>
                {
                    if (e.ResourceContext == CoreWebView2WebResourceContext.Document) return;
                    if (PluginBlocked(e.Request.Uri) || (BlockOn(t) && Blocker.IsBlocked(e.Request.Uri, t.HostName)))
                    {
                        e.Response = env.CreateWebResourceResponse(null, 403, "Blocked", "");
                        t.Blocked++;
                        totalBlocked++;
                        if (t == cur && t.Blocked == 1) UpdateShield();
                    }
                };
                await ApplyBlockAsync(t);
                if (t.Closed || t.Web != w) return;

                c.AcceleratorKeyPressed += (s, e) =>
                {
                    if (e.KeyEventKind == CoreWebView2KeyEventKind.KeyDown || e.KeyEventKind == CoreWebView2KeyEventKind.SystemKeyDown)
                        if (HandleKey((Keys)e.VirtualKey)) e.Handled = true;
                };

                if (!t.NoNav)
                {
                    string u = string.IsNullOrEmpty(t.Url) ? GetNewTabUrl() : t.Url;
                    w.Navigate(u);
                }
            }
            finally { t.Creating = false; }
        }

        // ---------------------------------------------------------- 広告ブロックの切り替え

        static readonly CoreWebView2WebResourceContext[] BlockContexts =
        {
            CoreWebView2WebResourceContext.Script, CoreWebView2WebResourceContext.XmlHttpRequest,
            CoreWebView2WebResourceContext.Fetch, CoreWebView2WebResourceContext.Ping, CoreWebView2WebResourceContext.Other
        };

        static readonly CoreWebView2WebResourceContext[] ExtraBlockContexts =
        {
            CoreWebView2WebResourceContext.Image, CoreWebView2WebResourceContext.Stylesheet, CoreWebView2WebResourceContext.Media
        };

        void ApplyBlockAll() { foreach (var t in tabs.ToList()) Fire(ApplyBlockAsync(t)); }

        /// <summary>ONのときだけ通信の監視を登録する(OFFなら監視そのものを外す)</summary>
        async Task ApplyBlockAsync(Tab t)
        {
            var w = t.Web;
            if (w == null) return;
            bool extra = pluginRules.Count > 0, filter = S.Block || extra;
            if (filter != t.Filtered)
            {
                foreach (var ctx in BlockContexts)
                {
                    if (filter) w.AddWebResourceRequestedFilter("*", ctx);
                    else w.RemoveWebResourceRequestedFilter("*", ctx);
                }
                t.Filtered = filter;
            }
            // プラグインのルールがある時だけ、画像や CSS も監視する
            if (extra != t.FilteredExtra)
            {
                foreach (var ctx in ExtraBlockContexts)
                {
                    if (extra) w.AddWebResourceRequestedFilter("*", ctx);
                    else w.RemoveWebResourceRequestedFilter("*", ctx);
                }
                t.FilteredExtra = extra;
            }
            bool cosmetic = S.Block && S.CosmeticBlock;
            if (cosmetic && t.CosmeticId == null)
            {
                t.CosmeticId = ""; // 登録中
                string id = await w.AddScriptToExecuteOnDocumentCreatedAsync(CosmeticSource());
                if (t.Web != w) return;
                t.CosmeticId = id;
                if (!(S.Block && S.CosmeticBlock)) { w.RemoveScriptToExecuteOnDocumentCreated(id); t.CosmeticId = null; }
            }
            else if (!cosmetic && !string.IsNullOrEmpty(t.CosmeticId))
            {
                w.RemoveScriptToExecuteOnDocumentCreated(t.CosmeticId);
                t.CosmeticId = null;
            }
        }

        void HandlePermission(CoreWebView2PermissionRequestedEventArgs e)
        {
            string origin = Blocker.ExtractHost(e.Uri);
            string kind = e.PermissionKind.ToString();
            if (origin == "mint.example" && e.PermissionKind == CoreWebView2PermissionKind.Geolocation) { e.State = CoreWebView2PermissionState.Allow; return; }
            var saved = PERMS.FirstOrDefault(p => p.Origin == origin && p.Kind == kind);
            if (saved != null)
            {
                e.State = saved.Allow ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
                return;
            }
            if (e.PermissionKind == CoreWebView2PermissionKind.Notifications)
            {
                e.State = CoreWebView2PermissionState.Deny;
                PERMS.Add(new SitePermission { Origin = origin, Kind = kind, Allow = false });
                SavePerms();
                return;
            }
            if (e.PermissionKind == CoreWebView2PermissionKind.Camera ||
                e.PermissionKind == CoreWebView2PermissionKind.Microphone ||
                e.PermissionKind == CoreWebView2PermissionKind.Geolocation)
            {
                // WebView2 のイベントの中で画面を開くと固まることがあるので、後から開く
                var def = e.GetDeferral();
                BeginInvoke((Action)(() =>
                {
                    try
                    {
                        bool allow = MessageBox.Show(this, origin + " が " + kind + " へのアクセスを求めています。許可しますか？", "Tsubame サイト権限", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
                        e.State = allow ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
                        PERMS.Add(new SitePermission { Origin = origin, Kind = kind, Allow = allow });
                        SavePerms();
                    }
                    catch (Exception ex) { Log.Error("permission", ex); }
                    finally { try { def.Complete(); } catch (Exception ex) { Log.Error("permission", ex); } }
                }));
            }
        }

        void SavePerms() { if (!inPrivate) Store.Save("permissions.json", PERMS); }

        int downloadSeq;

        void HandleDownload(CoreWebView2DownloadStartingEventArgs e)
        {
            PrepareDownload(e);
            if (e.Cancel) return;
            var op = e.DownloadOperation;
            var item = new DownloadItem
            {
                FileName = Path.GetFileName(e.ResultFilePath),
                Path = e.ResultFilePath,
                Url = op.Uri,
                State = "ダウンロード中",
                Total = (long)(op.TotalBytesToReceive ?? 0),
                Time = DateTime.Now.ToString("HH:mm:ss"),
                Id = ++downloadSeq
            };
            DOWNLOADS.Insert(0, item);
            downloadOps[item.Id] = op;
            Emit("downloads.onCreated", DownloadInfo(item));
            NotifyDownloads();
            dlBtn.ForeColor = theme.Accent;

            op.BytesReceivedChanged += (s, ev) => { item.Received = op.BytesReceived; item.Total = (long)(op.TotalBytesToReceive ?? 0); NotifyDownloads(); };
            op.StateChanged += (s, ev) =>
            {
                item.State = op.State == CoreWebView2DownloadState.Completed ? "完了" :
                             op.State == CoreWebView2DownloadState.Interrupted ? "中断" : "ダウンロード中";
                if (op.State == CoreWebView2DownloadState.Completed) { item.Received = op.BytesReceived; dlBtn.ForeColor = theme.TextNormal; downloadOps.Remove(item.Id); }
                Emit("downloads.onChanged", DownloadInfo(item));
                NotifyDownloads();
            };
        }

        void HandleWebMessage(Tab t, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                var msg = Store.J.Deserialize<Dictionary<string, object>>(e.WebMessageAsJson);
                if (msg == null) return;

                if (msg.ContainsKey("mintCred")) { OnCredCaptured(t, e.Source, msg["mintCred"]); return; }
                if (msg.ContainsKey("mintCredReq")) { OnCredRequest(t, e.Source, null); return; }
                if (msg.ContainsKey("mintCredPick")) { var pk = msg["mintCredPick"] as Dictionary<string, object>; if (pk != null && pk.ContainsKey("u")) OnCredRequest(t, e.Source, Convert.ToString(pk["u"])); return; }
                if (msg.ContainsKey("mintGesture") && S.MouseGestures)
                {
                    string g = Convert.ToString(msg["mintGesture"]);
                    if (g == "L" && t.Web != null && t.Web.CanGoBack) t.Web.GoBack();
                    else if (g == "R" && t.Web != null && t.Web.CanGoForward) t.Web.GoForward();
                    else if (g == "DR") CloseTab(t);
                    else if (g == "UR") NewBlank();
                    else if (g == "LU") { if (closed.Count > 0) Fire(SelectTabAsync(AddTab(closed.Pop(), null, true))); }
                    else if (g == "UD" && t.Web != null) t.Web.Reload();
                    else if (g == "U" && t.Web != null) Fire(t.Web.ExecuteScriptAsync("window.scrollTo({top:0,behavior:'smooth'})"));
                    else if (g == "D" && t.Web != null) Fire(t.Web.ExecuteScriptAsync("window.scrollTo({top:document.body.scrollHeight,behavior:'smooth'})"));
                    return;
                }

                if (string.IsNullOrEmpty(e.Source) || !e.Source.StartsWith("https://mint.example/", StringComparison.OrdinalIgnoreCase))
                    return;
                if (!msg.ContainsKey("cmd")) return;
                string cmd = Convert.ToString(msg["cmd"]);

                if (HandleExtraMessage(t, cmd, msg)) { }
                else if (HandleBookmarkMessage(t.Web, cmd, msg)) { }
                else if (cmd == "navigate" && msg.ContainsKey("query")) Go(Convert.ToString(msg["query"]));
                else if (cmd == "getNewTabData")
                {
                    int sleeping = tabs.Count(x => (x.Ctl == null || x.Suspended) && !IsShown(x));
                    var acc = AccountManager.GetByEmail(S.ActiveAccountEmail);
                    t.Web.PostWebMessageAsJson(Store.J.Serialize(new
                    {
                        cmd = "newTabData",
                        bookmarks = BM,
                        memMb = GetTotalMemoryMb(),
                        tabs = tabs.Count,
                        sleeping = sleeping,
                        blocked = totalBlocked,
                        accountName = acc != null ? acc.Name : "",
                        background = BackgroundName(),
                        dim = S.BackgroundDim
                    }));
                }
                else if (cmd == "getSettings") SendSettingsToWeb(t.Web);
                else if (cmd == "saveSettings")
                {
                    SaveSettingsFrom(t, msg);
                }
                else if (cmd == "clearPermissions") { PERMS.Clear(); SavePerms(); SendSettingsToWeb(t.Web); }
                else if (cmd == "checkUpdateNow") { Fire(CheckGitHubUpdateAsync(true, t.Web)); }
                else if (cmd == "openBlocklist") { Blocker.EnsureUserFile(); OpenData("blocklist.txt", ""); }
                else if (cmd == "reloadBlocker") { Blocker.Load(); SendSettingsToWeb(t.Web); t.Web.PostWebMessageAsJson(Store.J.Serialize(new { cmd = "toast", text = "再読み込み完了 (" + Blocker.Count + "件)" })); }
                else if (HandlePluginMessage(t, cmd, msg)) { }
                else if (HandleCatalogMessage(t, cmd, msg)) { }
                else if (HandleWindowsMessage(t, cmd, msg)) { }
                else if (cmd == "openPluginsDir") { Plugins.EnsureDir(); Process.Start("explorer.exe", Store.PluginsDir); }
                else if (cmd == "editPage") { string full = Path.Combine(Store.PagesDir, Path.GetFileName(Convert.ToString(msg["page"]))); if (File.Exists(full)) Process.Start("notepad.exe", "\"" + full + "\""); }
                else if (cmd == "clearData") ClearBrowsingDataAsync(t.Web);
                else if (cmd == "getHistory") t.Web.PostWebMessageAsJson(Store.J.Serialize(new { cmd = "historyData", items = HIST }));
                else if (cmd == "clearHistory") { HIST.Clear(); Store.Save("history.json", HIST); }
                else if (cmd == "getDownloads") t.Web.PostWebMessageAsJson(Store.J.Serialize(new { cmd = "downloadsData", items = DOWNLOADS }));
                else if (cmd == "openDownloadFolder") { string p = Convert.ToString(msg["path"]); if (File.Exists(p)) Process.Start("explorer.exe", "/select,\"" + p + "\""); }
                else if (cmd == "getTasks") SendTasksToWeb(t.Web);
                else if (cmd == "getTaskMem") { MeasureMemory(); Post(t.Web, new { cmd = "tasksMem", memMb = memWs, privateMb = memPrivate }); }
                else if (cmd == "trimMemory") { TrimWorkingSets(); SendTasksToWeb(t.Web); }
                else if (cmd == "sleepTab")
                {
                    int idx = Convert.ToInt32(msg["index"]);
                    if (idx >= 0 && idx < tabs.Count && !IsShown(tabs[idx]) && tabs[idx].Ctl != null)
                    {
                        DisposeWebView(tabs[idx]);
                        RefreshBar(); SendTasksToWeb(t.Web);
                    }
                }
                else if (cmd == "closeTabIdx")
                {
                    int idx = Convert.ToInt32(msg["index"]);
                    if (idx >= 0 && idx < tabs.Count) { CloseTab(tabs[idx]); if (t.Web != null) SendTasksToWeb(t.Web); }
                }
                else if (cmd == "getAccountData") SendAccountToWeb(t.Web, null);
                else if (cmd == "loginAccount")
                {
                    AccountRecord acc;
                    string err = AccountManager.Login(Convert.ToString(msg["email"]), Convert.ToString(msg["password"]), out acc);
                    if (err == null && acc != null) { S.ActiveAccountEmail = acc.Email; Store.Save("settings.json", S); UpdateAccountBtn(); }
                    SendAccountToWeb(t.Web, err);
                }
                else if (cmd == "registerAccount")
                {
                    AccountRecord acc;
                    string err = AccountManager.Register(Convert.ToString(msg["email"]), Convert.ToString(msg["name"]), Convert.ToString(msg["password"]), out acc);
                    if (err == null && acc != null) { S.ActiveAccountEmail = acc.Email; Store.Save("settings.json", S); UpdateAccountBtn(); }
                    SendAccountToWeb(t.Web, err);
                }
                else if (cmd == "logout") { S.ActiveAccountEmail = ""; Store.Save("settings.json", S); UpdateAccountBtn(); SendAccountToWeb(t.Web, null); }
                else if (cmd == "addVault")
                {
                    VAULT.Add(new VaultEntry
                    {
                        Site = SiteOf(Convert.ToString(msg["site"]).Contains("/") ? Convert.ToString(msg["site"]) : "https://" + Convert.ToString(msg["site"])),
                        Username = Convert.ToString(msg["username"]),
                        EncryptedPassword = AccountManager.Protect(Convert.ToString(msg["password"])),
                        Updated = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
                    });
                    Store.Save("vault.json", VAULT);
                    SendAccountToWeb(t.Web, null);
                }
                else if (cmd == "deleteVault")
                {
                    int idx = Convert.ToInt32(msg["index"]);
                    if (VaultMatches(idx, msg)) { VAULT.RemoveAt(idx); Store.Save("vault.json", VAULT); }
                    SendAccountToWeb(t.Web, null);
                }
                else if (cmd == "searchLocal" && msg.ContainsKey("query"))
                {
                    string q = Convert.ToString(msg["query"]).ToLowerInvariant();
                    var hits = BM.Where(b => (b.Title ?? "").ToLowerInvariant().Contains(q) || (b.Url ?? "").ToLowerInvariant().Contains(q))
                                 .Select(b => new { b.Title, b.Url })
                                 .Concat(HIST.Where(h => (h.Title ?? "").ToLowerInvariant().Contains(q) || (h.Url ?? "").ToLowerInvariant().Contains(q))
                                             .Select(h => new { h.Title, h.Url }))
                                 .GroupBy(x => x.Url).Select(g => g.First()).Take(8).ToList();
                    t.Web.PostWebMessageAsJson(Store.J.Serialize(new { cmd = "searchLocalResults", items = hits }));
                }
            }
            catch (Exception ex) { Log.Error("web-message", ex); }
        }

        void SendAccountToWeb(CoreWebView2 web, string error)
        {
            var acc = AccountManager.GetByEmail(S.ActiveAccountEmail);
            web.PostWebMessageAsJson(Store.J.Serialize(new { cmd = "accountData", account = acc, vault = VaultListForWeb(), error = error ?? "", savePasswords = S.SavePasswords, autoFill = S.AutoFillPasswords, never = S.NeverSaveSites ?? "" }));
        }

        void SendTasksToWeb(CoreWebView2 web, bool withMemory = true)
        {
            var list = tabs.Select((tb, i) => new
            {
                index = i,
                title = tb.Title,
                url = tb.Url,
                active = tb == cur,
                state = tb == cur ? "アクティブ" : (tb.Ctl == null ? "スリープ(0MB)" : (tb.Suspended ? "サスペンド(CPU 0%)" : "待機中"))
            }).ToList();
            Post(web, new { cmd = "tasksData", tabs = list });
            if (!withMemory) return;
            MeasureMemory();
            Post(web, new { cmd = "tasksMem", memMb = memWs, privateMb = memPrivate });
        }

        void SendSettingsToWeb(CoreWebView2 web)
        {
            var plist = PluginList(false);
            var sd = Store.J.Deserialize<Dictionary<string, object>>(Store.J.Serialize(S));
            sd.Remove("DiscordWebhook"); sd.Remove("GitHubToken"); sd.Remove("Tabs");
            web.PostWebMessageAsJson(Store.J.Serialize(new { cmd = "settingsData", settings = sd, webhookSet = !string.IsNullOrEmpty(S.DiscordWebhook), tokenSet = !string.IsNullOrEmpty(S.GitHubToken), version = UpdateChecker.CurrentVersion, isDark = theme.IsDark, blockCount = Blocker.Count, memMb = GetTotalMemoryMb(), plugins = plist, permissions = PERMS, defaults = new { search = Settings.DefaultSearch, newTab = Settings.DefaultNewTab } }));
        }

        void CloseTab(Tab t)
        {
            if (t.Closed) return;
            if (t == sideTab) { CloseSidePanel(); return; }
            if (!string.IsNullOrEmpty(t.Url) && !t.Url.StartsWith("https://mint.example/", StringComparison.OrdinalIgnoreCase))
                closed.Push(t.Url);
            int i = tabs.IndexOf(t);
            Emit("events.onTabRemoved", null, t);
            t.Closed = true;
            var partner = EndSplitFor(t);
            tabs.Remove(t);
            OnTabHover(-1);
            content.Controls.Remove(t.Host);
            DisposeWebView(t);
            t.Host.Dispose();
            if (tabs.Count == 0) { cur = null; NewHome(); return; }
            if (t == cur) Fire(SelectTabAsync(partner ?? tabs[Math.Min(i, tabs.Count - 1)]));
            else { RefreshBar(); LayoutViews(); }
        }

        void Cycle(int d)
        {
            if (tabs.Count < 2 || cur == null) return;
            int i = (tabs.IndexOf(cur) + d + tabs.Count) % tabs.Count;
            Fire(SelectTabAsync(tabs[i]));
        }

        static void CancelTranslation(Tab t)
        {
            var c = t.TransCts;
            t.TransCts = null;
            if (c != null) c.Cancel();
        }

        /// <summary>同じタブの翻訳は同時に1つだけ。ページ移動やタブを閉じると中止する。</summary>
        async Task<string> TranslateTabAsync(Tab t)
        {
            var w = t.Web;
            if (w == null || t.Translating) return "busy";
            t.Translating = true;
            var cts = new System.Threading.CancellationTokenSource();
            t.TransCts = cts;
            try
            {
                string st = await Translator.TranslatePageAsync(w, S.TranslateLang, cts.Token);
                if (cts.IsCancellationRequested || t.Web != w) return "cancelled";
                if (st == "translated") t.Translated = true;
                else if (st == "reverted") t.Translated = false;
                if (t == cur) UpdateTransBtn();
                return st;
            }
            finally
            {
                t.Translating = false;
                if (t.TransCts == cts) t.TransCts = null;
                cts.Dispose();
            }
        }

        async Task TranslateCurrentAsync()
        {
            if (cur == null || cur.Web == null) return;
            transBtn.Enabled = false;
            try
            {
                string st = await TranslateTabAsync(cur);
                if (st == "empty" || st == "failed")
                    MessageBox.Show(this, st == "empty" ? "翻訳できるテキストが見つかりませんでした。" : "翻訳に失敗しました。ネットワークを確認してもう一度試してください。", "Tsubame");
                UpdateTransBtn();
            }
            finally { transBtn.Enabled = true; }
        }

        void RecordHistory(string title, string url)
        {
            if (inPrivate || string.IsNullOrEmpty(url)) return;
            if (url.StartsWith("about:", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://mint.example/", StringComparison.OrdinalIgnoreCase) || Plugins.PageId(url) != null) return;
            if (HIST.Count > 0 && HIST[0].Url == url) return;
            HIST.Insert(0, new HistoryItem { Title = title ?? url, Url = url, Time = DateTime.Now.ToString("MM/dd HH:mm") });
            if (HIST.Count > 500) HIST.RemoveRange(500, HIST.Count - 500);
            Emit("history.onVisited", new { title = HIST[0].Title, url });
        }

        void UpdateHistoryTitle(string url, string title)
        {
            if (!inPrivate && !string.IsNullOrEmpty(title) && HIST.Count > 0 && HIST[0].Url == url) HIST[0].Title = title;
        }

        void RefreshBar()
        {
            bar.Ids = tabs.Select(x => x.Id).ToList();
            bar.Titles = tabs.Select(x => x.Title).ToList();
            bar.Sleeping = tabs.Select(x => (x.Ctl == null || x.Suspended) && !x.Creating && !IsShown(x)).ToList();
            bar.Pinned = tabs.Select(x => x.Pinned).ToList();
            bar.Audio = tabs.Select(x => { try { return x.Web == null || !x.Web.IsDocumentPlayingAudio ? (x.Web != null && x.Web.IsMuted ? 2 : 0) : (x.Web.IsMuted ? 2 : 1); } catch { return 0; } }).ToList();
            bar.Active = cur == null ? 0 : tabs.IndexOf(cur);
            bar.Folded = FoldedLabels();
            bar.GroupColors = tabs.Select(x => string.IsNullOrEmpty(x.Group) ? Color.Empty : Color.FromArgb(x.GroupColor)).ToList();
            bar.Animate();
            NotifyTasks();
            SchedulePower();
            UpdateProgress();
            Text = (cur == null ? "" : cur.Title + " - ") + (inPrivate ? "Tsubame (シークレット)" : "Tsubame");
        }

        static string ToDisplayUrl(string url)
        {
            if (string.IsNullOrEmpty(url) || url == "about:blank") return "";
            if (url.Equals("https://mint.example/newtab.html", StringComparison.OrdinalIgnoreCase)) return "";
            if (url.Equals("https://mint.example/settings.html", StringComparison.OrdinalIgnoreCase)) return "mint://settings";
            if (url.Equals("https://mint.example/history.html", StringComparison.OrdinalIgnoreCase)) return "mint://history";
            if (url.Equals("https://mint.example/account.html", StringComparison.OrdinalIgnoreCase)) return "mint://account";
            if (url.Equals(BookmarksUrl, StringComparison.OrdinalIgnoreCase)) return "mint://bookmarks";
            if (url.Equals("https://mint.example/tasks.html", StringComparison.OrdinalIgnoreCase)) return "mint://tasks";
            if (url.Equals("https://mint.example/downloads.html", StringComparison.OrdinalIgnoreCase)) return "mint://downloads";
            string pid = Plugins.PageId(url);
            if (pid != null) return "mint://plugin/" + pid;
            return url;
        }

        void UpdateAddr(bool force)
        {
            if (cur == null || (!force && addr.Focused)) return;
            string disp = ToDisplayUrl(cur.Url);
            addr.Text = disp;
            if (cur.Url.StartsWith("https://mint.example/", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(disp)) SetLock("search");
            else if (cur.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) SetLock("lock");
            else SetLock("info");
            bool bk = BM.Any(b => b.Url == cur.Url);
            star.Text = bk ? "★" : "☆"; star.Glyph = bk ? "\uE735" : "\uE734";
            star.ForeColor = bk ? theme.Accent : theme.TextNormal;
            UpdateNav();
        }

        void UpdateNav()
        {
            if (cur == null) return;
            back.Enabled = cur.Web != null && cur.Web.CanGoBack;
            fwd.Enabled = cur.Web != null && cur.Web.CanGoForward;
        }

        void UpdateShield()
        {
            shield.Badge = S.Block ? (cur == null ? 0 : cur.Blocked).ToString() : "OFF";
            shield.ForeColor = S.Block ? theme.Accent : theme.TextSub;
            LayoutBar(); shield.Invalidate();
        }

        void UpdateTransBtn()
        {
            bool on = cur != null && cur.Translated;
            transBtn.Text = on ? "原文" : "翻訳";
            transBtn.ForeColor = on ? theme.Accent : theme.TextNormal;
            LayoutBar();
        }

        void UpdateAccountBtn()
        {
            var acc = AccountManager.GetByEmail(S.ActiveAccountEmail);
            accBtn.ForeColor = acc != null ? theme.Accent : theme.TextNormal;
        }

        async Task TestWebhookAsync(CoreWebView2 web)
        {
            bool ok = await UpdateChecker.SendDiscordEmbedAsync(S.WebhookPlain, "Tsubame Webhook テスト", "GitHub Releases 通知が正常に設定されました！", "https://github.com");
            if (web != null)
                web.PostWebMessageAsJson(Store.J.Serialize(new { cmd = "toast", text = ok ? "Discord にテスト送信しました" : "Webhook の送信に失敗しました" }));
        }

        void PickSuggest()
        {
            if (suggest.SelectedIndex >= 0 && suggest.SelectedIndex < suggestUrls.Count)
            {
                string u = suggestUrls[suggest.SelectedIndex];
                suggest.Visible = false;
                if (u.StartsWith("calc:", StringComparison.Ordinal)) CopyResult(u.Substring(5));
                else Go(u);
            }
        }

        void FocusAddr() { addr.Focus(); addr.SelectAll(); }

        string Resolve(string s)
        {
            s = (s ?? "").Trim();
            if (s.Length == 0) return GetNewTabUrl();
            if (s.Equals("mint://settings", StringComparison.OrdinalIgnoreCase)) return "https://mint.example/settings.html";
            if (s.Equals("mint://newtab", StringComparison.OrdinalIgnoreCase)) return "https://mint.example/newtab.html";
            if (s.Equals("mint://history", StringComparison.OrdinalIgnoreCase)) return "https://mint.example/history.html";
            if (s.Equals("mint://passwords", StringComparison.OrdinalIgnoreCase)) return "https://mint.example/account.html";
            if (s.Equals("mint://account", StringComparison.OrdinalIgnoreCase)) return "https://mint.example/account.html";
            if (s.Equals("mint://bookmarks", StringComparison.OrdinalIgnoreCase)) return BookmarksUrl;
            if (s.Equals("mint://tasks", StringComparison.OrdinalIgnoreCase)) return "https://mint.example/tasks.html";
            if (s.Equals("mint://downloads", StringComparison.OrdinalIgnoreCase)) return "https://mint.example/downloads.html";
            if (Regex.IsMatch(s, @"^[a-zA-Z][a-zA-Z0-9+.\-]*://") || s.StartsWith("about:") || s.StartsWith("edge:"))
                return S.StripTracking ? TrackingCleaner.CleanUrl(s) : s;
            if (s.IndexOf(' ') < 0 && (s.Contains(".") || s.StartsWith("localhost")))
            {
                bool local = s.StartsWith("localhost") || Regex.IsMatch(s, @"^(\d{1,3}\.){3}\d{1,3}(:\d+)?(/|$)");
                string u = (local ? "http://" : "https://") + s;
                return S.StripTracking ? TrackingCleaner.CleanUrl(u) : u;
            }
            string kw = ApplyKeyword(s);
            return kw ?? S.BuildSearchUrl(s);
        }

        async void Go(string text)
        {
            if (cur == null) return;
            string u = Resolve(text);
            Uri chk;
            if (!Uri.TryCreate(u, UriKind.Absolute, out chk)) u = S.BuildSearchUrl(text ?? "");
            try
            {
                if (cur.Web != null) { cur.Url = u; cur.Web.Navigate(u); cur.Ctl.MoveFocus(CoreWebView2MoveFocusReason.Programmatic); }
                else { cur.Url = u; await EnsureAsync(cur); }
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Tsubame"); }
            UpdateAddr(true);
        }

        void OpenOrFocusPage(string url, string title)
        {
            var ex = tabs.FirstOrDefault(x => string.Equals(x.Url, url, StringComparison.OrdinalIgnoreCase));
            if (ex != null) { Fire(SelectTabAsync(ex)); return; }
            var nt = AddTab(url, title, true);
            Fire(SelectTabAsync(nt));
        }

        void ToggleBookmark()
        {
            if (cur == null || string.IsNullOrEmpty(cur.Url) || cur.Url.StartsWith("https://mint.example/")) return;
            var ex = BM.FirstOrDefault(b => b.Url == cur.Url);
            if (ex != null) BM.Remove(ex); else BM.Add(new Bookmark { Title = cur.Title, Url = cur.Url });
            SaveBookmarks();
        }

        bool HandleKey(Keys k) { return HandleKey(k, ModifierKeys); }

        bool HandleKey(Keys k, Keys modifiers)
        {
            // ProcessCmdKey から渡されるキー情報を優先し、OS側の状態取得タイミングに依存しない。
            bool ctrl = (modifiers & Keys.Control) != 0, shift = (modifiers & Keys.Shift) != 0, alt = (modifiers & Keys.Alt) != 0;
            if (ctrl && shift && k == Keys.D && S.DevMode) { OpenDevPage(); return true; }
            if (k != Keys.None && pluginCommands.Count > 0 && RunPluginCommand(k | modifiers)) return true;
            if (ctrl && k == Keys.T)
            {
                if (shift && closed.Count > 0) { var t = AddTab(closed.Pop(), null, true); Fire(SelectTabAsync(t)); }
                else NewBlank();
                return true;
            }
            if (ctrl && (k == Keys.W || k == Keys.F4)) { if (cur != null) CloseTab(cur); return true; }
            if ((ctrl && k == Keys.L) || k == Keys.F6 || (alt && k == Keys.D)) { FocusAddr(); return true; }
            if (ctrl && k == Keys.B && shift) { S.ShowBookmarksBar = !S.ShowBookmarksBar; SetBookmarkBar(S.ShowBookmarksBar); return true; }
            if (ctrl && k == Keys.D) { ToggleBookmark(); return true; }
            if (ctrl && shift && k == Keys.O) { OpenOrFocusPage(BookmarksUrl, "ブックマーク"); return true; }
            if (ctrl && shift && (k == Keys.PageUp || k == Keys.PageDown)) { MoveCurrentTab(k == Keys.PageUp ? -1 : 1); return true; }
            if (ctrl && k == Keys.H) { OpenOrFocusPage("https://mint.example/history.html", "履歴"); return true; }
            if (ctrl && k == Keys.J) { OpenOrFocusPage("https://mint.example/downloads.html", "ダウンロード"); return true; }
            if (ctrl && k == Keys.P) { if (cur != null && cur.Web != null) cur.Web.ShowPrintUI(); return true; }
            if (ctrl && k == Keys.Oemcomma) { OpenOrFocusPage("https://mint.example/settings.html", "設定"); return true; }
            if (ctrl && k == Keys.N) { Process.Start(Application.ExecutablePath, shift ? "--inprivate" : ""); return true; }
            if (ctrl && k == Keys.Tab) { Cycle(shift ? -1 : 1); return true; }
            if (ctrl && k >= Keys.D1 && k <= Keys.D9) { int n = k == Keys.D9 ? tabs.Count - 1 : k - Keys.D1; if (n >= 0 && n < tabs.Count) Fire(SelectTabAsync(tabs[n])); return true; }
            if (ctrl && (k == Keys.Oemplus || k == Keys.Add)) { if (cur != null && cur.Ctl != null) { cur.Ctl.ZoomFactor = Math.Min(3.0, cur.Ctl.ZoomFactor + 0.1); ShowZoom(); } return true; }
            if (ctrl && (k == Keys.OemMinus || k == Keys.Subtract)) { if (cur != null && cur.Ctl != null) { cur.Ctl.ZoomFactor = Math.Max(0.3, cur.Ctl.ZoomFactor - 0.1); ShowZoom(); } return true; }
            if (ctrl && k == Keys.D0) { if (cur != null && cur.Ctl != null) { cur.Ctl.ZoomFactor = 1.0; ShowZoom(); } return true; }
            if (k == Keys.F5 || (ctrl && k == Keys.R)) { if (cur != null && cur.Web != null) cur.Web.Reload(); return true; }
            if (k == Keys.F11) { ToggleF11(); return true; }
            if (ctrl && !shift && k == Keys.S) { Fire(SavePageAsync()); return true; }
            if (ctrl && !shift && k == Keys.O) { OpenFile(); return true; }
            if (ctrl && !shift && (k == Keys.E || k == Keys.K)) { FocusAddr(); return true; }
            if (ctrl && shift && k == Keys.E) { ToggleSidePanel(); return true; }
            if (alt && k == Keys.Home) { GoHome(); return true; }
            if (k == Keys.Escape && f11Fs) { ToggleF11(); return true; }
            if (ctrl && k == Keys.U) { ViewSource(); return true; }
            if (ctrl && shift && k == Keys.A) { ShowTabSearch(); return true; }
            if (shift && k == Keys.Escape) { OpenOrFocusPage("https://mint.example/tasks.html", "タスク管理"); return true; }
            if (ctrl && shift && k == Keys.Delete) { if (cur != null && cur.Web != null) ClearBrowsingDataAsync(cur.Web); return true; }
            if (k == Keys.F12) { if (cur != null && cur.Web != null) cur.Web.OpenDevToolsWindow(); return true; }
            if (alt && k == Keys.Left) { if (cur != null && cur.Web != null && cur.Web.CanGoBack) cur.Web.GoBack(); return true; }
            if (alt && k == Keys.Right) { if (cur != null && cur.Web != null && cur.Web.CanGoForward) cur.Web.GoForward(); return true; }
            return false;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (HandleKey(keyData & Keys.KeyCode, keyData & Keys.Modifiers)) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        async void ClearBrowsingDataAsync(CoreWebView2 web)
        {
            try
            {
                if (web != null && MessageBox.Show("履歴・Cookie・キャッシュを消します。ログイン中のサイトからはログアウトされます。よろしいですか？", "Tsubame", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    await web.Profile.ClearBrowsingDataAsync();
                    HIST.Clear();
                    Store.Save("history.json", HIST);
                    MessageBox.Show("消去しました。", "Tsubame");
                }
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Tsubame"); }
        }

        static void OpenData(string name, string initial)
        {
            try
            {
                Directory.CreateDirectory(Store.Dir);
                string p = Path.Combine(Store.Dir, name);
                if (!File.Exists(p)) File.WriteAllText(p, initial);
                Process.Start("notepad.exe", "\"" + p + "\"");
            }
            catch { }
        }

        void SaveAll()
        {
            powerTimer.Stop();
            if (!inPrivate)
            {
                if (S.ClearOnExit)
                {
                    HIST.Clear();
                    try
                    {
                        var activeWeb = tabs.FirstOrDefault(x => x.Web != null)?.Web;
                        if (activeWeb != null) Fire(activeWeb.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.BrowsingHistory | CoreWebView2BrowsingDataKinds.DiskCache));
                    }
                    catch { }
                }
                if (sessionReady)
                {
                    S.Tabs = SessionTabs();
                    SaveCurrentWorkspace();
                    S.Active = Math.Max(0, S.Tabs.FindIndex(x => cur != null && x.Url == cur.Url));
                }
                Store.Save("settings.json", S);
                Store.Save("bookmarks.json", BM);
                Store.Save("history.json", HIST);
            }
        }
    }
}
