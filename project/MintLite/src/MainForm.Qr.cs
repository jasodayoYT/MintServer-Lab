using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace MintLite
{
    // QRコードの作成画面。この端末の中だけで作り、URL はどこにも送らない。
    partial class MainForm
    {
        static Color Hex(string s, Color fallback)
        {
            int v;
            return s != null && s.Length == 6 && int.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out v)
                ? Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255) : fallback;
        }

        static string Hex(Color c) { return c.IsEmpty ? "" : c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        // 名前 / 点の形 / 角の形 / 色 / グラデーションの終わりの色 / 背景
        static readonly string[][] QrPresets =
        {
            new[] { "標準(白黒)", "0", "0", "000000", "", "FFFFFF" },
            new[] { "ミント", "2", "1", "146450", "", "FFFFFF" },
            new[] { "青むらさき", "1", "1", "1A3CA0", "781E8C", "F5F8FF" },
            new[] { "あたたかい赤", "2", "2", "961E1E", "", "FFF4E6" },
            new[] { "夜空", "1", "2", "0F1E46", "1E5A6E", "F0F4FA" }
        };

        QrStyle SavedQrStyle()
        {
            return new QrStyle
            {
                Dot = Math.Max(0, Math.Min(2, S.QrDot)), Eye = Math.Max(0, Math.Min(2, S.QrEye)),
                Fore = Hex(S.QrFore, Color.Black), Fore2 = Hex(S.QrFore2, Color.Empty), EyeColor = Hex(S.QrEyeColor, Color.Empty),
                Back = Hex(S.QrBack, Color.White), Text = S.QrText ?? ""
            };
        }

        void SaveQrStyle(QrStyle s)
        {
            S.QrDot = s.Dot; S.QrEye = s.Eye; S.QrFore = Hex(s.Fore); S.QrFore2 = Hex(s.Fore2); S.QrEyeColor = Hex(s.EyeColor); S.QrBack = Hex(s.Back); S.QrText = s.Text;
            if (!inPrivate) Store.Save("settings.json", S);
        }

        void ShowQr()
        {
            if (cur == null || !IsBookmarkUrl(cur.Url)) { ShowToast("このページのQRコードは作れません"); return; }
            string url = cur.Url;
            var q = QrCode.Encode(url);
            if (q == null) { ShowToast("URLが長すぎます"); return; }

            var st = SavedQrStyle();
            Bitmap preview = null, logo = null;
            bool loading = false;

            using (var f = new Form { Text = "QRコードを作成", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(700, 500), BackColor = theme.MenuBg, ForeColor = theme.TextActive, Font = AppFonts.UI(9.5f), AutoScaleMode = AutoScaleMode.Dpi })
            {
                var pic = new PictureBox { Left = 16, Top = 16, Width = 380, Height = 380, SizeMode = PictureBoxSizeMode.Zoom };
                var urlLabel = new Label { Text = url, UseMnemonic = false, AutoEllipsis = true, Left = 16, Top = 406, Width = 380, Height = 20, TextAlign = ContentAlignment.MiddleCenter };
                var warn = new Label { Left = 16, Top = 430, Width = 380, Height = 56, ForeColor = Color.FromArgb(217, 70, 56) };
                f.Controls.AddRange(new Control[] { pic, urlLabel, warn });

                int y = 16;
                Func<string, int, Control, Control> row = (label, height, c) =>
                {
                    if (label != null) f.Controls.Add(new Label { Text = label, Left = 416, Top = y + 4, Width = 96, Height = 22 });
                    c.Left = 516; c.Top = y; c.Width = 168; c.Height = height;
                    f.Controls.Add(c);
                    y += height + 10;
                    return c;
                };
                Func<string[], ComboBox> combo = items =>
                {
                    var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
                    c.Items.AddRange(items);
                    return c;
                };
                Func<Button> button = () => new Button { FlatStyle = FlatStyle.Flat, UseMnemonic = false };

                var preset = combo(Array.ConvertAll(QrPresets, p => p[0]));
                var dot = combo(new[] { "四角", "角丸", "丸" });
                var eye = combo(new[] { "四角", "少し角丸", "角丸" });
                var fore = button(); var grad = new CheckBox { Text = "グラデーション" }; var fore2 = button();
                var eyeSame = new CheckBox { Text = "点と同じ色" }; var eyeColor = button(); var back = button();
                var text = new TextBox { MaxLength = 3 };
                var image = button(); var clearImage = button();
                var size = combo(new[] { "512 px", "1024 px", "2048 px" });
                size.SelectedIndex = 1;

                row("おすすめ", 26, preset);
                row("点の形", 26, dot);
                row("角の目印", 26, eye);
                row("色", 28, fore);
                row(null, 24, grad);
                row("終わりの色", 28, fore2);
                row("目印の色", 24, eyeSame);
                row(null, 28, eyeColor);
                row("背景色", 28, back);
                row("中央の文字", 26, text);
                row("中央の画像", 28, image);
                row(null, 28, clearImage);
                row("保存サイズ", 26, size);

                var copy = new Button { Text = "画像をコピー", Left = 416, Top = 456, Width = 128, Height = 32, FlatStyle = FlatStyle.System };
                var save = new Button { Text = "PNGで保存", Left = 556, Top = 456, Width = 128, Height = 32, FlatStyle = FlatStyle.System };
                f.Controls.AddRange(new Control[] { copy, save });

                Action<Button, Color> paint = (b, c) =>
                {
                    b.BackColor = c;
                    b.ForeColor = c.GetBrightness() > 0.55f ? Color.Black : Color.White;
                    b.Text = "#" + Hex(c);
                };
                Action draw = () =>
                {
                    var next = QrArt.Render(q, st, 760);
                    pic.Image = next;
                    if (preview != null) preview.Dispose();
                    preview = next;
                    warn.Text = QrArt.Readable(st) ? "" : "色が薄いか、白黒が反転しています。読み取れないことがあります。背景を明るく、点を濃くしてください。";
                };
                Action load = () =>
                {
                    loading = true;
                    dot.SelectedIndex = st.Dot; eye.SelectedIndex = st.Eye;
                    paint(fore, st.Fore); paint(back, st.Back);
                    grad.Checked = !st.Fore2.IsEmpty; fore2.Enabled = grad.Checked; paint(fore2, st.Fore2.IsEmpty ? st.Fore : st.Fore2);
                    eyeSame.Checked = st.EyeColor.IsEmpty; eyeColor.Enabled = !eyeSame.Checked; paint(eyeColor, st.EyeColor.IsEmpty ? st.Fore : st.EyeColor);
                    text.Text = st.Text;
                    image.Text = logo == null ? "画像を選ぶ…" : "画像を変える…";
                    clearImage.Text = "画像を外す"; clearImage.Enabled = logo != null;
                    loading = false;
                    draw();
                };
                Func<Color, Color> pick = c =>
                {
                    using (var d = new ColorDialog { Color = c, FullOpen = true })
                        return d.ShowDialog(f) == DialogResult.OK ? Color.FromArgb(255, d.Color) : c;
                };
                Action changed = () => { if (!loading) load(); };

                preset.SelectedIndexChanged += (s, e) =>
                {
                    if (preset.SelectedIndex < 0) return;
                    var p = QrPresets[preset.SelectedIndex];
                    st.Dot = int.Parse(p[1]); st.Eye = int.Parse(p[2]);
                    st.Fore = Hex(p[3], Color.Black); st.Fore2 = Hex(p[4], Color.Empty); st.Back = Hex(p[5], Color.White); st.EyeColor = Color.Empty;
                    load();
                };
                dot.SelectedIndexChanged += (s, e) => { if (!loading) { st.Dot = dot.SelectedIndex; draw(); } };
                eye.SelectedIndexChanged += (s, e) => { if (!loading) { st.Eye = eye.SelectedIndex; draw(); } };
                fore.Click += (s, e) => { st.Fore = pick(st.Fore); changed(); };
                fore2.Click += (s, e) => { st.Fore2 = pick(st.Fore2.IsEmpty ? st.Fore : st.Fore2); changed(); };
                back.Click += (s, e) => { st.Back = pick(st.Back); changed(); };
                eyeColor.Click += (s, e) => { st.EyeColor = pick(st.EyeColor.IsEmpty ? st.Fore : st.EyeColor); changed(); };
                grad.CheckedChanged += (s, e) => { if (!loading) { st.Fore2 = grad.Checked ? Color.FromArgb(120, 30, 140) : Color.Empty; load(); } };
                eyeSame.CheckedChanged += (s, e) => { if (!loading) { st.EyeColor = eyeSame.Checked ? Color.Empty : st.Fore; load(); } };
                text.TextChanged += (s, e) => { if (!loading) { st.Text = text.Text; draw(); } };
                image.Click += (s, e) =>
                {
                    using (var d = new OpenFileDialog { Filter = "画像|*.png;*.jpg;*.jpeg;*.bmp;*.gif" })
                    {
                        if (d.ShowDialog(f) != DialogResult.OK) return;
                        try
                        {
                            if (new FileInfo(d.FileName).Length > 10 * 1024 * 1024) { warn.Text = "画像が大きすぎます(10MBまで)"; return; }
                            Bitmap next;
                            using (var src = Image.FromFile(d.FileName)) next = new Bitmap(src); // ファイルを開いたままにしない
                            if (logo != null) logo.Dispose();
                            logo = next; st.Logo = next;
                            load();
                        }
                        catch (Exception ex) { Log.Error("qr-logo", ex); warn.Text = "画像を読み込めませんでした"; }
                    }
                };
                clearImage.Click += (s, e) => { st.Logo = null; if (logo != null) { logo.Dispose(); logo = null; } load(); };

                Func<Bitmap> full = () => QrArt.Render(q, st, new[] { 512, 1024, 2048 }[Math.Max(0, size.SelectedIndex)]);
                copy.Click += (s, e) =>
                {
                    try { using (var b = full()) Clipboard.SetImage(b); copy.Text = "コピーしました"; }
                    catch (Exception ex) { Log.Error("qr-copy", ex); warn.Text = "コピーできませんでした"; }
                };
                save.Click += (s, e) =>
                {
                    using (var d = new SaveFileDialog { Filter = "PNG (*.png)|*.png", FileName = "qr.png" })
                    {
                        if (d.ShowDialog(f) != DialogResult.OK) return;
                        try { using (var b = full()) b.Save(d.FileName, ImageFormat.Png); save.Text = "保存しました"; }
                        catch (Exception ex) { MessageBox.Show(f, "保存に失敗しました: " + ex.Message, "MintLite"); }
                    }
                };

                load();
                f.ShowDialog(this);
                SaveQrStyle(st);
                pic.Image = null;
                if (preview != null) preview.Dispose();
                if (logo != null) logo.Dispose();
            }
        }
    }
}
