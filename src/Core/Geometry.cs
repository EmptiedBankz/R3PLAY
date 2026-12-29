using System;

namespace R3.Core
{
    public struct Vec
    {
        public float X, Y, Z;
        public Vec(float x, float y, float z) { X = x; Y = y; Z = z; }
        public static Vec operator +(Vec a, Vec b) => new Vec(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec operator -(Vec a, Vec b) => new Vec(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec operator *(Vec a, float s) => new Vec(a.X * s, a.Y * s, a.Z * s);
        public float Length => (float)Math.Sqrt((double)X * X + (double)Y * Y + (double)Z * Z);
        public static Vec Lerp(Vec a, Vec b, float t) => a + (b - a) * t;
        public bool Finite => !(float.IsNaN(X + Y + Z) || float.IsInfinity(X + Y + Z));
    }

    public struct Rot
    {
        public float X, Y, Z, W;
        public Rot(float x, float y, float z, float w) { X = x; Y = y; Z = z; W = w; }
        public static readonly Rot Identity = new Rot(0, 0, 0, 1);

        public Rot Inverse() => new Rot(-X, -Y, -Z, W);
        public Rot Near(Rot other) => Dot(this, other) < 0 ? new Rot(-X, -Y, -Z, -W) : this;
        public static Rot operator *(Rot a, Rot b) => new Rot(
            a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y, a.W * b.Y + a.Y * b.W + a.Z * b.X - a.X * b.Z,
            a.W * b.Z + a.Z * b.W + a.X * b.Y - a.Y * b.X, a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);
        public static Vec operator *(Rot r, Vec v)
        {
            Rot turned = r * new Rot(v.X, v.Y, v.Z, 0) * r.Inverse();
            return new Vec(turned.X, turned.Y, turned.Z);
        }

        public static float Dot(Rot a, Rot b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W;

        public static float Degrees(Rot a, Rot b)
        {
            float s = Dot(a, b) < 0 ? -1 : 1;
            double x = a.X - s * b.X, y = a.Y - s * b.Y, z = a.Z - s * b.Z, w = a.W - s * b.W;
            double chord = Math.Sqrt(x * x + y * y + z * z + w * w);
            return (float)(4 * Math.Asin(Math.Min(1, chord / 2)) * 180 / Math.PI);
        }

        public static Rot Slerp(Rot a, Rot b, float t)
        {
            float dot = Dot(a, b);
            if (dot < 0) { b = new Rot(-b.X, -b.Y, -b.Z, -b.W); dot = -dot; }
            float wa = 1 - t, wb = t;
            if (dot < 0.9995f)
            {
                double angle = Math.Acos(dot), sin = Math.Sin(angle);
                wa = (float)(Math.Sin((1 - t) * angle) / sin);
                wb = (float)(Math.Sin(t * angle) / sin);
            }
            return new Rot(a.X * wa + b.X * wb, a.Y * wa + b.Y * wb, a.Z * wa + b.Z * wb, a.W * wa + b.W * wb).Unit();
        }

        public Rot Unit()
        {
            double n = Math.Sqrt((double)X * X + (double)Y * Y + (double)Z * Z + (double)W * W);
            if (!(n > 1e-6)) return Identity;
            return new Rot((float)(X / n), (float)(Y / n), (float)(Z / n), (float)(W / n));
        }
    }

    [Flags]
    public enum NodeState : byte
    {
        None = 0,
        Active = 1,
        Drawn = 2,
        Emitting = 4,
        Lit = 8,
    }

    public struct Pose
    {
        public float Time;
        public Vec Position;
        public Rot Rotation;
        public NodeState State;
        public Pose(float time, Vec position, Rot rotation, NodeState state = NodeState.Active | NodeState.Drawn)
        { Time = time; Position = position; Rotation = rotation; State = state; }
    }
}
