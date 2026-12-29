using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace R3.Ui
{
    internal sealed class Theme
    {
        internal string Name;
        internal Color Accent, OnAccent, Panel, Button, Text, Dim;
        private static Color Hex(int v, float a = 1) => new Color((v >> 16 & 255) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f, a);
        private static Theme Make(string name, int accent, int onAccent, int panel, int button, int text) => new Theme
        { Name = name, Accent = Hex(accent), OnAccent = Hex(onAccent), Panel = Hex(panel, 0.96f), Button = Hex(button), Text = Hex(text), Dim = Color.Lerp(Hex(text), Hex(panel), 0.42f) };
        internal static readonly Theme[] All =
        {
            Make("R3PLAY", 0xFF6A2B, 0x140A05, 0x0C0D10, 0x2A2D33, 0xF2EFEA),
            Make("Crimson", 0xE5384F, 0xFFFFFF, 0x110B0D, 0x33252A, 0xF5ECEE),
            Make("Ice", 0x58C7F3, 0x04151D, 0x0A1015, 0x22303A, 0xE9F4F9),
            Make("Violet", 0x9D7BFF, 0x0E0820, 0x0E0C15, 0x2C2840, 0xF0EDFA),
            Make("Gold", 0xF2B63C, 0x1A1204, 0x100E0A, 0x342F25, 0xF6F1E4),
            Make("Mono", 0xE8E8E8, 0x101010, 0x0B0B0B, 0x2B2B2B, 0xF2F2F2),
        };
        internal static Theme Now => All[Mathf.Clamp(Settings.Theme.Value, 0, All.Length - 1)];
    }

    internal sealed class Live : MonoBehaviour
    {
        internal Action Tick;
        private void Update() => Tick?.Invoke();
    }

    internal sealed class Pad : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        internal Action Click;
        internal Func<bool> Lit;
        internal Image Surface;
        internal Graphic Face;
        internal string Hint;
        internal Color Rest, On, FaceRest, FaceOn;
        private bool over, down;
        private float glow, lit = -1;

        public void OnPointerEnter(PointerEventData e) { over = true; if (!string.IsNullOrEmpty(Hint)) Plugin.Ui.ShowHint(this, Hint); }
        public void OnPointerExit(PointerEventData e) { over = down = false; Plugin.Ui.HideHint(this); }
        public void OnPointerDown(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) down = true; }
        public void OnPointerUp(PointerEventData e) => down = false;
        public void OnPointerClick(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left && !e.dragging) Click?.Invoke(); }
        private void OnDisable() { over = down = false; if (Plugin.Ui != null) Plugin.Ui.HideHint(this); }

        private void Update()
        {
            float delta = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            float want = Lit != null && Lit() ? 1 : 0;
            lit = lit < 0 ? want : Motion.Approach(lit, want, delta, 0.2f);
            glow = Motion.Approach(glow, down ? 0.35f : over ? 0.18f : 0, delta, 0.14f);
            Color back = Color.Lerp(Rest, On, lit);
            Surface.color = Color.Lerp(back, new Color(1, 1, 1, Mathf.Max(back.a, glow)), glow);
            if (Face != null) Face.color = Color.Lerp(FaceRest, FaceOn, lit);
        }
    }

    internal sealed class Drag : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IPointerEnterHandler, IPointerExitHandler
    {
        internal Action<float> Move;
        internal Action Drop;
        internal bool Held { get; private set; }
        internal bool Over { get; private set; }
        public void OnPointerDown(PointerEventData e) { if (e.button != PointerEventData.InputButton.Left) return; Held = true; Move?.Invoke(At(e.position)); }
        public void OnDrag(PointerEventData e) { if (Held) Move?.Invoke(At(e.position)); }
        public void OnPointerUp(PointerEventData e) { if (Held) { Held = false; Drop?.Invoke(); } }
        public void OnPointerEnter(PointerEventData e) => Over = true;
        public void OnPointerExit(PointerEventData e) => Over = false;
        private void OnDisable() => Held = Over = false;
        internal float At(Vector2 screen)
        {
            var rect = (RectTransform)transform;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screen, null, out Vector2 local);
            return rect.rect.width <= 0 ? 0 : Mathf.Clamp01((local.x - rect.rect.xMin) / rect.rect.width);
        }
    }

    internal sealed class Grab : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IPointerEnterHandler, IPointerExitHandler
    {
        internal Action<Vector2> Move;
        internal Action Drop;
        private bool held, moved;
        private Vector2 offset;
        public void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            held = true; moved = false; offset = ((RectTransform)transform).anchoredPosition - Local(e.position);
        }
        public void OnDrag(PointerEventData e) { if (held) { moved = true; Move(Local(e.position) + offset); } }
        public void OnPointerUp(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) End(); }
        public void OnPointerEnter(PointerEventData e) => Plugin.Ui.ShowHint(this, "Drag to move");
        public void OnPointerExit(PointerEventData e) => Plugin.Ui.HideHint(this);
        private void OnDisable() { End(); if (Plugin.Ui != null) Plugin.Ui.HideHint(this); }
        private void End() { if (held && moved) Drop(); held = moved = false; }
        private Vector2 Local(Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform.parent, screen, null, out Vector2 local);
            return local;
        }
    }

    internal sealed class Slide : MonoBehaviour
    {
        internal bool Shown;
        internal Vector2 Rest, Away;
        private CanvasGroup group;
        private float at;
        internal static Slide On(RectTransform rect, Vector2 away)
        {
            var slide = rect.gameObject.AddComponent<Slide>();
            slide.group = rect.gameObject.AddComponent<CanvasGroup>();
            slide.Rest = rect.anchoredPosition; slide.Away = away; slide.Apply();
            return slide;
        }
        internal void Tick()
        {
            float before = at;
            at = Motion.Approach(at, Shown ? 1 : 0, Mathf.Min(0.05f, Time.unscaledDeltaTime), 0.3f);
            if (before != at) Apply();
        }
        internal void Settle(Vector2 rest) { if (Rest != rest) { Rest = rest; Apply(); } }
        internal void Snap() { at = Shown ? 1 : 0; Apply(); }
        private void Apply()
        {
            ((RectTransform)transform).anchoredPosition = Rest + Away * (1 - at);
            group.alpha = at;
            group.interactable = group.blocksRaycasts = Shown;
            if (gameObject.activeSelf != at > 0.001f) gameObject.SetActive(at > 0.001f);
        }
    }

    internal static class Kit
    {
        private static TMP_FontAsset font;
        private static Theme T => Theme.Now;

        private static TMP_FontAsset Font
        {
            get
            {
                if (font != null) return font;
                font = TMP_Settings.defaultFontAsset;
                if (font == null) foreach (TMP_FontAsset any in Resources.FindObjectsOfTypeAll<TMP_FontAsset>()) { font = any; break; }
                return font;
            }
        }

        internal static RectTransform Rect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.gameObject.layer = 5;
            rect.SetParent(parent, false);
            return rect;
        }

        internal static RectTransform Fill(this RectTransform r, float left = 0, float top = 0, float right = 0, float bottom = 0)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.pivot = new Vector2(0.5f, 0.5f);
            r.offsetMin = new Vector2(left, bottom); r.offsetMax = new Vector2(-right, -top);
            return r;
        }

        internal static RectTransform Pin(this RectTransform r, float ax, float ay, float x, float y, float width, float height)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(ax, ay);
            r.anchoredPosition = new Vector2(x, y); r.sizeDelta = new Vector2(width, height);
            return r;
        }

        internal static RectTransform Row(this RectTransform r, float y, float height, float left = 0, float right = 0)
        {
            r.anchorMin = new Vector2(0, 1); r.anchorMax = Vector2.one; r.pivot = new Vector2(0.5f, 1);
            r.offsetMin = new Vector2(left, -y - height); r.offsetMax = new Vector2(-right, -y);
            return r;
        }

        internal static Image Box(string name, Transform parent, Color colour, float cut = 8, bool solid = true)
        {
            var image = Rect(name, parent).gameObject.AddComponent<Image>();
            if (cut > 0) Art.Round(image, cut);
            image.color = colour; image.raycastTarget = solid;
            return image;
        }

        internal static TextMeshProUGUI Text(Transform parent, string text, float size, Color colour, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, bool bold = false)
        {
            var label = Rect("Text", parent).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = Font; label.fontSize = size; label.color = colour; label.alignment = align;
            label.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            label.raycastTarget = false; label.textWrappingMode = TextWrappingModes.NoWrap; label.overflowMode = TextOverflowModes.Truncate;
            label.richText = false; label.text = text;
            label.rectTransform.Fill();
            return label;
        }

        internal static Pad Button(Transform parent, string text, Action click, string hint = null, Func<bool> lit = null, float size = 17, bool strong = false)
        {
            Image box = Box("Button " + text, parent, T.Button);
            TextMeshProUGUI label = Text(box.transform, text, size, T.Text, TextAlignmentOptions.Midline, true);
            label.rectTransform.Fill(8, 0, 8, 0);
            return Press(box, label, click, hint, lit, strong);
        }

        internal static Pad IconButton(Transform parent, Icon icon, Action click, string hint = null, Func<bool> lit = null, float size = 24, bool strong = false)
        {
            Image box = Box("Button " + icon, parent, T.Button);
            Image face = Picture(box.transform, icon, size, T.Text);
            return Press(box, face, click, hint, lit, strong);
        }

        internal static Image Picture(Transform parent, Icon icon, float size, Color colour)
        {
            Image image = Box("Icon", parent, colour, 0, false);
            image.sprite = Art.Icon(icon);
            image.rectTransform.Pin(0.5f, 0.5f, 0, 0, size, size);
            return image;
        }

        internal static Pad Press(Image box, Graphic face, Action click, string hint = null, Func<bool> lit = null, bool strong = false)
        {
            var pad = box.gameObject.AddComponent<Pad>();
            pad.Surface = box; pad.Face = face; pad.Click = click; pad.Hint = hint; pad.Lit = lit;
            pad.Rest = strong ? T.Accent : box.color; pad.On = T.Accent;
            pad.FaceRest = strong ? T.OnAccent : face != null ? face.color : T.Text; pad.FaceOn = T.OnAccent;
            return pad;
        }

        internal static TMP_InputField Input(Transform parent, string value, string empty)
        {
            Image box = Box("Input", parent, T.Button);
            box.gameObject.SetActive(false);
            var field = box.gameObject.AddComponent<TMP_InputField>();
            RectTransform view = Rect("View", box.transform).Fill(12, 2, 12, 2);
            view.gameObject.AddComponent<RectMask2D>();
            TextMeshProUGUI text = Text(view, "", 17, T.Text), hint = Text(view, empty, 17, T.Dim);
            text.overflowMode = TextOverflowModes.Overflow;
            field.textViewport = view; field.textComponent = text; field.placeholder = hint;
            field.targetGraphic = box; field.transition = Selectable.Transition.None;
            field.caretColor = T.Accent; field.customCaretColor = true; field.caretWidth = 2;
            Color pick = T.Accent; pick.a = 0.4f; field.selectionColor = pick;
            field.lineType = TMP_InputField.LineType.SingleLine; field.characterLimit = 80; field.richText = false;
            field.navigation = new Navigation { mode = Navigation.Mode.None };
            field.SetTextWithoutNotify(value);
            box.gameObject.SetActive(true);
            return field;
        }

        internal static RectTransform Scroll(Transform parent, out RectTransform content)
        {
            RectTransform view = Rect("Scroll", parent);
            Image catcher = view.gameObject.AddComponent<Image>();
            catcher.color = Color.clear;
            view.gameObject.AddComponent<RectMask2D>();
            content = Rect("Content", view);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = Vector2.one; content.pivot = new Vector2(0.5f, 1);
            content.sizeDelta = Vector2.zero;
            var scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = view; scroll.content = content; scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 45;
            return view;
        }
    }

    internal sealed class Column
    {
        private readonly RectTransform content;
        private float y;
        private static Theme T => Theme.Now;
        internal Column(RectTransform content) { this.content = content; }

        internal RectTransform Next(float height, float gap = 8)
        {
            RectTransform row = Kit.Rect("Row", content).Row(y, height, 0, 10);
            y += height + gap;
            content.sizeDelta = new Vector2(0, y);
            return row;
        }

        internal void Title(string text)
        {
            if (y > 0) y += 12;
            Kit.Text(Next(24, 6), text.ToUpperInvariant(), 14, T.Accent, TextAlignmentOptions.MidlineLeft, true).characterSpacing = 6;
        }

        internal void Label(string text) => Kit.Text(Next(22, 4), text, 16, T.Text).rectTransform.Fill(12, 0, 0, 0);

        internal void Fold(string text, bool on, Action click)
        {
            if (y > 0) y += 8;
            Image box = Kit.Box("Fold", Next(38), new Color(1, 1, 1, 0.03f));
            box.rectTransform.Fill();
            Kit.Text(box.transform, text, 16, T.Dim, TextAlignmentOptions.MidlineLeft, true).rectTransform.Fill(12, 0, 44, 0);
            Image sign = Kit.Picture(box.transform, on ? Icon.Minus : Icon.Plus, 18, T.Dim);
            sign.rectTransform.Pin(1, 0.5f, -14, 0, 18, 18);
            Kit.Press(box, null, click).On = box.color;
        }

        internal TextMeshProUGUI Note(string text, float height = 44)
        {
            TextMeshProUGUI label = Kit.Text(Next(height), text, 15, T.Dim, TextAlignmentOptions.TopLeft);
            label.textWrappingMode = TextWrappingModes.Normal;
            return label;
        }

        internal Pad Button(string text, Action click, string hint = null, bool strong = false)
        {
            Pad pad = Kit.Button(Next(40), text, click, hint, null, 17, strong);
            ((RectTransform)pad.transform).Fill();
            return pad;
        }

        internal void Buttons(params (string text, Action click, Func<bool> lit)[] items)
        {
            RectTransform row = Next(40);
            for (int i = 0; i < items.Length; i++)
            {
                RectTransform r = (RectTransform)Kit.Button(row, items[i].text, items[i].click, null, items[i].lit, 16).transform;
                r.anchorMin = new Vector2((float)i / items.Length, 0); r.anchorMax = new Vector2((i + 1f) / items.Length, 1);
                r.offsetMin = new Vector2(i == 0 ? 0 : 3, 0); r.offsetMax = new Vector2(i == items.Length - 1 ? 0 : -3, 0);
            }
        }

        internal void Toggle(string text, Func<bool> get, Action<bool> set, string hint = null)
        {
            RectTransform row = Next(40, 4);
            Image box = Kit.Box("Toggle", row, new Color(1, 1, 1, 0.03f));
            box.rectTransform.Fill();
            Kit.Text(box.transform, text, 17, T.Text).rectTransform.Fill(12, 0, 80, 0);
            Image track = Kit.Box("Track", box.transform, T.Button, 6, false);
            track.rectTransform.Pin(1, 0.5f, -12, 0, 48, 22);
            Image knob = Kit.Box("Knob", track.transform, T.Text, 4, false);
            knob.rectTransform.Pin(0, 0.5f, 3, 0, 20, 16);
            Pad pad = Kit.Press(box, null, () => set(!get()), hint);
            pad.On = pad.Rest;
            float at = get() ? 1 : 0;
            void Draw()
            {
                at = Motion.Approach(at, get() ? 1 : 0, Mathf.Min(0.05f, Time.unscaledDeltaTime), 0.2f);
                knob.rectTransform.anchoredPosition = new Vector2(3 + 22 * at, 0);
                track.color = Color.Lerp(T.Button, T.Accent, at); knob.color = Color.Lerp(T.Dim, T.OnAccent, at);
            }
            row.gameObject.AddComponent<Live>().Tick = Draw;
            Draw();
        }

        internal void Slider(string text, float low, float high, Func<float> get, Action<float> set, Func<float, string> show, bool curved = false)
        {
            RectTransform row = Next(48, 6);
            Kit.Text(row, text, 17, T.Text).rectTransform.Fill(12, 0, 120, 20);
            TextMeshProUGUI value = Kit.Text(row, "", 17, T.Accent, TextAlignmentOptions.MidlineRight, true);
            value.rectTransform.Fill(200, 0, 12, 20);
            Image grab = Kit.Box("Grab", row, Color.clear, 0);
            grab.rectTransform.Row(26, 22, 12, 12);
            Image back = Kit.Box("Back", grab.transform, T.Button, 0, false), fill = Kit.Box("Fill", grab.transform, T.Accent, 0, false);
            back.rectTransform.Fill(0, 8, 0, 8);
            RectTransform f = fill.rectTransform;
            Image knob = Kit.Box("Knob", grab.transform, T.Text, 3, false);
            var drag = grab.gameObject.AddComponent<Drag>();
            drag.Move = t => set(curved ? low * Mathf.Pow(high / low, t) : Mathf.Lerp(low, high, t));
            void Draw()
            {
                float now = get(), t = Mathf.Clamp01(curved ? Mathf.Log(now / low) / Mathf.Log(high / low) : Mathf.InverseLerp(low, high, now));
                value.text = show(now);
                f.anchorMin = Vector2.zero; f.anchorMax = new Vector2(t, 1); f.offsetMin = new Vector2(0, 8); f.offsetMax = new Vector2(0, -8);
                RectTransform k = knob.rectTransform;
                k.anchorMin = k.anchorMax = new Vector2(t, 0.5f); k.pivot = new Vector2(0.5f, 0.5f); k.sizeDelta = new Vector2(12, 20); k.anchoredPosition = Vector2.zero;
            }
            row.gameObject.AddComponent<Live>().Tick = Draw;
            Draw();
        }

        internal void Choice(string text, Func<string> get, Action<int> step)
        {
            RectTransform row = Next(40, 4);
            Kit.Text(row, text, 17, T.Text).rectTransform.Fill(12, 0, 230, 0);
            TextMeshProUGUI value = Kit.Text(row, get(), 16, T.Accent, TextAlignmentOptions.Midline, true);
            value.rectTransform.Pin(1, 0.5f, -46, 0, 140, 40);
            ((RectTransform)Kit.Button(row, "<", () => step(-1)).transform).Pin(1, 0.5f, -188, 0, 34, 32);
            ((RectTransform)Kit.Button(row, ">", () => step(1)).transform).Pin(1, 0.5f, -10, 0, 34, 32);
            row.gameObject.AddComponent<Live>().Tick = () => value.text = get();
        }
    }
}
