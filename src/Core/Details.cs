using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace R3.Core
{
    public static class Channel
    {
        public const int Rpm = 0, Thrust = 1, Burner = 2, Throttle = 3, Output = 4, Fuel = 5, Mass = 6, Heat = 7, Switches = 8, Nozzle = 9;
        public const int Wear = 1 << 16, Open = 2 << 16;
    }

    public sealed class Levels
    {
        private readonly List<float> times = new List<float>(), values = new List<float>();
        public int Count => times.Count;

        public void Add(float time, float value)
        {
            if (times.Count > 0 && time < times[times.Count - 1]) return;
            times.Add(time); values.Add(value);
        }

        public float At(float time, float before = 0)
        {
            int low = 0, high = times.Count;
            while (low < high) { int middle = (low + high) / 2; if (times[middle] <= time) low = middle + 1; else high = middle; }
            if (low == 0) return before;
            int i = low - 1;
            if (low == times.Count) return values[i];
            float gap = times[low] - times[i];
            return gap > 0.6f || gap <= 0 ? values[i] : values[i] + (values[low] - values[i]) * ((time - times[i]) / gap);
        }
    }

    public struct Words { public float Time; public string Text; }

    public struct Burst { public int Node; public float Start, End; }

    public enum ExtraKind : byte { Cargo, Canopy }

    public struct Extra { public int Node, Index; public ExtraKind Kind; public string Model; }

    public sealed class Fire
    {
        public int Id, Actor = -1, Node = -1;
        public string Name = "";
        public float Time, Loose = float.MaxValue, End = float.MaxValue;
        public Vec Position, Rest;
        public Rot Rotation = Rot.Identity;
        public bool Burning(float time) => time >= Time && time < End;
    }

    public enum PopKind : byte { Effect, Puff, Wreck }

    public struct Pop { public float Time; public PopKind Kind; public string Name; public Vec Position; public Rot Rotation; }

    public struct Ruin { public float Time; public bool Standing; public string Key, Model; public Vec Position; public Rot Rotation; }

    public struct Watch { public float Time; public int Actor; }

    public struct Decoy { public float Time; public string Name; public Vec Position, Velocity; }

    public sealed class Fall
    {
        private const float Step = 0.05f;
        private readonly List<Vec> places = new List<Vec>();
        public float Life { get; }
        public bool Landed { get; private set; }

        public Fall(Vec position, Vec velocity, float drag, Vec wind, float life, Func<Vec, Vec, Vec?> ground = null)
        {
            Life = Math.Max(0, life);
            places.Add(position);
            for (float t = 0; t < Life; t += Step)
            {
                Vec from = position;
                for (int i = 0; i < 5 && !Landed; i++)
                {
                    const float dt = Step / 5;
                    position += velocity * dt;
                    Vec air = velocity - wind;
                    float grip = Math.Min(air.Length * drag * dt, 0.9f);
                    velocity = velocity - air * grip - new Vec(0, 9.81f * dt, 0);
                }
                Vec? hit = Landed || ground == null ? null : ground(from, position);
                if (hit.HasValue) { position = hit.Value; velocity = default; Landed = true; }
                places.Add(position);
            }
        }

        public Vec At(float age)
        {
            float at = Math.Max(0, age) / Step;
            int i = (int)at;
            return i >= places.Count - 1 ? places[places.Count - 1] : Vec.Lerp(places[i], places[i + 1], at - i);
        }

        public float Speed(float age) => (At(age + Step) - At(age)).Length / Step;
    }

    public sealed class Lamp
    {
        public bool On = true;
        public int Actor = -1;
        public Vec Position;
        public Rot Rotation = Rot.Identity;
        public float Strength = 1.5f, Reach = 30, Width = 50, Warmth = 0.5f;
    }

    public sealed class LampSet
    {
        public const int Most = 8;
        public readonly List<Lamp> Lamps = new List<Lamp>();

        public string Save()
        {
            var text = new StringBuilder("R3LIGHT 1\n");
            foreach (Lamp l in Lamps)
                text.Append(string.Join(" ", Array.ConvertAll(new[] { l.On ? 1 : 0, l.Actor, l.Position.X, l.Position.Y, l.Position.Z,
                    l.Rotation.X, l.Rotation.Y, l.Rotation.Z, l.Rotation.W, l.Strength, l.Reach, l.Width, l.Warmth },
                    v => v.ToString("R", CultureInfo.InvariantCulture)))).Append('\n');
            return text.ToString();
        }

        public static LampSet Load(string text)
        {
            var set = new LampSet();
            string[] lines = (text ?? "").Split('\n');
            if (lines[0].Trim() != "R3LIGHT 1") return set;
            for (int i = 1; i < lines.Length && set.Lamps.Count < Most; i++)
            {
                string[] parts = lines[i].Trim().Split(' ');
                if (parts.Length != 13) continue;
                var v = new float[13];
                bool good = true;
                for (int n = 0; n < 13; n++)
                    good &= float.TryParse(parts[n], NumberStyles.Float, CultureInfo.InvariantCulture, out v[n]) && !float.IsNaN(v[n]) && !float.IsInfinity(v[n]);
                if (good) set.Lamps.Add(new Lamp { On = v[0] > 0.5f, Actor = (int)v[1], Position = new Vec(v[2], v[3], v[4]), Rotation = new Rot(v[5], v[6], v[7], v[8]).Unit(),
                    Strength = Clamp(v[9], 0, 20), Reach = Clamp(v[10], 0.5f, 5000), Width = Clamp(v[11], 5, 170), Warmth = Clamp(v[12], 0, 1) });
            }
            return set;
        }

        private static float Clamp(float v, float low, float high) => Math.Max(low, Math.Min(high, v));
    }
}
