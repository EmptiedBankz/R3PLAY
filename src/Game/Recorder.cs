using System;
using System.Collections.Generic;
using System.IO;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using R3.Core;
using UnityEngine;
using Pose = R3.Core.Pose;

namespace R3.Game
{
    internal sealed partial class Recorder
    {
        private const float OwnStep = 1f / 30f, FastStep = 1f / 20f, SlowStep = 1f / 5f, StillStep = 1f;

        private sealed class Watched
        {
            internal int Id;
            internal string Pilot;
            internal Unit Unit;
            internal Transform Root;
            internal ActorKind Kind;
            internal float Step, NodeStep, Next, NextNodes, NextLoad;
            internal int Load, Aim = -2;
            internal bool Own, Settled;
            internal Thinner Body;
            internal Transform[] Pieces, Parents;
            internal Renderer[] Renderers;
            internal ParticleSystem[] Smoke;
            internal Light[] Lights;
            internal Thinner[] Thinners;
            internal Details More;
        }

        private readonly Dictionary<Unit, Watched> watched = new Dictionary<Unit, Watched>();
        private readonly HashSet<Unit> skipped = new HashSet<Unit>();
        private readonly Dictionary<string, Rig> rigs = new Dictionary<string, Rig>();
        private readonly Dictionary<string, Skeleton> skeletons = new Dictionary<string, Skeleton>();
        private readonly Dictionary<BulletSim.Bullet, Shot> rounds = new Dictionary<BulletSim.Bullet, Shot>();
        private readonly List<Unit> finished = new List<Unit>();
        private readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        private TapeWriter tape;
        private Thinner head;
        private double began;
        private float nextSky, nextHead;
        private int nextId, headActor;

        internal static Recorder Current { get; private set; }
        internal bool Running => tape != null;
        internal string File { get; private set; }
        internal float Elapsed => Running ? (float)(Time.timeAsDouble - began) : 0;
        internal long Size => tape?.BytesWritten ?? 0;

        internal Recorder() { Current = this; }

        internal static bool Possible => MissionManager.IsRunning && !Stage.Busy
            && (GameManager.gameState == GameState.SinglePlayer || GameManager.gameState == GameState.Multiplayer);

        internal string Start(string folder)
        {
            if (Running) return null;
            if (!Possible)
            {
                Plugin.Log.LogInfo($"Not recording: mission running={MissionManager.IsRunning}, game state={GameManager.gameState}, replay={Stage.Busy}");
                return Stage.Busy ? "Close the replay before recording." : "Recording only works inside a mission. Start one, then press " + Settings.Record.Name + ".";
            }
            string mission = string.IsNullOrWhiteSpace(MissionManager.CurrentMission?.Name) ? "Mission" : MissionManager.CurrentMission.Name;
            try
            {
                Directory.CreateDirectory(folder);
                File = Library.FreePath(folder, mission + " " + DateTime.Now.ToString("yyyy-MM-dd HH-mm"));
                MapKey(out string mapType, out string mapPath);
                Plugin.Log.LogInfo("Map: " + (mapPath.Length > 0 ? mapPath : "unknown"));
                var info = new Dictionary<string, string>
                {
                    ["mission"] = mission, ["mapType"] = mapType, ["map"] = mapPath,
                    ["made"] = DateTime.UtcNow.ToString("o"), ["game"] = Application.version, ["mod"] = Plugin.Version,
                };
                tape = new TapeWriter(new FileStream(File, FileMode.CreateNew, FileAccess.Write, FileShare.Read), info);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Could not start recording: " + e);
                tape = null;
                return "Could not create the recording file.";
            }
            began = Time.timeAsDouble;
            nextSky = nextHead = 0; nextId = 0; headActor = -1;
            head = new Thinner(0.001f, 0.05f, 2f);
            Meter.Recording.Reset();
            try { BeginDetails(); } catch (Exception e) { Plugin.Log.LogWarning("Destroyed houses not read: " + e.Message); }
            Plugin.Log.LogInfo("Recording to " + Path.GetFileName(File));
            return null;
        }

        internal string Stop()
        {
            if (!Running) return null;
            float time = Elapsed;
            foreach (Watched w in watched.Values) Settle(w);
            if (head.Finish(out Pose last)) tape.Head(headActor, last);
            foreach (Shot open in rounds.Values) { Shot shot = open; if (time > shot.Time) { shot.End = time; shot.To = shot.From + shot.Velocity * (time - shot.Time); tape.Shot(shot); } }
            TapeWriter done = tape;
            tape = null;
            done.Finish(time);
            EndDetails();
            watched.Clear(); skipped.Clear(); rigs.Clear(); skeletons.Clear(); rounds.Clear();
            Plugin.Log.LogInfo($"Recording stopped after {time:F0} s, {done.BytesWritten / 1024} KB, {nextId} units");
            Plugin.Log.LogInfo(Meter.Recording.Report("Speed while recording"));
            return done.Failure == null ? null : "The disk stopped accepting data: " + done.Failure.Message;
        }

        internal string Tick()
        {
            if (!Running) return null;
            if (!Possible) { Stop(); return "Recording saved."; }
            float time = Elapsed;
            clock.Restart();
            foreach (Unit unit in UnitRegistry.allUnits)
            {
                if (unit == null || watched.ContainsKey(unit) || skipped.Contains(unit)) continue;
                bool urgent = unit is Missile || GameManager.IsLocalAircraft(unit);
                if (urgent || clock.ElapsedMilliseconds < 4) Meet(unit, time);
            }
            finished.Clear();
            foreach (var pair in watched)
            {
                Watched w = pair.Value;
                if (w.Root == null || Changed(w, time)) { finished.Add(pair.Key); continue; }
                Sample(w, time);
            }
            foreach (Unit unit in finished) { Settle(watched[unit]); tape.Gone(watched[unit].Id, time); watched.Remove(unit); }
            TickDetails(time);
            if (time >= nextHead) { nextHead = time + OwnStep; Head(time); }
            if (time >= nextSky) { nextSky = time + 2f; Sky(time); }
            tape.Tick(time);
            if (tape.Failure == null) return null;
            return Stop();
        }

        private bool Changed(Watched w, float time)
        {
            if (time < w.NextLoad || !(w.Unit is Aircraft aircraft)) return false;
            w.NextLoad = time + 0.5f;
            Sign(w, aircraft);
            return Load(aircraft) != w.Load || GameManager.IsLocalAircraft(aircraft) && !w.Own;
        }

        private void Sign(Watched w, Aircraft aircraft)
        {
            if (aircraft.Player == null || aircraft.unitName == null || aircraft.unitName == w.Pilot || !Actor.Signed(aircraft.unitName)) return;
            w.Pilot = aircraft.unitName;
            tape.Pilot(w.Id, w.Pilot);
        }

        private static int Load(Aircraft aircraft)
        {
            int sum = 17;
            if (aircraft.weaponManager == null || aircraft.weaponManager.hardpointSets == null) return sum;
            foreach (HardpointSet set in aircraft.weaponManager.hardpointSets)
                foreach (Hardpoint point in set.hardpoints)
                {
                    GameObject hung = point.GetSpawnedPrefab();
                    sum = unchecked(sum * 31 + (hung != null ? hung.GetInstanceID() : 0));
                }
            return sum;
        }

        private void Meet(Unit unit, float time)
        {
            UnitDefinition definition = unit.definition;
            if (definition == null || definition.unitPrefab == null || string.IsNullOrEmpty(definition.jsonKey) || unit.BuiltIn)
            {
                skipped.Add(unit);
                if (unit.BuiltIn) MeetFixture(unit, time);
                return;
            }
            ActorKind kind = unit is Aircraft ? ActorKind.Aircraft : unit is Missile ? ActorKind.Missile : unit is GroundVehicle ? ActorKind.Vehicle
                : unit is Ship ? ActorKind.Ship : unit is Building ? ActorKind.Building : unit is PilotDismounted ? ActorKind.Person : ActorKind.Other;
            try
            {
                var actor = new Actor
                {
                    Id = nextId++, Kind = kind, Model = definition.jsonKey, Name = unit.unitName ?? definition.unitName ?? "",
                    Side = unit.NetworkHQ != null && unit.NetworkHQ.faction != null ? unit.NetworkHQ.faction.factionName : "",
                    Own = GameManager.IsLocalAircraft(unit), Born = time,
                };
                Skeleton skeleton = Bones(definition.jsonKey, definition.unitPrefab, out actor.RigId);
                var pieces = new List<Transform>();
                var parents = new List<Transform>();
                var costume = new List<bool>();
                Func<string, Transform> strayed = name =>
                {
                    foreach (UnitPart part in unit.partLookup)
                        if (part != null && part.name == name && part.transform.parent == null) return part.transform;
                    return null;
                };
                Gather(skeleton, unit.transform, pieces, parents, costume, strayed);
                if (unit is Aircraft aircraft)
                {
                    LiveryKey paint = aircraft.NetworkLiveryKey;
                    actor.PaintType = (byte)paint.Type; actor.PaintIndex = paint.Index;
                    actor.PaintName = paint.Type == LiveryKey.KeyType.Workshop ? paint.Id.ToString() : paint.AppDataName ?? "";
                    actor.Fittings = Fittings(aircraft, pieces, parents, costume);
                }
                var w = new Watched { Id = actor.Id, Unit = unit, Root = unit.transform, Kind = kind, Pieces = pieces.ToArray(), Parents = parents.ToArray(),
                    Own = actor.Own, NextLoad = time + 0.5f, Load = unit is Aircraft loaded ? Load(loaded) : 0 };
                bool still = kind == ActorKind.Building || kind == ActorKind.Other && !(unit is Container);
                bool fast = kind == ActorKind.Aircraft || kind == ActorKind.Missile;
                w.Step = actor.Own ? OwnStep : fast ? FastStep : still ? StillStep : SlowStep;
                w.NodeStep = actor.Own ? OwnStep : fast ? 0.1f : still ? 2f : SlowStep;
                w.Next = time; w.NextNodes = time;
                w.Body = new Thinner(fast ? 0.015f : 0.03f, 0.1f, fast ? 4f : 20f);
                int count = w.Pieces.Length;
                w.Renderers = new Renderer[count]; w.Smoke = new ParticleSystem[count]; w.Lights = new Light[count]; w.Thinners = new Thinner[count];
                for (int i = 0; i < count; i++)
                {
                    w.Thinners[i] = new Thinner(0.004f, 0.25f, 30f);
                    if (w.Pieces[i] == null) continue;
                    if (!costume[i]) w.Pieces[i].TryGetComponent(out w.Renderers[i]);
                    w.Pieces[i].TryGetComponent(out w.Smoke[i]);
                    w.Pieces[i].TryGetComponent(out w.Lights[i]);
                }
                tape.Actor(actor);
                watched.Add(unit, w);
                if (unit is Aircraft flown) Sign(w, flown);
                try { w.More = Examine(w, time); }
                catch (Exception e) { Plugin.Log.LogWarning($"No details for {definition.jsonKey}: {e.Message}\n{e.StackTrace}"); }
                if (actor.Own) headActor = actor.Id;
                if (kind == ActorKind.Missile && unit is Missile missile)
                {
                    Aim(w, missile, time);
                    tape.Moment(new Moment { Time = time, Kind = MomentKind.Launch, ActorId = IdOf(missile.owner), Text = actor.Name, Position = Convert.ToWorld(unit.transform.position) });
                }
                unit.onDisableUnit += OnLost;
            }
            catch (Exception e)
            {
                skipped.Add(unit);
                Plugin.Log.LogWarning($"Not recording {definition.jsonKey}: {e.Message}\n{e.StackTrace}");
            }
        }

        private void OnLost(Unit unit)
        {
            unit.onDisableUnit -= OnLost;
            if (!Running || !watched.TryGetValue(unit, out Watched w) || w.Root == null || w.Kind == ActorKind.Missile) return;
            tape.Moment(new Moment { Time = Elapsed, Kind = MomentKind.Lost, ActorId = w.Id, Text = unit.unitName, Position = Convert.ToWorld(w.Root.position) });
        }

        private void Aim(Watched w, Missile missile, float time)
        {
            int target = UnitRegistry.TryGetUnit(missile.targetID, out Unit aimed) ? IdOf(aimed) : -1;
            if (target == w.Aim) return;
            w.Aim = target;
            tape.Aim(w.Id, IdOf(missile.owner), target, time);
        }

        private int IdOf(Unit unit) => unit != null && watched.TryGetValue(unit, out Watched w) ? w.Id : -1;

        private Skeleton Bones(string model, GameObject prefab, out int rigId)
        {
            if (!skeletons.TryGetValue(model, out Skeleton bones)) skeletons[model] = bones = new Skeleton(model, prefab);
            if (!rigs.TryGetValue(model, out Rig rig))
            {
                rigs[model] = rig = new Rig { Id = rigs.Count, Model = model, Paths = bones.Paths() };
                tape.Rig(rig);
            }
            rigId = rig.Id;
            return bones;
        }

        private static void Gather(Skeleton bones, Transform root, List<Transform> pieces, List<Transform> parents, List<bool> costume, Func<string, Transform> strayed)
        {
            int first = pieces.Count;
            Transform[] found = Skeleton.Find(root, bones.Paths(), strayed);
            for (int i = 0; i < found.Length; i++)
            {
                int parent = bones.Pieces[i].Parent;
                pieces.Add(found[i]);
                parents.Add(parent < 0 ? root : pieces[first + parent]);
                costume.Add(bones.Pieces[i].Costume);
            }
        }

        private Fitting[] Fittings(Aircraft aircraft, List<Transform> pieces, List<Transform> parents, List<bool> costume)
        {
            var list = new List<Fitting>();
            HardpointSet[] sets = aircraft.weaponManager != null ? aircraft.weaponManager.hardpointSets : null;
            for (int s = 0; sets != null && s < sets.Length; s++)
                for (int p = 0; p < sets[s].hardpoints.Count; p++)
                {
                    Hardpoint point = sets[s].hardpoints[p];
                    GameObject hung = point.GetSpawnedPrefab();
                    WeaponMount mount = point.mount.WeaponMount;
                    if (hung == null || mount == null || mount.prefab == null) continue;
                    Skeleton bones = Bones("mount:" + mount.jsonKey, mount.prefab, out int rig);
                    list.Add(new Fitting { Set = s, Point = p, RigId = rig, Model = mount.jsonKey });
                    pieces.Add(hung.transform); parents.Add(point.transform); costume.Add(false);
                    Gather(bones, hung.transform, pieces, parents, costume, null);
                }
            return list.ToArray();
        }

        private void Sample(Watched w, float time)
        {
            if (time >= w.Next)
            {
                w.Next = time + w.Step;
                w.Root.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
                var pose = new Pose(time, Convert.ToWorld(position), rotation.Plain(), w.Root.gameObject.activeInHierarchy ? NodeState.Active | NodeState.Drawn : NodeState.None);
                if (pose.Position.Finite && w.Body.Offer(pose, out Pose keep)) tape.Body(w.Id, keep);
            }
            if (time < w.NextNodes) return;
            w.NextNodes = time + (w.Settled ? w.NodeStep : w.NodeStep * (0.5f + w.Id % 8 / 16f));
            w.Settled = true;
            if (w.Unit is Missile missile) Aim(w, missile, time);
            SampleDetails(w, time);
            for (int i = 0; i < w.Pieces.Length; i++)
            {
                Transform piece = w.Pieces[i], parent = w.Parents[i];
                Pose pose;
                if (piece == null || parent == null) pose = new Pose(time, default, Rot.Identity, NodeState.None);
                else
                {
                    Vector3 position; Quaternion rotation;
                    if (piece.parent == parent) piece.GetLocalPositionAndRotation(out position, out rotation);
                    else
                    {
                        position = parent.InverseTransformPoint(piece.position);
                        rotation = Quaternion.Inverse(parent.rotation) * piece.rotation;
                    }
                    pose = new Pose(time, position.Plain(), rotation.Plain(), State(w, i, piece));
                }
                if (pose.Position.Finite && w.Thinners[i].Offer(pose, out Pose keep)) tape.Node(w.Id, i, keep);
            }
        }

        private static NodeState State(Watched w, int i, Transform piece)
        {
            NodeState state = piece.gameObject.activeSelf ? NodeState.Active : NodeState.None;
            if (w.Renderers[i] == null || w.Renderers[i].enabled) state |= NodeState.Drawn;
            if (w.Smoke[i] != null && w.Smoke[i].isEmitting && w.Smoke[i].emission.enabled) state |= NodeState.Emitting;
            if (w.Lights[i] != null && w.Lights[i].enabled) state |= NodeState.Lit;
            return state;
        }

        private void Settle(Watched w)
        {
            SettleDetails(w);
            if (w.Body.Finish(out Pose body)) tape.Body(w.Id, body);
            for (int i = 0; i < w.Thinners.Length; i++) if (w.Thinners[i].Finish(out Pose piece)) tape.Node(w.Id, i, piece);
            if (w.Unit != null) w.Unit.onDisableUnit -= OnLost;
        }

        private void Head(float time)
        {
            if (!Settings.RecordHead.Value || headActor < 0) return;
            CameraStateManager cameras = SceneSingleton<CameraStateManager>.i;
            if (cameras == null || !GameManager.GetLocalAircraft(out Aircraft own) || own == null || !watched.TryGetValue(own, out Watched w)) return;
            bool inside = cameras.currentState == cameras.cockpitState && cameras.followingUnit == own;
            Pose pose;
            if (inside)
            {
                Transform eyes = cameras.mainCamera.transform;
                pose = new Pose(time, own.transform.InverseTransformPoint(eyes.position).Plain(),
                    (Quaternion.Inverse(own.transform.rotation) * eyes.rotation).Plain(), NodeState.Active);
            }
            else pose = new Pose(time, default, Rot.Identity, NodeState.None);
            if (head.Offer(pose, out Pose keep)) tape.Head(w.Id, keep);
        }

        private void Sky(float time)
        {
            LevelInfo level = NetworkSceneSingleton<LevelInfo>.i;
            if (level == null) return;
            Vector3 wind = level.windVelocity;
            tape.Sky(new Sky { Time = time, Hour = level.timeOfDay, Weather = level.conditions, CloudHeight = level.cloudHeight,
                WindSpeed = wind.magnitude, WindHeading = Mathf.Repeat(Mathf.Atan2(wind.x, wind.z) * Mathf.Rad2Deg, 360) });
        }

        private static void MapKey(out string type, out string path)
        {
            NuclearOption.SceneLoading.MapDetails loaded = NuclearOption.SceneLoading.MapLoader.i.CurrentDetails;
            NuclearOption.SceneLoading.MapKey? key = loaded != null ? loaded.JsonKey : NetworkManagerNuclearOption.i.MapKey;
            type = key.HasValue ? ((byte)key.Value.Type).ToString() : "0";
            path = key.HasValue ? key.Value.Path ?? "" : "";
        }

        internal void Fired(BulletSim.Bullet round, Vector3 muzzle, Color colour)
        {
            if (!Running || rounds.Count > 4000 || rounds.ContainsKey(round)) return;
            Color32 c = colour;
            rounds[round] = new Shot { Time = Elapsed, From = Convert.ToWorld(muzzle), Velocity = round.velocity.Plain(), Colour = (uint)(c.r << 16 | c.g << 8 | c.b) };
        }

        internal void Landed(BulletSim.Bullet round)
        {
            if (!rounds.TryGetValue(round, out Shot shot)) return;
            rounds.Remove(round);
            shot.End = Elapsed;
            shot.To = round.position.AsVector3().Plain();
            if (Running && shot.End > shot.Time) tape.Shot(shot);
        }

        internal void Exploded(Missile missile, bool armed, bool armour, bool ground, Vector3 normal)
        {
            if (!Running || missile.definition == null) return;
            byte surface = (byte)((armed ? 1 : 0) | (armour ? 2 : 0) | (ground ? 4 : 0));
            tape.Moment(new Moment { Time = Elapsed, Kind = MomentKind.Blast, ActorId = IdOf(missile), Text = missile.definition.jsonKey,
                Position = Convert.ToWorld(missile.transform.position), Normal = normal.Plain(), Size = missile.blastYield, Surface = surface });
        }

        internal bool Mark()
        {
            if (!Running) return false;
            tape.Moment(new Moment { Time = Elapsed, Kind = MomentKind.Marker, ActorId = headActor, Text = "Marker" });
            return true;
        }
    }
}
