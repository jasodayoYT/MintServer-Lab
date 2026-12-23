using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Forms;

namespace MintLite
{
    /// <summary>画面全体で1つのタイマーを使う小さなアニメーション。動くものがない間はタイマーを止める(CPU 0%)。</summary>
    static class Anim
    {
        class Tween { public long Start; public int Ms; public Action<float> Apply; public Action Done; }

        static readonly Dictionary<object, Tween> list = new Dictionary<object, Tween>();
        static readonly Stopwatch clock = Stopwatch.StartNew();
        static Timer timer;

        /// <summary>設定の「アニメーション」</summary>
        public static bool UserEnabled = true;

        /// <summary>Windows の視覚効果がオフのときや、リモートデスクトップでは動かさない</summary>
        public static bool Enabled { get { return UserEnabled && SystemInformation.UIEffectsEnabled && !SystemInformation.TerminalServerSession; } }

        /// <summary>apply には 0→1(終わりがゆっくり)を渡す。同じ key で呼ぶと前の動きを置き換える。</summary>
        public static void Run(object key, int ms, Action<float> apply, Action done = null)
        {
            if (!Enabled || ms <= 0) { list.Remove(key); apply(1f); if (done != null) done(); return; }
            list[key] = new Tween { Start = clock.ElapsedMilliseconds, Ms = ms, Apply = apply, Done = done };
            if (timer == null) { timer = new Timer { Interval = 15 }; timer.Tick += (s, e) => Tick(); }
            apply(0f);
            timer.Start();
        }

        public static void Cancel(object key) { list.Remove(key); }

        static void Tick()
        {
            long now = clock.ElapsedMilliseconds;
            foreach (var kv in new List<KeyValuePair<object, Tween>>(list))
            {
                var tw = kv.Value;
                Tween current;
                if (!list.TryGetValue(kv.Key, out current) || current != tw) continue;
                var control = kv.Key as Control ?? (kv.Key is Tuple<Control, string> ? ((Tuple<Control, string>)kv.Key).Item1 : null);
                if (control != null && control.IsDisposed) { list.Remove(kv.Key); continue; }
                float x = Math.Min(1f, (now - tw.Start) / (float)tw.Ms), inv = 1f - x;
                try { tw.Apply(1f - inv * inv * inv); }
                catch (Exception ex) { Log.Error("anim", ex); x = 1f; }
                if (x >= 1f && list.TryGetValue(kv.Key, out current) && current == tw)
                {
                    list.Remove(kv.Key);
                    if (tw.Done != null) tw.Done();
                }
            }
            if (list.Count == 0) timer.Stop();
        }
    }
}
