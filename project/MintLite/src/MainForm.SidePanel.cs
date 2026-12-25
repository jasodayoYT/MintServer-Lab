using System;
using System.Drawing;
using System.Windows.Forms;

namespace MintLite
{
    /// <summary>
    /// 画面の右に開くサイドパネル。中身は普通のタブと同じ仕組み(広告ブロック・権限・ダウンロード)だが、
    /// タブ一覧には入れないので、停止やスリープの対象にならない(音楽が止まらない)。
    /// </summary>
    partial class MainForm
    {
        Tab sideTab;
        Panel sidePanel;
        bool sideVisible;

        static readonly string[][] SideSites =
        {
            new[] { "Spotify", "https://open.spotify.com/" },
            new[] { "Discord", "https://discord.com/app" },
            new[] { "YouTube Music", "https://music.youtube.com/" },
            new[] { "翻訳", "https://translate.google.com/" },
        };

        void ToggleSidePanel()
        {
            if (sideTab != null && sideVisible) HideSidePanel();
            else ShowSidePanel(null);
        }

        void ShowSidePanel(string url)
        {
            if (sidePanel == null) BuildSidePanel();
            sideVisible = true;
            sidePanel.Width = SideWidth();
            sidePanel.Visible = !fsActive;
            if (sideTab == null)
            {
                string start = url ?? (Settings.IsValidPageUrl(S.SidePanelUrl) ? S.SidePanelUrl : SideSites[0][1]);
                sideTab = new Tab { Url = start, HostName = Blocker.ExtractHost(start), Title = "サイドパネル" };
                var t = sideTab;
                t.Host = new Panel { Dock = DockStyle.Fill, BackColor = content.BackColor };
                t.Host.Resize += (s, e) => { if (t.Ctl != null) t.Ctl.Bounds = t.Host.ClientRectangle; };
                sidePanel.Controls.Add(t.Host);
                t.Host.BringToFront();
                Fire(EnsureAsync(t));
            }
            else
            {
                if (url != null && sideTab.Web != null) sideTab.Web.Navigate(url);
                ShowSideView(true);
            }
            if (url != null) RememberSideUrl(url);
        }

        /// <summary>画面からしまうだけ(音楽は鳴り続ける)</summary>
        void HideSidePanel()
        {
            if (sidePanel == null) return;
            sideVisible = false;
            sidePanel.Visible = false;
            ShowSideView(false);
        }

        /// <summary>閉じてメモリを返す</summary>
        void CloseSidePanel()
        {
            if (sideTab == null) { HideSidePanel(); return; }
            var t = sideTab;
            if (t.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) RememberSideUrl(t.Url);
            sideTab = null;
            t.Closed = true;
            HideSidePanel();
            sidePanel.Controls.Remove(t.Host);
            DisposeWebView(t);
            t.Host.Dispose();
        }

        void ShowSideView(bool shown)
        {
            if (sideTab == null || sideTab.Ctl == null) return;
            try
            {
                sideTab.Ctl.IsVisible = shown && WindowState != FormWindowState.Minimized;
                if (shown) { sideTab.Ctl.Bounds = sideTab.Host.ClientRectangle; sideTab.Ctl.NotifyParentWindowPositionChanged(); }
            }
            catch (Exception ex) { Log.Error("side-panel", ex); }
        }

        int SideWidth()
        {
            return Math.Max(300, Math.Min(Math.Max(300, ClientSize.Width - 360), S.SidePanelWidth));
        }

        void RememberSideUrl(string url)
        {
            if (inPrivate || S.SidePanelUrl == url) return;
            S.SidePanelUrl = url;
            Store.Save("settings.json", S);
        }

        void BuildSidePanel()
        {
            sidePanel = new Panel { Dock = DockStyle.Right, Visible = false, Width = 380, BackColor = theme.ToolbarBg };
            var header = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34, WrapContents = false, Padding = new Padding(2), BackColor = theme.ToolbarBg };
            var sites = SideButton("サイト ▾", 80, "表示するサイトを選ぶ");
            sites.Click += (s, e) =>
            {
                var m = MenuStyle.New(theme);
                foreach (var site in SideSites) { string u = site[1]; Item(m, site[0], "", (s2, e2) => ShowSidePanel(u)); }
                if (cur != null && cur.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !cur.Url.StartsWith("https://mint.example/", StringComparison.OrdinalIgnoreCase))
                {
                    string now = cur.Url;
                    m.Items.Add(new ToolStripSeparator());
                    Item(m, "今のページをここに開く", "", (s2, e2) => ShowSidePanel(now));
                }
                m.Show(sites, new Point(0, sites.Height));
            };
            var open = SideButton("タブで開く", 90, "今の内容を新しいタブで開く");
            open.Click += (s, e) => { if (sideTab != null && !string.IsNullOrEmpty(sideTab.Url)) Fire(SelectTabAsync(AddTab(sideTab.Url, null, true))); };
            var hide = SideButton("しまう", 62, "隠すだけ(音は鳴り続けます)");
            hide.Click += (s, e) => HideSidePanel();
            var close = SideButton("閉じる", 62, "閉じてメモリを空ける");
            close.Click += (s, e) => CloseSidePanel();
            header.Controls.AddRange(new Control[] { sites, open, hide, close });

            // 左端をドラッグして幅を変える
            var grip = new Panel { Dock = DockStyle.Left, Width = 5, Cursor = Cursors.VSplit, BackColor = theme.Border };
            grip.MouseMove += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                int right = sidePanel.Right;
                S.SidePanelWidth = right - PointToClient(Cursor.Position).X;
                sidePanel.Width = SideWidth();
                LayoutViews();
            };
            grip.MouseUp += (s, e) => { if (!inPrivate) Store.Save("settings.json", S); };

            sidePanel.Controls.Add(header);
            sidePanel.Controls.Add(grip);
            ApplyTabLayout();
        }

        Button SideButton(string text, int width, string tip)
        {
            var b = new Button { Text = text, Width = width, Height = 28, FlatStyle = FlatStyle.Flat, ForeColor = theme.TextNormal, Font = AppFonts.UI(8.5f), Margin = new Padding(1), TabStop = false };
            b.FlatAppearance.BorderSize = 0;
            new ToolTip().SetToolTip(b, tip);
            return b;
        }

        void ApplySideTheme()
        {
            if (sidePanel == null) return;
            sidePanel.BackColor = theme.ToolbarBg;
            foreach (Control c in sidePanel.Controls)
            {
                if (c is FlowLayoutPanel) { c.BackColor = theme.ToolbarBg; foreach (Control b in c.Controls) b.ForeColor = theme.TextNormal; }
                else if (c.Width <= 5) c.BackColor = theme.Border;
            }
            if (sideTab != null) { sideTab.Host.BackColor = content.BackColor; ApplyColorScheme(sideTab); }
        }
    }
}
