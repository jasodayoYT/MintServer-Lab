using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MintLite
{
    /// <summary>
    /// Windows への登録(サインイン時の自動起動・標準ブラウザの候補)。書き込むのは HKCU だけで、管理者権限は使わない。
    /// Windows 10/11 はアプリが勝手に標準ブラウザへ切り替えることを許していないので、登録して設定画面を開くところまで。
    /// </summary>
    static class WindowsIntegration
    {
        public const string Name = "Tsubame";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        const string ProgId = "TsubameHTML";

        static string Quoted { get { return "\"" + Application.ExecutablePath + "\""; } }

        public static bool StartupRegistered
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(Name) != null; }
        }

        /// <summary>タスク マネージャーや Windows の設定で止められている</summary>
        public static bool StartupBlocked
        {
            get
            {
                using (var k = Registry.CurrentUser.OpenSubKey(ApprovedKey))
                {
                    var v = k == null ? null : k.GetValue(Name) as byte[];
                    return v != null && v.Length > 0 && (v[0] & 1) != 0;
                }
            }
        }

        public static void SetStartup(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue(Name, Quoted);
                else k.DeleteValue(Name, false);
            }
            if (on)
                using (var k = Registry.CurrentUser.OpenSubKey(ApprovedKey, true))
                    if (k != null) k.DeleteValue(Name, false); // 以前に止めた記録が残っていると起動しないため
        }

        public static bool BrowserRegistered
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications")) return k != null && k.GetValue(Name) != null; }
        }

        public static bool IsDefaultBrowser
        {
            get
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice"))
                    return k != null && string.Equals(k.GetValue("ProgId") as string, ProgId, StringComparison.OrdinalIgnoreCase);
            }
        }

        public static void RegisterBrowser()
        {
            string open = Quoted + " \"%1\"", icon = Application.ExecutablePath + ",0";
            using (var p = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ProgId))
            {
                p.SetValue("", "Tsubame HTML ドキュメント");
                Set(p, "DefaultIcon", "", icon);
                Set(p, @"shell\open\command", "", open);
                Set(p, "Application", "ApplicationName", Name);
                Set(p, "Application", "ApplicationIcon", icon);
            }
            using (var c = Registry.CurrentUser.CreateSubKey(@"Software\Clients\StartMenuInternet\" + Name))
            {
                c.SetValue("", Name);
                Set(c, "DefaultIcon", "", icon);
                Set(c, @"shell\open\command", "", Quoted);
                Set(c, "Capabilities", "ApplicationName", Name);
                Set(c, "Capabilities", "ApplicationDescription", "軽量な Web ブラウザ");
                Set(c, "Capabilities", "ApplicationIcon", icon);
                Set(c, @"Capabilities\StartMenu", "StartMenuInternet", Name);
                foreach (var scheme in new[] { "http", "https" }) Set(c, @"Capabilities\URLAssociations", scheme, ProgId);
                foreach (var ext in new[] { ".htm", ".html" }) Set(c, @"Capabilities\FileAssociations", ext, ProgId);
            }
            using (var r = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))
                r.SetValue(Name, @"Software\Clients\StartMenuInternet\" + Name + @"\Capabilities");
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }

        public static void UnregisterBrowser()
        {
            using (var r = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", true))
                if (r != null) r.DeleteValue(Name, false);
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\Clients\StartMenuInternet\" + Name, false);
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + ProgId, false);
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }

        /// <summary>アプリの場所を移したときに、登録してあるパスを今の場所に直す</summary>
        public static void RefreshPaths()
        {
            try
            {
                if (StartupRegistered)
                    using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) k.SetValue(Name, Quoted);
                if (BrowserRegistered) RegisterBrowser();
            }
            catch (Exception ex) { Log.Error("win-register", ex); }
        }

        static void Set(RegistryKey root, string sub, string name, string value)
        {
            using (var k = root.CreateSubKey(sub)) k.SetValue(name, value);
        }

        [System.Runtime.InteropServices.DllImport("shell32.dll")]
        static extern void SHChangeNotify(int eventId, int flags, IntPtr a, IntPtr b);
    }
}
