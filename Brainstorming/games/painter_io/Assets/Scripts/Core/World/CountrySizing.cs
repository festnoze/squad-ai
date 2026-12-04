// Country size by rank (rule v2.12, docs/COUNTRY_SIZE.md): each country of the campaign gets its own play area, derived
// from the rank of its real area, with the real differences strongly compressed (a geometric progression from the
// smallest to the largest country). Pure math: the runtime (CountrySize) reads the two parameters, ranks the catalog and
// applies the half size to the SimConfig of country rounds only. The Core defaults (Tuning, SimConfig) never change.
using System;
using System.Collections.Generic;

namespace PainterIO.Core
{
    public static class CountrySizing
    {
        /// <summary>Play area of one classic arena: (2 x Tuning.ArenaHalfSize)^2 = 4096 u2 (the 64 x 64 u square).</summary>
        public const double ReferenceArea = 4.0 * Tuning.ArenaHalfSize * Tuning.ArenaHalfSize;

        /// <summary>Default play area of the largest country, in classic arenas.</summary>
        public const double DefaultLargestArea = 1.1;

        /// <summary>Accepted range of largestArea (classic arenas).</summary>
        public const double MinLargestArea = 0.25, MaxLargestArea = 4.0;

        /// <summary>Default ratio between the play areas of the largest and of the smallest country.</summary>
        public const double DefaultSizeRatio = 3.0;

        /// <summary>Accepted range of sizeRatio (1 = every country has the same play area).</summary>
        public const double MinSizeRatio = 1.0, MaxSizeRatio = 10.0;

        /// <summary>Guard: a smaller target play area is raised to this (u2), so that the four start discs still fit.</summary>
        public const double MinPlayArea = 480.0;

        /// <summary>The inset Configure removes from the arena half size before scaling the level outline (u).</summary>
        public const double OutlineInset = 1.2;

        /// <summary>
        /// Guard: the largest arena half size (u), the old x5 (71.5 u, a 1144 cell grid at CellSize 0.125), the largest grid
        /// the game has been run with. A thin country that would need more is stopped here and gets less area.
        /// </summary>
        public static readonly double MaxHalfSize = ArenaScale.HalfSizeFor(5.0);

        /// <summary>A usable largestArea: NaN, infinity or not &gt; 0 gives the default, else clamped to [0.25, 4].</summary>
        public static double ClampLargestArea(double largestArea)
        {
            return Clamp(largestArea, DefaultLargestArea, MinLargestArea, MaxLargestArea);
        }

        /// <summary>A usable sizeRatio: NaN, infinity or not &gt; 0 gives the default, else clamped to [1, 10].</summary>
        public static double ClampSizeRatio(double sizeRatio)
        {
            return Clamp(sizeRatio, DefaultSizeRatio, MinSizeRatio, MaxSizeRatio);
        }

        /// <summary>
        /// The target play area (u2) of the country of rank 'rank' (0 = smallest) among 'count' countries:
        /// largestArea x ReferenceArea x sizeRatio ^ (rank / (count - 1) - 1). Rank count - 1 (and any rank when count is 1)
        /// gets largestArea x ReferenceArea, rank 0 gets that divided by sizeRatio. Both parameters go through their clamp,
        /// the rank is clamped to [0, count - 1]. The MinPlayArea guard is NOT applied here (HalfSizeFor applies it).
        /// </summary>
        public static double TargetPlayArea(int rank, int count, double largestArea, double sizeRatio)
        {
            double largest = ClampLargestArea(largestArea) * ReferenceArea;
            if (count <= 1) return largest;
            int r = rank < 0 ? 0 : (rank > count - 1 ? count - 1 : rank);
            double t = r / (double)(count - 1) - 1.0;
            return largest * Math.Pow(ClampSizeRatio(sizeRatio), t);
        }

        /// <summary>
        /// The arena half size (u) that makes a level outline of normalised area 'levelArea' enclose 'targetArea':
        /// sqrt(target / levelArea) + OutlineInset, snapped like ArenaScale.HalfSizeFor to a whole number of cells (the grid
        /// side 2 half / cellSize is an even integer). Guards: a target below MinPlayArea (or NaN) counts as MinPlayArea, and
        /// the result never exceeds MaxHalfSize (floored to whole cells for another cell size).
        /// </summary>
        public static double HalfSizeFor(double targetArea, double levelArea, double cellSize = Tuning.CellSize)
        {
            if (!(cellSize > 0.0) || double.IsInfinity(cellSize)) throw new ArgumentOutOfRangeException(nameof(cellSize), "must be > 0 and finite");
            if (!(levelArea > 0.0) || double.IsInfinity(levelArea)) throw new ArgumentOutOfRangeException(nameof(levelArea), "must be > 0 and finite");
            double maxHalf = Math.Max(cellSize, Math.Floor(MaxHalfSize / cellSize) * cellSize);
            if (double.IsPositiveInfinity(targetArea)) return maxHalf;
            double target = targetArea >= MinPlayArea ? targetArea : MinPlayArea;
            double half = Math.Sqrt(target / levelArea) + OutlineInset;
            double snapped = Math.Max(cellSize, Math.Round(half / cellSize) * cellSize);
            return snapped > maxHalf ? maxHalf : snapped;
        }

        /// <summary>The play area (u2) a level outline of normalised area 'levelArea' really encloses at an arena half size.</summary>
        public static double PlayAreaFor(double halfSize, double levelArea)
        {
            double s = halfSize - OutlineInset;
            return s > 0.0 ? levelArea * s * s : 0.0;
        }

        /// <summary>Shoelace area of the implicitly closed polygon, always &gt;= 0 (0 below 3 points or for null).</summary>
        public static double PolygonArea(IReadOnlyList<Vec2d> points)
        {
            return Math.Abs(Geo.SignedArea(points));
        }

        /// <summary>
        /// The rank of every country (0 = smallest real area). A tie is broken by the ordinal order of the country codes
        /// (a null code first), then by the index. ranks[i] is the rank of realAreas[i] / codes[i]. A NaN area counts as 0.
        /// </summary>
        public static int[] Ranks(IReadOnlyList<double> realAreas, IReadOnlyList<string> codes)
        {
            if (realAreas == null) throw new ArgumentNullException(nameof(realAreas));
            if (codes == null) throw new ArgumentNullException(nameof(codes));
            if (codes.Count != realAreas.Count) throw new ArgumentException("one code per area", nameof(codes));
            int n = realAreas.Count;
            var order = new int[n];
            for (int i = 0; i < n; i++) order[i] = i;
            Array.Sort(order, (a, b) =>
            {
                double aa = double.IsNaN(realAreas[a]) ? 0.0 : realAreas[a];
                double ab = double.IsNaN(realAreas[b]) ? 0.0 : realAreas[b];
                int c = aa.CompareTo(ab);
                if (c != 0) return c;
                c = string.CompareOrdinal(codes[a], codes[b]);
                return c != 0 ? c : a.CompareTo(b);
            });
            var ranks = new int[n];
            for (int r = 0; r < n; r++) ranks[order[r]] = r;
            return ranks;
        }

        private static double Clamp(double value, double fallback, double min, double max)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || !(value > 0.0)) return fallback;
            return value < min ? min : (value > max ? max : value);
        }
    }
}
