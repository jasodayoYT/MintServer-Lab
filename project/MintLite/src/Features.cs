using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace MintLite
{
    static class TrackingCleaner
    {
        static readonly HashSet<string> StripKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "utm_source", "utm_medium", "utm_campaign", "utm_term", "utm_content", "utm_id",
            "fbclid", "gclid", "dclid", "yclid", "msclkid", "mc_cid", "mc_eid",
            "igshid", "_hsenc", "_hsmi", "ref_src", "spm", "si"
        };

        public static string CleanUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return url;
            int q = url.IndexOf('?');
            if (q < 0) return url;
            int hash = url.IndexOf('#', q);
            string basePart = url.Substring(0, q);
            string queryPart = hash >= 0 ? url.Substring(q + 1, hash - q - 1) : url.Substring(q + 1);
            string fragPart = hash >= 0 ? url.Substring(hash) : "";
            if (queryPart.Length == 0) return url;

            var pairs = queryPart.Split('&');
            var kept = new List<string>(pairs.Length);
            bool changed = false;
            foreach (var p in pairs)
            {
                if (p.Length == 0) continue;
                int eq = p.IndexOf('=');
                string key = eq >= 0 ? p.Substring(0, eq) : p;
                if (StripKeys.Contains(key)) { changed = true; continue; }
                kept.Add(p);
            }
            if (!changed) return url;
            return kept.Count == 0 ? basePart + fragPart : basePart + "?" + string.Join("&", kept) + fragPart;
        }
    }

    /// <summary>Google風の配色: 白・薄いグレー・Googleブルー(ライト) / Googleダーク</summary>
    class ThemePalette
    {
        public Color StripBg, ActiveTabBg, HoverTabBg, ToolbarBg, PillBg, PillFocusBg, TextActive, TextNormal, TextSub, Accent, Border, HoverBg, DownBg, MenuBg, SepLine;
        public bool IsDark;

        /// <summary>いま表示中のテーマ(ボタン類がここから色を引く)</summary>
        public static ThemePalette Current = Light();

        public static bool SystemIsDark()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    return v is int && (int)v == 0;
                }
            }
            catch { return false; }
        }

        public static bool ResolveDark(Settings s, bool inPrivate)
        {
            if (inPrivate) return true;
            string m = s == null ? "system" : s.ThemeMode;
            if (m == "dark") return true;
            if (m == "light") return false;
            return SystemIsDark();
        }

        public static ThemePalette For(Settings s, bool inPrivate)
        {
            return ResolveDark(s, inPrivate) ? Dark() : Light();
        }

        public static ThemePalette Get(string name, bool inPrivate)
        {
            return (inPrivate || name == "dark" || name == "nord") ? Dark() : Light();
        }

        public static ThemePalette Light()
        {
            return new ThemePalette
            {
                IsDark = false,
                StripBg = Color.FromArgb(241, 243, 244),
                ActiveTabBg = Color.White,
                HoverTabBg = Color.FromArgb(232, 234, 237),
                ToolbarBg = Color.White,
                PillBg = Color.FromArgb(241, 243, 244),
                PillFocusBg = Color.White,
                TextActive = Color.FromArgb(32, 33, 36),
                TextNormal = Color.FromArgb(95, 99, 104),
                TextSub = Color.FromArgb(128, 134, 139),
                Accent = Color.FromArgb(26, 115, 232),
                Border = Color.FromArgb(218, 220, 224),
                HoverBg = Color.FromArgb(232, 234, 237),
                DownBg = Color.FromArgb(218, 220, 224),
                MenuBg = Color.White,
                SepLine = Color.FromArgb(218, 220, 224)
            };
        }

        public static ThemePalette Dark()
        {
            return new ThemePalette
            {
                IsDark = true,
                StripBg = Color.FromArgb(32, 33, 36),
                ActiveTabBg = Color.FromArgb(53, 54, 58),
                HoverTabBg = Color.FromArgb(44, 46, 50),
                ToolbarBg = Color.FromArgb(53, 54, 58),
                PillBg = Color.FromArgb(32, 33, 36),
                PillFocusBg = Color.FromArgb(41, 42, 45),
                TextActive = Color.FromArgb(232, 234, 237),
                TextNormal = Color.FromArgb(189, 193, 198),
                TextSub = Color.FromArgb(154, 160, 166),
                Accent = Color.FromArgb(138, 180, 248),
                Border = Color.FromArgb(95, 99, 104),
                HoverBg = Color.FromArgb(68, 71, 75),
                DownBg = Color.FromArgb(80, 84, 88),
                MenuBg = Color.FromArgb(41, 42, 45),
                SepLine = Color.FromArgb(95, 99, 104)
            };
        }
    }

    static class AccountManager
    {
        public static List<AccountRecord> LoadAccounts() { return Store.Load<List<AccountRecord>>("accounts.json"); }
        public static void SaveAccounts(List<AccountRecord> list) { Store.Save("accounts.json", list); }

        static string HashPassword(string password, string salt)
        {
            using (var sha = SHA256.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(salt + ":" + password);
                for (int i = 0; i < 10000; i++) bytes = sha.ComputeHash(bytes);
                return Convert.ToBase64String(bytes);
            }
        }

        public static string Register(string email, string name, string password, out AccountRecord acc)
        {
            acc = null;
            email = (email ?? "").Trim().ToLowerInvariant();
            name = (name ?? "").Trim();
            if (string.IsNullOrEmpty(email) || !email.Contains("@")) return "有効なメールアドレスを入力してください。";
            if (string.IsNullOrEmpty(name)) return "名前を入力してください。";
            if (string.IsNullOrEmpty(password) || password.Length < 4) return "パスワードは4文字以上にしてください。";

            var list = LoadAccounts();
            if (list.Any(a => a.Email.Equals(email, StringComparison.OrdinalIgnoreCase)))
                return "このメールアドレスは既に登録されています。";

            byte[] saltBytes = new byte[16];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(saltBytes);
            string salt = Convert.ToBase64String(saltBytes);

            acc = new AccountRecord
            {
                Email = email,
                Name = name,
                Salt = salt,
                Hash = HashPassword(password, salt),
                Created = DateTime.Now.ToString("yyyy/MM/dd HH:mm")
            };
            list.Add(acc);
            SaveAccounts(list);
            return null;
        }

        public static string Login(string email, string password, out AccountRecord acc)
        {
            acc = null;
            email = (email ?? "").Trim().ToLowerInvariant();
            var list = LoadAccounts();
            acc = list.FirstOrDefault(a => a.Email.Equals(email, StringComparison.OrdinalIgnoreCase));
            if (acc == null) return "アカウントが見つかりません。";
            if (HashPassword(password ?? "", acc.Salt) != acc.Hash) { acc = null; return "パスワードが違います。"; }
            return null;
        }

        public static AccountRecord GetByEmail(string email)
        {
            if (string.IsNullOrEmpty(email)) return null;
            return LoadAccounts().FirstOrDefault(a => a.Email.Equals(email, StringComparison.OrdinalIgnoreCase));
        }

        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            byte[] data = ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(data);
        }

        public static string Unprotect(string enc)
        {
            if (string.IsNullOrEmpty(enc)) return "";
            try
            {
                byte[] data = ProtectedData.Unprotect(Convert.FromBase64String(enc), null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(data);
            }
            catch { return ""; }
        }
    }

    class ReleaseInfo
    {
        public string Tag, Version, Url, Body, AssetName, AssetUrl, ShaUrl, Published, AssetApiUrl, ShaApiUrl;
        public long AssetSize;
    }

    /// <summary>GitHub Releases を見て最新版を探す(タグの接頭辞で複数アプリが同居するリポジトリにも対応)</summary>
    static class UpdateChecker
    {
        static readonly HttpClient Http = CreateClient();

        static HttpClient CreateClient()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "MintLite-Updater");
            c.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/vnd.github+json");
            return c;
        }

        public static string CurrentVersion
        {
            get
            {
                var v = typeof(UpdateChecker).Assembly.GetName().Version;
                return v.Major + "." + v.Minor + "." + v.Build;
            }
        }

        public static bool TryParseVersion(string tag, string prefix, out Version v)
        {
            v = null;
            if (string.IsNullOrEmpty(tag)) return false;
            string t = tag.Trim();
            prefix = (prefix ?? "").Trim();
            if (prefix.Length > 0)
            {
                if (!t.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
                t = t.Substring(prefix.Length);
            }
            t = t.TrimStart('v', 'V');
            int dash = t.IndexOfAny(new[] { '-', '+' });
            if (dash >= 0) t = t.Substring(0, dash);
            if (t.Split('.').Length == 2) t += ".0";
            return Version.TryParse(t, out v);
        }

        /// <summary>prefix に合う公開リリースのうち最新を返す。見つからなければ null。例外は呼び出し側で扱う。</summary>
        public static async Task<ReleaseInfo> GetLatestAsync(string repo, string prefix)
        {
            if (string.IsNullOrWhiteSpace(repo) || !repo.Contains("/")) return null;
            string json;
            try { json = await GetTextAsync("https://api.github.com/repos/" + repo.Trim() + "/releases?per_page=40", null); }
            catch (HttpRequestException ex) { throw new Exception(ex.Message + (string.IsNullOrEmpty(Token) ? " (リポジトリが非公開の場合は、設定でGitHubトークンを入力するか、リポジトリを公開にしてください)" : "")); }
            var list = Store.J.DeserializeObject(json) as object[];
            if (list == null) return null;
            ReleaseInfo best = null; Version bestV = null;
            foreach (var o in list)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                if (Flag(d, "draft") || Flag(d, "prerelease")) continue;
                string tag = Str(d, "tag_name");
                Version v;
                if (!TryParseVersion(tag, prefix, out v)) continue;
                if (bestV != null && v <= bestV) continue;
                var r = new ReleaseInfo { Tag = tag, Version = v.ToString(), Url = Str(d, "html_url"), Body = Str(d, "body"), Published = Str(d, "published_at") };
                var assets = d.ContainsKey("assets") ? d["assets"] as object[] : null;
                if (assets != null)
                {
                    foreach (var ao in assets)
                    {
                        var a = ao as Dictionary<string, object>; if (a == null) continue;
                        string name = Str(a, "name") ?? "", url = Str(a, "browser_download_url"), api = Str(a, "url");
                        if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && name.StartsWith("MintLite", StringComparison.OrdinalIgnoreCase) && r.AssetUrl == null)
                        { r.AssetName = name; r.AssetUrl = url; r.AssetApiUrl = api; r.AssetSize = a.ContainsKey("size") ? Convert.ToInt64(a["size"]) : 0; }
                    }
                    foreach (var ao in assets)
                    {
                        var a = ao as Dictionary<string, object>; if (a == null) continue;
                        string name = Str(a, "name") ?? "";
                        if (r.AssetName != null && name.Equals(r.AssetName + ".sha256", StringComparison.OrdinalIgnoreCase)) { r.ShaUrl = Str(a, "browser_download_url"); r.ShaApiUrl = Str(a, "url"); }
                    }
                }
                best = r; bestV = v;
            }
            return best;
        }

        static string Str(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : null; }
        static bool Flag(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v is bool && (bool)v; }

        public static bool IsNewer(ReleaseInfo r, string prefix, string currentVersion)
        {
            Version v, cur;
            return r != null && TryParseVersion(r.Tag, prefix, out v) && Version.TryParse(currentVersion, out cur) && v > cur;
        }

        /// <summary>非公開リポジトリ用のGitHubトークン(api.github.com へのリクエストにだけ付ける)</summary>
        public static string Token = "";

        static HttpRequestMessage Req(string url, string accept)
        {
            var r = new HttpRequestMessage(HttpMethod.Get, url);
            r.Headers.Accept.Clear();
            r.Headers.TryAddWithoutValidation("Accept", accept ?? "application/vnd.github+json");
            Uri u;
            if (!string.IsNullOrEmpty(Token) && Uri.TryCreate(url, UriKind.Absolute, out u) && u.Host == "api.github.com")
                r.Headers.TryAddWithoutValidation("Authorization", "Bearer " + Token);
            return r;
        }

        public static async Task<string> GetTextAsync(string url, string accept)
        {
            using (var resp = await Http.SendAsync(Req(url, accept)))
            {
                resp.EnsureSuccessStatusCode();
                return await resp.Content.ReadAsStringAsync();
            }
        }

        public static Task<HttpResponseMessage> GetStreamResponseAsync(string url, string accept)
        {
            return Http.SendAsync(Req(url, accept), HttpCompletionOption.ResponseHeadersRead);
        }

        public static async Task<bool> SendDiscordEmbedAsync(string webhookUrl, string title, string description, string url)
        {
            if (string.IsNullOrWhiteSpace(webhookUrl)) return false;
            Uri u;
            if (!Uri.TryCreate(webhookUrl.Trim(), UriKind.Absolute, out u) || u.Scheme != Uri.UriSchemeHttps) return false;
            try
            {
                string desc = (description ?? "").Trim();
                if (desc.Length > 1000) desc = desc.Substring(0, 1000) + "...";
                var payload = new
                {
                    username = "Tsubame",
                    embeds = new[]
                    {
                        new
                        {
                            title = title,
                            description = desc,
                            url = string.IsNullOrEmpty(url) ? null : url,
                            color = 1730797,
                            footer = new { text = "Tsubame リリース通知" },
                            timestamp = DateTime.UtcNow.ToString("o")
                        }
                    }
                };
                var content = new StringContent(Store.J.Serialize(payload), Encoding.UTF8, "application/json");
                var res = await Http.PostAsync(u, content);
                return res.IsSuccessStatusCode;
            }
            catch { return false; }
        }
    }

    /// <summary>リリースのZIPを取得→SHA-256検証→展開→終了後に上書きして再起動</summary>
    static class Updater
    {
        public static string UpdateDir { get { return System.IO.Path.Combine(Store.Dir, "update"); } }

        public static async Task<string> DownloadAsync(ReleaseInfo r, Action<int> progress)
        {
            if (r == null || string.IsNullOrEmpty(r.AssetUrl)) throw new Exception("このリリースにはTsubameのZIPがありません");
            if (string.IsNullOrEmpty(r.ShaUrl)) throw new Exception("SHA-256ファイル(" + r.AssetName + ".sha256)がないため、安全に更新できません");
            bool useApi = !string.IsNullOrEmpty(UpdateChecker.Token) && !string.IsNullOrEmpty(r.AssetApiUrl);
            string shaUrl = useApi && !string.IsNullOrEmpty(r.ShaApiUrl) ? r.ShaApiUrl : r.ShaUrl;
            string expected = ParseSha(await UpdateChecker.GetTextAsync(shaUrl, useApi ? "application/octet-stream" : null), r.AssetName);
            if (string.IsNullOrEmpty(expected)) throw new Exception("SHA-256ファイルを読めません");
            System.IO.Directory.CreateDirectory(UpdateDir);
            string zip = System.IO.Path.Combine(UpdateDir, System.IO.Path.GetFileName(r.AssetName));
            string part = zip + ".part";
            using (var resp = await UpdateChecker.GetStreamResponseAsync(useApi ? r.AssetApiUrl : r.AssetUrl, useApi ? "application/octet-stream" : null))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? r.AssetSize;
                using (var inp = await resp.Content.ReadAsStreamAsync())
                using (var outp = new System.IO.FileStream(part, System.IO.FileMode.Create, System.IO.FileAccess.Write))
                using (var sha = SHA256.Create())
                {
                    var buf = new byte[81920]; long done = 0; int n; int last = -1;
                    while ((n = await inp.ReadAsync(buf, 0, buf.Length)) > 0)
                    {
                        outp.Write(buf, 0, n); sha.TransformBlock(buf, 0, n, null, 0); done += n;
                        if (total > 0 && progress != null) { int pc = (int)(done * 100 / total); if (pc != last) { last = pc; progress(pc); } }
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    string actual = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
                    outp.Flush();
                    if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                    { outp.Close(); try { System.IO.File.Delete(part); } catch { } throw new Exception("SHA-256が一致しません(ダウンロードが壊れているか改ざんされています)"); }
                }
            }
            if (System.IO.File.Exists(zip)) System.IO.File.Delete(zip);
            System.IO.File.Move(part, zip);
            return zip;
        }

        public static string ParseSha(string text, string fileName)
        {
            foreach (var line in (text ?? "").Split('\n'))
            {
                var m = System.Text.RegularExpressions.Regex.Match(line.Trim(), @"^([0-9a-fA-F]{64})(\s+\*?(.+))?$");
                if (!m.Success) continue;
                string f = m.Groups[3].Success ? m.Groups[3].Value.Trim() : null;
                if (f == null || string.Equals(System.IO.Path.GetFileName(f), fileName, StringComparison.OrdinalIgnoreCase)) return m.Groups[1].Value.ToLowerInvariant();
            }
            return null;
        }

        /// <summary>ZIPを安全に展開し、MintLite.exe のあるフォルダを返す(パス抜けを拒否)</summary>
        public static string Extract(string zip)
        {
            string dest = System.IO.Path.Combine(UpdateDir, "x-" + System.IO.Path.GetFileNameWithoutExtension(zip));
            if (System.IO.Directory.Exists(dest)) System.IO.Directory.Delete(dest, true);
            System.IO.Directory.CreateDirectory(dest);
            string root = System.IO.Path.GetFullPath(dest) + System.IO.Path.DirectorySeparatorChar;
            using (var za = System.IO.Compression.ZipFile.OpenRead(zip))
            {
                foreach (var e in za.Entries)
                {
                    string full = System.IO.Path.GetFullPath(System.IO.Path.Combine(dest, e.FullName));
                    if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new Exception("不正なパスを含むZIPです: " + e.FullName);
                    if (string.IsNullOrEmpty(e.Name)) { System.IO.Directory.CreateDirectory(full); continue; }
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full));
                    System.IO.Compression.ZipFileExtensions.ExtractToFile(e, full, true);
                }
            }
            foreach (var f in System.IO.Directory.GetFiles(dest, "MintLite.exe", System.IO.SearchOption.AllDirectories))
                return System.IO.Path.GetDirectoryName(f);
            throw new Exception("ZIPの中に MintLite.exe がありません");
        }

        public static bool CanWriteAppDir()
        {
            try
            {
                string t = System.IO.Path.Combine(Store.AppDir, ".w" + Guid.NewGuid().ToString("N"));
                System.IO.File.WriteAllText(t, "x"); System.IO.File.Delete(t); return true;
            }
            catch { return false; }
        }

        /// <summary>同じ場所の Tsubame がほかにも動いている(ファイルを入れ替えられない)</summary>
        public static bool OtherInstanceRunning()
        {
            using (var self = System.Diagnostics.Process.GetCurrentProcess())
                foreach (var p in System.Diagnostics.Process.GetProcessesByName(self.ProcessName))
                    using (p)
                    {
                        try
                        {
                            if (p.Id != self.Id && string.Equals(p.MainModule.FileName, self.MainModule.FileName, StringComparison.OrdinalIgnoreCase)) return true;
                        }
                        catch { } // 調べられないプロセス(別のユーザーなど)は対象外
                    }
            return false;
        }

        /// <summary>終了後に上書きして再起動するバッチを起動する。呼び出し側でアプリを終了すること。</summary>
        public static void StartApply(string srcDir)
        {
            string cmd = System.IO.Path.Combine(UpdateDir, "apply-update.cmd");
            int pid = System.Diagnostics.Process.GetCurrentProcess().Id;
            string dst = Store.AppDir.TrimEnd('\\');
            string exe = System.IO.Path.Combine(dst, "MintLite.exe");
            var sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("chcp 65001 >nul");
            sb.AppendLine("set \"SRC=" + srcDir + "\"");
            sb.AppendLine("set \"DST=" + dst + "\"");
            sb.AppendLine("set /a N=0");
            sb.AppendLine(":wait");
            sb.AppendLine("tasklist /FI \"PID eq " + pid + "\" 2>nul | find \"" + pid + "\" >nul");
            sb.AppendLine("if errorlevel 1 goto go");
            sb.AppendLine("set /a N+=1");
            sb.AppendLine("if %N% GEQ 60 goto fail");
            sb.AppendLine("timeout /t 1 /nobreak >nul");
            sb.AppendLine("goto wait");
            sb.AppendLine(":go");
            sb.AppendLine("xcopy \"%SRC%\\*\" \"%DST%\\\" /E /Y /I /Q >nul");
            sb.AppendLine("if errorlevel 1 goto fail");
            sb.AppendLine("start \"\" \"" + exe + "\"");
            sb.AppendLine("exit /b 0");
            sb.AppendLine(":fail");
            sb.AppendLine("echo update failed > \"" + System.IO.Path.Combine(UpdateDir, "last-error.txt") + "\"");
            sb.AppendLine("start \"\" \"" + exe + "\"");
            System.IO.File.WriteAllText(cmd, sb.ToString(), new UTF8Encoding(false));
            var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c \"" + cmd + "\"") { CreateNoWindow = true, UseShellExecute = false, WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden };
            System.Diagnostics.Process.Start(psi);
        }
    }

    static class WebScripts
    {
        public const string HoverPrefetchScript = @"(function(){
if(window.__mintPrefetch||location.hostname==='mint.example')return;window.__mintPrefetch=1;
var seen=new Set(),tm=null;
document.addEventListener('mouseover',function(e){
  var a=e.target&&e.target.closest?e.target.closest('a[href]'):null;
  if(!a||seen.size>=12)return;
  var h=a.href;
  if(!h||!h.startsWith('http')||seen.has(h))return;
  clearTimeout(tm);
  tm=setTimeout(function(){
    seen.add(h);
    try{
      var u=new URL(h);
      var l1=document.createElement('link');l1.rel='preconnect';l1.href=u.origin;document.head.appendChild(l1);
    }catch(x){}
  },180);
},{passive:true});
})();";

        public const string GestureScript = @"(function(){
if(window.__mintGest||location.hostname==='mint.example')return;window.__mintGest=1;
var sx=0,sy=0,dn=false,path='',blk=false,tip=null;
var names={L:'← 戻る',R:'→ 進む',U:'↑ 先頭へ',D:'↓ 末尾へ',DR:'↓→ タブを閉じる',UD:'↑↓ 再読み込み',UR:'↑→ 新しいタブ',LU:'←↑ 閉じたタブを開く'};
function show(){
  if(!tip){tip=document.createElement('div');tip.style.cssText='position:fixed;left:50%;top:50%;transform:translate(-50%,-50%);z-index:2147483647;padding:12px 20px;border-radius:12px;background:rgba(32,33,36,.88);color:#fff;font:16px sans-serif;pointer-events:none';}
  tip.textContent=names[path]||path;
  if(!tip.isConnected)document.documentElement.appendChild(tip);
}
function hide(){if(tip)tip.remove();}
document.addEventListener('mousedown',function(e){
  if(e.button===2){sx=e.clientX;sy=e.clientY;dn=true;path='';blk=false;}
},{passive:true});
document.addEventListener('mousemove',function(e){
  if(!dn)return;
  var dx=e.clientX-sx,dy=e.clientY-sy;
  if(Math.abs(dx)<28&&Math.abs(dy)<28)return;
  var d=Math.abs(dx)>Math.abs(dy)?(dx>0?'R':'L'):(dy>0?'D':'U');
  if(path.slice(-1)!==d)path+=d;
  show();
  sx=e.clientX;sy=e.clientY;blk=true;
},{passive:true});
document.addEventListener('mouseup',function(e){
  if(e.button===2&&dn){
    dn=false;hide();
    if(path&&window.chrome&&window.chrome.webview){
      window.chrome.webview.postMessage({mintGesture:path});
    }
  }
},{passive:true});
document.addEventListener('contextmenu',function(e){
  if(blk){e.preventDefault();blk=false;}
});
})();";

        public const string PipScript = @"(function(){
var vs=document.querySelectorAll('video');
for(var i=0;i<vs.length;i++){
  if(vs[i].readyState>0){
    if(document.pictureInPictureElement)document.exitPictureInPicture();
    else vs[i].requestPictureInPicture();
    return true;
  }
}
return false;
})();";

        public const string ReaderModeScript = @"(function(){
var ex=document.getElementById('mint-reader-overlay');
if(ex){ex.remove();return;}
var art=document.querySelector('article,main,[role=""main""]')||document.body;
var ov=document.createElement('div');
ov.id='mint-reader-overlay';
ov.style.cssText='position:fixed;inset:0;z-index:2147483647;background:#faf9f5;color:#222;overflow:auto;padding:40px 20px;font:17px/1.8 ""Yu Gothic UI"",sans-serif;';
var box=document.createElement('div');
box.style.cssText='max-width:700px;margin:0 auto;';
var cls=document.createElement('button');
cls.textContent='✕ リーダーモードを閉じる';
cls.style.cssText='margin-bottom:20px;padding:6px 14px;border:1px solid #ccc;border-radius:6px;background:#fff;cursor:pointer;';
cls.onclick=function(){ov.remove();};
var h=document.createElement('h1');h.textContent=document.title;h.style.cssText='font-size:26px;margin-bottom:20px;';
var body=document.createElement('div');body.innerText=art.innerText;
box.appendChild(cls);box.appendChild(h);box.appendChild(body);ov.appendChild(box);document.body.appendChild(ov);
})();";
    }
}
