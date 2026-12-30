using System.Collections.Generic;
using R3.Core;
using UnityEngine;

namespace R3.Game
{
    internal sealed class PuppetWheels
    {
        private sealed class Wheel { internal Transform Thing; internal Quaternion Straight; internal float Radius; }
        private sealed class Gear { internal Wheel[] Wheels; internal float Speed, Angle; }

        private readonly Puppet puppet;
        private readonly List<Wheel> wheels = new List<Wheel>();
        private readonly List<Gear> gears = new List<Gear>();
        private readonly Renderer tracks;
        private readonly Odometer road;
        private Material belt;
        private Vector2 beltStart;
        private float last = -1;

        internal PuppetWheels(Puppet puppet, ModelBank.Twin twin)
        {
            this.puppet = puppet;
            if (twin.Prefab.TryGetComponent(out GroundVehicle vehicle))
            {
                if (vehicle.wheels != null) foreach (GameObject w in vehicle.wheels) if (w != null) Add(wheels, twin, w.transform, vehicle.wheelRadius);
                tracks = twin.Of(vehicle.tracks);
                if (wheels.Count > 0 || tracks != null) road = new Odometer(puppet.Actor.Body, Mathf.Max(20, vehicle.topSpeedOnroad * 1.5f));
            }
            else if (puppet.Actor.Kind == ActorKind.Aircraft)
            {
                foreach (LandingGear gear in twin.Prefab.GetComponentsInChildren<LandingGear>(true))
                {
                    var set = new List<Wheel>();
                    if (gear.wheels != null) foreach (Transform w in gear.wheels) if (w != null) Add(set, twin, w, gear.wheelRadius);
                    if (set.Count > 0) gears.Add(new Gear { Wheels = set.ToArray() });
                }
                if (gears.Count > 0) road = new Odometer(puppet.Actor.Body, 200);
            }
        }

        private static void Add(List<Wheel> to, ModelBank.Twin twin, Transform wheel, float radius)
        {
            Transform thing = twin.Of(wheel);
            if (thing != null) to.Add(new Wheel { Thing = thing, Straight = wheel.localRotation, Radius = Mathf.Max(0.05f, radius) });
        }

        internal void Tick(float time, bool jumped, bool close)
        {
            if (road == null) return;
            if (gears.Count > 0) { Land(time, jumped, close); return; }
            double way = road.At(time);
            foreach (Wheel w in wheels) Turn(w, (float)(way / w.Radius * 57.29578 % 360));
            if (tracks == null || !close && belt == null) return;
            if (belt == null)
            {
                if (way == 0) return;
                puppet.Own(belt = tracks.material);
                beltStart = belt.mainTextureOffset;
            }
            belt.mainTextureOffset = beltStart + new Vector2(0, (float)(way * -0.2 % 1));
        }

        private static void Turn(Wheel w, float angle) => w.Thing.localRotation = w.Straight * Quaternion.Euler(angle, 0, 0);

        private void Land(float time, bool jumped, bool close)
        {
            float step = jumped || last < 0 ? 0 : Mathf.Clamp(time - last, -0.5f, 0.5f);
            last = time;
            if (!close) return;
            float speed = road.Speed(time);
            foreach (Gear g in gears)
            {
                Wheel first = g.Wheels[0];
                if (!first.Thing.gameObject.activeInHierarchy) continue;
                bool grounded = (Mathf.Abs(speed) > 0.1f || g.Speed != 0) && Physics.Raycast(first.Thing.position + Vector3.up, Vector3.down, first.Radius + 1.3f, PhysicsLayers.StaticsMask);
                g.Speed = grounded ? speed : Mathf.MoveTowards(g.Speed, 0, (Mathf.Abs(g.Speed) * 0.1f + 1) * Mathf.Abs(step));
                g.Angle = Mathf.Repeat(g.Angle + g.Speed * step / first.Radius * Mathf.Rad2Deg, 360);
                foreach (Wheel w in g.Wheels) Turn(w, g.Angle);
            }
        }
    }
}
