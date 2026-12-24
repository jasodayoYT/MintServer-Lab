using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace MintLite
{
    partial class MainForm
    {
        readonly List<string> pendingLinks = new List<string>();

        /// <summary>他のアプリから開いたリンクを新しいタブで受け取る(シークレットウィンドウは受け取らない)</summary>
        void StartLinkListener()
        {
            if (inPrivate) return;
            SingleInstance.Listen(url =>
            {
                try
                {
                    if (closing || !IsHandleCreated) return;
                    BeginInvoke((Action)(() =>
                    {
                        if (closing) return;
                        if (!sessionReady) { pendingLinks.Add(url); return; } // 前回のタブを開き終えてから開く
                        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                        Activate();
                        Fire(SelectTabAsync(AddTab(url, null, true)));
                    }));
                }
                catch (Exception ex) { Log.Error("open-link", ex); }
            });
        }

        bool HandleWindowsMessage(Tab t, string cmd, Dictionary<string, object> msg)
        {
            if (cmd != "getWindowsState" && cmd != "setStartup" && cmd != "registerBrowser" && cmd != "unregisterBrowser") return false;
            try
            {
                if (cmd == "setStartup") WindowsIntegration.SetStartup(msg.ContainsKey("on") && Convert.ToBoolean(msg["on"]));
                else if (cmd == "registerBrowser")
                {
                    WindowsIntegration.RegisterBrowser();
                    // Windows 11 は Tsubame の項目を直接開ける。古い Windows では標準アプリの一覧が開く。
                    Process.Start(new ProcessStartInfo("ms-settings:defaultapps?registeredAppUser=" + WindowsIntegration.Name) { UseShellExecute = true });
                }
                else if (cmd == "unregisterBrowser") WindowsIntegration.UnregisterBrowser();
            }
            catch (Exception ex) { Log.Error("win-setting", ex); ToastTo(t.Web, "Windows の設定を変えられませんでした"); }
            SendWindowsState(t.Web);
            return true;
        }

        void SendWindowsState(CoreWebView2 web)
        {
            try
            {
                web.PostWebMessageAsJson(Store.J.Serialize(new
                {
                    cmd = "windowsState",
                    startup = WindowsIntegration.StartupRegistered,
                    startupBlocked = WindowsIntegration.StartupBlocked,
                    registered = WindowsIntegration.BrowserRegistered,
                    isDefault = WindowsIntegration.IsDefaultBrowser
                }));
            }
            catch (Exception ex) { Log.Error("win-state", ex); }
        }
    }
}
