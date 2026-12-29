using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace R3.Core
{
    public enum Hold { World, Follow, Locked }

    public enum Pass { Smooth, Stop, Even }

    public sealed class RailKey
    {
        public float Time, Fov = 60;
        public Vec Position;
        public Rot Rotation = Rot.Identity;
        public int Actor = -1;
        public Hold Hold;
        public Pass Pass;
    }

    public struct RailView { public float Fov; public Vec Position; public Rot Rotation; }

    public delegate bool Anchor(int actor, out Vec position, out Rot rotation);

    public sealed class Rail
    {
        private readonly List<RailKey> keys = new List<RailKey>();
        public IReadOnlyList<RailKey> Keys => keys;
        public int Aim = -1;

        public void Put(RailKey key)
        {
            keys.RemoveAll(k => Math.Abs(k.Time - key.Time) < 0.05f);
            keys.Add(key);
            Sort();
        }

        public void Move(RailKey key, float time) { key.Time = Math.Max(0, time); Sort(); }
        public void Remove(RailKey key) => keys.Remove(key);
        public void Clear() => keys.Clear();
        private void Sort() => keys.Sort((a, b) => a.Time.CompareTo(b.Time));

        public static void Attach(RailKey key, Vec position, Rot rotation, Anchor anchor)
        {
            key.Position = position; key.Rotation = rotation;
            if (key.Hold == Hold.World) return;
            if (anchor == null || !anchor(key.Actor, out Vec at, out Rot turn)) { key.Hold = Hold.World; key.Actor = -1; return; }
            key.Position = position - at;
            if (key.Hold != Hold.Locked) return;
            key.Position = turn.Inverse() * key.Position; key.Rotation = turn.Inverse() * rotation;
        }

        public static RailView Place(RailKey key, Anchor anchor)
        {
            var view = new RailView { Fov = key.Fov, Position = key.Position, Rotation = key.Rotation };
            if (key.Hold == Hold.World || anchor == null || !anchor(key.Actor, out Vec at, out Rot turn)) return view;
            if (key.Hold == Hold.Locked) { view.Position = turn * view.Position; view.Rotation = turn * view.Rotation; }
            view.Position += at;
            return view;
        }

        public bool At(float time, Anchor anchor, out RailView view)
        {
            view = default;
            int count = keys.Count;
            if (count == 0) return false;
            if (time <= keys[0].Time) { view = Place(keys[0], anchor); return true; }
            if (time >= keys[count - 1].Time) { view = Place(keys[count - 1], anchor); return true; }
            int i = 0;
            while (keys[i + 1].Time <= time) i++;
            RailView a = Place(keys[i], anchor), b = Place(keys[i + 1], anchor);
            RailView before = i > 0 ? Place(keys[i - 1], anchor) : a, after = i + 2 < count ? Place(keys[i + 2], anchor) : b;
            a.Rotation = a.Rotation.Near(b.Rotation); before.Rotation = before.Rotation.Near(a.Rotation); after.Rotation = after.Rotation.Near(b.Rotation);
            float span = Span(i), t = (time - keys[i].Time) / span, t2 = t * t, t3 = t2 * t;
            if (keys[i].Pass == Pass.Even)
            {
                view.Position = Vec.Lerp(a.Position, b.Position, t);
                view.Rotation = Rot.Slerp(a.Rotation, b.Rotation, t);
                view.Fov = a.Fov + (b.Fov - a.Fov) * t;
                return true;
            }
            Weights(i, out float in1, out float out1);
            Weights(i + 1, out float in2, out float out2);
            float early = i > 0 ? Span(i - 1) : 1, late = i + 2 < count ? Span(i + 1) : 1;
            float h0 = 2 * t3 - 3 * t2 + 1, h1 = (t3 - 2 * t2 + t) * span, h2 = 3 * t2 - 2 * t3, h3 = (t3 - t2) * span;
            Vec step = (b.Position - a.Position) * (1 / span);
            view.Position = a.Position * h0 + b.Position * h2
                + ((a.Position - before.Position) * (in1 / early) + step * out1) * h1
                + (step * in2 + (after.Position - b.Position) * (out2 / late)) * h3;
            float Curve(float p, float x, float y, float n)
                => x * h0 + y * h2 + ((x - p) * (in1 / early) + (y - x) / span * out1) * h1 + ((y - x) / span * in2 + (n - y) * (out2 / late)) * h3;
            view.Fov = Math.Max(1, Math.Min(150, Curve(before.Fov, a.Fov, b.Fov, after.Fov)));
            Rot p0 = before.Rotation, p1 = a.Rotation, p2 = b.Rotation, p3 = after.Rotation;
            view.Rotation = new Rot(Curve(p0.X, p1.X, p2.X, p3.X), Curve(p0.Y, p1.Y, p2.Y, p3.Y), Curve(p0.Z, p1.Z, p2.Z, p3.Z), Curve(p0.W, p1.W, p2.W, p3.W)).Unit();
            return true;
        }

        private float Span(int i) => Math.Max(0.001f, keys[i + 1].Time - keys[i].Time);

        private void Weights(int i, out float before, out float after)
        {
            before = after = 0;
            if (keys[i].Pass == Pass.Stop) return;
            bool first = i == 0, last = i == keys.Count - 1;
            if (!last && keys[i].Pass == Pass.Even) { after = 1; return; }
            if (!first && keys[i - 1].Pass == Pass.Even) { before = 1; return; }
            if (first || last) return;
            float a = Span(i - 1), b = Span(i);
            before = b / (a + b); after = a / (a + b);
        }

        public string Save()
        {
            var text = new StringBuilder("R3RAIL 2\naim " + Aim.ToString(CultureInfo.InvariantCulture) + "\n");
            foreach (RailKey k in keys)
                text.Append(string.Join(" ", Array.ConvertAll(new[] { k.Time, k.Fov, k.Position.X, k.Position.Y, k.Position.Z,
                    k.Rotation.X, k.Rotation.Y, k.Rotation.Z, k.Rotation.W, k.Actor, (int)k.Hold, (int)k.Pass }, v => v.ToString("R", CultureInfo.InvariantCulture)))).Append('\n');
            return text.ToString();
        }

        public static Rail Load(string text)
        {
            var rail = new Rail();
            string[] lines = (text ?? "").Split('\n');
            string head = lines[0].Trim();
            int size = head == "R3RAIL 1" ? 9 : head == "R3RAIL 2" ? 12 : 0;
            if (size == 0) return rail;
            for (int i = 1; i < lines.Length; i++)
            {
                string[] parts = lines[i].Trim().Split(' ');
                if (parts.Length == 2 && parts[0] == "aim" && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int aim)) { rail.Aim = aim; continue; }
                if (parts.Length != size || !Numbers.Read(parts, size, out float[] v)) continue;
                var key = new RailKey { Time = v[0], Fov = v[1], Position = new Vec(v[2], v[3], v[4]), Rotation = new Rot(v[5], v[6], v[7], v[8]).Unit() };
                if (size == 12) { key.Actor = (int)v[9]; key.Hold = (Hold)Math.Max(0, Math.Min(2, (int)v[10])); key.Pass = (Pass)Math.Max(0, Math.Min(2, (int)v[11])); }
                rail.Put(key);
            }
            return rail;
        }
    }

    internal static class Numbers
    {
        internal static bool Read(string[] parts, int count, out float[] v)
        {
            v = new float[count];
            for (int n = 0; n < count; n++)
                if (!float.TryParse(parts[n], NumberStyles.Float, CultureInfo.InvariantCulture, out v[n]) || float.IsNaN(v[n]) || float.IsInfinity(v[n])) return false;
            return true;
        }
    }
}
