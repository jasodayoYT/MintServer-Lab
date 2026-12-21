using System;
using System.IO;
using System.Reflection;

namespace MintLite
{
    /// <summary>内部ページ(HTML/CSS/JS)を %AppData%\MintLite\pages に展開する。版が変わったときだけ上書きし、変更されていた古いファイルは .bak に残す。</summary>
    static class PageResources
    {
        public static void EnsureAll()
        {
            try
            {
                Directory.CreateDirectory(Store.PagesDir);
                string stamp = Path.Combine(Store.PagesDir, ".version");
                string ver = UpdateChecker.CurrentVersion;
                bool upgrade = !File.Exists(stamp) || File.ReadAllText(stamp).Trim() != ver;
                var asm = Assembly.GetExecutingAssembly();
                foreach (string name in asm.GetManifestResourceNames())
                {
                    if (!name.StartsWith("pages/", StringComparison.Ordinal)) continue;
                    string dest = Path.Combine(Store.PagesDir, Path.GetFileName(name));
                    if (!upgrade && File.Exists(dest)) continue;
                    byte[] data;
                    using (var s = asm.GetManifestResourceStream(name))
                    using (var ms = new MemoryStream()) { s.CopyTo(ms); data = ms.ToArray(); }
                    if (File.Exists(dest))
                    {
                        byte[] old = File.ReadAllBytes(dest);
                        if (!BytesEqual(old, data)) { try { File.Copy(dest, dest + ".bak", true); } catch { } }
                    }
                    File.WriteAllBytes(dest, data);
                }
                if (upgrade) foreach (string old in new[] { "search.html", "search.js" }) try { File.Delete(Path.Combine(Store.PagesDir, old)); } catch { }
                // 旧版(2.0系)の内部ページのうち、もう使わないものはそのまま残す(.bakではなく無害)
                string fontSrc = Path.Combine(Store.AppDir, "fonts");
                string fontDst = Path.Combine(Store.PagesDir, "fonts");
                if (Directory.Exists(fontSrc))
                {
                    Directory.CreateDirectory(fontDst);
                    foreach (string f in Directory.GetFiles(fontSrc))
                    {
                        string d = Path.Combine(fontDst, Path.GetFileName(f));
                        if (upgrade || !File.Exists(d)) File.Copy(f, d, true);
                    }
                }
                File.WriteAllText(stamp, ver);
            }
            catch { }
        }

        static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
