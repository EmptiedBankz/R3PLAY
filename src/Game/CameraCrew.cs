using System;
using System.IO;
using R3.Core;
using UnityEngine;
using Pose = R3.Core.Pose;

namespace R3.Game
{
    internal enum Shoot { Free, Orbit, Chase, Cockpit, Flyby, Path, Auto }

    internal sealed partial class CameraCrew
    {
        internal static readonly string[] ShotNames = { "Free", "Orbit", "Chase", "Cockpit", "Flyby", "Path", "Director" };
        private sealed class Seat : CameraBaseState
        {
            internal CameraCrew Crew;
            public override void EnterState(CameraStateManager cam)
            {
                cam.cameraPivot.SetParent(null);
                cam.transform.SetParent(null, true);
                CameraStateManager.cameraMode = CameraMode.free;
                FlightHud.EnableCanvas(false);
            }
            public override void LeaveState(CameraStateManager cam) { }
            public override void UpdateState(CameraStateManager cam) { if (Stage.Current == Crew.stage) Crew.Film(cam); }
            public override void FixedUpdateState(CameraStateManager cam) { }
            public override void ChangeState(CameraStateManager cam) { }
        }

        private readonly Stage stage;
        private readonly Seat seat;
        internal readonly Rail Rail;
        internal Shoot Shot { get; private set; } = Shoot.Orbit;
        internal int TargetId { get; private set; } = -1;
        internal bool PointerTaken;
        internal string Now { get; private set; } = "";
        private Shoot acting = Shoot.Orbit;
        private Puppet inside;
        private Vec place;
        private float yaw = 30, pitch = 12, distance = 4, lookYaw, lookPitch, fov = 60, roll;
        private Quaternion smoothed = Quaternion.identity;
        private bool fresh = true;
        private Vec flybySpot; private bool flybySet;

        private int cut, jumps;
        private readonly int seed = Environment.TickCount;
        private System.Collections.Generic.List<Scene> film;
        private (int star, int rest, bool weapons, bool shooters) filmFor;
        private int sceneAt = -1, filmed = -1;
        private Vector3 side = Vector3.right, travel = Vector3.forward;
        private Vec lookout;

        internal CameraCrew(Stage stage)
        {
            this.stage = stage;
            seat = new Seat { Crew = this };
            fov = Settings.Fov.Value;
            foreach (Actor a in stage.Cast) if (a.Body.Count > 0) { TargetId = a.Id; break; }
            if (Target?.Own != true && stage.Tape.Actors.TryGetValue(stage.Tape.WatchedAt(0), out Actor watched) && watched.Body.Count > 0) TargetId = watched.Id;
            Rail = new Rail();
            railKeeper = new Keeper(Library.RailFile(stage.File), () => Rail.Keys.Count > 0 ? Rail.Save() : "") { Trouble = p => Troubled("Camera path", p) };
            try { Rail = Rail.Load(railKeeper.Read(t => Rail.Load(t).Keys.Count > 0)); }
            catch (Exception e) { Plugin.Log.LogWarning("Camera path not loaded: " + e.Message); }
            LoadReel();
            place = seen = Convert.ToWorld(SceneSingleton<CameraStateManager>.i.transform.position);
            aimed = SceneSingleton<CameraStateManager>.i.transform.rotation;
        }

        internal Actor Target => stage.Tape.Actors.TryGetValue(TargetId, out Actor a) ? a : null;

        internal Actor Filmed => Shot == Shoot.Auto && stage.Tape.Actors.TryGetValue(filmed, out Actor a) ? a : Target;

        internal void Pick(Shoot shot)
        {
            Reeling = false;
            if (shot == Shoot.Path && Rail.Keys.Count == 0) { Plugin.Ui?.Say($"Add a path point first ({Settings.AddRail.Name})."); return; }
            if (shot == Shoot.Free)
            {
                Vector3 now = aimed.eulerAngles;
                yaw = now.y; pitch = Mathf.DeltaAngle(0, now.x);
                roll = Shot == Shoot.Path ? Mathf.DeltaAngle(0, now.z) : 0;
                place = seen;
            }
            else if (Shot == Shoot.Free) { yaw = 30; pitch = 12; }
            if (shot != Shoot.Free) Locked = false;
            Shot = acting = shot;
            fresh = true; flybySet = false; sceneAt = -1; lookYaw = lookPitch = 0;
        }

        private void StayWithPlayer(float time)
        {
            Actor target = Target;
            if (target?.Player != true || target.Present(time)) return;
            Actor plane = stage.Tape.PlaneOf(target.Pilot, time);
            if (plane != null && plane.Present(time)) Follow(plane.Id);
        }

        internal void FollowPlayer(string pilot)
        {
            Actor plane = stage.Tape.PlaneOf(pilot, stage.Head.Time);
            if (plane == null) return;
            if (!plane.Present(stage.Head.Time)) stage.Head.Jump(plane.Born + 0.1f);
            Watch(plane.Id);
        }

        internal void Watch(int id) { Reeling = false; Follow(id); }

        private void Follow(int id) { TargetId = id; fresh = true; flybySet = false; lookYaw = lookPitch = lockShare = 0; }

        internal void Step(int direction)
        {
            System.Collections.Generic.List<string> players = stage.Tape.Players();
            int count = players.Count, at = Target?.Player == true ? players.IndexOf(Target.Pilot) : direction > 0 ? -1 : 0;
            for (int i = 1; i <= count; i++)
            {
                Actor plane = stage.Tape.PlaneOf(players[((at + direction * i) % count + count) % count], stage.Head.Time);
                if (plane == null || plane.Id == TargetId || !plane.Present(stage.Head.Time)) continue;
                Watch(plane.Id);
                Plugin.Ui?.Say("Spectating " + plane.Pilot);
                return;
            }
            Plugin.Ui?.Say("No other player is flying now. Open the map to choose any unit.");
        }

        private readonly Keeper railKeeper;
        internal string SavedAt { get; private set; } = "";
        internal bool SaveFailing => railKeeper.Failing || reelKeeper.Failing;

        internal void Save() => Saved(railKeeper.Save() | reelKeeper.Save());

        internal void KeepSafe(float delta) => Saved(railKeeper.Tick(delta) | reelKeeper.Tick(delta));

        private void Saved(bool wrote) { if (wrote) SavedAt = DateTime.Now.ToString("HH:mm:ss"); }

        internal static void Troubled(string what, string problem)
        {
            Plugin.Log.LogWarning(what + " not saved: " + problem);
            Plugin.Ui?.Say("Your changes could not be saved: " + problem);
        }

        internal void Hold()
        {
            CameraStateManager cam = SceneSingleton<CameraStateManager>.i;
            if (cam != null && cam.currentState != seat) cam.SwitchState(seat);
        }

        private void Film(CameraStateManager cam)
        {
            float delta = Mathf.Min(Clock.Delta, 0.1f), time = stage.Head.Time;
            if (jumps != stage.Head.Jumps) { jumps = stage.Head.Jumps; fresh = true; flybySet = false; lockShare = 1; }
            Clip clip = Playing(time);
            StayWithPlayer(time);
            Actor target = Target;
            if (target != null && !target.Present(time))
                foreach (Actor a in stage.Cast)
                    if (a != target && a.Name == target.Name && a.Model == target.Model && a.Body.Count > 0
                        && Mathf.Abs(time >= target.Gone ? a.Born - target.Gone : a.Gone - target.Born) < 0.1f) { TargetId = a.Id; break; }
            Scene scene = default;
            bool directed = Shot == Shoot.Auto, planned = directed && Direct(time, out scene);
            Puppet star = stage.Find(planned ? scene.Actor : TargetId);
            if (star != null && !star.Visible) star = null;
            bool looking = !PointerTaken && Input.GetMouseButton(1);
            float mx = looking ? Input.GetAxisRaw("Mouse X") * 2.2f * Settings.LookSpeed.Value * Mathf.Min(1, fov / 50) : 0;
            float my = looking ? Input.GetAxisRaw("Mouse Y") * 2.2f * Settings.LookSpeed.Value * Mathf.Min(1, fov / 50) : 0;
            float wheel = PointerTaken ? 0 : Input.mouseScrollDelta.y;
            Shoot shot = acting;
            bool special = planned && scene.Angle >= Angle.Wing, still = directed && star == null && !special;
            if (star == null && !directed && shot != Shoot.Free && shot != Shoot.Path) shot = Shoot.Free;
            if (special || still) shot = Shoot.Orbit;
            Seating(cam, shot == Shoot.Cockpit ? star : null);
            float zoom = clip != null ? clip.Fov : Settings.Fov.Value, wanted = zoom;
            Quaternion facing = aimed;
            Now = special ? SceneNames[scene.Angle - Angle.Wing] : still ? "Waiting" : ShotNames[(int)shot];
            Vector3 focus = star != null ? star.Root.position : Convert.ToLocal(place) + facing * Vector3.forward * 100;
            bool clamp = !still && shot != Shoot.Cockpit && shot != Shoot.Path && shot != Shoot.Free;
            if (special)
            {
                clamp = scene.Angle > Angle.Nose;
                Special(scene, time, delta, star, ref facing, ref wanted, ref focus);
                fresh = false;
            }
            else if (!still) switch (shot)
            {
                case Shoot.Free:
                    if (acting != Shoot.Free) { if (fresh) { Vector3 e = facing.eulerAngles; yaw = e.y; pitch = Mathf.DeltaAngle(0, e.x); } }
                    if (Plugin.Ui?.Typing != true) roll = Mathf.DeltaAngle(0, roll + ((Input.GetKey(KeyCode.Z) ? 1 : 0) - (Input.GetKey(KeyCode.X) ? 1 : 0)) * 40 * delta);
                    if (wheel != 0 && Input.GetKey(KeyCode.LeftControl)) Settings.Fov.Value = Mathf.Clamp(Settings.Fov.Value * Mathf.Pow(0.92f, wheel), 5, 110);
                    else if (wheel != 0) Settings.FlySpeed.Value = Mathf.Clamp(Settings.FlySpeed.Value * Mathf.Pow(1.2f, wheel), 1, 2000);
                    Vector3 push = facing * Keys() * (Settings.FlySpeed.Value * (Input.GetKey(KeyCode.LeftShift) ? 5 : 1));
                    drift = Settings.Glide.Value < 0.01f ? push : Vector3.Lerp(drift, push, 1 - Mathf.Exp(-delta / (Settings.Glide.Value * 0.6f)));
                    place += (drift * delta).Plain();
                    if (Locked && acting == Shoot.Free && Track(star, time, delta, mx, my, cam.mainCamera.aspect, ref facing)) Now = "Tracking";
                    else
                    {
                        yaw += mx; pitch = Mathf.Clamp(pitch - my, -89, 89);
                        Soften(delta);
                        facing = Quaternion.Euler(softPitch, softYaw, roll);
                    }
                    fresh = false;
                    break;
                case Shoot.Orbit:
                    if (directed && stage.Head.Playing) yaw += delta * 4;
                    yaw += mx; pitch = Mathf.Clamp(pitch - my, -85, 85);
                    distance = Mathf.Clamp(distance * Mathf.Pow(0.88f, wheel), 0.6f, 200);
                    Soften(delta);
                    facing = Quaternion.Euler(softPitch, softYaw, 0);
                    place = Convert.ToWorld(star.Root.position - facing * Vector3.forward * (star.Radius * softDistance * 0.5f));
                    fresh = false;
                    break;
                case Shoot.Chase:
                    distance = Mathf.Clamp(distance * Mathf.Pow(0.88f, wheel), 0.6f, 200);
                    lookYaw += mx; lookPitch = Mathf.Clamp(lookPitch - my, -80, 80);
                    Soften(delta);
                    Vector3 way = star.Velocity(time);
                    Vector3 ahead = way.sqrMagnitude > 100 ? way : star.Root.forward;
                    Quaternion behind = Quaternion.LookRotation(ahead, Mathf.Abs(ahead.normalized.y) > 0.98f ? star.Root.up : Vector3.up);
                    smoothed = fresh ? behind : Quaternion.Slerp(smoothed, behind, 1 - Mathf.Exp(-delta / Mathf.Max(0.01f, Settings.Smoothing.Value)));
                    facing = smoothed * Quaternion.Euler(lookPitch + 8, lookYaw, 0);
                    place = Convert.ToWorld(star.Root.position + Vector3.up * star.Radius * 0.12f - facing * Vector3.forward * (star.Radius * softDistance * 0.5f));
                    fresh = false;
                    break;
                case Shoot.Cockpit:
                    Transform eyes = star.Parts.Eyes != null ? star.Parts.Eyes : star.Root;
                    Pose head = default;
                    bool recorded = Settings.FollowHead.Value && star.Actor.Own && stage.Tape.Head.Count > 0
                        && ((head = Steady.At(stage.Tape.Head, time, Settings.HeadGlide.Value * 0.5f)).State & NodeState.Active) != 0;
                    if (recorded)
                    {
                        facing = star.Root.rotation * head.Rotation.Unity();
                        place = Convert.ToWorld(star.Root.TransformPoint(head.Position.Unity()));
                    }
                    else
                    {
                        if (Settings.FollowHead.Value) lookYaw = lookPitch = 0;
                        else { lookYaw = Mathf.Clamp(lookYaw + mx, -165, 165); lookPitch = Mathf.Clamp(lookPitch - my, -80, 80); }
                        facing = eyes.rotation * Quaternion.Euler(lookPitch, lookYaw, 0);
                        place = Convert.ToWorld(eyes.position);
                    }
                    break;
                case Shoot.Flyby:
                    Vec at = star.Actor.Body.At(time, true).Position;
                    if (!flybySet || (at - flybySpot).Length > Mathf.Max(900, star.Radius * 40)) PlaceFlyby(star, time);
                    place = flybySpot;
                    facing = Quaternion.LookRotation(star.Root.position - Convert.ToLocal(place));
                    wanted = Mathf.Clamp(2 * Mathf.Atan2(star.Radius * 2.2f, (at - place).Length) * Mathf.Rad2Deg, Mathf.Min(6, zoom), zoom);
                    break;
                case Shoot.Path:
                    if (!Rail.At(time, Where, out RailView key)) { acting = Shot = Shoot.Free; break; }
                    place = key.Position; facing = key.Rotation.Unity(); fov = wanted = key.Fov;
                    if (Rail.Aim >= 0 && Where(Rail.Aim, out Vec aim, out _) && (aim - place).Length > 0.5f) facing = Quaternion.LookRotation((aim - place).Unity());
                    break;
            }
            fov = shot == Shoot.Path ? wanted : Mathf.Lerp(fov, wanted, 1 - Mathf.Exp(-delta * 8));
            Vector3 spot = Convert.ToLocal(place);
            if (clamp && Physics.Raycast(spot + Vector3.up * 60, Vector3.down, out RaycastHit hit, 61.5f, PhysicsLayers.StaticsMask))
            {
                spot = hit.point + Vector3.up * 1.5f;
                place = Convert.ToWorld(spot);
                if ((focus - spot).sqrMagnitude > 0.01f) facing = Quaternion.LookRotation(focus - spot);
            }
            Finish(clip, time, shot, ref spot, ref facing);
            cam.transform.SetPositionAndRotation(spot, facing * Jolt(time, spot));
            cam.cameraVelocity = Vector3.zero;
            cam.mainCamera.fieldOfView = fov;
            cam.cockpitCamRender.fieldOfView = fov;
            cam.windNoiseExternal.volume = 0;
            stage.Grade(clip != null ? clip.Look : -1);
        }

        private static Vector3 Keys()
        {
            if (Plugin.Ui != null && Plugin.Ui.Typing) return Vector3.zero;
            float X(KeyCode plus, KeyCode minus) => (Input.GetKey(plus) ? 1 : 0) - (Input.GetKey(minus) ? 1 : 0);
            return new Vector3(X(KeyCode.D, KeyCode.A), X(KeyCode.E, KeyCode.Q), X(KeyCode.W, KeyCode.S));
        }

        private void PlaceFlyby(Puppet star, float time)
        {
            Vec soon = star.Actor.Body.At(Mathf.Min(time + 2.5f, stage.Head.Length), true).Position;
            Vector3 way = star.Velocity(time);
            Vector3 side = way.sqrMagnitude > 1 ? Vector3.Cross(Vector3.up, way.normalized) : star.Root.right;
            if ((cut & 1) == 0) side = -side;
            flybySpot = soon + (side.normalized * star.Radius * 2.5f + Vector3.up * star.Radius * 0.3f).Plain();
            flybySet = true;
        }

        private void Seating(CameraStateManager cam, Puppet wanted)
        {
            if (inside != null && inside != wanted) inside.Seat(false);
            if (wanted != null && !wanted.Inside) wanted.Seat(true);
            inside = wanted;
            bool within = wanted != null;
            if (cam.cockpitCamRender.enabled != within) cam.cockpitCamRender.enabled = within;
            cam.mainCamera.nearClipPlane = within ? 0.2f : 0.5f;
        }

        private static readonly string[] SceneNames = { "Wing", "Nose", "Weapon", "Impact", "Enemy shot" };

        private bool Direct(float time, out Scene scene)
        {
            var wish = (TargetId, Settings.DirectRest.Value, Settings.DirectWeapons.Value, Settings.DirectShooters.Value);
            if (film == null || !wish.Equals(filmFor))
            {
                filmFor = wish;
                film = Director.Plan(stage.Tape, TargetId, new DirectorRules { Rest = wish.Item2, Weapons = wish.Item3, Shooters = wish.Item4 }, seed);
                sceneAt = -1;
                int weapons = 0, impacts = 0, shooters = 0;
                foreach (Scene s in film) { if (s.Angle == Angle.Weapon) weapons++; else if (s.Angle == Angle.Impact) impacts++; else if (s.Angle == Angle.Shooter) shooters++; }
                Plugin.Log.LogInfo($"Director planned {film.Count} scenes for {Target?.Name}: {shooters} enemy shots, {weapons} weapon shots, {impacts} impacts");
            }
            scene = default;
            int at = Director.At(film, time);
            if (at < 0) { filmed = -1; return false; }
            scene = film[at];
            filmed = scene.Actor;
            if (at == sceneAt) return true;
            sceneAt = at;
            cut++;
            fresh = true; flybySet = false; lookYaw = lookPitch = 0;
            acting = scene.Angle == Angle.Orbit ? Shoot.Orbit : scene.Angle == Angle.Cockpit ? Shoot.Cockpit : scene.Angle == Angle.Flyby ? Shoot.Flyby : Shoot.Chase;
            yaw = scene.Roll * 77 % 360; pitch = 4 + scene.Roll * 13 % 24; distance = 2.4f + scene.Roll % 5 * 0.5f;
            return true;
        }

        private float SizeOf(int id, float unknown) => stage.Find(id)?.Radius ?? unknown;

        private void Special(Scene scene, float time, float delta, Puppet star, ref Quaternion facing, ref float wanted, ref Vector3 focus)
        {
            float hand = (scene.Roll & 1) == 0 ? 1 : -1;
            Tape tape = stage.Tape;
            if (!tape.Actors.TryGetValue(scene.Actor, out Actor actor)) return;
            Vector3 at = Convert.ToLocal(actor.Body.At(time, true).Position), from;
            switch (scene.Angle)
            {
                case Angle.Wing:
                case Angle.Nose:
                    if (star == null) return;
                    float r = star.Radius;
                    bool wing = scene.Angle == Angle.Wing;
                    Vector3 mount = wing ? new Vector3(hand * r * 0.75f, r * 0.16f, -r * 0.45f) : new Vector3(hand * r * 0.35f, r * 0.12f, r * 1.25f);
                    Vector3 aim = wing ? new Vector3(hand * r * 0.15f, 0, r * 0.6f) : Vector3.zero;
                    from = star.Root.position + star.Root.rotation * mount;
                    focus = star.Root.position + star.Root.rotation * aim;
                    facing = Quaternion.LookRotation(focus - from, star.Root.up);
                    place = Convert.ToWorld(from);
                    return;
                case Angle.Weapon:
                {
                    Vector3 way = actor.Body.Velocity(time).Unity();
                    if (way.sqrMagnitude > 1) travel = fresh ? way.normalized : Vector3.Slerp(travel, way.normalized, 1 - Mathf.Exp(-delta / 0.15f)).normalized;
                    Vector3 across = Vector3.Cross(Vector3.up, travel);
                    if (across.magnitude > 0.15f) side = across.normalized;
                    else side = Vector3.ProjectOnPlane(side, travel).normalized;
                    Vector3 up = Vector3.Cross(travel, side);
                    float size = SizeOf(scene.Actor, 3);
                    int view = scene.Roll % 3;
                    from = view == 0 ? at - travel * size * 3.2f + up * size * 0.9f
                        : view == 1 ? at + side * size * 2.6f - travel * size * 1.2f + up * size * 0.3f
                        : at + travel * size * 3f + side * size * 1.4f + up * size * 0.4f;
                    focus = view == 0 ? at + travel * size * 6 : at;
                    facing = Quaternion.LookRotation(focus - from, up);
                    place = Convert.ToWorld(from);
                    return;
                }
                case Angle.Impact:
                    if (fresh) lookout = Lookout(scene, actor);
                    focus = Convert.ToLocal(scene.Spot);
                    from = Convert.ToLocal(lookout);
                    from += (from - focus) * (0.02f * (time - scene.Start));
                    facing = Quaternion.LookRotation(focus - from);
                    place = Convert.ToWorld(from);
                    wanted = 50;
                    return;
                case Angle.Shooter:
                {
                    Vector3 toward = travel;
                    if (Target != null) { toward = Convert.ToLocal(Target.Body.At(time, true).Position) - at; toward.y = 0; }
                    toward = toward.sqrMagnitude > 1 ? toward.normalized : Vector3.forward;
                    float size = Mathf.Max(6, SizeOf(scene.Actor, 10));
                    from = at - toward * size * 2.4f + Vector3.Cross(Vector3.up, toward) * size * 1.1f + Vector3.up * size * 0.7f;
                    focus = at + Vector3.up * size * 0.5f;
                    if (tape.Actors.TryGetValue(scene.Other, out Actor missile) && time > missile.Born)
                        focus = Vector3.Lerp(focus, Convert.ToLocal(missile.Body.At(time, true).Position), Mathf.SmoothStep(0, 1, (time - missile.Born) / 1.2f));
                    facing = Quaternion.LookRotation(focus - from);
                    place = Convert.ToWorld(from);
                    return;
                }
            }
        }

        private Vec Lookout(Scene scene, Actor weapon)
        {
            Vector3 centre = Convert.ToLocal(scene.Spot);
            Vector3 way = weapon.Body.Velocity(scene.Start).Unity();
            way.y = 0;
            way = way.sqrMagnitude > 1 ? way.normalized : Vector3.forward;
            float size = SizeOf(scene.Other, 10);
            float away = Mathf.Clamp(40 + size * 3 + 12 * Mathf.Pow(Mathf.Max(0, scene.Size), 1f / 3), 80, 6000);
            Vector3 best = centre + Vector3.up * away;
            foreach (float height in new[] { 16f, 32f, 55f })
                foreach (float turn in new[] { 110f, -110f, 75f, -75f, 145f, -145f })
                {
                    Vector3 out_ = Quaternion.AngleAxis(turn, Vector3.up) * way;
                    Vector3 spot = centre + (out_ * Mathf.Cos(height * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(height * Mathf.Deg2Rad)) * away;
                    Vector3 start = centre + Vector3.up * 5 + out_ * Mathf.Min(size, away * 0.3f);
                    if (!Physics.Linecast(start, spot, PhysicsLayers.StaticsMask)) return Convert.ToWorld(spot);
                }
            return Convert.ToWorld(best);
        }
    }
}
