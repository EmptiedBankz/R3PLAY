using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Cysharp.Threading.Tasks;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using NuclearOption.SceneLoading;
using R3.Core;
using UnityEngine;
using Pose = R3.Core.Pose;
using Object = UnityEngine.Object;

namespace R3.Game
{
    internal sealed class Stage
    {
        internal static Stage Current { get; private set; }
        internal static bool Busy { get; private set; }
        internal static string Doing { get; private set; } = "";
        internal static event Action<string> Problem;

        internal readonly Tape Tape;
        internal readonly string File;
        internal readonly Playhead Head;
        internal readonly CameraCrew Crew;
        internal readonly Dictionary<int, Puppet> Puppets = new Dictionary<int, Puppet>();
        internal readonly List<Actor> Cast = new List<Actor>();
        internal GameMap Map { get; private set; }
        private readonly HashSet<int> broken = new HashSet<int>();
        private readonly ModelBank bank = new ModelBank();
        private readonly Transform ground;
        internal Transform Ground => ground;
        private readonly Effects extras;
        private readonly Voices voices;
        private readonly Screens screens;
        internal readonly Lamps Lamps;
        private readonly Filters filters;
        private readonly List<GameObject> effects = new List<GameObject>();
        private readonly Dictionary<int, BulletSim.TracerView> tracers = new Dictionary<int, BulletSim.TracerView>();
        private readonly List<int> spent = new List<int>();
        private float before;
        private int seenJumps = -1;

        private Stage(Tape tape, string file)
        {
            Tape = tape; File = file;
            Head = new Playhead(tape.Length);
            ground = new GameObject("R3PLAY stage").transform;
            foreach (Actor a in tape.Actors.Values) Cast.Add(a);
            Cast.Sort((a, b) => Rank(a) != Rank(b) ? Rank(a).CompareTo(Rank(b)) : a.Born.CompareTo(b.Born));
            Crew = new CameraCrew(this);
            extras = new Effects(this, bank);
            voices = new Voices(this);
            screens = new Screens(this, bank);
            Lamps = new Lamps(this);
            filters = new Filters(ground);
        }

        private static int Rank(Actor a) => a.Own ? 0 : a.Kind == ActorKind.Aircraft ? 1 : a.Kind == ActorKind.Ship ? 2 : a.Kind == ActorKind.Vehicle ? 3 : a.Kind == ActorKind.Missile ? 5 : 4;

        internal static async UniTaskVoid Open(string file)
        {
            if (Busy) return;
            Busy = true;
            try
            {
                Doing = "Reading the recording";
                float read = 0;
                System.Threading.Tasks.Task<Tape> reading = System.Threading.Tasks.Task.Run(() => { using (FileStream s = Library.Open(file)) return TapeReader.Read(s, p => read = p); });
                while (!reading.IsCompleted) { Doing = $"Reading the recording  {read * 100:F0}%"; await UniTask.Yield(); }
                Tape tape = reading.GetAwaiter().GetResult();
                if (tape.Actors.Count == 0) throw new InvalidDataException("There is nothing in this recording.");

                Doing = "Loading the map";
                NetworkManagerNuclearOption net = NetworkManagerNuclearOption.i;
                if (Current != null) Drop();
                if (net.Server.Active || net.Client.Active) { await net.StopAsync(false); await UniTask.Yield(); }
                Sky sky = tape.SkyAt(0);
                byte.TryParse(tape.Get("mapType"), out byte type);
#pragma warning disable CS0618
                var map = new MapKey((MapKey.KeyType)type, tape.Get("map"));
#pragma warning restore CS0618
                MissionManager.NewMission(new NewMissionConfig("R3PLAY replay", map, PlayerMode.SingleAndMultiplayer, null));
                MissionEnvironment env = MissionManager.CurrentMission.environment;
                env.timeOfDay = sky.Hour; env.timeFactor = 0; env.weatherIntensity = sky.Weather; env.cloudAltitude = sky.CloudHeight;
                env.windSpeed = sky.WindSpeed; env.windHeading = sky.WindHeading;
                await net.StartHostAsync(new HostOptions(SocketType.Offline, GameState.SinglePlayer, map));
                float limit = Time.realtimeSinceStartup + 60;
                while (!MissionManager.IsRunning || SceneSingleton<CameraStateManager>.i == null)
                {
                    if (Time.realtimeSinceStartup > limit) throw new TimeoutException("The map did not finish loading.");
                    await UniTask.Yield();
                }
                Doing = "Setting the stage";
                await UniTask.Yield();
                var stage = new Stage(tape, file);
                await stage.Prepare();
                stage.Map = new GameMap(stage);
                Current = stage;
                Meter.Replay.Reset(); Meter.Menus.Reset();
                Plugin.Log.LogInfo($"Replay open: {tape.Actors.Count} units, {tape.Length:F0} s, {tape.Shots.Count} tracers{(tape.Cut ? ", file ends early" : "")}");
                Plugin.Log.LogInfo("Recording version " + tape.Version + ": " + stage.extras.Summary);
                if (string.IsNullOrEmpty(tape.Get("map"))) Problem?.Invoke("This recording does not say which map it was made on, so the ground may be wrong.");
                stage.Head.Playing = true;
                Doing = "";
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Replay could not open: " + e);
                Problem?.Invoke("Could not open the replay. " + e.Message);
                await Leave();
            }
        }

        internal static void Close() { if (Busy && Doing.Length == 0) Leave().Forget(); }

        private static async UniTask Leave()
        {
            Doing = "Closing the replay";
            try
            {
                Drop();
                NetworkManagerNuclearOption net = NetworkManagerNuclearOption.i;
                if (net.Server.Active || net.Client.Active) await net.StopAsync(false);
            }
            catch (Exception e) { Plugin.Log.LogError("Closing the replay: " + e); }
            finally { Time.timeScale = 1; Busy = false; Doing = ""; }
        }

        private static void Drop()
        {
            Stage stage = Current;
            Current = null;
            Time.timeScale = 1;
            if (stage == null) return;
            Plugin.Log.LogInfo(Meter.Replay.Report("Speed in the replay") + "; " + Meter.Menus.Report("menus"));
            Plugin.Log.LogInfo("Sound: " + stage.voices.Summary);
            stage.Map?.Close();
            stage.Crew.Save();
            stage.filters.Close();
            stage.Lamps.Save();
            stage.voices.Close();
            stage.screens.Close();
            foreach (Puppet p in stage.Puppets.Values) p.Remove();
            stage.ClearEffects();
            stage.extras.Clear(true);
            stage.bank.Clear();
            if (stage.ground != null) Object.Destroy(stage.ground.gameObject);
        }

        private async UniTask Prepare()
        {
            Stopwatch watch = Stopwatch.StartNew();
            for (int i = 0; i < Cast.Count; i++)
            {
                Actor actor = Cast[i];
                if (watch.ElapsedMilliseconds > 25)
                {
                    Doing = $"Setting the stage  {i * 100 / Cast.Count}%";
                    await UniTask.Yield();
                    if (SceneSingleton<CameraStateManager>.i == null) throw new InvalidOperationException("The map closed while the replay was loading.");
                    watch.Restart();
                }
                try
                {
                    if (Encyclopedia.Lookup.TryGetValue(actor.Model, out UnitDefinition definition) && definition.unitPrefab != null) bank.Ready(definition.unitPrefab);
                    foreach (Fitting f in actor.Fittings)
                        if (Encyclopedia.WeaponLookup.TryGetValue(f.Model, out WeaponMount weapon) && weapon.prefab != null) bank.Ready(weapon.prefab);
                }
                catch (Exception e) { Plugin.Log.LogWarning($"Could not prepare {actor.Model}: {e.Message}"); continue; }
                if (actor.Born <= 4) Build(actor);
            }
        }

        internal void Tick()
        {
            if (SceneSingleton<CameraStateManager>.i == null)
            {
                if (Doing.Length == 0) Leave().Forget();
                return;
            }
            Head.Advance(Clock.Delta);
            Crew.Cut();
            float pace = Head.Playing && !Head.Reverse ? Mathf.Min(4, Head.Speed) : 0;
            if (!Mathf.Approximately(Time.timeScale, pace)) Time.timeScale = pace;
            bool jumped = Head.Jumps != seenJumps;
            seenJumps = Head.Jumps;
            float time = Head.Time;
            if (jumped) ClearEffects();
            Hire(time, Export.Running ? 5000 : jumped ? 30 : 3);
            Vector3 camera = SceneSingleton<CameraStateManager>.i.transform.position;
            bool forward = Head.Playing && !Head.Reverse;
            foreach (Puppet p in Puppets.Values)
            {
                p.Show(time, camera, jumped, forward);
                if (jumped) p.ClearSmoke();
                if (Settings.Trails.Value && p.Parts.Trails.Length > 0 && (forward || jumped)) p.Smoke(time, jumped);
            }
            if (forward && !jumped && Settings.Blasts.Value) Blasts(before, time);
            Try("effects", () => extras.Tick(before, time, jumped, forward));
            Tracers(time, camera);
            Sky(time);
            Try("sound", () => voices.Tick(time, camera, jumped, forward));
            Try("screens", () => screens.Tick(time));
            Try("lights", () => Lamps.Tick(time));
            Try("autosave", () => { Crew.KeepSafe(Time.unscaledDeltaTime); Lamps.KeepSafe(Time.unscaledDeltaTime); });
            before = time;
        }

        internal void Grade(int look) => Try("filters", () => filters.Tick(look));

        private readonly HashSet<string> failed = new HashSet<string>();

        private void Try(string what, Action work)
        {
            try { work(); }
            catch (Exception e) { if (failed.Add(what + e.Message)) Plugin.Log.LogError($"Replay {what}: {e}"); }
        }

        private void Hire(float time, int budget)
        {
            Stopwatch watch = Stopwatch.StartNew();
            foreach (Actor actor in Cast)
            {
                if (Puppets.ContainsKey(actor.Id) || broken.Contains(actor.Id) || time < actor.Born - 4f || time >= actor.Gone) continue;
                if (watch.ElapsedMilliseconds >= budget) return;
                Build(actor);
            }
        }

        private void Build(Actor actor)
        {
            if (!Encyclopedia.Lookup.TryGetValue(actor.Model, out UnitDefinition definition) || definition.unitPrefab == null)
            {
                broken.Add(actor.Id);
                Plugin.Log.LogWarning("The game no longer has " + actor.Model);
                return;
            }
            try { Puppets[actor.Id] = new Puppet(Tape, actor, definition, bank, ground); }
            catch (Exception e) { broken.Add(actor.Id); Plugin.Log.LogError($"Could not build {actor.Model}: {e}"); }
        }

        private void Blasts(float from, float to)
        {
            for (int i = Tape.MomentAfter(from); i < Tape.Moments.Count && Tape.Moments[i].Time <= to; i++)
            {
                Moment m = Tape.Moments[i];
                if (m.Kind != MomentKind.Blast || !Encyclopedia.Lookup.TryGetValue(m.Text, out UnitDefinition d) || d.unitPrefab == null) continue;
                if (!d.unitPrefab.TryGetComponent(out Missile missile) || missile.warhead == null) continue;
                try { Blast(missile.warhead, m); } catch (Exception e) { Plugin.Log.LogWarning("Explosion skipped: " + e.Message); }
            }
            effects.RemoveAll(e => e == null);
        }

        private void Blast(Missile.Warhead warhead, Moment m)
        {
            Vector3 at = Convert.ToLocal(m.Position);
            bool armed = (m.Surface & 1) != 0, armour = (m.Surface & 2) != 0, land = (m.Surface & 4) != 0;
            GameObject effect = !armed ? warhead.fizzleEffect : m.Position.Y < 0.1f ? warhead.underwaterEffect
                : armour ? warhead.armorEffect : land ? warhead.terrainEffect : warhead.airEffect;
            if (effect == null) effect = warhead.airEffect;
            if (effect == null) return;
            Vector3 normal = m.Normal.Unity();
            Quaternion facing = normal.sqrMagnitude > 0.01f ? Quaternion.LookRotation(normal) : Quaternion.identity;
            GameObject made = Tape.Version >= 3 ? extras.Place(effect, at, facing) : Object.Instantiate(effect, at, facing, Datum.origin);
            Shockwave wave = made.GetComponentInChildren<Shockwave>();
            if (wave != null && m.Size > 200f) wave.SetOwner(PersistentID.None, m.Size * 1E-06f);
            effects.Add(made);
            Object.Destroy(made, m.Size > 200f ? 240f : 30f);
        }

        internal struct TracerLook { internal uint Key; internal float Speed, Size; internal Color Colour; }
        private TracerLook[] looks;
        private readonly Dictionary<int, TracerLook> sizes = new Dictionary<int, TracerLook>();

        internal TracerLook Look(Shot shot)
        {
            if (looks == null)
            {
                var found = new List<TracerLook>();
                foreach (Gun gun in Resources.FindObjectsOfTypeAll<Gun>())
                {
                    if (gun.info == null) continue;
                    Color32 c = gun.tracerColor;
                    found.Add(new TracerLook { Key = (uint)(c.r << 16 | c.g << 8 | c.b), Speed = gun.info.muzzleVelocity, Size = gun.tracerSize, Colour = gun.tracerColor });
                }
                looks = new List<TracerLook>(new HashSet<TracerLook>(found)).ToArray();
            }
            float speed = shot.Velocity.Length, nearest = float.MaxValue;
            var best = new TracerLook { Size = 1, Colour = new Color(((shot.Colour >> 16) & 255) / 255f, ((shot.Colour >> 8) & 255) / 255f, (shot.Colour & 255) / 255f) * 4 };
            foreach (TracerLook l in looks)
                if (l.Key == shot.Colour && Mathf.Abs(l.Speed - speed) < nearest) { nearest = Mathf.Abs(l.Speed - speed); best = l; }
            return best;
        }

        private void Tracers(float time, Vector3 camera)
        {
            const float longest = 12f;
            int low = 0, high = Tape.Shots.Count;
            while (low < high) { int middle = (low + high) / 2; if (Tape.Shots[middle].Time < time - longest) low = middle + 1; else high = middle; }
            spent.Clear();
            foreach (int key in tracers.Keys) if (!Settings.Tracers.Value || Tape.Shots[key].Time > time || Tape.Shots[key].End < time) spent.Add(key);
            foreach (int key in spent) { if (tracers[key] != null) BulletSim.ReleaseTracer(tracers[key]); tracers.Remove(key); sizes.Remove(key); }
            if (!Settings.Tracers.Value) return;
            float fov = SceneSingleton<CameraStateManager>.i.mainCamera.fieldOfView;
            for (int i = low; i < Tape.Shots.Count && Tape.Shots[i].Time <= time; i++)
            {
                Shot shot = Tape.Shots[i];
                if (shot.End < time) continue;
                Vector3 at = Convert.ToLocal(shot.At(time)), next = Convert.ToLocal(shot.At(time + 0.02f)), way = next - at;
                if (way.sqrMagnitude < 0.0001f) continue;
                if (!sizes.TryGetValue(i, out TracerLook look)) sizes[i] = look = Look(shot);
                float width = look.Size * 0.45f + Mathf.Sqrt((at - camera).magnitude) * 0.002f * fov;
                if (!tracers.TryGetValue(i, out BulletSim.TracerView view) || view == null)
                {
                    tracers[i] = view = BulletSim.GetTracer();
                    view.Setup(at, Quaternion.LookRotation(way), Vector3.one, look.Colour);
                }
                view.transform.SetPositionAndRotation(at, Quaternion.LookRotation(way));
                view.transform.localScale = new Vector3(width, width, way.magnitude);
            }
        }

        private void Sky(float time)
        {
            LevelInfo level = NetworkSceneSingleton<LevelInfo>.i;
            if (level == null || Tape.Skies.Count == 0) return;
            Sky sky = Tape.SkyAt(time);
            if (Mathf.Abs(level.timeOfDay - sky.Hour) > 0.0005f) level.NetworktimeOfDay = sky.Hour;
            if (Mathf.Abs(level.conditions - sky.Weather) > 0.005f) level.Networkconditions = sky.Weather;
            if (Mathf.Abs(level.cloudHeight - sky.CloudHeight) > 1f) level.NetworkcloudHeight = sky.CloudHeight;
        }

        private void ClearEffects()
        {
            foreach (GameObject e in effects) if (e != null) Object.Destroy(e);
            effects.Clear();
            foreach (BulletSim.TracerView t in tracers.Values) if (t != null) BulletSim.ReleaseTracer(t);
            tracers.Clear();
            sizes.Clear();
        }

        internal Puppet Find(int id) => Puppets.TryGetValue(id, out Puppet p) ? p : null;
    }
}
