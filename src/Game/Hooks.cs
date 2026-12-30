using System;
using HarmonyLib;
using UnityEngine;

namespace R3.Game
{
    [HarmonyPatch(typeof(BulletSim), nameof(BulletSim.AddBullet))]
    internal static class TracerFired
    {
        private static void Postfix(BulletSim __instance, Transform muzzle, bool tracer, Color tracerColor)
        {
            if (!tracer || Recorder.Current?.Running != true || __instance.bullets.Count == 0 || muzzle == null) return;
            Recorder.Current.Fired(__instance.bullets[__instance.bullets.Count - 1], muzzle.position, tracerColor);
        }
    }

    [HarmonyPatch(typeof(BulletSim.Bullet), nameof(BulletSim.Bullet.Remove))]
    internal static class TracerLanded
    {
        private static void Prefix(BulletSim.Bullet __instance) => Recorder.Current?.Landed(__instance);
    }

    [HarmonyPatch(typeof(Missile), nameof(Missile.UserCode_RpcDetonate_897349600))]
    internal static class MissileExploded
    {
        private static void Postfix(Missile __instance, bool armed, bool hitArmor, bool hitTerrain, Vector3 normal) =>
            Recorder.Current?.Exploded(__instance, armed, hitArmor, hitTerrain, normal);
    }

    [HarmonyPatch(typeof(ChatBox), nameof(ChatBox.Open))]
    internal static class ChatOpened
    {
        private static bool Prefix() => Stage.Current == null;
    }

    [HarmonyPatch(typeof(DamageParticles), nameof(DamageParticles.Awake))]
    internal static class FireLit
    {
        private static bool Prefix() => !Effects.Placing;
        private static void Postfix(DamageParticles __instance)
        {
            if (!Effects.Placing) Recorder.Current?.Ignited(__instance);
        }
    }

    [HarmonyPatch(typeof(GroundVehicle), nameof(GroundVehicle.SpawnWreckage))]
    internal static class VehicleWrecked
    {
        private static void Postfix(GroundVehicle __instance) => Recorder.Current?.Wrecked(__instance);
    }

    [HarmonyPatch(typeof(MapBuilding), nameof(MapBuilding.Destruct))]
    internal static class HouseDestroyed
    {
        private static void Prefix(MapBuilding __instance) => Recorder.Current?.HouseFell(__instance);
    }

    [HarmonyPatch(typeof(IRFlare), nameof(IRFlare.LaunchFlare))]
    internal static class FlareDropped
    {
        private static void Postfix(IRFlare __instance, Transform launchPoint, Vector3 launchVelocity) => Recorder.Current?.Dropped(__instance.name, launchPoint.position, launchVelocity);
    }

    [HarmonyPatch(typeof(SpecialFlare), nameof(SpecialFlare.LaunchFlare))]
    internal static class SpecialFlareDropped
    {
        private static void Postfix(SpecialFlare __instance, Transform launchPoint, Vector3 launchVelocity) => Recorder.Current?.Dropped(__instance.name, launchPoint.position, launchVelocity);
    }

    [HarmonyPatch(typeof(RadarChaff), nameof(RadarChaff.LaunchChaff))]
    internal static class ChaffDropped
    {
        private static void Postfix(RadarChaff __instance, Transform launchPoint, Vector3 launchVelocity) => Recorder.Current?.Dropped(__instance.name, launchPoint.position, launchVelocity);
    }

    [HarmonyPatch(typeof(ParticleEffectManager.PrefabEffect), nameof(ParticleEffectManager.PrefabEffect.Play))]
    internal static class PuffPlayed
    {
        private static void Prefix(ParticleEffectManager.PrefabEffect __instance, Vector3 position, Quaternion rotation)
        {
            if (Recorder.Current?.Running == true && __instance.gameObject != null) Recorder.Current.Puffed(__instance.gameObject.name, position, rotation);
        }
    }

    [HarmonyPatch(typeof(GameplayUI))]
    internal static class QuietMenus
    {
        [HarmonyPrefix, HarmonyPatch(nameof(GameplayUI.ShowJoinMenu))] private static bool Join() => !Stage.Busy;
        [HarmonyPrefix, HarmonyPatch(nameof(GameplayUI.PauseGame))] private static bool Pause() => !Stage.Busy;
        [HarmonyPrefix, HarmonyPatch(nameof(GameplayUI.CheckShowSpectatorPanel))] private static bool Spectator() => !Stage.Busy;
        [HarmonyPrefix, HarmonyPatch(nameof(GameplayUI.ShowSelectAirbase))] private static bool Airbase() => !Stage.Busy;
    }

    [HarmonyPatch(typeof(DynamicMap), nameof(DynamicMap.Maximize))]
    internal static class QuietMap
    {
        private static bool Prefix() => !Stage.Busy || GameMap.Opening;
    }

    [HarmonyPatch(typeof(ExtraUiInput), nameof(ExtraUiInput.Update))]
    internal static class QuietMapKeys
    {
        private static bool Prefix() => !Stage.Busy;
    }

    [HarmonyPatch(typeof(DynamicMap), nameof(DynamicMap.JumpCameraTo))]
    internal static class QuietMapJump
    {
        private static bool Prefix() => !Stage.Busy;
    }

    [HarmonyPatch(typeof(ACMITelemetryManager), nameof(ACMITelemetryManager.ShouldAutoStartRecording))]
    internal static class NoTelemetry
    {
        private static void Postfix(ref bool __result) { if (Stage.Busy) __result = false; }
    }
}
