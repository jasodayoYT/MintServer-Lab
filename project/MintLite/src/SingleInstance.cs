using System;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace MintLite
{
    /// <summary>他のアプリから開いたリンクを、起動中のウィンドウの新しいタブへ渡す。通すのは http(s) と手元の HTML だけ。</summary>
    static class SingleInstance
    {
        static string PipeName
        {
            get
            {
                using (var sha = SHA1.Create())
                    return "Tsubame-" + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Environment.UserName + "|" + Store.Dir.ToLowerInvariant()))).Replace("-", "");
            }
        }

        /// <summary>外から渡された文字列を開いてよいURLにする。だめなら null。</summary>
        public static string ExternalUrl(string arg)
        {
            if (string.IsNullOrWhiteSpace(arg) || arg.Length > 8000) return null;
            Uri u;
            if (!Uri.TryCreate(arg.Trim(), UriKind.Absolute, out u)) return null;
            if (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps) return u.AbsoluteUri;
            if (!u.IsFile || u.IsUnc) return null; // ネットワーク上のファイルは開かない
            string ext = Path.GetExtension(u.LocalPath).ToLowerInvariant();
            return (ext == ".htm" || ext == ".html") && File.Exists(u.LocalPath) ? u.AbsoluteUri : null;
        }

        public static bool TrySend(string url)
        {
            try
            {
                using (var self = System.Diagnostics.Process.GetCurrentProcess())
                    if (System.Diagnostics.Process.GetProcessesByName(self.ProcessName).Length < 2) return false; // 他に起動していない
                using (var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out))
                {
                    pipe.Connect(1500);
                    AllowSetForegroundWindow(-1); // 受け取った側のウィンドウを前に出せるようにする
                    var data = Encoding.UTF8.GetBytes(url);
                    pipe.Write(data, 0, data.Length);
                    return true;
                }
            }
            catch { return false; }
        }

        public static void Listen(Action<string> open)
        {
            var thread = new Thread(() =>
            {
                while (true)
                {
                    try
                    {
                        using (var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, NamedPipeServerStream.MaxAllowedServerInstances))
                        {
                            pipe.WaitForConnection();
                            var buffer = new byte[32768];
                            int length = 0, n;
                            while (length < buffer.Length && (n = pipe.Read(buffer, length, buffer.Length - length)) > 0) length += n;
                            string url = ExternalUrl(Encoding.UTF8.GetString(buffer, 0, length));
                            if (url != null) open(url);
                        }
                    }
                    catch (Exception ex) { Log.Error("pipe", ex); Thread.Sleep(2000); }
                }
            });
            thread.IsBackground = true;
            thread.Start();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool AllowSetForegroundWindow(int processId);
    }
}
