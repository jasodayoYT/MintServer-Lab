using System;
using System.Collections.Generic;
using System.IO;

namespace MintLite
{
    /// <summary>
    /// 最小限のエラー記録。%AppData%\MintLite\error.log に「場所・例外の種類・HResult」だけを残す。
    /// URL・Cookie・パスワード・閲覧内容が混ざらないよう、例外メッセージは書かない。
    /// </summary>
    static class Log
    {
        static readonly Dictionary<string, int> seen = new Dictionary<string, int>();
        const long MaxBytes = 256 * 1024;

        /// <summary>原因調べ用の短い記録(URLの中身や入力内容は渡さないこと)</summary>
        public static void Info(string line)
        {
            try
            {
                lock (seen)
                {
                    int n;
                    seen.TryGetValue(line, out n);
                    if (n >= 3 || seen.Count > 100) return;
                    seen[line] = n + 1;
                    string p = Path.Combine(Store.Dir, "error.log");
                    var fi = new FileInfo(p);
                    if (fi.Exists && fi.Length > MaxBytes) fi.Delete();
                    File.AppendAllText(p, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + line + Environment.NewLine);
                }
            }
            catch { }
        }

        public static void Error(string where, Exception ex)
        {
            try
            {
                if (ex == null || ex is OperationCanceledException) return;
                string key = where + " " + ex.GetType().Name + " 0x" + ex.HResult.ToString("X8");
                lock (seen)
                {
                    int n;
                    seen.TryGetValue(key, out n);
                    if (n >= 3 || seen.Count > 100) return; // 同じエラーを大量に書かない
                    seen[key] = n + 1;
                    string p = Path.Combine(Store.Dir, "error.log");
                    var fi = new FileInfo(p);
                    if (fi.Exists && fi.Length > MaxBytes) fi.Delete();
                    File.AppendAllText(p, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + key + Environment.NewLine);
                }
            }
            catch { /* ログ自体の失敗では何もしない */ }
        }
    }
}
