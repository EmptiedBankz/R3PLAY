using System;

namespace R3.Core
{
    public enum Shake { Off, Handheld, Rough, Engine }

    public static class Shaker
    {
        public static Vec At(Shake kind, float time)
        {
            switch (kind)
            {
                case Shake.Handheld: return Wave(time, 0.55f, 0.9f) + Wave(time + 40, 1.7f, 0.25f);
                case Shake.Rough: return Wave(time, 2.6f, 0.7f) + Wave(time + 40, 7.5f, 0.4f);
                case Shake.Engine: return Wave(time, 17, 0.13f) + Wave(time + 40, 29, 0.07f);
                default: return default;
            }
        }

        public static Vec Blast(float age, float size, float distance)
        {
            float since = age - distance / 340f;
            if (since < 0 || since > 2.5f || !(size > 0)) return default;
            float power = Math.Min(3.5f, 22 * (float)Math.Pow(size, 1.0 / 3) / Math.Max(10, distance));
            if (power < 0.03f) return default;
            return Wave(age + size, 11, power * (float)Math.Exp(-2.6f * since) * Math.Min(1, since * 25));
        }

        private static Vec Wave(double time, float rate, float size)
            => new Vec(Noise(time * rate, 1) * size, Noise(time * rate, 2) * size, Noise(time * rate, 3) * size * 0.6f);

        private static float Noise(double at, int row)
        {
            int cell = (int)Math.Floor(at);
            double t = at - cell;
            t = t * t * t * (t * (t * 6 - 15) + 10);
            return (float)(Hash(cell, row) * (1 - t) + Hash(cell + 1, row) * t);
        }

        private static double Hash(int cell, int row)
        {
            unchecked
            {
                uint n = (uint)(cell * 374761393 + row * 668265263);
                n = (n ^ n >> 13) * 1274126177;
                return (n ^ n >> 16) / (double)uint.MaxValue * 2 - 1;
            }
        }
    }
}
