using System;
using System.Collections.Generic;
using System.IO;
using R3.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace R3.Game
{
    internal sealed class Lamps
    {
        private readonly Stage stage;
        private readonly List<Light> lights = new List<Light>();
        private Light cabin;
        internal readonly LampSet Set = new LampSet();

        internal Lamps(Stage stage)
        {
            this.stage = stage;
            try { string file = Library.LampFile(stage.File); if (File.Exists(file)) Set = LampSet.Load(File.ReadAllText(file)); }
            catch (Exception e) { Plugin.Log.LogWarning("Lights not loaded: " + e.Message); }
        }

        internal void Save()
        {
            try
            {
                string file = Library.LampFile(stage.File);
                if (Set.Lamps.Count > 0) File.WriteAllText(file, Set.Save()); else if (File.Exists(file)) File.Delete(file);
            }
            catch (Exception e) { Plugin.Log.LogWarning("Lights not saved: " + e.Message); }
        }

        internal string AddHere()
        {
            if (Set.Lamps.Count >= LampSet.Most) return $"There can be {LampSet.Most} lights. Remove one first.";
            Transform eye = SceneSingleton<CameraStateManager>.i.transform;
            Puppet star = stage.Find(stage.Crew.TargetId);
            var lamp = new Lamp();
            if (star != null && star.Visible)
            {
                lamp.Actor = star.Actor.Id;
                lamp.Position = star.Root.InverseTransformPoint(eye.position).Plain();
                lamp.Rotation = (Quaternion.Inverse(star.Root.rotation) * eye.rotation).Plain();
                lamp.Reach = Mathf.Clamp((star.Root.position - eye.position).magnitude, 1, 3000);
            }
            else { lamp.Position = Convert.ToWorld(eye.position); lamp.Rotation = eye.rotation.Plain(); }
            Set.Lamps.Add(lamp);
            Save();
            return "Light added.";
        }

        internal string AddThree()
        {
            Puppet star = stage.Find(stage.Crew.TargetId);
            if (star == null || !star.Visible) return "Follow a unit that is on the field first.";
            if (Set.Lamps.Count + 3 > LampSet.Most) return $"There can be {LampSet.Most} lights. Remove some first.";
            void Add(float yaw, float pitch, float strength, float warmth)
            {
                Quaternion aim = Quaternion.Euler(pitch, yaw, 0);
                float away = star.Radius * 1.6f;
                Set.Lamps.Add(new Lamp { Actor = star.Actor.Id, Position = (aim * Vector3.back * away).Plain(), Rotation = aim.Plain(), Reach = away, Strength = strength, Warmth = warmth, Width = 60 });
            }
            Add(215, 30, 2, 0.6f); Add(130, 12, 0.7f, 0.35f); Add(20, 25, 1.6f, 0.4f);
            Save();
            return "Three lights placed.";
        }

        internal void Tick(float time)
        {
            while (lights.Count < Set.Lamps.Count) lights.Add(Make(LightType.Spot));
            while (lights.Count > Set.Lamps.Count) { if (lights[lights.Count - 1] != null) Object.Destroy(lights[lights.Count - 1].gameObject); lights.RemoveAt(lights.Count - 1); }
            for (int i = 0; i < lights.Count; i++)
            {
                Lamp lamp = Set.Lamps[i]; Light light = lights[i];
                Puppet holder = lamp.Actor >= 0 ? Holder(lamp.Actor, time) : null;
                bool on = lamp.On && Settings.Lamps.Value && (lamp.Actor < 0 || holder != null);
                if (light.enabled != on) light.enabled = on;
                if (!on) continue;
                Quaternion turn = lamp.Rotation.Unity();
                if (holder != null) light.transform.SetPositionAndRotation(holder.Root.TransformPoint(lamp.Position.Unity()), holder.Root.rotation * turn);
                else light.transform.SetPositionAndRotation(Convert.ToLocal(lamp.Position), turn);
                light.intensity = lamp.Strength * lamp.Reach * lamp.Reach;
                light.range = lamp.Reach * 4; light.spotAngle = lamp.Width; light.innerSpotAngle = lamp.Width * 0.6f;
                light.color = Colour(lamp.Warmth);
            }
            Puppet seat = null;
            if (Settings.CockpitLamp.Value > 0.01f) foreach (Puppet p in stage.Puppets.Values) if (p.Inside && p.Visible) { seat = p; break; }
            if (seat == null) { if (cabin != null) cabin.enabled = false; return; }
            if (cabin == null) { cabin = Make(LightType.Point); cabin.range = 3; }
            cabin.enabled = true;
            Transform eyes = seat.Parts.Eyes != null ? seat.Parts.Eyes : seat.Root;
            cabin.transform.position = eyes.position + eyes.up * 0.25f;
            cabin.intensity = Settings.CockpitLamp.Value * 0.5f; cabin.color = Colour(0.6f);
        }

        private Puppet Holder(int id, float time)
        {
            Puppet p = stage.Find(id);
            if (p != null && p.Visible) return p;
            if (!stage.Tape.Actors.TryGetValue(id, out Actor old) || old.Kind != ActorKind.Aircraft) return null;
            foreach (Puppet other in stage.Puppets.Values) if (other.Visible && other.Actor.Name == old.Name && other.Actor.Model == old.Model) return other;
            return null;
        }

        private static Color Colour(float warmth) => warmth < 0.5f ? Color.Lerp(new Color(0.55f, 0.75f, 1), Color.white, warmth * 2) : Color.Lerp(Color.white, new Color(1, 0.62f, 0.28f), warmth * 2 - 1);

        private Light Make(LightType type)
        {
            var thing = new GameObject("R3 light");
            thing.transform.SetParent(stage.Ground, false);
            var light = thing.AddComponent<Light>();
            light.type = type; light.shadows = LightShadows.None; light.renderMode = LightRenderMode.ForcePixel;
            return light;
        }
    }
}
