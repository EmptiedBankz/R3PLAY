using R3.Core;
using UnityEngine;

namespace R3.Game
{
    internal static class Convert
    {
        internal static Vec Plain(this Vector3 v) => new Vec(v.x, v.y, v.z);
        internal static Rot Plain(this Quaternion q) => new Rot(q.x, q.y, q.z, q.w);
        internal static Vector3 Unity(this Vec v) => new Vector3(v.X, v.Y, v.Z);
        internal static Quaternion Unity(this Rot r) => new Quaternion(r.X, r.Y, r.Z, r.W);
        internal static Vec ToWorld(Vector3 local) => local.ToGlobalPosition().AsVector3().Plain();
        internal static Vector3 ToLocal(Vec world) => new GlobalPosition(world.X, world.Y, world.Z).ToLocalPosition();
    }
}
