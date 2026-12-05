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
// 2026-12-02: the Liquid body also gets a shader outline (OutlineFor, below).
// 2026-12-03 (docs/NEW_BIOMES_AIR_VIRUS.md section 3, board ArtHandoff/NouveauxBiomes/planche-rotation-couleurs.png):
// - Air (a blue soap bubble, source 215, window 50) keeps the original image for teal (1); only the blue heart rotates,
//   the pink and yellow iridescent reflections lie outside the window and stay. (Superseded on 2026-12-05, below.)
// - Virus (violet / magenta, source 315, window 180) keeps the original image for violet (3); the whole image rotates.
// - The direction rule above assumes the bright side of the image is on the positive side of its source hue (true for the
//   red and yellow images). BrightSide gives that side per image (the bubble's is the negative one, toward cyan) and is
//   multiplied into the direction. It is a fixed table, not derived from the source hue: a derivation from the luminance
//   of the hue gives the wrong sign for the virus at 315.
// 2026-12-05 (designer request): the Air bubble is no longer recolored. It keeps its original image for every palette
// index, the human's color and the rivals' alike (AlwaysOriginal, folded into KeepsOriginal so ParamsFor, PearlView and
// its fallback tint all follow it); the face is drawn as before. Its SourceHueDeg, WindowDeg and BrightSide entries stay
// in the tables but no longer change the picture. The four other characters are unchanged.
using UnityEngine;

namespace PainterIO.Runtime
{
    public static class CharacterRecolor
    {
        /// <summary>Dominant hue of each character image (degrees), by BiomeId (Liquid, Fire, Electric, Air, Virus).</summary>
        public static readonly float[] SourceHueDeg = { 5f, 30f, 48f, 215f, 315f };

        /// <summary>Half width of the recolored hue window around the source hue (degrees), by BiomeId.</summary>
        public static readonly float[] WindowDeg = { 50f, 60f, 40f, 50f, 180f };

        /// <summary>
        /// Sign of the bright side of each character image relative to its source hue (+1: the brighter colors lie at
        /// higher hues), by BiomeId. Multiplied into the rotation direction (hues.w).
        /// </summary>
        public static readonly float[] BrightSide = { 1f, 1f, 1f, -1f, 1f };

        /// <summary>
        /// True for the characters drawn as their original image whatever the player's color: no hue rotation, no tint
        /// (Air, designer request 2026-12-05).
        /// </summary>
        public static bool AlwaysOriginal(BiomeId biome) => biome == BiomeId.Air;

        /// <summary>True when this character keeps its original image for this palette index (0 Coral, 1 Teal, 2 Saffron, 3 Violet).</summary>
        public static bool KeepsOriginal(BiomeId biome, int colorIndex)
        {
            if (AlwaysOriginal(biome)) return true;
            switch (biome)
            {
                case BiomeId.Electric: return colorIndex == 1 || colorIndex == 2;
                case BiomeId.Virus: return colorIndex == 3;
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
            float side = b < BrightSide.Length ? BrightSide[b] : 1f;
            hues = new Vector4(SourceHueDeg[b] / 360f, target, WindowDeg[b] / 360f, (mirror ? -1f : 1f) * side);
            shade = new Vector4(yellow ? 0.5f : 1f, red ? 0.3f : 1f, yellow ? 0f : 1f, 0f);
        }

        /// <summary>
        /// The sprite tint used instead of the recolor when the shader is missing (sRGB): white for palette index 0 and for
        /// the characters that always keep their image (AlwaysOriginal), else white 55 % of the way to the player's color.
        /// </summary>
        public static Color FallbackTint(BiomeId biome, int colorIndex, Color playerColor)
        {
            return colorIndex == 0 || AlwaysOriginal(biome) ? Color.white : Color.Lerp(Color.white, playerColor, .55f);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Outline of the Liquid character (designer request 2026-12-02): its red glassy body melted into a domain of a close
        // color. The Fire image has its own contour (dark flame edges and a charred ring) and the Electric one its blue
        // halo, so only the Liquid body gets the shader outline: a dark rim in a deep shade of the player's color outside
        // the silhouette and a thin light edge just inside it (CharacterRecolor.shader). Widths are fractions of the
        // texture WIDTH (the image is 1536 px wide, so 0.0195 is 30 px; the ball radius is about 337 px).

        /// <summary>Width of the dark rim outside the Liquid silhouette, as a fraction of the texture width.</summary>
        public static float LiquidRimWidth = 30f / 1536f;

        /// <summary>Width of the light edge inside the Liquid silhouette, as a fraction of the texture width.</summary>
        public static float LiquidEdgeWidth = 12f / 1536f;

        /// <summary>Opacity of the dark rim where it is solid (near the body).</summary>
        public static float LiquidRimOpacity = 0.92f;

        /// <summary>How far the light edge lifts the body's color toward white (0..1).</summary>
        public static float LiquidEdgeLight = 0.45f;

        /// <summary>Brightness (HSV value) of the rim as a share of the player's color brightness.</summary>
        public static float LiquidRimValue = 0.3f;

        /// <summary>Saturation added to the rim (on top of the player's color saturation).</summary>
        public static float LiquidRimSaturationBoost = 0.1f;

        /// <summary>
        /// True for the characters drawn with the shader outline (Liquid only). The Air and Virus bodies carry their own
        /// rim (the bubble's light iridescent ring, the virus's dark magenta membrane edge) that already reads on a domain
        /// of their own color (checked on the recolor board, 2026-12-03).
        /// </summary>
        public static bool HasOutline(BiomeId biome) => biome == BiomeId.Liquid;

        /// <summary>
        /// The outline parameters of a character drawn in this sRGB player color, for a body texture of that size:
        /// outline (on, rim opacity, edge light, 0), size (rim width u, rim width v, edge width u, edge width v in texture
        /// uv) and the rim color (sRGB: set it with SetColor). Everything is zero (no outline) for Fire and Electric or
        /// without a texture.
        /// </summary>
        public static void OutlineFor(BiomeId biome, Color playerColor, int textureWidth, int textureHeight,
            out Vector4 outline, out Vector4 size, out Color rimColor)
        {
            if (!HasOutline(biome) || textureWidth <= 0 || textureHeight <= 0)
            {
                outline = Vector4.zero;
                size = Vector4.zero;
                rimColor = Color.black;
                return;
            }
            float aspect = (float)textureWidth / textureHeight;
            outline = new Vector4(1f, Mathf.Clamp01(LiquidRimOpacity), Mathf.Clamp01(LiquidEdgeLight), 0f);
            size = new Vector4(LiquidRimWidth, LiquidRimWidth * aspect, LiquidEdgeWidth, LiquidEdgeWidth * aspect);
            rimColor = RimColor(playerColor);
        }

        /// <summary>The dark rim of a player color (sRGB): same hue, a little more saturated, LiquidRimValue of its brightness.</summary>
        public static Color RimColor(Color playerColor)
        {
            Color.RGBToHSV(playerColor, out float h, out float s, out float v);
            Color c = Color.HSVToRGB(h, Mathf.Clamp01(s + LiquidRimSaturationBoost), Mathf.Clamp01(v * LiquidRimValue));
            c.a = 1f;
            return c;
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
