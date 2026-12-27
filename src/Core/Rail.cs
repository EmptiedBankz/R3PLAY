using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace R3.Core
{
    public struct RailKey
    {
        public float Time, Fov;
        public Vec Position;
        public Rot Rotation;
    }

    public sealed class Rail
    {
        private readonly List<RailKey> keys = new List<RailKey>();
        public IReadOnlyList<RailKey> Keys => keys;

        public void Put(RailKey key)
        {
            keys.RemoveAll(k => Math.Abs(k.Time - key.Time) < 0.05f);
            int at = keys.FindIndex(k => k.Time > key.Time);
            if (at < 0) keys.Add(key); else keys.Insert(at, key);
        }

        public void RemoveAt(int index) => keys.RemoveAt(index);
        public void Clear() => keys.Clear();

        public bool At(float time, out RailKey result)
        {
            result = default;
            if (keys.Count == 0) return false;
            if (time <= keys[0].Time) { result = keys[0]; return true; }
            if (time >= keys[keys.Count - 1].Time) { result = keys[keys.Count - 1]; return true; }
            int i = 0;
            while (keys[i + 1].Time <= time) i++;
            RailKey a = keys[i], b = keys[i + 1];
            float span = b.Time - a.Time, t = (time - a.Time) / span, t2 = t * t, t3 = t2 * t;
            Vec from = Tangent(i), to = Tangent(i + 1);
            result.Time = time;
            result.Position = a.Position * (2 * t3 - 3 * t2 + 1) + from * ((t3 - 2 * t2 + t) * span)
                + b.Position * (3 * t2 - 2 * t3) + to * ((t3 - t2) * span);
            float ease = keys.Count == 2 ? t2 * (3 - 2 * t) : t;
            if (keys.Count == 2) result.Position = Vec.Lerp(a.Position, b.Position, ease);
            result.Rotation = Rot.Slerp(a.Rotation, b.Rotation, ease);
            result.Fov = a.Fov + (b.Fov - a.Fov) * ease;
            return true;
        }

        private Vec Tangent(int i)
        {
            if (i == 0 || i == keys.Count - 1) return default;
            return (keys[i + 1].Position - keys[i - 1].Position) * (1f / (keys[i + 1].Time - keys[i - 1].Time));
        }

        public string Save()
        {
            var text = new StringBuilder("R3RAIL 1\n");
            foreach (RailKey k in keys)
                text.Append(string.Join(" ", Array.ConvertAll(new[] { k.Time, k.Fov, k.Position.X, k.Position.Y, k.Position.Z,
                    k.Rotation.X, k.Rotation.Y, k.Rotation.Z, k.Rotation.W }, v => v.ToString("R", CultureInfo.InvariantCulture)))).Append('\n');
            return text.ToString();
        }

        public static Rail Load(string text)
        {
            var rail = new Rail();
            string[] lines = (text ?? "").Split('\n');
            if (lines[0].Trim() != "R3RAIL 1") return rail;
            for (int i = 1; i < lines.Length; i++)
            {
                string[] parts = lines[i].Trim().Split(' ');
                if (parts.Length != 9) continue;
                var v = new float[9];
                bool good = true;
                for (int n = 0; n < 9; n++)
                    good &= float.TryParse(parts[n], NumberStyles.Float, CultureInfo.InvariantCulture, out v[n]) && !float.IsNaN(v[n]) && !float.IsInfinity(v[n]);
                if (good) rail.Put(new RailKey { Time = v[0], Fov = v[1], Position = new Vec(v[2], v[3], v[4]), Rotation = new Rot(v[5], v[6], v[7], v[8]).Unit() });
            }
            return rail;
        }
    }
}
