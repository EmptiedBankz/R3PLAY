namespace R3.Core
{
    public static class Steady
    {
        public static Pose At(Track track, float time, float seconds)
        {
            Pose now = track.At(time);
            if (seconds < 0.01f || (now.State & NodeState.Active) == 0) return now;
            const int side = 6;
            Vec place = default; float x = 0, y = 0, z = 0, w = 0, total = 0;
            for (int i = -side; i <= side; i++)
            {
                Pose p = track.At(time + seconds * i / side);
                if ((p.State & NodeState.Active) == 0) continue;
                float share = side + 1 - (i < 0 ? -i : i);
                Rot r = p.Rotation.Near(now.Rotation);
                place += p.Position * share; x += r.X * share; y += r.Y * share; z += r.Z * share; w += r.W * share; total += share;
            }
            now.Position = place * (1 / total); now.Rotation = new Rot(x, y, z, w).Unit();
            return now;
        }
    }
}
