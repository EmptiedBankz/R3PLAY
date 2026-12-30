using System;
using System.Collections.Generic;
using R3.Core;
using R3.Game;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace R3.Ui
{
    internal sealed class Peg : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IPointerEnterHandler, IPointerExitHandler
    {
        internal RectTransform Area;
        internal Action Click, Drop;
        internal Action<float> Move;
        internal Image Face, Band;
        internal TextMeshProUGUI Label;
        private bool held, moved;
        private Vector2 from;
        public void OnPointerDown(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) { held = true; moved = false; from = e.position; } }
        public void OnDrag(PointerEventData e)
        {
            if (!held || !moved && (e.position - from).magnitude < 5) return;
            moved = true;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Area, e.position, null, out Vector2 at);
            Move(Mathf.Clamp01((at.x - Area.rect.xMin) / Mathf.Max(1, Area.rect.width)));
        }
        public void OnPointerUp(PointerEventData e) { if (!held) return; held = false; if (moved) Drop(); else Click(); }
        public void OnPointerEnter(PointerEventData e) => Plugin.Ui.ShowHint(this, "Click to open, drag to move");
        public void OnPointerExit(PointerEventData e) => Plugin.Ui.HideHint(this);
        private void OnDisable() { held = false; if (Plugin.Ui != null) Plugin.Ui.HideHint(this); }
    }

    internal sealed partial class Interface
    {
        private bool pathTab, videoTab;
        private Clip pickedClip;
        private RailKey pickedKey;
        private readonly HashSet<string> unfolded = new HashSet<string>();
        private readonly List<Peg> pegs = new List<Peg>();
        private RectTransform pegRoot, dotRoot;
        private readonly List<Image> dots = new List<Image>();
        private Image black;
        private TextMeshProUGUI words;
        private static CameraCrew Crew => Stage.Current?.Crew;

        private bool Fold(Column c, string name)
        {
            bool on = unfolded.Contains(name);
            c.Fold(name, on, () => { if (!unfolded.Remove(name)) unfolded.Add(name); FillPage(); });
            return on;
        }

        private void EditPage(Column c)
        {
            if (Crew == null) return;
            c.Buttons(("SCENES", () => { pathTab = videoTab = false; FillPage(); }, () => !pathTab && !videoTab), ("PATH", () => { pathTab = true; videoTab = false; FillPage(); }, () => pathTab), ("VIDEO", () => { pathTab = false; videoTab = true; FillPage(); }, () => videoTab));
            if (videoTab) VideoPage(c); else if (pathTab) PathPage(c); else ScenesPage(c);
            if (videoTab) return;
            TextMeshProUGUI safe = c.Note("", 24);
            safe.gameObject.AddComponent<Live>().Tick = () =>
            {
                string say = Crew == null ? "" : Crew.SaveFailing ? "Not saved! The file cannot be written." : Crew.SavedAt.Length > 0 ? "Saved automatically at " + Crew.SavedAt : "Changes are saved automatically.";
                if (safe.text != say) safe.text = say;
            };
        }

        private void ScenesPage(Column c)
        {
            CameraCrew crew = Crew;
            IReadOnlyList<Clip> clips = crew.Reel.Clips;
            if (clips.Count == 0)
                c.Note("Make a movie in three steps:\n\n1.  Pause at a good moment and choose a camera.\n2.  Add a scene. It saves the camera and speed you see.\n3.  Go further on and add the next one. Then press play.\n\nWhen you like it, open VIDEO to save it as a file.", 170);
            c.Button("ADD SCENE HERE (" + Settings.AddScene.Name + ")", AddScene, "Saves the camera, zoom and speed you see now", true);
            if (clips.Count == 0) return;
            Pad play = c.Button("", TogglePlay, "Plays your scenes one after another (" + Settings.PlayEdit.Name + ")");
            var face = (TextMeshProUGUI)play.Face;
            play.gameObject.AddComponent<Live>().Tick = () => face.text = (Rolling ? "STOP MY EDIT (" : "PLAY MY EDIT (") + Settings.PlayEdit.Name + ")";
            c.Title("Scenes");
            for (int i = 0; i < clips.Count; i++)
            {
                Clip clip = clips[i];
                string text = $"{i + 1}.   {Playhead.Clock(clip.Start)}   " + (clip.Skip ? "Left out" : CameraCrew.ShotNames[clip.Shot] + (clip.Locked ? ", locked on" : "") + (Mathf.Abs(clip.Speed - 1) > 0.01f ? "   " + clip.Speed.ToString("0.##") + "x" : ""));
                Entry(c, text, () => pickedClip == clip, () => PickClip(clip), () => { crew.Reel.Remove(clip); if (pickedClip == clip) pickedClip = null; crew.Refresh(); crew.Save(); FillPage(); }, "Remove this scene");
            }
            int at = pickedClip == null ? -1 : IndexOf(clips, pickedClip);
            if (at < 0) { c.Note("Click a scene to change it. The numbers on the timeline can be dragged.", 44); return; }
            Clip now = pickedClip;
            void Changed() { crew.Refresh(); crew.Save(); }
            c.Title("Scene " + (at + 1));
            c.Toggle("Leave this part out", () => now.Skip, v => { now.Skip = v; Changed(); FillPage(); }, "The movie jumps over it to the next scene");
            if (now.Skip) return;
            c.Slider("Speed", 0.05f, 4, () => now.Speed, v => { now.Speed = Mathf.Abs(v - 1) < 0.06f ? 1 : Mathf.Round(v * 20) / 20; crew.Refresh(); }, v => v.ToString("0.##") + "x", true);
            c.Label("Starts with");
            (string, Action, Func<bool>) Start(string name, Join join) => (name, () => { now.Join = join; Changed(); }, () => now.Join == join);
            c.Buttons(Start("Cut", Join.Cut), Start("Glide", Join.Glide), Start("Fade", Join.Fade));
            c.Choice("Look", () => now.Look < 0 ? "Same as Picture" : Looks.All[now.Look].Name, d => { int n = Looks.All.Length + 1; now.Look = (now.Look + 1 + d + n) % n - 1; if (now.Look > 0) Filters.Unmask(); Changed(); });
            TMP_InputField title = Kit.Input(c.Next(38), now.Title, "Words on screen (optional)");
            ((RectTransform)title.transform).Fill();
            title.onValueChanged.AddListener(text => now.Title = text.Trim());
            title.onEndEdit.AddListener(text => crew.Save());
            c.Button("USE THE VIEW I SEE NOW", () => { crew.Capture(now); Changed(); Say("Scene updated."); FillPage(); }, "Choose another camera or angle first, then press this");
        }

        private void PathPage(Column c)
        {
            CameraCrew crew = Crew;
            Rail rail = crew.Rail;
            if (rail.Keys.Count == 0)
                c.Note("Fly the camera along points you place:\n\n1.  Pause, press 1 and move the camera where you want it.\n2.  Add a point.\n3.  Go to a later moment, move the camera, add another.", 130);
            c.Button("ADD POINT HERE (" + Settings.AddRail.Name + ")", AddPoint, "Saves where the camera is now", true);
            if (rail.Keys.Count == 0) return;
            c.Button("WATCH THE PATH", () => { crew.Pick(Shoot.Path); Head.Reverse = false; Head.Jump(rail.Keys[0].Time); Head.Playing = true; }, "Plays from the first point through the Path camera");
            Actor aim = crew.Target;
            if (aim != null || rail.Aim >= 0) c.Toggle("Keep the unit in the middle", () => rail.Aim >= 0, v => { rail.Aim = v ? crew.TargetId : -1; crew.Save(); }, "The camera always looks at the unit you follow");
            c.Title("Points");
            for (int i = 0; i < rail.Keys.Count; i++)
            {
                RailKey key = rail.Keys[i];
                string text = $"{i + 1}.   {Playhead.Clock(key.Time)}   {HoldNames[(int)key.Hold]}";
                Entry(c, text, () => pickedKey == key, () => PickKey(key), () => { rail.Remove(key); if (pickedKey == key) pickedKey = null; crew.Save(); FillPage(); }, "Remove this point");
            }
            int at = pickedKey == null ? -1 : IndexOf(rail.Keys, pickedKey);
            if (at < 0) { c.Note("Click a point to change it. The numbers on the timeline can be dragged.", 44); return; }
            RailKey now = pickedKey;
            c.Title("Point " + (at + 1));
            c.Label("Moves with the unit");
            (string, Action, Func<bool>) Held(Hold hold) => (HoldNames[(int)hold], () => { crew.Rehang(now, hold); FillPage(); }, () => now.Hold == hold);
            c.Buttons(Held(Hold.World), Held(Hold.Follow), Held(Hold.Locked));
            c.Note(now.Hold == Hold.World ? "Stays at one place in the world." : now.Hold == Hold.Follow ? "Travels along with the unit and stays level." : "Fixed to the unit: turns and rolls with it.", 24);
            c.Label("Camera here");
            (string, Action, Func<bool>) Passing(string name, Pass pass) => (name, () => { now.Pass = pass; crew.Save(); }, () => now.Pass == pass);
            c.Buttons(Passing("Flows on", Pass.Smooth), Passing("Stops", Pass.Stop), Passing("Even speed", Pass.Even));
            c.Slider("Zoom", 5, 110, () => now.Fov, v => now.Fov = Mathf.Round(v), v => v.ToString("0") + "\u00b0");
            c.Button("USE THE VIEW I SEE NOW", () => { crew.Frame(now, now.Hold, now.Actor >= 0 ? now.Actor : crew.TargetId); crew.Save(); Say("Point updated."); FillPage(); }, "Move the free camera (1) first, then press this");
        }

        private static readonly string[] HoldNames = { "In place", "Follows", "Locked on" };

        private static int IndexOf<T>(IReadOnlyList<T> list, T item) where T : class
        {
            for (int i = 0; i < list.Count; i++) if (list[i] == item) return i;
            return -1;
        }

        private static void Entry(Column c, string text, Func<bool> lit, Action click, Action remove, string hint)
        {
            RectTransform row = c.Next(36, 4);
            Pad pad = Kit.Button(row, text, click, null, lit, 15);
            ((RectTransform)pad.transform).Fill(0, 0, 46, 0);
            ((TextMeshProUGUI)pad.Face).alignment = TextAlignmentOptions.MidlineLeft;
            ((RectTransform)Kit.IconButton(row, Icon.Close, remove, hint, null, 16).transform).Pin(1, 0.5f, 0, 0, 40, 36);
        }

        private void PickClip(Clip clip)
        {
            pickedClip = pickedClip == clip ? null : clip;
            if (pickedClip != null) Crew.ShowClip(clip);
            FillPage();
        }

        private void PickKey(RailKey key)
        {
            pickedKey = pickedKey == key ? null : key;
            if (pickedKey != null) { Crew.Pick(Shoot.Path); Head.Playing = false; Head.Jump(key.Time); }
            FillPage();
        }

        private static bool Rolling => Crew != null && Crew.Reeling && Head.Playing;

        private void TogglePlay()
        {
            toastUntil = 0;
            if (Rolling) Crew.StopReel(); else Crew.PlayReel();
        }

        private void AddScene()
        {
            pickedClip = Crew.AddClip();
            Say($"Scene {IndexOf(Crew.Reel.Clips, pickedClip) + 1} starts at {Playhead.Clock(pickedClip.Start)}.");
            pathTab = videoTab = false;
            if (open == Page.Edit && shown) FillPage();
        }

        private void AddPoint()
        {
            pickedKey = Crew.AddKey();
            Say($"Path point {IndexOf(Crew.Rail.Keys, pickedKey) + 1} saved at {Playhead.Clock(pickedKey.Time)}.");
            pathTab = true; videoTab = false;
            if (open == Page.Edit && shown) FillPage();
        }

        private void UpdatePegs()
        {
            CameraCrew crew = Crew;
            bool on = crew != null && open == Page.Edit && Head.Length > 0;
            int count = !on ? 0 : pathTab ? crew.Rail.Keys.Count : crew.Reel.Clips.Count;
            Theme t = Theme.Now;
            while (pegs.Count < count)
            {
                Image band = Kit.Box("Band", pegRoot, t.Accent, 0, false);
                band.transform.SetAsFirstSibling();
                Image face = Kit.Box("Peg", pegRoot, t.Button, 4);
                var peg = face.gameObject.AddComponent<Peg>();
                peg.Area = pegRoot; peg.Face = face; peg.Band = band;
                peg.Label = Kit.Text(face.transform, "", 12, t.Text, TextAlignmentOptions.Midline, true);
                int index = pegs.Count;
                peg.Click = () => { if (pathTab) PickKey(Crew.Rail.Keys[index]); else PickClip(Crew.Reel.Clips[index]); };
                RailKey key = null; Clip clip = null;
                peg.Move = x =>
                {
                    if (pathTab) { if (key == null) pickedKey = key = Crew.Rail.Keys[index]; Crew.Rail.Move(key, x * Head.Length); }
                    else { if (clip == null) pickedClip = clip = Crew.Reel.Clips[index]; Crew.Reel.Move(clip, x * Head.Length); Crew.Refresh(); }
                };
                peg.Drop = () => { key = null; clip = null; Crew.Save(); FillPage(); };
                pegs.Add(peg);
            }
            for (int i = 0; i < pegs.Count; i++)
            {
                Peg peg = pegs[i];
                bool used = i < count;
                if (peg.gameObject.activeSelf != used) peg.gameObject.SetActive(used);
                bool banded = used && !pathTab;
                if (peg.Band.enabled != banded) peg.Band.enabled = banded;
                if (!used) continue;
                Clip clip = pathTab ? null : crew.Reel.Clips[i];
                float at = (clip?.Start ?? crew.Rail.Keys[i].Time) / Head.Length;
                bool picked = pathTab ? crew.Rail.Keys[i] == pickedKey : clip == pickedClip;
                peg.Face.color = picked ? t.Accent : Color.Lerp(t.Button, t.Text, 0.12f);
                peg.Label.color = picked ? t.OnAccent : t.Text;
                peg.Label.text = (i + 1).ToString();
                RectTransform r = peg.Face.rectTransform;
                r.anchorMin = r.anchorMax = new Vector2(Mathf.Clamp01(at), 0); r.pivot = new Vector2(0.5f, 0); r.sizeDelta = new Vector2(22, 16); r.anchoredPosition = Vector2.zero;
                if (clip == null) continue;
                float end = i + 1 < count ? crew.Reel.Clips[i + 1].Start / Head.Length : 1;
                RectTransform b = peg.Band.rectTransform;
                b.anchorMin = new Vector2(Mathf.Clamp01(at), 0); b.anchorMax = new Vector2(Mathf.Clamp01(end), 0); b.pivot = new Vector2(0.5f, 0);
                b.offsetMin = new Vector2(1, 6); b.offsetMax = new Vector2(-1, 10);
                peg.Band.color = clip.Skip ? new Color(t.Text.r, t.Text.g, t.Text.b, 0.12f) : new Color(t.Accent.r, t.Accent.g, t.Accent.b, picked ? 0.9f : 0.45f);
            }
        }

        private void BuildMovie(RectTransform parent)
        {
            dots.Clear();
            dotRoot = Kit.Rect("Path", parent).Fill();
            words = Kit.Text(parent, "", 54, Color.white, TextAlignmentOptions.Midline, true);
            words.rectTransform.anchorMin = new Vector2(0.05f, 0.16f); words.rectTransform.anchorMax = new Vector2(0.95f, 0.32f);
            words.rectTransform.offsetMin = words.rectTransform.offsetMax = Vector2.zero;
            words.enableAutoSizing = true; words.fontSizeMin = 18; words.fontSizeMax = 54; words.characterSpacing = 4;
            black = Kit.Box("Fade", parent, Color.clear, 0, false);
            black.rectTransform.Fill();
            words.transform.SetAsLastSibling();
        }

        private void UpdateMovie(bool replay)
        {
            CameraCrew crew = Crew;
            float dark = 0, strength = 0; string text = "";
            if (replay && crew != null && crew.Reeling)
            {
                if (Head.Playing) dark = crew.Reel.Black(Head.Time);
                text = crew.Reel.Words(Head.Time, out strength);
                if (!Head.Playing && text.Length > 0) strength = 1;
            }
            black.enabled = dark > 0.002f; black.color = new Color(0, 0, 0, dark);
            bool say = text.Length > 0 && strength > 0.002f;
            if (words.gameObject.activeSelf != say) words.gameObject.SetActive(say);
            if (say) { words.text = text; words.color = new Color(1, 1, 1, strength); }
        }

        private void UpdateDots(bool on)
        {
            CameraCrew crew = Crew;
            CameraStateManager cam = SceneSingleton<CameraStateManager>.i;
            on &= crew != null && cam != null && open == Page.Edit && pathTab && crew.Shot != Shoot.Path && !crew.Reeling && crew.Rail.Keys.Count > 0;
            int used = 0;
            if (on)
            {
                IReadOnlyList<RailKey> keys = crew.Rail.Keys;
                void Dot(Vec at, float size, Color colour)
                {
                    Vector3 view = cam.mainCamera.WorldToViewportPoint(Game.Convert.ToLocal(at));
                    if (view.z <= 0 || view.x < 0 || view.x > 1 || view.y < 0 || view.y > 1) return;
                    if (used == dots.Count) dots.Add(Kit.Box("Dot", dotRoot, Color.white, 0, false));
                    Image dot = dots[used++];
                    if (!dot.gameObject.activeSelf) dot.gameObject.SetActive(true);
                    dot.color = colour;
                    RectTransform r = dot.rectTransform;
                    r.anchorMin = r.anchorMax = view; r.pivot = new Vector2(0.5f, 0.5f); r.sizeDelta = new Vector2(size, size); r.anchoredPosition = Vector2.zero;
                    r.localRotation = Quaternion.Euler(0, 0, 45);
                }
                Color line = Theme.Now.Accent; line.a = 0.75f;
                float first = keys[0].Time, span = keys[keys.Count - 1].Time - first;
                if (keys.Count > 1) for (int i = 0; i <= 60; i++) if (crew.Rail.At(first + span * i / 60, crew.Where, out RailView v)) Dot(v.Position, 5, line);
                foreach (RailKey key in keys) Dot(Rail.Place(key, crew.Where).Position, key == pickedKey ? 18 : 12, key == pickedKey ? Theme.Now.Accent : Color.white);
            }
            for (int i = used; i < dots.Count; i++) if (dots[i].gameObject.activeSelf) dots[i].gameObject.SetActive(false);
        }
    }
}
