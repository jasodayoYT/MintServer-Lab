using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Security.Credentials.UI;

namespace MintLite
{
    /// <summary>
    /// 保存したパスワードを見る前の本人確認(Chrome と同じ考え方)。
    /// Windows Hello(PIN・指紋・顔)が使える端末はそれを、使えない端末は Windows のサインインパスワードを確認する。
    /// </summary>
    static class WinAuth
    {
        [ComImport, Guid("39E050C3-4E74-441A-8DC0-B81104DF949C"), InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
        interface IUserConsentVerifierInterop
        {
            IAsyncOperation<UserConsentVerificationResult> RequestVerificationForWindowAsync(IntPtr appWindow, [MarshalAs(UnmanagedType.HString)] string message, [In] ref Guid riid);
        }

        static IUserConsentVerifierInterop Factory() { return (IUserConsentVerifierInterop)WindowsRuntimeMarshal.GetActivationFactory(typeof(UserConsentVerifier)); }

        /// <summary>自己テスト用: Windows Hello の API を呼び出せるか(画面は出さない)</summary>
        public static string Probe()
        {
            var t = UserConsentVerifier.CheckAvailabilityAsync().AsTask();
            if (!t.Wait(10000)) throw new TimeoutException();
            return t.Result + (Factory() != null ? "" : "?");
        }

        public static async Task<bool> VerifyAsync(IntPtr window, string message)
        {
            try
            {
                if (await UserConsentVerifier.CheckAvailabilityAsync() == UserConsentVerifierAvailability.Available)
                {
                    var iid = typeof(IAsyncOperation<UserConsentVerificationResult>).GUID;
                    var r = await Factory().RequestVerificationForWindowAsync(window, message, ref iid);
                    if (r == UserConsentVerificationResult.Verified) return true;
                    if (r == UserConsentVerificationResult.Canceled || r == UserConsentVerificationResult.RetriesExhausted) return false;
                }
            }
            catch (Exception ex) { Log.Error("windows-hello", ex); }
            return VerifyPassword(window, message);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct CREDUI_INFO { public int cbSize; public IntPtr hwndParent; public string pszMessageText; public string pszCaptionText; public IntPtr hbmBanner; }

        [DllImport("credui.dll", CharSet = CharSet.Unicode)]
        static extern int CredUIPromptForWindowsCredentials(ref CREDUI_INFO info, int authError, ref uint authPackage, IntPtr inBuffer, uint inSize, out IntPtr outBuffer, out uint outSize, ref bool save, int flags);
        [DllImport("credui.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CredUnPackAuthenticationBuffer(int flags, IntPtr buffer, uint size, StringBuilder user, ref int userLen, StringBuilder domain, ref int domainLen, StringBuilder password, ref int passwordLen);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool LogonUser(string user, string domain, string password, int type, int provider, out IntPtr token);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        static bool VerifyPassword(IntPtr window, string message)
        {
            var info = new CREDUI_INFO { cbSize = Marshal.SizeOf(typeof(CREDUI_INFO)), hwndParent = window, pszCaptionText = "MintLite", pszMessageText = message };
            int error = 0;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                uint package = 0, size; IntPtr buffer; bool save = false;
                if (CredUIPromptForWindowsCredentials(ref info, error, ref package, IntPtr.Zero, 0, out buffer, out size, ref save, 0x200 /* 現在のユーザー */) != 0) return false;
                var user = new StringBuilder(514); var domain = new StringBuilder(514); var pw = new StringBuilder(514);
                int u = user.Capacity, d = domain.Capacity, p = pw.Capacity;
                try
                {
                    if (CredUnPackAuthenticationBuffer(1, buffer, size, user, ref u, domain, ref d, pw, ref p) && IsCurrentUser(user.ToString(), pw.ToString())) return true;
                }
                finally { pw.Clear(); Marshal.FreeCoTaskMem(buffer); }
                error = 1326; // ユーザー名かパスワードが違う
            }
            return false;
        }

        /// <summary>入力されたのが「いまサインインしている本人」の正しいパスワードかを確かめる</summary>
        static bool IsCurrentUser(string name, string password)
        {
            string domain = null; int i = name.IndexOf('\\');
            if (i >= 0) { domain = name.Substring(0, i); name = name.Substring(i + 1); }
            IntPtr token;
            if (LogonUser(name, domain, password, 2, 0, out token))
            {
                try { using (var id = new WindowsIdentity(token)) using (var me = WindowsIdentity.GetCurrent()) return id.User == me.User; }
                finally { CloseHandle(token); }
            }
            // 1327: パスワードを設定していないアカウントは LogonUser が拒否する
            return Marshal.GetLastWin32Error() == 1327 && password.Length == 0 && string.Equals(name, Environment.UserName, StringComparison.OrdinalIgnoreCase);
        }
    }
}
