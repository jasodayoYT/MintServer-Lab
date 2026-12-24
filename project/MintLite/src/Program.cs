using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace MintLite
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            // CI用の自己テスト(画面を出さない)。結果はファイルに書く。秘密(Webhook等)は出力しない。
            if (args.Length > 0 && args[0].StartsWith("--selftest-", StringComparison.Ordinal))
                return SelfTest.Run(args);

            // 前回の起動で使ったコードを覚えておき、次の起動では別のCPUコアで先に準備する
            try
            {
                string profile = Path.Combine(Store.Dir, "jit");
                Directory.CreateDirectory(profile);
                System.Runtime.ProfileOptimization.SetProfileRoot(profile);
                System.Runtime.ProfileOptimization.StartProfile("startup.profile");
            }
            catch (Exception ex) { MintLite.Log.Error("jit-profile", ex); }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try { CoreWebView2Environment.GetAvailableBrowserVersionString(); }
            catch (Exception ex) when (!(ex is WebView2RuntimeNotFoundException))
            {
                MessageBox.Show("WebView2 の読み込みに失敗しました(ランタイムは見つかっている可能性があります)。\n\n" + ex.GetType().Name + ": " + ex.Message, "Tsubame", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
            catch
            {
                if (MessageBox.Show("WebView2 ランタイムが見つかりません。\n配布ページを開きますか？\n(Windows 11 には最初から入っています)", "Tsubame", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    Process.Start("https://developer.microsoft.com/microsoft-edge/webview2/");
                return 1;
            }

            bool inPrivate = false;
            string url = null;
            foreach (var a in args)
            {
                if (string.Equals(a, "--inprivate", StringComparison.OrdinalIgnoreCase)) inPrivate = true;
                else if (url == null && !a.StartsWith("-")) url = SingleInstance.ExternalUrl(a) ?? a;
            }
            // リンクを開くために呼ばれて、すでに起動していれば、そのウィンドウに渡して終わる
            if (!inPrivate && url != null && SingleInstance.ExternalUrl(url) != null && SingleInstance.TrySend(url)) return 0;
            Application.Run(new MainForm(url, inPrivate));
            return 0;
        }
    }

    static class SelfTest
    {
        static readonly StringBuilder Log = new StringBuilder();
        static bool failed;
        static void Check(string name, bool ok, string detail = null)
        {
            if (!ok) failed = true;
            Log.AppendLine((ok ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : " : " + detail));
        }

        public static int Run(string[] args)
        {
            string mode = args[0];
            string outFile = args.Length > 1 ? args[1] : "selftest.txt";
            try { RunAsync(mode, args).GetAwaiter().GetResult(); }
            catch (Exception ex) { Check(mode, false, ex.GetType().Name + ": " + ex.Message); }
            File.WriteAllText(outFile, Log.ToString(), new UTF8Encoding(false));
            return failed ? 1 : 0;
        }

        static async Task RunAsync(string mode, string[] args)
        {
            string repo = Settings.UpdateRepo;
            string prefix = Settings.UpdateTag;
            if (mode == "--selftest-settings")
            {
                var s = new Settings { Search = "", NewTabUrl = "", NewTabMode = "custom" };
                bool changed = s.Repair();
                Check("repair changed", changed);
                Check("search restored", s.Search == Settings.DefaultSearch, s.Search);
                Check("newtab restored", s.NewTabUrl == Settings.DefaultNewTab, s.NewTabUrl);
                Check("build search", s.BuildSearchUrl("猫 犬&x") == "https://www.google.com/search?q=" + Uri.EscapeDataString("猫 犬&x"));
                var s2 = new Settings { Search = "https://example.com/?q={0}", ThemeMode = "dark" };
                s2.Repair();
                Check("valid search kept", s2.Search == "https://example.com/?q={0}");
                var s3 = new Settings { Search = "notaurl{0}" };
                s3.Repair();
                Check("invalid search reset", s3.Search == Settings.DefaultSearch);
                var s4 = new Settings(); s4.WebhookPlain = "https://discord.com/api/webhooks/1/abc";
                Check("webhook dpapi roundtrip", s4.DiscordWebhook.StartsWith("dpapi:") && s4.WebhookPlain == "https://discord.com/api/webhooks/1/abc");
                Check("webhook not plain", !s4.DiscordWebhook.Contains("discord.com"));
                Version v;
                Check("parse tag", UpdateChecker.TryParseVersion("mintlite-v2.1.0", "mintlite-v", out v) && v == new Version(2, 1, 0));
                Check("ignore other tag", !UpdateChecker.TryParseVersion("2026xmas-v2.1.0", "mintlite-v", out v));
                Check("sha parse", Updater.ParseSha("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef  MintLite-2.1.0.zip", "MintLite-2.1.0.zip") != null);
                string dir = Path.Combine(Path.GetTempPath(), "mintplugin");
                Check("plugin path inside", Plugins.SafePath(dir, "a/b.js") != null);
                Check("plugin path ../ rejected", Plugins.SafePath(dir, "../x.js") == null && Plugins.SafePath(dir, "a/../../x.js") == null);
                Check("plugin path absolute rejected", Plugins.SafePath(dir, "C:/x.js") == null && Plugins.SafePath(dir, "/x.js") == null);
                // 2.6.0: 本人確認の API が呼べること(画面は出さない)と、ブックマークの読み込み
                try { Check("windows hello api : " + WinAuth.Probe(), true); }
                catch (System.Exception ex) { Check("windows hello api : " + ex.GetType().Name, false); }
                var imported = MainForm.ParseBookmarkHtml("<DT><A HREF=\"https://a.example/?q=1&amp;r=2\" ADD_DATE=\"1\">A &amp; B</A><DT><A HREF=\"javascript:alert(1)\">x</A>");
                Check("bookmark import", imported.Count == 1 && imported[0].Title == "A & B" && imported[0].Url == "https://a.example/?q=1&r=2");
                // プラグインのデータ分離・容量・権限・ログの秘匿
                PluginData.DeleteData("selftest-a"); PluginData.DeleteData("selftest-b");
                PluginData.StorageSet("selftest-a", new System.Collections.Generic.Dictionary<string, object> { { "k", "v" } }, 1);
                var other = (System.Collections.Generic.Dictionary<string, object>)PluginData.StorageGet("selftest-b", null);
                Check("plugin storage isolated", other.Count == 0 && PluginData.StorageBytes("selftest-a") > 0);
                bool quota = false;
                try { PluginData.StorageSet("selftest-a", new System.Collections.Generic.Dictionary<string, object> { { "big", new string('x', 4000) } }, 1); }
                catch (PluginError ex) { quota = ex.Code == "QUOTA_EXCEEDED"; }
                Check("plugin storage quota", quota);
                string calc;
                Check("omnibox calculator", MainForm.TryCalculate("1+2*3", out calc) && calc == "7" && MainForm.TryCalculate("(2+3)^2/5", out calc) && calc == "5");
                Check("omnibox calculator ignores dates and addresses", !MainForm.TryCalculate("2026-12-24", out calc) && !MainForm.TryCalculate("192.168.0.1", out calc) && !MainForm.TryCalculate("1+", out calc));
                var qr = QrCode.Encode("https://e.jp/");
                Check("qr code size and finder pattern", qr != null && qr.GetLength(0) == 21 && qr[0, 0] && !qr[1, 1] && qr[3, 3] && QrCode.Encode(new string('a', 3000)) == null);
                Check("plugin page url", Plugins.PageId("https://page-stats.mintplugin.example/settings.html") == "page-stats" && Plugins.PageId("https://mint.example/settings.html") == null && Plugins.PageId("https://a.mintplugin.example.example.com/") == null);
                var good = "[{\"id\":\"a\",\"files\":[{\"path\":\"manifest.json\",\"sha256\":\"" + new string('0', 64) + "\"}]}]";
                Check("plugin catalog rejects unsafe paths", PluginCatalog.Parse(good).Count == 1 && PluginCatalog.Parse(good.Replace("manifest.json", "../manifest.json")).Count == 0);
                Check("plugin id rejects path", !PluginData.IsValidId("../x") && !PluginData.IsValidId("a\\b") && !PluginData.IsValidId("..") && PluginData.IsValidId("my.plugin-1"));
                var schema = new[] { new PluginSetting { key = "n", type = "number", @default = 5, min = 1, max = 10 } };
                PluginData.SetSetting("selftest-a", schema, "n", 99);
                Check("plugin setting clamped", System.Convert.ToDouble(PluginData.Settings("selftest-a", schema)["n"]) == 10);
                Check("plugin permission not granted by default", PluginData.Granted("selftest-b").Count == 0 && !PluginData.HasGrantRecord("selftest-b"));
                string red = PluginData.Redact("GET https://a.example/x?token=abc token: abcdef Cookie=zzz");
                Check("plugin log redacted", red.IndexOf("abc") < 0 && red.IndexOf("zzz") < 0 && red.IndexOf("http") < 0);
                PluginData.DeleteData("selftest-a");
                Check("host extraction with URL credentials", Blocker.ExtractHost("https://user:pass@example.com:443/path") == "example.com");
                Check("host extraction with IPv6 address", Blocker.ExtractHost("https://[2001:db8::1]:443/path") == "[2001:db8::1]");
                var oldPerfSettings = new Settings { Ver = 8, LightMode = true, JsSizeFirst = true };
                Check("legacy performance settings migrate", MainForm.MigratePerformanceSettings(oldPerfSettings) && oldPerfSettings.Ver == 9 && !oldPerfSettings.JsSizeFirst);
                var defaultBrowserArgs = MainForm.BuildBrowserArgs(new Settings());
                Check("default JavaScript mode favors responsiveness", defaultBrowserArgs.IndexOf("--optimize-for-size", StringComparison.Ordinal) < 0);
                Check("audio MSE buffer keeps Chromium default", defaultBrowserArgs.IndexOf("--mse-audio-buffer-size-limit-mb", StringComparison.Ordinal) < 0);
                Check("video MSE buffer remains limited", defaultBrowserArgs.IndexOf("--mse-video-buffer-size-limit-mb=96", StringComparison.Ordinal) >= 0);
                Check("old internal url moves", Settings.MoveInternalUrl("https://mint." + "local/settings.html#perf") == "https://mint.example/settings.html#perf");
                Check("web url is unchanged", Settings.MoveInternalUrl("https://example.org/") == "https://example.org/");
                Check("external link accepted", SingleInstance.ExternalUrl("https://example.org/a b") == "https://example.org/a%20b");
                Check("external script link refused", SingleInstance.ExternalUrl("javascript:alert(1)") == null && SingleInstance.ExternalUrl("mint://settings") == null && SingleInstance.ExternalUrl("--inprivate") == null);
                Check("external network file refused", SingleInstance.ExternalUrl(@"\\server\share\a.html") == null);
                string dup = Path.Combine(Path.GetTempPath(), "tsubame-unique.txt");
                File.WriteAllText(dup, "x");
                Check("download does not overwrite", MainForm.UniquePath(dup) != dup);
                File.Delete(dup);
                // Windows への登録(CI の使い捨て環境で、登録して元に戻す)
                if (Environment.GetEnvironmentVariable("CI") == "true")
                {
                    WindowsIntegration.SetStartup(true);
                    Check("startup registered", WindowsIntegration.StartupRegistered);
                    WindowsIntegration.SetStartup(false);
                    Check("startup removed", !WindowsIntegration.StartupRegistered);
                    WindowsIntegration.RegisterBrowser();
                    Check("browser registered", WindowsIntegration.BrowserRegistered);
                    WindowsIntegration.UnregisterBrowser();
                    Check("browser unregistered", !WindowsIntegration.BrowserRegistered);
                }
                Check("Spotify player tab is kept alive", MainForm.IsSpotifyProtectedHost("open.spotify.com"));
                Check("Spotify player subdomain is kept alive", MainForm.IsSpotifyProtectedHost("player.open.spotify.com"));
                Check("Spotify account tab is kept alive", MainForm.IsSpotifyProtectedHost("accounts.spotify.com"));
                Check("Spotify host matching is case insensitive", MainForm.IsSpotifyProtectedHost("OPEN.SPOTIFY.COM"));
                Check("unrelated sites remain eligible for suspension", !MainForm.IsSpotifyProtectedHost("example.org"));
                Check("lookalike Spotify host is not protected", !MainForm.IsSpotifyProtectedHost("evilopen.spotify.com"));

                Blocker.Load();
                for (int i = 0; i < 2; i++) // 2回目はキャッシュからの判定
                {
                    Check("block ad domain " + i, Blocker.IsBlocked("https://ad.doubleclick.net/x", "example.com"));
                    Check("allow normal " + i, !Blocker.IsBlocked("https://example.org/app.js", "example.com"));
                    Check("allow login " + i, !Blocker.IsBlocked("https://accounts.google.com/signin", "example.com"));
                }

                // Spotify のWeb Playerが使う通信先が、ユーザーのブロックリストにあっても
                // プレイヤー上では許可し、それ以外のサイトでは従来どおりブロックする。
                string blocklistPath = Path.Combine(Store.Dir, "blocklist.txt");
                bool hadBlocklist = File.Exists(blocklistPath);
                string oldBlocklist = hadBlocklist ? File.ReadAllText(blocklistPath, Encoding.UTF8) : null;
                try
                {
                    File.WriteAllText(blocklistPath,
                        string.Join(Environment.NewLine, new[] { "spotify.com", "scdn.co", "spotifycdn.com", "spotifycdn.net", "akamaized.net", "ads.example.test" }) + Environment.NewLine,
                        new UTF8Encoding(false));
                    Blocker.Load();
                    Check("Spotify API allowed on Web Player", !Blocker.IsBlocked("https://api.spotify.com/v1/me", "open.spotify.com"));
                    Check("Spotify auth allowed on Web Player", !Blocker.IsBlocked("https://accounts.spotify.com/authorize", "open.spotify.com"));
                    Check("Spotify player API allowed on Web Player", !Blocker.IsBlocked("https://spclient.wg.spotify.com/metadata/4", "open.spotify.com"));
                    Check("Spotify audio CDN allowed on Web Player", !Blocker.IsBlocked("https://audio-fa.scdn.co/audio/track", "open.spotify.com"));
                    Check("Spotify CDN allowed on Web Player", !Blocker.IsBlocked("https://open.spotifycdn.com/assets/player.js", "open.spotify.com"));
                    Check("Spotify audio Akamai host allowed on Web Player", !Blocker.IsBlocked("https://audio-ak-spotify-com.akamaized.net/audio/track", "open.spotify.com"));
                    Check("Spotify heads Akamai host allowed on Web Player", !Blocker.IsBlocked("https://heads4-ak-spotify-com.akamaized.net/audio/track", "open.spotify.com"));
                    Check("unrelated Akamai host remains blocked", Blocker.IsBlocked("https://unrelated.akamaized.net/resource", "open.spotify.com"));
                    Check("Spotify CDN remains blockable on other sites", Blocker.IsBlocked("https://audio-ak-spotify-com.akamaized.net/audio/track", "example.org"));
                    Check("unrelated ads remain blocked on Spotify", Blocker.IsBlocked("https://ads.example.test/ad.js", "open.spotify.com"));
                }
                finally
                {
                    if (hadBlocklist) File.WriteAllText(blocklistPath, oldBlocklist ?? "", Encoding.UTF8);
                    else if (File.Exists(blocklistPath)) File.Delete(blocklistPath);
                    Blocker.Load();
                }
            }
            else if (mode == "--selftest-translate")
            {
                var src = new[] { "Hello world", "Good morning, how are you?", "This is a simple test of the translation engine." };
                var res = await Translator.TranslateTextsAsync(src, "ja");
                Check("translate count", res.Length == 3);
                for (int i = 0; i < res.Length; i++)
                    Check("translate[" + i + "] japanese", res[i] != null && res[i].Any(c => c >= 0x3040 && c <= 0x9FFF), res[i]);
                var many = Enumerable.Range(0, 40).Select(i => "Item number " + i + " is here").ToArray();
                var r2 = await Translator.TranslateTextsAsync(many, "ja");
                int okc = r2.Count(x => x != null && x.Any(c => c >= 0x3040 && c <= 0x9FFF));
                Check("translate 40 items", okc >= 38, okc + "/40");
                var sug = await MainForm.GoogleSuggestAsync("minecraft");
                Check("google suggest", sug.Count > 0, sug.Count + " items");
            }
            else if (mode == "--selftest-update")
            {
                UpdateChecker.Token = Environment.GetEnvironmentVariable("MINTLITE_GH_TOKEN") ?? "";
                Log.AppendLine("  token used: " + (UpdateChecker.Token.Length > 0));
                var r = await UpdateChecker.GetLatestAsync(repo, prefix);
                Check("latest release found", r != null);
                if (r != null)
                {
                    Log.AppendLine("  tag=" + r.Tag + " version=" + r.Version + " asset=" + r.AssetName + " size=" + r.AssetSize);
                    Check("has zip asset", !string.IsNullOrEmpty(r.AssetUrl));
                    Check("has sha256 asset", !string.IsNullOrEmpty(r.ShaUrl));
                    Check("2.3.0 sees latest update", UpdateChecker.IsNewer(r, prefix, "2.3.0"));
                    Check("same version no update", !UpdateChecker.IsNewer(r, prefix, r.Version));
                    string dir = Environment.GetEnvironmentVariable("MINTLITE_SELFTEST_DIR");
                    if (args.Length > 2 && args[2] == "download")
                    {
                        string zip = await Updater.DownloadAsync(r, null);
                        Check("download + sha256", File.Exists(zip), Path.GetFileName(zip));
                        string src = Updater.Extract(zip);
                        Check("extract has exe", File.Exists(Path.Combine(src, "MintLite.exe")));
                        Check("extract has fonts", Directory.Exists(Path.Combine(src, "fonts")));
                    }
                }
            }
            else if (mode == "--selftest-discord")
            {
                string hook = Environment.GetEnvironmentVariable("DISCORD_WEBHOOK_URL");
                string title = Environment.GetEnvironmentVariable("MINTLITE_TITLE") ?? "Tsubame リリース通知テスト";
                string body = Environment.GetEnvironmentVariable("MINTLITE_BODY") ?? "GitHub Actions からの送信テストです。";
                string link = Environment.GetEnvironmentVariable("MINTLITE_URL") ?? "https://github.com/" + repo;
                if (string.IsNullOrWhiteSpace(hook)) { Check("discord webhook provided", false, "DISCORD_WEBHOOK_URL が空です"); return; }
                bool ok = await UpdateChecker.SendDiscordEmbedAsync(hook, title, body, link);
                Check("discord embed sent", ok);
            }
            else Check("unknown mode", false, mode);
        }
    }
}
