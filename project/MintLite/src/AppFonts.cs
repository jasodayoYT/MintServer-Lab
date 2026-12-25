using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.IO;

namespace MintLite
{
    /// <summary>丸ゴシック(Zen Maru Gothic / OFL)を同梱。なければ Yu Gothic UI。アイコンは Segoe Fluent / MDL2。</summary>
    static class AppFonts
    {
        static PrivateFontCollection pfc;
        static FontFamily family;
        static string iconFamily;
        static readonly Dictionary<string, Font> cache = new Dictionary<string, Font>();

        static AppFonts()
        {
            try
            {
                string f = Path.Combine(Store.AppDir, "fonts", "ZenMaruGothic-Medium.ttf");
                if (File.Exists(f))
                {
                    pfc = new PrivateFontCollection();
                    pfc.AddFontFile(f);
                    if (pfc.Families.Length > 0) family = pfc.Families[0];
                }
            }
            catch { family = null; }
            // PC の全フォントを一覧にすると時間がかかるので、使う2つの名前だけ調べる
            iconFamily = Installed("Segoe Fluent Icons") ? "Segoe Fluent Icons" : Installed("Segoe MDL2 Assets") ? "Segoe MDL2 Assets" : null;
        }

        static bool Installed(string name)
        {
            try { using (new FontFamily(name)) return true; }
            catch (ArgumentException) { return false; }
        }

        public static bool HasIcons { get { return iconFamily != null; } }
        public static bool HasRounded { get { return family != null; } }

        public static Font UI(float size, FontStyle style = FontStyle.Regular)
        {
            string key = "u" + size + "/" + (int)style;
            Font f;
            lock (cache)
            {
                if (cache.TryGetValue(key, out f)) return f;
                try { f = family != null ? new Font(family, size, FontStyle.Regular, GraphicsUnit.Point) : new Font("Yu Gothic UI", size, style); }
                catch { f = new Font("Yu Gothic UI", size, style); }
                cache[key] = f;
            }
            return f;
        }

        public static Font Icon(float size)
        {
            string key = "i" + size;
            Font f;
            lock (cache)
            {
                if (cache.TryGetValue(key, out f)) return f;
                try { f = new Font(iconFamily ?? "Segoe UI Symbol", size, FontStyle.Regular, GraphicsUnit.Point); }
                catch { f = new Font("Segoe UI Symbol", size); }
                cache[key] = f;
            }
            return f;
        }
    }
}
