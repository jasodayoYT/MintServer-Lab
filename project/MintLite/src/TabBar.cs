using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MintLite
{
    /// <summary>Chrome Refresh風のタイトルバー統合タブ列 (水平・垂直両対応)</summary>
    class TabBar : Control
    {
        static readonly Brush WinCloseHoverBrush = new SolidBrush(Color.FromArgb(196, 43, 28));

        public List<string> Titles = new List<string>();
        public List<bool> Sleeping = new List<bool>();
        public List<bool> Pinned = new List<bool>();
        public List<int> Audio = new List<int>(); // 0:なし 1:音が出ている 2:ミュート
        public int Active;
        public bool IsMaximized;
        public bool Vertical;
        public ThemePalette Theme = ThemePalette.Light();

        public event Action<int> SelectTab, CloseTab;
        public event Action<int, Point> RightClickTab;
        public event Action NewTab, MinimizeWin, MaximizeWin, CloseWin;

        int hover = -1, hoverCap = -1;
        bool hoverClose, hoverPlus;

        public TabBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 40; Dock = DockStyle.Top;
            BackColor = Theme.StripBg;
            Font = AppFonts.UI(9f);
        }

        public void ApplyTheme(ThemePalette t)
        {
            Theme = t;
            BackColor = t.StripBg;
            Invalidate();
        }

        public void SetVertical(bool v)
        {
            Vertical = v;
            if (v) { Dock = DockStyle.Left; Width = 210; }
            else { Dock = DockStyle.Top; Height = 40; }
            Invalidate();
        }

        const int CapW = 46;
        int CapAreaW() { return CapW * 3 + 6; }
        bool IsPinned(int i) { return i < Pinned.Count && Pinned[i]; }
        const int PinW = 44;
        bool CanClose(int i) { return !IsPinned(i) && TabRect(i).Width >= 72; }

        int TabW()
        {
            int pins = 0; for (int i = 0; i < Titles.Count; i++) if (IsPinned(i)) pins++;
            int n = Math.Max(1, Titles.Count - pins);
            int avail = Width - CapAreaW() - 56 - pins * PinW;
            return Math.Max(48, Math.Min(230, avail / n));
        }

        Rectangle TabRect(int i)
        {
            if (Vertical) return new Rectangle(8, 42 + i * 34, Width - 16, 30);
            int w = TabW(), x = 8;
            for (int k = 0; k < i; k++) x += IsPinned(k) ? PinW : w;
            return new Rectangle(x, 6, IsPinned(i) ? PinW : w, Height - 6);
        }

        Rectangle CloseRect(int i)
        {
            var r = TabRect(i);
            return Vertical ? new Rectangle(r.Right - 24, r.Top + 6, 18, 18) : new Rectangle(r.Right - 26, r.Top + 8, 18, 18);
        }

        Rectangle PlusRect()
        {
            if (Vertical) return new Rectangle(8, 8, Width - 16, 28);
            int x = 8; int w = TabW();
            for (int k = 0; k < Titles.Count; k++) x += IsPinned(k) ? PinW : w;
            return new Rectangle(x + 6, 8, 26, 26);
        }

        Rectangle CapRect(int idx) { return new Rectangle(Width - (3 - idx) * CapW, 0, CapW, 32); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.StripBg);

            using (var actB = new SolidBrush(Theme.ActiveTabBg))
            using (var hovB = new SolidBrush(Theme.HoverTabBg))
            using (var sepPen = new Pen(Theme.SepLine))
            using (var closeHov = new SolidBrush(Theme.HoverBg))
            {
                for (int i = 0; i < Titles.Count; i++)
                {
                    var r = TabRect(i);
                    bool act = i == Active, pin = IsPinned(i);
                    if (act)
                    {
                        using (var p = Vertical ? Gfx.Round(r, 8) : Gfx.TopRound(r, 10)) g.FillPath(actB, p);
                    }
                    else
                    {
                        if (i == hover)
                        {
                            var hr = Vertical ? r : new Rectangle(r.X + 2, r.Y + 2, r.Width - 4, r.Height - 6);
                            using (var p = Gfx.Round(hr, 8)) g.FillPath(hovB, p);
                        }
                        if (!Vertical && i + 1 != Active && i + 1 < Titles.Count && i != hover && i + 1 != hover)
                            g.DrawLine(sepPen, r.Right, r.Top + 9, r.Right, r.Bottom - 9);
                    }

                    bool sleep = i < Sleeping.Count && Sleeping[i];
                    int audio = i < Audio.Count ? Audio[i] : 0;
                    Color tc = sleep ? Theme.TextSub : (act ? Theme.TextActive : Theme.TextNormal);
                    bool showClose = !pin && r.Width >= 72 && (act || i == hover);
                    int left = r.Left + 12, right = r.Right - (showClose ? 30 : 10);
                    if (audio != 0 && !pin) right -= 18;
                    if (pin)
                    {
                        string ch = string.IsNullOrEmpty(Titles[i]) ? "•" : Titles[i].Substring(0, 1).ToUpperInvariant();
                        TextRenderer.DrawText(g, ch, AppFonts.UI(10f), r, tc, Gfx.Center);
                    }
                    else if (right - left >= 28)
                    {
                        TextRenderer.DrawText(g, Titles[i], Font, new Rectangle(left, r.Top + 1, right - left, r.Height - 2), tc, Gfx.LeftEllipsis);
                    }
                    if (audio != 0)
                    {
                        var ar = pin ? new Rectangle(r.Right - 16, r.Top + 4, 12, 12) : new Rectangle(right + 2, r.Top + (r.Height - 14) / 2 + 1, 14, 14);
                        DrawSpeaker(g, ar, audio == 2 ? Theme.TextSub : Theme.Accent, audio == 2);
                    }
                    if (showClose)
                    {
                        var c = CloseRect(i);
                        if (i == hover && hoverClose) g.FillEllipse(closeHov, c);
                        DrawX(g, c, Theme.TextNormal);
                    }
                }

                var pr = PlusRect();
                if (hoverPlus)
                {
                    using (var p = Gfx.Round(pr, 8)) g.FillPath(hovB, p);
                }
                if (Vertical)
                    TextRenderer.DrawText(g, "+ 新しいタブ", Font, pr, Theme.TextNormal, Gfx.Center);
                else
                    DrawPlus(g, pr, Theme.TextNormal);

                if (!Vertical)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        var cr = CapRect(i);
                        bool h = hoverCap == i;
                        if (h) g.FillRectangle(i == 2 ? WinCloseHoverBrush : hovB, cr);
                        DrawCaption(g, cr, i, (h && i == 2) ? Color.White : Theme.TextNormal);
                    }
                }
            }
        }

        static void DrawX(Graphics g, Rectangle r, Color c)
        {
            int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            using (var pen = new Pen(c, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            { g.DrawLine(pen, cx - 4, cy - 4, cx + 4, cy + 4); g.DrawLine(pen, cx - 4, cy + 4, cx + 4, cy - 4); }
        }

        static void DrawPlus(Graphics g, Rectangle r, Color c)
        {
            int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            using (var pen = new Pen(c, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            { g.DrawLine(pen, cx - 5, cy, cx + 5, cy); g.DrawLine(pen, cx, cy - 5, cx, cy + 5); }
        }

        static void DrawSpeaker(Graphics g, Rectangle r, Color c, bool muted)
        {
            using (var b = new SolidBrush(c)) using (var pen = new Pen(c, 1.4f))
            {
                int x = r.X + 1, y = r.Y + 2;
                g.FillPolygon(b, new[] { new Point(x, y + 3), new Point(x + 3, y + 3), new Point(x + 7, y), new Point(x + 7, y + 10), new Point(x + 3, y + 7), new Point(x, y + 7) });
                if (muted) { g.DrawLine(pen, x + 9, y + 2, x + 13, y + 8); g.DrawLine(pen, x + 13, y + 2, x + 9, y + 8); }
                else g.DrawArc(pen, x + 6, y + 1, 6, 8, -60, 120);
            }
        }

        static void DrawCaption(Graphics g, Rectangle r, int idx, Color c)
        {
            int cx = r.X + r.Width / 2, cy = r.Y + 16;
            using (var pen = new Pen(c, 1.2f))
            {
                if (idx == 0) g.DrawLine(pen, cx - 5, cy, cx + 5, cy);
                else if (idx == 1) { g.DrawRectangle(pen, cx - 5, cy - 5, 10, 10); }
                else { g.DrawLine(pen, cx - 5, cy - 5, cx + 5, cy + 5); g.DrawLine(pen, cx - 5, cy + 5, cx + 5, cy - 5); }
            }
        }

        int HitTab(Point p) { for (int i = 0; i < Titles.Count; i++) if (TabRect(i).Contains(p)) return i; return -1; }
        int HitCap(Point p) { if (Vertical) return -1; for (int i = 0; i < 3; i++) if (CapRect(i).Contains(p)) return i; return -1; }

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x0084;
            const int HTTRANSPARENT = -1;
            if (!Vertical && m.Msg == WM_NCHITTEST)
            {
                Point pt = PointToClient(new Point(m.LParam.ToInt32() & 0xFFFF, m.LParam.ToInt32() >> 16));
                if (pt.Y < 5 || (HitTab(pt) < 0 && !PlusRect().Contains(pt) && HitCap(pt) < 0))
                {
                    m.Result = (IntPtr)HTTRANSPARENT;
                    return;
                }
            }
            base.WndProc(ref m);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitTab(e.Location);
            bool hc = h >= 0 && CanClose(h) && CloseRect(h).Contains(e.Location);
            bool hp = PlusRect().Contains(e.Location);
            int hcap = HitCap(e.Location);
            if (h != hover || hc != hoverClose || hp != hoverPlus || hcap != hoverCap)
            {
                hover = h; hoverClose = hc; hoverPlus = hp; hoverCap = hcap;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = -1; hoverClose = false; hoverPlus = false; hoverCap = -1;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            int hcap = HitCap(e.Location);
            if (e.Button == MouseButtons.Left && hcap >= 0)
            {
                if (hcap == 0 && MinimizeWin != null) MinimizeWin();
                else if (hcap == 1 && MaximizeWin != null) MaximizeWin();
                else if (hcap == 2 && CloseWin != null) CloseWin();
                return;
            }
            int h = HitTab(e.Location);
            if (e.Button == MouseButtons.Middle && h >= 0) { if (CloseTab != null) CloseTab(h); return; }
            if (e.Button == MouseButtons.Right && h >= 0) { if (RightClickTab != null) RightClickTab(h, e.Location); return; }
            if (e.Button != MouseButtons.Left) return;
            if (h >= 0)
            {
                if ((h == Active || h == hover) && CanClose(h) && CloseRect(h).Contains(e.Location)) { if (CloseTab != null) CloseTab(h); }
                else if (SelectTab != null) SelectTab(h);
            }
            else if (PlusRect().Contains(e.Location) && NewTab != null) NewTab();
            base.OnMouseDown(e);
        }
    }
}
