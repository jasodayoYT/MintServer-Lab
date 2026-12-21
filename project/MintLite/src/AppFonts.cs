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
            try
            {
                bool fluent = false, mdl2 = false;
                using (var ifc = new InstalledFontCollection())
                    foreach (var ff in ifc.Families)
                    {
                        if (ff.Name == "Segoe Fluent Icons") fluent = true;
                        else if (ff.Name == "Segoe MDL2 Assets") mdl2 = true;
                    }
                iconFamily = fluent ? "Segoe Fluent Icons" : (mdl2 ? "Segoe MDL2 Assets" : null);
            }
            catch { iconFamily = null; }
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
