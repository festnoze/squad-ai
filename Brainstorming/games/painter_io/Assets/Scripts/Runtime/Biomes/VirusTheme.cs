// Contract 25 (five biomes, docs/NEW_BIOMES_AIR_VIRUS.md): the Virus biome (id 4): living tissue of packed cells with budding edges on a dark culture medium, drawn by
// VirusComposite / VirusBead / VirusOverlay (Resources/Shaders) and VirusFx, heard through VirusSfx. If a shader of
// that name is missing, BiomeTheme.LoadShader falls back to the liquid one.
// The shaders read PlayerColors and SecondaryColors (the membrane tints) through _PIO_Colors / _PIO_SecondaryColors, and
// ShaderParams through _PIO_BiomeParams (published by LiquidRenderer, and by BiomeMixRenderer for a guest domain).
using UnityEngine;

namespace PainterIO.Runtime
{
    public static class VirusTheme
    {
        /// <summary>Tissue cells per world unit (VirusComposite: 1.6 gives cells about 0.6 u across).</summary>
        public const float CellFrequency = 1.6f;

        /// <summary>Glow level of the membranes, the rim, the filament skin and the glow on the medium (1 = as designed).</summary>
        public const float MembraneGlow = 1f;

        /// <summary>
        /// Size factor of the budding cells of a domain edge: 1 = the designed size (buds of 0.17 to 0.26 u radius, about
        /// 0.2 u past the contour). VirusComposite caps it at 1.1 so that a bud never shows away from its domain.
        /// </summary>
        public const float BudSize = 1f;

        /// <summary>Rate of the tissue animation: the slow pulse, the drift of the cells, the life cycle of the buds.</summary>
        public const float PulseRate = 1f;

        /// <summary>The tissue parameters as published in _PIO_BiomeParams: (cell frequency, glow, bud amplitude, rate).</summary>
        public static Vector4 TissueParams => new Vector4(CellFrequency, MembraneGlow, BudSize, PulseRate);

        public static BiomeTheme Create()
        {
            var t = new BiomeTheme
            {
                Id = BiomeId.Virus,
                NameKey = "biome.virus",
                CompositeShader = "VirusComposite",
                BeadShader = "VirusBead",
                OverlayShader = "VirusOverlay",
                // Designer decision 2026-12-03: the liquid palette unchanged (coral, teal, saffron, lilac). The character
                // recolor of this biome (CharacterRecolor) was validated against these four hues.
                PlayerColors = (Color[])Palette.Colors.Clone(),
                // Membrane tints: a pale, luminous tint of each player color (cell membranes, the rim of a domain, the
                // skin of a filament, the highlight of a cell).
                SecondaryColors = new Color[]
                {
                    new Color32(0xFF, 0xC9, 0xB8, 0xFF),
                    new Color32(0xB4, 0xFF, 0xF1, 0xFF),
                    new Color32(0xFF, 0xEF, 0xA8, 0xFF),
                    new Color32(0xDD, 0xD2, 0xFF, 0xFF),
                },
                Ground = new Color32(0x16, 0x0D, 0x1D, 0xFF),          // dark culture medium, near black with a plum tint
                OutsideArena = Palette.OutsideArena,                   // #B4B9C1, shared light grey (border_neon)
                UiAccent = new Color32(0xF6, 0xDC, 0xF4, 0xFF),        // pale membrane pink
                FillDuration = 0.50f,
                // Emissive look: the rim of a domain, the fill flash and the antibody pulse go above 1 and bloom on High.
                // A little softer than Fire and Electric: the membranes cover the whole domain.
                BloomOnHigh = true,
                BloomThreshold = 1.1f,
                BloomIntensity = 0.7f,
                BloomScatter = 0.6f,
                ShaderParams = TissueParams,
            };
            return t;
        }
    }
}
