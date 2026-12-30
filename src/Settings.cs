using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.InputSystem;

namespace R3
{
    internal sealed class KeyBind
    {
        internal string Label;
        internal bool ReplayOnly;
        internal ConfigEntry<KeyCode> Entry;
        internal bool Pressed
        {
            get
            {
                if (Entry.Value == KeyCode.None || Time.unscaledTime < rest) return false;
                bool old = Input.GetKeyDown(Entry.Value), modern = Modern(Entry.Value);
                if (!old && !modern) return false;
                rest = Time.unscaledTime + (old && modern ? 0 : 0.08f);
                return true;
            }
        }
        private float rest;

        private static bool Modern(KeyCode code)
        {
            Keyboard board = Keyboard.current;
            if (board == null) return false;
            string name = code.ToString();
            if (name.StartsWith("Alpha")) name = "Digit" + name.Substring(5);
            else if (name.StartsWith("Keypad")) name = "Numpad" + name.Substring(6);
            return System.Enum.TryParse(name, out Key key) && key != Key.None && board[key].wasPressedThisFrame;
        }

        internal string Name => Pretty(Entry.Value);

        internal static string Pretty(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.None: return "none";
                case KeyCode.LeftArrow: return "Left";
                case KeyCode.RightArrow: return "Right";
                case KeyCode.UpArrow: return "Up";
                case KeyCode.DownArrow: return "Down";
                case KeyCode.LeftBracket: return "[";
                case KeyCode.RightBracket: return "]";
                case KeyCode.Backslash: return "\\";
                case KeyCode.Comma: return ",";
                case KeyCode.Period: return ".";
                case KeyCode.Minus: return "-";
                case KeyCode.Equals: return "=";
                case KeyCode.PageUp: return "Page Up";
                case KeyCode.PageDown: return "Page Down";
            }
            string name = key.ToString();
            return name.StartsWith("Alpha") ? name.Substring(5) : name;
        }
    }

    internal static class Settings
    {
        internal static ConfigEntry<bool> AutoRecord, RecordHead, FollowHead, FlightData, Tracers, Blasts, Trails, NameTags, Hints, FadeMenus;
        internal static ConfigEntry<int> SkipSeconds, Theme, RecPlace;
        internal static ConfigEntry<float> UiScale, RecX, RecY, LookSpeed, FlySpeed, Fov, Bars, Smoothing;
        internal static ConfigEntry<bool> Thirds, DirectWeapons, DirectShooters;
        internal static ConfigEntry<int> DirectRest, PlaneLights;
        internal static ConfigEntry<bool> Marks, Fires, Ruins, Flares, Puffs, Screens, Sound, Lamps;
        internal static ConfigEntry<float> Volume, CockpitLamp;
        internal static ConfigEntry<string> Motion;
        internal static ConfigEntry<int> ShakeKind, Look, VideoHeight, VideoFps;
        internal static ConfigEntry<bool> BlastShake;
        internal static ConfigEntry<float> Glide, HeadGlide, ShakeSize, LookStrength, Exposure, Contrast, Saturation, Warmth, Vignette, Glow, Grain, Fringe, Lens;

        internal static readonly List<KeyBind> Keys = new List<KeyBind>();
        internal static KeyBind Studio, Record, Hide, Marker, Play, Back, Forward, FrameBack, FrameForward, Slower, Faster, Reverse,
            LoopIn, LoopOut, LoopOff, NextTarget, PreviousTarget, AddRail, AddScene, PlayEdit, BarsKey, LampsKey, SoundKey, MapKey, LockKey;
        internal static readonly KeyBind[] Shots = new KeyBind[7];

        internal static void Load(ConfigFile file)
        {
            RecordHead = file.Bind("Recording", "Record head tracking", true, "Saves where you look in the cockpit (TrackIR, OpenTrack, Tobii or mouse).");
            AutoRecord = file.Bind("Recording", "Record every flight", false, "Starts a recording by itself when you spawn in an aircraft.");
            FollowHead = file.Bind("Replay", "Follow recorded head movement", true, "The cockpit camera moves as your head did. Your live TrackIR and mouse cannot move it.");
            Tracers = file.Bind("Replay", "Tracers", true, "Draws gunfire.");
            Blasts = file.Bind("Replay", "Explosions", true, "Plays warhead explosions.");
            Trails = file.Bind("Replay", "Missile smoke", true, "Draws missile smoke trails.");
            Fires = file.Bind("Replay", "Fires", true, "Shows burning and smoking damage.");
            Marks = file.Bind("Replay", "Damage marks", true, "Shows holes and scorching on hit parts.");
            Ruins = file.Bind("Replay", "Destroyed buildings", true, "Shows buildings that were destroyed.");
            Flares = file.Bind("Replay", "Flares and chaff", true, "Shows flares and chaff.");
            Puffs = file.Bind("Replay", "Bullet hits", true, "Shows dust, sparks and splashes where rounds land.");
            Screens = file.Bind("Replay", "Cockpit screens", true, "Runs the cockpit screens from the recorded flight.");
            Sound = file.Bind("Replay", "Sound", true, "Plays engines, guns and explosions.");
            Volume = file.Bind("Replay", "Volume", 0.8f, new ConfigDescription("Loudness of a replay.", new AcceptableValueRange<float>(0f, 1f)));
            PlaneLights = file.Bind("Lights", "Aircraft lights", 0, new ConfigDescription("0 as recorded, 1 always on, 2 always off.", new AcceptableValueRange<int>(0, 2)));
            CockpitLamp = file.Bind("Lights", "Cockpit light", 0f, new ConfigDescription("Extra light inside the cockpit.", new AcceptableValueRange<float>(0f, 3f)));
            Lamps = file.Bind("Lights", "Studio lights", true, "Turns the lights you placed on or off together.");
            SkipSeconds = file.Bind("Replay", "Skip seconds", 10, new ConfigDescription("How far the skip buttons jump.", new AcceptableValueRange<int>(1, 120)));
            FlightData = file.Bind("Screen", "Flight data", true, "Shows speed, altitude, heading and G of the followed unit.");
            NameTags = file.Bind("Screen", "Name tags", false, "Shows names above units.");
            Bars = file.Bind("Screen", "Black bars", 0f, new ConfigDescription("Cinema bars as a picture shape: 0 is off, 2.39 is widescreen.", new AcceptableValueRange<float>(0f, 3f)));
            Thirds = file.Bind("Screen", "Framing guides", false, "Rule-of-thirds lines. Hidden together with the menus.");
            Theme = file.Bind("Screen", "Colour theme", 0, new ConfigDescription("Index of the colour theme.", new AcceptableValueRange<int>(0, 5)));
            UiScale = file.Bind("Screen", "Menu size", 1f, new ConfigDescription("Size of the menus.", new AcceptableValueRange<float>(0.7f, 1.5f)));
            Motion = file.Bind("Screen", "Animations", "Smooth", "Smooth, Quick or Off.");
            RecPlace = file.Bind("Screen", "REC light place", 0, new ConfigDescription("0 top middle, 1 top left, 2 top right, 3 bottom left, 4 bottom right, 5 hidden, 6 where you dragged it.", new AcceptableValueRange<int>(0, 6)));
            RecX = file.Bind("Screen", "REC light across", 0.5f, new ConfigDescription("Where you dragged the REC light: 0 left, 1 right.", new AcceptableValueRange<float>(0f, 1f)));
            RecY = file.Bind("Screen", "REC light up", 1f, new ConfigDescription("Where you dragged the REC light: 0 bottom, 1 top.", new AcceptableValueRange<float>(0f, 1f)));
            Hints = file.Bind("Screen", "Hints", true, "Shows what a button does when you point at it.");
            FadeMenus = file.Bind("Screen", "Fade menus while watching", true, "The menus fade out while a replay plays and you do not touch mouse or keyboard.");
            Fov = file.Bind("Camera", "Zoom", 60f, new ConfigDescription("Field of view in degrees.", new AcceptableValueRange<float>(5f, 110f)));
            LookSpeed = file.Bind("Camera", "Look speed", 1f, new ConfigDescription("Mouse look speed.", new AcceptableValueRange<float>(0.1f, 4f)));
            FlySpeed = file.Bind("Camera", "Fly speed", 60f, new ConfigDescription("Free camera speed in metres per second.", new AcceptableValueRange<float>(1f, 2000f)));
            Smoothing = file.Bind("Camera", "Smoothing", 0.35f, new ConfigDescription("How softly cameras move.", new AcceptableValueRange<float>(0f, 1.5f)));

            ConfigEntry<float> Part(string section, string name, float usual, float low, float high, string about) => file.Bind(section, name, usual, new ConfigDescription(about, new AcceptableValueRange<float>(low, high)));
            Glide = Part("Camera", "Smoothness", 0.25f, 0, 1.5f, "How gently the camera starts, stops and turns.");
            HeadGlide = Part("Camera", "Head smoothness", 0, 0, 1, "Calms the recorded head movement in the cockpit.");
            ShakeKind = file.Bind("Camera", "Shake", 0, new ConfigDescription("0 off, 1 handheld, 2 rough, 3 engine.", new AcceptableValueRange<int>(0, 3)));
            ShakeSize = Part("Camera", "Shake strength", 1, 0.1f, 3, "How strongly the camera shakes.");
            BlastShake = file.Bind("Camera", "Shake from explosions", false, "Explosions near the camera shake it.");
            Look = file.Bind("Picture", "Look", 0, new ConfigDescription("Index of the colour look, 0 is natural.", new AcceptableValueRange<int>(0, Core.Looks.All.Length - 1)));
            LookStrength = Part("Picture", "Look strength", 1, 0, 1.5f, "How strongly the look shows.");
            Exposure = Part("Picture", "Brightness", 0, -3, 3, "Added to the look, in stops.");
            Contrast = Part("Picture", "Contrast", 0, -60, 60, "Added to the look.");
            Saturation = Part("Picture", "Colour", 0, -100, 100, "Added to the look.");
            Warmth = Part("Picture", "Warmth", 0, -100, 100, "Added to the look.");
            Vignette = Part("Picture", "Dark edges", 0, 0, 1, "Added to the look.");
            Glow = Part("Picture", "Glow", 0, 0, 1, "Added to the look.");
            Grain = Part("Picture", "Film grain", 0, 0, 1, "Added to the look.");
            Fringe = Part("Picture", "Colour fringes", 0, 0, 1, "Added to the look.");
            VideoHeight = file.Bind("Video", "Picture height", 1080, new ConfigDescription("Height of a saved video, 0 is as large as the screen.", new AcceptableValueList<int>(0, 720, 1080)));
            VideoFps = file.Bind("Video", "Frames per second", 60, new ConfigDescription("Frames per second of a saved video.", new AcceptableValueList<int>(30, 60)));
            Lens = Part("Picture", "Lens curve", 0, -1, 1, "Added to the look.");

            DirectWeapons = file.Bind("Director", "Follow weapons", true, "The Director follows missiles, rockets and bombs fired by the unit you are watching.");
            DirectRest = file.Bind("Director", "Weapon cooldown", 30, new ConfigDescription("Seconds before the Director follows another weapon.", new AcceptableValueRange<int>(0, 300)));
            DirectShooters = file.Bind("Director", "Show enemy shots", true, "The Director cuts to an enemy just before it fires at the unit you are watching.");

            Studio = Key(file, "Open or close R3PLAY", KeyCode.F8, false);
            ConfigEntry<int> layout = file.Bind("Keys", "Key layout", 0, "Used once when the standard keys change.");
            if (layout.Value < 1) { if (Studio.Entry.Value == KeyCode.F7) Studio.Entry.Value = KeyCode.F8; layout.Value = 1; }
            Record = Key(file, "Start or stop recording", KeyCode.I, false);
            if (layout.Value < 2)
            {
                if (Record.Entry.Value == KeyCode.F9) Record.Entry.Value = KeyCode.I;
                layout.Value = 2;
            }
            Marker = Key(file, "Drop a marker while recording", KeyCode.F6, false);
            Hide = Key(file, "Hide or show everything", KeyCode.F10);
            Play = Key(file, "Play or pause", KeyCode.Space);
            Back = Key(file, "Skip back", KeyCode.LeftArrow);
            Forward = Key(file, "Skip forward", KeyCode.RightArrow);
            FrameBack = Key(file, "Step back one frame", KeyCode.Comma);
            FrameForward = Key(file, "Step forward one frame", KeyCode.Period);
            Slower = Key(file, "Slower", KeyCode.Minus);
            Faster = Key(file, "Faster", KeyCode.Equals);
            Reverse = Key(file, "Play backwards", KeyCode.Backspace);
            LoopIn = Key(file, "Loop start", KeyCode.LeftBracket);
            LoopOut = Key(file, "Loop end", KeyCode.RightBracket);
            LoopOff = Key(file, "Clear loop", KeyCode.Backslash);
            NextTarget = Key(file, "Next player", KeyCode.PageDown);
            PreviousTarget = Key(file, "Previous player", KeyCode.PageUp);
            AddRail = Key(file, "Add camera path point", KeyCode.K);
            AddScene = Key(file, "Add scene to my edit", KeyCode.V);
            PlayEdit = Key(file, "Play or stop my edit", KeyCode.P);
            BarsKey = Key(file, "Black bars on or off", KeyCode.B);
            LampsKey = Key(file, "Studio lights on or off", KeyCode.L);
            MapKey = Key(file, "Open or close the map", KeyCode.M);
            SoundKey = Key(file, "Sound on or off", KeyCode.N);
            LockKey = Key(file, "Lock on to who I follow", KeyCode.T);
            if (layout.Value < 3)
            {
                if (SoundKey.Entry.Value == KeyCode.M) SoundKey.Entry.Value = KeyCode.N;
                layout.Value = 3;
            }

            for (int i = 0; i < Shots.Length; i++) Shots[i] = Key(file, Game.CameraCrew.ShotNames[i] + " camera", KeyCode.Alpha1 + i);
        }

        private static KeyBind Key(ConfigFile file, string label, KeyCode key, bool replayOnly = true)
        {
            var bind = new KeyBind { Label = label, ReplayOnly = replayOnly, Entry = file.Bind("Keys", label, key) };
            Keys.Add(bind);
            return bind;
        }

        internal static List<string> OtherMods()
        {
            var found = new List<string>();
            foreach (var plugin in BepInEx.Bootstrap.Chainloader.PluginInfos.Values)
            {
                if (plugin.Instance == null || plugin.Metadata.GUID == Plugin.Id) continue;
                foreach (var entry in plugin.Instance.Config)
                {
                    object value = entry.Value.BoxedValue;
                    KeyCode key = value is KeyCode code ? code : value is KeyboardShortcut shortcut ? shortcut.MainKey : KeyCode.None;
                    KeyBind mine = key == KeyCode.None ? null : Keys.Find(k => !k.ReplayOnly && k.Entry.Value == key);
                    if (mine != null) found.Add($"{KeyBind.Pretty(key)} is also used by {plugin.Metadata.Name} ({entry.Key.Key})");
                }
            }
            return found;
        }

        internal static KeyBind Clash(KeyBind bind, KeyCode key) => key == KeyCode.None ? null : Keys.Find(k => k != bind && k.Entry.Value == key);
    }
}
