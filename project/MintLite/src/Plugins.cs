using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace MintLite
{
    public class PluginManifest
    {
        public string id = "";
        public string name = "";
        public string version = "1.0.0";
        public string description = "";
        public bool enabled = true;
        public string[] matches = new[] { "*://*/*" };
        public string[] js = Array.Empty<string>();
        public string[] css = Array.Empty<string>();
    }

    public class LoadedPlugin
    {
        public PluginManifest Manifest;
        public string Dir;
        public string CombinedCss;
        public string CombinedJs;
        public Regex[] MatchRegexes;
    }

    static class Plugins
    {
        public static readonly List<LoadedPlugin> List = new List<LoadedPlugin>();

        public static void EnsureDir()
        {
            try { Directory.CreateDirectory(Store.PluginsDir); } catch { }
        }

        public static void Load()
        {
            EnsureDir();
            var next = new List<LoadedPlugin>();
            try
            {
                foreach (var dir in Directory.GetDirectories(Store.PluginsDir))
                {
                    string mfPath = Path.Combine(dir, "manifest.json");
                    if (!File.Exists(mfPath)) continue;
                    try
                    {
                        var mf = Store.J.Deserialize<PluginManifest>(File.ReadAllText(mfPath, Encoding.UTF8));
                        if (mf == null) continue;
                        if (string.IsNullOrEmpty(mf.id)) mf.id = Path.GetFileName(dir);
                        if (string.IsNullOrEmpty(mf.name)) mf.name = mf.id;

                        var regs = new List<Regex>();
                        if (mf.matches != null)
                        {
                            foreach (var pat in mf.matches)
                            {
                                if (string.IsNullOrWhiteSpace(pat)) continue;
                                if (pat == "<all_urls>" || pat == "*://*/*") { regs.Add(null); continue; }
                                string rx = "^" + Regex.Escape(pat).Replace("\\*", ".*") + "$";
                                regs.Add(new Regex(rx, RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100)));
                            }
                        }

                        var lp = new LoadedPlugin { Manifest = mf, Dir = dir, MatchRegexes = regs.ToArray() };
                        if (mf.enabled) LoadContent(lp); // 無効なプラグインは manifest だけを持つ
                        next.Add(lp);
                    }
                    catch (Exception ex) { Log.Error("plugin-manifest", ex); }
                }
            }
            catch (Exception ex) { Log.Error("plugins", ex); }
            List.Clear();
            List.AddRange(next);
        }

        const long MaxFileBytes = 2 * 1024 * 1024, MaxTotalBytes = 6 * 1024 * 1024;

        /// <summary>プラグインのフォルダの中にあるファイルだけを返す(../ や絶対パスは拒否)</summary>
        public static string SafePath(string dir, string rel)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(rel)) return null;
                rel = rel.Replace('/', Path.DirectorySeparatorChar);
                if (Path.IsPathRooted(rel) || rel.IndexOf(':') >= 0) return null;
                string root = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string full = Path.GetFullPath(Path.Combine(root, rel));
                return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full : null;
            }
            catch (Exception) { return null; }
        }

        static string ReadFiles(string dir, string[] files, bool wrapJs, ref long total)
        {
            var sb = new StringBuilder();
            foreach (var rel in files ?? Array.Empty<string>())
            {
                string fp = SafePath(dir, rel);
                if (fp == null || !File.Exists(fp)) continue;
                long size = new FileInfo(fp).Length;
                if (size > MaxFileBytes || total + size > MaxTotalBytes) continue; // 大きすぎるファイルは読まない
                total += size;
                if (wrapJs) sb.AppendLine("(function(){try{");
                sb.AppendLine(File.ReadAllText(fp, Encoding.UTF8));
                if (wrapJs) sb.AppendLine("}catch(e){console.warn('MintPlugin error:',e);}})();");
            }
            return sb.ToString();
        }

        static void LoadContent(LoadedPlugin p)
        {
            try
            {
                long total = 0;
                p.CombinedCss = ReadFiles(p.Dir, p.Manifest.css, false, ref total);
                p.CombinedJs = ReadFiles(p.Dir, p.Manifest.js, true, ref total);
            }
            catch (Exception ex) { p.CombinedCss = p.CombinedJs = null; Log.Error("plugin-content", ex); }
        }

        public static bool Toggle(string id, bool enabled)
        {
            var p = List.Find(x => x.Manifest.id == id);
            if (p == null) return false;
            p.Manifest.enabled = enabled;
            if (enabled) LoadContent(p); else p.CombinedCss = p.CombinedJs = null;
            try
            {
                string mfPath = Path.Combine(p.Dir, "manifest.json");
                File.WriteAllText(mfPath, Store.J.Serialize(p.Manifest), Encoding.UTF8);
                return true;
            }
            catch { return false; }
        }

        public static string CreateSamplePlugin()
        {
            EnsureDir();
            string dir = Path.Combine(Store.PluginsDir, "sample-reading-bar");
            Directory.CreateDirectory(dir);
            var mf = new PluginManifest
            {
                id = "sample-reading-bar",
                name = "サンプル: 読了プログレスバー",
                version = "1.0.0",
                description = "ページ上部にスクロール進捗バーを表示するサンプルプラグインです。",
                enabled = true,
                matches = new[] { "*://*/*" },
                css = new[] { "style.css" },
                js = new[] { "content.js" }
            };
            File.WriteAllText(Path.Combine(dir, "manifest.json"),
                "{\r\n  \"id\": \"sample-reading-bar\",\r\n  \"name\": \"サンプル: 読了プログレスバー\",\r\n  \"version\": \"1.0.0\",\r\n  \"description\": \"ページ上部にスクロール進捗バーを表示するサンプルプラグインです。\",\r\n  \"enabled\": true,\r\n  \"matches\": [\"*://*/*\"],\r\n  \"css\": [\"style.css\"],\r\n  \"js\": [\"content.js\"]\r\n}\r\n",
                Encoding.UTF8);
            File.WriteAllText(Path.Combine(dir, "style.css"),
                "#mint-read-progress{position:fixed;top:0;left:0;height:3px;width:0;background:#1a73e8;z-index:2147483647;pointer-events:none;transition:width 0.08s linear;}\r\n",
                Encoding.UTF8);
            File.WriteAllText(Path.Combine(dir, "content.js"),
                "if(!document.getElementById('mint-read-progress')){\n" +
                "  var bar=document.createElement('div');bar.id='mint-read-progress';\n" +
                "  document.documentElement.appendChild(bar);\n" +
                "  window.addEventListener('scroll',function(){\n" +
                "    var h=document.documentElement.scrollHeight-window.innerHeight;\n" +
                "    bar.style.width=(h>0?(window.scrollY/h*100):0)+'%';\n" +
                "  },{passive:true});\n" +
                "}\n",
                Encoding.UTF8);
            Load();
            return dir;
        }

        static bool IsMatch(LoadedPlugin p, string url)
        {
            if (!p.Manifest.enabled || p.MatchRegexes == null || p.MatchRegexes.Length == 0) return false;
            for (int i = 0; i < p.MatchRegexes.Length; i++)
            {
                var r = p.MatchRegexes[i];
                if (r == null) return true;
                try { if (r.IsMatch(url)) return true; } catch (RegexMatchTimeoutException) { }
            }
            return false;
        }

        public static string BuildInjectionScript(string url)
        {
            if (string.IsNullOrEmpty(url) || url.StartsWith("https://mint.local/", StringComparison.OrdinalIgnoreCase))
                return null;

            StringBuilder sb = null;
            foreach (var p in List)
            {
                if (!IsMatch(p, url)) continue;
                if (sb == null) sb = new StringBuilder();
                if (!string.IsNullOrEmpty(p.CombinedCss))
                {
                    sb.Append("(function(){var s=document.createElement('style');s.textContent=");
                    sb.Append(Store.J.Serialize(p.CombinedCss));
                    sb.Append(";(document.head||document.documentElement).appendChild(s);})();\n");
                }
                if (!string.IsNullOrEmpty(p.CombinedJs))
                    sb.AppendLine(p.CombinedJs);
            }
            return sb != null ? sb.ToString() : null;
        }
    }
}
