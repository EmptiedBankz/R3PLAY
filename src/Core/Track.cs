using System;
using System.Collections.Generic;

namespace R3.Core
{
    public sealed class Thinner
    {
        private readonly float distance, degrees, longestGap;
        private readonly List<Pose> waiting = new List<Pose>();
        private Pose anchor;
        private bool started, resting;
        private const int MostWaiting = 48;

        public Thinner(float distance, float degrees, float longestGap = 4f)
        { this.distance = distance; this.degrees = degrees; this.longestGap = longestGap; }

        public bool Offer(Pose sample, out Pose keep)
        {
            keep = sample;
            if (!started) { started = true; anchor = sample; return true; }
            if (sample.Time <= (waiting.Count > 0 ? waiting[waiting.Count - 1].Time : anchor.Time)) return false;
            bool same = Same(sample);
            if (same && resting && waiting.Count > 0 && sample.Time - anchor.Time <= longestGap)
            {
                waiting[waiting.Count - 1] = sample;
                return false;
            }
            if (waiting.Count > 0 && (waiting.Count >= MostWaiting || !Straight(sample)))
            {
                keep = anchor = waiting[waiting.Count - 1];
                waiting.Clear();
                waiting.Add(sample);
                resting = Same(sample);
                return true;
            }
            resting = same && (waiting.Count == 0 || resting);
            waiting.Add(sample);
            return false;
        }

        private bool Same(Pose sample)
        {
            if (sample.State != anchor.State) return false;
            float near = distance * 0.25f;
            Vec off = sample.Position - anchor.Position;
            if (Math.Abs(off.X) > near || Math.Abs(off.Y) > near || Math.Abs(off.Z) > near) return false;
            Rot a = sample.Rotation, b = anchor.Rotation;
            float sign = Rot.Dot(a, b) < 0 ? -1 : 1;
            float x = a.X - sign * b.X, y = a.Y - sign * b.Y, z = a.Z - sign * b.Z, w = a.W - sign * b.W;
            float chord = degrees * 0.25f * 0.00872665f;
            return x * x + y * y + z * z + w * w <= chord * chord;
        }

        public bool Finish(out Pose keep)
        {
            keep = default;
            if (waiting.Count == 0) return false;
            keep = anchor = waiting[waiting.Count - 1];
            waiting.Clear();
            return true;
        }

        private bool Straight(Pose next)
        {
            float span = next.Time - anchor.Time;
            if (span > longestGap) return false;
            foreach (Pose middle in waiting)
            {
                if (middle.State != anchor.State || middle.State != next.State) return false;
                float t = (middle.Time - anchor.Time) / span;
                if ((Vec.Lerp(anchor.Position, next.Position, t) - middle.Position).Length > distance) return false;
                if (Rot.Degrees(Rot.Slerp(anchor.Rotation, next.Rotation, t), middle.Rotation) > degrees) return false;
            }
            return true;
        }
    }

    public sealed class Track
    {
        private Pose[] keys = new Pose[4];
        private int cursor;
        public int Count { get; private set; }
        public Pose this[int index] => keys[index];
        public float Start => Count == 0 ? 0 : keys[0].Time;
        public float End => Count == 0 ? 0 : keys[Count - 1].Time;

        public void Add(Pose key)
        {
            if (Count > 0 && key.Time <= keys[Count - 1].Time) return;
            if (Count == keys.Length) Array.Resize(ref keys, Count * 2);
            keys[Count++] = key;
        }

        public int Find(float time)
        {
            if (Count == 0) return 0;
            int i = Math.Min(cursor, Count - 1);
            if (keys[i].Time <= time)
                for (int step = 0; step < 3; step++)
                {
                    if (i + 1 >= Count || keys[i + 1].Time > time) return cursor = i;
                    i++;
                }
            int low = 0, high = Count - 1;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (keys[middle].Time <= time) low = middle; else high = middle - 1;
            }
            return cursor = low;
        }

        public Pose At(float time, bool smooth = false)
        {
            if (Count == 0) return new Pose(time, default, Rot.Identity, NodeState.None);
            int i = Find(time);
            Pose a = keys[i];
            if (i + 1 >= Count || time <= a.Time) { a.Time = time; return a; }
            Pose b = keys[i + 1];
            float span = b.Time - a.Time, t = (time - a.Time) / span;
            Vec position = smooth ? Curve(i, t, span) : Vec.Lerp(a.Position, b.Position, t);
            return new Pose(time, position, Rot.Slerp(a.Rotation, b.Rotation, t), a.State);
        }

        public Vec Velocity(float time)
        {
            if (Count < 2) return default;
            int i = Math.Min(Find(time), Count - 2);
            if (time > End || time < Start) return default;
            return Slope(i);
        }

        private Vec Slope(int i) => (keys[i + 1].Position - keys[i].Position) * (1f / (keys[i + 1].Time - keys[i].Time));

        private Vec Curve(int i, float t, float span)
        {
            Vec own = Slope(i);
            Vec from = i > 0 ? Blend(Slope(i - 1), keys[i].Time - keys[i - 1].Time, own, span, own) : own;
            Vec to = i + 2 < Count ? Blend(own, span, Slope(i + 1), keys[i + 2].Time - keys[i + 1].Time, own) : own;
            float t2 = t * t, t3 = t2 * t;
            return keys[i].Position * (2 * t3 - 3 * t2 + 1) + from * ((t3 - 2 * t2 + t) * span)
                + keys[i + 1].Position * (3 * t2 - 2 * t3) + to * ((t3 - t2) * span);
        }

        private static Vec Blend(Vec before, float beforeSpan, Vec after, float afterSpan, Vec own)
        {
            if (beforeSpan > 0.3f || afterSpan > 0.3f) return own;
            if (beforeSpan > afterSpan * 2.5f || afterSpan > beforeSpan * 2.5f) return own;
            return (before * afterSpan + after * beforeSpan) * (1f / (beforeSpan + afterSpan));
        }
    }
}
