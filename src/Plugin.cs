using System;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using R3.Game;
using R3.Ui;
using UnityEngine;
using Object = UnityEngine.Object;

namespace R3
{
    [BepInPlugin(Id, "R3PLAY by MORD3X", Version)]
    [BepInIncompatibility("com.mord3x.r3play")]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Id = "mord3x.r3play.engine", Version = "2.4.0";
        internal const string SupportPage = "https://ko-fi.com/emptiedbankz";
        internal static ManualLogSource Log;
        internal static Interface Ui;
        internal static Recorder Recorder;

        private void Awake()
        {
            Log = Logger;
            Settings.Load(Config);
            Recorder = new Recorder();
            foreach (Type hook in new[] { typeof(TracerFired), typeof(TracerLanded), typeof(MissileExploded), typeof(FireLit), typeof(VehicleWrecked), typeof(HouseDestroyed),
                typeof(FlareDropped), typeof(SpecialFlareDropped), typeof(ChaffDropped), typeof(PuffPlayed), typeof(QuietMenus), typeof(NoTelemetry) })
            {
                try { new Harmony(Id).CreateClassProcessor(hook).Patch(); }
                catch (Exception e) { Log.LogError($"Hook {hook.Name} did not fit this game version: {e.Message}"); }
            }
            var home = new GameObject("R3PLAY") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(home);
            Ui = home.AddComponent<Interface>();
            home.AddComponent<Early>();
            home.AddComponent<Late>();
            Log.LogInfo($"R3PLAY {Version} ready. {Settings.Studio.Name} opens it, {Settings.Record.Name} records.");
        }
    }

    [DefaultExecutionOrder(-200)]
    internal sealed class Early : MonoBehaviour
    {
        private Exception last;
        private void Update()
        {
            if (Stage.Current == null) return;
            Meter.Replay.Begin();
            try { Stage.Current.Tick(); }
            catch (Exception e) { if (last?.Message != e.Message) Plugin.Log.LogError("Replay: " + e); last = e; }
            Meter.Replay.End();
        }
        private void LateUpdate()
        {
            if (Stage.Current == null) return;
            Stage.Current.Crew.Hold();
            GameplayUI game = SceneSingleton<GameplayUI>.i;
            if (game == null) return;
            bool map = Stage.Current?.Map.Open == true;
            if (game.gameplayCanvas.enabled != map) game.gameplayCanvas.enabled = map;
            if (game.menuCanvas.enabled) game.menuCanvas.enabled = false;
            if (game.chatCanvas.enabled) game.chatCanvas.enabled = false;
        }
    }

    [DefaultExecutionOrder(20000)]
    internal sealed class Late : MonoBehaviour
    {
        private Aircraft flown;
        private int errors;
        private void LateUpdate()
        {
            Recorder recorder = Plugin.Recorder;
            try
            {
                if (Settings.AutoRecord.Value && !recorder.Running && Recorder.Possible && GameManager.GetLocalAircraft(out Aircraft own) && own != null && own != flown)
                {
                    flown = own;
                    Plugin.Ui.Say(recorder.Start(Library.Folder) ?? "Recording this flight.");
                }
                bool running = recorder.Running;
                Meter.Recording.Begin();
                string message = recorder.Tick();
                if (running && recorder.Running) Meter.Recording.End();
                if (message != null) Plugin.Ui.Say(message);
            }
            catch (Exception e)
            {
                if (errors++ < 5) Plugin.Log.LogError("Recorder: " + e);
                if (errors == 50) { recorder.Stop(); errors = 0; Plugin.Ui.Say("Recording stopped after repeated errors. What was recorded is saved."); }
            }
        }
        private void OnApplicationQuit() => Plugin.Recorder.Stop();
    }
}
