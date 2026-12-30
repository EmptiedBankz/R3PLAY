using R3.Core;
using UnityEngine;

namespace R3.Game
{
    internal sealed partial class CameraCrew
    {
        internal bool Locked { get; private set; }
        private float leanYaw, leanPitch, softLeanYaw, softLeanPitch;
        private float lockShare;
        private Quaternion lockFrom = Quaternion.identity;
        private const float LockTime = 0.6f;

        internal void Lock(bool on)
        {
            if (on && Target == null) { Plugin.Ui?.Say("Follow someone first."); return; }
            if (Shot != Shoot.Free || Reeling) Pick(Shoot.Free);
            Locked = on;
            leanYaw = leanPitch = softLeanYaw = softLeanPitch = lockShare = 0;
            Plugin.Ui?.Say(on ? "Locked on to " + Target.Name + ". Fly or stay where you are." : "Lock off.");
        }

        private bool Track(Puppet star, float time, float delta, float mx, float my, float aspect, ref Quaternion facing)
        {
            Vec at;
            if (star != null) at = Convert.ToWorld(star.Root.position);
            else if (Target?.Present(time) != true || !Where(TargetId, out at, out _)) { lockShare = 0; return false; }
            float turn = yaw, tilt = pitch;
            if (!Sight.To(place, at, ref turn, ref tilt)) return false;
            float high = fov * 0.4f, wide = Mathf.Atan(Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * aspect) * Mathf.Rad2Deg * 0.8f;
            leanYaw = Mathf.Clamp(leanYaw + mx, -wide, wide); leanPitch = Mathf.Clamp(leanPitch - my, -high, high);
            float share = Settings.Glide.Value < 0.01f ? 1 : 1 - Mathf.Exp(-delta / (Settings.Glide.Value * 0.35f));
            softLeanYaw = Mathf.Lerp(softLeanYaw, leanYaw, share); softLeanPitch = Mathf.Lerp(softLeanPitch, leanPitch, share);
            Quaternion wanted = Quaternion.Euler(tilt, turn, 0) * Quaternion.Euler(softLeanPitch, softLeanYaw, roll);
            if (lockShare <= 0) lockFrom = aimed;
            lockShare = Mathf.Min(1, lockShare + delta / LockTime);
            facing = lockShare < 1 ? Quaternion.Slerp(lockFrom, wanted, Mathf.SmoothStep(0, 1, lockShare)) : wanted;
            Vector3 e = facing.eulerAngles;
            yaw = softYaw = e.y; pitch = softPitch = Mathf.DeltaAngle(0, e.x);
            return true;
        }
    }
}
