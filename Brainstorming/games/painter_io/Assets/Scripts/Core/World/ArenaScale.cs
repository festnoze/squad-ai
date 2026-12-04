// Configurable country size (contract 34): the arena of a round can be bigger than Tuning's 64 x 64 u box while the pawn,
// the trail, the cell and the camera keep their sizes. Pure helpers: the Core defaults (Tuning, SimConfig) never change;
// country rounds no longer use an area factor since rule v2.12 (CountrySizing, docs/COUNTRY_SIZE.md); this stays as size math.
using System;

namespace PainterIO.Core
{
    public static class ArenaScale
    {
        /// <summary>The area factor of the Core default arena (Tuning.ArenaHalfSize): x 1.</summary>
        public const double DefaultAreaFactor = 1.0;

        /// <summary>Largest area factor accepted (x 8: a 1448 x 1448 grid at CellSize 0.125).</summary>
        public const double MaxAreaFactor = 8.0;

        /// <summary>
        /// Arena half size for an AREA factor: baseHalfSize x sqrt(areaFactor), snapped to a whole number of cells so the
        /// grid side 2 HalfSize / CellSize is an exact even integer (cell edges on the origin, symmetric grid). x 1 returns
        /// baseHalfSize unchanged; a factor that is not finite or not &gt; 0 counts as x 1; above MaxAreaFactor counts as
        /// MaxAreaFactor. Examples at 32 u and 0.125 u: x 2 = 45.25 (724 cells), x 3 = 55.375 (886), x 5 = 71.5 (1144).
        /// </summary>
        public static double HalfSizeFor(double areaFactor, double baseHalfSize = Tuning.ArenaHalfSize, double cellSize = Tuning.CellSize)
        {
            if (!(cellSize > 0.0)) throw new ArgumentOutOfRangeException(nameof(cellSize), "must be > 0");
            double f = Clamp(areaFactor);
            if (f == DefaultAreaFactor) return baseHalfSize;
            double half = baseHalfSize * Math.Sqrt(f);
            return Math.Max(cellSize, Math.Round(half / cellSize) * cellSize);
        }

        /// <summary>Sets config.ArenaHalfSize for the area factor (from Tuning.ArenaHalfSize and config.CellSize).</summary>
        public static void Apply(SimConfig config, double areaFactor)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            config.ArenaHalfSize = HalfSizeFor(areaFactor, Tuning.ArenaHalfSize, config.CellSize);
        }

        /// <summary>The area factor an arena half size stands for, relative to Tuning.ArenaHalfSize: (half / 32)^2.</summary>
        public static double AreaFactorOf(double halfSize)
        {
            double r = halfSize / Tuning.ArenaHalfSize;
            return r * r;
        }

        /// <summary>A usable area factor: not finite or not &gt; 0 gives x 1, above MaxAreaFactor gives MaxAreaFactor.</summary>
        public static double Clamp(double areaFactor)
        {
            if (double.IsNaN(areaFactor) || double.IsInfinity(areaFactor) || !(areaFactor > 0.0)) return DefaultAreaFactor;
            return areaFactor > MaxAreaFactor ? MaxAreaFactor : areaFactor;
        }
    }
}
