using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MintLite
{
    public class PluginSetting
    {
        public string key = "", label = "", type = "text", description = "";
        public object @default;
        public double min = double.MinValue, max = double.MaxValue;
        public object[] options;
    }

    public class PluginError : Exception
    {
        public readonly string Code;
        public PluginError(string code, string message) : base(message) { Code = code; }
    }

    public class PluginLogEntry { public string time, plugin, level, action, code, message; }

    /// <summary>プラグインごとのデータ・設定・権限・ログ。画面に依存しないので自己テストできる。</summary>
    static class PluginData
    {
        public static readonly string[] KnownPermissions = { "storage", "tabs", "notifications", "alarms", "media", "bookmarks", "history", "downloads", "network" };
        const int DefaultQuotaKb = 1024, MaxQuotaKb = 5120, MaxLogs = 500;

        static readonly Dictionary<string, Dictionary<string, object>> cache = new Dictionary<string, Dictionary<string, object>>();
        public static readonly LinkedList<PluginLogEntry> Logs = new LinkedList<PluginLogEntry>();

        public static bool IsValidId(string id) { return id != null && Regex.IsMatch(id, "^[A-Za-z0-9_-][A-Za-z0-9._-]{0,63}$"); }

        static string FileFor(string id, string kind)
        {
            if (!IsValidId(id)) throw new PluginError("INVALID_ID", "プラグインIDが不正です");
            return "plugin-data\\" + id + "." + kind + ".json";
        }

        static Dictionary<string, object> Read(string name)
        {
            Dictionary<string, object> d;
            if (cache.TryGetValue(name, out d)) return d;
            d = null;
            try
            {
                string p = Path.Combine(Store.Dir, name);
                if (File.Exists(p)) d = Store.J.DeserializeObject(File.ReadAllText(p, Encoding.UTF8)) as Dictionary<string, object>;
            }
            catch (Exception ex) { Log.Error("plugin-data-read", ex); }
            return cache[name] = d ?? new Dictionary<string, object>();
        }

        static void Write(string name, Dictionary<string, object> d)
        {
            try { Directory.CreateDirectory(Path.Combine(Store.Dir, "plugin-data")); } catch { }
            cache[name] = d;
            Store.Save(name, d);
        }

        static int Bytes(object o) { return Encoding.UTF8.GetByteCount(Store.J.Serialize(o)); }

        // ---------------- storage
        public static object StorageGet(string id, object keys)
        {
            var all = Read(FileFor(id, "storage"));
            if (keys == null) return new Dictionary<string, object>(all);
            var r = new Dictionary<string, object>();
            foreach (var k in Keys(keys)) if (all.ContainsKey(k)) r[k] = all[k];
            return r;
        }

        public static void StorageSet(string id, object items, int quotaKb)
        {
            var add = items as IDictionary<string, object>;
            if (add == null) throw new PluginError("BAD_ARGUMENT", "set にはオブジェクトを渡してください");
            string f = FileFor(id, "storage");
            var next = new Dictionary<string, object>(Read(f));
            foreach (var kv in add) next[kv.Key] = kv.Value;
            int limit = Math.Max(1, Math.Min(MaxQuotaKb, quotaKb <= 0 ? DefaultQuotaKb : quotaKb)) * 1024;
            if (Bytes(next) > limit) throw new PluginError("QUOTA_EXCEEDED", "保存容量の上限を超えます");
            Write(f, next);
        }

        public static void StorageRemove(string id, object keys)
        {
            string f = FileFor(id, "storage");
            var next = new Dictionary<string, object>(Read(f));
            foreach (var k in Keys(keys)) next.Remove(k);
            Write(f, next);
        }

        public static void StorageClear(string id) { Write(FileFor(id, "storage"), new Dictionary<string, object>()); }
        public static int StorageBytes(string id) { var d = Read(FileFor(id, "storage")); return d.Count == 0 ? 0 : Bytes(d); }

        static IEnumerable<string> Keys(object keys)
        {
            if (keys is string) return new[] { (string)keys };
            var e = keys as IEnumerable;
            if (e == null) throw new PluginError("BAD_ARGUMENT", "キーは文字列か配列で指定してください");
            return e.Cast<object>().Select(Convert.ToString).ToList();
        }

        // ---------------- network のブロックルール
        public static List<string> Rules(string id)
        {
            object v;
            var e = Read(FileFor(id, "rules")).TryGetValue("block", out v) ? v as IEnumerable : null;
            return e == null ? new List<string>() : e.Cast<object>().Select(Convert.ToString).ToList();
        }

        public static void SetRules(string id, IEnumerable<string> rules)
        {
            Write(FileFor(id, "rules"), new Dictionary<string, object> { { "block", rules.ToArray() } });
        }

        // ---------------- settings
        public static object Coerce(PluginSetting s, object v)
        {
            if (s.type == "toggle") return v is bool && (bool)v;
            if (s.type == "number")
            {
                double n;
                if (!double.TryParse(Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out n) || double.IsNaN(n) || double.IsInfinity(n))
                    throw new PluginError("BAD_VALUE", s.key + " は数値で指定してください");
                return Math.Max(s.min, Math.Min(s.max, n));
            }
            string t = Convert.ToString(v) ?? "";
            if (s.type == "select" && !OptionValues(s).Contains(t)) throw new PluginError("BAD_VALUE", s.key + " は選択肢にない値です");
            return t.Length > 2000 ? t.Substring(0, 2000) : t;
        }

        public static List<string> OptionValues(PluginSetting s)
        {
            return (s.options ?? new object[0]).Select(o => { var d = o as IDictionary<string, object>; return Convert.ToString(d != null && d.ContainsKey("value") ? d["value"] : o); }).ToList();
        }

        public static Dictionary<string, object> Settings(string id, PluginSetting[] schema)
        {
            var saved = Read(FileFor(id, "settings"));
            var r = new Dictionary<string, object>();
            foreach (var s in schema ?? new PluginSetting[0])
            {
                if (s == null || string.IsNullOrEmpty(s.key) || s.type == "button") continue;
                object v;
                if (!saved.TryGetValue(s.key, out v)) v = s.@default;
                try { r[s.key] = v == null ? null : Coerce(s, v); } catch (PluginError) { r[s.key] = s.@default; }
            }
            return r;
        }

        public static void SetSetting(string id, PluginSetting[] schema, string key, object value)
        {
            var s = (schema ?? new PluginSetting[0]).FirstOrDefault(x => x != null && x.key == key && x.type != "button");
            if (s == null) throw new PluginError("UNKNOWN_SETTING", "manifest.json にない設定です: " + key);
            string f = FileFor(id, "settings");
            var next = new Dictionary<string, object>(Read(f));
            next[key] = Coerce(s, value);
            Write(f, next);
        }

        public static void ResetSettings(string id) { Write(FileFor(id, "settings"), new Dictionary<string, object>()); }

        // ---------------- 権限(プラグインのフォルダではなくアプリ側に保存するので自分で付与できない)
        public static HashSet<string> Granted(string id)
        {
            object v;
            var e = Read("plugin-grants.json").TryGetValue(id, out v) ? v as IEnumerable : null;
            return new HashSet<string>(e == null ? Enumerable.Empty<string>() : e.Cast<object>().Select(Convert.ToString));
        }

        public static bool HasGrantRecord(string id) { return Read("plugin-grants.json").ContainsKey(id); }

        public static void Grant(string id, IEnumerable<string> permissions)
        {
            var next = new Dictionary<string, object>(Read("plugin-grants.json"));
            next[id] = (permissions ?? new string[0]).Where(p => KnownPermissions.Contains(p)).Distinct().ToArray();
            Write("plugin-grants.json", next);
        }

        public static void Revoke(string id)
        {
            var next = new Dictionary<string, object>(Read("plugin-grants.json"));
            if (next.Remove(id)) Write("plugin-grants.json", next);
        }

        public static void DeleteData(string id)
        {
            foreach (var kind in new[] { "storage", "settings", "rules" })
            {
                string f = FileFor(id, kind);
                cache.Remove(f);
                try { File.Delete(Path.Combine(Store.Dir, f)); } catch { }
            }
        }

        // ---------------- ログ(URLや長い英数字は伏せる。秘密情報を残さない)
        public static string Redact(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.Length > 500) s = s.Substring(0, 500);
            s = Regex.Replace(s, @"(?i)\b(?:https?|wss?|file|data):\S+", "[url]");
            s = Regex.Replace(s, @"(?i)\b(token|password|passwd|secret|cookie|authorization|webhook|api[_-]?key)\b\s*[:=]\s*\S+(\s+\S+)?", "$1=[hidden]");
            return Regex.Replace(s, @"[A-Za-z0-9_\-\.=+/]{24,}", "[hidden]");
        }

        public static void AddLog(string plugin, string level, string action, string code, string message)
        {
            Logs.AddFirst(new PluginLogEntry { time = DateTime.Now.ToString("HH:mm:ss"), plugin = plugin ?? "", level = level, action = action ?? "", code = code ?? "", message = Redact(message) });
            while (Logs.Count > MaxLogs) Logs.RemoveLast();
        }
    }
}
