using System;
using System.Collections.Generic;
using NuclearOption.UIStyleSystem;
using R3.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace R3.Game
{
    internal sealed class Screens
    {
        private readonly Stage stage;
        private readonly ModelBank bank;
        private Puppet seat, refused;
        private GameObject thing;
        private TacScreen tac;
        private BasicFlightInstruments[] flight;
        private EngineTelemetry[] engines;
        private bool[] power;
        private StatusGauges[] status;
        private PropGauge[] props;
        private NozzleGauge[] nozzles;
        private WeaponCMStatus[] weapons;
        private SystemIcons[] systems;
        private PylonIndicator[] pylons;
        private readonly List<Image> blips = new List<Image>();
        private Gradient scale;
        private string words;
        private float next, nextBlips;
        private bool told;

        internal Screens(Stage stage, ModelBank bank) { this.stage = stage; this.bank = bank; }

        internal void Tick(float time)
        {
            Puppet now = null;
            if (Settings.Screens.Value) foreach (Puppet p in stage.Puppets.Values) if (p.Inside && p.Visible) { now = p; break; }
            if (now != seat) { Close(); seat = now; if (now != null && now != refused) try { Open(now); } catch { if (thing != null) Object.Destroy(thing); thing = null; throw; } }
            if (thing == null || Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.05f;
            Draw(time);
        }

        private void Open(Puppet p)
        {
            refused = p;
            Cockpit cockpit = p.Twins[0].Prefab.GetComponentInChildren<Cockpit>(true);
            Transform place = cockpit != null ? p.Twins[0].Of(cockpit.transform) : null;
            if (place == null || cockpit.tacScreenUIPrefab == null) { Plugin.Log.LogInfo("No cockpit screens in " + p.Actor.Model); return; }
            thing = Object.Instantiate(cockpit.tacScreenUIPrefab, bank.Shelf);
            tac = thing.GetComponent<TacScreen>();
            flight = All<BasicFlightInstruments>(); engines = All<EngineTelemetry>(); status = All<StatusGauges>(); props = All<PropGauge>();
            nozzles = All<NozzleGauge>(); weapons = All<WeaponCMStatus>(); systems = All<SystemIcons>(); pylons = All<PylonIndicator>();
            foreach (BootHandler boot in All<BootHandler>())
            {
                if (boot.bootObjects != null) foreach (GameObject o in boot.bootObjects) if (o != null && o.TryGetComponent(out CanvasGroup group)) group.alpha = 1;
                boot.gameObject.SetActive(false);
            }
            foreach (Transform t in thing.GetComponentsInChildren<Transform>(true))
                bank.Strip(t.gameObject, c => (c.GetType().Assembly != typeof(Unit).Assembly || c is StyleApplierBase) && c.GetType().Name != "VideoPlayer" && !(c is AudioSource));
            if (tac.targetCamDisplay != null) tac.targetCamDisplay.SetActive(false);
            if (tac.landingCamDisplay != null) tac.landingCamDisplay.SetActive(false);
            power = Array.ConvertAll(engines, e =>
            {
                foreach (IPowerSource source in p.Twins[0].Prefab.GetComponentsInChildren<IPowerSource>(true)) if (((Component)source).name == e.engineName) return true;
                return false;
            });
            scale = ThemeManager.Active.ColorTheme.Gradient();
            foreach (PylonIndicator page in pylons) foreach (var set in page.pylonElementSets) set.ComputeSaturationRatios();
            foreach (EngineTelemetry e in engines) e.ApplyColor(ThemeManager.Active.ColorTheme.AllClear);
            words = null; next = nextBlips = 0;
            blips.Clear();
            thing.transform.SetParent(place, false);
            thing.SetActive(true);
            refused = null;
            if (told) return;
            told = true;
            Plugin.Log.LogInfo($"Cockpit screens on in {p.Actor.Model}: {flight.Length} flight, {engines.Length} engine, {status.Length} status, {weapons.Length} weapon, {systems.Length} system, "
                + $"{pylons.Length} pylon pages; camera {(tac.cam != null && tac.cam.isActiveAndEnabled ? "on" : "off")}, picture {(tac.renderTexture != null ? "ready" : "missing")}");
        }

        private T[] All<T>() where T : Component => thing.GetComponentsInChildren<T>(true);

        private static void Put(TextMeshProUGUI text, string value) { if (text != null && text.text != value) text.text = value; }
        private static void Tint(Graphic g, Color c) { if (g != null) g.color = c; }
        private static void Bar(Image bar, float level) { if (bar != null) bar.rectTransform.sizeDelta = new Vector2(25, 200 * Mathf.Clamp01(level)); }

        private void Draw(float time)
        {
            Actor a = seat.Actor;
            bool full = stage.Tape.Version >= 3;
            ColorTheme colours = ThemeManager.Active.ColorTheme;
            Vector3 velocity = seat.Velocity(time);
            float speed = velocity.magnitude, throttle = a.Level(Channel.Throttle, time, 0.7f), rpm = a.Level(Channel.Rpm, time, 0.9f), thrust = a.Level(Channel.Thrust, time, throttle);
            foreach (BasicFlightInstruments p in flight) Flight(p, time, velocity, speed);
            for (int i = 0; i < engines.Length; i++)
            {
                EngineTelemetry e = engines[i];
                float output = a.Level(Channel.Output, time, -1);
                if (output < 0 || power[i] && e.preferDisplayThrust) e.thrustGauge.UpdateThrust(thrust * e.thrustGauge.maxValue);
                else if (power[i]) e.thrustGauge.UpdatePower(output);
                else e.thrustGauge.UpdateThrust(output);
                e.rpmGauge.UpdateRPM(rpm);
                e.throttleGauge.UpdateNumber(throttle * 100);
            }
            foreach (StatusGauges p in status)
            {
                StatusGauges.redToGreenGradient = scale;
                p.irLevelGauge.Update(Mathf.Clamp(a.Level(Channel.Heat, time, thrust * 4), 0, 12));
                float fuel = a.Level(Channel.Fuel, time, 1);
                Bar(p.throttleLevelDisplay, throttle); Bar(p.fuelLevelDisplay, fuel);
                Tint(p.fuelLevelDisplay, scale.Evaluate(fuel));
                float mass = a.Level(Channel.Mass, time, -1);
                Put(p.massValue, mass < 0 ? "-" : UnitConverter.WeightReading(mass));
            }
            foreach (PropGauge p in props)
            {
                Put(p.rpmText, $"{rpm * 100:F1}%"); Put(p.aoaText, "-");
                Put(p.powerText, UnitConverter.PowerReading(Mathf.Max(0, a.Level(Channel.Output, time, 0)) * 0.001f));
                Tint(p.rpmText, scale.Evaluate((rpm - p.warningThreshold) / Mathf.Max(0.01f, 1 - p.warningThreshold)));
                if (p.propCircle != null) p.propCircle.fillAmount = rpm;
            }
            foreach (NozzleGauge p in nozzles)
            {
                float angle = a.Level(Channel.Nozzle, time, 0);
                if (p.nozzleIcon != null) p.nozzleIcon.localEulerAngles = new Vector3(0, 0, -angle);
                if (p.inputPivot != null) p.inputPivot.localEulerAngles = new Vector3(0, 0, Mathf.Clamp01(angle / 90) * p.inputRange);
                Put(p.label, $"NOZZLE {angle:0}\u00b0");
            }
            int switches = Mathf.RoundToInt(a.Level(Channel.Switches, time, full ? 0 : 7));
            Color Lamp(bool on) => on ? colours.AllClear : Color.grey;
            foreach (SystemIcons p in systems)
            {
                Tint(p.radarFrame, Lamp((switches & 2) != 0)); Put(p.radarText, (switches & 1) != 0 ? "RDR" : "OPT");
                Tint(p.flightAssistFrame, Lamp((switches & 4) != 0));
                Tint(p.designatorFrame, Lamp((switches & 16) != 0)); Put(p.designatorText, (switches & 8) != 0 ? "LSR" : "NIL");
            }
            string said = a.WordsAt(time) ?? "-\n-\n-\nNAV\n-\n";
            if (said != words) { words = said; Weapons(said.Split('\n'), colours); }
            Radar(time, (switches & 1) != 0 && full, (switches & 2) != 0, colours);
        }

        private void Flight(BasicFlightInstruments p, float time, Vector3 velocity, float speed)
        {
            Vector3 turn = seat.Root.eulerAngles, position = seat.Root.position;
            float height = Convert.ToWorld(position).Y;
            if (Physics.Raycast(position, Vector3.down, out RaycastHit ground, 10000, PhysicsLayers.StaticsMask)) height = Mathf.Min(height, ground.distance);
            Put(p.airspeedDisplay, UnitConverter.SpeedReading(speed));
            Put(p.altitudeDisplay, UnitConverter.AltitudeReading(height));
            Put(p.climbRateDisplay, UnitConverter.ClimbRateReading(velocity.y));
            Put(p.headingDisplay, $"{turn.y:F0}\u00b0");
            if (p.verticalSpeedIndicator != null) p.verticalSpeedIndicator.transform.localPosition = new Vector3(0, Mathf.Clamp(velocity.y, -50, 50), 0);
            if (p.horizonDisplay != null) p.horizonDisplay.transform.localEulerAngles = new Vector3(0, 0, -turn.z);
            float pitch = Mathf.DeltaAngle(0, turn.x);
            if (p.horizonDisplay != null) p.horizonDisplay.fillAmount = Mathf.Clamp01(0.5f + pitch / 180);
            if (p.skyDisplay != null) p.skyDisplay.fillAmount = Mathf.Clamp01(0.5f - pitch / 180);
            Vector3 wind = seat.Root.InverseTransformDirection(velocity);
            float attack = speed > 10 ? Mathf.Clamp(Mathf.Atan2(wind.y, wind.z) * -Mathf.Rad2Deg, -30, 30) : 0;
            if (p.AoAIndicator != null) p.AoAIndicator.transform.localPosition = new Vector3(0, 1.6f * attack, 0);
        }

        private void Weapons(string[] line, ColorTheme colours)
        {
            string Line(int i) => i < line.Length ? line[i] : "";
            bool empty = Line(1) == "0" || Line(1).StartsWith("0/") || Line(1).StartsWith("0 ");
            Color colour = empty ? colours.Alert : colours.AllClear;
            foreach (WeaponCMStatus p in weapons)
            {
                Put(p.weaponName, Line(0)); Put(p.weaponAmmo, Line(1)); Tint(p.weaponName, colour); Tint(p.weaponAmmo, colour);
                Sprite icon = null;
                foreach (WeaponMount mount in Encyclopedia.WeaponLookup.Values)
                    if (mount != null && mount.info != null && (mount.info.shortName == Line(0) || mount.info.name == Line(0))) { icon = mount.info.weaponIcon; break; }
                if (p.cargoTransform != null) p.cargoTransform.gameObject.SetActive(false);
                if (p.weaponImage != null) { p.weaponImage.sprite = icon; p.weaponImage.enabled = icon != null; p.weaponImage.color = colour; }
                Put(p.flaresValue, Line(2)); Tint(p.flaresValue, Line(2) == "0" ? colours.Alert : colours.AllClear);
                if (p.flaresToggleImage != null) { p.flaresToggleImage.fillCenter = true; p.flaresToggleImage.color = colours.AllClear; }
                Tint(p.flaresToggleLabel, Color.black);
                Put(p.jammerValue, "-"); Tint(p.jammerValue, Color.gray); Tint(p.jammerToggleLabel, Color.gray);
                if (p.jammerToggleImage != null) { p.jammerToggleImage.fillCenter = false; p.jammerToggleImage.color = Color.gray; }
                if (p.jammerValueBar != null) p.jammerValueBar.rectTransform.sizeDelta = new Vector2(0, p.jammerValueBar.rectTransform.sizeDelta.y);
            }
            foreach (SystemIcons p in systems) { Put(p.modeText, Line(3)); Tint(p.modeFrame, Line(3) != "NAV" ? colours.AllClear : Color.grey); }
            foreach (StatusGauges p in status) Put(p.twrValue, Line(4));
            foreach (PylonIndicator page in pylons)
                for (int i = 0; i < page.pylonElementSets.Length; i++)
                {
                    string all = "+" + Line(5);
                    bool loaded = Has(all, i, '+'), spent = Has(all, i, '-');
                    page.pylonElementSets[i].Update(loaded ? colours.AllClear : spent ? colours.Alert : Color.gray, loaded || spent);
                }
        }

        private static bool Has(string all, int pylon, char mark) => all.IndexOf("+" + pylon + mark, StringComparison.Ordinal) >= 0 || all.IndexOf("-" + pylon + mark, StringComparison.Ordinal) >= 0;

        private void Radar(float time, bool radar, bool on, ColorTheme colours)
        {
            LevelInfo level = NetworkSceneSingleton<LevelInfo>.i;
            float hour = level != null ? level.timeOfDay : 12;
            Put(tac.timeDisplay, UnitConverter.TimeOfDay(hour, true));
            if (tac.screenMaterial != null) tac.screenMaterial.SetColor("_EmissionColor", Color.white * (hour < 6 || hour > 18 ? 1 : 2));
            if (tac.radarCone != null) tac.radarCone.enabled = radar && on;
            if (tac.scanLine != null)
            {
                tac.scanLine.enabled = on || !radar;
                tac.scanLine.transform.localEulerAngles = Vector3.forward * (radar ? Mathf.Sin(time * 0.5f * Mathf.PI) * 26 : time * -180);
            }
            if (time < nextBlips && time > nextBlips - 2 || tac.iconPrefab == null || tac.iconLayer == null) return;
            nextBlips = time + 0.5f;
            int used = 0;
            Vector3 ahead = Vector3.ProjectOnPlane(seat.Root.forward, Vector3.up).normalized, right = Vector3.Cross(Vector3.up, ahead);
            if (on || !radar)
                foreach (Puppet p in stage.Puppets.Values)
                {
                    if (used >= 40) break;
                    if (p == seat || !p.Visible || p.Actor.Side == seat.Actor.Side || p.Actor.Side.Length == 0 || p.Actor.Kind == ActorKind.Building || p.Actor.Kind == ActorKind.Other) continue;
                    if (radar && p.Actor.Kind != ActorKind.Aircraft && p.Actor.Kind != ActorKind.Missile) continue;
                    Vector3 way = p.Root.position - seat.Root.position;
                    float x = Vector3.Dot(way, right), y = Vector3.Dot(way, ahead);
                    if (way.magnitude > tac.displaySize || radar && (y <= 0 || Mathf.Abs(x) > y * 1.2f)) continue;
                    if (used == blips.Count)
                    {
                        GameObject made = Object.Instantiate(tac.iconPrefab, tac.iconLayer);
                        blips.Add(made.GetComponentInChildren<Image>());
                    }
                    Image blip = blips[used++];
                    if (blip == null) continue;
                    Transform top = blip.transform;
                    while (top.parent != tac.iconLayer && top.parent != null) top = top.parent;
                    top.gameObject.SetActive(true);
                    top.localPosition = new Vector3(x, y, 0) * tac.metersPerPixel;
                    blip.color = p.Actor.Kind == ActorKind.Missile ? colours.Alert : colours.MapIconHostile;
                }
            for (int i = used; i < blips.Count; i++)
            {
                if (blips[i] == null) continue;
                Transform top = blips[i].transform;
                while (top.parent != tac.iconLayer && top.parent != null) top = top.parent;
                top.gameObject.SetActive(false);
            }
        }

        internal void Close()
        {
            if (thing != null) Object.Destroy(thing);
            thing = null; seat = null; blips.Clear();
        }
    }
}
