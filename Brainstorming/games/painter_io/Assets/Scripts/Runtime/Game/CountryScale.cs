// Contract 34 (designer request: "the countries must be 5 times bigger than now, with a configurable size"): the area
// factor of country rounds. "5 times bigger" is 5 times the AREA relative to the pawn and the screen (side x sqrt(5));
// the cell, the pawn speed, the head and trail sizes and the camera width do not change. Only GameSession.CreateRound with
// a country applies it: the classic square arena, the attract match, the probe, DevShot and every Core test keep x 1.
using System;
using PainterIO.Core;

namespace PainterIO.Runtime
{
    public static class CountryScale
    {
        /// <summary>The choices of the Options row "Taille des pays" / "Country size" (area factors).</summary>
        public static readonly int[] Choices = { 1, 2, 3, 5 };

        /// <summary>The default area factor (x2 since 2026-12-02, x1 before).</summary>
        public const int Default = 2;

        /// <summary>Range of the -countryScale launch flag (any value, not only the choices).</summary>
        public const double FlagMin = 1.0, FlagMax = ArenaScale.MaxAreaFactor;

        /// <summary>The nearest choice (a tie goes to the larger one; 0 or less gives the default).</summary>
        public static int Snap(int factor)
        {
            if (factor <= 0) return Default;
            int best = Choices[0];
            for (int k = 1; k < Choices.Length; k++)
            {
                if (Math.Abs(Choices[k] - factor) <= Math.Abs(best - factor)) best = Choices[k];
            }
            return best;
        }

        /// <summary>Index of a factor in Choices (of its nearest choice).</summary>
        public static int IndexOf(int factor)
        {
            int f = Snap(factor);
            for (int k = 0; k < Choices.Length; k++) if (Choices[k] == f) return k;
            return Choices.Length - 1;
        }

        /// <summary>The area factor of the next country round: -countryScale when given, else SaveData.CountryScale.</summary>
        public static double Current => LaunchArgs.CountryScale ?? SaveData.CountryScale;

        /// <summary>Arena half size (u) of a country round at the current factor (ArenaScale.HalfSizeFor).</summary>
        public static double HalfSize => ArenaScale.HalfSizeFor(Current);

        /// <summary>Sets config.ArenaHalfSize for a country round (call before EuropeCatalog.Country.Configure).</summary>
        public static void Apply(SimConfig config)
        {
            ArenaScale.Apply(config, Current);
        }
    }
}
