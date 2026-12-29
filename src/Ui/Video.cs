using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using R3.Core;
using R3.Game;
using TMPro;
using UnityEngine;

namespace R3.Ui
{
    internal sealed partial class Interface
    {
        private TextMeshProUGUI saving;
        private Texture2D plain;
        private Material ink;
        private bool openBefore;
        private Page pageBefore;

        private void VideoPage(Column c)
        {
            TextMeshProUGUI about = c.Note("", 66);
            Stage stage = Stage.Current;
            void Describe()
            {
                bool edit = Export.Plan(stage, out float from, out _, out float seconds);
                Export.Frame(out int w, out int h);
                about.text = edit ? from < 0 ? "Every scene is left out, so there is nothing to save." : $"Saves your edit as a video file.\nLength {Playhead.Clock(seconds)}, picture {w} x {h}."
                    : $"You have no scenes yet, so this saves {(stage.Head.Looping ? "the loop" : "the whole recording")} with the camera you see now.\nLength {Playhead.Clock(seconds)}, picture {w} x {h}.";
            }
            Describe();
            c.Button("SAVE VIDEO", StartVideo, "Makes an MP4 file with sound", true);
            c.Button("OPEN VIDEOS FOLDER", () => { System.IO.Directory.CreateDirectory(Export.Folder); Application.OpenURL("file:///" + Export.Folder.Replace('\\', '/')); });
            (string, Action, Func<bool>) Tall(string name, int height) => (name, () => { Settings.VideoHeight.Value = height; Describe(); }, () => Settings.VideoHeight.Value == height);
            c.Label("Picture size");
            c.Buttons(Tall("720p", 720), Tall("1080p", 1080), Tall("My screen", 0));
            (string, Action, Func<bool>) Rate(int fps) => (fps.ToString(), () => Settings.VideoFps.Value = fps, () => Settings.VideoFps.Value == fps);
            c.Label("Frames per second");
            c.Buttons(Rate(30), Rate(60));
            c.Note("The replay plays slowly while it saves. The video itself will be smooth. Leave the game open until it is done.", 66);
        }

        private void StartVideo()
        {
            if (Replaying) Stage.Current.Map.Close();
            string problem = Export.Begin(Stage.Current);
            if (problem != null) { Say(problem); return; }
            if (!Export.Running) return;
            openBefore = shown; pageBefore = open;
            shown = false; hidden = true; toastUntil = 0;
            hintOwner = null; hintBox.gameObject.SetActive(false);
        }

        private IEnumerator Ends()
        {
            var end = new WaitForEndOfFrame();
            while (true)
            {
                yield return end;
                Export now = Export.Current;
                if (now == null) continue;
                string message = now.Tick();
                if (message == null)
                {
                    try { DrawSaving(now); }
                    catch (Exception e) { if (e.Message != lastError) Plugin.Log.LogError("Video progress: " + e); lastError = e.Message; }
                    continue;
                }
                hidden = false;
                if (Replaying) { shown = openBefore; open = pageBefore; if (shown && open != Page.None) FillPage(); }
                Say(message);
            }
        }

        private void OnApplicationQuit() => Export.Current?.Quit();

        private Mesh letters;
        private readonly List<Vector3> corners = new List<Vector3>();
        private readonly List<Vector4> places = new List<Vector4>();
        private readonly List<int> links = new List<int>();
        private static Color Tone(Color c) { Color l = c.linear * 0.5f; l.a = c.a * 0.5f; return l; }

        private void DrawSaving(Export now)
        {
            if (plain == null) { plain = new Texture2D(1, 1); plain.SetPixel(0, 0, Color.white); plain.Apply(); }
            if (saving == null)
            {
                saving = Kit.Text(root, "", 22, Color.white, TextAlignmentOptions.Midline, true);
                saving.name = "Saving"; saving.rectTransform.anchorMin = saving.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                saving.rectTransform.sizeDelta = new Vector2(700, 30);
                saving.gameObject.SetActive(false);
            }
            Theme t = Theme.Now;
            float scale = Screen.height / 1080f, wide = 560 * scale, tall = 92 * scale, left = (Screen.width - wide) / 2, top = 40 * scale;
            saving.text = now.Status + "      Esc to stop";
            saving.ForceMeshUpdate(true, true);
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = null;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, Screen.width, Screen.height, 0);
            void Box(float x, float y, float w, float h, Color colour) => Graphics.DrawTexture(new Rect(x, y, w, h), plain, new Rect(0, 0, 1, 1), 0, 0, 0, 0, Tone(colour));
            Box(left, top, wide, tall, new Color(0.05f, 0.05f, 0.06f, 0.9f));
            Box(left + 24 * scale, top + 60 * scale, wide - 48 * scale, 8 * scale, new Color(1, 1, 1, 0.25f));
            Box(left + 24 * scale, top + 60 * scale, (wide - 48 * scale) * now.Progress, 8 * scale, new Color(t.Accent.r, t.Accent.g, t.Accent.b, 1));
            if (letters == null) letters = new Mesh();
            letters.Clear();
            corners.Clear(); places.Clear(); links.Clear();
            float size = saving.fontSize / saving.font.faceInfo.pointSize * scale;
            TMP_TextInfo info = saving.textInfo;
            for (int i = 0; i < info.characterCount; i++)
            {
                TMP_CharacterInfo one = info.characterInfo[i];
                if (!one.isVisible) continue;
                int first = corners.Count;
                foreach (TMP_Vertex v in new[] { one.vertex_BL, one.vertex_TL, one.vertex_TR, one.vertex_BR }) { corners.Add(v.position); places.Add(new Vector4(v.uv.x, v.uv.y, 0, -size)); }
                links.AddRange(new[] { first, first + 1, first + 2, first + 2, first + 3, first });
            }
            letters.SetVertices(corners); letters.SetUVs(0, places); letters.SetTriangles(links, 0);
            letters.colors32 = Enumerable.Repeat(new Color32(255, 255, 255, 255), corners.Count).ToArray();
            if (ink == null) ink = new Material(saving.fontSharedMaterial);
            ink.SetTexture("_MainTex", saving.font.atlasTexture);
            if (ink.SetPass(0)) Graphics.DrawMeshNow(letters, Matrix4x4.TRS(new Vector3(Screen.width / 2f, top + 32 * scale, 0), Quaternion.identity, new Vector3(scale, -scale, 1)));
            GL.PopMatrix();
            RenderTexture.active = before;
        }
    }
}
