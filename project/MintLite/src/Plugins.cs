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
        // 2.4.0 追加(どれも省略できる。apiVersion を書くと API プラグインになる)
        public int apiVersion = 0;
        public string[] permissions = Array.Empty<string>();
        public PluginSetting[] settings = Array.Empty<PluginSetting>();
        public string[] optionalPermissions = Array.Empty<string>(); // 2.8.0: permissions.request で後から許可を求める権限
        public string background = "";
        public int quotaKb = 0;
        public string author = "";
        public string license = "";
        public string icon = "";
        // 2.9.0: ツールバーボタンと独自の設定画面
        public PluginAction action;
        public string settingsPage = "";
        public string settingsScript = "";
    }

    public class PluginAction { public string title = ""; public string icon = ""; }

    public class LoadedPlugin
    {
        public PluginManifest Manifest;
        public string Dir;
        public string CombinedCss;
        public string CombinedJs;
        public Regex[] MatchRegexes;
        public string BackgroundJs;
        public string SettingsJs;
        public string Error = "";
        public bool IsApi { get { return Manifest.apiVersion > 0; } }
    }

    static class Plugins
    {
        public const int ApiVersion = 1;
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
                        // API プラグインのIDは保存ファイル名になるので厳しく確認し、重複も拒否する
                        if (mf.apiVersion > 0 && (!PluginData.IsValidId(mf.id) || next.Exists(x => string.Equals(x.Manifest.id, mf.id, StringComparison.OrdinalIgnoreCase))))
                        {
                            PluginData.AddLog(Path.GetFileName(dir), "ERROR", "manifest", "INVALID_ID", "IDが不正か重複しています");
                            continue;
                        }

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
                    catch (Exception ex)
                    {
                        Log.Error("plugin-manifest", ex);
                        PluginData.AddLog(Path.GetFileName(dir), "ERROR", "manifest", ex.GetType().Name, "manifest.json を読めません");
                    }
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
                if (p.IsApi && !string.IsNullOrEmpty(p.Manifest.settingsScript))
                    p.SettingsJs = ReadFiles(p.Dir, new[] { p.Manifest.settingsScript }, true, ref total);
                if (p.IsApi && !string.IsNullOrEmpty(p.Manifest.background))
                    p.BackgroundJs = ReadFiles(p.Dir, new[] { p.Manifest.background }, true, ref total);
            }
            catch (Exception ex) { p.CombinedCss = p.CombinedJs = p.BackgroundJs = p.SettingsJs = null; p.Error = "ファイルを読めません"; Log.Error("plugin-content", ex); }
        }

        public static bool Toggle(string id, bool enabled)
        {
            var p = List.Find(x => x.Manifest.id == id);
            if (p == null) return false;
            p.Manifest.enabled = enabled;
            if (enabled) LoadContent(p); else p.CombinedCss = p.CombinedJs = p.BackgroundJs = p.SettingsJs = null;
            try
            {
                string mfPath = Path.Combine(p.Dir, "manifest.json");
                // enabled だけを書き換え、利用者が書いた他の項目はそのまま残す
                var raw = (Dictionary<string, object>)Store.J.DeserializeObject(File.ReadAllText(mfPath, Encoding.UTF8));
                raw["enabled"] = enabled;
                File.WriteAllText(mfPath, Store.J.Serialize(raw), new UTF8Encoding(false));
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

        public const string PageSuffix = ".mintplugin.example";

        /// <summary>プラグインの設定画面の URL ならそのプラグインの ID、それ以外は null</summary>
        public static string PageId(string url)
        {
            Uri u;
            if (!Uri.TryCreate(url ?? "", UriKind.Absolute, out u) || u.Scheme != "https" || !u.Host.EndsWith(PageSuffix, StringComparison.OrdinalIgnoreCase)) return null;
            return u.Host.Substring(0, u.Host.Length - PageSuffix.Length);
        }

        /// <summary>設定画面の URL。画面が無いか、ID がホスト名に使えない場合は null。</summary>
        public static string PageUrl(LoadedPlugin p)
        {
            string page = p.Manifest.settingsPage;
            if (!p.IsApi || string.IsNullOrEmpty(page) || !Regex.IsMatch(p.Manifest.id, "^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?$")) return null;
            string full = SafePath(p.Dir, page);
            return full != null && File.Exists(full) ? "https://" + p.Manifest.id + PageSuffix + "/" + page.Replace('\\', '/') : null;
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

        public static bool Matches(LoadedPlugin p, string url)
        {
            return !string.IsNullOrEmpty(url) && url.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                && !url.StartsWith("https://mint.example/", StringComparison.OrdinalIgnoreCase) && PageId(url) == null && IsMatch(p, url);
        }

        public static void CreateApiSample()
        {
            string dir = Path.Combine(Store.PluginsDir, "sample-api-counter");
            if (Directory.Exists(dir)) { Load(); return; } // 利用者が編集した内容は上書きしない
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "manifest.json"), @"{
  ""id"": ""sample-api-counter"",
  ""name"": ""サンプル: 表示回数カウンター(API)"",
  ""version"": ""1.0.0"",
  ""description"": ""ページを開いた回数を数えて左下に表示します。設定・保存・background・通知の例です。"",
  ""apiVersion"": 1,
  ""enabled"": false,
  ""matches"": [""*://*/*""],
  ""js"": [""content.js""],
  ""background"": ""background.js"",
  ""permissions"": [""storage"", ""notifications""],
  ""settings"": [
    { ""key"": ""show"", ""label"": ""回数を表示する"", ""type"": ""toggle"", ""default"": true },
    { ""key"": ""every"", ""label"": ""何回ごとに通知するか(0で通知しない)"", ""type"": ""number"", ""default"": 0, ""min"": 0, ""max"": 1000 }
  ]
}
", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir, "content.js"), @"mint.runtime.sendMessage({ type: 'visit' }).then(async function (count) {
  if (!(await mint.settings.get('show'))) return;
  var box = document.createElement('div');
  box.textContent = '表示 ' + count + ' 回';
  box.style.cssText = 'position:fixed;left:8px;bottom:8px;z-index:2147483647;background:#222;color:#fff;padding:4px 10px;border-radius:8px;font:12px sans-serif';
  document.documentElement.appendChild(box);
  mint.plugin.onUnload(function () { box.remove(); });
});
", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir, "background.js"), @"mint.runtime.onMessage(async function (message) {
  if (!message || message.type !== 'visit') return;
  var data = await mint.storage.local.get('count');
  var count = (data.count || 0) + 1;
  await mint.storage.local.set({ count: count });
  var every = await mint.settings.get('every');
  if (every > 0 && count % every === 0) await mint.notifications.show({ title: 'カウンター', message: count + ' 回になりました' });
  return count;
});
", new UTF8Encoding(false));
            Load();
        }

        public static string BuildInjectionScript(string url)
        {
            if (string.IsNullOrEmpty(url) || url.StartsWith("https://mint.example/", StringComparison.OrdinalIgnoreCase) || PageId(url) != null)
                return null;

            StringBuilder sb = null;
            foreach (var p in List)
            {
                if (p.IsApi || !IsMatch(p, url)) continue; // API プラグインは隔離ワールドで動かす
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
