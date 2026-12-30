using System;

namespace R3.Core
{
    public static class Sight
    {
        public static bool To(Vec from, Vec to, ref float yaw, ref float pitch)
        {
            Vec way = to - from;
            double flat = Math.Sqrt((double)way.X * way.X + (double)way.Z * way.Z), far = way.Length;
            if (!(far > 0.01)) return false;
            if (flat > far * 0.002) yaw = (float)(Math.Atan2(way.X, way.Z) * 180 / Math.PI);
            pitch = (float)(-Math.Atan2(way.Y, flat) * 180 / Math.PI);
            return true;
        }
    }
}
