using System;
using System.IO;
using R3.Core;
using UnityEngine;

namespace R3.Game
{
    internal sealed partial class CameraCrew
    {
        internal Reel Reel { get; private set; } = new Reel();
        internal bool Reeling { get; private set; }
        private Vec seen;
        private Quaternion aimed = Quaternion.identity;
        private float softYaw, softPitch, softDistance;
        private Vector3 drift;
        private Clip playing;
        private float setSpeed;
        private bool gliding;
        private Vec glideFrom; private Quaternion glideTurn; private float glideFov;

        private Keeper reelKeeper;

        private void LoadReel()
        {
            reelKeeper = new Keeper(Library.ReelFile(stage.File), () => Reel.Clips.Count > 0 ? Reel.Save() : "") { Trouble = p => Troubled("Edit", p) };
            try { Reel = Reel.Load(reelKeeper.Read(t => Reel.Load(t).Clips.Count > 0)); }
            catch (Exception e) { Plugin.Log.LogWarning("Edit not loaded: " + e.Message); }
        }

        internal bool Where(int id, out Vec position, out Rot rotation)
        {
            position = default; rotation = Rot.Identity;
            if (!stage.Tape.Actors.TryGetValue(id, out Actor actor) || actor.Body.Count == 0) return false;
            R3.Core.Pose pose = actor.Body.At(stage.Head.Time, true);
            position = pose.Position; rotation = pose.Rotation;
            return true;
        }

        internal RailKey AddKey()
        {
            var key = new RailKey { Time = stage.Head.Time };
            if (Shot != Shoot.Cockpit && Where(TargetId, out Vec at, out _) && Target.Present(stage.Head.Time) && (seen - at).Length < Mathf.Max(150, 25 * SizeOf(TargetId, 6))) key.Hold = R3.Core.Hold.Follow;
            Frame(key, key.Hold, TargetId);
            Rail.Put(key);
            Save();
            return key;
        }

        internal void Frame(RailKey key, Hold hold, int actor)
        {
            key.Hold = hold; key.Actor = hold == R3.Core.Hold.World ? -1 : actor; key.Fov = fov;
            Rail.Attach(key, seen, aimed.Plain(), Where);
        }

        internal void Rehang(RailKey key, Hold hold)
        {
            bool At(int id, out Vec p, out Rot r)
            {
                p = default; r = Rot.Identity;
                if (!stage.Tape.Actors.TryGetValue(id, out Actor a) || a.Body.Count == 0) return false;
                R3.Core.Pose pose = a.Body.At(key.Time, true);
                p = pose.Position; r = pose.Rotation;
                return true;
            }
            RailView now = Rail.Place(key, At);
            if (key.Actor < 0) key.Actor = TargetId;
            key.Hold = hold;
            Rail.Attach(key, now.Position, now.Rotation, At);
            Save();
        }

        internal Clip AddClip()
        {
            var clip = new Clip { Start = stage.Head.Time };
            Clip at = Reel.Find(clip.Start) is int i && i >= 0 ? Reel.Clips[i] : null;
            Capture(clip);
            clip.Speed = Reeling && at != null ? at.Speed : stage.Head.Speed;
            Reel.Put(clip);
            playing = null;
            Save();
            return clip;
        }

        internal void Capture(Clip clip)
        {
            clip.Shot = (int)Shot; clip.Actor = TargetId; clip.Yaw = yaw; clip.Pitch = pitch; clip.Distance = distance;
            clip.Fov = Shot == Shoot.Free ? fov : Reeling && playing != null ? playing.Fov : Settings.Fov.Value;
            clip.Position = seen; clip.Rotation = aimed.Plain();
            clip.Locked = Locked && Shot == Shoot.Free;
            if (clip.Locked) { clip.Yaw = leanYaw; clip.Pitch = leanPitch; }
        }

        internal void PlayReel()
        {
            float first = Reel.First;
            if (first < 0) { Plugin.Ui?.Say(Reel.Clips.Count == 0 ? $"Add a scene first ({Settings.AddScene.Name})." : "Every scene is left out."); return; }
            Reeling = true; playing = null; setSpeed = 0;
            stage.Head.Reverse = false; stage.Head.ClearLoop();
            stage.Head.Jump(first); stage.Head.Playing = true;
        }

        internal void StopReel() { Reeling = false; stage.Head.Playing = false; stage.Head.SetSpeed(1); }

        internal void ShowClip(Clip clip)
        {
            Reeling = true; playing = null; setSpeed = 0;
            stage.Head.Playing = false;
            stage.Head.Jump(clip.Start);
        }

        internal void Refresh() { playing = null; setSpeed = 0; }

        internal void Cut()
        {
            if (!Reeling) return;
            Playhead head = stage.Head;
            if (head.Playing && Reel.Skips(head.Time, head.Reverse, out float to, out bool ended))
            {
                head.Jump(to);
                if (ended) { head.Playing = false; return; }
            }
            float speed = Reel.Speed(head.Time);
            if (!Mathf.Approximately(speed, setSpeed)) { setSpeed = speed; head.SetSpeed(speed); }
        }

        private Clip Playing(float time)
        {
            int at = Reeling ? Reel.Find(time) : -1;
            if (at < 0) { Reeling = false; playing = null; gliding = false; return null; }
            Clip clip = Reel.Clips[at];
            if (clip == playing) return clip;
            bool follows = playing != null && at > 0 && Reel.Clips[at - 1] == playing;
            var before = (Shoot)(playing?.Shot ?? 0);
            playing = clip;
            var shot = (Shoot)clip.Shot;
            if (shot == Shoot.Path && Rail.Keys.Count == 0) shot = Shoot.Orbit;
            gliding = follows && clip.Join == Join.Glide && shot != Shoot.Cockpit && before != Shoot.Cockpit;
            glideFrom = seen - Base(clip); glideTurn = aimed; glideFov = fov;
            if (clip.Actor >= 0) TargetId = clip.Actor;
            Shot = acting = shot;
            yaw = clip.Yaw; pitch = clip.Pitch; distance = clip.Distance; roll = 0;
            Locked = clip.Locked && shot == Shoot.Free;
            if (Locked) { leanYaw = softLeanYaw = clip.Yaw; leanPitch = softLeanPitch = clip.Pitch; lockShare = 1; }
            if (shot == Shoot.Free)
            {
                place = clip.Position;
                Vector3 e = clip.Rotation.Unity().eulerAngles;
                yaw = e.y; pitch = Mathf.DeltaAngle(0, e.x); roll = Mathf.DeltaAngle(0, e.z);
            }
            fresh = true; flybySet = false; sceneAt = -1; lookYaw = lookPitch = 0;
            if (!gliding) fov = clip.Fov;
            return clip;
        }

        private Vec Base(Clip clip) => Where(clip.Actor, out Vec at, out _) ? at : default;

        private void Soften(float delta)
        {
            float share = fresh || Settings.Glide.Value < 0.01f ? 1 : 1 - Mathf.Exp(-delta / (Settings.Glide.Value * 0.35f));
            if (fresh) drift = Vector3.zero;
            softYaw = Mathf.Lerp(softYaw, yaw, share); softPitch = Mathf.Lerp(softPitch, pitch, share); softDistance = Mathf.Lerp(softDistance, distance, share);
        }

        private void Finish(Clip clip, float time, Shoot shot, ref Vector3 spot, ref Quaternion facing)
        {
            if (gliding && clip != null)
            {
                float t = (time - clip.Start) / (Reel.GlideTime * Reel.Pace(clip.Speed));
                if (t < 0 || t >= 1) gliding = false;
                else
                {
                    t = t * t * (3 - 2 * t);
                    spot = Vector3.Lerp(Convert.ToLocal(glideFrom + Base(clip)), spot, t);
                    facing = Quaternion.Slerp(glideTurn, facing, t);
                    fov = Mathf.Lerp(glideFov, fov, t);
                }
            }
            seen = Convert.ToWorld(spot); aimed = facing;
        }

        private Quaternion Jolt(float time, Vector3 spot)
        {
            Vec turn = Shaker.At((Shake)Settings.ShakeKind.Value, time) * Settings.ShakeSize.Value;
            if (Settings.BlastShake.Value)
            {
                Vec at = Convert.ToWorld(spot), jolt = default;
                for (int i = stage.Tape.MomentAfter(time - 9); i < stage.Tape.Moments.Count && stage.Tape.Moments[i].Time <= time; i++)
                {
                    Moment m = stage.Tape.Moments[i];
                    if (m.Kind == MomentKind.Blast) jolt += Shaker.Blast(time - m.Time, m.Size, (m.Position - at).Length);
                }
                if (jolt.Length > 4) jolt *= 4 / jolt.Length;
                turn += jolt;
            }
            return Quaternion.Euler((turn * Mathf.Clamp(fov / 60, 0.1f, 1.3f)).Unity());
        }
    }
}
