using System;
using BepInEx.Bootstrap;
using UnityEngine;

namespace R3.Game
{
    internal static class FlareMod
    {
        private static bool looked;
        private static Func<GameObject, Transform, Func<float, Vector3>, float, int, GameObject> make;
        private static Action<GameObject, float, bool> show;

        internal static GameObject Make(GameObject model, Transform parent, Func<float, Vector3> path, float life, int number)
        {
            if (!looked) Look();
            if (make == null) return null;
            try { return make(model, parent, path, life, number); }
            catch (Exception e) { make = null; Plugin.Log.LogWarning("Better Flares could not lend its look: " + e); return null; }
        }

        internal static void Show(GameObject flare, float age, bool steady) => show(flare, age, steady);

        private static void Look()
        {
            looked = true;
            try
            {
                if (!Chainloader.PluginInfos.TryGetValue("emptiedbankz.betterflares", out var mod) || mod.Instance == null) return;
                Type door = mod.Instance.GetType().Assembly.GetType("BetterFlares.Replays");
                if (door == null) { Plugin.Log.LogInfo("This Better Flares version is too old for replays."); return; }
                show = (Action<GameObject, float, bool>)Delegate.CreateDelegate(typeof(Action<GameObject, float, bool>), door.GetMethod("Show"));
                make = (Func<GameObject, Transform, Func<float, Vector3>, float, int, GameObject>)Delegate.CreateDelegate(typeof(Func<GameObject, Transform, Func<float, Vector3>, float, int, GameObject>), door.GetMethod("Make"));
                Plugin.Log.LogInfo("Replays use the flares of Better Flares.");
            }
            catch (Exception e) { make = null; Plugin.Log.LogWarning("Better Flares does not fit: " + e.Message); }
        }
    }
}
