using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace MintLite
{
    // 2.9.0 で追加: 画面分割 / タブグループの折りたたみ / 縦型タブを畳む / ワークスペース / QRコード / プラグインのボタンと設定画面
    partial class MainForm
    {
        // ---------------------------------------------------------- 画面分割(左右に2つのタブ)
        Tab splitLeft, splitRight;
        double splitRatio = 0.5;
        bool splitDragging;
        const int SplitGap = 6;

        bool Splitting { get { return splitLeft != null && splitRight != null && (cur == splitLeft || cur == splitRight) && !fsActive; } }

        /// <summary>画面に出ているタブか(分割中は2つ)。出ているタブは停止・スリープしない。</summary>
        bool IsShown(Tab t) { return t != null && (t == cur || (Splitting && (t == splitLeft || t == splitRight))); }

        void InitViews()
        {
            bar.UnfoldGroup += i => { if (i >= 0 && i < tabs.Count) { foldedGroups.Remove(tabs[i].Group); RefreshBar(); } };
            bar.ToggleNarrow += ToggleNarrowTabs;
            content.Resize += (s, e) => { if (Splitting) LayoutViews(); };
            content.MouseDown += (s, e) => { if (Splitting && e.Button == MouseButtons.Left) splitDragging = true; };
            content.MouseUp += (s, e) => splitDragging = false;
            content.MouseMove += (s, e) =>
            {
                content.Cursor = Splitting ? Cursors.VSplit : Cursors.Default;
                if (!splitDragging || !Splitting) return;
                splitRatio = Math.Max(0.2, Math.Min(0.8, (double)e.X / Math.Max(1, content.Width)));
                LayoutViews();
            };
        }

        /// <summary>どのタブを画面に出すか、どこに置くかを決める</summary>
        void LayoutViews()
        {
            if (closing) return;
            bool split = Splitting;
            content.BackColor = split ? theme.Border : theme.IsDark ? Color.FromArgb(32, 33, 36) : Color.White;
            int left = (int)((content.Width - SplitGap) * splitRatio);
            foreach (var t in tabs)
            {
                bool shown = IsShown(t);
                if (split && shown)
                {
                    t.Host.Dock = DockStyle.None;
                    if (t == splitLeft) t.Host.SetBounds(0, 0, Math.Max(1, left), content.Height);
                    else t.Host.SetBounds(left + SplitGap, 0, Math.Max(1, content.Width - left - SplitGap), content.Height);
                }
                else if (t.Host.Dock != DockStyle.Fill) t.Host.Dock = DockStyle.Fill;
                t.Host.Visible = shown;
                if (t.Ctl == null) { if (split && shown && t != cur && !t.Creating) Fire(EnsurePartnerAsync(t)); continue; }
                try
                {
                    if (!shown || (split && t != cur && WindowState == FormWindowState.Minimized)) { if (t.Ctl.IsVisible) { t.Ctl.IsVisible = false; t.Last = DateTime.Now; } }
                    else
                    {
                        if (split && WindowState != FormWindowState.Minimized) ShowTab(t);
                        t.Ctl.NotifyParentWindowPositionChanged();
                    }
                }
                catch (Exception ex) { Log.Error("layout-view", ex); }
            }
        }

        async Task EnsurePartnerAsync(Tab t)
        {
            await EnsureAsync(t);
            if (!t.Closed && t.Ctl != null && IsShown(t) && WindowState != FormWindowState.Minimized) ShowTab(t);
        }

        /// <summary>分割中にもう片方の画面をクリックしたら、そちらを操作中のタブにする</summary>
        void OnViewFocused(Tab t)
        {
            if (!Splitting || t == cur || (t != splitLeft && t != splitRight)) return;
            BeginInvoke((Action)(() => { if (!t.Closed && Splitting && t != cur && IsShown(t)) Fire(SelectTabAsync(t)); }));
        }

        void SplitWith(Tab right)
        {
            if (cur == null || right == null || right == cur) return;
            splitLeft = cur; splitRight = right;
            LayoutViews();
            RefreshBar();
        }

        void EndSplit()
        {
            splitLeft = splitRight = null;
            LayoutViews();
            RefreshBar();
        }

        /// <summary>閉じるタブが分割中なら分割を終え、残る方を返す</summary>
        Tab EndSplitFor(Tab t)
        {
            if (t != splitLeft && t != splitRight) return null;
            var other = t == splitLeft ? splitRight : splitLeft;
            splitLeft = splitRight = null;
            return other != null && !other.Closed ? other : null;
        }

        void AddViewMenu(ContextMenuStrip m, Tab t)
        {
            if (splitLeft != null && (t == splitLeft || t == splitRight)) Item(m, "画面分割を解除", "", (s, e) => EndSplit());
            else if (t != cur) Item(m, "このタブを右側に並べる", "", (s, e) => SplitWith(t));
            else Item(m, "画面を分割(右側に新しいタブ)", "", (s, e) => { var nt = AddTab(GetNewTabUrl(), null, true); splitLeft = cur; splitRight = nt; LayoutViews(); RefreshBar(); });
            Item(m, "縦型タブ", "", (s, e) => ToggleVerticalTabs(), S.VerticalTabs);
            if (S.VerticalTabs) Item(m, "縦型タブを細く畳む", "", (s, e) => ToggleNarrowTabs(), S.VerticalNarrow);
        }

        void ToggleVerticalTabs()
        {
            S.VerticalTabs = !S.VerticalTabs;
            if (!inPrivate) Store.Save("settings.json", S);
            ApplyTabLayout(); ApplyTheme(); RefreshBar(); LayoutViews();
        }

        void ToggleNarrowTabs()
        {
            S.VerticalNarrow = !S.VerticalNarrow;
            if (!inPrivate) Store.Save("settings.json", S);
            ApplyTabLayout(); RefreshBar(); LayoutViews();
        }

        // ---------------------------------------------------------- タブグループの折りたたみ
        readonly HashSet<string> foldedGroups = new HashSet<string>();

        void FoldGroup(string name)
        {
            if (cur != null && cur.Group == name)
            {
                // 表示中のタブが含まれる時は、外のタブ(無ければ新しいタブ)に移ってから畳む
                var other = tabs.FirstOrDefault(x => x.Group != name && !foldedGroups.Contains(x.Group));
                if (other == null) { other = AddTab(GetNewTabUrl(), null, false); }
                Fire(SelectTabAsync(other));
            }
            foldedGroups.Add(name);
            RefreshBar();
        }

        /// <summary>タブごとの表示: null = 通常、"" = 隠す、文字列 = まとめ札</summary>
        List<string> FoldedLabels()
        {
            if (cur != null && !string.IsNullOrEmpty(cur.Group)) foldedGroups.Remove(cur.Group); // 選ばれたら開く
            var result = new List<string>(tabs.Count);
            var seen = new HashSet<string>();
            foreach (var t in tabs)
            {
                if (string.IsNullOrEmpty(t.Group) || !foldedGroups.Contains(t.Group)) result.Add(null);
                else if (seen.Add(t.Group))
                {
                    string g = t.Group.Length > 8 ? t.Group.Substring(0, 8) + "…" : t.Group;
                    result.Add(g + " (" + tabs.Count(x => x.Group == t.Group) + ")");
                }
                else result.Add("");
            }
            return result;
        }

        // ---------------------------------------------------------- ワークスペース(タブ一式の保存と切り替え)
        List<Workspace> workspaces;
        List<Workspace> Workspaces { get { return workspaces ?? (workspaces = Store.Load<List<Workspace>>("workspaces.json")); } }
        bool switchingWorkspace;

        List<SessionTab> SessionTabs()
        {
            return tabs.Where(t => !string.IsNullOrEmpty(t.Url) && !t.Url.StartsWith("about:"))
                       .Select(t => new SessionTab { Url = t.Url, Title = t.Title, Pinned = t.Pinned, Group = t.Group, GroupColor = t.GroupColor, Folded = foldedGroups.Contains(t.Group ?? "") }).ToList();
        }

        Tab RestoreTab(SessionTab st)
        {
            var t = AddTab(st.Url, st.Title, false);
            t.Pinned = st.Pinned; t.Group = st.Group ?? ""; t.GroupColor = st.GroupColor;
            if (st.Folded && t.Group.Length > 0) foldedGroups.Add(t.Group);
            return t;
        }

        void SaveCurrentWorkspace()
        {
            if (inPrivate || string.IsNullOrEmpty(S.Workspace)) return;
            var w = Workspaces.FirstOrDefault(x => x.Name == S.Workspace);
            if (w == null) Workspaces.Add(w = new Workspace { Name = S.Workspace });
            w.Tabs = SessionTabs();
            Store.Save("workspaces.json", Workspaces);
        }

        void NewWorkspace()
        {
            string name = Prompt("ワークスペース名(今のタブを保存します)", "ワークスペース " + (Workspaces.Count + 1));
            if (string.IsNullOrEmpty(name)) return;
            if (Workspaces.Any(x => x.Name == name)) { ShowToast("同じ名前があります"); return; }
            SaveCurrentWorkspace();
            S.Workspace = name;
            SaveCurrentWorkspace();
            Store.Save("settings.json", S);
            ShowToast("「" + name + "」を保存しました");
        }

        async Task SwitchWorkspaceAsync(string name)
        {
            var target = Workspaces.FirstOrDefault(x => x.Name == name);
            if (target == null || name == S.Workspace || switchingWorkspace) return;
            switchingWorkspace = true;
            try
            {
                if (string.IsNullOrEmpty(S.Workspace))
                {
                    // まだ保存していないタブは、なくならないように別の名前で残す
                    string keep = "保存前のタブ";
                    for (int n = 2; Workspaces.Any(x => x.Name == keep); n++) keep = "保存前のタブ " + n;
                    S.Workspace = keep;
                }
                SaveCurrentWorkspace();
                var old = tabs.ToList();
                splitLeft = splitRight = null;
                foldedGroups.Clear();
                var fresh = target.Tabs.ToList().Select(RestoreTab).ToList();
                if (fresh.Count == 0) fresh.Add(AddTab(GetNewTabUrl(), null, false));
                S.Workspace = name;
                await SelectTabAsync(fresh[0]);
                foreach (var t in old) CloseTab(t);
                Store.Save("settings.json", S);
                ShowToast("「" + name + "」に切り替えました");
            }
            finally { switchingWorkspace = false; }
        }

        ToolStripMenuItem WorkspaceMenu()
        {
            var m = new ToolStripMenuItem("ワークスペース");
            foreach (var w in Workspaces.ToList())
            {
                string name = w.Name;
                int count = name == S.Workspace ? tabs.Count : w.Tabs.Count;
                m.DropDownItems.Add(new ToolStripMenuItem(name + " (" + count + ")", null, (s, e) => Fire(SwitchWorkspaceAsync(name))) { Checked = name == S.Workspace });
            }
            if (Workspaces.Count > 0) m.DropDownItems.Add(new ToolStripSeparator());
            m.DropDownItems.Add("今のタブを新しいワークスペースに保存", null, (s, e) => NewWorkspace());
            if (!string.IsNullOrEmpty(S.Workspace))
                m.DropDownItems.Add("「" + S.Workspace + "」を削除(タブは開いたまま)", null, (s, e) =>
                {
                    Workspaces.RemoveAll(x => x.Name == S.Workspace);
                    S.Workspace = "";
                    Store.Save("workspaces.json", Workspaces);
                    Store.Save("settings.json", S);
                });
            return m;
        }

        // ---------------------------------------------------------- プラグインのツールバーボタンと設定画面
        readonly List<IconButton> pluginButtons = new List<IconButton>();
        const int MaxPluginButtons = 4;

        static string Short(string s, int max) { s = s ?? ""; return s.Length <= max ? s : s.Substring(0, max); }

        void RebuildPluginButtons()
        {
            foreach (var b in pluginButtons) { toolbar.Controls.Remove(b); b.Dispose(); }
            pluginButtons.Clear();
            if (!inPrivate)
                foreach (var p in Plugins.List.Where(x => Active(x) && x.Manifest.action != null).Take(MaxPluginButtons))
                {
                    var plugin = p;
                    string icon = string.IsNullOrEmpty(p.Manifest.action.icon) ? Short(p.Manifest.name, 1) : Short(p.Manifest.action.icon, 2);
                    var b = new IconButton(icon, 10.5f) { Name = p.Manifest.id, ForeColor = theme == null ? Color.Black : theme.TextNormal };
                    string title = string.IsNullOrEmpty(p.Manifest.action.title) ? p.Manifest.name : p.Manifest.action.title;
                    tips.SetToolTip(b, Short(title, 80));
                    b.Click += (s, e) => Fire(PluginActionAsync(plugin));
                    pluginButtons.Add(b);
                    toolbar.Controls.Add(b);
                }
            LayoutBar();
        }

        readonly ToolTip tips = new ToolTip();

        /// <summary>ボタンが押された: 受け取るプラグインへ知らせる。受け取り手がなければ設定画面を開く。</summary>
        async Task PluginActionAsync(LoadedPlugin p)
        {
            Func<List<PluginContext>> listeners = () => AllContexts().Where(c => c.Plugin == p && c.Events.Contains("action.onClicked") && (c.Host == bgWorlds || c.Host.Tab == cur)).ToList();
            var found = listeners();
            if (found.Count == 0 && !string.IsNullOrEmpty(p.BackgroundJs))
            {
                await EnsureBackgroundAsync();
                for (int i = 0; i < 40 && listeners().Count == 0; i++) await Task.Delay(50);
                found = listeners();
            }
            foreach (var c in found) Send(c, "action.onClicked", new { tab = cur == null ? null : TabInfo(cur, p) });
            if (found.Count > 0) return;
            if (!OpenPluginPage(p)) ShowToast("このページでは使えません");
        }

        bool OpenPluginPage(LoadedPlugin p)
        {
            string url = p == null || inPrivate || !Active(p) ? null : Plugins.PageUrl(p);
            if (url == null) return false;
            OpenOrFocusPage(url, p.Manifest.name + " の設定");
            return true;
        }

        /// <summary>設定画面を持つプラグインのフォルダを、そのプラグイン専用のホスト名で読めるようにする</summary>
        void MapPluginPages(CoreWebView2 web)
        {
            if (web == null || inPrivate) return;
            foreach (var p in Plugins.List.Where(x => Active(x) && Plugins.PageUrl(x) != null))
            {
                try { web.SetVirtualHostNameToFolderMapping(p.Manifest.id + Plugins.PageSuffix, p.Dir, CoreWebView2HostResourceAccessKind.DenyCors); }
                catch (Exception ex) { Log.Error("plugin-page", ex); }
            }
        }

        object ActionApi(LoadedPlugin p, string api, object[] a)
        {
            if (api == "action.openSettingsPage") return OpenPluginPage(p);
            var b = pluginButtons.FirstOrDefault(x => x.Name == p.Manifest.id);
            if (b == null) throw new PluginError("NO_ACTION", "manifest.json に action がありません");
            string text = Convert.ToString(Arg(a, 0)) ?? "";
            if (api == "action.setBadge")
            {
                b.Badge = Short(text, 4);
                if (b.Badge.Length > 0 && b.Painter == null)
                {
                    string icon = b.Text;
                    b.Painter = (g, r, c) => TextRenderer.DrawText(g, icon, b.Font, r, c, Gfx.Center);
                }
                LayoutBar(); b.Invalidate();
            }
            else tips.SetToolTip(b, Short(text, 80));
            return true;
        }

        // ---------------------------------------------------------- メモリ
        /// <summary>裏に回って止める前に、使い終わった JavaScript のメモリを回収する(ページの状態は変わらない)</summary>
        async Task CollectGarbageAsync(CoreWebView2 web)
        {
            try { await Cdp(web, "HeapProfiler.collectGarbage", null); }
            catch (Exception ex) { Log.Error("gc", ex); }
        }
    }
}
