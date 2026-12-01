// Recolor rules of the biome character portraits (PearlView + CharacterRecolor.shader), validated on a preview grid on
// 2026-12-01 (3 characters x 4 palette colors):
// - Fire and Liquid are red at heart: the coral player (palette index 0) keeps the original image, every other color
//   (teal, saffron, violet) is recolored.
// - Electric keeps the original image for saffron (2) and teal (1), its nominal colors, and is recolored for coral (0) and
//   violet (3); only its yellow core moves, the blue halo stays.
// The hue rotation keeps the image's shading. Its direction is chosen per target (the hot, yellow side of the image goes to
// the brighter side of the target hue: mirror for teal, plain rotation for violet); a red target keeps only 30 % of the
// brightness correction (else pink); a yellow target squeezes the hue range by half and is never darkened (else green or
// olive).
using UnityEngine;

namespace PainterIO.Runtime
{
    public static class CharacterRecolor
    {
        /// <summary>Dominant hue of each character image (degrees), by BiomeId (Liquid, Fire, Electric).</summary>
        public static readonly float[] SourceHueDeg = { 5f, 30f, 48f };

        /// <summary>Half width of the recolored hue window around the source hue (degrees), by BiomeId.</summary>
        public static readonly float[] WindowDeg = { 50f, 60f, 40f };

        /// <summary>True when this character keeps its original image for this palette index (0 Coral, 1 Teal, 2 Saffron, 3 Violet).</summary>
        public static bool KeepsOriginal(BiomeId biome, int colorIndex)
        {
            switch (biome)
            {
                case BiomeId.Electric: return colorIndex == 1 || colorIndex == 2;
                default: return colorIndex == 0;
            }
        }

        /// <summary>
        /// The shader parameters for a character drawn in this sRGB player color: recolor (0 or 1), hues (source, target,
        /// window, direction; hues in 0..1) and shade (spread, lift share, darken).
        /// </summary>
        public static void ParamsFor(BiomeId biome, int colorIndex, Color playerColor, out float recolor, out Vector4 hues, out Vector4 shade)
        {
            int b = Mathf.Clamp((int)biome, 0, SourceHueDeg.Length - 1);
            Color.RGBToHSV(playerColor, out float target, out _, out _);
            bool red = HueDistance(target, 0f) < 30f / 360f;
            bool yellow = HueDistance(target, 50f / 360f) < 25f / 360f;
            bool mirror = HueLuma(target + 20f / 360f) < HueLuma(target - 20f / 360f);
            recolor = KeepsOriginal(biome, colorIndex) ? 0f : 1f;
            hues = new Vector4(SourceHueDeg[b] / 360f, target, WindowDeg[b] / 360f, mirror ? -1f : 1f);
            shade = new Vector4(yellow ? 0.5f : 1f, red ? 0.3f : 1f, yellow ? 0f : 1f, 0f);
        }

        private static float HueDistance(float a, float b) => Mathf.Abs(Mathf.Repeat(a - b + 0.5f, 1f) - 0.5f);

        /// <summary>Relative luminance of the fully saturated, full value color of this hue.</summary>
        private static float HueLuma(float hue)
        {
            Color c = Color.HSVToRGB(Mathf.Repeat(hue, 1f), 1f, 1f);
            return 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
        }
    }
}
