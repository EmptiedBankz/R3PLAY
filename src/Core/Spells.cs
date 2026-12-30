using System.Collections.Generic;

namespace R3.Core
{
    public static class Spells
    {
        public static List<Burst> Of(Track track, float gap)
        {
            var found = new List<Burst>();
            float from = -1;
            for (int i = 0; i <= track.Count; i++)
            {
                bool on = i < track.Count && (track[i].State & NodeState.Emitting) != 0;
                if (on && from < 0) from = track[i].Time;
                if (on || from < 0) continue;
                float to = i < track.Count ? track[i].Time : track.End;
                if (found.Count > 0 && from - found[found.Count - 1].End <= gap) { Burst last = found[found.Count - 1]; last.End = to; found[found.Count - 1] = last; }
                else found.Add(new Burst { Start = from, End = to });
                from = -1;
            }
            return found;
        }
    }
}
