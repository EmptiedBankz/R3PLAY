using System;
using System.Collections.Generic;
using R3.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace R3.Game
{
    internal sealed class Effects
    {
        internal static bool Placing { get; private set; }

        private sealed class Flame { internal GameObject Thing; internal DamageParticles Source; internal float NextSlow; }
        private sealed class Down { internal Ruin Ruin; internal GameObject Thing; internal List<GameObject> Rubble; internal Renderer[] Hidden; internal Transform Building; internal GameObject[] Wires; }
        private sealed class Falling { internal Fall Path; internal GameObject Thing; internal ParticleSystem Smoke; internal Light Light; internal ParticleSystem[] All; internal float Next, Rate, Slow, Tail = 6; internal bool Lent; }

        private readonly Stage stage;
        private readonly ModelBank bank;
        private readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>(), sources = new Dictionary<string, GameObject>();
        private readonly Dictionary<Fire, Flame> flames = new Dictionary<Fire, Flame>();
        private readonly Dictionary<int, GameObject> wrecks = new Dictionary<int, GameObject>();
        private readonly Dictionary<string, Down> fallen = new Dictionary<string, Down>();
        private readonly Dictionary<string, Component> buildings = new Dictionary<string, Component>();
        private readonly Dictionary<int, Falling> decoys = new Dictionary<int, Falling>();
        private readonly List<GameObject> passing = new List<GameObject>();
        private readonly List<Fire> cold = new List<Fire>();
        private readonly List<string> risen = new List<string>();
        private readonly List<int> spent = new List<int>();
        private readonly HashSet<string> missing = new HashSet<string>();
        private readonly Dictionary<string, Ruin> state = new Dictionary<string, Ruin>();

        internal Effects(Stage stage, ModelBank bank)
        {
            this.stage = stage; this.bank = bank;
            if (stage.Tape.Version < 3) return;
            foreach (ParticleSystem p in Resources.FindObjectsOfTypeAll<ParticleSystem>())
            {
                if (p.gameObject.scene.IsValid()) continue;
                GameObject top = p.transform.root.gameObject;
                if (!prefabs.ContainsKey(top.name)) prefabs[top.name] = top;
            }
            foreach (DamageParticles d in Resources.FindObjectsOfTypeAll<DamageParticles>())
            {
                if (d.gameObject.scene.IsValid()) continue;
                sources[d.transform.root.name + "|" + d.name] = d.gameObject;
                if (!sources.ContainsKey("|" + d.name)) sources["|" + d.name] = d.gameObject;
            }
            FindBuildings();
        }

        private float searched = -10;
        private void FindBuildings()
        {
            if (stage.Tape.Ruins.Count == 0 || Time.unscaledTime < searched + 2) return;
            searched = Time.unscaledTime;
            foreach (Unit unit in UnitRegistry.allUnits) if (unit != null && !string.IsNullOrEmpty(unit.MapUniqueName)) buildings["map:" + unit.MapUniqueName] = unit;
            foreach (MapBuildingSet set in Object.FindObjectsByType<MapBuildingSet>(FindObjectsSortMode.None))
                for (int i = 0; set.mapBuildings != null && i < set.mapBuildings.Length; i++)
                    if (set.mapBuildings[i] != null) buildings[Recorder.HouseKey(set, i)] = set.mapBuildings[i];
        }

        internal string Summary => $"{stage.Tape.Fires.Count} fires, {stage.Tape.Pops.Count} hits and wrecks, {stage.Tape.Ruins.Count} building changes, {stage.Tape.Decoys.Count} flares; "
            + $"{sources.Count} fire and {prefabs.Count} effect models, {buildings.Count} map buildings known";

        internal void Tick(float before, float time, bool jumped, bool forward)
        {
            if (stage.Tape.Version < 3) return;
            if (jumped) Clear(false);
            Fires(time, jumped);
            if (forward && !jumped && Settings.Blasts.Value) Pops(before, time);
            Wrecks(time);
            Ruins(time, jumped || !forward);
            Decoys(time, forward || jumped, forward && !jumped);
        }

        internal GameObject Place(GameObject prefab, Vector3 at, Quaternion facing)
        {
            Placing = true;
            try
            {
                GameObject made = Object.Instantiate(prefab, at, facing, Datum.origin);
                if (stage.Tape.Version >= 3) foreach (DamageParticles d in made.GetComponentsInChildren<DamageParticles>(true)) d.gameObject.SetActive(false);
                return made;
            }
            finally { Placing = false; }
        }

        private GameObject Known(Dictionary<string, GameObject> from, string name)
        {
            if (from.TryGetValue(name, out GameObject found) && found != null) return found;
            if (missing.Add(name)) Plugin.Log.LogInfo("Effect not found in the game: " + name);
            return null;
        }

        private void Fires(float time, bool jumped)
        {
            bool wanted = Settings.Fires.Value;
            cold.Clear();
            if (wanted) Choose(time, jumped);
            foreach (var pair in flames) if (!wanted || !pair.Key.Burning(time) || pair.Value.Thing == null || !chosen.Contains(pair.Key)) cold.Add(pair.Key);
            foreach (Fire f in cold) { if (flames[f].Thing != null) Object.Destroy(flames[f].Thing); flames.Remove(f); }
            if (!wanted) return;
            int lit = 0;
            foreach (Hearth.Spot spot in spots)
            {
                Fire fire = spot.Fire;
                if (!fire.Burning(time)) continue;
                bool there = Where(fire, time, out Vector3 at, out Quaternion facing, out float speed);
                if (!flames.TryGetValue(fire, out Flame flame))
                {
                    if (!there || !jumped && lit >= 15) continue;
                    lit++;
                    flame = Light(fire, time, at, facing, speed);
                    if (flame == null) continue;
                    flames[fire] = flame;
                }
                if (flame.Thing.activeSelf != there) flame.Thing.SetActive(there);
                if (!there) continue;
                flame.Thing.transform.SetPositionAndRotation(at, flame.Source.orientUpward ? Quaternion.identity : facing);
                if (time < flame.NextSlow) continue;
                flame.NextSlow = time + 1;
                float age = time - fire.Time;
                foreach (var part in flame.Source.systemBehaviours) part.Update(age, speed);
                if (flame.Source.fireLight != null) flame.Source.fireLight.enabled = age < flame.Source.fireLifetime || flame.Source.fireLifetime <= 0;
            }
        }

        private const int MostFires = 90;
        private readonly List<Hearth.Spot> spots = new List<Hearth.Spot>();
        private readonly HashSet<Fire> chosen = new HashSet<Fire>();
        private float nextChoice, chosenAt;

        private void Choose(float time, bool jumped)
        {
            List<Fire> all = stage.Tape.Fires;
            int low = 0, high = all.Count;
            while (low < high) { int middle = (low + high) / 2; if (all[middle].Time <= time) low = middle + 1; else high = middle; }
            bool started = low > 0 && all[low - 1].Time > chosenAt;
            if (!jumped && !started && time >= chosenAt && Time.unscaledTime < nextChoice) return;
            nextChoice = Time.unscaledTime + 0.3f; chosenAt = time;
            Vector3 eyes = SceneSingleton<CameraStateManager>.i.mainCamera.transform.position;
            spots.Clear(); chosen.Clear();
            for (int i = 0; i < low; i++)
                if (all[i].Burning(time) && Where(all[i], time, out Vector3 at, out _, out _))
                    spots.Add(new Hearth.Spot { Fire = all[i], Distance = Vector3.Distance(at, eyes), Lit = flames.ContainsKey(all[i]) });
            Hearth.Choose(spots, time, MostFires);
            foreach (Hearth.Spot s in spots) chosen.Add(s.Fire);
        }

        private bool Where(Fire fire, float time, out Vector3 at, out Quaternion facing, out float speed)
        {
            facing = fire.Rotation.Unity(); speed = 0;
            if (time >= fire.Loose) { at = Convert.ToLocal(fire.Rest); return true; }
            if (fire.Actor < 0) { at = Convert.ToLocal(fire.Position); return true; }
            at = default;
            Puppet p = stage.Find(fire.Actor);
            if (p == null || !p.Visible) return false;
            Transform holder = p.Piece(fire.Node);
            if (holder == null) holder = p.Root;
            at = holder.TransformPoint(fire.Position.Unity()); facing = holder.rotation * facing;
            speed = p.Velocity(time).magnitude;
            return true;
        }

        private Flame Light(Fire fire, float time, Vector3 at, Quaternion facing, float speed)
        {
            string plain = fire.Name.Substring(fire.Name.IndexOf('|'));
            GameObject prefab = sources.TryGetValue(fire.Name, out GameObject exact) ? exact : Known(sources, plain);
            if (prefab == null) { fire.End = fire.Time; return null; }
            GameObject made;
            Placing = true;
            try { made = Object.Instantiate(prefab, at, facing, Datum.origin); }
            finally { Placing = false; }
            made.SetActive(true);
            var source = made.GetComponent<DamageParticles>();
            float age = time - fire.Time;
            if (source.fireLight != null) source.lightBaseIntensity = source.fireLight.intensity;
            source.enabled = source.snapToWater || source.fireLight != null;
            foreach (var part in source.systemBehaviours)
            {
                if (part.system == null) continue;
                part.Initialize(speed);
                part.fadeOpacity = Mathf.Clamp01(1 - Mathf.Max(0, age - part.duration) / Mathf.Max(0.5f, part.fadeDuration));
                if (age > 1.5f && speed < 30) part.system.Simulate(Mathf.Min(age, part.system.main.loop ? 8 : 20), false, true);
                part.system.Play(false);
            }
            return new Flame { Thing = made, Source = source, NextSlow = time };
        }

        private void Pops(float from, float to)
        {
            List<Pop> pops = stage.Tape.Pops;
            passing.RemoveAll(p => p == null);
            for (int i = After(from); i < pops.Count && pops[i].Time <= to; i++)
            {
                Pop pop = pops[i];
                if (pop.Kind == PopKind.Wreck || pop.Kind == PopKind.Puff && !Settings.Puffs.Value) continue;
                GameObject prefab = Known(prefabs, pop.Name);
                if (prefab == null) continue;
                Vector3 at = Convert.ToLocal(pop.Position);
                if (pop.Kind == PopKind.Puff) { SceneSingleton<ParticleEffectManager>.i?.GetPrefabEffect(prefab)?.Play(at, pop.Rotation.Unity()); continue; }
                GameObject made = Place(prefab, at, pop.Rotation.Unity());
                passing.Add(made);
                Object.Destroy(made, 40);
            }
        }

        private int After(float time)
        {
            List<Pop> pops = stage.Tape.Pops;
            int low = 0, high = pops.Count;
            while (low < high) { int middle = (low + high) / 2; if (pops[middle].Time <= time) low = middle + 1; else high = middle; }
            return low;
        }

        private void Wrecks(float time)
        {
            List<Pop> pops = stage.Tape.Pops;
            if (wreckList == null) { wreckList = new List<int>(); for (int i = 0; i < pops.Count; i++) if (pops[i].Kind == PopKind.Wreck) wreckList.Add(i); }
            foreach (int i in wreckList)
            {
                bool there = pops[i].Time <= time;
                if (!wrecks.TryGetValue(i, out GameObject wreck))
                {
                    if (!there) continue;
                    GameObject prefab = Encyclopedia.Lookup.TryGetValue(pops[i].Name, out UnitDefinition d) && d.unitPrefab != null && d.unitPrefab.TryGetComponent(out GroundVehicle v) ? v.wreckage : null;
                    wrecks[i] = wreck = prefab != null ? bank.Copy(prefab, stage.Ground) : null;
                }
                if (wreck == null) continue;
                if (wreck.activeSelf != there) wreck.SetActive(there);
                if (there) wreck.transform.SetPositionAndRotation(Convert.ToLocal(pops[i].Position), pops[i].Rotation.Unity());
            }
        }
        private List<int> wreckList;

        private void Ruins(float time, bool settled)
        {
            if (stage.Tape.Ruins.Count == 0) return;
            state.Clear();
            if (Settings.Ruins.Value) foreach (Ruin r in stage.Tape.Ruins) if (r.Time <= time) state[r.Key] = r;
            risen.Clear();
            foreach (var pair in fallen) if (!state.TryGetValue(pair.Key, out Ruin now) || now.Standing || now.Time != pair.Value.Ruin.Time) risen.Add(pair.Key);
            foreach (string key in risen) { Raise(fallen[key]); fallen.Remove(key); }
            int made = 0;
            foreach (var pair in state)
            {
                if (pair.Value.Standing || fallen.ContainsKey(pair.Key)) continue;
                if (made++ >= 6) break;
                try { fallen[pair.Key] = Fell(pair.Value, settled || time - pair.Value.Time > 1.5f); }
                catch (Exception e) { fallen[pair.Key] = new Down { Ruin = pair.Value }; Plugin.Log.LogWarning("Ruin skipped: " + e.Message); }
            }
        }

        private Down Fell(Ruin ruin, bool settled)
        {
            var down = new Down { Ruin = ruin };
            GameObject rubble = null;
            Vector3 at = Convert.ToLocal(ruin.Position);
            Quaternion facing = ruin.Rotation.Unity();
            if (!ruin.Key.StartsWith("unit:") && (!buildings.TryGetValue(ruin.Key, out Component known) || known == null)) FindBuildings();
            if (buildings.TryGetValue(ruin.Key, out Component standing) && standing != null)
            {
                down.Building = standing.transform;
                at = standing.transform.position; facing = standing.transform.rotation;
                rubble = standing is Building b ? b.wreckage : standing is Scenery s ? s.destroyedPrefab : standing is MapBuilding h ? h.destroyedPrefab : null;
                var hide = new List<Renderer>();
                foreach (Renderer r in standing.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; hide.Add(r); }
                down.Hidden = hide.ToArray();
                if (standing is MapBuilding house)
                {
                    var wires = new List<GameObject>();
                    foreach (GameObject wire in house.dependentObjects) if (wire != null && wire.activeSelf) { wire.SetActive(false); wires.Add(wire); }
                    down.Wires = wires.ToArray();
                }
            }
            else if (Encyclopedia.Lookup.TryGetValue(ruin.Model ?? "", out UnitDefinition d) && d.unitPrefab != null)
                rubble = d.unitPrefab.TryGetComponent(out Building b) ? b.wreckage : d.unitPrefab.TryGetComponent(out Scenery s) ? s.destroyedPrefab : null;
            if (rubble == null) return down;
            rubble.TryGetComponent(out FragmentManager pieces);
            if (settled)
            {
                down.Thing = bank.Copy(rubble, stage.Ground);
                down.Thing.transform.SetPositionAndRotation(at, facing);
                if (pieces == null || pieces.mainDebris == null) return down;
                var twin = new ModelBank.Twin(bank, rubble, down.Thing.transform);
                foreach (var f in pieces.fragments) { Transform t = f.rb != null ? twin.Of(f.rb.transform) : null; if (t != null) t.gameObject.SetActive(false); }
                Transform core = pieces.mainCollapser != null ? twin.Of(pieces.mainCollapser) : null, heap = twin.Of(pieces.mainDebris);
                if (core != null && heap != null && core != heap && !heap.IsChildOf(core)) core.gameObject.SetActive(false);
                Transform cast = pieces.castPoint != null ? twin.Of(pieces.castPoint) : null;
                if (cast != null && heap != null && Physics.Linecast(cast.position, cast.position + Vector3.down * 1000, out RaycastHit hit, PhysicsLayers.StaticsMask))
                    heap.SetPositionAndRotation(hit.point + Vector3.up * pieces.mainDebrisVerticalOffset, Quaternion.LookRotation(down.Thing.transform.forward, hit.normal));
                return down;
            }
            down.Thing = Place(rubble, at, facing);
            if (down.Thing.TryGetComponent(out FragmentManager live)) down.Rubble = live.GetWreckageObjects();
            return down;
        }

        private static void Raise(Down down)
        {
            if (down.Hidden != null) foreach (Renderer r in down.Hidden) if (r != null) r.enabled = true;
            if (down.Wires != null) foreach (GameObject wire in down.Wires) if (wire != null) wire.SetActive(true);
            if (down.Rubble != null) foreach (GameObject piece in down.Rubble) if (piece != null) Object.Destroy(piece);
            if (down.Thing != null) Object.Destroy(down.Thing);
        }

        private void Decoys(float time, bool laying, bool steady)
        {
            const float longest = 40;
            List<Decoy> all = stage.Tape.Decoys;
            spent.Clear();
            foreach (var pair in decoys)
                if (!Settings.Flares.Value || time < all[pair.Key].Time || time > all[pair.Key].Time + pair.Value.Path.Life + pair.Value.Tail) spent.Add(pair.Key);
            foreach (int key in spent) { if (decoys[key].Thing != null) Object.Destroy(decoys[key].Thing); decoys.Remove(key); }
            if (!Settings.Flares.Value) return;
            for (int i = 0; i < all.Count && all[i].Time <= time; i++)
            {
                if (time - all[i].Time > longest) continue;
                if (!decoys.TryGetValue(i, out Falling f))
                {
                    if (decoys.Count >= 120) break;
                    f = Drop(all[i], i);
                    if (f == null || time > all[i].Time + f.Path.Life + f.Tail) { if (f != null) Object.Destroy(f.Thing); continue; }
                    decoys[i] = f;
                }
                float age = time - all[i].Time;
                if (f.Lent) { FlareMod.Show(f.Thing, age, steady); continue; }
                bool alight = age < f.Path.Life;
                f.Thing.transform.position = Convert.ToLocal(f.Path.At(age));
                if (f.Light != null) f.Light.enabled = alight;
                foreach (ParticleSystem p in f.All)
                    if (p != f.Smoke) { if (alight && !p.isPlaying) p.Play(false); else if (!alight && p.isPlaying) p.Stop(false, ParticleSystemStopBehavior.StopEmitting); }
                if (f.Smoke == null || !laying) continue;
                float life = f.Smoke.main.startLifetime.constantMax, stop = Mathf.Min(age, f.Path.Life);
                for (int guard = 0; guard < 200 && f.Next < stop; guard++)
                {
                    float speed = f.Path.Speed(f.Next), left = life - (age - f.Next);
                    if (left > 0.1f)
                        f.Smoke.Emit(new ParticleSystem.EmitParams { position = f.Path.At(f.Next).Unity(), velocity = UnityEngine.Random.insideUnitSphere * speed * 0.03f, startLifetime = left }, 1);
                    f.Next += 1 / Mathf.Max(1, Mathf.Min(f.Rate, speed / f.Slow * f.Rate));
                }
            }
        }

        private Falling Drop(Decoy decoy, int number)
        {
            GameObject prefab = Known(prefabs, decoy.Name);
            if (prefab == null) return null;
            float burn, drag, rate = 0, slow = 20;
            ParticleSystem smoke = null; Light light = null;
            if (prefab.TryGetComponent(out IRFlare flare)) { burn = flare.burnTime; drag = flare.drag; rate = flare.emitFrequency; slow = flare.minSpeed; smoke = flare.smokeParticles; light = flare.flareLight; }
            else if (prefab.TryGetComponent(out SpecialFlare special)) { burn = special.burnTime; drag = special.drag; rate = special.emitFrequency; slow = special.minSpeed; smoke = special.smokeParticles; light = special.flareLight; }
            else if (prefab.TryGetComponent(out RadarChaff chaff)) { burn = chaff.chaffTime; drag = chaff.drag; }
            else return null;
            Sky sky = stage.Tape.SkyAt(decoy.Time);
            Vector3 wind = Quaternion.Euler(0, sky.WindHeading, 0) * Vector3.forward * sky.WindSpeed;
            var path = new Fall(decoy.Position, decoy.Velocity, drag, wind.Plain(), Mathf.Min(burn, 30), (a, b) =>
                    a.Y < 0 ? a : Physics.Linecast(Convert.ToLocal(a), Convert.ToLocal(b), out RaycastHit hit, PhysicsLayers.StaticsMask) ? Convert.ToWorld(hit.point + hit.normal * 0.1f) : (Vec?)null);
            GameObject lent = FlareMod.Make(prefab, stage.Ground, age => path.At(age).Unity(), path.Life, number);
            if (lent != null) return new Falling { Path = path, Thing = lent, Lent = true, Tail = 9 };
            var made = new Falling { Path = path, Rate = rate, Slow = Mathf.Max(1, slow), Thing = bank.Copy(prefab, stage.Ground) };
            made.Thing.transform.position = Convert.ToLocal(decoy.Position);
            made.Thing.SetActive(true);
            var twin = new ModelBank.Twin(bank, prefab, made.Thing.transform);
            made.Smoke = twin.Of(smoke); made.Light = twin.Of(light);
            made.All = made.Thing.GetComponentsInChildren<ParticleSystem>(true);
            if (made.Smoke != null)
            {
                ParticleSystem.MainModule main = made.Smoke.main;
                main.simulationSpace = ParticleSystemSimulationSpace.Custom; main.customSimulationSpace = Datum.origin; main.loop = true;
                ParticleSystem.EmissionModule emission = made.Smoke.emission;
                emission.enabled = false;
            }
            return made;
        }

        internal void Clear(bool everything)
        {
            foreach (Flame f in flames.Values) if (f.Thing != null) Object.Destroy(f.Thing);
            flames.Clear();
            foreach (Falling f in decoys.Values) if (f.Thing != null) Object.Destroy(f.Thing);
            decoys.Clear();
            foreach (GameObject p in passing) if (p != null) Object.Destroy(p);
            passing.Clear();
            if (!everything) return;
            foreach (Down d in fallen.Values) Raise(d);
            fallen.Clear();
        }
    }
}
