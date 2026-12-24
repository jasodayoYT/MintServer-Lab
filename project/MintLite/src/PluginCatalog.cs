using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace MintLite
{
    public class CatalogFile { public string path = ""; public string sha256 = ""; }
    public class CatalogEntry
    {
        public string id = "", name = "", version = "", description = "";
        public CatalogFile[] files = new CatalogFile[0];
    }

    /// <summary>公式プラグインの配布一覧。取得先は固定のリポジトリだけで、各ファイルは一覧の SHA-256 と一致する時だけ入れる。</summary>
    static class PluginCatalog
    {
        public const string Base = "https://raw.githubusercontent.com/jasodayoYT/MintServer-Lab/main/project/MintLite/plugin-catalog/";
        const int MaxFile = 512 * 1024, MaxFiles = 20;

        static HttpClient client;
        static HttpClient Http
        {
            get
            {
                if (client != null) return client;
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                client = new HttpClient { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = MaxFile };
                client.DefaultRequestHeaders.UserAgent.ParseAdd("MintLite");
                return client;
            }
        }

        public static bool IsSafeName(string name) { return name != null && Regex.IsMatch(name, "^[A-Za-z0-9_-][A-Za-z0-9._-]{0,63}$"); }

        public static List<CatalogEntry> Parse(string json)
        {
            var list = Store.J.Deserialize<List<CatalogEntry>>(json) ?? new List<CatalogEntry>();
            return list.Where(e => e != null && Regex.IsMatch(e.id ?? "", "^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?$")
                && e.files != null && e.files.Length > 0 && e.files.Length <= MaxFiles
                && e.files.All(f => f != null && IsSafeName(f.path) && Regex.IsMatch(f.sha256 ?? "", "^[0-9a-fA-F]{64}$"))
                && e.files.Any(f => f.path == "manifest.json")).ToList();
        }

        public static async Task<List<CatalogEntry>> FetchAsync()
        {
            return Parse(await Http.GetStringAsync(Base + "index.json"));
        }

        public static string Hash(byte[] data)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>ダウンロードして検証し、全部そろってから入れる。入れた直後は必ず無効(利用者が有効にして権限を確認する)。</summary>
        public static async Task InstallAsync(CatalogEntry e)
        {
            var files = new Dictionary<string, byte[]>();
            foreach (var f in e.files)
            {
                var data = await Http.GetByteArrayAsync(Base + e.id + "/" + f.path);
                if (data.Length > MaxFile || Hash(data) != f.sha256.ToLowerInvariant()) throw new InvalidDataException("ファイルが一覧と一致しません: " + f.path);
                files[f.path] = data;
            }
            var manifest = Store.J.DeserializeObject(Encoding.UTF8.GetString(files["manifest.json"]).TrimStart('\uFEFF')) as Dictionary<string, object>;
            if (manifest == null || !manifest.ContainsKey("id") || Convert.ToString(manifest["id"]) != e.id) throw new InvalidDataException("manifest.json の id が一覧と違います");
            manifest["enabled"] = false;
            files["manifest.json"] = new UTF8Encoding(false).GetBytes(Store.J.Serialize(manifest));

            string dir = Path.Combine(Store.PluginsDir, e.id);
            Directory.CreateDirectory(dir);
            foreach (var kv in files) File.WriteAllBytes(Path.Combine(dir, kv.Key), kv.Value);
        }
    }
}
