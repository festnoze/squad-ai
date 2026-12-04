// Contract 25 (five biomes, docs/NEW_BIOMES_AIR_VIRUS.md): the Air biome (id 3): banks of soap foam (a tangle of soap
// bubbles, designer request 2026-12-04; it was a bank of mist) on a dusk sky, drawn by AirComposite / AirBead /
// AirOverlay (Resources/Shaders) and AirFx, heard through AirSfx. Until a shader of that name exists,
// BiomeTheme.LoadShader falls back to the liquid one.
// The look is soft and not emissive: no bloom on High, and the shaders keep everything but the gust (the retraction
// front) at or below linear 0.8. The shaders read PlayerColors and SecondaryColors (the pale film of each player's
// bubbles) through _PIO_Colors / _PIO_SecondaryColors, and FoamParams through _PIO_BiomeParams.
using UnityEngine;

namespace PainterIO.Runtime
{
    public static class AirTheme
    {
        /// <summary>Reach of the loose bubbles past the contour of a bank, world units (AirComposite; at most 0.5). The
        /// biome mix copies a guest's picture up to about 0.33 u outside its contour, so a longer reach is cut there.</summary>
        public const float LooseBubbleReach = 0.35f;

        /// <summary>Strength of the iridescent soap film line and sheen along the edge of a bank, 0..1.</summary>
        public const float FilmStrength = 0.75f;

        /// <summary>Strength of the small bubbles carried by a thread, 0..1.</summary>
        public const float ThreadBubbles = 1f;

        /// <summary>Contrast of the foam of a bank: how deep the color is between the bubbles and how pale their limbs
        /// are (1 = as designed, 0 = no shading, only the film lines and the glints; at most 2).</summary>
        public const float FoamContrast = 1f;

        /// <summary>How far the pale film of a player's bubbles goes toward white (SecondaryColors).</summary>
        public const float PaleTowardWhite = 0.55f;

        /// <summary>The foam parameters as published in _PIO_BiomeParams: (loose bubble reach, film strength, thread
        /// bubbles, foam contrast). An all-zero vector makes AirComposite use its own defaults (the same values).</summary>
        public static readonly Vector4 FoamParams = new Vector4(LooseBubbleReach, FilmStrength, ThreadBubbles, FoamContrast);

        public static BiomeTheme Create()
        {
            // Designer decision 2026-12-03: the liquid palette unchanged (coral, teal, saffron, lilac). The character
            // recolor of this biome (CharacterRecolor) was validated against these four hues.
            var players = (Color[])Palette.Colors.Clone();
            // The pale film of each player's bubbles and the strands of its ribbon.
            var pale = new Color[players.Length];
            for (int i = 0; i < players.Length; i++)
            {
                pale[i] = Color.Lerp(players[i], Color.white, PaleTowardWhite);
                pale[i].a = 1f;
            }
            var t = new BiomeTheme
            {
                Id = BiomeId.Air,
                NameKey = "biome.air",
                CompositeShader = "AirComposite",
                BeadShader = "AirBead",
                OverlayShader = "AirOverlay",
                PlayerColors = players,
                SecondaryColors = pale,
                Ground = new Color32(0x1A, 0x20, 0x36, 0xFF),          // deep dusk sky, dark and desaturated
                OutsideArena = Palette.OutsideArena,                   // #B4B9C1, shared light grey (border_neon)
                UiAccent = new Color32(0xE4, 0xF2, 0xFF, 0xFF),        // pale sky white
                FillDuration = 0.45f,
                BloomOnHigh = false,                                   // soft, not emissive
                ShaderParams = FoamParams,
            };
            return t;
        }
    }
}
