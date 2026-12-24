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
        public List<int> Ids = new List<int>();
        public event Action<int, int> MoveTab;
        public List<bool> Sleeping = new List<bool>();
        public List<bool> Pinned = new List<bool>();
        public List<int> Audio = new List<int>(); // 0:なし 1:音が出ている 2:ミュート
        public List<Color> GroupColors = new List<Color>(); // グループに入っていないタブは Color.Empty
        public event Action<int> HoverTab;
        public Rectangle RectOf(int i) { return TabRect(i); }
        public int Active;
        public bool IsMaximized;
        public bool Vertical;
        public bool Narrow; // 縦型タブを細く畳んだ状態
        // 畳んだグループ: null = 通常、"" = 隠れている、文字列 = まとめ札(グループごとに1つ)
        public List<string> Folded = new List<string>();
        public event Action<int> UnfoldGroup;
        public event Action ToggleNarrow;
        public const int NarrowWidth = 56;
        const int ChipW = 108;
        bool IsHidden(int i) { return i < Folded.Count && Folded[i] != null && Folded[i].Length == 0; }
        bool IsChip(int i) { return i < Folded.Count && !string.IsNullOrEmpty(Folded[i]); }
        float TargetW(int i) { return IsHidden(i) ? 0 : IsChip(i) ? ChipW : IsPinned(i) ? PinW : TabW(); }
        Rectangle NarrowRect() { return new Rectangle(8, Height - 36, Width - 16, 28); }
        bool hoverNarrow;
        public ThemePalette Theme = ThemePalette.Light();

        public event Action<int> SelectTab, CloseTab;
        public event Action<int, Point> RightClickTab;
        public event Action NewTab, MinimizeWin, MaximizeWin, CloseWin;

        int hover = -1, hoverCap = -1;
        int dragFrom = -1, dragX;
        bool dragging;
        readonly Dictionary<int, float> widths = new Dictionary<int, float>(), glow = new Dictionary<int, float>(), sel = new Dictionary<int, float>();
        readonly Timer anim = new Timer { Interval = 15 };
        static bool animations { get { return Anim.Enabled; } }

        /// <summary>並べ替えた後の、ドラッグ中のタブの新しい位置</summary>
        public void Dragged(int index) { dragFrom = hover = index; }

        float WidthOf(int i)
        {
            float w;
            return i < Ids.Count && widths.TryGetValue(Ids[i], out w) ? w : TargetW(i);
        }

        /// <summary>幅と重なり表示を目標値へ少しずつ近づける。変化がなくなったらタイマーを止める。</summary>
        void Step()
        {
            bool moving = false;
            for (int i = 0; i < Ids.Count; i++)
            {
                int id = Ids[i];
                float target = TargetW(i), w;
                if (!widths.TryGetValue(id, out w)) w = animations && widths.Count > 0 ? 40 : target;
                if (Math.Abs(target - w) > 0.8f) { w += (target - w) * 0.3f; moving = true; } else w = target;
                widths[id] = w;
                float g, to = i == hover && i != Active ? 1f : 0f;
                glow.TryGetValue(id, out g);
                if (animations && Math.Abs(to - g) > 0.05f) { g += (to - g) * 0.25f; moving = true; } else g = to;
                glow[id] = g;
                float v, on = i == Active ? 1f : 0f;
                if (!sel.TryGetValue(id, out v)) v = on;
                if (animations && Math.Abs(on - v) > 0.05f) { v += (on - v) * 0.35f; moving = true; } else v = on;
                sel[id] = v;
            }
            Invalidate();
            if (moving) anim.Start(); else anim.Stop();
        }

        public void Animate() { Step(); }
        bool hoverClose, hoverPlus;

        public TabBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 46; Dock = DockStyle.Top;
            anim.Tick += (s, e) => Step();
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
            if (v) { Dock = DockStyle.Left; Width = Narrow ? NarrowWidth : 210; }
            else { Dock = DockStyle.Top; Height = 46; }
            Invalidate();
        }

        const int CapW = 48;
        int CapAreaW() { return CapW * 3 + 6; }
        bool IsPinned(int i) { return i < Pinned.Count && Pinned[i]; }
        const int PinW = 44;
        bool CanClose(int i) { return !IsPinned(i) && !IsChip(i) && TabRect(i).Width >= 72; }

        int TabW()
        {
            int pins = 0, chips = 0, hidden = 0;
            for (int i = 0; i < Titles.Count; i++) { if (IsHidden(i)) hidden++; else if (IsChip(i)) chips++; else if (IsPinned(i)) pins++; }
            int n = Math.Max(1, Titles.Count - pins - chips - hidden);
            int avail = Width - CapAreaW() - 56 - pins * PinW - chips * ChipW;
            return Math.Max(48, Math.Min(248, avail / n));
        }

        Rectangle TabRect(int i)
        {
            if (Vertical)
            {
                if (IsHidden(i)) return Rectangle.Empty;
                int row = 0;
                for (int k = 0; k < i; k++) if (!IsHidden(k)) row++;
                return new Rectangle(8, 46 + row * 38, Width - 16, 34);
            }
            float x = 8;
            for (int k = 0; k < i; k++) x += WidthOf(k);
            return new Rectangle((int)x, 7, (int)WidthOf(i), Height - 7);
        }

        Rectangle CloseRect(int i)
        {
            var r = TabRect(i);
            return Vertical ? new Rectangle(r.Right - 24, r.Top + 6, 18, 18) : new Rectangle(r.Right - 26, r.Top + 8, 18, 18);
        }

        Rectangle PlusRect()
        {
            if (Vertical) return new Rectangle(8, 8, Width - 16, 28);
            float x = 8;
            for (int k = 0; k < Titles.Count; k++) x += WidthOf(k);
            return new Rectangle((int)x + 6, 10, 28, 28);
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
                    var full = TabRect(i);
                    if (IsHidden(i) && (Vertical || full.Width < 8)) continue;
                    // 当たり判定は TabRect のまま、見た目だけ少し内側の浮いた形にする
                    var r = Vertical ? full : new Rectangle(full.X + 2, full.Y, Math.Max(4, full.Width - 4), full.Height - 5);
                    bool act = i == Active, pin = IsPinned(i) || (Vertical && Narrow);
                    if (IsHidden(i)) continue;
                    if (IsChip(i))
                    {
                        var col = i < GroupColors.Count && !GroupColors[i].IsEmpty ? GroupColors[i] : Theme.Accent;
                        var cr = new Rectangle(r.X + 1, r.Y + 3, Math.Max(4, r.Width - 2), Math.Max(4, r.Height - 6));
                        using (var p = Gfx.Round(cr, 9))
                        using (var cb = new SolidBrush(Color.FromArgb(i == hover ? 80 : 46, col)))
                        using (var edge = new Pen(col))
                        { g.FillPath(cb, p); g.DrawPath(edge, p); }
                        TextRenderer.DrawText(g, Vertical && Narrow ? "▸" : "▸ " + Folded[i], Font, cr, Theme.TextActive, Gfx.Center);
                        continue;
                    }
                    if (act)
                    {
                        float s = 1f;
                        if (i < Ids.Count && !sel.TryGetValue(Ids[i], out s)) s = 1f;
                        int alpha = (int)(255 * Math.Max(0.25f, Math.Min(1f, s)));
                        using (var p = Gfx.Round(r, 11))
                        using (var sb = new SolidBrush(Color.FromArgb(alpha, Theme.ActiveTabBg)))
                        using (var edge = new Pen(Color.FromArgb(alpha, Theme.Border)))
                        { g.FillPath(sb, p); g.DrawPath(edge, p); }
                    }
                    else
                    {
                        float a = 0;
                        if (i < Ids.Count) glow.TryGetValue(Ids[i], out a);
                        if (a > 0.02f)
                        {
                            using (var p = Gfx.Round(r, 11)) using (var fade = new SolidBrush(Color.FromArgb((int)(255 * a), Theme.HoverTabBg))) g.FillPath(fade, p);
                        }
                        if (!Vertical && i + 1 != Active && i + 1 < Titles.Count && i != hover && i + 1 != hover)
                            g.DrawLine(sepPen, full.Right, r.Top + 9, full.Right, r.Bottom - 9);
                    }

                    var gc = i < GroupColors.Count ? GroupColors[i] : Color.Empty;
                    if (!gc.IsEmpty)
                    {
                        var line = Vertical ? new Rectangle(r.X + 1, r.Y + 6, 4, r.Height - 12) : new Rectangle(r.X + 8, r.Bottom - 4, r.Width - 16, 3);
                        using (var p = Gfx.Round(line, 2)) using (var gb = new SolidBrush(gc)) g.FillPath(gb, p);
                    }

                    bool sleep = i < Sleeping.Count && Sleeping[i];
                    int audio = i < Audio.Count ? Audio[i] : 0;
                    Color tc = sleep ? Theme.TextSub : (act ? Theme.TextActive : Theme.TextNormal);
                    bool showClose = !pin && full.Width >= 72 && (act || i == hover);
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

                if (Vertical)
                {
                    var nr = NarrowRect();
                    if (hoverNarrow) using (var p = Gfx.Round(nr, 8)) g.FillPath(hovB, p);
                    TextRenderer.DrawText(g, Narrow ? "»" : "« タブを畳む", Font, nr, Theme.TextSub, Gfx.Center);
                }

                var pr = PlusRect();
                if (hoverPlus)
                {
                    using (var p = Gfx.Round(pr, 8)) g.FillPath(hovB, p);
                }
                if (Vertical)
                    TextRenderer.DrawText(g, Narrow ? "+" : "+ 新しいタブ", Font, pr, Theme.TextNormal, Gfx.Center);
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

        /// <summary>最大化ボタンの範囲(上の5pxはサイズ変更用に残す)。当たり判定は親のウィンドウが行う。</summary>
        public Rectangle MaxButtonRect { get { if (Vertical) return Rectangle.Empty; var r = CapRect(1); return Rectangle.FromLTRB(r.Left, 5, r.Right, r.Bottom); } }

        public void HoverMax(bool on)
        {
            int next = on ? 1 : hoverCap == 1 ? -1 : hoverCap;
            if (next != hoverCap) { hoverCap = next; Invalidate(); }
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x0084;
            const int HTTRANSPARENT = -1;
            if (!Vertical && m.Msg == WM_NCHITTEST)
            {
                long lp = m.LParam.ToInt64();
                Point pt = PointToClient(new Point(unchecked((short)lp), unchecked((short)(lp >> 16))));
                if (pt.Y < 5 || MaxButtonRect.Contains(pt) || (HitTab(pt) < 0 && !PlusRect().Contains(pt) && HitCap(pt) < 0))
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
            bool hn = Vertical && NarrowRect().Contains(e.Location);
            if (h != hover || hc != hoverClose || hp != hoverPlus || hcap != hoverCap || hn != hoverNarrow)
            {
                hoverNarrow = hn;
                hover = h; hoverClose = hc; hoverPlus = hp; hoverCap = hcap;
                Step();
            }
            if (HoverTab != null) HoverTab(e.Button == MouseButtons.None ? h : -1);
            if (dragFrom >= 0 && e.Button == MouseButtons.Left)
            {
                if (!dragging && Math.Abs((Vertical ? e.Y : e.X) - dragX) > 8) dragging = true;
                if (dragging && h >= 0 && h != dragFrom && MoveTab != null) MoveTab(dragFrom, h);
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = -1; hoverClose = false; hoverPlus = false; hoverCap = -1; hoverNarrow = false;
            Step();
            if (HoverTab != null) HoverTab(-1);
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e) { dragFrom = -1; dragging = false; base.OnMouseUp(e); }
        protected override void OnResize(EventArgs e) { widths.Clear(); base.OnResize(e); }
        protected override void Dispose(bool disposing) { if (disposing) anim.Dispose(); base.Dispose(disposing); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (HoverTab != null) HoverTab(-1);
            int hcap = HitCap(e.Location);
            if (e.Button == MouseButtons.Left && hcap >= 0)
            {
                if (hcap == 0 && MinimizeWin != null) MinimizeWin();
                else if (hcap == 1 && MaximizeWin != null) MaximizeWin();
                else if (hcap == 2 && CloseWin != null) CloseWin();
                return;
            }
            if (e.Button == MouseButtons.Left && Vertical && NarrowRect().Contains(e.Location)) { if (ToggleNarrow != null) ToggleNarrow(); return; }
            int h = HitTab(e.Location);
            if (h >= 0 && IsChip(h))
            {
                if (e.Button == MouseButtons.Left) { if (UnfoldGroup != null) UnfoldGroup(h); }
                else if (e.Button == MouseButtons.Right && RightClickTab != null) RightClickTab(h, e.Location);
                return;
            }
            if (e.Button == MouseButtons.Middle && h >= 0) { if (CloseTab != null) CloseTab(h); return; }
            if (e.Button == MouseButtons.Right && h >= 0) { if (RightClickTab != null) RightClickTab(h, e.Location); return; }
            if (e.Button != MouseButtons.Left) return;
            if (h >= 0)
            {
                if ((h == Active || h == hover) && CanClose(h) && CloseRect(h).Contains(e.Location)) { if (CloseTab != null) CloseTab(h); }
                else { dragFrom = h; dragging = false; dragX = Vertical ? e.Y : e.X; if (SelectTab != null) SelectTab(h); }
            }
            else if (PlusRect().Contains(e.Location) && NewTab != null) NewTab();
            base.OnMouseDown(e);
        }
    }
}
