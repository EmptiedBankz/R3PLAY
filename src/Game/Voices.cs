using System;
using System.Collections.Generic;
using R3.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace R3.Game
{
    internal sealed class Voices
    {
        private const int Most = 10;

        private struct Hearing { internal float Time, Rpm, Thrust, Burner, Speed, Front, Back, Far; internal bool Inside; }

        private sealed class Voice
        {
            internal AudioSource Source;
            internal AudioClip Outside, Within;
            internal Func<Hearing, float> Volume, Pitch;
        }

        private sealed class Shooter
        {
            internal AudioSource Loop, Single;
            internal Burst[] Bursts;
            internal AudioClip[] Shots;
            internal AudioClip First, Last;
            internal float Interval, Pitch, Vary;
            internal int Burst = -1, Shot = -1;
        }

        private sealed class Choir
        {
            internal readonly List<Voice> Voices = new List<Voice>();
            internal readonly List<Shooter> Guns = new List<Shooter>();
            internal readonly List<GameObject> Things = new List<GameObject>();
            internal float Distance = -1, Doppler = 1;
        }

        private readonly Stage stage;
        private readonly float loudness;
        private readonly Dictionary<Puppet, Choir> choirs = new Dictionary<Puppet, Choir>();
        private readonly List<Puppet> near = new List<Puppet>(), gone = new List<Puppet>();
        private float nextPick;
        private int made;

        internal Voices(Stage stage) { this.stage = stage; loudness = AudioListener.volume; }

        internal string Summary => $"{made} sounds made";

        internal void Tick(float time, Vector3 camera, bool jumped, bool forward)
        {
            AudioListener.volume = forward && Settings.Sound.Value ? loudness * Settings.Volume.Value : 0;
            if (!Settings.Sound.Value) { if (choirs.Count > 0) Silence(); return; }
            if (Time.unscaledTime >= nextPick || jumped) { nextPick = Time.unscaledTime + 0.5f; Pick(camera); }
            float pace = Mathf.Clamp(stage.Head.Speed, 0.3f, 2);
            foreach (var pair in choirs)
            {
                Puppet p = pair.Key; Choir c = pair.Value;
                if (!p.Visible) { c.Distance = -1; continue; }
                Vector3 toward = p.Root.position - camera;
                float distance = toward.magnitude;
                float closing = c.Distance < 0 || jumped || Time.deltaTime <= 0 ? 0 : (distance - c.Distance) / Time.deltaTime;
                c.Distance = distance;
                float shift = p.Inside || Mathf.Abs(closing) > 1500 ? 1 : Mathf.Clamp(343f / Mathf.Max(100, 343f + closing), 0.5f, 2);
                c.Doppler = jumped ? 1 : Mathf.Lerp(c.Doppler, shift, 1 - Mathf.Exp(-Clock.Delta * 8));
                float speed = p.Velocity(time).magnitude, facing = distance > 0.1f ? Vector3.Dot(toward / distance, p.Root.forward) : 0;
                var h = new Hearing
                {
                    Time = time, Speed = speed, Inside = p.Inside, Front = 1 - (facing + 1) / 2, Back = Mathf.Lerp(0.5f, 1, (facing + 1) / 2), Far = Mathf.Clamp01((distance - 150) / 350),
                    Rpm = p.Actor.Level(Channel.Rpm, time, stage.Tape.Version >= 3 ? 0 : speed > 20 ? 0.9f : 0.6f),
                    Thrust = p.Actor.Level(Channel.Thrust, time, stage.Tape.Version >= 3 ? 0 : speed > 20 ? 0.7f : 0.2f),
                    Burner = p.Actor.Level(Channel.Burner, time, 0),
                };
                foreach (Voice v in c.Voices) Sing(v, h, c.Doppler * pace);
                foreach (Shooter g in c.Guns) Shoot(g, time, c.Doppler * pace, jumped);
            }
        }

        private void Pick(Vector3 camera)
        {
            near.Clear();
            foreach (Puppet p in stage.Puppets.Values)
                if (p.Visible && p.Actor.Kind != ActorKind.Building && p.Actor.Kind != ActorKind.Other) near.Add(p);
            near.Sort((a, b) => (a.Root.position - camera).sqrMagnitude.CompareTo((b.Root.position - camera).sqrMagnitude));
            gone.Clear();
            foreach (Puppet p in choirs.Keys) { int at = near.IndexOf(p); if (at < 0 || at >= Most + 4) gone.Add(p); }
            foreach (Puppet p in gone) { Quiet(choirs[p]); choirs.Remove(p); }
            for (int i = 0; i < near.Count && i < Most; i++)
            {
                if (choirs.ContainsKey(near[i])) continue;
                var choir = new Choir();
                choirs[near[i]] = choir;
                Gather(near[i], choir);
            }
        }

        private static void Sing(Voice v, Hearing h, float shift)
        {
            if (v.Source == null) return;
            AudioClip clip = h.Inside && v.Within != null ? v.Within : v.Outside;
            float volume = Mathf.Clamp01(v.Volume(h));
            if (clip == null || volume < 0.004f || !(volume <= 1)) { if (v.Source.isPlaying) v.Source.Stop(); return; }
            v.Source.volume = volume;
            v.Source.pitch = Mathf.Clamp(v.Pitch(h) * shift, 0.02f, 3);
            if (v.Source.clip != clip) { v.Source.Stop(); v.Source.clip = clip; }
            if (v.Source.isPlaying || !v.Source.isActiveAndEnabled) return;
            v.Source.Play();
            v.Source.time = UnityEngine.Random.Range(0f, clip.length * 0.95f);
        }

        private static void Shoot(Shooter g, float time, float shift, bool jumped)
        {
            int low = 0, high = g.Bursts.Length;
            while (low < high) { int middle = (low + high) / 2; if (g.Bursts[middle].Start <= time) low = middle + 1; else high = middle; }
            int at = low - 1;
            bool firing = at >= 0 && time <= g.Bursts[at].End + Mathf.Min(g.Interval, 0.1f) && (g.Single == null || g.Single.isActiveAndEnabled);
            if (g.Loop != null)
            {
                g.Loop.pitch = g.Pitch * shift;
                if (firing && !g.Loop.isPlaying)
                {
                    if (!jumped && g.First != null) g.Single.PlayOneShot(g.First);
                    g.Loop.Play();
                    if (g.Loop.clip != null) g.Loop.time = UnityEngine.Random.Range(0f, g.Loop.clip.length * 0.95f);
                }
                else if (!firing && g.Loop.isPlaying)
                {
                    g.Loop.Stop();
                    if (!jumped && g.Last != null) g.Single.PlayOneShot(g.Last);
                }
                return;
            }
            if (!firing) { g.Shot = -1; return; }
            int shot = (int)((time - g.Bursts[at].Start) / g.Interval);
            if (g.Bursts[at].Start + shot * g.Interval > g.Bursts[at].End + 0.02f) return;
            if (at == g.Burst && shot == g.Shot) return;
            g.Burst = at; g.Shot = shot;
            if (jumped || g.Shots == null || g.Shots.Length == 0) return;
            g.Single.pitch = Mathf.Clamp((g.Pitch + UnityEngine.Random.Range(-g.Vary, g.Vary)) * shift, 0.1f, 3);
            AudioClip clip = g.Shots[UnityEngine.Random.Range(0, g.Shots.Length)];
            if (clip != null) g.Single.PlayOneShot(clip);
        }

        private AudioSource Make(Choir choir, ModelBank.Twin twin, AudioSource like, float volume = 0)
        {
            if (like == null) return null;
            Transform at = twin.Of(like.transform);
            if (at == null) return null;
            var thing = new GameObject("R3 sound");
            thing.transform.SetParent(at, false);
            choir.Things.Add(thing);
            var s = thing.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = true; s.volume = volume; s.dopplerLevel = 0;
            s.outputAudioMixerGroup = like.outputAudioMixerGroup != null ? like.outputAudioMixerGroup : SoundManager.i.EffectsMixer;
            s.spatialBlend = like.spatialBlend; s.spread = like.spread; s.priority = like.priority;
            s.minDistance = like.minDistance; s.maxDistance = like.maxDistance; s.rolloffMode = like.rolloffMode;
            if (like.rolloffMode == AudioRolloffMode.Custom) s.SetCustomCurve(AudioSourceCurveType.CustomRolloff, like.GetCustomCurve(AudioSourceCurveType.CustomRolloff));
            made++;
            return s;
        }

        private void Add(Choir choir, ModelBank.Twin twin, AudioSource like, AudioClip outside, AudioClip within, Func<Hearing, float> volume, Func<Hearing, float> pitch)
        {
            AudioSource s = Make(choir, twin, like);
            if (s == null) return;
            if (outside == null) outside = like.clip;
            choir.Voices.Add(new Voice { Source = s, Outside = outside, Within = within, Volume = volume, Pitch = pitch });
        }

        private static float Out(Hearing h) => h.Inside ? 0 : 1;
        private static float Spool(float rpm) => (1 - Mathf.Pow(1 - rpm, 4) - rpm * 0.95f) * 2.05f;

        private void Gather(Puppet p, Choir choir)
        {
            foreach (ModelBank.Twin twin in p.Twins)
            {
                GameObject model = twin.Prefab;
                try
                {
                    if (model.TryGetComponent(out Aircraft a)) Airframe(choir, twin, a);
                    if (p.Actor.Kind == ActorKind.Aircraft) Engines(choir, twin, model);
                    if (model.TryGetComponent(out GroundVehicle v))
                    {
                        Add(choir, twin, v.engineIdleSound, null, null, h => h.Speed < 3 ? 0.5f : 0, h => 1);
                        Add(choir, twin, v.engineDriveSound, null, null, h => h.Speed < 3 ? 0 : 0.5f + 0.5f * Drive(v, h), h => Drive(v, h));
                    }
                    foreach (ShipPropulsion s in model.GetComponentsInChildren<ShipPropulsion>(true))
                    {
                        Add(choir, twin, s.engineSound, null, null, h => 0.5f + h.Speed * 0.03f, h => Mathf.Min(0.5f + h.Speed * 0.03f, 1.5f));
                        Add(choir, twin, s.thrustSound, null, null, h => Mathf.Clamp01(h.Speed * 0.1f), h => 1);
                    }
                    if (model.TryGetComponent(out Missile m)) Rocket(choir, twin, m, p.Actor.Born);
                }
                catch (Exception e) { Plugin.Log.LogWarning($"Some sounds of {model.name} are missing: {e.Message}"); }
            }
            Guns(p, choir);
        }

        private static float Drive(GroundVehicle v, Hearing h) => Mathf.Clamp(h.Speed * v.enginePitchMult / Mathf.Max(v.topSpeedOnroad, 1), v.engineMinPitch, v.engineMaxPitch);

        private void Airframe(Choir choir, ModelBank.Twin twin, Aircraft a)
        {
            if (!a.useDirectionalAudio)
            {
                Add(choir, twin, a.distantAudio, null, null, h => Mathf.Clamp01(h.Rpm * 2) * Out(h) * h.Far, h => 1.1f * h.Rpm);
                return;
            }
            float loud = a.flightSoundVolume;
            float Air(Hearing h) => (0.5f + h.Thrust * 0.5f) * Mathf.Min(h.Speed * h.Speed * 0.0001f, 1) * loud * Out(h);
            Add(choir, twin, a.turbineAirAudio, a.turbineAirExteriorSound, a.turbineAirInteriorSound, h => h.Rpm * h.Rpm * (h.Inside ? 1 : loud * (1 - h.Far)),
                h => a.turbineAirBasePitch + a.turbineAirPitchRange * (h.Inside ? h.Rpm : h.Thrust));
            Add(choir, twin, a.intakeAirAudio, null, null, h => Air(h) * h.Front * (1 - h.Far), h => 1);
            Add(choir, twin, a.intakeAirDistantAudio, null, null, h => Air(h) * h.Front * h.Far, h => 1);
            Add(choir, twin, a.exhaustAirMinAudio, null, null, h => (1 - Mathf.Pow(1 - h.Thrust, 4) - h.Thrust) * 2.1f * h.Back * Out(h) * (1 - h.Far), h => 1);
            Add(choir, twin, a.exhaustAirMaxAudio, null, null, h => h.Thrust * h.Back * loud * Out(h) * (1 - h.Far), h => 1);
            Add(choir, twin, a.exhaustAirDistantAudio, null, null, h => Air(h) * h.Back * h.Far, h => 1);
        }

        private void Engines(Choir choir, ModelBank.Twin twin, GameObject model)
        {
            foreach (Turbojet e in model.GetComponentsInChildren<Turbojet>(true))
            {
                float Tone(Hearing h) => e.turbineAudioBasePitch + (h.Rpm - 0.3f) / 0.7f * e.turbineAudioPitchRange;
                Add(choir, twin, e.turbineSpoolAudio, e.exteriorSpoolSound, e.interiorSpoolSound, h => Spool(h.Rpm) * e.turbineAudioVolume, Tone);
                Add(choir, twin, e.turbineIntakeAudio, null, null, h => Spool(h.Rpm) * e.turbineAudioVolume * h.Front * Out(h), Tone);
            }
            foreach (Turbofan e in model.GetComponentsInChildren<Turbofan>(true))
            {
                float Tone(Hearing h) => e.turbineAudioBasePitch + (h.Rpm - 0.3f) / 0.7f * e.turbineAudioPitchRange;
                Add(choir, twin, e.turbineSpoolAudio, e.exteriorSpoolSound, e.interiorSpoolSound, h => Spool(h.Rpm) * e.turbineAudioVolume, Tone);
                Add(choir, twin, e.turbineIntakeAudio, null, null, h => Spool(h.Rpm) * e.turbineAudioVolume * h.Front * Out(h), Tone);
            }
            foreach (TurbineEngine e in model.GetComponentsInChildren<TurbineEngine>(true))
                Add(choir, twin, e.GetComponent<AudioSource>(), null, null, h => (h.Rpm * 0.25f + h.Thrust * 0.75f) * e.volume, h => h.Rpm - h.Thrust * e.pitch + e.pitch);
            foreach (RotorShaft e in model.GetComponentsInChildren<RotorShaft>(true))
                Add(choir, twin, e.rotorSource, e.exteriorSound, e.interiorSound, h => h.Rpm * e.volume, h => h.Rpm * e.pitch);
            foreach (ConstantSpeedProp e in model.GetComponentsInChildren<ConstantSpeedProp>(true))
                Add(choir, twin, e.propAudio, e.exteriorSound, e.interiorSound, h => h.Rpm < 0.02f ? 0 : e.volumeBase + h.Rpm * e.rpmModifyVolume, h => e.pitchBase + h.Rpm * e.rpmModifyPitch);
            foreach (PropFan e in model.GetComponentsInChildren<PropFan>(true))
                Add(choir, twin, e.source, e.exteriorSound, e.interiorSound, h => h.Rpm < 0.02f ? 0 : e.volumeBase + (e.rpmVolumePortion + e.aoaVolumePortion * h.Thrust) * h.Rpm,
                    h => e.pitchMultiplier * h.Rpm * (e.rpmPitchPortion + e.aoaPitchPortion * h.Thrust));
            foreach (DuctedFan e in model.GetComponentsInChildren<DuctedFan>(true))
                Add(choir, twin, e.fanSource, e.exteriorSound, e.interiorSound, h => h.Rpm * (e.unthrottledVolume + h.Thrust * e.throttledVolume), h => h.Rpm * e.pitch);
            foreach (JetNozzle n in model.GetComponentsInChildren<JetNozzle>(true))
                if (n.afterburners != null) foreach (var b in n.afterburners)
                {
                    Add(choir, twin, b.source, b.exteriorSound, b.interiorSound, h => h.Burner * b.afterburnerVolume * (h.Inside ? 1 : h.Back * (1 - h.Far)), h => 1);
                    Add(choir, twin, b.distantSource, null, null, h => h.Burner * b.afterburnerVolume * h.Back * Out(h) * h.Far, h => 1);
                }
        }

        private void Rocket(Choir choir, ModelBank.Twin twin, Missile m, float born)
        {
            float Rush(Hearing h) => Mathf.Clamp01((h.Speed - 50) / Mathf.Max(1, m.maxPitchSpeed));
            Add(choir, twin, m.flightSound, null, null, Rush, h => m.pitchRange * Rush(h) + m.basePitch);
            if (m.motors == null) return;
            float at = born;
            foreach (var motor in m.motors)
            {
                float start = at + motor.delayTimer, stop = start + motor.burnTime;
                at = stop;
                if (motor.audioSources != null) foreach (AudioSource s in motor.audioSources)
                {
                    if (s == null) continue;
                    float volume = s.volume, pitch = s.pitch;
                    Add(choir, twin, s, null, null, h => h.Time >= start && h.Time < stop ? volume : 0, h => pitch);
                }
            }
        }

        private static void Flashes(Puppet p, Dictionary<int, List<Burst>> bursts)
        {
            var known = new HashSet<Gun>();
            foreach (int node in bursts.Keys) if (p.Source(node) != null && p.Source(node).TryGetComponent(out Gun recorded)) known.Add(recorded);
            for (int node = 0; node < p.Sources; node++)
            {
                Transform flash = p.Source(node);
                if (flash == null || !flash.TryGetComponent(out ParticleSystem system) || !p.Actor.Nodes.TryGetValue(node, out Track track)) continue;
                Gun gun = flash.GetComponentInParent<Gun>(true);
                if (gun == null || gun.muzzleParticles == null || Array.IndexOf(gun.muzzleParticles, system) < 0 || !known.Add(gun)) continue;
                List<Burst> list = Spells.Of(track, Mathf.Max(0.2f, gun.fireRate > 0 ? 120f / gun.fireRate : 0));
                for (int i = 0; i < list.Count; i++) { Burst b = list[i]; b.Node = node; list[i] = b; }
                if (list.Count > 0) bursts[node] = list;
            }
        }

        private void Guns(Puppet p, Choir choir)
        {
            var bursts = new Dictionary<int, List<Burst>>();
            foreach (Burst b in p.Actor.Bursts) { if (!bursts.TryGetValue(b.Node, out var list)) bursts[b.Node] = list = new List<Burst>(); list.Add(b); }
            Flashes(p, bursts);
            foreach (var pair in bursts)
            {
                Transform model = p.Source(pair.Key);
                Gun gun = null;
                if (model != null && !model.TryGetComponent(out gun)) gun = model.GetComponentInParent<Gun>(true);
                if (gun == null) continue;
                model = gun.transform;
                AudioSource[] sources = model.GetComponents<AudioSource>();
                ModelBank.Twin twin = p.Twins.Find(t => t.Of(model) != null);
                if (sources.Length == 0 || twin == null) continue;
                var g = new Shooter { Bursts = pair.Value.ToArray(), Shots = gun.fireSounds, First = gun.fireStart, Last = gun.fireEnd,
                    Interval = Mathf.Max(0.03f, gun.fireInterval > 0 ? gun.fireInterval : gun.fireRate > 0 ? 60f / gun.fireRate : 0.1f), Pitch = gun.pitch, Vary = gun.pitchVariation };
                g.Single = Make(choir, twin, sources[0], gun.volume);
                if (g.Single == null) continue;
                g.Single.loop = false;
                if (sources.Length > 1 && gun.fireSustained != null) { g.Loop = Make(choir, twin, sources[1], gun.volume); if (g.Loop != null) g.Loop.clip = gun.fireSustained; }
                choir.Guns.Add(g);
            }
        }

        private static void Quiet(Choir c) { foreach (GameObject t in c.Things) if (t != null) Object.Destroy(t); }
        private void Silence() { foreach (Choir c in choirs.Values) Quiet(c); choirs.Clear(); }
        internal void Close() { Silence(); AudioListener.volume = loudness; }
    }
}
