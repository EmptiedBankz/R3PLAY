using System;
using System.Collections.Generic;
using System.Text;
using R3.Core;
using UnityEngine;

namespace R3.Game
{
    internal sealed partial class Recorder
    {
        private sealed class Details
        {
            internal UnitPart[] Parts = new UnitPart[0];
            internal int[][] PartNodes;
            internal DamageEffect[][] Bangs;
            internal float[] Health;
            internal bool[] Shattered;
            internal Gun[] Guns = new Gun[0];
            internal int[] GunNodes;
            internal float[] GunFrom, GunLast;
            internal UnitCargo[] Bays = new UnitCargo[0];
            internal readonly HashSet<Transform> Hung = new HashSet<Transform>();
            internal JetNozzle[] Nozzles = new JetNozzle[0];
            internal INozzleGauge Swivel;
            internal Parachute[] Chutes;
            internal int FirstChute;
            internal readonly Dictionary<int, float> Last = new Dictionary<int, float>();
            internal float NextSlow, Met;
            internal string Words;
            internal bool Down;
        }

        private sealed class Burning { internal int Id; internal DamageParticles Source; internal Transform Origin; internal bool Loose; }
        private sealed class Fixture { internal Unit Unit; internal bool Down; }

        private readonly List<Burning> burning = new List<Burning>();
        private readonly List<Fixture> fixtures = new List<Fixture>();
        private int nextFire, puffs;
        private float nextFires, nextFixtures, puffSecond, nextWatch;
        private int watching;

        private void BeginDetails()
        {
            watching = -1; nextWatch = 0;
            nextFire = puffs = 0; nextFires = nextFixtures = puffSecond = 0;
            foreach (MapBuildingSet set in UnityEngine.Object.FindObjectsByType<MapBuildingSet>(FindObjectsSortMode.None))
                for (int i = 0; i < set.buildingStates.Count; i++)
                    if (!set.buildingStates[i]) tape.Ruin(new Ruin { Time = 0, Key = HouseKey(set, i), Rotation = Rot.Identity });
        }

        private void EndDetails() { burning.Clear(); fixtures.Clear(); }

        internal static string HouseKey(MapBuildingSet set, int index)
        {
            Vec at = Convert.ToWorld(set.transform.position);
            return $"house:{set.name}:{Mathf.RoundToInt(at.X)}:{Mathf.RoundToInt(at.Z)}:{index}";
        }

        private void MeetFixture(Unit unit, float time)
        {
            if (string.IsNullOrEmpty(unit.MapUniqueName)) return;
            fixtures.Add(new Fixture { Unit = unit, Down = unit.disabled });
            if (unit.disabled) Fell("map:" + unit.MapUniqueName, unit, time, false);
        }

        private void Fell(string key, Unit unit, float time, bool standing) => tape.Ruin(new Ruin { Time = time, Key = key, Standing = standing,
            Model = unit.definition != null ? unit.definition.jsonKey : "", Position = Convert.ToWorld(unit.transform.position), Rotation = unit.transform.rotation.Plain() });

        private Details Examine(Watched w, float time)
        {
            var d = new Details { Met = time, NextSlow = time + w.Id % 8 / 8f, Down = w.Unit.disabled };
            if (w.Kind == ActorKind.Missile) return d;
            var number = new Dictionary<Transform, int>();
            for (int i = 0; i < w.Pieces.Length; i++) if (w.Pieces[i] != null && !number.ContainsKey(w.Pieces[i])) number.Add(w.Pieces[i], i);
            d.Parts = w.Unit.partLookup.ToArray();
            d.PartNodes = new int[d.Parts.Length][]; d.Bangs = new DamageEffect[d.Parts.Length][]; d.Health = new float[d.Parts.Length]; d.Shattered = new bool[d.Parts.Length];
            for (int i = 0; i < d.Parts.Length; i++)
            {
                d.Health[i] = 100;
                var nodes = new List<int>();
                UnitPart part = d.Parts[i];
                if (part != null && part.damageMaterial?.renderers != null)
                    foreach (Renderer r in part.damageMaterial.renderers) if (r != null && number.TryGetValue(r.transform, out int node)) nodes.Add(node);
                d.PartNodes[i] = nodes.ToArray();
                d.Bangs[i] = part != null && part.damageEffects != null ? part.damageEffects.ToArray() : new DamageEffect[0];
                if (part != null) d.Shattered[i] = part.fragmented;
            }
            var guns = new List<Gun>(); var gunNodes = new List<int>();
            foreach (Gun gun in w.Unit.GetComponentsInChildren<Gun>(true))
                if (number.TryGetValue(gun.transform, out int node)) { guns.Add(gun); gunNodes.Add(node); }
            d.Guns = guns.ToArray(); d.GunNodes = gunNodes.ToArray();
            d.GunFrom = new float[guns.Count]; d.GunLast = new float[guns.Count];
            for (int i = 0; i < guns.Count; i++) { d.GunFrom[i] = -1; d.GunLast[i] = guns[i].lastFired; }
            if (w.Unit is Aircraft aircraft)
            {
                d.Bays = aircraft.GetComponentsInChildren<UnitCargo>(true);
                d.Nozzles = aircraft.GetComponentsInChildren<JetNozzle>(true);
                d.Swivel = aircraft.GetComponentInChildren<INozzleGauge>(true);
                foreach (MountedUnit cargo in aircraft.GetComponentsInChildren<MountedUnit>(true))
                    if (cargo.definition != null) Attach(w, d, cargo.transform, ExtraKind.Cargo, cargo.definition.jsonKey, 1);
            }
            return d;
        }

        private int Attach(Watched w, Details d, Transform thing, ExtraKind kind, string model, int index)
        {
            if (!d.Hung.Add(thing)) return -1;
            int at = w.Pieces.Length, size = at + 1;
            Array.Resize(ref w.Pieces, size); Array.Resize(ref w.Parents, size); Array.Resize(ref w.Renderers, size);
            Array.Resize(ref w.Smoke, size); Array.Resize(ref w.Lights, size); Array.Resize(ref w.Thinners, size);
            w.Pieces[at] = thing; w.Parents[at] = w.Root; w.Thinners[at] = new Thinner(0.01f, 0.3f, 30f);
            tape.Extra(w.Id, new Extra { Node = at, Index = index, Kind = kind, Model = model });
            return at;
        }

        private void Level(Watched w, Details d, int channel, float time, float value, float step)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return;
            if (d.Last.TryGetValue(channel, out float last) && Mathf.Abs(last - value) < step) return;
            d.Last[channel] = value;
            tape.Level(w.Id, channel, time, value);
        }

        private void SampleDetails(Watched w, float time)
        {
            Details d = w.More;
            if (d == null) return;
            Damage(w, d, time);
            for (int i = 0; i < d.Guns.Length; i++)
            {
                Gun gun = d.Guns[i];
                if (gun == null) continue;
                float quiet = Mathf.Max(0.12f, gun.fireInterval * 1.5f) + w.NodeStep;
                if (gun.lastFired > d.GunLast[i])
                {
                    d.GunLast[i] = gun.lastFired;
                    if (d.GunFrom[i] < 0) d.GunFrom[i] = Mathf.Clamp(time - (Time.timeSinceLevelLoad - gun.lastFired), 0, time);
                }
                else if (d.GunFrom[i] >= 0 && Time.timeSinceLevelLoad - d.GunLast[i] > quiet) EndBurst(w, d, i, time);
            }
            if (w.Unit is Aircraft aircraft) Engines(w, d, aircraft, time);
            else if (w.Kind == ActorKind.Building && w.Unit.disabled != d.Down)
            {
                d.Down = w.Unit.disabled;
                Fell("unit:" + w.Id, w.Unit, time, !d.Down);
                if (d.Down) { w.Step = 0.1f; w.NodeStep = 0.25f; } else { w.Step = StillStep; w.NodeStep = 2f; }
            }
            Chutes(w, d, time);
        }

        private void EndBurst(Watched w, Details d, int i, float time)
        {
            float end = Mathf.Clamp(time - (Time.timeSinceLevelLoad - d.GunLast[i]), d.GunFrom[i], time);
            tape.Burst(w.Id, new Burst { Node = d.GunNodes[i], Start = d.GunFrom[i], End = end });
            d.GunFrom[i] = -1;
        }

        private void Damage(Watched w, Details d, float time)
        {
            for (int i = 0; i < d.Parts.Length; i++)
            {
                UnitPart part = d.Parts[i];
                if (part == null) continue;
                float health = part.hitPoints;
                if (health != d.Health[i])
                {
                    foreach (DamageEffect e in d.Bangs[i])
                        if (e != null && e.prefab != null && health < e.threshold && d.Health[i] >= e.threshold) Effect(e.prefab, part.transform, time);
                    d.Health[i] = health;
                    foreach (int node in d.PartNodes[i]) tape.Level(w.Id, Channel.Wear + node, time, health);
                }
                if (part.fragmented && !d.Shattered[i])
                {
                    d.Shattered[i] = true;
                    if (part.disintegrationEffects != null) foreach (GameObject e in part.disintegrationEffects) if (e != null) Effect(e, part.transform, time);
                }
            }
        }

        private void Effect(GameObject prefab, Transform at, float time)
        {
            if (prefab.TryGetComponent(out DamageParticles _)) return;
            tape.Pop(new Pop { Time = time, Kind = PopKind.Effect, Name = prefab.name, Position = Convert.ToWorld(at.position), Rotation = at.rotation.Plain() });
        }

        private void Engines(Watched w, Details d, Aircraft aircraft, float time)
        {
            List<IEngine> engines = aircraft.engineStates.Count > 0 ? aircraft.engineStates : aircraft.engines;
            float rpm = 0, output = 0, thrust = 0, most = 0, burner = 0;
            int count = 0;
            foreach (IEngine engine in engines)
            {
                if (engine == null || engine is UnityEngine.Object dead && dead == null) continue;
                count++;
                rpm += engine.GetRPMRatio();
                float push = engine.GetThrust();
                thrust += push; most += engine.GetMaxThrust();
                output += engine is IPowerSource power ? power.GetPower() : push;
            }
            foreach (JetNozzle nozzle in d.Nozzles)
                if (nozzle != null && nozzle.afterburners != null) foreach (var flame in nozzle.afterburners) burner = Mathf.Max(burner, flame.afterburnerAmount);
            ControlInputs inputs = aircraft.GetInputs();
            Level(w, d, Channel.Rpm, time, count > 0 ? rpm / count : 0, 0.01f);
            Level(w, d, Channel.Thrust, time, most > 1 ? Mathf.Clamp01(thrust / most) : inputs.throttle, 0.02f);
            Level(w, d, Channel.Burner, time, burner, 0.03f);
            Level(w, d, Channel.Throttle, time, inputs.throttle, 0.01f);
            if (time < d.NextSlow) return;
            d.NextSlow = time + (w.Own ? 0.5f : 2f);
            float best = count > 0 ? output / count : 0;
            Level(w, d, Channel.Output, time, best, Mathf.Max(100, best * 0.01f));
            Level(w, d, Channel.Fuel, time, aircraft.GetFuelLevel(), 0.005f);
            Level(w, d, Channel.Mass, time, aircraft.GetMass(), 20);
            IRSource heat = aircraft.GetIRSource();
            if (heat != null) Level(w, d, Channel.Heat, time, heat.intensity, 0.1f);
            LaserDesignator laser = aircraft.GetLaserDesignator();
            Level(w, d, Channel.Switches, time, (aircraft.radar != null ? 1 : 0) + (aircraft.radar != null && aircraft.radar.activated ? 2 : 0) + (aircraft.flightAssist ? 4 : 0)
                + (laser != null ? 8 : 0) + (laser != null && laser.IsLasingTargetList() ? 16 : 0), 0.5f);
            if (d.Swivel != null) Level(w, d, Channel.Nozzle, time, d.Swivel.GetNozzleAngle(), 1);
            foreach (UnitCargo bay in d.Bays)
                if (bay != null && bay.carriedUnits != null)
                    foreach (CarriedUnit cargo in bay.carriedUnits)
                        if (cargo != null && cargo.GetDefinition() != null) Attach(w, d, cargo.transform, ExtraKind.Cargo, cargo.GetDefinition().jsonKey, 0);
            string words = Describe(aircraft, w.Own);
            if (words != d.Words) { d.Words = words; tape.Words(w.Id, time, words); }
        }

        private static readonly StringBuilder text = new StringBuilder();

        private static string Describe(Aircraft aircraft, bool own)
        {
            text.Length = 0;
            WeaponStation station = aircraft.weaponManager != null ? aircraft.weaponManager.currentWeaponStation : null;
            if (station != null && station.WeaponInfo != null)
                text.Append(string.IsNullOrEmpty(station.WeaponInfo.shortName) ? station.WeaponInfo.name : station.WeaponInfo.shortName).Append('\n').Append(station.GetAmmoReadout());
            else text.Append("NIL\nNIL");
            text.Append('\n');
            if (aircraft.countermeasureManager != null && aircraft.countermeasureManager.TryGetFlareEjector(out var flares)) text.Append(flares.GetAmmo());
            text.Append('\n');
            HUDOptions options = own ? SceneSingleton<HUDOptions>.i : null;
            text.Append(options != null ? options.currentMode.ToString() : "NAV").Append('\n');
            float mass = Mathf.Max(1, aircraft.GetMass());
            if (aircraft.GetMaxPower(out float power)) text.Append(UnitConverter.PowerToWeightReading(power * 0.001f / mass));
            else if (aircraft.GetMaxThrust(out float thrust)) text.Append((thrust / (mass * 9.81f)).ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
            text.Append('\n');
            if (aircraft.weaponManager != null && aircraft.weaponManager.HardpointsIndexes != null)
                foreach (var pylon in aircraft.weaponManager.HardpointsIndexes)
                {
                    int rounds = 0;
                    foreach (Weapon weapon in pylon.Value) if (weapon != null) rounds += weapon.ammo;
                    text.Append(pylon.Key).Append(rounds > 0 ? "+" : "-");
                }
            return text.ToString();
        }

        private void Chutes(Watched w, Details d, float time)
        {
            if (d.Chutes == null)
            {
                if (time - d.Met > 6 || !(w.Unit is GroundVehicle || w.Unit is Container)) return;
                CargoDeploymentSystem system = w.Unit.GetComponentInChildren<CargoDeploymentSystem>();
                if (system == null || !system.enabled) return;
                d.Chutes = system.listParachutes.ToArray();
                d.FirstChute = w.Pieces.Length;
                for (int i = 0; i < d.Chutes.Length; i++)
                {
                    if (d.Chutes[i] == null || d.Chutes[i].canopy == null) { d.Chutes = new Parachute[0]; break; }
                    Attach(w, d, d.Chutes[i].canopy.transform, ExtraKind.Canopy, w.Unit.definition.jsonKey, i);
                }
                w.Step = w.NodeStep = 0.1f;
            }
            for (int i = 0; i < d.Chutes.Length; i++)
                if (d.Chutes[i] != null) Level(w, d, Channel.Open + d.FirstChute + i, time, d.Chutes[i].openAmount, 0.02f);
        }

        private void SettleDetails(Watched w)
        {
            if (w.More == null) return;
            for (int i = 0; i < w.More.Guns.Length; i++) if (w.More.GunFrom[i] >= 0) EndBurst(w, w.More, i, Elapsed);
        }

        private void TickDetails(float time)
        {
            if (time >= nextWatch)
            {
                nextWatch = time + 0.25f;
                CameraStateManager cam = SceneSingleton<CameraStateManager>.i;
                Unit star = cam != null ? cam.followingUnit : null;
                if (star != null && watched.TryGetValue(star, out Watched w) && w.Id != watching && w.Kind != ActorKind.Missile && w.Kind != ActorKind.Building && w.Kind != ActorKind.Other)
                {
                    watching = w.Id;
                    tape.Watch(new Watch { Time = time, Actor = w.Id });
                }
            }
            if (time >= nextFires)
            {
                nextFires = time + 0.2f;
                for (int i = burning.Count - 1; i >= 0; i--)
                {
                    Burning b = burning[i];
                    if (b.Source == null) { tape.FireEnd(b.Id, time); burning.RemoveAt(i); continue; }
                    if (b.Loose || !b.Source.detached || b.Source.transform.parent == b.Origin) continue;
                    b.Loose = true;
                    tape.FireLoose(b.Id, time, Convert.ToWorld(b.Source.transform.position));
                }
            }
            if (time < nextFixtures) return;
            nextFixtures = time + 0.25f;
            foreach (Fixture f in fixtures)
            {
                bool down = f.Unit == null || f.Unit.disabled;
                if (down == f.Down || f.Unit == null) continue;
                f.Down = down;
                Fell("map:" + f.Unit.MapUniqueName, f.Unit, time, !down);
            }
        }

        internal void Ignited(DamageParticles source)
        {
            if (!Running || burning.Count > 2000) return;
            Transform t = source.transform, made = t;
            while (made != null && !made.name.EndsWith("(Clone)")) made = made.parent;
            var fire = new Fire { Id = nextFire++, Time = Elapsed, Name = (made != null ? made.name.Substring(0, made.name.Length - 7) : "") + "|" + Plain(t.name) };
            UnitPart part = t.GetComponentInParent<UnitPart>();
            Unit unit = part != null ? part.parentUnit : t.GetComponentInParent<Unit>();
            Transform holder = null;
            if (unit != null && watched.TryGetValue(unit, out Watched w) && w.Root != null)
            {
                fire.Actor = w.Id;
                holder = w.Root;
                for (Transform up = t.parent; up != null; up = up.parent)
                {
                    int node = Array.IndexOf(w.Pieces, up);
                    if (node < 0) continue;
                    fire.Node = node; holder = up;
                    break;
                }
            }
            fire.Position = holder != null ? holder.InverseTransformPoint(t.position).Plain() : Convert.ToWorld(t.position);
            fire.Rotation = (holder != null ? Quaternion.Inverse(holder.rotation) * t.rotation : t.rotation).Plain();
            tape.Fire(fire);
            burning.Add(new Burning { Id = fire.Id, Source = source, Origin = t.parent, Loose = holder == null });
        }

        private static string Plain(string name) => name.EndsWith("(Clone)") ? name.Substring(0, name.Length - 7) : name;

        internal void Wrecked(GroundVehicle vehicle)
        {
            if (!Running || vehicle.wreckage == null || vehicle.definition == null) return;
            tape.Pop(new Pop { Time = Elapsed, Kind = PopKind.Wreck, Name = vehicle.definition.jsonKey, Position = Convert.ToWorld(vehicle.transform.position), Rotation = vehicle.transform.rotation.Plain() });
        }

        internal void HouseFell(MapBuilding house)
        {
            if (!Running || house.buildingSet == null) return;
            tape.Ruin(new Ruin { Time = Elapsed, Key = HouseKey(house.buildingSet, house.index), Position = Convert.ToWorld(house.transform.position), Rotation = house.transform.rotation.Plain() });
        }

        internal void Dropped(string name, Vector3 from, Vector3 velocity)
        {
            if (Running) tape.Decoy(new Decoy { Time = Elapsed, Name = Plain(name), Position = Convert.ToWorld(from), Velocity = velocity.Plain() });
        }

        internal void Puffed(string name, Vector3 at, Quaternion facing)
        {
            if (!Running) return;
            float time = Elapsed;
            if (time - puffSecond >= 1) { puffSecond = time; puffs = 0; }
            if (puffs++ >= 40) return;
            tape.Pop(new Pop { Time = time, Kind = PopKind.Puff, Name = Plain(name), Position = Convert.ToWorld(at), Rotation = facing.Plain() });
        }
    }
}
