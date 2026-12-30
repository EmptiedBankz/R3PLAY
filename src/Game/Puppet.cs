using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using R3.Core;
using UnityEngine;
using Pose = R3.Core.Pose;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using Object = UnityEngine.Object;

namespace R3.Game
{
    internal sealed class Puppet
    {
        internal readonly Actor Actor;
        internal readonly GameObject Thing;
        internal readonly Transform Root;
        internal readonly PuppetParts Parts;
        internal readonly float Radius;
        private readonly Track[] tracks;
        private readonly Transform[] pieces;
        private readonly Renderer[] renderers;
        private readonly ParticleSystem[] smoke;
        private readonly Light[] lights;
        private readonly bool[] costume;
        private readonly int[] shown;
        private readonly float[] trailAt;
        private readonly List<Material> materials = new List<Material>();
        private AsyncOperationHandle<LiveryData> paint;
        private bool gone, inside;
        private int skip;

        internal bool Visible { get; private set; }
        internal readonly List<ModelBank.Twin> Twins = new List<ModelBank.Twin>();
        private readonly List<Transform> sources = new List<Transform>();
        private PuppetDress dress;
        private PuppetWheels wheels;

        internal Transform Piece(int node) => node >= 0 && node < pieces.Length ? pieces[node] : null;
        internal Renderer Skin(int node) => node >= 0 && node < renderers.Length ? renderers[node] : null;
        internal Transform Source(int node) => node >= 0 && node < sources.Count ? sources[node] : null;
        internal int Sources => sources.Count;
        internal void Own(Material material) { if (!materials.Contains(material)) materials.Add(material); }
        internal void Refresh() { for (int i = 0; i < shown.Length; i++) shown[i] = -1; skip = 0; }

        internal Puppet(Tape tape, Actor actor, UnitDefinition definition, ModelBank bank, Transform stage)
        {
            Actor = actor;
            Thing = bank.Copy(definition.unitPrefab, stage);
            Thing.name = "R3PLAY " + actor.Name;
            Root = Thing.transform;
            Parts = Thing.GetComponent<PuppetParts>();
            Twins.Add(new ModelBank.Twin(bank, definition.unitPrefab, Root));
            Radius = Mathf.Max(3f, Mathf.Max(definition.length, definition.width, definition.height));
            var all = new List<Transform>();
            if (tape.Rigs.TryGetValue(actor.RigId, out Rig rig))
            {
                all.AddRange(Skeleton.Find(Root, rig.Paths));
                sources.AddRange(Skeleton.Find(definition.unitPrefab.transform, rig.Paths));
            }
            foreach (Fitting f in actor.Fittings) Hang(tape, bank, f, all);
            foreach (Extra extra in actor.Extras)
            {
                while (all.Count <= extra.Node && all.Count < ushort.MaxValue) all.Add(null);
                all[extra.Node] = PuppetDress.Make(extra, bank, Root);
            }
            pieces = all.ToArray();
            int count = pieces.Length;
            tracks = new Track[count]; renderers = new Renderer[count]; smoke = new ParticleSystem[count]; lights = new Light[count];
            costume = new bool[count]; shown = new int[count];
            var dressed = new HashSet<Renderer>(Parts.Cockpit);
            dressed.UnionWith(Parts.Hull); dressed.UnionWith(Parts.Crew);
            for (int i = 0; i < Parts.Trails.Length; i++) if (Parts.Trails[i] != null) SetUpTrail(Parts.Trails[i], stage);
            for (int i = 0; i < count; i++)
            {
                shown[i] = -1;
                actor.Nodes.TryGetValue(i, out tracks[i]);
                if (pieces[i] == null) continue;
                if (Array.Exists(Parts.Trails, t => t != null && t.transform == pieces[i])) { pieces[i] = null; continue; }
                pieces[i].TryGetComponent(out renderers[i]);
                pieces[i].TryGetComponent(out smoke[i]);
                pieces[i].TryGetComponent(out lights[i]);
                costume[i] = renderers[i] != null && dressed.Contains(renderers[i]);
            }
            trailAt = new float[Parts.Trails.Length];
            Seat(false);
            dress = new PuppetDress(this);
            wheels = new PuppetWheels(this, Twins[0]);
            Thing.SetActive(false);
            if (actor.Kind == ActorKind.Aircraft) Paint(definition).Forget();
        }

        private void Hang(Tape tape, ModelBank bank, Fitting fitting, List<Transform> all)
        {
            Transform mount = null;
            int point = Array.IndexOf(Parts.PointKeys, ModelBank.PointKey(fitting.Set, fitting.Point));
            if (point >= 0 && Encyclopedia.WeaponLookup.TryGetValue(fitting.Model, out WeaponMount weapon) && weapon.prefab != null)
            {
                mount = bank.Copy(weapon.prefab, Parts.Points[point]).transform;
                Twins.Add(new ModelBank.Twin(bank, weapon.prefab, mount));
            }
            all.Add(mount);
            sources.Add(mount != null ? Twins[Twins.Count - 1].Prefab.transform : null);
            if (!tape.Rigs.TryGetValue(fitting.RigId, out Rig rig)) return;
            sources.AddRange(mount != null ? Skeleton.Find(Twins[Twins.Count - 1].Prefab.transform, rig.Paths) : new Transform[rig.Paths.Length]);
            all.AddRange(mount != null ? Skeleton.Find(mount, rig.Paths) : new Transform[rig.Paths.Length]);
        }

        internal void Show(float time, Vector3 camera, bool jumped, bool playing)
        {
            Visible = Actor.Present(time) && Actor.Body.Count > 0;
            Pose pose = Visible ? Actor.Body.At(time, true) : default;
            Visible &= (pose.State & NodeState.Active) != 0;
            if (Thing.activeSelf != Visible) { Thing.SetActive(Visible); jumped = true; }
            if (!Visible) return;
            Vector3 position = Convert.ToLocal(pose.Position);
            Root.SetPositionAndRotation(position, pose.Rotation.Unity());
            float far = (position - camera).sqrMagnitude / (Radius * Radius);
            int every = jumped || far < 40000 ? 1 : far < 250000 ? 4 : 12;
            if (skip++ % every != 0) return;
            for (int i = 0; i < pieces.Length; i++)
            {
                Track track = tracks[i];
                if (track == null || pieces[i] == null) continue;
                int key = track.Find(time);
                bool resting = track.Count == 1 || key == track.Count - 1 || time < track.Start;
                if (resting && shown[i] == key && !jumped) continue;
                shown[i] = resting ? key : -1;
                Pose piece = track.At(time);
                Apply(i, piece, playing);
            }
            dress.Tick(time);
            wheels.Tick(time, jumped, every == 1);
        }

        private void Apply(int i, Pose pose, bool playing)
        {
            Transform piece = pieces[i];
            bool active = (pose.State & NodeState.Active) != 0;
            if (piece.gameObject.activeSelf != active) piece.gameObject.SetActive(active);
            if (!active) return;
            piece.SetLocalPositionAndRotation(pose.Position.Unity(), pose.Rotation.Unity());
            if (renderers[i] != null && !costume[i])
            {
                bool drawn = (pose.State & NodeState.Drawn) != 0;
                if (renderers[i].enabled != drawn) renderers[i].enabled = drawn;
            }
            if (lights[i] != null)
            {
                bool lit = (pose.State & NodeState.Lit) != 0;
                if (lights[i].enabled != lit) lights[i].enabled = lit;
            }
            if (smoke[i] != null)
            {
                bool on = playing && (pose.State & NodeState.Emitting) != 0;
                if (on && !smoke[i].isEmitting) smoke[i].Play(false);
                else if (!on && smoke[i].isEmitting) smoke[i].Stop(false, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        internal void Smoke(float time, bool jumped)
        {
            for (int i = 0; i < Parts.Trails.Length; i++)
            {
                ParticleSystem trail = Parts.Trails[i];
                if (trail == null) continue;
                float start = Actor.Born + Parts.TrailDelay[i], stop = Mathf.Min(start + Parts.TrailLife[i], Actor.Gone);
                float life = trail.main.startLifetime.constantMax;
                if (jumped) { trail.Clear(false); trailAt[i] = Mathf.Max(start, time - Mathf.Min(life, 20f)); }
                if (trailAt[i] < start) trailAt[i] = start;
                float until = Mathf.Min(time, stop);
                for (int guard = 0; guard < 400 * Closer && trailAt[i] < until; guard++)
                {
                    float speed = Mathf.Max(30f, Actor.Body.Velocity(trailAt[i]).Length);
                    var puff = new ParticleSystem.EmitParams { position = Actor.Body.At(trailAt[i], true).Position.Unity(), velocity = Vector3.zero };
                    float left = life - (time - trailAt[i]);
                    if (left > 0.1f)
                    {
                        puff.startLifetime = left;
                        float thick = Mathf.Clamp01(Parts.TrailThick[i] * (1 - Parts.TrailThin[i] * UnityEngine.Random.value));
                        puff.startColor = new Color(1, 1, 1, 1 - Mathf.Pow(1 - Mathf.Min(thick, 0.97f), 1.6f / Closer));
                        puff.startSize = trail.main.startSizeMultiplier * (1 - Parts.TrailSize[i] * UnityEngine.Random.value);
                        trail.Emit(puff, 1);
                    }
                    trailAt[i] += Parts.TrailStep[i] / Closer / speed;
                }
            }
        }

        internal void ClearSmoke()
        {
            foreach (ParticleSystem trail in Parts.Trails) if (trail != null) trail.Clear(false);
            foreach (ParticleSystem s in smoke) if (s != null) { s.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear); }
        }

        private const int Closer = 3;

        private static void SetUpTrail(ParticleSystem trail, Transform stage)
        {
            trail.transform.SetParent(stage, false);
            trail.gameObject.SetActive(true);
            ParticleSystem.MainModule main = trail.main;
            main.simulationSpace = ParticleSystemSimulationSpace.Custom;
            main.customSimulationSpace = Datum.origin;
            main.loop = true;
            ParticleSystem.EmissionModule emission = trail.emission;
            emission.enabled = false;
            main.maxParticles *= Closer;
        }

        internal void Seat(bool within)
        {
            inside = within;
            foreach (Renderer r in Parts.Cockpit) if (r != null) r.enabled = inside;
            foreach (Renderer r in Parts.Hull) if (r != null) r.enabled = !inside;
            foreach (Renderer r in Parts.Crew) if (r != null) r.enabled = !inside;
        }

        internal bool Inside => inside;
        internal Vector3 Velocity(float time) => Actor.Body.Velocity(time).Unity();

        private async UniTaskVoid Paint(UnitDefinition definition)
        {
            try
            {
                Aircraft model = definition.unitPrefab.GetComponent<Aircraft>();
                var type = (LiveryKey.KeyType)Actor.PaintType;
                var key = new LiveryKey(type, Actor.PaintIndex, Actor.PaintName);
                var (good, handle) = await key.Load(model);
                if (!good && type != LiveryKey.KeyType.Builtin) (good, handle) = await new LiveryKey(0).Load(model);
                if (!good) return;
                if (gone) { Addressables.Release(handle); return; }
                paint = handle;
                foreach (Renderer r in Parts.Painted)
                {
                    if (r == null) continue;
                    Material material = r.material;
                    materials.Add(material);
                    material.SetTexture("_Livery", handle.Result.Texture);
                    material.SetFloat("_Glossiness", handle.Result.Glossiness);
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning($"No paint for {Actor.Name}: {e.Message}"); }
        }

        internal void Remove()
        {
            gone = true;
            foreach (Material m in materials) if (m != null) Object.Destroy(m);
            if (paint.IsValid()) Addressables.Release(paint);
            foreach (ParticleSystem trail in Parts != null ? Parts.Trails : new ParticleSystem[0]) if (trail != null) Object.Destroy(trail.gameObject);
            if (Thing != null) Object.Destroy(Thing);
        }
    }
}
