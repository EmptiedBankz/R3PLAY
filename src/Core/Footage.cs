using System;
using System.Threading.Tasks;

namespace R3.Core
{
    public static class Footage
    {
        public static unsafe void Colours(byte[] rgba, byte[] nv12, int width, int height, bool upsideDown)
        {
            if (rgba.Length < width * height * 4 || nv12.Length < width * height * 3 / 2) throw new ArgumentException("The picture does not fit.");
            Parallel.For(0, height / 2, pair =>
            {
                fixed (byte* from = rgba, to = nv12)
                {
                    int top = pair * 2, under = top + 1;
                    byte* a = from + (upsideDown ? height - 1 - top : top) * width * 4, b = from + (upsideDown ? height - 1 - under : under) * width * 4;
                    byte* ya = to + top * width, yb = to + under * width, uv = to + (height + pair) * width;
                    for (int x = 0; x < width; x += 2, a += 8, b += 8, uv += 2)
                    {
                        ya[x] = Light(a[0], a[1], a[2]); ya[x + 1] = Light(a[4], a[5], a[6]);
                        yb[x] = Light(b[0], b[1], b[2]); yb[x + 1] = Light(b[4], b[5], b[6]);
                        int red = a[0] + a[4] + b[0] + b[4], green = a[1] + a[5] + b[1] + b[5], blue = a[2] + a[6] + b[2] + b[6];
                        uv[0] = (byte)((-6596 * red - 22189 * green + 28785 * blue + (128 << 18) + (1 << 17)) >> 18);
                        uv[1] = (byte)((28785 * red - 26145 * green - 2640 * blue + (128 << 18) + (1 << 17)) >> 18);
                    }
                }
            });
        }

        private static byte Light(int red, int green, int blue) => (byte)((11966 * red + 40254 * green + 4064 * blue + (16 << 16) + (1 << 15)) >> 16);

        public static int Bits(int width, int height, int fps) => (int)Math.Min(80e6, Math.Max(6e6, (double)width * height * (30 + (fps - 30) * 0.6) * 0.28));
    }

    public sealed class Mixdown
    {
        private readonly int channels, rate;
        public int Rate { get; }
        private double at;
        private float lastLeft, lastRight;
        private bool started;

        public Mixdown(int channels, int rate) { this.channels = Math.Max(1, channels); this.rate = rate; Rate = rate == 44100 ? 44100 : 48000; }

        public short[] Add(float[] samples, int count)
        {
            int frames = count / channels;
            if (frames == 0) return new short[0];
            var made = new short[((int)((frames + 1.0) * Rate / rate) + 2) * 2];
            int n = 0;
            double step = (double)rate / Rate;
            if (!started) { started = true; at = 1; }
            while (at <= frames)
            {
                int whole = (int)at; float part = (float)(at - whole);
                Pair(samples, whole - 1, out float l0, out float r0);
                float l = l0, r = r0;
                if (part > 0) { Pair(samples, whole, out float l1, out float r1); l += (l1 - l0) * part; r += (r1 - r0) * part; }
                made[n++] = Whole(l); made[n++] = Whole(r);
                at += step;
            }
            at -= frames;
            Pair(samples, frames - 1, out lastLeft, out lastRight);
            Array.Resize(ref made, n);
            return made;
        }

        private void Pair(float[] s, int frame, out float left, out float right)
        {
            if (frame < 0) { left = lastLeft; right = lastRight; return; }
            int i = frame * channels;
            left = s[i]; right = channels > 1 ? s[i + 1] : left;
            const float side = 0.7071f;
            if (channels == 4) { left += side * s[i + 2]; right += side * s[i + 3]; }
            else if (channels >= 5)
            {
                left += side * s[i + 2]; right += side * s[i + 2];
                for (int c = channels == 5 ? 3 : 4; c + 1 < channels; c += 2) { left += side * s[i + c]; right += side * s[i + c + 1]; }
            }
        }

        private static short Whole(float v) => (short)Math.Round(Math.Max(-1, Math.Min(1, float.IsNaN(v) ? 0 : v)) * 32767);
    }
}
