using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace MintLite
{
    /// <summary>QRコードの見た目</summary>
    public class QrStyle
    {
        public int Dot;          // 点の形 0: 四角 / 1: 角丸 / 2: 丸
        public int Eye;          // 角の目印の形 0: 四角 / 1: 少し角丸 / 2: 角丸(丸くしすぎると読み取れないので控えめ)
        public Color Fore = Color.Black;
        public Color Fore2 = Color.Empty; // 指定すると Fore から斜めのグラデーション
        public Color EyeColor = Color.Empty; // 空なら点と同じ色
        public Color Back = Color.White;
        public string Text = "";  // 中央の文字(3文字まで)
        public Image Logo;        // 中央の画像(文字より優先)
    }

    static class QrArt
    {
        const int Quiet = 4;
        /// <summary>中央に置くものの大きさ(コード全体に対する割合)。誤り訂正で読める範囲に抑える。</summary>
        const float CenterRatio = 0.2f;

        static double Luminance(Color c)
        {
            Func<int, double> f = v => { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); };
            return 0.2126 * f(c.R) + 0.7152 * f(c.G) + 0.0722 * f(c.B);
        }

        /// <summary>背景より十分に濃い色か。薄い色や白黒反転は読み取れないカメラがある。</summary>
        public static bool Readable(QrStyle s)
        {
            double back = Luminance(s.Back);
            Func<Color, bool> ok = c => c.IsEmpty || (back + 0.05) / (Luminance(c) + 0.05) >= 3.0;
            return ok(s.Fore) && ok(s.Fore2) && ok(s.EyeColor);
        }

        static GraphicsPath Shape(RectangleF r, int kind, float round)
        {
            var p = new GraphicsPath();
            if (kind == 2) p.AddEllipse(r);
            else if (kind == 1)
            {
                float d = Math.Max(0.5f, Math.Min(r.Width, r.Width * round));
                p.AddArc(r.X, r.Y, d, d, 180, 90);
                p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                p.CloseFigure();
            }
            else p.AddRectangle(r);
            return p;
        }

        public static Bitmap Render(bool[,] q, QrStyle s, int size)
        {
            int n = q.GetLength(0), cells = n + Quiet * 2;
            int cell = Math.Max(2, size / cells);
            int px = cell * cells;
            var bmp = new Bitmap(px, px);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = s.Dot == 0 && s.Eye == 0 ? SmoothingMode.None : SmoothingMode.AntiAlias;
                g.Clear(s.Back);
                Brush dots = s.Fore2.IsEmpty ? (Brush)new SolidBrush(s.Fore) : new LinearGradientBrush(new Rectangle(0, 0, px, px), s.Fore, s.Fore2, 45f);
                using (dots)
                {
                    for (int x = 0; x < n; x++)
                        for (int y = 0; y < n; y++)
                        {
                            if (!q[x, y] || InEye(x, y, n)) continue;
                            var r = new RectangleF((x + Quiet) * cell, (y + Quiet) * cell, cell, cell);
                            if (s.Dot == 0) g.FillRectangle(dots, r);
                            else
                            {
                                if (s.Dot == 2) r.Inflate(-cell * 0.04f, -cell * 0.04f);
                                using (var p = Shape(r, s.Dot, 0.7f)) g.FillPath(dots, p);
                            }
                        }

                    // 角の目印(外の枠 7×7、白い輪 5×5、中心 3×3)は、まとめて1つの形で描く
                    Brush eye = s.EyeColor.IsEmpty ? dots : new SolidBrush(s.EyeColor);
                    using (var back = new SolidBrush(s.Back))
                        foreach (var c in new[] { new Point(0, 0), new Point(n - 7, 0), new Point(0, n - 7) })
                        {
                            float x = (c.X + Quiet) * cell, y = (c.Y + Quiet) * cell;
                            int[] width = { 7, 5, 3 };
                            for (int k = 0; k < 3; k++)
                                using (var p = Shape(new RectangleF(x + k * cell, y + k * cell, width[k] * cell, width[k] * cell), s.Eye == 0 ? 0 : 1, s.Eye == 1 ? 0.18f : 0.26f))
                                    g.FillPath(k == 1 ? back : eye, p);
                        }
                    if (eye != dots) eye.Dispose();
                }

                string text = (s.Text ?? "").Trim();
                if (s.Logo != null || text.Length > 0)
                {
                    float w = n * cell * CenterRatio, o = (px - w) / 2f;
                    var area = new RectangleF(o, o, w, w);
                    var pad = area; pad.Inflate(cell * 0.6f, cell * 0.6f);
                    using (var p = Shape(pad, 1, 0.3f)) using (var back = new SolidBrush(s.Back)) g.FillPath(back, p);
                    if (s.Logo != null)
                    {
                        float k = Math.Min(w / s.Logo.Width, w / s.Logo.Height);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(s.Logo, o + (w - s.Logo.Width * k) / 2, o + (w - s.Logo.Height * k) / 2, s.Logo.Width * k, s.Logo.Height * k);
                    }
                    else
                    {
                        if (text.Length > 3) text = text.Substring(0, 3);
                        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        using (var font = new Font("Yu Gothic UI", w / (text.Length > 1 ? text.Length * 1.05f : 1.5f), FontStyle.Bold, GraphicsUnit.Pixel))
                        using (var brush = new SolidBrush(s.Fore))
                        using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                        {
                            var box = area; box.Inflate(w * 0.2f, 0);
                            g.DrawString(text, font, brush, box, format);
                        }
                    }
                }
            }
            return bmp;
        }

        static bool InEye(int x, int y, int n) { return (x < 7 && y < 7) || (x >= n - 7 && y < 7) || (x < 7 && y >= n - 7); }
    }
}
