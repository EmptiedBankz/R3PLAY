using System;

namespace R3.Core
{
    public sealed class Odometer
    {
        private readonly Track path;
        private readonly double[] rolled;

        public Odometer(Track path, float fastest)
        {
            this.path = path;
            rolled = new double[Math.Max(1, path.Count)];
            for (int i = 1; i < path.Count; i++)
            {
                Pose a = path[i - 1], b = path[i];
                Vec way = b.Position - a.Position;
                float span = b.Time - a.Time, speed = way.Length / span, level = (float)Math.Sqrt(way.X * way.X + way.Z * way.Z);
                Vec nose = Rot.Slerp(a.Rotation, b.Rotation, 0.5f) * new Vec(0, 0, 1);
                float along = way.X * nose.X + way.Y * nose.Y + way.Z * nose.Z;
                bool rolls = speed > 0.1f && speed < fastest && Math.Abs(way.Y) < level;
                rolled[i] = rolled[i - 1] + (rolls ? along : 0);
            }
        }

        public double At(float time)
        {
            if (path.Count < 2 || time <= path.Start) return 0;
            int i = path.Find(time);
            if (i + 1 >= path.Count) return rolled[path.Count - 1];
            double part = (time - path[i].Time) / (path[i + 1].Time - path[i].Time);
            return rolled[i] + (rolled[i + 1] - rolled[i]) * part;
        }

        public float Speed(float time)
        {
            if (path.Count < 2 || time < path.Start || time >= path.End) return 0;
            int i = path.Find(time);
            return (float)((rolled[i + 1] - rolled[i]) / (path[i + 1].Time - path[i].Time));
        }
    }
}
