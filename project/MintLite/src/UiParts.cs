using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MintLite
{
    static class Gfx
    {
        public static GraphicsPath Round(Rectangle r, int rad)
        {
            int d = Math.Max(1, Math.Min(rad * 2, Math.Min(r.Width, r.Height)));
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>上だけ丸いタブ形(下端がツールバーに滑らかにつながる)</summary>
        public static GraphicsPath TopRound(Rectangle r, int rad)
        {
            int d = rad * 2;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
            p.CloseFigure();
            return p;
        }

        public const TextFormatFlags Center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        public const TextFormatFlags LeftEllipsis = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        // ---- 手描きアイコン(フォント無しでも崩れない) ----
        public static void Shield(Graphics g, Rectangle r, Color c)
        {
            int cx = r.X + r.Width / 2, top = r.Y + 2, h = r.Height - 4, w = Math.Min(r.Width - 2, (int)(h * 0.85));
            var pts = new[] { new Point(cx, top), new Point(cx + w / 2, top + h / 5), new Point(cx + w / 2, top + h / 2), new Point(cx, top + h), new Point(cx - w / 2, top + h / 2), new Point(cx - w / 2, top + h / 5) };
            using (var pen = new Pen(c, 1.6f) { LineJoin = LineJoin.Round }) g.DrawPolygon(pen, pts);
        }

        public static void Pip(Graphics g, Rectangle r, Color c)
        {
            var o = new Rectangle(r.X + r.Width / 2 - 8, r.Y + r.Height / 2 - 6, 16, 12);
            using (var pen = new Pen(c, 1.5f)) g.DrawRectangle(pen, o);
            using (var b = new SolidBrush(c)) g.FillRectangle(b, o.Right - 8, o.Bottom - 6, 6, 4);
        }
    }

    /// <summary>Google風: ふだんは平ら、マウスを乗せると丸い背景。アイコンは Segoe Fluent/MDL2、無ければ文字。</summary>
    class IconButton : Control
    {
        static readonly Color DisabledLight = Color.FromArgb(189, 193, 198);
        static readonly Color DisabledDark = Color.FromArgb(110, 114, 120);
        bool hover, down;
        float glow;
        void Fade()
        {
            float from = glow, to = hover ? 1f : 0f;
            Anim.Run(this, 120, k => { glow = from + (to - from) * k; Invalidate(); });
        }
        public string Glyph;                       // アイコンフォントの文字(例: "\uE72B")
        public Action<Graphics, Rectangle, Color> Painter;
        public string Badge = "";                  // Painter の右に出す短い文字(例: 広告ブロック数)
        readonly float size;

        public IconButton(string fallbackText, float size, string glyph = null)
        {
            Text = fallbackText; Glyph = glyph; this.size = size;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false; Cursor = Cursors.Hand;
            Font = AppFonts.UI(size);
            ForeColor = ThemePalette.Current.TextNormal;
        }

        /// <summary>true なら当たり判定を親のウィンドウに任せる(最大化ボタン用)</summary>
        public bool NonClient;
        public void SetHover(bool on) { if (hover != on) { hover = on; Fade(); } }
        protected override void WndProc(ref Message m)
        {
            if (NonClient && m.Msg == 0x84) { m.Result = (IntPtr)(-1); return; }
            base.WndProc(ref m);
        }

        public int PreferredWidth(int min)
        {
            if (Painter != null) return Math.Max(min, 30 + (Badge.Length > 0 ? TextRenderer.MeasureText(Badge, AppFonts.UI(8.5f), new Size(200, 30), Gfx.Center).Width + 6 : 0));
            if (Glyph != null && AppFonts.HasIcons) return min;
            return Math.Max(min, TextRenderer.MeasureText(Text, Font, new Size(300, 40), Gfx.Center).Width + 20);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var th = ThemePalette.Current;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : th.ToolbarBg);
            if ((hover || down || glow > 0.01f) && Enabled)
            {
                var r = new Rectangle(1, 1, Width - 3, Height - 3);
                var fill = down ? th.DownBg : th.HoverBg;
                using (var p = Gfx.Round(r, 10)) using (var b = new SolidBrush(Color.FromArgb(down ? 255 : (int)(255 * Math.Max(0f, Math.Min(1f, glow))), fill))) g.FillPath(b, p);
            }
            Color c = Enabled ? ForeColor : (th.IsDark ? DisabledDark : DisabledLight);
            if (Painter != null)
            {
                var ir = Badge.Length > 0 ? new Rectangle(0, 0, 28, Height) : ClientRectangle;
                Painter(g, ir, c);
                if (Badge.Length > 0)
                    TextRenderer.DrawText(g, Badge, AppFonts.UI(8.5f), new Rectangle(26, 0, Width - 28, Height), c, Gfx.Center);
            }
            else if (Glyph != null && AppFonts.HasIcons)
                TextRenderer.DrawText(g, Glyph, AppFonts.Icon(size), ClientRectangle, c, Gfx.Center);
            else
                TextRenderer.DrawText(g, Text, Font, ClientRectangle, c, Gfx.Center);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Fade(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Fade(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnForeColorChanged(EventArgs e) { Invalidate(); base.OnForeColorChanged(e); }
    }

    /// <summary>指定した範囲だけマウスの当たり判定を親へ通すパネル</summary>
    class CaptionPanel : Panel
    {
        public Func<Point, bool> PassThrough;
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84 && PassThrough != null)
            {
                long v = m.LParam.ToInt64();
                if (PassThrough(PointToClient(new Point(unchecked((short)v), unchecked((short)(v >> 16)))))) { m.Result = (IntPtr)(-1); return; }
            }
            base.WndProc(ref m);
        }
    }

    /// <summary>角丸のアドレスバー(Omnibox)。入力中は白(ダークでは濃いグレー)+青い枠。</summary>
    class Pill : Panel
    {
        Color idleBg = Color.FromArgb(241, 243, 244);
        Color focusBg = Color.White;
        Color focusBorder = Color.FromArgb(26, 115, 232);
        bool active;
        float ring;

        public Pill()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = idleBg;
        }

        public void ApplyTheme(ThemePalette t)
        {
            idleBg = t.PillBg; focusBg = t.PillFocusBg; focusBorder = t.Accent;
            BackColor = active ? focusBg : idleBg;
            Invalidate();
        }

        public bool Active
        {
            get { return active; }
            set
            {
                if (active == value) return;
                active = value; BackColor = value ? focusBg : idleBg;
                float from = ring, to = value ? 1f : 0f;
                Anim.Run(this, 160, k => { ring = from + (to - from) * k; Invalidate(); });
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Color.White);
            var r = new Rectangle(1, 1, Width - 3, Height - 3);
            using (var p = Gfx.Round(r, 13))
            using (var b = new SolidBrush(BackColor))
            {
                g.FillPath(b, p);
                if (ring > 0.01f) using (var pen = new Pen(Color.FromArgb((int)(255 * Math.Min(1f, ring)), focusBorder), 2f)) g.DrawPath(pen, p);
                else using (var pen = new Pen(ThemePalette.Current.Border, 1f)) g.DrawPath(pen, p);
            }
        }
    }

    /// <summary>ブックマークバー (Ctrl+Shift+B で表示/非表示)</summary>
    class BookmarkBar : Control
    {
        public List<Bookmark> Items = new List<Bookmark>();
        public event Action<string> Navigate, OpenInNewTab;
        readonly List<Rectangle> rects = new List<Rectangle>();
        int hover = -1;
        float glow = 1f;

        public BookmarkBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 38; Dock = DockStyle.Top; BackColor = Color.White;
            Font = AppFonts.UI(9f);
            Visible = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var th = ThemePalette.Current;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            rects.Clear();
            int x = 10;
            for (int i = 0; i < Items.Count; i++)
            {
                string label = string.IsNullOrEmpty(Items[i].Title) ? Items[i].Url : Items[i].Title;
                if (label.Length > 18) label = label.Substring(0, 18) + "…";
                int w = Math.Min(170, TextRenderer.MeasureText(label, Font, new Size(400, 30), Gfx.Center).Width + 24);
                if (x + w > Width - 12) break;
                var r = new Rectangle(x, 4, w, Height - 9);
                rects.Add(r);
                if (i == hover) using (var p = Gfx.Round(r, 9)) using (var b = new SolidBrush(Color.FromArgb((int)(255 * Math.Max(0f, Math.Min(1f, glow))), th.HoverBg))) g.FillPath(b, p);
                TextRenderer.DrawText(g, label, Font, r, th.TextNormal, Gfx.Center);
                x += w + 4;
            }
            using (var pen = new Pen(th.SepLine)) g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = -1;
            for (int i = 0; i < rects.Count; i++) if (rects[i].Contains(e.Location)) { h = i; break; }
            if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Anim.Run(this.Tag ?? (this.Tag = new object()), 120, k => { glow = k; Invalidate(); }); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Cursor = Cursors.Default; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Middle)
                for (int i = 0; i < rects.Count; i++)
                    if (rects[i].Contains(e.Location) && i < Items.Count) { if (OpenInNewTab != null) OpenInNewTab(Items[i].Url); return; }
            if (e.Button == MouseButtons.Left)
                for (int i = 0; i < rects.Count; i++)
                    if (rects[i].Contains(e.Location) && i < Items.Count) { if (Navigate != null) Navigate(Items[i].Url); return; }
            base.OnMouseDown(e);
        }
    }

    /// <summary>角丸ハイライトのメニュー(ライト/ダーク対応・丸ゴシック)</summary>
    class MintMenuRenderer : ToolStripProfessionalRenderer
    {
        readonly ThemePalette th;
        public MintMenuRenderer(ThemePalette t) : base(new MintColors(t)) { th = t; RoundedEdges = false; }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var it = e.Item;
            if (!it.Enabled || !(it.Selected || it.Pressed)) return;
            var r = new Rectangle(4, 1, it.Width - 8, it.Height - 2);
            using (var p = Gfx.Round(r, 8)) using (var b = new SolidBrush(th.HoverBg)) g.FillPath(b, p);
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? th.TextActive : th.TextSub;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (var pen = new Pen(th.SepLine)) e.Graphics.DrawLine(pen, 12, e.Item.Height / 2, e.Item.Width - 12, e.Item.Height / 2);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = th.TextNormal; base.OnRenderArrow(e); }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = e.ImageRectangle;
            using (var pen = new Pen(th.Accent, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new Point(r.X + 3, r.Y + r.Height / 2), new Point(r.X + r.Width / 2 - 1, r.Bottom - 4), new Point(r.Right - 3, r.Y + 4) });
        }
    }

    class MintColors : ProfessionalColorTable
    {
        readonly ThemePalette th;
        public MintColors(ThemePalette t) { th = t; UseSystemColors = false; }
        public override Color ToolStripDropDownBackground { get { return th.MenuBg; } }
        public override Color MenuBorder { get { return th.Border; } }
        public override Color ImageMarginGradientBegin { get { return th.MenuBg; } }
        public override Color ImageMarginGradientMiddle { get { return th.MenuBg; } }
        public override Color ImageMarginGradientEnd { get { return th.MenuBg; } }
        public override Color MenuItemBorder { get { return Color.Transparent; } }
        public override Color MenuItemSelected { get { return Color.Transparent; } }
    }

    static class MenuStyle
    {
        public static ContextMenuStrip New(ThemePalette th)
        {
            var m = new ContextMenuStrip { Font = AppFonts.UI(9.5f), BackColor = th.MenuBg, ForeColor = th.TextActive, ShowImageMargin = false, ShowCheckMargin = true, Padding = new Padding(0, 6, 0, 6) };
            m.Renderer = new MintMenuRenderer(th);
            m.Opening += (s, e) => { foreach (ToolStripItem i in m.Items) Style(i, th); };
            Animate(m);
            return m;
        }
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        static void Animate(ToolStripDropDown d)
        {
            d.Opening += (s, e) => { if (Anim.Enabled) d.Opacity = 0; };
            d.Opened += (s, e) =>
            {
                // Windows 11 ではメニューの角を丸くする(対応していない Windows では何も起きない)
                try { int round = 2; DwmSetWindowAttribute(d.Handle, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref round, 4); } catch { }
                Anim.Run(d, 120, k => d.Opacity = k);
            };
        }

        public static void Style(ToolStripItem i, ThemePalette th)
        {
            i.Font = AppFonts.UI(9.5f); i.ForeColor = th.TextActive; i.Padding = new Padding(8, 5, 8, 5);
            var mi = i as ToolStripMenuItem;
            if (mi != null) foreach (ToolStripItem c in mi.DropDownItems) Style(c, th);
            if (mi != null && mi.DropDown != null) { mi.DropDown.BackColor = th.MenuBg; mi.DropDown.Renderer = new MintMenuRenderer(th); mi.DropDown.Font = AppFonts.UI(9.5f); if (mi.DropDown.Tag == null) { mi.DropDown.Tag = "anim"; Animate(mi.DropDown); } }
        }
    }
}
