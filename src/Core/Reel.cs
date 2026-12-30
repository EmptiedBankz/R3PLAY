using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace R3.Core
{
    public enum Join { Cut, Glide, Fade }

    public sealed class Clip
    {
        public float Start, Speed = 1, Fov = 60;
        public int Shot, Actor = -1;
        public Vec Position;
        public Rot Rotation = Rot.Identity;
        public float Yaw, Pitch, Distance = 4;
        public bool Locked;
        public Join Join;
        public int Look = -1;
        public bool Skip;
        public string Title = "";
    }

    public sealed class Reel
    {
        public const float FadeTime = 0.5f, GlideTime = 1.2f, TitleTime = 4;
        private readonly List<Clip> clips = new List<Clip>();
        public IReadOnlyList<Clip> Clips => clips;

        public void Put(Clip clip)
        {
            clips.RemoveAll(c => Math.Abs(c.Start - clip.Start) < 0.05f);
            clips.Add(clip);
            Sort();
        }

        public void Move(Clip clip, float start) { clip.Start = Math.Max(0, start); Sort(); }
        public void Remove(Clip clip) => clips.Remove(clip);
        private void Sort() => clips.Sort((a, b) => a.Start.CompareTo(b.Start));

        public int Find(float time)
        {
            int at = clips.Count > 0 ? 0 : -1;
            for (int i = 1; i < clips.Count && clips[i].Start <= time; i++) at = i;
            return at;
        }

        public float First { get { foreach (Clip c in clips) if (!c.Skip) return c.Start; return -1; } }

        public bool Skips(float time, bool reverse, out float to, out bool ended)
        {
            to = time; ended = false;
            int at = Find(time);
            if (at < 0 || !clips[at].Skip) return false;
            int from = at, next = at;
            while (from > 0 && clips[from - 1].Skip) from--;
            while (next < clips.Count && clips[next].Skip) next++;
            ended = reverse ? from == 0 : next == clips.Count;
            bool back = reverse || ended;
            to = back ? from == 0 ? time : Math.Max(0, clips[from].Start - 0.01f) : clips[next].Start;
            return true;
        }

        public float Lasts(float length)
        {
            float time = First, seconds = 0;
            if (time < 0) return 0;
            while (time < length)
            {
                if (Skips(time, false, out float to, out bool ended)) { if (ended) break; time = to; }
                float step = Math.Min(0.05f, Math.Max(0.002f, 0.05f / Pace(Speed(time))));
                seconds += step; time += step * Speed(time);
            }
            return seconds;
        }

        public float Speed(float time)
        {
            int at = Find(time);
            if (at < 0) return 1;
            Clip c = clips[at];
            float t = (time - c.Start) / 0.6f;
            if (c.Join != Join.Glide || at == 0 || t >= 1 || clips[at - 1].Skip) return c.Speed;
            t = Math.Max(0, t);
            return clips[at - 1].Speed + (c.Speed - clips[at - 1].Speed) * t * t * (3 - 2 * t);
        }

        public float Black(float time)
        {
            float dark = 0;
            for (int i = 0; i < clips.Count; i++)
            {
                if (clips[i].Join != Join.Fade || clips[i].Skip) continue;
                float into = (time - clips[i].Start) / (FadeTime * Pace(clips[i].Speed));
                if (into >= 0) { dark = Math.Max(dark, 1 - into); continue; }
                int from = i;
                while (from > 0 && clips[from - 1].Skip) from--;
                if (from == 0) { if (time < clips[i].Start) dark = 1; continue; }
                float left = (clips[from].Start - time) / (FadeTime * Pace(clips[from - 1].Speed));
                if (left >= 0) dark = Math.Max(dark, 1 - left);
            }
            return Math.Max(0, Math.Min(1, dark));
        }

        public string Words(float time, out float strength)
        {
            strength = 0;
            int at = Find(time);
            if (at < 0 || clips[at].Title.Length == 0 || clips[at].Skip) return "";
            float age = (time - clips[at].Start) / Pace(clips[at].Speed);
            if (age < 0 || age > TitleTime) return "";
            strength = Math.Max(0, Math.Min(1, Math.Min(age, TitleTime - age) / 0.6f));
            return clips[at].Title;
        }

        public static float Pace(float speed) => Math.Max(0.05f, speed);

        public string Save()
        {
            var text = new StringBuilder("R3EDIT 1\n");
            foreach (Clip c in clips)
                text.Append(string.Join(" ", Array.ConvertAll(new[] { c.Start, c.Speed, c.Fov, c.Shot, c.Actor, c.Position.X, c.Position.Y, c.Position.Z,
                    c.Rotation.X, c.Rotation.Y, c.Rotation.Z, c.Rotation.W, c.Yaw, c.Pitch, c.Distance, (int)c.Join, c.Look, c.Skip ? 1 : 0 },
                    v => v.ToString("R", CultureInfo.InvariantCulture)))).Append(c.Locked ? " 1" : "").Append(" ~").Append(Uri.EscapeDataString(c.Title)).Append('\n');
            return text.ToString();
        }

        public static Reel Load(string text)
        {
            var reel = new Reel();
            string[] lines = (text ?? "").Split('\n');
            if (lines[0].Trim() != "R3EDIT 1") return reel;
            for (int i = 1; i < lines.Length; i++)
            {
                string[] p = lines[i].Trim().Split(' ');
                if (p.Length != 19 && p.Length != 20 || !Numbers.Read(p, p.Length - 1, out float[] v)) continue;
                reel.Put(new Clip
                {
                    Start = Math.Max(0, v[0]), Speed = Math.Max(0.05f, Math.Min(16, v[1])), Fov = Math.Max(1, Math.Min(150, v[2])),
                    Shot = Math.Max(0, Math.Min(6, (int)v[3])), Actor = (int)v[4], Position = new Vec(v[5], v[6], v[7]), Rotation = new Rot(v[8], v[9], v[10], v[11]).Unit(),
                    Yaw = v[12], Pitch = v[13], Distance = Math.Max(0.6f, Math.Min(200, v[14])), Join = (Join)Math.Max(0, Math.Min(2, (int)v[15])),
                    Look = Math.Max(-1, Math.Min(Looks.All.Length - 1, (int)v[16])), Skip = v[17] > 0.5f, Title = Uri.UnescapeDataString(p[p.Length - 1].TrimStart('~')), Locked = p.Length == 20 && v[18] > 0.5f,
                });
            }
            return reel;
        }
    }
}
