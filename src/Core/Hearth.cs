using System;
using System.Collections.Generic;

namespace R3.Core
{
    public static class Hearth
    {
        public const float Fresh = 25;

        public struct Spot { public Fire Fire; public float Distance, Rank; public bool Lit; }

        public static void Choose(List<Spot> spots, float time, int most)
        {
            for (int i = 0; i < spots.Count; i++)
            {
                Spot s = spots[i];
                s.Rank = s.Distance * (time - s.Fire.Time < Fresh ? 0.33f : 1) * (s.Lit ? 0.8f : 1);
                spots[i] = s;
            }
            spots.Sort((a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.Fire.Id.CompareTo(b.Fire.Id));
            if (spots.Count > most) spots.RemoveRange(most, spots.Count - most);
        }
    }
}
