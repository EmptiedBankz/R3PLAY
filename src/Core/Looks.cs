namespace R3.Core
{
    public struct Look
    {
        public string Name;
        public float Exposure, Contrast, Saturation, Warmth, Vignette, Glow, Grain, Fringe, Lens;
        public Vec Shadows, Highlights;

        public Look Mix(float strength, Look own) => new Look
        {
            Name = Name,
            Exposure = Exposure * strength + own.Exposure, Contrast = Limit(Contrast * strength + own.Contrast, 100),
            Saturation = Limit(Saturation * strength + own.Saturation, 100), Warmth = Limit(Warmth * strength + own.Warmth, 100),
            Vignette = Limit(Vignette * strength + own.Vignette, 1), Glow = Limit(Glow * strength + own.Glow, 1),
            Grain = Limit(Grain * strength + own.Grain, 1), Fringe = Limit(Fringe * strength + own.Fringe, 1), Lens = Limit(Lens * strength + own.Lens, 1),
            Shadows = Shadows * strength, Highlights = Highlights * strength,
        };

        private static float Limit(float v, float most) => v > most ? most : v < -most ? -most : v;
    }

    public static class Looks
    {
        public static readonly Look[] All =
        {
            new Look { Name = "Natural" },
            new Look { Name = "Cinematic", Contrast = 14, Saturation = -6, Vignette = 0.28f, Glow = 0.15f, Grain = 0.12f, Shadows = new Vec(-0.10f, 0.02f, 0.12f), Highlights = new Vec(0.10f, 0.03f, -0.08f) },
            new Look { Name = "Golden", Exposure = 0.1f, Contrast = 6, Saturation = 10, Warmth = 32, Vignette = 0.18f, Glow = 0.3f, Highlights = new Vec(0.08f, 0.03f, -0.06f) },
            new Look { Name = "Cold", Contrast = 10, Saturation = -18, Warmth = -30, Vignette = 0.22f, Shadows = new Vec(-0.05f, 0, 0.08f) },
            new Look { Name = "Vivid", Contrast = 14, Saturation = 32, Glow = 0.1f },
            new Look { Name = "War film", Contrast = 26, Saturation = -48, Warmth = 6, Vignette = 0.3f, Grain = 0.3f, Shadows = new Vec(-0.02f, 0.02f, 0) },
            new Look { Name = "Vintage", Exposure = 0.1f, Contrast = -12, Saturation = -22, Warmth = 22, Vignette = 0.34f, Glow = 0.2f, Grain = 0.4f, Fringe = 0.15f, Shadows = new Vec(0.08f, 0.02f, 0.04f) },
            new Look { Name = "Black & white", Contrast = 22, Saturation = -100, Vignette = 0.28f, Grain = 0.25f },
            new Look { Name = "Action cam", Contrast = 10, Saturation = 16, Fringe = 0.25f, Lens = 0.35f, Vignette = 0.1f },
        };
    }
}
