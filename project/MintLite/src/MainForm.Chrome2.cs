using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace MintLite
{
    // 2.8.0 で追加した機能: ホームボタン / タブグループ / タブのプレビュー / リーディング リスト /
    // ページ全体のスクリーンショット / 計算 / 貼り付けて移動 / サイトごとのズーム / ページの保存 / ファイルを開く / 新しいタブの背景
    partial class MainForm
    {
        // ---------------------------------------------------------- 画面下のお知らせ(下からすべり込む)

        Label toast;
        Timer toastTimer;

        void ShowToast(string text, int ms = 2000)
        {
            if (closing) return;
            if (toast == null)
            {
                toast = new Label { AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Visible = false, UseMnemonic = false, AutoEllipsis = true };
                Controls.Add(toast);
                toastTimer = new Timer();
                toastTimer.Tick += (s, e) =>
                {
                    toastTimer.Stop();
                    int from = toast.Top;
                    Anim.Run(toast, 160, k => toast.Top = from + (int)((ClientSize.Height - from) * k), () => toast.Visible = false);
                };
            }
            toast.Font = AppFonts.UI(10f);
            toast.BackColor = theme.IsDark ? Color.FromArgb(230, 244, 240) : Color.FromArgb(34, 48, 46);
            toast.ForeColor = theme.IsDark ? Color.FromArgb(20, 30, 28) : Color.White;
            toast.Text = text;
            int w = Math.Min(Math.Max(160, TextRenderer.MeasureText(text, toast.Font).Width + 40), Math.Max(160, ClientSize.Width - 40));
            toast.Size = new Size(w, 38);
            using (var p = Gfx.Round(new Rectangle(0, 0, w, 38), 19)) toast.Region = new Region(p);
            int top = ClientSize.Height - 62, left = (ClientSize.Width - w) / 2;
            bool shown = toast.Visible;
            toast.Location = new Point(left, shown ? top : ClientSize.Height);
            toast.Visible = true; toast.BringToFront();
            if (!shown) Anim.Run(toast, 220, k => toast.Top = ClientSize.Height + (int)((top - ClientSize.Height) * k));
            else Anim.Cancel(toast);
            toastTimer.Stop(); toastTimer.Interval = ms; toastTimer.Start();
        }

        /// <summary>1行の入力画面。取り消したら null。</summary>
        string Prompt(string title, string value)
        {
            using (var f = new Form { Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(340, 104), Font = AppFonts.UI(9.5f) })
            {
                var box = new TextBox { Text = value, MaxLength = 30, Left = 14, Top = 18, Width = 312 };
                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Left = 160, Top = 60, Width = 78, Height = 30 };
                var no = new Button { Text = "キャンセル", DialogResult = DialogResult.Cancel, Left = 246, Top = 60, Width = 80, Height = 30 };
                f.Controls.AddRange(new Control[] { box, ok, no });
                f.AcceptButton = ok; f.CancelButton = no;
                return f.ShowDialog(this) == DialogResult.OK ? box.Text.Trim() : null;
            }
        }

        // ---------------------------------------------------------- ブックマークバーの出し入れ

        void SetBookmarkBar(bool show)
        {
            show = show && !fsActive;
            toolbar.Invalidate();
            const int full = 38;
            if (show)
            {
                // 消える途中で押し直された時は、今の高さから戻す
                int from = bmBar.Visible ? bmBar.Height : Anim.Enabled ? 1 : full;
                bmBar.Height = from; bmBar.Visible = true;
                Anim.Run(bmBar, 150, k => bmBar.Height = Math.Max(1, from + (int)((full - from) * k)));
            }
            else if (bmBar.Visible)
            {
                int from = bmBar.Height;
                Anim.Run(bmBar, 120, k => bmBar.Height = Math.Max(1, (int)(from * (1 - k))), () => { bmBar.Visible = false; bmBar.Height = full; });
            }
        }

        // ---------------------------------------------------------- アドレスバーの候補の描画

        void DrawSuggestItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= suggest.Items.Count) return;
            var g = e.Graphics;
            using (var bg = new SolidBrush(theme.MenuBg)) g.FillRectangle(bg, e.Bounds);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if ((e.State & DrawItemState.Selected) != 0)
                using (var p = Gfx.Round(new Rectangle(e.Bounds.X + 6, e.Bounds.Y + 2, e.Bounds.Width - 12, e.Bounds.Height - 4), 9))
                using (var b = new SolidBrush(theme.HoverBg)) g.FillPath(b, p);
            TextRenderer.DrawText(g, Convert.ToString(suggest.Items[e.Index]), suggest.Font, new Rectangle(e.Bounds.X + 18, e.Bounds.Y, e.Bounds.Width - 30, e.Bounds.Height), theme.TextActive, Gfx.LeftEllipsis);
        }

        // ---------------------------------------------------------- ホームボタン

        readonly IconButton homeBtn = new IconButton("⌂", 11f, "\uE80F");

        void GoHome() { Go(Settings.IsValidPageUrl(S.Home) ? S.Home : GetNewTabUrl()); }

        // ---------------------------------------------------------- タブグループ

        static readonly string[] GroupColorNames = { "ミント", "ブルー", "レッド", "イエロー", "パープル", "グレー" };
        static readonly Color[] GroupColors = { Color.FromArgb(18, 165, 123), Color.FromArgb(26, 115, 232), Color.FromArgb(217, 70, 56), Color.FromArgb(232, 160, 0), Color.FromArgb(147, 52, 230), Color.FromArgb(120, 130, 134) };

        void SetGroup(Tab t, string name, int color)
        {
            t.Group = name ?? ""; t.GroupColor = color;
            if (t.Group.Length > 0 && !t.Pinned)
            {
                // 同じグループのタブは隣に並べる
                var last = tabs.LastOrDefault(x => x != t && x.Group == t.Group && !x.Pinned);
                if (last != null) { tabs.Remove(t); tabs.Insert(tabs.IndexOf(last) + 1, t); }
            }
            RefreshBar();
        }

        void AddGroupMenu(ContextMenuStrip m, Tab t)
        {
            var g = new ToolStripMenuItem("タブグループ");
            var names = tabs.Where(x => !string.IsNullOrEmpty(x.Group)).GroupBy(x => x.Group).Select(x => new { x.Key, x.First().GroupColor }).ToList();
            foreach (var n in names)
            {
                var nn = n;
                g.DropDownItems.Add(new ToolStripMenuItem("「" + n.Key + "」に追加", null, (s, e) => SetGroup(t, nn.Key, nn.GroupColor)) { Checked = t.Group == n.Key });
            }
            var add = new ToolStripMenuItem("新しいグループ");
            for (int i = 0; i < GroupColors.Length; i++)
            {
                int ci = i;
                add.DropDownItems.Add(GroupColorNames[i], null, (s, e) =>
                {
                    string name = Prompt("グループ名", "グループ " + (names.Count + 1));
                    if (!string.IsNullOrEmpty(name)) SetGroup(t, name, GroupColors[ci].ToArgb());
                });
            }
            g.DropDownItems.Add(add);
            if (!string.IsNullOrEmpty(t.Group))
            {
                string cur0 = t.Group;
                g.DropDownItems.Add(new ToolStripSeparator());
                g.DropDownItems.Add("グループ名を変更", null, (s, e) =>
                {
                    string name = Prompt("グループ名", cur0);
                    if (string.IsNullOrEmpty(name)) return;
                    foreach (var x in tabs.Where(x => x.Group == cur0)) x.Group = name;
                    RefreshBar();
                });
                g.DropDownItems.Add("このタブを外す", null, (s, e) => SetGroup(t, "", 0));
                if (foldedGroups.Contains(cur0)) g.DropDownItems.Add("グループを開く", null, (s, e) => { foldedGroups.Remove(cur0); RefreshBar(); });
                else g.DropDownItems.Add("グループを折りたたむ", null, (s, e) => FoldGroup(cur0));
                g.DropDownItems.Add("グループのタブをすべて閉じる", null, (s, e) => { foreach (var x in tabs.Where(x => x.Group == cur0).ToList()) CloseTab(x); });
            }
            m.Items.Add(g);
        }

        // ---------------------------------------------------------- タブにマウスを乗せた時のプレビュー

        Panel card;
        Label cardTitle, cardSub;
        Timer cardTimer;
        int cardTab = -1;

        void OnTabHover(int index)
        {
            int id = index >= 0 && index < tabs.Count ? tabs[index].Id : -1;
            if (id == cardTab) return;
            cardTab = id;
            if (cardTimer == null)
            {
                cardTimer = new Timer { Interval = 550 };
                cardTimer.Tick += (s, e) => { cardTimer.Stop(); ShowCard(); };
            }
            cardTimer.Stop();
            if (card != null) card.Visible = false;
            if (id >= 0) cardTimer.Start();
        }

        void ShowCard()
        {
            var t = tabs.FirstOrDefault(x => x.Id == cardTab);
            if (t == null || closing) return;
            if (card == null)
            {
                card = new Panel { Size = new Size(280, 74), Visible = false };
                cardTitle = new Label { Left = 12, Top = 8, Width = 256, Height = 36, UseMnemonic = false, AutoEllipsis = true };
                cardSub = new Label { Left = 12, Top = 48, Width = 256, Height = 18, UseMnemonic = false, AutoEllipsis = true };
                card.Controls.Add(cardTitle); card.Controls.Add(cardSub);
                Controls.Add(card);
            }
            card.BackColor = theme.MenuBg;
            cardTitle.Font = AppFonts.UI(9.5f); cardTitle.ForeColor = theme.TextActive;
            cardSub.Font = AppFonts.UI(8.5f); cardSub.ForeColor = theme.TextSub;
            cardTitle.Text = t.Title;
            string host = Blocker.ExtractHost(t.Url);
            string state = t == cur ? "" : t.Ctl == null ? "スリープ中" : t.Suspended ? "一時停止中" : "";
            cardSub.Text = string.Join(" · ", new[] { host == "mint.example" ? "Tsubame" : host, state, t.Group }.Where(x => !string.IsNullOrEmpty(x)));
            using (var p = Gfx.Round(new Rectangle(0, 0, card.Width, card.Height), 12)) card.Region = new Region(p);
            var r = bar.RectOf(tabs.IndexOf(t));
            var pt = PointToClient(bar.PointToScreen(bar.Vertical ? new Point(r.Right + 6, r.Top) : new Point(r.Left, r.Bottom + 4)));
            int left = Math.Max(4, Math.Min(pt.X, ClientSize.Width - card.Width - 4));
            card.Location = new Point(left, pt.Y - 8);
            card.Visible = true; card.BringToFront();
            Anim.Run(card, 140, k => card.Top = pt.Y - 8 + (int)(8 * k));
        }

        // ---------------------------------------------------------- リーディング リスト(あとで読む)

        List<Bookmark> readLater;
        List<Bookmark> ReadLater { get { return readLater ?? (readLater = Store.Load<List<Bookmark>>("readlater.json")); } }
        void SaveReadLater() { if (!inPrivate) Store.Save("readlater.json", ReadLater); }

        void AddReadLater(Tab t)
        {
            if (t == null || !IsBookmarkUrl(t.Url)) { ShowToast("このページは追加できません"); return; }
            ReadLater.RemoveAll(x => x.Url == t.Url);
            ReadLater.Insert(0, new Bookmark { Title = t.Title, Url = t.Url });
            if (ReadLater.Count > 200) ReadLater.RemoveRange(200, ReadLater.Count - 200);
            SaveReadLater();
            ShowToast("リーディング リストに追加しました");
        }

        ToolStripMenuItem ReadLaterMenu()
        {
            var m = new ToolStripMenuItem("リーディング リスト");
            m.DropDownItems.Add("このページを追加", null, (s, e) => AddReadLater(cur));
            m.DropDownItems.Add(new ToolStripSeparator());
            if (ReadLater.Count == 0) m.DropDownItems.Add(new ToolStripMenuItem("(まだありません)") { Enabled = false });
            foreach (var b in ReadLater.Take(30).ToList())
            {
                var bb = b;
                string title = string.IsNullOrEmpty(bb.Title) ? bb.Url : bb.Title;
                if (title.Length > 50) title = title.Substring(0, 50) + "…";
                m.DropDownItems.Add(new ToolStripMenuItem(title, null, (s, e) => { ReadLater.Remove(bb); SaveReadLater(); Go(bb.Url); }));
            }
            if (ReadLater.Count > 0)
            {
                m.DropDownItems.Add(new ToolStripSeparator());
                m.DropDownItems.Add("すべて消す", null, (s, e) => { ReadLater.Clear(); SaveReadLater(); });
            }
            return m;
        }

        // ---------------------------------------------------------- ページ全体のスクリーンショット / ページの保存 / ファイルを開く

        async Task FullScreenshotAsync()
        {
            if (cur == null || cur.Web == null) return;
            var web = cur.Web;
            using (var d = new SaveFileDialog { Filter = "PNG (*.png)|*.png", FileName = SafeName(cur.Title) + "-全体.png" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var metrics = (Dictionary<string, object>)Store.J.DeserializeObject(await Cdp(web, "Page.getLayoutMetrics", null));
                    var size = (Dictionary<string, object>)metrics[metrics.ContainsKey("cssContentSize") ? "cssContentSize" : "contentSize"];
                    double w = Math.Min(8000, Convert.ToDouble(size["width"])), h = Math.Min(16000, Convert.ToDouble(size["height"]));
                    int limit = Store.J.MaxJsonLength;
                    var res = await Cdp(web, "Page.captureScreenshot", new { format = "png", captureBeyondViewport = true, clip = new { x = 0, y = 0, width = w, height = h, scale = 1 } });
                    var data = (Dictionary<string, object>)new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(res);
                    File.WriteAllBytes(d.FileName, Convert.FromBase64String(Convert.ToString(data["data"])));
                    ShowToast(Convert.ToDouble(size["height"]) > 16000 ? "保存しました(長いので途中まで)" : "保存しました");
                }
                catch (Exception ex) { MessageBox.Show(this, "保存に失敗しました: " + ex.Message, "Tsubame"); }
            }
        }

        async Task SavePageAsync()
        {
            if (cur == null || cur.Web == null) return;
            var web = cur.Web;
            using (var d = new SaveFileDialog { Filter = "ウェブ アーカイブ (*.mhtml)|*.mhtml", FileName = SafeName(cur.Title) + ".mhtml" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var res = await Cdp(web, "Page.captureSnapshot", new { format = "mhtml" });
                    var data = (Dictionary<string, object>)new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(res);
                    File.WriteAllText(d.FileName, Convert.ToString(data["data"]), new UTF8Encoding(false));
                    ShowToast("ページを保存しました");
                }
                catch (Exception ex) { MessageBox.Show(this, "保存に失敗しました: " + ex.Message, "Tsubame"); }
            }
        }

        void OpenFile()
        {
            using (var d = new OpenFileDialog { Filter = "ウェブで開けるファイル|*.html;*.htm;*.mhtml;*.pdf;*.txt;*.png;*.jpg;*.jpeg;*.gif;*.webp;*.svg;*.mp4;*.webm;*.mp3|すべてのファイル|*.*" })
                if (d.ShowDialog(this) == DialogResult.OK) Go(new Uri(d.FileName).AbsoluteUri);
        }

        // ---------------------------------------------------------- アドレスバーの計算と右クリック

        /// <summary>四則演算・%(あまり)・^・かっこ。式でなければ false。</summary>
        internal static bool TryCalculate(string s, out string result)
        {
            result = null;
            if (string.IsNullOrEmpty(s) || s.Length > 100) return false;
            string x = s.Replace("×", "*").Replace("÷", "/").Replace(" ", "").TrimEnd('=');
            if (!Regex.IsMatch(x, @"^[0-9.+\-*/%^()]+$") || !Regex.IsMatch(x, @"[0-9)][+\-*/%^]")) return false;
            if (Regex.IsMatch(x, @"^\d{2,4}([-/])\d{1,2}\1\d{1,4}$")) return false; // 日付や電話番号は計算しない
            int pos = 0;
            try
            {
                double v = Sum(x, ref pos, 0);
                if (pos != x.Length || double.IsNaN(v) || double.IsInfinity(v)) return false;
                result = v.ToString("0.##########", CultureInfo.InvariantCulture);
                return true;
            }
            catch (FormatException) { return false; }
        }

        static double Sum(string s, ref int p, int depth)
        {
            double v = Product(s, ref p, depth);
            while (p < s.Length && (s[p] == '+' || s[p] == '-')) { char op = s[p++]; double r = Product(s, ref p, depth); v = op == '+' ? v + r : v - r; }
            return v;
        }

        static double Product(string s, ref int p, int depth)
        {
            double v = Power(s, ref p, depth);
            while (p < s.Length && (s[p] == '*' || s[p] == '/' || s[p] == '%'))
            {
                char op = s[p++]; double r = Power(s, ref p, depth);
                v = op == '*' ? v * r : op == '/' ? v / r : v % r;
            }
            return v;
        }

        static double Power(string s, ref int p, int depth)
        {
            if (++depth > 40) throw new FormatException();
            if (p < s.Length && s[p] == '-') { p++; return -Power(s, ref p, depth); }
            double v;
            if (p < s.Length && s[p] == '(')
            {
                p++; v = Sum(s, ref p, depth);
                if (p >= s.Length || s[p++] != ')') throw new FormatException();
            }
            else
            {
                int a = p;
                while (p < s.Length && (char.IsDigit(s[p]) || s[p] == '.')) p++;
                v = double.Parse(s.Substring(a, p - a), CultureInfo.InvariantCulture);
            }
            if (p < s.Length && s[p] == '^') { p++; v = Math.Pow(v, Power(s, ref p, depth)); }
            return v;
        }

        void CopyResult(string value)
        {
            try { Clipboard.SetText(value); ShowToast("計算結果 " + value + " をコピーしました"); } catch { }
        }

        void InitAddressMenu()
        {
            var m = MenuStyle.New(theme);
            m.Opening += (s, e) =>
            {
                m.Renderer = new MintMenuRenderer(theme); m.BackColor = theme.MenuBg;
                m.Items.Clear();
                string clip = "";
                try { if (Clipboard.ContainsText()) clip = Clipboard.GetText().Trim(); } catch { }
                Item(m, "切り取り", "Ctrl+X", (a, b) => addr.Cut()).Enabled = addr.SelectionLength > 0;
                Item(m, "コピー", "Ctrl+C", (a, b) => addr.Copy()).Enabled = addr.SelectionLength > 0;
                Item(m, "貼り付け", "Ctrl+V", (a, b) => addr.Paste()).Enabled = clip.Length > 0;
                Item(m, "貼り付けて移動", "", (a, b) => { suggest.Visible = false; Go(clip.Replace("\r", "").Replace("\n", "")); }).Enabled = clip.Length > 0 && clip.Length < 4000;
                Item(m, "すべて選択", "Ctrl+A", (a, b) => addr.SelectAll());
                foreach (ToolStripItem i in m.Items) MenuStyle.Style(i, theme);
                e.Cancel = false;
            };
            m.Items.Add("…");
            addr.ContextMenuStrip = m;
        }

        // ---------------------------------------------------------- サイトごとのズームを覚える

        Dictionary<string, object> zooms;
        Dictionary<string, object> Zooms
        {
            get
            {
                if (zooms != null) return zooms;
                try
                {
                    string p = Path.Combine(Store.Dir, "zoom.json");
                    if (File.Exists(p)) zooms = Store.J.DeserializeObject(File.ReadAllText(p, Encoding.UTF8)) as Dictionary<string, object>;
                }
                catch (Exception ex) { Log.Error("zoom-load", ex); }
                return zooms ?? (zooms = new Dictionary<string, object>());
            }
        }

        void ApplySiteZoom(Tab t)
        {
            if (t.Ctl == null) return;
            object v;
            string host = Blocker.ExtractHost(t.Url);
            double z = !string.IsNullOrEmpty(host) && Zooms.TryGetValue(host, out v) ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : 1.0;
            z = Math.Max(0.3, Math.Min(3.0, z));
            try { t.ZoomHost = host; if (Math.Abs(t.Ctl.ZoomFactor - z) > 0.001) t.Ctl.ZoomFactor = z; }
            catch (Exception ex) { Log.Error("zoom", ex); }
        }

        void RememberZoom(Tab t)
        {
            // 移動の途中の変化は、移動先のサイトの値として保存しない
            if (t.Ctl == null || string.IsNullOrEmpty(t.ZoomHost) || t.ZoomHost != Blocker.ExtractHost(t.Url)) return;
            double z = Math.Round(t.Ctl.ZoomFactor, 2);
            if (Math.Abs(z - 1.0) < 0.001) { if (!Zooms.Remove(t.ZoomHost)) return; }
            else Zooms[t.ZoomHost] = z;
            if (!inPrivate) Store.Save("zoom.json", Zooms);
        }

        // ---------------------------------------------------------- 新しいタブの背景(PC の画像)

        const string BackgroundPrefix = "userbg-";

        void ChooseBackground(CoreWebView2 web)
        {
            using (var d = new OpenFileDialog { Title = "新しいタブの背景にする画像", Filter = "画像|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var info = new FileInfo(d.FileName);
                    if (info.Length > 30 * 1024 * 1024) { ToastTo(web, "画像が大きすぎます(30MBまで)"); return; }
                    string ext = info.Extension.ToLowerInvariant();
                    bool keep = ext == ".webp" || ext == ".gif";
                    string name = BackgroundPrefix + DateTime.Now.Ticks + (keep ? ext : ".jpg");
                    Directory.CreateDirectory(Store.PagesDir);
                    string dest = Path.Combine(Store.PagesDir, name);
                    if (keep) File.Copy(d.FileName, dest, true);
                    else SaveScaled(d.FileName, dest, 2560);
                    DeleteBackgrounds(name);
                    S.NewTabBackground = name;
                    if (!inPrivate) Store.Save("settings.json", S);
                    BackgroundChanged(web);
                }
                catch (Exception ex) { Log.Error("background", ex); ToastTo(web, "この画像は使えませんでした"); }
            }
        }

        /// <summary>大きい写真は縮めて JPEG にする(メモリと読み込み時間を抑える)</summary>
        static void SaveScaled(string source, string dest, int maxSide)
        {
            using (var img = Image.FromFile(source))
            {
                // スマホの写真は回転の情報を持っていることがある
                if (img.PropertyIdList.Contains(0x0112))
                {
                    int o = img.GetPropertyItem(0x0112).Value[0];
                    if (o == 3) img.RotateFlip(RotateFlipType.Rotate180FlipNone);
                    else if (o == 6) img.RotateFlip(RotateFlipType.Rotate90FlipNone);
                    else if (o == 8) img.RotateFlip(RotateFlipType.Rotate270FlipNone);
                }
                double k = Math.Min(1.0, (double)maxSide / Math.Max(img.Width, img.Height));
                using (var bmp = new Bitmap(Math.Max(1, (int)(img.Width * k)), Math.Max(1, (int)(img.Height * k)), PixelFormat.Format24bppRgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.White);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(img, 0, 0, bmp.Width, bmp.Height);
                    }
                    var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
                    using (var pars = new EncoderParameters(1))
                    {
                        pars.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 92L);
                        bmp.Save(dest, codec, pars);
                    }
                }
            }
        }

        static void DeleteBackgrounds(string keep)
        {
            try
            {
                foreach (var f in Directory.GetFiles(Store.PagesDir, BackgroundPrefix + "*"))
                    if (Path.GetFileName(f) != keep) try { File.Delete(f); } catch { }
            }
            catch { }
        }

        void ClearBackground(CoreWebView2 web)
        {
            S.NewTabBackground = "";
            DeleteBackgrounds("");
            if (!inPrivate) Store.Save("settings.json", S);
            BackgroundChanged(web);
        }

        string BackgroundName()
        {
            string n = S.NewTabBackground ?? "";
            return n.StartsWith(BackgroundPrefix, StringComparison.Ordinal) && n == Path.GetFileName(n) && File.Exists(Path.Combine(Store.PagesDir, n)) ? n : "";
        }

        void BackgroundChanged(CoreWebView2 web)
        {
            var message = new { cmd = "background", name = BackgroundName(), dim = S.BackgroundDim };
            Post(web, message);
            foreach (var t in tabs)
                if (t.Web != null && t.Web != web && !t.Suspended && t.Url.StartsWith("https://mint.example/", StringComparison.OrdinalIgnoreCase)) Post(t.Web, message);
        }
    }
}
