using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace MintLite
{
    partial class MainForm
    {
        // ======================================================= メモリ維持 / 音楽モード

        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO p);

        static double IdleSeconds()
        {
            var li = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
            if (!GetLastInputInfo(ref li)) return 0;
            return unchecked((uint)Environment.TickCount - li.dwTime) / 1000.0;
        }

        Timer memTimer;
        bool musicOn;
        DateTime lastTrim = DateTime.MinValue;

        bool WindowIdle { get { return WindowState == FormWindowState.Minimized || Form.ActiveForm != this; } }

        void InitMem()
        {
            if (memTimer != null) return;
            memTimer = new Timer { Interval = 15000 };
            memTimer.Tick += (s, e) => MemTick();
            memTimer.Start();
            Activated += (s, e) => UpdateMusicMode();
            Deactivate += (s, e) => { UpdateMusicMode(); if (S.MemoryKeeper != "off") BeginInvoke((Action)(() => TrimWorkingSets())); };
            Resize += (s, e) => UpdateMusicMode();
            Task.Run(() => CleanupJunk());
        }

        static void CleanupJunk()
        {
            try
            {
                string u = Updater.UpdateDir;
                if (!Directory.Exists(u)) return;
                foreach (string d in Directory.GetDirectories(u)) try { Directory.Delete(d, true); } catch { }
                foreach (string f in Directory.GetFiles(u, "*.zip")) try { File.Delete(f); } catch { }
                foreach (string f in Directory.GetFiles(u, "*.part")) try { File.Delete(f); } catch { }
            }
            catch { }
        }

        bool AnyAudible()
        {
            foreach (var t in tabs) { try { if (t.Web != null && t.Web.IsDocumentPlayingAudio) return true; } catch { } }
            return false;
        }

        void MemTick()
        {
            try
            {
                string mode = S.MemoryKeeper;
                bool idle = WindowIdle;
                double span = (DateTime.Now - lastTrim).TotalSeconds;
                bool doTrim = musicOn ? span >= 30
                    : mode == "strong" ? span >= 15
                    : mode == "standard" && (idle || IdleSeconds() >= 20) && span >= 45;
                if (doTrim) { lastTrim = DateTime.Now; TrimWorkingSets(); }
                UpdateMusicMode();
            }
            catch { }
        }

        /// <summary>裏で音楽・動画の音だけ流しているときは最軽量: 描画を止め、メモリを抑え、優先度を下げ、他のタブを止める</summary>
        void UpdateMusicMode()
        {
            if (!S.MusicMode) { if (musicOn) SetMusicMode(false); return; }
            bool want = WindowIdle && AnyAudible();
            if (want != musicOn) SetMusicMode(want);
            else if (musicOn) FreezeOthers();
        }

        void SetMusicMode(bool on)
        {
            musicOn = on;
            try
            {
                foreach (var t in tabs.ToList())
                {
                    if (t.Ctl == null || t.Web == null) continue;
                    bool audible = false;
                    try { audible = t.Web.IsDocumentPlayingAudio; } catch { }
                    if (on)
                    {
                        try { t.Web.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low; } catch { }
                        if (t == cur && WindowState == FormWindowState.Minimized) { try { t.Ctl.IsVisible = false; } catch { } }
                    }
                    else
                    {
                        if (t == cur) { try { t.Ctl.IsVisible = true; t.Web.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal; } catch { } }
                        else if (audible) { try { t.Web.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal; } catch { } }
                    }
                }
                SetPriority(on ? ProcessPriorityClass.BelowNormal : ProcessPriorityClass.Normal);
                if (on) { FreezeOthers(); lastTrim = DateTime.Now; TrimWorkingSets(); }
            }
            catch { }
        }

        /// <summary>音が出ていないタブは今すぐ一時停止(CPU 0)にする</summary>
        async void FreezeOthers()
        {
            try
            {
                foreach (var t in tabs.ToList())
                {
                    if (t.Ctl == null || t.Web == null || t.Suspended || t.Busy) continue;
                    if (t == cur && WindowState != FormWindowState.Minimized) continue;
                    bool audible = false;
                    try { audible = t.Web.IsDocumentPlayingAudio; } catch { }
                    if (audible || t.AudibleUntil > DateTime.Now) continue;
                    try { t.Ctl.IsVisible = false; if (await t.Web.TrySuspendAsync()) t.Suspended = true; } catch { }
                }
                RefreshBar();
            }
            catch { }
        }

        static void SetPriority(ProcessPriorityClass pc)
        {
            foreach (int pid in GetMintProcessTreeIds())
                try { using (var p = Process.GetProcessById(pid)) p.PriorityClass = pc; } catch { }
        }

        // ======================================================= 保存場所

        void ChooseFolder(CoreWebView2 web, string kind)
        {
            string title = kind == "data" ? "MintLite のデータの保存先(この中に MintLite フォルダを作ります)" : "ダウンロードの保存先を選んでください";
            using (var d = new FolderBrowserDialog { Description = title, ShowNewFolderButton = true })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                if (kind == "download")
                {
                    S.DownloadDir = d.SelectedPath;
                    if (!inPrivate) Store.Save("settings.json", S);
                    SendSettingsToWeb(web);
                    ToastTo(web, "ダウンロードの保存先を変更しました");
                    return;
                }
                string target = d.SelectedPath.TrimEnd('\\');
                if (!string.Equals(Path.GetFileName(target), "MintLite", StringComparison.OrdinalIgnoreCase)) target = Path.Combine(target, "MintLite");
                ScheduleMove(target, web);
            }
        }

        void ScheduleMove(string target, CoreWebView2 web)
        {
            try
            {
                Directory.CreateDirectory(Store.DefaultDir);
                File.WriteAllText(Path.Combine(Store.DefaultDir, "move-to.txt"), target);
                var dr = MessageBox.Show(this, "保存先を次の場所に変更します。\n\n" + target + "\n\nいま再起動して移動しますか？\n(キャッシュは移さず、新しい場所で作り直します)", "MintLite", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (dr == DialogResult.Yes)
                {
                    string exe = Application.ExecutablePath;
                    Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 4 127.0.0.1 >nul & start \"\" \"" + exe + "\"") { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
                    Close();
                }
                else ToastTo(web, "次に起動したときに移動します");
            }
            catch (Exception ex) { MessageBox.Show(this, "設定できませんでした: " + ex.Message, "MintLite"); }
        }

        async Task SendStorageInfoAsync(CoreWebView2 web)
        {
            long size = await Task.Run(() => Store.DirSize(Store.Dir));
            try { web.PostWebMessageAsJson(Store.J.Serialize(new { cmd = "storageInfo", dir = Store.Dir, defaultDir = Store.DefaultDir, mb = Math.Round(size / 1048576.0, 1), downloadDir = S.DownloadDir ?? "" })); } catch { }
        }

        async Task ClearCacheAsync(CoreWebView2 web)
        {
            try
            {
                await web.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.DiskCache | CoreWebView2BrowsingDataKinds.CacheStorage);
                ToastTo(web, "キャッシュを消去しました");
            }
            catch (Exception ex) { ToastTo(web, "失敗しました: " + ex.Message); }
            await SendStorageInfoAsync(web);
        }
    }
}
