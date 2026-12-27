using System;
using System.Collections.Generic;
using R3.Core;
using R3.Game;
using TMPro;
using UnityEngine;
using Pose = R3.Core.Pose;
using UnityEngine.UI;

namespace R3.Ui
{
    internal sealed partial class Interface
    {
        private readonly List<TextMeshProUGUI> tags = new List<TextMeshProUGUI>();
        private Image barTop, barBottom;
        private RectTransform guides, tagRoot;

        private void BuildDeck()
        {
            Theme t = Theme.Now;
            RectTransform bar = Kit.Box("Deck", root, t.Panel, 0).rectTransform;
            bar.anchorMin = Vector2.zero; bar.anchorMax = new Vector2(1, 0); bar.pivot = new Vector2(0.5f, 0);
            bar.offsetMin = Vector2.zero; bar.offsetMax = new Vector2(0, DeckHeight);
            deck = Slide.On(bar, new Vector2(0, -DeckHeight));
            Timeline(bar);

            RectTransform row = Kit.Rect("Buttons", bar).Row(76, 50, 24, 24);
            TextMeshProUGUI clock = Kit.Text(row, "", 26, t.Text, TextAlignmentOptions.MidlineLeft, true);
            clock.rectTransform.Pin(0, 0.5f, 0, 0, 120, 44);
            TextMeshProUGUI total = Kit.Text(row, "", 16, t.Dim);
            total.rectTransform.Pin(0, 0.5f, 100, -3, 90, 30);
            Place(Kit.IconButton(row, Icon.Minus, () => Head.StepSpeed(-1), "Slower (" + Settings.Slower.Name + ")", null, 18), 0, 200, 38);
            TextMeshProUGUI speed = Kit.Text(row, "", 18, t.Accent, TextAlignmentOptions.Midline, true);
            speed.rectTransform.Pin(0, 0.5f, 242, 0, 76, 40);
            Place(Kit.IconButton(row, Icon.Plus, () => Head.StepSpeed(1), "Faster (" + Settings.Faster.Name + ")", null, 18), 0, 322, 38);

            Place(Kit.IconButton(row, Icon.SkipBack, () => Head.Skip(-Settings.SkipSeconds.Value), "Skip back (" + Settings.Back.Name + ")"), 0.5f, -148, 48);
            Place(Kit.IconButton(row, Icon.FrameBack, () => Frame(-1), "One frame back (" + Settings.FrameBack.Name + ")"), 0.5f, -92, 48);
            Pad play = Kit.IconButton(row, Icon.Play, () => { Head.Reverse = false; Head.Toggle(); }, "Play or pause (" + Settings.Play.Name + ")", null, 34, true);
            Place(play, 0.5f, 0, 112);
            Place(Kit.IconButton(row, Icon.FrameNext, () => Frame(1), "One frame forward (" + Settings.FrameForward.Name + ")"), 0.5f, 92, 48);
            Place(Kit.IconButton(row, Icon.SkipForward, () => Head.Skip(Settings.SkipSeconds.Value), "Skip forward (" + Settings.Forward.Name + ")"), 0.5f, 148, 48);

            exitPad = Kit.Button(row, "EXIT", Exit, "Back to the main menu", () => Time.unscaledTime < exitUntil, 16);
            Place(exitPad, 1, 0, 110);
            Place(Kit.IconButton(row, Icon.Loop, () => { if (Head.LoopFrom.HasValue || Head.LoopTo.HasValue) Head.ClearLoop(); else Say("Set a loop start and end first."); },
                "Clear loop (" + Settings.LoopOff.Name + ")", () => Head.Looping), 1, -124, 44);
            Place(Kit.IconButton(row, Icon.MarkOut, () => Head.MarkOut(), "Loop end (" + Settings.LoopOut.Name + ")", () => Head.LoopTo.HasValue), 1, -172, 44);
            Place(Kit.IconButton(row, Icon.MarkIn, () => Head.MarkIn(), "Loop start (" + Settings.LoopIn.Name + ")", () => Head.LoopFrom.HasValue), 1, -220, 44);
            Pad shot = Kit.Button(row, "", () => Go(open == Page.Camera ? Page.None : Page.Camera), "Choose the camera and who it follows", null, 16);
            Place(shot, 1, -276, 330);
            var shotText = (TextMeshProUGUI)shot.Face;
            var playFace = (Image)play.Face;
            row.gameObject.AddComponent<Live>().Tick = () =>
            {
                if (!Replaying) return;
                clock.text = Playhead.Clock(Head.Time);
                total.text = "/ " + Playhead.Clock(Head.Length);
                speed.text = (Head.Reverse ? "-" : "") + Head.Speed.ToString("0.##") + "x";
                playFace.sprite = Art.Icon(Head.Playing ? Icon.Pause : Icon.Play);
                CameraCrew crew = Stage.Current.Crew;
                string name = crew.Shot == Shoot.Auto ? "Director: " + crew.Now : crew.Now;
                shotText.text = (crew.Now == "Free" || crew.Now == "Path" ? name : name + "  |  " + (crew.Filmed?.Name ?? "nobody")).ToUpperInvariant();
                ((TextMeshProUGUI)exitPad.Face).text = Time.unscaledTime < exitUntil ? "SURE?" : "EXIT";
            };
        }

        private static Playhead Head => Stage.Current?.Head ?? idle;
        private static readonly Playhead idle = new Playhead(0);
        private static void Place(Pad pad, float side, float x, float width) => ((RectTransform)pad.transform).Pin(side, 0.5f, x, 0, width, 44);

        private void Exit()
        {
            if (Time.unscaledTime < exitUntil) { exitUntil = 0; Stage.Close(); }
            else exitUntil = Time.unscaledTime + 3;
        }

        private void Timeline(RectTransform bar)
        {
            Theme t = Theme.Now;
            Image grab = Kit.Box("Timeline", bar, Color.clear, 0);
            RectTransform area = grab.rectTransform.Row(14, 52, 24, 24);
            Kit.Box("Back", area, t.Button, 0, false).rectTransform.Fill(0, 18, 0, 18);
            Image loop = Kit.Box("Loop", area, new Color(t.Accent.r, t.Accent.g, t.Accent.b, 0.28f), 0, false);
            Image done = Kit.Box("Done", area, t.Accent, 0, false);
            RectTransform ticks = Kit.Rect("Ticks", area).Fill();
            Image needle = Kit.Box("Needle", area, t.Text, 0, false);
            Image ghost = Kit.Box("Ghost", area, new Color(t.Text.r, t.Text.g, t.Text.b, 0.5f), 0, false);
            Image tip = Kit.Box("Tip", area, t.Panel, 6, false);
            TextMeshProUGUI tipText = Kit.Text(tip.transform, "", 15, t.Text, TextAlignmentOptions.Midline, true);
            var drag = grab.gameObject.AddComponent<Drag>();
            bool resume = false, dragging = false;
            float jumpAt = 0;
            drag.Move = x =>
            {
                if (!dragging) { dragging = true; resume = Head.Playing; Head.Playing = false; }
                if (Time.unscaledTime < jumpAt) return;
                jumpAt = Time.unscaledTime + 0.03f;
                Head.Jump(x * Head.Length);
            };
            drag.Drop = () => { dragging = false; Head.Jump(drag.At(Input.mousePosition) * Head.Length); Head.Playing = resume; };
            Stage drawn = null;
            void Span(Image image, float from, float to, float inset)
            {
                RectTransform r = image.rectTransform;
                r.anchorMin = new Vector2(from, 0); r.anchorMax = new Vector2(to, 1); r.offsetMin = new Vector2(0, inset); r.offsetMax = new Vector2(0, -inset);
            }
            void Line(Image image, float at, float width, float inset)
            { Span(image, at, at, inset); image.rectTransform.sizeDelta = new Vector2(width, -inset * 2); }
            area.gameObject.AddComponent<Live>().Tick = () =>
            {
                Stage stage = Stage.Current;
                if (stage == null || stage.Head.Length <= 0) return;
                float length = stage.Head.Length;
                if (drawn != stage) { drawn = stage; Ticks(ticks, stage.Tape); }
                float now = stage.Head.Time / length;
                Span(done, 0, now, 18); Line(needle, now, 4, 8);
                Playhead h = stage.Head;
                bool marked = h.LoopFrom.HasValue || h.LoopTo.HasValue;
                loop.enabled = marked;
                if (marked) Span(loop, (h.LoopFrom ?? 0) / length, (h.LoopTo ?? length) / length, 10);
                bool over = drag.Over || drag.Held;
                if (ghost.enabled != over) { ghost.enabled = over; tip.gameObject.SetActive(over); }
                if (!over) return;
                float at = drag.At(Input.mousePosition);
                Line(ghost, at, 2, 8);
                tipText.text = Playhead.Clock(at * length) + Near(stage.Tape, at * length, length * 0.006f + 0.3f);
                RectTransform r = tip.rectTransform;
                float width = tipText.GetPreferredValues(tipText.text).x + 24, half = width / 2 / Mathf.Max(1, area.rect.width);
                r.anchorMin = r.anchorMax = new Vector2(Mathf.Clamp(at, half, 1 - half), 1); r.pivot = new Vector2(0.5f, 0);
                r.anchoredPosition = new Vector2(0, 18); r.sizeDelta = new Vector2(width, 32);
            };
            ghost.enabled = false; tip.gameObject.SetActive(false);
        }

        private static string Near(Tape tape, float time, float reach)
        {
            string found = ""; float best = reach; int bestRank = -1;
            for (int i = tape.MomentAfter(time - reach); i < tape.Moments.Count && tape.Moments[i].Time <= time + reach; i++)
            {
                Moment m = tape.Moments[i];
                int rank = m.Kind == MomentKind.Marker ? 3 : m.Kind == MomentKind.Lost ? 2 : m.Kind == MomentKind.Launch ? 1 : 0;
                float off = Mathf.Abs(m.Time - time);
                if (rank < bestRank || rank == bestRank && off >= best) continue;
                best = off; bestRank = rank;
                found = "   " + (rank == 3 ? "Marker" : rank == 2 ? "Lost: " + m.Text : rank == 1 ? "Launch: " + m.Text : "Explosion");
            }
            return found;
        }

        private static void Ticks(RectTransform parent, Tape tape)
        {
            for (int i = parent.childCount - 1; i >= 0; i--) Destroy(parent.GetChild(i).gameObject);
            Theme t = Theme.Now;
            var used = new HashSet<int>();
            foreach (MomentKind kind in new[] { MomentKind.Marker, MomentKind.Lost, MomentKind.Launch })
                foreach (Moment m in tape.Moments)
                {
                    if (m.Kind != kind || used.Count > 400) continue;
                    float at = m.Time / tape.Length;
                    if (!used.Add(Mathf.RoundToInt(at * 600))) continue;
                    Color colour = kind == MomentKind.Marker ? t.Accent : kind == MomentKind.Lost ? new Color(1, 0.3f, 0.3f) : t.Dim;
                    Image tick = Kit.Box("Tick", parent, colour, 0, false);
                    RectTransform r = tick.rectTransform;
                    r.anchorMin = r.anchorMax = new Vector2(at, 0.5f); r.sizeDelta = new Vector2(3, kind == MomentKind.Launch ? 8 : 14); r.anchoredPosition = new Vector2(0, kind == MomentKind.Launch ? -14 : 17);
                }
        }

        private void BuildData()
        {
            Theme t = Theme.Now;
            Image box = Kit.Box("Flight data", root, t.Panel, 10, false);
            box.rectTransform.Pin(0, 0, 24, 24, 540, 64);
            dataBox = Slide.On(box.rectTransform, Vector2.zero);
            TextMeshProUGUI name = Kit.Text(box.transform, "", 15, t.Accent, TextAlignmentOptions.MidlineLeft, true);
            name.rectTransform.Row(6, 22, 16, 16);
            dataText = Kit.Text(box.transform, "", 19, t.Text, TextAlignmentOptions.MidlineLeft, true);
            dataText.rectTransform.Row(29, 28, 16, 10);
            float next = 0;
            box.gameObject.AddComponent<Live>().Tick = () =>
            {
                if (Time.unscaledTime < next || !Replaying) return;
                next = Time.unscaledTime + 0.1f;
                Actor a = Stage.Current.Crew.Filmed;
                float time = Head.Time;
                if (a == null || !a.Present(time) || a.Body.Count == 0) { name.text = a?.Name ?? ""; dataText.text = "Not on the field at this moment"; return; }
                Pose pose = a.Body.At(time, true);
                Vector3 v = a.Body.Velocity(time).Unity();
                Vector3 pull = (a.Body.Velocity(time + 0.2f) - a.Body.Velocity(time - 0.2f)).Unity() / 0.4f + Vector3.up * 9.81f;
                Quaternion facing = pose.Rotation.Unity();
                float heading = facing.eulerAngles.y;
                name.text = a.Name + (a.Side.Length > 0 ? "  -  " + a.Side : "");
                dataText.text = $"{UnitConverter.SpeedReading(v.magnitude)}    ALT {UnitConverter.AltitudeReading(pose.Position.Y)}    HDG {heading:000}"
                    + (a.Kind == ActorKind.Aircraft || a.Kind == ActorKind.Missile ? $"    {Vector3.Dot(pull, facing * Vector3.up) / 9.81f:0.0} G" : "");
            };
        }

        private void BuildFrame(RectTransform parent)
        {
            barTop = Kit.Box("Bar", parent, Color.black, 0, false); barBottom = Kit.Box("Bar", parent, Color.black, 0, false);
            guides = Kit.Rect("Guides", parent).Fill();
            for (int i = 1; i < 3; i++)
            {
                RectTransform v = Kit.Box("Guide", guides, new Color(1, 1, 1, 0.35f), 0, false).rectTransform, h = Kit.Box("Guide", guides, new Color(1, 1, 1, 0.35f), 0, false).rectTransform;
                v.anchorMin = new Vector2(i / 3f, 0); v.anchorMax = new Vector2(i / 3f, 1); v.sizeDelta = new Vector2(1.5f, 0);
                h.anchorMin = new Vector2(0, i / 3f); h.anchorMax = new Vector2(1, i / 3f); h.sizeDelta = new Vector2(0, 1.5f);
            }
        }

        private void UpdateFrame(bool replay)
        {
            Rect area = root.rect;
            float height = replay && Settings.Bars.Value > 0.1f ? Mathf.Max(0, (area.height - area.width / Mathf.Max(1, Settings.Bars.Value)) / 2) : 0;
            barTop.enabled = barBottom.enabled = height > 0;
            barTop.rectTransform.Row(0, height);
            RectTransform b = barBottom.rectTransform;
            b.anchorMin = Vector2.zero; b.anchorMax = new Vector2(1, 0); b.pivot = new Vector2(0.5f, 0); b.offsetMin = Vector2.zero; b.offsetMax = new Vector2(0, height);
            guides.offsetMin = new Vector2(0, height); guides.offsetMax = new Vector2(0, -height);
            bool lines = replay && shown && !hidden && Settings.Thirds.Value;
            if (guides.gameObject.activeSelf != lines) guides.gameObject.SetActive(lines);
        }

        private void BuildTags(RectTransform parent) { tags.Clear(); tagRoot = Kit.Rect("Tags", parent).Fill(); }

        private void UpdateTags(bool on)
        {
            int used = 0;
            CameraStateManager cam = SceneSingleton<CameraStateManager>.i;
            if (on && cam != null)
            {
                string home = null;
                foreach (Actor a in Stage.Current.Cast) if (a.Own) { home = a.Side; break; }
                foreach (Puppet p in Stage.Current.Puppets.Values)
                {
                    ActorKind kind = p.Actor.Kind;
                    if (used >= 60 || !p.Visible || p.Inside || kind == ActorKind.Building || kind == ActorKind.Other) continue;
                    float far = Vector3.Distance(p.Root.position, cam.transform.position);
                    if (far > (kind == ActorKind.Aircraft ? 40000 : 12000)) continue;
                    Vector3 at = cam.mainCamera.WorldToViewportPoint(p.Root.position + Vector3.up * p.Radius * 0.4f);
                    if (at.z <= 0 || at.x < 0 || at.x > 1 || at.y < 0 || at.y > 1) continue;
                    if (used == tags.Count) tags.Add(Kit.Text(tagRoot, "", 14, Color.white, TextAlignmentOptions.Bottom, true));
                    TextMeshProUGUI tag = tags[used++];
                    if (!tag.gameObject.activeSelf) tag.gameObject.SetActive(true);
                    tag.text = p.Actor.Name + "  " + UnitConverter.DistanceReading(far);
                    tag.color = home == null || p.Actor.Side.Length == 0 ? Color.white : p.Actor.Side == home ? new Color(0.45f, 0.8f, 1) : new Color(1, 0.45f, 0.4f);
                    RectTransform r = tag.rectTransform;
                    r.anchorMin = r.anchorMax = at; r.pivot = new Vector2(0.5f, 0); r.sizeDelta = new Vector2(320, 20); r.anchoredPosition = new Vector2(0, 6);
                }
            }
            for (int i = used; i < tags.Count; i++) if (tags[i].gameObject.activeSelf) tags[i].gameObject.SetActive(false);
        }
    }
}
