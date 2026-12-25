using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace MintLite
{
    public class SessionTab { public string Url; public string Title; public bool Pinned; public string Group; public int GroupColor; public bool Folded; }
    public class Workspace { public string Name; public List<SessionTab> Tabs = new List<SessionTab>(); }
    public class Bookmark { public string Title; public string Url; }
    public class HistoryItem { public string Title; public string Url; public string Time; }
    public class SitePermission { public string Origin; public string Kind; public bool Allow; }
    public class DownloadItem { public string FileName; public string Path; public string Url; public string State; public long Received; public long Total; public string Time; public int Id; }
    public class AccountRecord { public string Email; public string Name; public string Salt; public string Hash; public string Created; }
    public class VaultEntry { public string Site; public string Username; public string EncryptedPassword; public string Updated; }

    public class Settings
    {
        public const string DefaultSearch = "https://www.google.com/search?q={0}";
        public const string DefaultNewTab = "https://mint.example/newtab.html";

        public int Ver = 10;
        public string Search = DefaultSearch;
        public string Home = DefaultNewTab;
        public string NewTabMode = "mint"; // "mint" | "custom" | "blank"
        public string NewTabUrl = DefaultNewTab;
        public string Theme = "chrome";    // 旧: "chrome" | "mint" | "dark" | "nord"
        public string ThemeMode = "system"; // "light" | "dark" | "system"
        public bool VerticalTabs = false;
        public bool VerticalNarrow = false;
        public string Workspace = "";        // 使用中のワークスペース名
        public int QrDot = 0, QrEye = 0;     // QRコードの見た目
        public string QrFore = "000000", QrFore2 = "", QrEyeColor = "", QrBack = "FFFFFF", QrText = "";
        public bool ShowHomeButton = true;
        public bool Animations = true;
        public string NewTabBackground = ""; // PagesDir に置いた画像のファイル名
        public int BackgroundDim = 30;       // 背景を暗くする割合(%)
        public bool ShowBookmarksBar = false;
        public bool Block = true;
        public bool CosmeticBlock = true;
        public bool StripTracking = true;
        public string TrackingLevel = "balanced"; // "basic" | "balanced" | "strict"
        public bool SendDnt = false;
        public bool HoverPrefetch = false;
        public bool MouseGestures = true;
        public int SidePanelWidth = 380;
        public string SidePanelUrl = "";
        public List<string> BlockOffHosts = new List<string>(); // 広告ブロックを使わないサイト
        public List<string> MutedHosts = new List<string>();    // 音を消すサイト
        public bool SuggestGoogle = true;
        public bool Sleep = true;
        public int SuspendSeconds = 30;
        public int SleepMinutes = 5;
        public int RendererLimit = 2;
        public bool LightMode = true;        // 超軽量モード(予備プロセスなし・同じサイトは1プロセス)
        public bool JsSizeFirst = false;     // 明示時のみJSエンジンを省メモリ優先にする(既定は速度優先)
        public int MaxLiveTabs = 0;          // 読み込んだままにするタブの上限(0=制限なし)
        public int MemoryTargetMb = 800;     // 超えたら裏のタブを眠らせる(0=しない)
        public string VideoQuality = "auto"; // YouTube の画質の上限(既定は制限なし=4Kも選べる) "auto" | "1080" | "720" | "480"
        public bool DevMode = false;         // プラグイン開発者モード
        public bool HardwareAccel = true;
        public bool KeepMediaAlive = true;   // 音が出ているタブ・再生中の動画はスリープ/停止しない
        public bool AutoTranslate = false;
        public string TranslateLang = "ja";
        public bool ClearOnExit = false;
        public string ClearWhitelist = "";
        public bool AskDownload = false;
        public string DownloadDir = "";
        /// <summary>更新の確認先は固定(設定では変更できない。保存値があっても無視する)</summary>
        public const string UpdateRepo = "jasodayoYT/MintServer-Lab";
        public const string UpdateTag = "mintlite-v";
        public bool CheckUpdates = true;
        public string LastUpdateCheck = "";
        public string DiscordWebhook = ""; // DPAPIで暗号化して保存("dpapi:...")
        public string GitHubToken = ""; // 非公開リポジトリ用(DPAPIで暗号化して保存)
        public string LastNotifiedTag = "";
        public string LastPromptedTag = "";
        public bool SavePasswords = true;      // フォームのパスワードを保存するか確認する
        public bool AutoFillPasswords = true;  // 入力欄をクリックしたときに自動入力する
        public string NeverSaveSites = "";
        public int CacheMb = 256;              // ディスクキャッシュの上限(大きいほど2回目の表示が速い)
        public bool MusicMode = true;          // 裏で音が出ているときは最軽量にする
        public string MemoryKeeper = "standard"; // "off" | "standard" | "strong"
        public string ActiveAccountEmail = "";
        public bool Restore = true;
        public int Active;
        public List<SessionTab> Tabs = new List<SessionTab>();

        /// <summary>
        /// 壊れた値を直す。検索URLが空・{0}なし・http(s)でない、カスタム新しいタブURLが空のときだけ初期値に戻す
        /// (他の設定は触らない)。「値が有効な範囲にありません」の再発防止。
        /// </summary>
        /// <summary>2.9.0 までの内部ページのホスト名(.local)を今の名前に直す</summary>
        public static string MoveInternalUrl(string url)
        {
            const string old = "https://mint." + "local/";
            return url != null && url.StartsWith(old, StringComparison.OrdinalIgnoreCase) ? "https://mint.example/" + url.Substring(old.Length) : url;
        }

        public bool Repair()
        {
            bool changed = false;
            if (BlockOffHosts == null) { BlockOffHosts = new List<string>(); changed = true; }
            if (MutedHosts == null) { MutedHosts = new List<string>(); changed = true; }
            if (SidePanelUrl == null) SidePanelUrl = "";
            if (!IsValidSearch(Search) || Search.IndexOf("mint.example", StringComparison.OrdinalIgnoreCase) >= 0) { Search = DefaultSearch; changed = true; }
            if (!IsValidPageUrl(NewTabUrl)) { NewTabUrl = DefaultNewTab; changed = true; }
            if (!IsValidPageUrl(Home)) { Home = DefaultNewTab; changed = true; }
            if (string.IsNullOrEmpty(NewTabMode) || (NewTabMode != "mint" && NewTabMode != "custom" && NewTabMode != "blank")) { NewTabMode = "mint"; changed = true; }
            if (string.IsNullOrEmpty(TranslateLang)) { TranslateLang = "ja"; changed = true; }
            if (SuspendSeconds < 5) { SuspendSeconds = 30; changed = true; }
            if (SleepMinutes < 1) { SleepMinutes = 15; changed = true; }
            if (RendererLimit < 1 || RendererLimit > 8) { RendererLimit = 2; changed = true; }
            if (string.IsNullOrEmpty(ThemeMode)) { ThemeMode = (Theme == "dark" || Theme == "nord") ? "dark" : "system"; changed = true; }
            if (CacheMb < 16 || CacheMb > 1024) { CacheMb = 256; changed = true; }
            if (MemoryKeeper != "off" && MemoryKeeper != "standard" && MemoryKeeper != "strong") { MemoryKeeper = "standard"; changed = true; }
            if (Tabs == null) { Tabs = new List<SessionTab>(); changed = true; }
            return changed;
        }

        public static bool IsValidSearch(string s)
        {
            if (string.IsNullOrWhiteSpace(s) || s.IndexOf("{0}", StringComparison.Ordinal) < 0) return false;
            Uri u;
            return Uri.TryCreate(s.Replace("{0}", "test"), UriKind.Absolute, out u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);
        }

        public static bool IsValidPageUrl(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            Uri u;
            return Uri.TryCreate(s.Trim(), UriKind.Absolute, out u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);
        }

        /// <summary>検索語を安全に検索URLへ。{0}が複数あっても全部置き換える。</summary>
        public string BuildSearchUrl(string term)
        {
            string t = Search;
            if (!IsValidSearch(t)) t = DefaultSearch;
            return t.Replace("{0}", Uri.EscapeDataString(term ?? ""));
        }

        public string GitHubTokenPlain
        {
            get { return (GitHubToken ?? "").StartsWith("dpapi:") ? AccountManager.Unprotect(GitHubToken.Substring(6)) : (GitHubToken ?? ""); }
            set { GitHubToken = string.IsNullOrWhiteSpace(value) ? "" : "dpapi:" + AccountManager.Protect(value.Trim()); }
        }

        public string WebhookPlain
        {
            get { return (DiscordWebhook ?? "").StartsWith("dpapi:") ? AccountManager.Unprotect(DiscordWebhook.Substring(6)) : (DiscordWebhook ?? ""); }
            set { DiscordWebhook = string.IsNullOrWhiteSpace(value) ? "" : "dpapi:" + AccountManager.Protect(value.Trim()); }
        }
    }

    static class Store
    {
        /// <summary>設定のポインタ(datadir.txt / move-to.txt)だけは常にここに置く</summary>
        public static readonly string DefaultDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MintLite");
        /// <summary>データの保存先。datadir.txt があればそちら。移動予約(move-to.txt)があれば起動時に移す</summary>
        public static readonly string Dir = ResolveDir();

        static bool SamePath(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); } catch { return false; }
        }

        static readonly string[] SkipDirs = { "Cache", "Code Cache", "GPUCache", "ShaderCache", "GrShaderCache", "DawnCache", "update", "Crashpad" };

        static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src))
                try { File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true); } catch { }
            foreach (string d in Directory.GetDirectories(src))
            {
                string n = Path.GetFileName(d);
                if (Array.IndexOf(SkipDirs, n) >= 0) continue;
                CopyDir(d, Path.Combine(dst, n));
            }
        }

        static string ResolveDir()
        {
            try
            {
                string ptr = Path.Combine(DefaultDir, "datadir.txt"), pend = Path.Combine(DefaultDir, "move-to.txt");
                string cur = DefaultDir;
                if (File.Exists(ptr)) { string d = File.ReadAllText(ptr).Trim(); if (d.Length > 0 && Path.IsPathRooted(d)) cur = d; }
                if (File.Exists(pend))
                {
                    string target = File.ReadAllText(pend).Trim();
                    try { File.Delete(pend); } catch { }
                    if (target.Length > 0 && Path.IsPathRooted(target) && !SamePath(target, cur) &&
                        (SamePath(target, DefaultDir) || string.Equals(Path.GetFileName(target.TrimEnd('\\')), "MintLite", StringComparison.OrdinalIgnoreCase)))
                    {
                        try
                        {
                            if (Directory.Exists(cur)) CopyDir(cur, target); else Directory.CreateDirectory(target);
                            Directory.CreateDirectory(DefaultDir);
                            if (SamePath(target, DefaultDir)) { try { File.Delete(ptr); } catch { } }
                            else File.WriteAllText(ptr, target);
                            // 古い場所を片づける(既定の場所ではポインタだけ残す)
                            try
                            {
                                if (SamePath(cur, DefaultDir))
                                {
                                    foreach (string f in Directory.GetFiles(cur)) { string n = Path.GetFileName(f); if (n != "datadir.txt" && n != "move-error.txt") try { File.Delete(f); } catch { } }
                                    foreach (string d in Directory.GetDirectories(cur)) try { Directory.Delete(d, true); } catch { }
                                }
                                else if (string.Equals(Path.GetFileName(cur.TrimEnd('\\')), "MintLite", StringComparison.OrdinalIgnoreCase)) Directory.Delete(cur, true);
                            }
                            catch { }
                            cur = target;
                        }
                        catch (Exception ex) { try { File.WriteAllText(Path.Combine(DefaultDir, "move-error.txt"), DateTime.Now + " " + ex.Message); } catch { } }
                    }
                }
                Directory.CreateDirectory(cur);
                return cur;
            }
            catch { return DefaultDir; }
        }

        public static long DirSize(string d)
        {
            long n = 0;
            try
            {
                foreach (string f in Directory.GetFiles(d)) try { n += new FileInfo(f).Length; } catch { }
                foreach (string s in Directory.GetDirectories(d)) n += DirSize(s);
            }
            catch { }
            return n;
        }
        public static readonly string PagesDir = Path.Combine(Dir, "pages");
        public static readonly string PluginsDir = Path.Combine(Dir, "plugins");
        public static readonly string AppDir = AppDomain.CurrentDomain.BaseDirectory;
        public static readonly JavaScriptSerializer J = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };

        public static T Load<T>(string name) where T : new()
        {
            try
            {
                string p = Path.Combine(Dir, name);
                if (File.Exists(p))
                {
                    var o = J.Deserialize<T>(File.ReadAllText(p, Encoding.UTF8));
                    if (o != null) return o;
                }
            }
            catch (Exception ex)
            {
                Log.Error("load " + name, ex);
                try { File.Copy(Path.Combine(Dir, name), Path.Combine(Dir, name + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"))); } catch { }
            }
            return new T();
        }

        /// <summary>一時ファイルに書いてから置き換える(途中で落ちても壊れない)</summary>
        public static void Save(string name, object o)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                string p = Path.Combine(Dir, name), t = p + ".tmp";
                string body = J.Serialize(o);
                // 同じ内容は書き直さない(ディスク書き込みを減らす)
                if (File.Exists(p) && new FileInfo(p).Length == Encoding.UTF8.GetByteCount(body) + 3 && File.ReadAllText(p, Encoding.UTF8) == body) return;
                File.WriteAllText(t, body, Encoding.UTF8);
                if (File.Exists(p)) File.Replace(t, p, null); else File.Move(t, p);
            }
            catch (Exception ex) { Log.Error("save " + name, ex); }
        }
    }
}
