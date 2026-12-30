using System;

namespace R3.Core
{
    internal sealed class Quiet
    {
        internal const float Wait = 3, Wobble = 4;
        private float still, x, y;
        internal bool Away { get; private set; }

        internal bool Moved(float toX, float toY)
        {
            if (Math.Abs(toX - x) < Wobble && Math.Abs(toY - y) < Wobble) return false;
            x = toX; y = toY;
            return true;
        }

        internal void Tick(float delta, bool touched, bool allowed)
        {
            still = touched || !allowed ? 0 : still + Math.Max(0, delta);
            Away = still >= Wait;
        }
    }
}
