using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace R3.Game
{
    internal sealed class PuppetParts : MonoBehaviour
    {
        public Renderer[] Cockpit = new Renderer[0], Hull = new Renderer[0], Painted = new Renderer[0], Crew = new Renderer[0];
        public Transform Eyes;
        public Transform[] Points = new Transform[0];
        public int[] PointKeys = new int[0];
        public ParticleSystem[] Trails = new ParticleSystem[0];
        public Transform[] TrailFrom = new Transform[0];
        public float[] TrailStep = new float[0], TrailDelay = new float[0], TrailLife = new float[0];
        public float[] TrailThick = new float[0], TrailThin = new float[0], TrailSize = new float[0];
        public ParticleSystem[] Drifting = new ParticleSystem[0];
    }

    internal sealed class ModelBank
    {
        private readonly Dictionary<GameObject, GameObject> puppets = new Dictionary<GameObject, GameObject>();
        private readonly Dictionary<Type, Type[]> needs = new Dictionary<Type, Type[]>();
        private readonly GameObject shelf;

        internal ModelBank()
        {
            shelf = new GameObject("R3PLAY models");
            shelf.SetActive(false);
        }

        internal GameObject Copy(GameObject prefab, Transform parent)
        {
            GameObject copy = Object.Instantiate(Ready(prefab), parent);
            if (copy.TryGetComponent(out PuppetParts parts))
                foreach (ParticleSystem smoke in parts.Drifting)
                {
                    if (smoke == null) continue;
                    ParticleSystem.MainModule main = smoke.main;
                    main.simulationSpace = ParticleSystemSimulationSpace.Custom;
                    main.customSimulationSpace = Datum.origin;
                }
            return copy;
        }

        internal GameObject Ready(GameObject prefab)
        {
            if (!puppets.TryGetValue(prefab, out GameObject puppet) || puppet == null) puppets[prefab] = puppet = Build(prefab);
            return puppet;
        }

        internal Dictionary<Transform, int> Order(GameObject prefab)
        {
            if (orders.TryGetValue(prefab, out var order)) return order;
            orders[prefab] = order = new Dictionary<Transform, int>();
            foreach (Transform t in prefab.GetComponentsInChildren<Transform>(true)) order[t] = order.Count;
            return order;
        }
        private readonly Dictionary<GameObject, Dictionary<Transform, int>> orders = new Dictionary<GameObject, Dictionary<Transform, int>>();
        internal Transform Shelf => shelf.transform;

        internal void Clear() { puppets.Clear(); if (shelf != null) Object.Destroy(shelf); }

        private GameObject Build(GameObject prefab)
        {
            GameObject copy = Object.Instantiate(prefab, shelf.transform);
            copy.name = prefab.name;
            var parts = copy.AddComponent<PuppetParts>();
            Note(copy, parts);
            foreach (ParticleSystem smoke in copy.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = smoke.main;
                main.playOnAwake = false;
                main.stopAction = ParticleSystemStopAction.None;
            }
            foreach (Transform t in copy.GetComponentsInChildren<Transform>(true)) Strip(t.gameObject, Keep);
            copy.SetActive(true);
            return copy;
        }

        private static void Note(GameObject copy, PuppetParts parts)
        {
            if (copy.TryGetComponent(out Unit unit)) parts.Eyes = unit.cockpitViewPoint;
            if (copy.TryGetComponent(out Aircraft aircraft))
            {
                parts.Cockpit = aircraft.cockpitRenderers ?? parts.Cockpit;
                parts.Hull = aircraft.exteriorRenderers ?? parts.Hull;
                var painted = new List<Renderer>();
                foreach (UnitPart part in copy.GetComponentsInChildren<UnitPart>(true))
                    if (part.damageMaterial?.renderers != null) painted.AddRange(part.damageMaterial.renderers);
                painted.RemoveAll(r => r == null);
                parts.Painted = painted.ToArray();
                var crew = new List<Renderer>();
                foreach (Pilot pilot in copy.GetComponentsInChildren<Pilot>(true)) if (pilot.skinnedMeshRenderer != null) crew.Add(pilot.skinnedMeshRenderer);
                parts.Crew = crew.ToArray();
                var points = new List<Transform>();
                var keys = new List<int>();
                WeaponManager weapons = aircraft.weaponManager != null ? aircraft.weaponManager : copy.GetComponentInChildren<WeaponManager>(true);
                for (int s = 0; weapons != null && weapons.hardpointSets != null && s < weapons.hardpointSets.Length; s++)
                    for (int p = 0; p < weapons.hardpointSets[s].hardpoints.Count; p++)
                    {
                        Transform point = weapons.hardpointSets[s].hardpoints[p].transform;
                        if (point == null) continue;
                        points.Add(point); keys.Add(PointKey(s, p));
                    }
                parts.Points = points.ToArray(); parts.PointKeys = keys.ToArray();
            }
            var drifting = new List<ParticleSystem>();
            foreach (SetGlobalParticles world in copy.GetComponentsInChildren<SetGlobalParticles>(true)) if (world.systems != null) drifting.AddRange(world.systems);
            foreach (VaporEffect vapour in copy.GetComponentsInChildren<VaporEffect>(true))
                if (vapour.emitters != null) foreach (VaporEmitter e in vapour.emitters) if (e != null && !e.localSpace) drifting.Add(e.particles);
            drifting.RemoveAll(s => s == null);
            parts.Drifting = drifting.ToArray();
            var trails = new List<TrailEmitter>();
            foreach (TrailEmitter trail in copy.GetComponentsInChildren<TrailEmitter>(true))
                if (trail.trailSystem != null && trail.emitTransform != null) trails.Add(trail);
            parts.Trails = trails.ConvertAll(t => t.trailSystem).ToArray();
            parts.TrailFrom = trails.ConvertAll(t => t.emitTransform).ToArray();
            parts.TrailStep = trails.ConvertAll(t => Mathf.Max(2f, t.segmentLength)).ToArray();
            parts.TrailDelay = trails.ConvertAll(t => t.emitDelay).ToArray();
            parts.TrailLife = trails.ConvertAll(t => t.emitLifetime).ToArray();
            parts.TrailThick = trails.ConvertAll(t => t.opacity).ToArray();
            parts.TrailThin = trails.ConvertAll(t => t.opacityVariation).ToArray();
            parts.TrailSize = trails.ConvertAll(t => t.scaleVariation).ToArray();
        }

        internal static int PointKey(int set, int point) => set * 256 + point;

        internal void Strip(GameObject thing, Predicate<Component> keep)
        {
            var left = new List<Component>();
            foreach (Component c in thing.GetComponents<Component>()) if (c != null && !keep(c)) left.Add(c);
            while (left.Count > 0)
            {
                int before = left.Count;
                for (int i = left.Count - 1; i >= 0; i--)
                {
                    Component c = left[i];
                    if (left.Exists(o => o != c && Array.Exists(Needs(o.GetType()), n => n.IsInstanceOfType(c)))) continue;
                    left.RemoveAt(i);
                    Object.DestroyImmediate(c);
                }
                if (left.Count == before) { foreach (Component c in left) if (c is Behaviour b) b.enabled = false; break; }
            }
        }

        private static bool Keep(Component c) => c is Transform || c is MeshFilter || c is Renderer && !(c is TrailRenderer) || c is LODGroup
            || c is ParticleSystem || c is Light || c is PuppetParts || c.GetType().Name == "DecalProjector";

        internal sealed class Twin
        {
            private readonly Dictionary<Transform, int> order;
            private readonly Transform[] copy;
            internal readonly GameObject Prefab;
            internal Twin(ModelBank bank, GameObject prefab, Transform root) { Prefab = prefab; order = bank.Order(prefab); copy = root.GetComponentsInChildren<Transform>(true); }
            internal Transform Of(Transform original) => original != null && order.TryGetValue(original, out int i) && i < copy.Length ? copy[i] : null;
            internal T Of<T>(T original) where T : Component
            {
                Transform twin = original != null ? Of(original.transform) : null;
                return twin != null && twin.TryGetComponent(out T found) ? found : null;
            }
        }

        private Type[] Needs(Type type)
        {
            if (needs.TryGetValue(type, out Type[] list)) return list;
            var found = new List<Type>();
            foreach (RequireComponent r in type.GetCustomAttributes<RequireComponent>(true))
            {
                if (r.m_Type0 != null) found.Add(r.m_Type0);
                if (r.m_Type1 != null) found.Add(r.m_Type1);
                if (r.m_Type2 != null) found.Add(r.m_Type2);
            }
            return needs[type] = found.ToArray();
        }
    }
}
