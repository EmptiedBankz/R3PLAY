using System;
using System.Collections.Generic;
using R3.Core;
using R3.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace R3.Ui
{
    internal sealed partial class Interface
    {
        private string search = "", renaming, deleting;
        private int order;
        private KeyBind capture;
        private static readonly string[] Orders = { "Newest", "Name", "Longest", "Largest" };
        private static readonly KeyCode[] AllKeys = (KeyCode[])Enum.GetValues(typeof(KeyCode));

        private void LibraryPage()
        {
            Theme t = Theme.Now;
            TMP_InputField find = Kit.Input(page, search, "Search recordings");
            ((RectTransform)find.transform).Row(0, 40, 0, 150);
            RectTransform list = Kit.Scroll(page, out RectTransform content).Fill(0, 50, 0, 0);
            ((RectTransform)Kit.Button(page, Orders[order], () => { order = (order + 1) % Orders.Length; FillPage(); }, "Change the order", null, 16).transform).Pin(1, 1, -10, 0, 132, 40);
            List<Recording> all = Library.List();
            all.Sort((a, b) => order == 1 ? string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase) : order == 2 ? b.Length.CompareTo(a.Length)
                : order == 3 ? b.Size.CompareTo(a.Size) : b.Made.CompareTo(a.Made));
            void Fill()
            {
                for (int i = content.childCount - 1; i >= 0; i--) { GameObject old = content.GetChild(i).gameObject; old.SetActive(false); Destroy(old); }
                content.anchoredPosition = Vector2.zero;
                var column = new Column(content);
                int shownCount = 0;
                foreach (Recording item in all)
                {
                    if (search.Length > 0 && (item.Name + " " + item.Mission).IndexOf(search, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                    shownCount++;
                    Card(column, item);
                }
                if (shownCount == 0) column.Note(all.Count == 0 ? $"No recordings yet.\nPress {Settings.Record.Name} in a mission to make one." : "Nothing matches your search.", 60);
            }
            find.onValueChanged.AddListener(text => { search = text.Trim(); Fill(); });
            Fill();
        }

        private void Card(Column column, Recording item)
        {
            Theme t = Theme.Now;
            RectTransform row = column.Next(renaming == item.File ? 140 : 96);
            Image box = Kit.Box("Card", row, Color.Lerp(t.Panel, t.Button, 0.45f), 8);
            box.rectTransform.Fill();
            bool recording = Plugin.Recorder.Running && Plugin.Recorder.File == item.File;
            Kit.Text(box.transform, item.Name, 17, t.Text, TextAlignmentOptions.MidlineLeft, true).rectTransform.Row(8, 24, 14, 12);
            string about = recording ? "Recording now" : item.Problem ?? $"{(item.Cut ? "Ended early" : Playhead.Clock(item.Length))}   {item.Made:g}   {item.Size / 1048576f:0.0} MB";
            Kit.Text(box.transform, about, 14, t.Dim).rectTransform.Row(31, 20, 14, 12);
            float y = 54;
            if (renaming == item.File)
            {
                TMP_InputField field = Kit.Input(box.transform, item.Name, "New name");
                ((RectTransform)field.transform).Row(54, 36, 12, 12);
                y = 98;
                Small(box.transform, "SAVE NAME", 12, y, 120, () => { Say(Library.Rename(item, field.text) ?? "Renamed."); renaming = null; FillPage(); });
                Small(box.transform, "CANCEL", 138, y, 100, () => { renaming = null; FillPage(); });
                field.ActivateInputField();
                return;
            }
            if (recording) return;
            if (item.Problem == null) Small(box.transform, "WATCH", 12, y, 120, () => Watch(item), true);
            bool openNow = Replaying && Stage.Current.File == item.File;
            if (openNow) return;
            Small(box.transform, "RENAME", 138, y, 100, () => { renaming = item.File; deleting = null; FillPage(); });
            Small(box.transform, deleting == item.File ? "DELETE FOREVER?" : "DELETE", 244, y, deleting == item.File ? 170 : 100, () =>
            {
                if (deleting != item.File) deleting = item.File;
                else { deleting = null; Say(Library.Delete(item) ?? "Deleted."); }
                FillPage();
            });
        }

        private static void Small(Transform parent, string text, float x, float y, float width, Action click, bool strong = false) =>
            ((RectTransform)Kit.Button(parent, text, click, null, null, 14, strong).transform).Pin(0, 1, x, -y, width, 32);

        private void Watch(Recording item)
        {
            if (Replaying) { Say("Exit this replay first, then open another."); return; }
            if (GameManager.gameState != GameState.Menu) { Say("Go back to the main menu first, then open it."); return; }
            deleting = renaming = null;
            Stage.Open(item.File).Forget();
        }

        private void CameraPage(Column c)
        {
            CameraCrew crew = Stage.Current?.Crew;
            if (crew == null) return;
            c.Title("Camera");
            (string, Action, Func<bool>) Shot(Shoot s) => (CameraCrew.ShotNames[(int)s], () => crew.Pick(s), () => crew.Shot == s);
            c.Buttons(Shot(Shoot.Orbit), Shot(Shoot.Chase), Shot(Shoot.Cockpit), Shot(Shoot.Flyby));
            c.Buttons(Shot(Shoot.Free), Shot(Shoot.Path), Shot(Shoot.Auto));
            c.Note("Hold the right mouse button to look around. The wheel zooms, or sets the speed of the free camera (W A S D, Q and E, Shift for fast).", 60);
            c.Toggle("Follow recorded head movement", () => Settings.FollowHead.Value, v => Settings.FollowHead.Value = v, "While on, your live TrackIR and mouse cannot turn the cockpit view");
            c.Slider("Field of view", 5, 110, () => Settings.Fov.Value, v => Settings.Fov.Value = Mathf.Round(v), v => v.ToString("0") + "\u00b0");
            c.Slider("Chase smoothing", 0, 1.5f, () => Settings.Smoothing.Value, v => Settings.Smoothing.Value = v, v => v.ToString("0.00"));
            c.Slider("Look speed", 0.1f, 4, () => Settings.LookSpeed.Value, v => Settings.LookSpeed.Value = v, v => v.ToString("0.0"), true);
            c.Slider("Free camera speed", 1, 2000, () => Settings.FlySpeed.Value, v => Settings.FlySpeed.Value = v, v => v.ToString("0") + " m/s", true);
            c.Title("Director");
            c.Note("Films the unit you follow by itself, from changing angles.", 26);
            c.Toggle("Follow weapons", () => Settings.DirectWeapons.Value, v => Settings.DirectWeapons.Value = v, "Rides along with missiles, rockets and bombs until they hit");
            c.Slider("Weapon cooldown", 0, 180, () => Settings.DirectRest.Value, v => Settings.DirectRest.Value = Mathf.RoundToInt(v / 5) * 5, v => v < 1 ? "none" : v.ToString("0") + " s");
            c.Toggle("Show enemy shots", () => Settings.DirectShooters.Value, v => Settings.DirectShooters.Value = v, "Cuts to an enemy just before it fires at you");
            c.Title("Camera path");
            c.Note(crew.Rail.Keys.Count == 0 ? $"Move the camera somewhere good and add a point. Do it again at a later time, then choose the Path camera." : "Click a point to go there.", 44);
            c.Button("ADD POINT HERE (" + Settings.AddRail.Name + ")", AddPoint, null, true);
            for (int i = 0; i < crew.Rail.Keys.Count; i++)
            {
                int index = i;
                RectTransform row = c.Next(36, 4);
                RailKey key = crew.Rail.Keys[i];
                ((RectTransform)Kit.Button(row, $"{i + 1}.   {Playhead.Clock(key.Time)}   {key.Fov:0}\u00b0", () => { Head.Jump(key.Time); crew.Pick(Shoot.Path); }, null, null, 15).transform).Fill(0, 0, 46, 0);
                ((RectTransform)Kit.IconButton(row, Icon.Close, () => { crew.Rail.RemoveAt(index); crew.Save(); FillPage(); }, "Remove this point", null, 16).transform).Pin(1, 0.5f, 0, 0, 40, 36);
            }
            c.Title("Follow");
            foreach (string name in Stage.Current.Tape.Players())
            {
                string pilot = name;
                Actor a = Stage.Current.Tape.PlaneOf(pilot, Head.Time);
                Pad pad = Kit.Button(c.Next(34, 4), (a.Own ? "YOU  -  " : "") + pilot + (a.Side.Length > 0 ? "  -  " + a.Side : ""), () => crew.FollowPlayer(pilot),
                    null, () => crew.Target?.Player == true && crew.Target.Pilot == pilot, 15);
                ((RectTransform)pad.transform).Fill();
            }
            c.Note("To follow anything else, like a ground unit, click it on the map.", 28);
            c.Button("OPEN THE MAP (" + Settings.MapKey.Name + ")", () => Stage.Current?.Map.Toggle(), "Opens the game's map. Click any unit to spectate it", true);
        }

        private static readonly (string name, float shape)[] Shapes = { ("Off", 0), ("1.85", 1.85f), ("2.00", 2f), ("2.39", 2.39f), ("2.76", 2.76f) };

        private void ViewPage(Column c)
        {
            c.Title("On screen");
            c.Toggle("Flight data", () => Settings.FlightData.Value, v => Settings.FlightData.Value = v, "Speed, altitude, heading and G");
            c.Toggle("Name tags", () => Settings.NameTags.Value, v => Settings.NameTags.Value = v, "Names and distances above units");
            c.Toggle("Framing guides", () => Settings.Thirds.Value, v => Settings.Thirds.Value = v, "Thirds lines, hidden with the menus");
            c.Note($"{Settings.Studio.Name} closes the menus and hides all of this too. {Settings.Hide.Name} does the same without closing them. The black bars stay.", 44);
            c.Title("Black bars");
            var items = new List<(string, Action, Func<bool>)>();
            foreach (var s in Shapes) { var shape = s; items.Add((s.name, () => Settings.Bars.Value = shape.shape, () => Mathf.Abs(Settings.Bars.Value - shape.shape) < 0.01f)); }
            c.Buttons(items.ToArray());
            c.Title("Effects");
            c.Toggle("Cockpit screens", () => Settings.Screens.Value, v => Settings.Screens.Value = v, "Runs the screens in the cockpit you look through");
            c.Toggle("Fires and smoke", () => Settings.Fires.Value, v => Settings.Fires.Value = v);
            c.Toggle("Damage marks", () => Settings.Marks.Value, v => Settings.Marks.Value = v);
            c.Toggle("Destroyed buildings", () => Settings.Ruins.Value, v => Settings.Ruins.Value = v);
            c.Toggle("Flares and chaff", () => Settings.Flares.Value, v => Settings.Flares.Value = v);
            c.Toggle("Bullet hits", () => Settings.Puffs.Value, v => Settings.Puffs.Value = v);
            c.Toggle("Tracers", () => Settings.Tracers.Value, v => Settings.Tracers.Value = v);
            c.Toggle("Explosions", () => Settings.Blasts.Value, v => Settings.Blasts.Value = v);
            c.Toggle("Missile smoke", () => Settings.Trails.Value, v => { Settings.Trails.Value = v; if (!v && Replaying) foreach (Puppet p in Stage.Current.Puppets.Values) p.ClearSmoke(); });
        }

        private void LightsPage(Column c)
        {
            Lamps lamps = Stage.Current?.Lamps;
            if (lamps == null) return;
            c.Title("Studio lights");
            c.Note("Lights you add hang on the unit you follow and move with it. They are saved with the recording.", 44);
            c.Toggle("Studio lights", () => Settings.Lamps.Value, v => Settings.Lamps.Value = v, "Turns all of them on or off (" + Settings.LampsKey.Name + ")");
            c.Button("ADD LIGHT AT THE CAMERA", () => { Say(lamps.AddHere()); FillPage(); }, "Shines where the camera is looking now", true);
            c.Button("LIGHT THE UNIT FROM THREE SIDES", () => { Say(lamps.AddThree()); FillPage(); }, "Front, side and back light around the unit you follow");
            for (int i = 0; i < lamps.Set.Lamps.Count; i++)
            {
                Lamp lamp = lamps.Set.Lamps[i];
                c.Title("Light " + (i + 1));
                c.Toggle("On", () => lamp.On, v => { lamp.On = v; lamps.Save(); });
                c.Slider("Strength", 0, 20, () => lamp.Strength, v => lamp.Strength = v, v => v.ToString("0.0"), true);
                c.Slider("Width", 5, 170, () => lamp.Width, v => lamp.Width = Mathf.Round(v), v => v.ToString("0") + "\u00b0");
                c.Slider("Warmth", 0, 1, () => lamp.Warmth, v => lamp.Warmth = v, v => v < 0.45f ? "cool" : v > 0.55f ? "warm" : "white");
                c.Button("REMOVE LIGHT", () => { lamps.Set.Lamps.Remove(lamp); lamps.Save(); FillPage(); });
            }
            c.Title("Aircraft");
            string[] modes = { "As recorded", "Always on", "Always off" };
            c.Choice("Aircraft lights", () => modes[Settings.PlaneLights.Value], d => Settings.PlaneLights.Value = (Settings.PlaneLights.Value + d + 3) % 3);
            c.Slider("Cockpit light", 0, 3, () => Settings.CockpitLamp.Value, v => Settings.CockpitLamp.Value = v, v => v < 0.01f ? "off" : v.ToString("0.0"));
        }

        private void SettingsPage(Column c)
        {
            c.Title("Recording");
            c.Toggle("Record head tracking", () => Settings.RecordHead.Value, v => Settings.RecordHead.Value = v, "Saves where you look in the cockpit: TrackIR, OpenTrack, Tobii or mouse");
            c.Toggle("Record every flight", () => Settings.AutoRecord.Value, v => Settings.AutoRecord.Value = v, "Starts by itself when you spawn in an aircraft");
            string[] places = { "Top middle", "Top left", "Top right", "Bottom left", "Bottom right", "Hidden", "Moved by you" };
            c.Choice("REC light", () => places[Settings.RecPlace.Value], d => { Settings.RecPlace.Value = Settings.RecPlace.Value == 6 ? d > 0 ? 0 : 5 : (Settings.RecPlace.Value + d + 6) % 6; PickRecSpot(); });
            c.Button("OPEN RECORDINGS FOLDER", () => { System.IO.Directory.CreateDirectory(Library.Folder); Application.OpenURL("file:///" + Library.Folder.Replace('\\', '/')); });
            c.Title("Playback");
            c.Slider("Skip buttons", 1, 60, () => Settings.SkipSeconds.Value, v => Settings.SkipSeconds.Value = Mathf.RoundToInt(v), v => v.ToString("0") + " s");
            c.Toggle("Sound", () => Settings.Sound.Value, v => Settings.Sound.Value = v, "Engines, guns and explosions (" + Settings.SoundKey.Name + ")");
            c.Slider("Volume", 0, 1, () => Settings.Volume.Value, v => Settings.Volume.Value = v, v => (v * 100).ToString("0") + "%");
            c.Title("Look");
            c.Choice("Colours", () => Theme.Now.Name, d => Settings.Theme.Value = (Settings.Theme.Value + d + Theme.All.Length) % Theme.All.Length);
            c.Choice("Animations", () => Motion.Normal(Settings.Motion.Value), d => Settings.Motion.Value = Motion.Modes[(Array.IndexOf(Motion.Modes, Motion.Normal(Settings.Motion.Value)) + d + 3) % 3]);
            c.Slider("Menu size", 0.7f, 1.5f, () => Settings.UiScale.Value, v => Settings.UiScale.Value = Mathf.Round(v * 20) / 20, v => (v * 100).ToString("0") + "%");
            c.Toggle("Hints", () => Settings.Hints.Value, v => { Settings.Hints.Value = v; if (!v) hintBox.gameObject.SetActive(false); });
            c.Title("About");
            c.Note("R3PLAY " + Plugin.Version + " by EmptiedBankz", 26);
        }

        private void KeysPage(Column c)
        {
            Theme t = Theme.Now;
            c.Note("Click a shortcut, then press the new key. Delete clears it, Escape cancels.");
            void List(bool replay)
            {
                foreach (KeyBind k in Settings.Keys)
                {
                    if (k.ReplayOnly != replay) continue;
                    KeyBind bind = k;
                    RectTransform row = c.Next(38, 4);
                    Kit.Text(row, k.Label, 16, t.Text).rectTransform.Fill(12, 0, 150, 0);
                    Pad pad = Kit.Button(row, bind.Name, () => capture = capture == bind ? null : bind, null, () => capture == bind, 15);
                    ((RectTransform)pad.transform).Pin(1, 0.5f, 0, 0, 136, 34);
                    var face = (TextMeshProUGUI)pad.Face;
                    pad.gameObject.AddComponent<Live>().Tick = () => face.text = capture == bind ? "PRESS A KEY" : bind.Name;
                }
            }
            c.Title("Anywhere"); List(false);
            c.Title("In a replay"); List(true);
            c.Title("Fixed controls in a replay");
            foreach (string[] line in new[]
            {
                new[] { "Look around", "Hold right mouse" }, new[] { "Zoom, or free camera speed", "Mouse wheel" },
                new[] { "Move free camera", "W A S D" }, new[] { "Free camera down / up", "Q / E" },
                new[] { "Move faster", "Shift" }, new[] { "Close panel, bring menus back", "Esc" },
            })
            {
                RectTransform row = c.Next(32, 4);
                Kit.Text(row, line[0], 16, t.Text).rectTransform.Fill(12, 0, 170, 0);
                Kit.Text(row, line[1], 15, t.Text, TextAlignmentOptions.MidlineRight).rectTransform.Fill(250, 0, 12, 0);
            }
            c.Button("RESET ALL KEYS", () => { foreach (KeyBind k in Settings.Keys) k.Entry.Value = (KeyCode)k.Entry.DefaultValue; Say("Shortcuts are back to normal."); Build(); });
        }

        private bool Capturing()
        {
            if (capture == null) return false;
            if (!shown || open != Page.Keys) { capture = null; return false; }
            foreach (KeyCode key in AllKeys)
            {
                if (key == KeyCode.None || key >= KeyCode.Mouse0 || !Input.GetKeyDown(key)) continue;
                KeyBind bind = capture;
                capture = null;
                if (key == KeyCode.Escape) return true;
                if (key == KeyCode.Delete) { bind.Entry.Value = KeyCode.None; return true; }
                KeyBind other = Settings.Clash(bind, key);
                if (other != null) { Say($"{KeyBind.Pretty(key)} is already used for \"{other.Label}\"."); return true; }
                bind.Entry.Value = key;
                Build();
                return true;
            }
            return true;
        }
    }
}
