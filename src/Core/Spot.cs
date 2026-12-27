using System;

namespace R3.Core
{
    public static class Spot
    {
        public const float Margin = 12;

        public static float Place(float share, float room, float size)
            => Margin + (share > 0 ? Math.Min(share, 1) : 0) * Math.Max(0, room - size - Margin * 2);

        public static float Share(float at, float room, float size, float usual)
        {
            float free = room - size - Margin * 2;
            if (!(free > 0) || float.IsNaN(at)) return usual;
            return Math.Max(0, Math.Min(1, (at - Margin) / free));
        }
    }
}
