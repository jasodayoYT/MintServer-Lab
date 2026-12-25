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

        Timer memTimer, notifyTimer, dlTimer;
        bool musicOn, closing, powerBusy, freezeBusy;
        FormWindowState lastWindowState;
        DateTime lastPressure = DateTime.MinValue;

        bool WindowIdle { get { return WindowState == FormWindowState.Minimized || Form.ActiveForm != this; } }

        void InitMem()
        {
            if (memTimer != null) return;
            memTimer = new Timer { Interval = 30000 };
            memTimer.Tick += (s, e) => MemTick();
            SchedulePower();
            Activated += OnActivationChanged;
            Deactivate += OnActivationChanged;
            Resize += OnWindowResize;
            Task.Run(() => CleanupJunk());
        }

        void OnActivationChanged(object sender, EventArgs e) { if (!closing) UpdateMusicMode(); }

        void OnWindowResize(object sender, EventArgs e)
        {
            if (closing || WindowState == lastWindowState) return;
            lastWindowState = WindowState;
            SyncVisibility();
            LayoutViews();
            ShowSideView(sideVisible);
            UpdateMusicMode();
            Emit("events.onWindowStateChanged", new { state = WindowState == FormWindowState.Minimized ? "minimized" : WindowState == FormWindowState.Maximized ? "maximized" : "normal" });
            Emit(WindowState == FormWindowState.Minimized ? "runtime.onSuspend" : "runtime.onResume", null);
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
            catch (Exception ex) { Log.Error("cleanup", ex); }
        }

        // ---------------------------------------------------------- タブの停止と再開
        // 停止は TrySuspendAsync / Resume だけを使う(MemoryUsageTargetLevel とは併用しない)。

        bool IsOnScreen(Tab t) { return (IsShown(t) || (t != null && t == sideTab && sideVisible)) && WindowState != FormWindowState.Minimized; }

        // Spotify Web Player と認証タブは、停止/再開後に再生セッションが復旧しない場合があるため、
        // バックグラウンドでも WebView2 を生かしたままにする。
        internal static bool IsSpotifyProtectedHost(string host)
        {
            if (string.IsNullOrWhiteSpace(host)) return false;
            host = host.Trim().TrimEnd('.');
            return HostEqualsOrSubdomain(host, "open.spotify.com") ||
                HostEqualsOrSubdomain(host, "accounts.spotify.com");
        }

        static bool HostEqualsOrSubdomain(string host, string domain)
        {
            return host.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
                (host.Length > domain.Length && host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase));
        }

        bool IsSpotifyProtected(Tab t)
        {
            if (t == null) return false;
            if (t.KeepAlive.Count > 0) return true; // プラグインが tabs.keepAlive を指定した
            string host = string.IsNullOrWhiteSpace(t.HostName) ? Blocker.ExtractHost(t.Url) : t.HostName;
            return IsSpotifyProtectedHost(host);
        }

        static bool IsAudible(Tab t)
        {
            try { return t.Web != null && t.Web.IsDocumentPlayingAudio; } catch { return false; }
        }

        void ShowTab(Tab t)
        {
            if (t == null || t.Ctl == null || t.Web == null) return;
            try
            {
                // TrySuspendAsync の成功状態はタブ側でも管理する。
                // WebView2.IsSuspended の値だけに依存すると、内部フラグとの不一致で
                // Resume() が呼ばれず、切り替えたタブが停止したままになることがある。
                bool shouldResume = t.Suspended;
                try { shouldResume = shouldResume || t.Web.IsSuspended; } catch { }
                if (shouldResume) t.Web.Resume();
                t.Suspended = false;
                t.Ctl.IsVisible = true;
            }
            catch (Exception ex) { Log.Error("resume", ex); }
        }

        /// <summary>最小化中は表示中のタブの描画を止め(音は止まらない)、戻したら再開する</summary>
        void SyncVisibility()
        {
            if (cur == null || cur.Ctl == null) return;
            if (WindowState == FormWindowState.Minimized) { try { cur.Ctl.IsVisible = false; } catch (Exception ex) { Log.Error("hide", ex); } }
            else ShowTab(cur);
            RefreshBar();
        }

        async Task<bool> SuspendTabAsync(Tab t)
        {
            if (closing || t.Closed || IsSpotifyProtected(t) || t.Ctl == null || t.Web == null || t.Suspended || t.Suspending || t.Busy || t.Creating) return false;
            if (IsOnScreen(t) || DateTime.Now < t.RetrySuspendAt) return false;
            var w = t.Web;
            t.Suspending = true;
            try
            {
                t.HasInput = await HasInputAsync(w); // 停止中はページが変わらないので、ここで調べておく
                await CollectGarbageAsync(w); // 裏に回ったページの使い終わった JavaScript のメモリを返す
                if (closing || t.Closed || t.Web != w || IsOnScreen(t)) return false;
                t.Ctl.IsVisible = false; // 非表示にしてからでないと停止できない
                bool ok = await w.TrySuspendAsync();
                if (closing || t.Closed || t.Web != w) return false;
                if (!ok) { t.RetrySuspendAt = DateTime.Now.AddMinutes(5); return false; }
                // 待っている間に表示されたり音が鳴り始めたら、すぐ戻す
                if (IsOnScreen(t)) { ShowTab(t); return false; }
                if (IsAudible(t)) { w.Resume(); return false; }
                t.Suspended = true;
                return true;
            }
            catch (Exception ex)
            {
                t.RetrySuspendAt = DateTime.Now.AddMinutes(5);
                Log.Error("suspend", ex);
                if (!closing && !t.Closed && t.Web == w && IsOnScreen(t)) ShowTab(t);
                return false;
            }
            finally { t.Suspending = false; }
        }

        const string InputCheckScript = "Array.prototype.some.call(document.querySelectorAll('input:not([type=hidden]),textarea'),function(e){return e.value!==e.defaultValue})||!!(document.activeElement&&document.activeElement.isContentEditable)";

        /// <summary>入力中の内容があるか。調べられないときは「ある」とみなして残す。</summary>
        static async Task<bool> HasInputAsync(CoreWebView2 w)
        {
            try
            {
                var check = w.ExecuteScriptAsync(InputCheckScript);
                if (await Task.WhenAny(check, Task.Delay(1500)) != check) return true;
                return await check != "false";
            }
            catch { return true; }
        }

        /// <summary>タブの WebView2 を破棄する(タブを閉じる・スリープ・手動解放で共通)</summary>
        void DisposeWebView(Tab t)
        {
            CancelTranslation(t);
            var c = t.Ctl;
            ForgetWorlds(t.Web);
            t.Ctl = null; t.Web = null; t.Suspended = false; t.HasInput = false; t.Filtered = false; t.FilteredExtra = false; t.CosmeticId = null; t.Busy = false;
            if (c != null) { try { c.Close(); } catch (Exception ex) { Log.Error("close-webview", ex); } }
        }

        double SleepAfterSeconds(Tab t) { return t.Priority < 0 ? Math.Min(60, S.SleepMinutes * 60) : S.SleepMinutes * 60; }

        async Task PowerTickAsync()
        {
            if (powerBusy || closing) return; // 前の回が終わっていなければ重ねて走らせない
            powerBusy = true;
            try
            {
                if (cur != null) cur.Last = DateTime.Now;
                var now = DateTime.Now;
                bool changed = false;
                foreach (var t in tabs.ToList())
                {
                    if (closing) return;
                    if (IsShown(t) || t.Closed || IsSpotifyProtected(t) || t.Ctl == null || t.Busy || t.Creating || t.Suspending) continue;
                    var idleSec = (now - t.Last).TotalSeconds;
                    if (idleSec < S.SuspendSeconds || MediaRecent(t)) continue;
                    if (S.Sleep && !t.Pinned && t.Priority < 1 && idleSec >= SleepAfterSeconds(t))
                    {
                        if (t.Suspended && t.HasInput) continue; // 入力中の内容は消さない
                        var w = t.Web;
                        if (t.Suspended || !await HasInputAsync(w))
                        {
                            if (!closing && !IsShown(t) && t.Web == w) { DisposeWebView(t); changed = true; }
                            continue;
                        }
                    }
                    if (await SuspendTabAsync(t)) changed = true;
                }
                if (changed) RefreshBar();
            }
            finally { powerBusy = false; SchedulePower(); }
        }

        /// <summary>
        /// 一定間隔で全タブを調べる代わりに、次に何かすべき時刻まで眠る。対象がなければタイマーは止める。
        /// </summary>
        void SchedulePower()
        {
            if (closing || powerBusy) return;
            var now = DateTime.Now;
            double next = double.MaxValue;
            bool hasBackground = false;
            foreach (var t in tabs)
            {
                if (IsShown(t)) { t.Last = now; continue; }
                if (t.Closed || t.Ctl == null || IsSpotifyProtected(t)) continue;
                hasBackground = true;
                double due = double.MaxValue;
                if (!t.Suspended) due = S.SuspendSeconds - (now - t.Last).TotalSeconds;
                else if (S.Sleep && !t.Pinned && t.Priority < 1 && !t.HasInput) due = SleepAfterSeconds(t) - (now - t.Last).TotalSeconds;
                if (due <= 0 && (MediaRecent(t) || t.Busy || now < t.RetrySuspendAt)) due = 60; // 今は止められないので後でもう一度
                next = Math.Min(next, due);
            }
            powerTimer.Stop();
            if (next < double.MaxValue) { powerTimer.Interval = (int)(Math.Max(1, Math.Min(3600, next + 0.5)) * 1000); powerTimer.Start(); }
            if (memTimer != null)
            {
                // メモリ監視は、止める対象(裏のタブ)がある時だけ動かす
                bool need = hasBackground && (S.MemoryKeeper != "off" || S.MusicMode || S.MemoryTargetMb > 0);
                if (need != memTimer.Enabled) memTimer.Enabled = need;
            }
        }

        /// <summary>「読み込んだままのタブの上限」を超えた分は、古いものからスリープする(既定はオフ)</summary>
        void EnforceTabLimit()
        {
            if (S.MaxLiveTabs <= 0 || closing) return;
            var live = tabs.Where(t => !IsShown(t) && t.Ctl != null).OrderByDescending(t => t.Last).ToList();
            bool changed = false;
            foreach (var t in live.Skip(Math.Max(0, S.MaxLiveTabs - 1)))
            {
                if (IsSpotifyProtected(t) || t.Pinned || t.Priority > 0 || t.Busy || t.Creating || t.Suspending || (t.Suspended && t.HasInput) || MediaRecent(t)) continue;
                DisposeWebView(t); changed = true;
            }
            if (changed) RefreshBar();
        }

        // ---------------------------------------------------------- OSのメモリが少ないときだけの対応

        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

        static int MemoryLoadPercent()
        {
            var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
            return GlobalMemoryStatusEx(ref m) ? (int)m.dwMemoryLoad : 0;
        }

        void MemTick()
        {
            if (closing) return;
            UpdateMusicMode();
            Fire(KeepMemoryTargetAsync());
            if (S.MemoryKeeper == "off" || (DateTime.Now - lastPressure).TotalSeconds < 60) return;
            if (MemoryLoadPercent() < (S.MemoryKeeper == "strong" ? 75 : 90)) return;
            lastPressure = DateTime.Now;
            Fire(FreezeOthersAsync()); // 強制的な追い出しはせず、裏のタブを早めに停止する
        }

        /// <summary>裏で音楽・動画の音だけ流しているときは、他のタブを止めて優先度を下げる</summary>
        void UpdateMusicMode()
        {
            if (closing) return;
            bool want = S.MusicMode && WindowIdle && (tabs.Any(IsAudible) || (sideTab != null && IsAudible(sideTab)));
            if (want != musicOn) SetMusicMode(want);
            else if (musicOn) Fire(FreezeOthersAsync());
        }

        void SetMusicMode(bool on)
        {
            musicOn = on;
            SetPriority(on ? ProcessPriorityClass.BelowNormal : ProcessPriorityClass.Normal);
            if (on) Fire(FreezeOthersAsync());
        }

        /// <summary>画面に出ておらず音も出ていないタブを停止する</summary>
        async Task FreezeOthersAsync()
        {
            if (freezeBusy || closing) return;
            freezeBusy = true;
            try
            {
                bool changed = false;
                foreach (var t in tabs.ToList())
                {
                    if (closing) return;
                    if (IsSpotifyProtected(t) || IsAudible(t) || t.AudibleUntil > DateTime.Now) continue;
                    if (await SuspendTabAsync(t)) changed = true;
                }
                if (changed) RefreshBar();
            }
            finally { freezeBusy = false; }
        }

        // ---------------------------------------------------------- プロセスとメモリの計測

        [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize);

        int[] pidCache;
        DateTime pidAt, memAt;
        int memWs, memPrivate;

        /// <summary>自分と WebView2 のプロセス(2秒だけ使い回す)</summary>
        int[] MintPids()
        {
            if (pidCache != null && (DateTime.Now - pidAt).TotalSeconds < 2) return pidCache;
            var ids = new List<int>();
            using (var p = Process.GetCurrentProcess()) ids.Add(p.Id);
            try { if (env != null) ids.AddRange(env.GetProcessInfos().Select(i => i.ProcessId)); }
            catch (Exception ex) { Log.Error("process-list", ex); }
            pidCache = ids.Distinct().ToArray();
            pidAt = DateTime.Now;
            return pidCache;
        }

        void ForEachMintProcess(Action<Process> action)
        {
            foreach (int pid in MintPids())
            {
                try { using (var p = Process.GetProcessById(pid)) action(p); }
                catch (ArgumentException) { } // 終了済み
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
        }

        void MeasureMemory()
        {
            if ((DateTime.Now - memAt).TotalSeconds < 1) return;
            long ws = 0, pv = 0;
            ForEachMintProcess(p => { ws += p.WorkingSet64; pv += p.PrivateMemorySize64; });
            memWs = (int)(ws / 1048576); memPrivate = (int)(pv / 1048576);
            memAt = DateTime.Now;
        }

        /// <summary>ワーキングセットの合計(プロセス間の共有分は重複して数える)</summary>
        int GetTotalMemoryMb() { return TaskManagerMemoryMb(); }

        /// <summary>「未使用メモリを解放」ボタン専用。自動では呼ばない。</summary>
        void TrimWorkingSets()
        {
            ForEachMintProcess(p => SetProcessWorkingSetSize(p.Handle, new IntPtr(-1), new IntPtr(-1)));
            memAt = DateTime.MinValue;
        }

        /// <summary>MintLite 本体だけの優先度を変える。WebView2 側を下げると音声の処理まで遅れて音が途切れる。</summary>
        void SetPriority(ProcessPriorityClass pc)
        {
            try { using (var p = Process.GetCurrentProcess()) p.PriorityClass = pc; }
            catch (System.ComponentModel.Win32Exception ex) { Log.Error("priority", ex); }
        }

        // ---------------------------------------------------------- 内部ページへの通知(ポーリングしない)

        bool ShowingPage(string url) { return cur != null && cur.Web != null && IsOnScreen(cur) && cur.Url != null && cur.Url.StartsWith(url, StringComparison.OrdinalIgnoreCase); }

        const string TasksUrl = "https://mint.example/tasks.html", DownloadsUrl = "https://mint.example/downloads.html";

        /// <summary>タブの追加・削除・停止・再開をまとめて、表示中のタスク画面へ知らせる</summary>
        void NotifyTasks()
        {
            if (closing || !ShowingPage(TasksUrl)) return;
            if (notifyTimer == null)
            {
                notifyTimer = new Timer { Interval = 250 };
                notifyTimer.Tick += (s, e) => { notifyTimer.Stop(); if (!closing && ShowingPage(TasksUrl)) SendTasksToWeb(cur.Web, false); };
            }
            if (!notifyTimer.Enabled) notifyTimer.Start();
        }

        void NotifyDownloads()
        {
            if (closing) return;
            if (dlTimer == null)
            {
                dlTimer = new Timer { Interval = 500 };
                dlTimer.Tick += (s, e) =>
                {
                    dlTimer.Stop();
                    if (!closing && ShowingPage(DownloadsUrl)) Post(cur.Web, new { cmd = "downloadsData", items = DOWNLOADS });
                };
            }
            if (!dlTimer.Enabled) dlTimer.Start(); // 0.5秒に1回まで
        }

        void Post(CoreWebView2 web, object message)
        {
            try { if (web != null) web.PostWebMessageAsJson(Store.J.Serialize(message)); }
            catch (Exception ex) { Log.Error("post-message", ex); }
        }

        // ---------------------------------------------------------- 終了処理

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            closing = true;
            try { if (clipText != null && Clipboard.ContainsText() && Clipboard.GetText() == clipText) Clipboard.Clear(); } catch { }
            foreach (var tm in new[] { powerTimer, memTimer, notifyTimer, dlTimer, progressTimer, toastTimer, cardTimer, sugTimer, clipTimer })
                if (tm != null) { tm.Stop(); tm.Dispose(); }
            Activated -= OnActivationChanged; Deactivate -= OnActivationChanged; Resize -= OnWindowResize;
            ClosePluginHost();
            foreach (var t in tabs)
            {
                CancelTranslation(t);
                if (!S.ClearOnExit) DisposeWebView(t); // 終了時消去の途中は閉じない(従来どおりプロセス終了に任せる)
            }
            base.OnFormClosed(e);
        }

        // ======================================================= 保存場所

        void ChooseFolder(CoreWebView2 web, string kind)
        {
            string title = kind == "data" ? "Tsubame のデータの保存先(この中に MintLite フォルダを作ります)" : "ダウンロードの保存先を選んでください";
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
                var dr = MessageBox.Show(this, "保存先を次の場所に変更します。\n\n" + target + "\n\nいま再起動して移動しますか？\n(キャッシュは移さず、新しい場所で作り直します)", "Tsubame", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (dr == DialogResult.Yes)
                {
                    string exe = Application.ExecutablePath;
                    Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 4 127.0.0.1 >nul & start \"\" \"" + exe + "\"") { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
                    Close();
                }
                else ToastTo(web, "次に起動したときに移動します");
            }
            catch (Exception ex) { MessageBox.Show(this, "設定できませんでした: " + ex.Message, "Tsubame"); }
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
