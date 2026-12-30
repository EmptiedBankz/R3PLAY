using System;
using System.Collections.Generic;
using R3.Core;
using R3.Game;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace R3.Ui
{
    internal sealed partial class Interface : MonoBehaviour
    {
        private enum Page { None, Library, Camera, Edit, View, Lights, Settings, Keys }
        private const float HeaderHeight = 58, DeckHeight = 136, PanelWidth = 470;

        private RectTransform root, page, hintBox, overlay;
        private CanvasScaler scaler;
        private Slide header, panel, deck, dataBox, recBox, toast, launch, loading;
        private TextMeshProUGUI hintText, toastText, recText, loadingText, dataText;
        private Page open;
        private bool shown, hidden, wasReplay, flagged, hiddenCursor, rebuilt;
        private float toastUntil, builtScale;
        private int builtTheme = -1;
        private string builtMotion;
        private object hintOwner;
        private Pad exitPad;
        private float exitUntil;
        private readonly Quiet quiet = new Quiet();
        private RectTransform screen;
        private CanvasGroup veil;
        private bool pointerGone;
        private bool OnMenu => FindMenu();
        private MainMenu menu;
        private float menuLook;
        private static bool Replaying => Stage.Current != null;

        internal bool Typing
        {
            get
            {
                if (Export.Running) return true;
                GameObject picked = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
                if (picked == null || !picked.TryGetComponent(out TMP_InputField field) || !field.isFocused) return false;
                return !Replaying || picked.transform.IsChildOf(transform);
            }
        }

        private bool FindMenu()
        {
            if (GameManager.gameState != GameState.Menu) return false;
            if (menu == null && Time.unscaledTime > menuLook) { menuLook = Time.unscaledTime + 1; menu = FindFirstObjectByType<MainMenu>(); }
            return menu != null;
        }

        private void Awake() => Stage.Problem += Say;

        private void Start()
        {
            var canvasRect = new GameObject("R3PLAY screen", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)).GetComponent<RectTransform>();
            canvasRect.SetParent(transform, false);
            var canvas = canvasRect.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32700;
            scaler = canvasRect.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            screen = canvasRect;
            root = Kit.Rect("Menus", screen).Fill();
            veil = root.gameObject.AddComponent<CanvasGroup>();
            Build();
            StartCoroutine(Ends());
            Plugin.Log.LogInfo($"Interface built. Screen {Screen.width}x{Screen.height}");
            foreach (string clash in Settings.OtherMods()) Plugin.Log.LogWarning("Key clash: " + clash);
        }

        private float reportAt = float.MaxValue;

        private void Report()
        {
            if (Time.unscaledTime < reportAt) return;
            reportAt = float.MaxValue;
            var canvas = screen.GetComponent<Canvas>();
            string text = $"On screen: canvas on={canvas.isActiveAndEnabled} order={canvas.sortingOrder} display={canvas.targetDisplay} scale={canvas.scaleFactor:0.00} size={root.rect.size} at {root.position}; page={open} items={page.childCount}";
            foreach (Slide s in new[] { header, panel, launch })
            {
                var r = (RectTransform)s.transform;
                var corners = new Vector3[4];
                r.GetWorldCorners(corners);
                Graphic face = s.GetComponent<Graphic>();
                text += $"\n  {s.name}: wanted={s.Shown} active={s.gameObject.activeInHierarchy} alpha={s.GetComponent<CanvasGroup>().alpha:0.00} from {corners[0]} to {corners[2]} culled={face.canvasRenderer.cull} colour={face.color}";
            }
            Plugin.Log.LogInfo(text);
        }

        private void Build()
        {
            for (int i = root.childCount - 1; i >= 0; i--) { GameObject old = root.GetChild(i).gameObject; old.SetActive(false); Destroy(old); }
            capture = null; saving = null; hintOwner = null; rebuilt = true;
            builtTheme = Settings.Theme.Value; builtMotion = Settings.Motion.Value; builtScale = Settings.UiScale.Value;
            Motion.Mode = Motion.Normal(builtMotion);
            scaler.referenceResolution = new Vector2(1920, 1080) / builtScale;
            if (overlay != null) { overlay.gameObject.SetActive(false); Destroy(overlay.gameObject); }
            overlay = Kit.Rect("Overlays", screen).Fill();
            overlay.SetAsFirstSibling();
            BuildMovie(overlay);
            BuildFrame(overlay);
            BuildTags(overlay);
            fading = new[] { guides.gameObject.AddComponent<CanvasGroup>(), tagRoot.gameObject.AddComponent<CanvasGroup>(), dotRoot.gameObject.AddComponent<CanvasGroup>() };
            BuildData();
            BuildHeader();
            BuildDeck();
            BuildPanel();
            BuildRec();
            BuildLaunch();
            BuildMessages();
        }

        private void BuildHeader()
        {
            Theme t = Theme.Now;
            RectTransform bar = Kit.Box("Header", root, t.Panel, 0).rectTransform.Row(0, HeaderHeight);
            header = Slide.On(bar, new Vector2(0, HeaderHeight));
            Image block = Kit.Box("Logo", bar, t.Accent, 6, false);
            block.rectTransform.Pin(0, 0.5f, 18, 0, 46, 36);
            Kit.Text(block.transform, "R3", 24, t.OnAccent, TextAlignmentOptions.Midline, true);
            Kit.Text(bar, "PLAY", 27, t.Text, TextAlignmentOptions.MidlineLeft, true).rectTransform.Pin(0, 0.5f, 70, 0, 84, 40);
            TextMeshProUGUI by = Kit.Text(bar, "BY EMPTIEDBANKZ", 10, t.Dim);
            by.characterSpacing = 3; by.rectTransform.Pin(0, 0.5f, 152, -3, 126, 20);
            float x = 280, wide = Mathf.Clamp((1920 / builtScale - 222 - x) / 6, 90, 140);
            bool roomy = wide > 125;
            void Tab(Page which, Icon icon, string name)
            {
                Image box = Kit.Box("Tab " + name, bar, Color.clear, 0);
                box.rectTransform.Pin(0, 0.5f, x, 0, wide - 4, HeaderHeight);
                x += wide;
                if (roomy) Kit.Picture(box.transform, icon, 22, t.Dim).rectTransform.Pin(0, 0.5f, 14, 0, 22, 22);
                Kit.Text(box.transform, name, roomy ? 16 : 14, t.Text, roomy ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Midline, true).rectTransform.Fill(roomy ? 44 : 0, 0, 0, 0);
                Image line = Kit.Box("Line", box.transform, t.Accent, 0, false);
                line.rectTransform.Pin(0.5f, 0, 0, 0, wide - 4, 4);
                float at = 0;
                box.gameObject.AddComponent<Live>().Tick = () =>
                {
                    at = Motion.Approach(at, open == which || open == Page.Keys && which == Page.Settings ? 1 : 0, Mathf.Min(0.05f, Time.unscaledDeltaTime), 0.2f);
                    line.rectTransform.localScale = new Vector3(at, 1, 1);
                };
                Kit.Press(box, null, () => Go(open == which ? Page.None : which)).On = Color.clear;
            }
            Tab(Page.Library, Icon.Library, "LIBRARY");
            Tab(Page.Camera, Icon.Camera, "CAMERA");
            Tab(Page.Edit, Icon.Edit, "EDIT");
            Tab(Page.View, Icon.Eye, "PICTURE");
            Tab(Page.Lights, Icon.Lights, "LIGHTS");
            Tab(Page.Settings, Icon.Settings, "SETTINGS");
            ((RectTransform)Kit.IconButton(bar, Icon.Close, () => SetShown(false), "Close the menus (" + Settings.Studio.Name + ")", null, 20).transform).Pin(1, 0.5f, -14, 0, 40, 36);
            Pad record = Kit.Button(bar, "", ToggleRecording, "Start or stop recording (" + Settings.Record.Name + ")", () => Plugin.Recorder.Running, 16);
            ((RectTransform)record.transform).Pin(1, 0.5f, -64, 0, 150, 36);
            var recordText = (TextMeshProUGUI)record.Face;
            record.gameObject.AddComponent<Live>().Tick = () => recordText.text = Plugin.Recorder.Running ? "STOP  " + Playhead.Clock(Plugin.Recorder.Elapsed) : "RECORD";
            recordRoot = record.gameObject;
        }
        private GameObject recordRoot;

        private void BuildPanel()
        {
            Theme t = Theme.Now;
            RectTransform box = Kit.Box("Panel", root, t.Panel, 18).rectTransform;
            box.anchorMin = new Vector2(1, 0); box.anchorMax = Vector2.one; box.pivot = new Vector2(1, 0.5f);
            box.offsetMin = new Vector2(-PanelWidth - 12, DeckHeight + 12); box.offsetMax = new Vector2(-12, -HeaderHeight - 12);
            panel = Slide.On(box, new Vector2(PanelWidth + 40, 0));
            page = Kit.Rect("Page", box).Fill(20, 18, 10, 16);
            if (open != Page.None) FillPage();
        }

        private void Go(Page to)
        {
            if ((to == Page.Camera || to == Page.Edit || to == Page.Lights) && !Replaying) { Say("Open a replay first."); return; }
            open = to;
            if (to != Page.None) FillPage();
        }

        private Page filled;
        private RectTransform scrolled;

        private void FillPage()
        {
            capture = null;
            float at = filled == open && scrolled != null ? scrolled.anchoredPosition.y : 0;
            filled = open; scrolled = null;
            Compose();
            if (scrolled == null || at <= 0) return;
            float room = ((RectTransform)scrolled.parent).rect.height;
            scrolled.anchoredPosition = new Vector2(0, Mathf.Clamp(at, 0, Mathf.Max(0, scrolled.sizeDelta.y - room)));
        }

        private void Compose()
        {
            for (int i = page.childCount - 1; i >= 0; i--) { GameObject old = page.GetChild(i).gameObject; old.SetActive(false); Destroy(old); }
            RectTransform content;
            switch (open)
            {
                case Page.Library: LibraryPage(); return;
                case Page.Camera: Kit.Scroll(page, out content).Fill(); scrolled = content; CameraPage(new Column(content)); return;
                case Page.Edit: Kit.Scroll(page, out content).Fill(); scrolled = content; EditPage(new Column(content)); return;
                case Page.View: Kit.Scroll(page, out content).Fill(); scrolled = content; ViewPage(new Column(content)); return;
                case Page.Lights: Kit.Scroll(page, out content).Fill(); scrolled = content; LightsPage(new Column(content)); return;
                case Page.Settings: Kit.Scroll(page, out content).Fill(); scrolled = content; SettingsPage(new Column(content)); return;
                case Page.Keys: Kit.Scroll(page, out content).Fill(); scrolled = content; KeysPage(new Column(content)); return;
            }
        }

        private void BuildLaunch()
        {
            Theme t = Theme.Now;
            Image box = Kit.Box("Launch", root, t.Panel, 10);
            box.rectTransform.Pin(1, 1, -24, -24, 210, 54);
            launch = Slide.On(box.rectTransform, new Vector2(0, 80));
            Image block = Kit.Box("Logo", box.transform, t.Accent, 6, false);
            block.rectTransform.Pin(0, 0.5f, 10, 0, 42, 34);
            Kit.Text(block.transform, "R3", 22, t.OnAccent, TextAlignmentOptions.Midline, true);
            Kit.Text(box.transform, "PLAY", 24, t.Text, TextAlignmentOptions.MidlineLeft, true).rectTransform.Fill(58, 0, 0, 0);
            Kit.Text(box.transform, Settings.Studio.Name, 15, t.Dim, TextAlignmentOptions.MidlineRight, true).rectTransform.Fill(120, 0, 16, 0);
            Kit.Press(box, null, () => { SetShown(true); if (open == Page.None) Go(Page.Library); }, "Recordings and settings");
        }

        private void BuildRec()
        {
            Theme t = Theme.Now;
            PickRecSpot();
            Image box = Kit.Box("REC", root, t.Panel, 8);
            box.rectTransform.Pin(0, 0, 0, 0, RecWidth, RecHeight);
            recBox = Slide.On(box.rectTransform, new Vector2(0, 60));
            recTop = 0;
            var grab = box.gameObject.AddComponent<Grab>();
            grab.Move = at =>
            {
                recX = Spot.Share(at.x, root.rect.width, RecWidth, recX);
                recY = Spot.Share(at.y, root.rect.height - recTop, RecHeight, recY);
            };
            grab.Drop = () => { Settings.RecX.Value = recX; Settings.RecY.Value = recY; Settings.RecPlace.Value = 6; };
            Image dot = Kit.Box("Dot", box.transform, new Color(1, 0.16f, 0.16f), 0, false);
            dot.sprite = Art.Icon(Icon.Record);
            dot.rectTransform.Pin(0, 0.5f, 10, 0, 24, 24);
            recText = Kit.Text(box.transform, "REC 00:00", 18, t.Text, TextAlignmentOptions.MidlineLeft, true);
            recText.rectTransform.Fill(42, 0, 4, 0);
            box.gameObject.AddComponent<Live>().Tick = () =>
            {
                box.raycastTarget = Cursor.visible;
                recText.text = "REC " + Playhead.Clock(Plugin.Recorder.Elapsed);
                dot.color = new Color(1, 0.16f, 0.16f, 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 4));
            };
        }

        private const float RecWidth = 150, RecHeight = 38;
        private float recX, recY, recTop;

        private void PickRecSpot()
        {
            int place = Settings.RecPlace.Value;
            if (place == 6) { recX = Settings.RecX.Value; recY = Settings.RecY.Value; return; }
            recX = place == 1 || place == 3 ? 0 : place == 2 || place == 4 ? 1 : 0.5f;
            recY = place == 3 || place == 4 ? 0 : 1;
        }

        private void PlaceRec()
        {
            Rect area = root.rect;
            recTop = rebuilt ? header.Shown ? HeaderHeight : 0 : Motion.Approach(recTop, header.Shown ? HeaderHeight : 0, Mathf.Min(0.05f, Time.unscaledDeltaTime), 0.3f);
            var at = new Vector2(Spot.Place(recX, area.width, RecWidth), Spot.Place(recY, area.height - recTop, RecHeight));
            recBox.Away = new Vector2(0, recY < 0.5f ? -60 : 60);
            recBox.Settle(at);
            float top = -HeaderHeight - 16, below = at.y - area.height;
            bool clash = recBox.Shown && Mathf.Abs(at.x + RecWidth / 2 - area.width / 2) < (620 + RecWidth) / 2 && below < top && below + RecHeight > top - 46;
            toast.Settle(new Vector2(0, clash ? below - 8 : top));
        }

        private void BuildMessages()
        {
            Theme t = Theme.Now;
            Image box = Kit.Box("Message", root, t.Panel, 8, false);
            box.rectTransform.Pin(0.5f, 1, 0, -HeaderHeight - 16, 620, 46);
            toast = Slide.On(box.rectTransform, new Vector2(0, 40));
            Kit.Box("Edge", box.transform, t.Accent, 0, false).rectTransform.Pin(0, 0.5f, 10, 0, 4, 26);
            toastText = Kit.Text(box.transform, "", 17, t.Text, TextAlignmentOptions.Midline);
            toastText.rectTransform.Fill(24, 0, 24, 0);
            Image wait = Kit.Box("Loading", root, t.Panel, 10, false);
            wait.rectTransform.Pin(0.5f, 0, 0, 60, 460, 60);
            loading = Slide.On(wait.rectTransform, new Vector2(0, -40));
            Image spin = Kit.Picture(wait.transform, Icon.Loop, 28, t.Accent);
            spin.rectTransform.Pin(0, 0.5f, 34, 0, 28, 28); spin.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            loadingText = Kit.Text(wait.transform, "", 18, t.Text);
            loadingText.rectTransform.Fill(66, 0, 16, 0);
            wait.gameObject.AddComponent<Live>().Tick = () => { if (Motion.Mode != "Off") spin.transform.Rotate(0, 0, -200 * Mathf.Min(0.05f, Time.unscaledDeltaTime)); };
            Image hint = Kit.Box("Hint", root, Color.Lerp(t.Panel, Color.black, 0.3f), 6, false);
            hintBox = hint.rectTransform.Pin(0, 0, 0, 0, 200, 30);
            hintText = Kit.Text(hintBox, "", 15, t.Text, TextAlignmentOptions.Midline);
            hintBox.gameObject.SetActive(false);
        }

        internal void Say(string text)
        {
            if (string.IsNullOrEmpty(text) || toastText == null) return;
            toastText.text = text;
            toastUntil = Time.unscaledTime + 2.5f + text.Length * 0.04f;
        }

        internal void ShowHint(object owner, string text)
        {
            if (!Settings.Hints.Value || hintBox == null) return;
            hintOwner = owner; hintText.text = text;
            hintBox.sizeDelta = new Vector2(hintText.GetPreferredValues(text).x + 24, 30);
            hintBox.gameObject.SetActive(true);
            hintBox.SetAsLastSibling();
        }

        internal void HideHint(object owner) { if (hintOwner == owner && hintBox != null) { hintOwner = null; hintBox.gameObject.SetActive(false); } }

        internal void SetShown(bool on)
        {
            shown = on;
            if (!on) Stage.Current?.Map.Close();
            reportAt = Time.unscaledTime + 1;
            Plugin.Log.LogInfo(on ? "R3PLAY opened" : "R3PLAY closed");
            if (on) hidden = false;
            if (on && (open == Page.Camera || open == Page.Edit || open == Page.Lights) && !Replaying) open = Page.Library;
            if (on && open == Page.None && !Replaying) open = Page.Library;
            if (on && open != Page.None) FillPage();
        }

        private void ToggleRecording()
        {
            if (Plugin.Recorder.Running) { Say(Plugin.Recorder.Stop() ?? "Recording saved. Find it in Library."); if (open == Page.Library && shown) FillPage(); }
            else Say(Plugin.Recorder.Start(Library.Folder) ?? "Recording started.");
        }

        private string lastError;
        private void Update()
        {
            if (root == null) return;
            Meter.Menus.Begin();
            try { Run(); Report(); }
            catch (Exception e) { string text = e.ToString(); if (text != lastError) Plugin.Log.LogError("Interface: " + text); lastError = text; }
            Meter.Menus.End();
        }

        private CanvasGroup[] fading;

        private void Fade(bool replay, bool visible)
        {
            Vector3 at = Input.mousePosition;
            var board = UnityEngine.InputSystem.Keyboard.current;
            bool inside = at.x >= 0 && at.y >= 0 && at.x < Screen.width && at.y < Screen.height;
            bool moved = quiet.Moved(at.x, at.y) && (inside || Application.isFocused);
            bool pressed = Application.isFocused && (Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2) || Input.mouseScrollDelta != Vector2.zero
                || board != null && board.anyKey.isPressed || Input.inputString.Length > 0);
            bool touched = moved || pressed;
            quiet.Tick(Time.unscaledDeltaTime, touched, replay && visible && Settings.FadeMenus.Value && Stage.Current.Head.Playing && !Typing && capture == null);
            if (replay && !visible && veil.alpha < 1) foreach (Slide s in new[] { header, panel, deck, dataBox, toast }) s.Snap();
            veil.alpha = Motion.Approach(veil.alpha, quiet.Away ? 0 : 1, Mathf.Min(0.05f, Time.unscaledDeltaTime), quiet.Away ? 0.8f : 0.2f);
            veil.blocksRaycasts = !quiet.Away;
            foreach (CanvasGroup g in fading) g.alpha = veil.alpha;
            HoldPointer(replay && visible && Application.isFocused && Input.GetMouseButton(1) && !Input.GetMouseButtonDown(1) && !pressedOnUi);
            if (quiet.Away || pointerHeld) { Cursor.visible = !Application.isFocused; pointerGone = true; }
            else if (pointerGone) { pointerGone = false; CursorManager.Refresh(); }
        }

        private bool pointerHeld;
        private PointerSpot pointerAt;
        private struct PointerSpot { public int X, Y; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetCursorPos(out PointerSpot at);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);

        private void HoldPointer(bool looking)
        {
            if (looking == pointerHeld) return;
            pointerHeld = looking;
            if (looking) { GetCursorPos(out pointerAt); Cursor.lockState = CursorLockMode.Confined; }
            else
            {
                Cursor.lockState = CursorLockMode.None;
                if (Application.isFocused) SetCursorPos(pointerAt.X, pointerAt.Y);
            }
        }

        private void Run()
        {
            if (builtTheme != Settings.Theme.Value || builtMotion != Settings.Motion.Value || (builtScale != Settings.UiScale.Value && !Input.GetMouseButton(0))) Build();
            bool replay = Replaying;
            if (replay != wasReplay)
            {
                wasReplay = replay;
                shown = replay; hidden = false; open = Page.None; exitUntil = 0;
                pickedClip = null; pickedKey = null; pathTab = videoTab = false;
            }
            Shortcuts(replay);
            bool busy = Stage.Busy && !replay;
            bool mapOpen = replay && Stage.Current.Map.Open;
            bool visible = shown && !hidden && !busy && !mapOpen;
            header.Shown = visible;
            panel.Shown = visible && open != Page.None;
            deck.Shown = visible && replay;

            dataBox.Shown = replay && visible && Settings.FlightData.Value;
            dataBox.Rest = new Vector2(24, deck.Shown ? DeckHeight + 16 : 24);
            launch.Shown = !shown && !busy && OnMenu;
            recBox.Shown = Plugin.Recorder.Running && Settings.RecPlace.Value != 5;
            toast.Shown = Time.unscaledTime < toastUntil && !(replay && (hidden || !shown));
            loading.Shown = busy && Stage.Doing.Length > 0;
            if (busy) loadingText.text = Stage.Doing;
            if (recordRoot.activeSelf == replay) recordRoot.SetActive(!replay);
            PlaceRec();
            foreach (Slide s in new[] { header, panel, deck, dataBox, launch, recBox, toast, loading }) if (rebuilt) s.Snap(); else s.Tick();
            rebuilt = false;
            if (dataBox.gameObject.activeSelf) dataBox.GetComponent<RectTransform>().anchoredPosition = dataBox.Rest;
            if (mapOpen) Stage.Current.Map.Tick();
            UpdateFrame(replay && !mapOpen);
            UpdateMovie(replay && !mapOpen);
            UpdateDots(replay && visible && veil.alpha > 0);
            if (deck.gameObject.activeSelf) UpdatePegs();
            UpdateTags(replay && visible && veil.alpha > 0 && Settings.NameTags.Value);
            if (hintBox.gameObject.activeSelf) PlaceHint();
            Cursors(replay, visible, mapOpen);
            Fade(replay, visible);
            if (replay) Stage.Current.Crew.PointerTaken = Typing || mapOpen || (!Input.GetMouseButton(1) || pressedOnUi) && OverUi();
            if (Input.GetMouseButtonDown(1)) pressedOnUi = OverUi();
        }
        private bool pressedOnUi;

        private static bool OverUi() => Cursor.visible && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

        private void PlaceHint()
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, Input.mousePosition, null, out Vector2 at);
            Rect area = root.rect;
            Vector2 size = hintBox.sizeDelta;
            float x = Mathf.Clamp(at.x - area.xMin - size.x / 2, 6, area.width - size.x - 6), y = at.y - area.yMin + 26;
            if (y + size.y > area.height - 6) y = at.y - area.yMin - 56;
            hintBox.anchoredPosition = new Vector2(x, y);
        }

        private void Cursors(bool replay, bool visible, bool mapOpen)
        {
            bool want = visible || replay && (mapOpen || !hidden);
            if (OnMenu && !replay) want = false;
            if (want != flagged) { flagged = want; CursorManager.SetFlag(CursorFlags.CameraControlUI, want); }
            else if (want && !CursorManager.GetFlag(CursorFlags.CameraControlUI)) CursorManager.SetFlag(CursorFlags.CameraControlUI, true);
            bool hide = replay && !mapOpen && (hidden || !visible);
            if (hide != hiddenCursor) { hiddenCursor = hide; CursorManager.ForceHidden(hide); }
            if (want && EventSystem.current == null) new GameObject("R3PLAY events", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        private float mapRest;

        private void Shortcuts(bool replay)
        {
            if (Export.Running) { if (Input.GetKeyDown(KeyCode.Escape)) Export.Current.Cancel(); return; }
            if (Capturing()) return;
            if (Typing) return;
            if (Settings.Studio.Pressed)
            {
                Plugin.Log.LogInfo(Settings.Studio.Name + " pressed");
                if (!Stage.Busy || replay) SetShown(!(shown && !hidden));
            }
            if (Settings.Record.Pressed)
            {
                Plugin.Log.LogInfo(Settings.Record.Name + " pressed (record)");
                if (!replay) ToggleRecording();
            }
            if (Settings.Marker.Pressed && Plugin.Recorder.Mark()) Say("Marker added.");
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (replay && Stage.Current.Map.Open) Stage.Current.Map.Close();
                else if (hidden) hidden = false;
                else if (shown && open != Page.None && (replay || !OnMenu)) { if (replay) open = Page.None; else SetShown(false); }
                else if (shown && !replay) SetShown(false);
            }
            if (!replay) return;
            Playhead head = Stage.Current.Head;
            CameraCrew crew = Stage.Current.Crew;
            bool direct = Settings.MapKey.Pressed, bound = GameManager.playerInput != null && GameManager.playerInput.GetButtonDown("Map");
            if ((direct || bound) && Time.unscaledTime >= mapRest)
            {
                mapRest = Time.unscaledTime + 0.2f;
                Plugin.Log.LogInfo($"Map key: direct={direct}, game={bound}, was open={Stage.Current.Map.Open}");
                Stage.Current.Map.Toggle();
            }
            if (Settings.Hide.Pressed) { hidden = !hidden; if (hidden) Stage.Current.Map.Close(); }
            if (Settings.Play.Pressed) { head.Reverse = false; head.Toggle(); }
            if (Settings.Back.Pressed) head.Skip(-Settings.SkipSeconds.Value);
            if (Settings.Forward.Pressed) head.Skip(Settings.SkipSeconds.Value);
            if (Settings.FrameBack.Pressed) Frame(-1);
            if (Settings.FrameForward.Pressed) Frame(1);
            if (Settings.Slower.Pressed) head.StepSpeed(-1);
            if (Settings.Faster.Pressed) head.StepSpeed(1);
            if (Settings.Reverse.Pressed) { head.Reverse = !head.Reverse; head.Playing = true; }
            if (Settings.LoopIn.Pressed) head.MarkIn();
            if (Settings.LoopOut.Pressed) head.MarkOut();
            if (Settings.LoopOff.Pressed) head.ClearLoop();
            if (Settings.NextTarget.Pressed) crew.Step(1);
            if (Settings.PreviousTarget.Pressed) crew.Step(-1);
            if (Settings.LockKey.Pressed) crew.Lock(!crew.Locked);
            if (Settings.AddRail.Pressed) AddPoint();
            if (Settings.AddScene.Pressed) AddScene();
            if (Settings.PlayEdit.Pressed) TogglePlay();
            if (Settings.LampsKey.Pressed) { Settings.Lamps.Value = !Settings.Lamps.Value; Say(Settings.Lamps.Value ? "Studio lights on." : "Studio lights off."); }
            if (Settings.SoundKey.Pressed) { Settings.Sound.Value = !Settings.Sound.Value; Say(Settings.Sound.Value ? "Sound on." : "Sound off."); }
            if (Settings.BarsKey.Pressed) Settings.Bars.Value = Settings.Bars.Value > 0 ? 0 : 2.39f;
            for (int i = 0; i < Settings.Shots.Length; i++) if (Settings.Shots[i].Pressed) crew.Pick((Shoot)i);
        }

        private static void Frame(int direction)
        {
            Playhead head = Stage.Current.Head;
            head.Playing = false;
            head.Jump(head.Time + direction / 30f);
        }
    }
}
