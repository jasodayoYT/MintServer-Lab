using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace MintLite
{
    /// <summary>Windows や Chrome と同じ操作感にするための部分(最大化ボタン・ブックマークの管理など)</summary>
    partial class MainForm
    {
        // ---------------------------------------------------------- 最大化ボタン(Windows 11 のスナップ レイアウト)
        const int HTMAXBUTTON = 9;
        bool maxPressed, maxTracking;

        [StructLayout(LayoutKind.Sequential)] struct TRACKMOUSE { public int cbSize, dwFlags; public IntPtr hwnd; public int dwHoverTime; }
        [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref TRACKMOUSE t);

        static Point ScreenPoint(IntPtr lParam)
        {
            long v = lParam.ToInt64();
            return new Point(unchecked((short)v), unchecked((short)(v >> 16))); // 左側のモニターは負の座標になる
        }

        /// <summary>自前で描いた最大化ボタンの位置(画面座標)</summary>
        Rectangle MaxButtonScreen()
        {
            if (fsActive) return Rectangle.Empty;
            if (S.VerticalTabs) return vMax.Visible ? vMax.RectangleToScreen(vMax.ClientRectangle) : Rectangle.Empty;
            return bar.Visible ? bar.RectangleToScreen(bar.MaxButtonRect) : Rectangle.Empty;
        }

        void HoverMax(bool on)
        {
            bar.HoverMax(on && !S.VerticalTabs);
            vMax.SetHover(on && S.VerticalTabs);
            if (!on) maxPressed = false;
        }

        /// <summary>最大化ボタンを Windows に「最大化ボタン」と伝え、クリックは自分で処理する</summary>
        bool HandleMaxButton(ref Message m)
        {
            const int WM_NCHITTEST = 0x84, WM_NCMOUSEMOVE = 0xA0, WM_NCLBUTTONDOWN = 0xA1, WM_NCLBUTTONUP = 0xA2, WM_NCLBUTTONDBLCLK = 0xA3, WM_NCMOUSELEAVE = 0x2A2;
            if (m.Msg == WM_NCHITTEST)
            {
                if (!MaxButtonScreen().Contains(ScreenPoint(m.LParam))) return false;
                m.Result = (IntPtr)HTMAXBUTTON;
                return true;
            }
            bool onMax = m.WParam.ToInt64() == HTMAXBUTTON;
            if (m.Msg == WM_NCMOUSEMOVE)
            {
                HoverMax(onMax);
                if (onMax && !maxTracking)
                {
                    var tm = new TRACKMOUSE { cbSize = Marshal.SizeOf(typeof(TRACKMOUSE)), dwFlags = 0x12 /* LEAVE | NONCLIENT */, hwnd = Handle };
                    maxTracking = TrackMouseEvent(ref tm);
                }
                return false;
            }
            if (m.Msg == WM_NCMOUSELEAVE) { maxTracking = false; HoverMax(false); return false; }
            if (!onMax) return false;
            if (m.Msg == WM_NCLBUTTONDOWN || m.Msg == WM_NCLBUTTONDBLCLK) { maxPressed = true; m.Result = IntPtr.Zero; return true; }
            if (m.Msg == WM_NCLBUTTONUP)
            {
                if (maxPressed) { HoverMax(false); WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; }
                m.Result = IntPtr.Zero;
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------- タブの移動(Ctrl+Shift+PageUp / PageDown)
        void MoveCurrentTab(int d)
        {
            int i = cur == null ? -1 : tabs.IndexOf(cur), j = i + d;
            if (i < 0 || j < 0 || j >= tabs.Count || tabs[j].Pinned != cur.Pinned) return;
            tabs.RemoveAt(i); tabs.Insert(j, cur);
            RefreshBar();
        }

        // ---------------------------------------------------------- ブックマーク マネージャー
        const string BookmarksUrl = "https://mint.example/bookmarks.html";
        const int MaxBookmarks = 5000;

        void BookmarksChanged(CoreWebView2 web)
        {
            SaveBookmarks();
            SendBookmarks(web);
        }

        void SaveBookmarks()
        {
            if (!inPrivate) Store.Save("bookmarks.json", BM);
            bmBar.Invalidate();
            UpdateAddr(false);
            Emit("bookmarks.onChanged", new { count = BM.Count });
        }

        void SendBookmarks(CoreWebView2 web) { Post(web, new { cmd = "bookmarksData", items = BM }); }

        static bool IsBookmarkUrl(string u)
        {
            Uri x;
            return Uri.TryCreate(u, UriKind.Absolute, out x) && (x.Scheme == "http" || x.Scheme == "https") && x.Host != "mint.example";
        }

        bool HandleBookmarkMessage(CoreWebView2 web, string cmd, Dictionary<string, object> msg)
        {
            Func<string, string> s = k => msg.ContainsKey(k) ? Convert.ToString(msg[k]) : "";
            // 一覧が古くても別の項目を消さないように、番号ではなく URL で指定する
            int i = BM.FindIndex(b => b.Url == s("url"));
            switch (cmd)
            {
                case "getBookmarks": SendBookmarks(web); return true;
                case "editBookmark":
                    if (i >= 0)
                    {
                        string nu = s("newUrl").Trim();
                        if (!IsBookmarkUrl(nu)) { ToastTo(web, "http:// か https:// のURLにしてください"); return true; }
                        BM[i].Title = s("title"); BM[i].Url = nu;
                        BookmarksChanged(web);
                    }
                    return true;
                case "deleteBookmark": if (i >= 0) { BM.RemoveAt(i); BookmarksChanged(web); } return true;
                case "moveBookmark":
                    int j = i + (s("dir") == "up" ? -1 : 1);
                    if (i >= 0 && j >= 0 && j < BM.Count) { var b = BM[i]; BM.RemoveAt(i); BM.Insert(j, b); BookmarksChanged(web); }
                    return true;
                case "importBookmarks": ImportBookmarks(web); return true;
                case "exportBookmarks": ExportBookmarks(web); return true;
            }
            return false;
        }

        /// <summary>Chrome などが書き出す HTML 形式を読み込む(重複と http(s) 以外は飛ばす)</summary>
        public static List<Bookmark> ParseBookmarkHtml(string html)
        {
            var list = new List<Bookmark>();
            foreach (Match m in Regex.Matches(html, "<A\\s[^>]*?HREF=\"([^\"]*)\"[^>]*>([^<]*)</A>", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(5)))
            {
                string url = WebUtility.HtmlDecode(m.Groups[1].Value), title = WebUtility.HtmlDecode(m.Groups[2].Value);
                if (IsBookmarkUrl(url)) list.Add(new Bookmark { Title = title, Url = url });
            }
            return list;
        }

        void ImportBookmarks(CoreWebView2 web)
        {
            using (var d = new OpenFileDialog { Title = "ブックマークの HTML ファイル", Filter = "HTML|*.html;*.htm" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    if (new FileInfo(d.FileName).Length > 20 * 1024 * 1024) { ToastTo(web, "ファイルが大きすぎます"); return; }
                    var have = new HashSet<string>(BM.Select(b => b.Url));
                    int n = 0;
                    foreach (var b in ParseBookmarkHtml(File.ReadAllText(d.FileName, Encoding.UTF8)))
                        if (BM.Count < MaxBookmarks && have.Add(b.Url)) { BM.Add(b); n++; }
                    BookmarksChanged(web);
                    ToastTo(web, n + " 件を読み込みました");
                }
                catch (Exception ex) { Log.Error("bookmark-import", ex); ToastTo(web, "読み込めませんでした"); }
            }
        }

        void ExportBookmarks(CoreWebView2 web)
        {
            using (var d = new SaveFileDialog { FileName = "bookmarks.html", Filter = "HTML|*.html" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var sb = new StringBuilder("<!DOCTYPE NETSCAPE-Bookmark-file-1>\r\n<META HTTP-EQUIV=\"Content-Type\" CONTENT=\"text/html; charset=UTF-8\">\r\n<TITLE>Bookmarks</TITLE>\r\n<H1>Bookmarks</H1>\r\n<DL><p>\r\n");
                    foreach (var b in BM) sb.Append("    <DT><A HREF=\"").Append(WebUtility.HtmlEncode(b.Url)).Append("\">").Append(WebUtility.HtmlEncode(b.Title ?? b.Url)).Append("</A>\r\n");
                    sb.Append("</DL><p>\r\n");
                    File.WriteAllText(d.FileName, sb.ToString(), new UTF8Encoding(false));
                    ToastTo(web, "書き出しました");
                }
                catch (Exception ex) { Log.Error("bookmark-export", ex); ToastTo(web, "書き出せませんでした"); }
            }
        }
    }
}
