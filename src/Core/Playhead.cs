using System;

namespace R3.Core
{
    public sealed class Playhead
    {
        public static readonly float[] Speeds = { 0.05f, 0.1f, 0.25f, 0.5f, 1f, 2f, 4f, 8f, 16f };
        public float Length { get; private set; }
        public float Time { get; private set; }
        public float Speed { get; private set; } = 1f;
        public bool Playing { get; set; }
        public bool Reverse { get; set; }
        public float? LoopFrom { get; private set; }
        public float? LoopTo { get; private set; }
        public bool Looping => LoopFrom.HasValue && LoopTo.HasValue;
        public int Jumps { get; private set; }

        public Playhead(float length) { Length = Math.Max(0, length); }

        public void Advance(float realSeconds)
        {
            if (!Playing || !(realSeconds > 0)) return;
            float next = Time + realSeconds * Speed * (Reverse ? -1 : 1);
            if (Looping && !Reverse && Time <= LoopTo && next >= LoopTo) { Jump(LoopFrom.Value); return; }
            if (Looping && Reverse && Time >= LoopFrom && next <= LoopFrom) { Jump(LoopTo.Value); return; }
            if (next >= Length) { Time = Length; Playing = false; return; }
            if (next <= 0) { Time = 0; Playing = false; Reverse = false; return; }
            Time = next;
        }

        public void Toggle()
        {
            if (!Playing && !Reverse && Time >= Length) Jump(0);
            Playing = !Playing;
        }

        public void Jump(float time)
        {
            Time = float.IsNaN(time) ? 0 : Math.Max(0, Math.Min(Length, time));
            Jumps++;
        }

        public void Skip(float seconds) => Jump(Time + seconds);

        public void SetSpeed(float speed) => Speed = Math.Max(Speeds[0], Math.Min(Speeds[Speeds.Length - 1], speed));

        public void StepSpeed(int direction)
        {
            int nearest = 0;
            for (int i = 1; i < Speeds.Length; i++)
                if (Math.Abs(Speeds[i] - Speed) < Math.Abs(Speeds[nearest] - Speed)) nearest = i;
            Speed = Speeds[Math.Max(0, Math.Min(Speeds.Length - 1, nearest + direction))];
        }

        public void MarkIn()
        {
            LoopFrom = Time;
            if (LoopTo.HasValue && LoopTo.Value - Time < 0.2f) LoopTo = null;
        }

        public void MarkOut()
        {
            LoopTo = Time;
            if (LoopFrom.HasValue && Time - LoopFrom.Value < 0.2f) LoopFrom = null;
        }

        public void ClearLoop() { LoopFrom = null; LoopTo = null; }

        public static string Clock(float seconds)
        {
            if (!(seconds > 0)) seconds = 0;
            int whole = (int)seconds;
            string text = (whole / 60 % 60).ToString("00") + ":" + (whole % 60).ToString("00");
            return whole >= 3600 ? whole / 3600 + ":" + text : text;
        }
    }
}
