using System.Collections.Generic;
using R3.Core;
using UnityEngine;

namespace R3.Game
{
    internal enum LightMode { Recorded, On, Off }

    internal sealed class PuppetDress
    {
        private static readonly int HitPoints = Shader.PropertyToID("_HitPoints"), Brightness = Shader.PropertyToID("_Brightness"),
            Temperature = Shader.PropertyToID("_Temperature"), Emission = Shader.PropertyToID("_EmissionColor");

        private sealed class Wear { internal int Node; internal Levels Levels; internal float Shown = 100; internal Material[] Skins; }
        private sealed class Flame { internal Renderer Fire, Glow; internal float Bright, Heat, GlowBright; internal Material FireSkin, GlowSkin; }
        private sealed class Bulb { internal Renderer Glass; internal GameObject[] Things; internal Material Lit, Plain; internal bool On; }
        private sealed class Rope { internal LineRenderer Line; internal Transform From, To; }
        private sealed class Chute { internal Transform Canopy, Lines; internal Parachute Source; internal int Node; }

        private readonly Puppet puppet;
        private readonly List<Wear> wear = new List<Wear>();
        private readonly List<Flame> flames = new List<Flame>();
        private readonly List<Bulb> bulbs = new List<Bulb>();
        private readonly List<Rope> ropes = new List<Rope>();
        private readonly List<Chute> chutes = new List<Chute>();
        private LightMode mode = LightMode.Recorded;
        private bool marks = true;

        internal PuppetDress(Puppet puppet)
        {
            this.puppet = puppet;
            foreach (var pair in puppet.Actor.Levels)
                if (pair.Key >= Channel.Wear && pair.Key < Channel.Open && puppet.Skin(pair.Key - Channel.Wear) != null)
                    wear.Add(new Wear { Node = pair.Key - Channel.Wear, Levels = pair.Value });
            foreach (ModelBank.Twin twin in puppet.Twins)
            {
                foreach (SlingloadHook hook in twin.Prefab.GetComponentsInChildren<SlingloadHook>(true))
                {
                    var rope = new Rope { Line = twin.Of(hook.lineRenderer), From = twin.Of(hook.winch), To = twin.Of(hook.hook) };
                    if (rope.Line == null || rope.From == null || rope.To == null) continue;
                    rope.Line.useWorldSpace = true;
                    ropes.Add(rope);
                }
                if (puppet.Actor.Kind != ActorKind.Aircraft) continue;
                foreach (JetNozzle nozzle in twin.Prefab.GetComponentsInChildren<JetNozzle>(true))
                    if (nozzle.afterburners != null) foreach (var a in nozzle.afterburners)
                        flames.Add(new Flame { Fire = twin.Of(a.flameRenderer), Glow = twin.Of(a.nozzleGlowRenderer), Bright = a.flameBrightness, Heat = a.temperature, GlowBright = a.nozzleGlowBrightness });
                foreach (NavLights set in twin.Prefab.GetComponentsInChildren<NavLights>(true))
                    if (set.navLights != null) foreach (var light in set.navLights)
                    {
                        var things = new List<GameObject>();
                        if (light.objects != null) foreach (GameObject o in light.objects) { Transform t = o != null ? twin.Of(o.transform) : null; if (t != null) things.Add(t.gameObject); }
                        var bulb = new Bulb { Glass = twin.Of(light.renderer), Things = things.ToArray(), Lit = light.litMaterial };
                        if (bulb.Glass != null) bulb.Plain = bulb.Glass.sharedMaterial;
                        bulbs.Add(bulb);
                    }
            }
            foreach (Extra extra in puppet.Actor.Extras)
            {
                Transform canopy = puppet.Piece(extra.Node);
                Parachute source = extra.Kind == ExtraKind.Canopy ? Pack(extra) : null;
                if (canopy != null && source != null) chutes.Add(new Chute { Canopy = canopy, Lines = canopy.Find("R3 lines"), Source = source, Node = extra.Node });
            }
            foreach (Chute c in chutes) if (c.Lines != null) c.Lines.SetParent(puppet.Root, false);
        }

        internal void Tick(float time)
        {
            Actor actor = puppet.Actor;
            if (marks != Settings.Marks.Value) marks = Settings.Marks.Value;
            foreach (Wear w in wear)
            {
                float health = marks ? w.Levels.At(time, 100) : 100;
                if (health == w.Shown) continue;
                w.Shown = health;
                if (w.Skins == null)
                {
                    w.Skins = puppet.Skin(w.Node).materials;
                    foreach (Material m in w.Skins) puppet.Own(m);
                }
                foreach (Material m in w.Skins) if (m != null) m.SetFloat(HitPoints, health);
            }
            if (flames.Count > 0 && actor.Levels.ContainsKey(Channel.Burner))
            {
                float burn = actor.Level(Channel.Burner, time, 0);
                foreach (Flame f in flames)
                {
                    if (f.Fire != null && f.Fire.enabled)
                    {
                        if (f.FireSkin == null) puppet.Own(f.FireSkin = f.Fire.material);
                        f.FireSkin.SetFloat(Brightness, f.Bright * burn); f.FireSkin.SetFloat(Temperature, f.Heat * burn);
                        f.Fire.transform.localScale = new Vector3(1, 1, 1 + Mathf.PerlinNoise1D(time * 15) * 0.05f);
                    }
                    if (f.Glow == null) continue;
                    if (f.GlowSkin == null) puppet.Own(f.GlowSkin = f.Glow.material);
                    f.GlowSkin.SetColor(Emission, Color.white * (burn * f.GlowBright));
                }
            }
            Bulbs();
            foreach (Rope r in ropes)
                if (r.Line.enabled)
                    for (int i = 0; i < r.Line.positionCount; i++)
                        r.Line.SetPosition(i, Vector3.Lerp(r.From.position, r.To.position, r.Line.positionCount < 2 ? 0 : i / (r.Line.positionCount - 1f)));
            foreach (Chute c in chutes)
            {
                bool open = c.Canopy.gameObject.activeSelf;
                if (c.Lines != null && c.Lines.gameObject.activeSelf != open) c.Lines.gameObject.SetActive(open);
                if (!open) continue;
                float spread = actor.Level(Channel.Open + c.Node, time, 0), wide = c.Source.maxRadius * c.Source.chuteScaleHorizontal.Evaluate(spread);
                c.Canopy.localScale = new Vector3(wide, wide, c.Source.maxRadius * c.Source.chuteScaleVertical.Evaluate(spread));
                Vector3 up = c.Canopy.position - puppet.Root.position;
                if (c.Lines == null || up.sqrMagnitude < 0.01f) continue;
                c.Lines.SetPositionAndRotation(puppet.Root.position, Quaternion.LookRotation(up, puppet.Root.forward));
                c.Lines.localScale = new Vector3(wide, wide, up.magnitude);
            }
        }

        private void Bulbs()
        {
            if (bulbs.Count == 0) return;
            LightMode wanted = (LightMode)Settings.PlaneLights.Value;
            if (wanted != mode) { mode = wanted; puppet.Refresh(); }
            foreach (Bulb b in bulbs)
            {
                bool on = mode == LightMode.On;
                foreach (GameObject thing in b.Things)
                {
                    if (mode == LightMode.Recorded) on |= thing.activeSelf;
                    else if (thing.activeSelf != on) thing.SetActive(on);
                }
                if (on == b.On || b.Glass == null || b.Lit == null) continue;
                b.On = on;
                b.Glass.sharedMaterial = on ? b.Lit : b.Plain;
            }
        }

        private static Parachute Pack(Extra extra)
        {
            if (!Encyclopedia.Lookup.TryGetValue(extra.Model, out UnitDefinition d) || d.unitPrefab == null) return null;
            GameObject system = d.unitPrefab.TryGetComponent(out GroundVehicle vehicle) ? vehicle.parachuteSystem
                : d.unitPrefab.TryGetComponent(out Container box) ? box.parachuteSystem : null;
            if (system == null || !system.TryGetComponent(out CargoDeploymentSystem set) || extra.Index >= set.listParachutes.Count) return null;
            return set.listParachutes[extra.Index];
        }

        internal static Transform Make(Extra extra, ModelBank bank, Transform root)
        {
            if (extra.Kind == ExtraKind.Canopy)
            {
                Parachute pack = Pack(extra);
                if (pack == null || pack.canopy == null) return null;
                Transform canopy = bank.Copy(pack.canopy, root).transform;
                if (pack.lines != null)
                {
                    Transform lines = bank.Copy(pack.lines, canopy).transform;
                    lines.name = "R3 lines";
                }
                return canopy;
            }
            if (!Encyclopedia.Lookup.TryGetValue(extra.Model, out UnitDefinition definition) || definition.unitPrefab == null) return null;
            Transform cargo = new GameObject("R3 cargo").transform;
            cargo.SetParent(root, false);
            Vector3 lift = extra.Index == 1 ? Vector3.up * definition.spawnOffset.y : Vector3.zero;
            foreach (MeshFilter mesh in definition.unitPrefab.GetComponentsInChildren<MeshFilter>())
            {
                if (!mesh.TryGetComponent(out MeshRenderer skin) || !skin.enabled || skin.sharedMaterial == GameAssets.i.LoDMat || mesh.gameObject.layer == PhysicsLayers.GrassBlockerProxy) continue;
                var part = new GameObject(mesh.name);
                part.transform.SetParent(cargo, false);
                part.transform.SetLocalPositionAndRotation(mesh.transform.position + lift, mesh.transform.rotation);
                part.transform.localScale = mesh.transform.lossyScale;
                part.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                part.AddComponent<MeshRenderer>().sharedMaterials = skin.sharedMaterials;
            }
            return cargo;
        }
    }
}
