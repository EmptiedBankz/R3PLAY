using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using R3.Core;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace R3.Game
{
    internal static class Clock
    {
        internal static float Step;
        internal static float Delta => Step > 0 ? Step : Time.unscaledDeltaTime;
    }

    internal sealed class VideoFile
    {
        private readonly BlockingCollection<(byte[] picture, float[] sound)> line = new BlockingCollection<(byte[], float[])>(4);
        private readonly ConcurrentBag<byte[]> spare = new ConcurrentBag<byte[]>();
        private readonly string path;
        private readonly int width, height, fps, channels, rate;
        private volatile bool done, cancelled;
        private volatile string error;
        internal bool Done => done;
        internal string Error => error;

        internal VideoFile(string path, int width, int height, int fps, int channels, int rate)
        {
            this.path = path; this.width = width; this.height = height; this.fps = fps; this.channels = channels; this.rate = rate;
            new Thread(Work) { IsBackground = true, Name = "R3PLAY video", Priority = System.Threading.ThreadPriority.BelowNormal }.Start();
        }

        internal byte[] Blank() => spare.TryTake(out byte[] old) ? old : new byte[width * height * 4];
        internal void Add(byte[] picture, float[] sound) => line.Add((picture, sound));
        internal void Close(bool cancel) { cancelled |= cancel; if (!line.IsAddingCompleted) line.CompleteAdding(); }

        private void Work()
        {
            try
            {
                Mixdown mix = channels > 0 ? new Mixdown(channels, rate) : null;
                long frames = 0, heard = 0;
                var ready = new byte[width * height * 3 / 2];
                using (var mp4 = new Mp4(path, width, height, fps, Footage.Bits(width, height, fps), mix?.Rate ?? 0))
                {
                    foreach (var (picture, sound) in line.GetConsumingEnumerable())
                    {
                        if (cancelled) continue;
                        Footage.Colours(picture, ready, width, height, false);
                        spare.Add(picture);
                        mp4.Add(ready, ready.Length);
                        if (mix == null) continue;
                        if (sound != null) { short[] stereo = mix.Add(sound, sound.Length); heard += stereo.Length / 2; mp4.Add(stereo); }
                        long behind = ++frames * mix.Rate / fps - heard;
                        if (behind > mix.Rate / 5) { heard += behind; mp4.Add(new short[behind * 2]); }
                    }
                    if (!cancelled) mp4.Finish();
                }
            }
            catch (Exception e)
            {
                error = e is DllNotFoundException || e is EntryPointNotFoundException ? "Windows has no video encoder. On Windows N, install the Media Feature Pack." : e.Message;
                Plugin.Log.LogError("Video: " + e);
                foreach (var _ in line.GetConsumingEnumerable()) { }
            }
            done = true;
        }
    }

    internal sealed class Export
    {
        internal static Export Current { get; private set; }
        internal static bool Running => Current != null;
        internal static string Folder
        {
            get
            {
                string videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                return Path.Combine(string.IsNullOrEmpty(videos) ? Library.Folder : videos, "R3PLAY");
            }
        }

        private enum Part { Settle, Film, Close }
        private readonly Stage stage;
        private readonly bool edit;
        private readonly float from, to, seconds, back, backSpeed;
        private readonly float? loopFrom, loopTo;
        private readonly int width, height, fps, screenWidth, screenHeight, oldSync, oldRate;
        private readonly bool oldBackground;
        private readonly string target, working;
        private readonly Queue<(AsyncGPUReadbackRequest picture, float[] sound)> pending = new Queue<(AsyncGPUReadbackRequest, float[])>();
        private readonly float began = Time.realtimeSinceStartup;
        private RenderTexture screen, small;
        private VideoFile file;
        private Part part;
        private bool listening, restored;
        private int channels, frames;
        private long heard;
        private string failure;
        private float filming;

        internal float Progress => part == Part.Close ? 1 : seconds > 0 ? Mathf.Clamp01(frames / (float)fps / seconds) : 0;
        internal string Status
        {
            get
            {
                if (part == Part.Settle) return "Getting ready";
                if (part == Part.Close) return "Finishing the video";
                float spent = Time.realtimeSinceStartup - filming;
                return $"Saving video  {Progress * 100:0}%" + (spent > 3 && Progress > 0.01f ? "   " + Playhead.Clock(spent / Progress - spent + 1) + " left" : "");
            }
        }

        internal static bool Plan(Stage stage, out float from, out float to, out float seconds)
        {
            Playhead head = stage.Head;
            from = 0; to = head.Length;
            if (stage.Crew.Reel.Clips.Count > 0) { from = stage.Crew.Reel.First; seconds = stage.Crew.Reel.Lasts(head.Length); return true; }
            if (head.Looping) { from = Mathf.Min(head.LoopFrom.Value, head.LoopTo.Value); to = Mathf.Max(head.LoopFrom.Value, head.LoopTo.Value); }
            seconds = (to - from) / head.Speed;
            return false;
        }

        internal static void Frame(out int width, out int height)
        {
            height = Settings.VideoHeight.Value > 0 ? Mathf.Min(Settings.VideoHeight.Value, Screen.height) : Screen.height;
            float shape = (float)Screen.width / Screen.height;
            height = Mathf.Min(height, 2304, (int)(4096 / shape)) / 2 * 2;
            width = Mathf.Min(4096, Mathf.RoundToInt(height * shape / 2) * 2);
        }

        internal static string Begin(Stage stage)
        {
            if (Running || stage == null) return null;
            Plan(stage, out float from, out _, out float seconds);
            if (from < 0) return "Every scene is left out, so there is nothing to save.";
            if (seconds < 0.1f) return "There is nothing to save yet.";
            try
            {
                Directory.CreateDirectory(Folder);
                Frame(out int w, out int h);
                double needed = Footage.Bits(w, h, Settings.VideoFps.Value) / 8.0 * seconds;
                try { if (new DriveInfo(Path.GetPathRoot(Folder)).AvailableFreeSpace < needed * 1.1 + 2e8) return $"Not enough disk space. This video can need {needed / 1e9 + 0.2:0.0} GB."; }
                catch (ArgumentException) { }
                Current = new Export(stage);
                return null;
            }
            catch (Exception e) { Plugin.Log.LogError("Video: " + e); return "Could not start the video: " + e.Message; }
        }

        private Export(Stage stage)
        {
            this.stage = stage;
            Playhead head = stage.Head;
            edit = Plan(stage, out from, out to, out seconds);
            back = head.Time; backSpeed = head.Speed; loopFrom = head.LoopFrom; loopTo = head.LoopTo;
            Frame(out width, out height);
            fps = Settings.VideoFps.Value; screenWidth = Screen.width; screenHeight = Screen.height;
            string name = Library.Clean(Path.GetFileNameWithoutExtension(stage.File));
            target = Path.Combine(Folder, name + ".mp4");
            for (int i = 2; File.Exists(target); i++) target = Path.Combine(Folder, name + " (" + i + ").mp4");
            working = Path.Combine(Folder, name + " (not finished).mp4");
            oldSync = QualitySettings.vSyncCount; oldRate = Application.targetFrameRate; oldBackground = Application.runInBackground;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; Application.runInBackground = true;
            head.Reverse = false;
            head.ClearLoop();
            Play();
            head.Playing = false;
        }

        private void Play()
        {
            if (edit) stage.Crew.PlayReel();
            else { stage.Head.Jump(from); stage.Head.Playing = true; }
        }

        internal void Cancel() { if (failure == null) End("Video stopped. Nothing was saved."); }

        internal string Tick()
        {
            try
            {
                if (Stage.Current != stage && part != Part.Close) End("The replay was closed, so the video was not saved.");
                else if (part == Part.Settle) { if (Time.realtimeSinceStartup > began + 1.5f) Start(); }
                else if (part == Part.Film) Film();
            }
            catch (Exception e) { Plugin.Log.LogError("Video: " + e); End("The video could not be made: " + e.Message); }
            if (part != Part.Close || file != null && !file.Done) return null;
            return Over();
        }

        private void Start()
        {
            screen = new RenderTexture(screenWidth, screenHeight, 0, RenderTextureFormat.ARGB32);
            small = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
            screen.Create(); small.Create();
            Clock.Step = 1f / fps; Time.captureDeltaTime = 1f / fps;
            listening = Settings.Sound.Value && AudioRenderer.Start();
            channels = listening ? Speakers(AudioSettings.speakerMode) : 0;
            file = new VideoFile(working, width, height, fps, channels, AudioSettings.outputSampleRate);
            filming = Time.realtimeSinceStartup;
            Play();
            part = Part.Film;
            Plugin.Log.LogInfo($"Video started: {width}x{height} at {fps}, {seconds:0.0} s, sound {channels} channels at {AudioSettings.outputSampleRate}");
        }

        private static int Speakers(AudioSpeakerMode mode)
        {
            switch (mode)
            {
                case AudioSpeakerMode.Mono: return 1;
                case AudioSpeakerMode.Quad: return 4;
                case AudioSpeakerMode.Surround: return 5;
                case AudioSpeakerMode.Mode5point1: return 6;
                case AudioSpeakerMode.Mode7point1: return 8;
                default: return 2;
            }
        }

        private void Film()
        {
            if (file.Error != null) { End("The video could not be made: " + file.Error); return; }
            if (Screen.width != screenWidth || Screen.height != screenHeight) { End("The game window changed size, so the video was stopped."); return; }
            if (!stage.Head.Playing || !edit && stage.Head.Time >= to) { End(null); return; }
            float[] sound = Listen();
            ScreenCapture.CaptureScreenshotIntoRenderTexture(screen);
            Graphics.Blit(screen, small);
            pending.Enqueue((AsyncGPUReadback.Request(small, 0, TextureFormat.RGBA32), sound));
            frames++;
            Collect(3);
        }

        private float[] Listen()
        {
            if (!listening) return null;
            int count = AudioRenderer.GetSampleCountForCaptureFrame() * channels;
            using (var heardNow = new NativeArray<float>(Mathf.Max(0, count), Allocator.Temp))
            {
                bool got = AudioRenderer.Render(heardNow);
                if (!got || count <= 0) return null;
                heard += count / channels;
                return heardNow.ToArray();
            }
        }

        private void Collect(int most)
        {
            while (pending.Count > 0 && (pending.Count > most || pending.Peek().picture.done))
            {
                var (picture, sound) = pending.Dequeue();
                if (!picture.done) picture.WaitForCompletion();
                if (picture.hasError) throw new InvalidOperationException("The graphics card lost a picture.");
                byte[] bytes = file.Blank();
                NativeArray<byte> data = picture.GetData<byte>();
                NativeArray<byte>.Copy(data, bytes, bytes.Length);
                file.Add(bytes, sound);
            }
        }

        private void End(string problem)
        {
            if (part == Part.Close) { failure = failure ?? problem; return; }
            failure = problem;
            part = Part.Close;
            try { if (problem == null) Collect(0); }
            catch (Exception e) { failure = "The video could not be made: " + e.Message; }
            float spent = Time.realtimeSinceStartup - filming;
            if (file != null) Plugin.Log.LogInfo($"Video: {frames} frames in {spent:0.0} s ({frames / Mathf.Max(0.1f, spent):0} per second), {heard / (float)Mathf.Max(1, AudioSettings.outputSampleRate):0.00} s of sound for {frames / (float)fps:0.00} s of picture");
            file?.Close(failure != null);
            Restore();
        }

        private void Restore()
        {
            if (restored) return;
            restored = true;
            if (listening) AudioRenderer.Stop();
            Clock.Step = 0; Time.captureDeltaTime = 0;
            QualitySettings.vSyncCount = oldSync; Application.targetFrameRate = oldRate; Application.runInBackground = oldBackground;
            pending.Clear();
            if (screen != null) { AsyncGPUReadback.WaitAllRequests(); screen.Release(); small.Release(); Object.Destroy(screen); Object.Destroy(small); }
            if (Stage.Current != stage) return;
            Playhead head = stage.Head;
            if (edit) stage.Crew.StopReel();
            head.Playing = false;
            if (loopFrom.HasValue) { head.Jump(loopFrom.Value); head.MarkIn(); }
            if (loopTo.HasValue) { head.Jump(loopTo.Value); head.MarkOut(); }
            head.SetSpeed(backSpeed); head.Jump(back);
        }

        private string Over()
        {
            Current = null;
            string problem = failure ?? (file?.Error == null ? null : "The video could not be made: " + file.Error);
            try
            {
                if (problem == null) { File.Move(working, target); return "Video saved: " + Path.GetFileName(target); }
                if (file != null && File.Exists(working)) File.Delete(working);
            }
            catch (Exception e) { Plugin.Log.LogError("Video: " + e); problem = problem ?? "The video is saved as " + Path.GetFileName(working); }
            return problem;
        }

        internal void Quit()
        {
            End("closed");
            for (int i = 0; i < 100 && file != null && !file.Done; i++) Thread.Sleep(20);
            Over();
        }
    }
}
