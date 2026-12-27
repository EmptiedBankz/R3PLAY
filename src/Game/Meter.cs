using System;
using System.Diagnostics;
using UnityEngine;

namespace R3.Game
{
    internal sealed class Meter
    {
        internal static readonly Meter Recording = new Meter(), Replay = new Meter(), Menus = new Meter();
        private readonly Stopwatch watch = new Stopwatch();
        private double total, worst, seconds, worstFrame;
        private int frames, slow, collections;

        internal void Reset() { total = worst = seconds = worstFrame = 0; frames = slow = 0; collections = GC.CollectionCount(0); }
        internal void Begin() => watch.Restart();
        internal void End()
        {
            double ms = watch.Elapsed.TotalMilliseconds;
            total += ms; if (ms > worst) worst = ms;
            float frame = Time.unscaledDeltaTime;
            seconds += frame; frames++;
            if (frame > 0.034f) slow++;
            if (frame > worstFrame) worstFrame = frame;
        }
        internal string Report(string what) => frames == 0 ? what + ": nothing measured"
            : $"{what}: {frames / Math.Max(0.001, seconds):F0} fps on average, slowest frame {worstFrame * 1000:F0} ms, {slow} of {frames} frames under 30 fps, "
            + $"R3PLAY used {total / frames:F2} ms per frame (worst {worst:F1}), {GC.CollectionCount(0) - collections} memory clean-ups";
    }
}
