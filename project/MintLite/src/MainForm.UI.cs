using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MintLite
{
    partial class MainForm
    {
        // ---------------------------------------------------------- 読み込み中の線(読み込み中だけタイマーを動かす)
        Timer progressTimer;
        float progress;
        bool progressOn;

        void PaintToolbar(object sender, PaintEventArgs e)
        {
            using (var pen = new Pen(theme.SepLine)) e.Graphics.DrawLine(pen, 0, toolbar.Height - 1, toolbar.Width, toolbar.Height - 1);
            if (progress > 0) using (var b = new SolidBrush(theme.Accent)) e.Graphics.FillRectangle(b, 0, toolbar.Height - 3, toolbar.Width * progress, 3);
        }

        void UpdateProgress()
        {
            bool busy = !closing && cur != null && cur.Busy;
            if (busy == progressOn) return;
            progressOn = busy;
            if (progressTimer == null)
            {
                progressTimer = new Timer { Interval = 16 };
                progressTimer.Tick += (s, e) =>
                {
                    if (progressOn) progress += (0.9f - progress) * 0.04f;
                    else { progress += (1.05f - progress) * 0.3f; if (progress >= 1f) { progress = 0; progressTimer.Stop(); } }
                    toolbar.Invalidate(new Rectangle(0, toolbar.Height - 3, toolbar.Width, 3), false);
                };
            }
            if (busy) progress = 0.08f;
            progressTimer.Start();
        }

        // ---------------------------------------------------------- タブのドラッグ並べ替え
        void MoveTab(int from, int to)
        {
            if (from < 0 || to < 0 || from >= tabs.Count || to >= tabs.Count || from == to) return;
            var t = tabs[from];
            if (t.Pinned != tabs[to].Pinned) return; // 固定タブとの間は越えない
            tabs.RemoveAt(from);
            tabs.Insert(to, t);
            bar.Dragged(to);
            RefreshBar();
        }

        // ---------------------------------------------------------- YouTube の画質の上限(映像のメモリを減らす)
        async Task CapVideoAsync(Tab t)
        {
            var q = S.VideoQuality == "480" ? "large" : S.VideoQuality == "720" ? "hd720" : S.VideoQuality == "1080" ? "hd1080" : null;
            Uri u;
            if (q == null || t.Web == null || !Uri.TryCreate(t.Url, UriKind.Absolute, out u) || !(u.Host == "www.youtube.com" || u.Host == "m.youtube.com")) return;
            try
            {
                await t.Web.ExecuteScriptAsync("(function(q){if(window.__mintCap)return;window.__mintCap=1;"
                    + "function cap(){var p=document.getElementById('movie_player');if(p&&p.setPlaybackQualityRange)p.setPlaybackQualityRange('tiny',q)}"
                    + "document.addEventListener('yt-navigate-finish',cap);document.addEventListener('loadedmetadata',cap,true);document.addEventListener('playing',cap,true);cap()})('" + q + "')");
            }
            catch (Exception ex) { Log.Error("video-cap", ex); }
        }

        // ---------------------------------------------------------- メモリの目標
        [StructLayout(LayoutKind.Sequential)]
        struct PROCESS_MEMORY_COUNTERS_EX2
        {
            public uint cb, PageFaultCount;
            public UIntPtr PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage, QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage, PrivateUsage, PrivateWorkingSetSize;
            public ulong SharedCommitUsage;
        }
        [DllImport("psapi.dll")] static extern bool GetProcessMemoryInfo(IntPtr process, ref PROCESS_MEMORY_COUNTERS_EX2 counters, uint size);

        /// <summary>タスクマネージャーの「メモリ」に近い値(プライベートワーキングセット)。古い Windows ではプライベートバイト。</summary>
        int TaskManagerMemoryMb()
        {
            long sum = 0;
            ForEachMintProcess(p =>
            {
                var c = new PROCESS_MEMORY_COUNTERS_EX2 { cb = (uint)Marshal.SizeOf(typeof(PROCESS_MEMORY_COUNTERS_EX2)) };
                sum += GetProcessMemoryInfo(p.Handle, ref c, c.cb) ? (long)c.PrivateWorkingSetSize.ToUInt64() : p.PrivateMemorySize64;
            });
            return (int)(sum / 1048576);
        }

        bool targetBusy;

        /// <summary>目標を超えていたら、古い裏のタブから1つずつ眠らせる。固定・音が出ている・入力中のタブは残す。</summary>
        async Task KeepMemoryTargetAsync()
        {
            if (targetBusy || closing || S.MemoryTargetMb <= 0 || TaskManagerMemoryMb() <= S.MemoryTargetMb) return;
            targetBusy = true;
            try
            {
                foreach (var t in tabs.Where(x => x != cur && x.Ctl != null && !x.Pinned).OrderBy(x => x.Last).ToList())
                {
                    if (closing || t == cur || t.Ctl == null || t.Web == null || t.Busy || t.Creating || t.Suspending || IsAudible(t) || MediaRecent(t)) continue;
                    if ((DateTime.Now - t.Last).TotalSeconds < 60) continue; // 切り替えたばかりのタブは残す
                    var w = t.Web;
                    if (t.Suspended) { w.Resume(); t.Suspended = false; }
                    var check = w.ExecuteScriptAsync("Array.prototype.some.call(document.querySelectorAll('input:not([type=hidden]),textarea'),function(e){return e.value!==e.defaultValue})||!!(document.activeElement&&document.activeElement.isContentEditable)");
                    if (await Task.WhenAny(check, Task.Delay(1500)) != check || check.Result != "false") continue;
                    if (closing || t == cur || t.Web != w) continue;
                    DisposeWebView(t);
                    RefreshBar();
                    break; // 次の回で効果を見てから続ける
                }
            }
            finally { targetBusy = false; }
        }
    }
}
