using R3.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace R3.Game
{
    internal sealed class Filters
    {
        private readonly VolumeProfile profile;
        private readonly Volume volume;
        private readonly ColorAdjustments colour;
        private readonly WhiteBalance balance;
        private readonly ShadowsMidtonesHighlights tones;
        private readonly Vignette vignette;
        private readonly Bloom bloom;
        private readonly FilmGrain grain;
        private readonly ChromaticAberration fringe;
        private readonly LensDistortion lens;
        private readonly LayerMask seenBy;

        internal Filters(Transform parent)
        {
            CameraStateManager cam = SceneSingleton<CameraStateManager>.i;
            Volume game = cam.GetPostProcessVolume();
            var thing = new GameObject("R3 filters") { layer = game != null ? game.gameObject.layer : cam.gameObject.layer };
            thing.transform.SetParent(parent, false);
            volume = thing.AddComponent<Volume>();
            volume.isGlobal = true; volume.priority = 10000; volume.weight = 1;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            volume.sharedProfile = profile;
            colour = profile.Add<ColorAdjustments>(); balance = profile.Add<WhiteBalance>(); tones = profile.Add<ShadowsMidtonesHighlights>();
            vignette = profile.Add<Vignette>(); bloom = profile.Add<Bloom>(); grain = profile.Add<FilmGrain>();
            fringe = profile.Add<ChromaticAberration>(); lens = profile.Add<LensDistortion>();
            seenBy = 1 << thing.layer;
            if (cam.mainCamera.TryGetComponent(out UniversalAdditionalCameraData data)) seenBy = data.volumeLayerMask;
        }

        private static Look Own => new Look
        {
            Exposure = Settings.Exposure.Value, Contrast = Settings.Contrast.Value, Saturation = Settings.Saturation.Value, Warmth = Settings.Warmth.Value,
            Vignette = Settings.Vignette.Value, Glow = Settings.Glow.Value, Grain = Settings.Grain.Value, Fringe = Settings.Fringe.Value, Lens = Settings.Lens.Value,
        };

        internal void Tick(int chosen)
        {
            if (chosen < 0) chosen = Settings.Look.Value;
            bool goggles = NightVision.i != null && NightVision.i.postProcessing.enabled;
            if (volume.enabled == goggles) volume.enabled = !goggles;
            if (goggles) return;
            Look look = Looks.All[Mathf.Clamp(chosen, 0, Looks.All.Length - 1)].Mix(Settings.LookStrength.Value, Own);
            Under();
            Set(colour.postExposure, look.Exposure, exposure);
            Set(colour.contrast, look.Contrast, contrast);
            Set(colour.saturation, look.Saturation, saturation);
            Set(balance.temperature, look.Warmth, 0);
            Set(vignette.intensity, look.Vignette * 0.9f, edges);
            vignette.smoothness.overrideState = vignette.intensity.overrideState; vignette.smoothness.value = 0.45f;
            Set(bloom.intensity, look.Glow * 3, shine);
            Set(grain.intensity, look.Grain, noise);
            grain.type.overrideState = grain.intensity.overrideState; grain.type.value = FilmGrainLookup.Medium3;
            Set(fringe.intensity, look.Fringe, 0);
            float bend = look.Lens * 0.35f;
            Set(lens.intensity, bend, 0);
            lens.scale.overrideState = lens.intensity.overrideState; lens.scale.value = Cover(bend);
            Tone(tones.shadows, look.Shadows); Tone(tones.highlights, look.Highlights);

        }

        private float exposure, contrast, saturation, edges, shine, noise;

        private void Under()
        {
            exposure = contrast = saturation = edges = shine = noise = 0;
            foreach (Volume v in VolumeManager.instance.GetVolumes(seenBy))
            {
                if (v == volume || !v.enabled || !v.isGlobal || v.weight <= 0) continue;
                VolumeProfile p = v.HasInstantiatedProfile() ? v.profile : v.sharedProfile;
                if (p == null) continue;
                float w = Mathf.Clamp01(v.weight);
                if (p.TryGet(out ColorAdjustments c) && c.active) { Blend(ref exposure, c.postExposure, w); Blend(ref contrast, c.contrast, w); Blend(ref saturation, c.saturation, w); }
                if (p.TryGet(out Vignette e) && e.active) Blend(ref edges, e.intensity, w);
                if (p.TryGet(out Bloom b) && b.active) Blend(ref shine, b.intensity, w);
                if (p.TryGet(out FilmGrain g) && g.active) Blend(ref noise, g.intensity, w);
            }
        }

        private static void Blend(ref float now, VolumeParameter<float> to, float weight) { if (to.overrideState) now = Mathf.Lerp(now, to.value, weight); }

        private static float Cover(float bend)
        {
            if (bend < 0.01f) return 1;
            const float corner = 0.7071f;
            float angle = Mathf.Deg2Rad * 160 * bend;
            return corner * angle / Mathf.Atan(corner * 2 * Mathf.Tan(angle / 2));
        }

        private static void Set(VolumeParameter<float> to, float change, float under)
        {
            to.overrideState = Mathf.Abs(change) > 0.001f;
            to.value = under + change;
        }

        private static void Tone(Vector4Parameter to, Vec push)
        {
            to.overrideState = push.Length > 0.001f;
            to.value = new Vector4(1 + push.X, 1 + push.Y, 1 + push.Z, 0);
        }

        internal static void Unmask() { if (NightVision.i != null && NightVision.i.postProcessing.enabled) NightVision.Toggle(); }

        internal void Close()
        {
            if (volume != null) Object.Destroy(volume.gameObject);
            if (profile == null) return;
            foreach (VolumeComponent part in profile.components) Object.Destroy(part);
            Object.Destroy(profile);
        }
    }
}
