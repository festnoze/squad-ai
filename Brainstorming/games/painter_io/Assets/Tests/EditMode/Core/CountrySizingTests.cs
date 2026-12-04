// Country size by rank (rule v2.12, docs/COUNTRY_SIZE.md): pins the progression of the target play areas, the parameter
// clamps, the two guards (smallest play area, largest arena), the snap to whole cells, the ranking and a few half sizes
// of the table of section 7 (the level areas are passed in: they come from Resources/Europe/countries.json, computed by
// the shoelace formula on the 'level' outlines). Pure NUnit + PainterIO.Core, NUnit 3.5 features only.
using System;
using NUnit.Framework;
using PainterIO.Core;

namespace PainterIO.Tests
{
    public class CountrySizingTests
    {
        private const int Count = 46;

        [Test]
        public void CountrySizing_ConstantsMatchTheSpec()
        {
            Assert.AreEqual(4096.0, CountrySizing.ReferenceArea, 1e-12);
            Assert.AreEqual(1.1, CountrySizing.DefaultLargestArea, 1e-12);
            Assert.AreEqual(3.0, CountrySizing.DefaultSizeRatio, 1e-12);
            Assert.AreEqual(480.0, CountrySizing.MinPlayArea, 1e-12);
            Assert.AreEqual(1.2, CountrySizing.OutlineInset, 1e-12);
            Assert.AreEqual(71.5, CountrySizing.MaxHalfSize, 1e-12);
            Assert.AreEqual(ArenaScale.HalfSizeFor(5.0), CountrySizing.MaxHalfSize, 1e-12);
        }

        [Test]
        public void CountrySizing_ProgressionGoesFromLargestOverRatioToLargest()
        {
            double largest = CountrySizing.TargetPlayArea(Count - 1, Count, 1.1, 3.0);
            double smallest = CountrySizing.TargetPlayArea(0, Count, 1.1, 3.0);
            Assert.AreEqual(1.1 * 4096.0, largest, 1e-9);
            Assert.AreEqual(largest / 3.0, smallest, 1e-9);
            double step = CountrySizing.TargetPlayArea(1, Count, 1.1, 3.0) / smallest;
            for (int r = 1; r < Count; r++)
            {
                double a = CountrySizing.TargetPlayArea(r - 1, Count, 1.1, 3.0);
                double b = CountrySizing.TargetPlayArea(r, Count, 1.1, 3.0);
                Assert.Greater(b, a, "rank " + r);
                Assert.AreEqual(step, b / a, 1e-9, "same percentage from one rank to the next (rank " + r + ")");
            }
            for (int r = 0; r < Count; r++)
            {
                Assert.AreEqual(2.0 * 4096.0, CountrySizing.TargetPlayArea(r, Count, 2.0, 1.0), 1e-9, "ratio 1: equal areas");
            }
            Assert.AreEqual(1.1 * 4096.0, CountrySizing.TargetPlayArea(0, 1, 1.1, 3.0), 1e-9, "a single country gets the largest area");
            Assert.AreEqual(smallest, CountrySizing.TargetPlayArea(-3, Count, 1.1, 3.0), 1e-9, "rank clamped");
            Assert.AreEqual(largest, CountrySizing.TargetPlayArea(99, Count, 1.1, 3.0), 1e-9, "rank clamped");
            Assert.AreEqual(4.0 * 4096.0 / 10.0, CountrySizing.TargetPlayArea(0, Count, 4.0, 10.0), 1e-9);
        }

        [Test]
        public void CountrySizing_ClampsTurnBadValuesIntoTheDefault()
        {
            Assert.AreEqual(1.1, CountrySizing.ClampLargestArea(double.NaN));
            Assert.AreEqual(1.1, CountrySizing.ClampLargestArea(double.PositiveInfinity));
            Assert.AreEqual(1.1, CountrySizing.ClampLargestArea(double.NegativeInfinity));
            Assert.AreEqual(1.1, CountrySizing.ClampLargestArea(0.0));
            Assert.AreEqual(1.1, CountrySizing.ClampLargestArea(-2.0));
            Assert.AreEqual(0.25, CountrySizing.ClampLargestArea(0.1));
            Assert.AreEqual(4.0, CountrySizing.ClampLargestArea(12.0));
            Assert.AreEqual(2.5, CountrySizing.ClampLargestArea(2.5));

            Assert.AreEqual(3.0, CountrySizing.ClampSizeRatio(double.NaN));
            Assert.AreEqual(3.0, CountrySizing.ClampSizeRatio(double.PositiveInfinity));
            Assert.AreEqual(3.0, CountrySizing.ClampSizeRatio(0.0));
            Assert.AreEqual(3.0, CountrySizing.ClampSizeRatio(-1.0));
            Assert.AreEqual(1.0, CountrySizing.ClampSizeRatio(0.5));
            Assert.AreEqual(10.0, CountrySizing.ClampSizeRatio(50.0));
            Assert.AreEqual(7.0, CountrySizing.ClampSizeRatio(7.0));

            // TargetPlayArea goes through the clamps.
            Assert.AreEqual(CountrySizing.TargetPlayArea(10, Count, 1.1, 3.0), CountrySizing.TargetPlayArea(10, Count, double.NaN, -1.0), 1e-9);
            Assert.AreEqual(CountrySizing.TargetPlayArea(10, Count, 4.0, 10.0), CountrySizing.TargetPlayArea(10, Count, 40.0, 100.0), 1e-9);
        }

        [Test]
        public void CountrySizing_HalfSizeSnapsToWholeCells()
        {
            // The unit square -1..1 (level area 4): 4096 u2 needs s = 32, half 33.2, snapped to 33.25 (266 cells).
            Assert.AreEqual(4.0, CountrySizing.PolygonArea(Square(1.0)), 1e-12);
            Assert.AreEqual(33.25, CountrySizing.HalfSizeFor(4096.0, 4.0), 1e-12);
            for (double target = 480.0; target < 20000.0; target *= 1.037)
            {
                foreach (double levelArea in new[] { 0.5, 1.0, 1.7, 2.4, 4.0 })
                {
                    double half = CountrySizing.HalfSizeFor(target, levelArea);
                    double cells = 2.0 * half / Tuning.CellSize;
                    Assert.AreEqual(Math.Round(cells), cells, 1e-9, "whole cells");
                    Assert.AreEqual(0, (int)Math.Round(cells) % 2, "even grid side");
                    double exact = Math.Sqrt(target / levelArea) + CountrySizing.OutlineInset;
                    if (exact < CountrySizing.MaxHalfSize) Assert.LessOrEqual(Math.Abs(half - exact), Tuning.CellSize / 2 + 1e-12, "nearest cell");
                }
            }
            // Another cell size snaps to its own cells.
            Assert.AreEqual(33.0, CountrySizing.HalfSizeFor(4096.0, 4.0, 0.5), 1e-12);
            Assert.AreEqual(71.5, CountrySizing.HalfSizeFor(1e9, 1.0, 0.5), 1e-12);
            Assert.AreEqual(70.0, CountrySizing.HalfSizeFor(1e9, 1.0, 2.0), 1e-12, "the guard is floored to whole cells");
            Assert.Throws<ArgumentOutOfRangeException>(() => CountrySizing.HalfSizeFor(1000.0, 0.0));
            Assert.Throws<ArgumentOutOfRangeException>(() => CountrySizing.HalfSizeFor(1000.0, double.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => CountrySizing.HalfSizeFor(1000.0, 1.0, 0.0));
        }

        [Test]
        public void CountrySizing_SmallestPlayAreaGuard()
        {
            double atGuard = CountrySizing.HalfSizeFor(CountrySizing.MinPlayArea, 4.0);
            Assert.AreEqual(atGuard, CountrySizing.HalfSizeFor(100.0, 4.0), 1e-12, "a target under 480 u2 is raised to 480 u2");
            Assert.AreEqual(atGuard, CountrySizing.HalfSizeFor(0.0, 4.0), 1e-12);
            Assert.AreEqual(atGuard, CountrySizing.HalfSizeFor(-5.0, 4.0), 1e-12);
            Assert.AreEqual(atGuard, CountrySizing.HalfSizeFor(double.NaN, 4.0), 1e-12);
            Assert.AreEqual(480.0, CountrySizing.PlayAreaFor(atGuard, 4.0), 480.0 * 0.03, "the obtained area is close to 480 u2");
            Assert.Greater(CountrySizing.HalfSizeFor(600.0, 4.0), atGuard);
            // The extreme parameters (0.25, 10) ask for 102 u2 at rank 0: the guard holds them.
            Assert.Less(CountrySizing.TargetPlayArea(0, Count, 0.25, 10.0), CountrySizing.MinPlayArea);
        }

        [Test]
        public void CountrySizing_LargestArenaGuard()
        {
            // Norway (level area 0.498678, rank 38 of 46) asks for 3 798 u2 and is stopped at 71.5 u (2 465 u2).
            double norway = CountrySizing.TargetPlayArea(38, Count, 1.1, 3.0);
            Assert.AreEqual(3798.0, norway, 1.0);
            double half = CountrySizing.HalfSizeFor(norway, 0.498678);
            Assert.AreEqual(71.5, half, 1e-12);
            Assert.AreEqual(2465.0, CountrySizing.PlayAreaFor(half, 0.498678), 1.0);
            Assert.AreEqual(CountrySizing.MaxHalfSize, CountrySizing.HalfSizeFor(double.PositiveInfinity, 1.0), 1e-12);
            Assert.AreEqual(CountrySizing.MaxHalfSize, CountrySizing.HalfSizeFor(4.0 * 4096.0, 2.28), 1e-12, "(4, 1) stops France too");
            Assert.Less(CountrySizing.HalfSizeFor(4000.0, 4.0), CountrySizing.MaxHalfSize, "a compact country is not stopped");
        }

        /// <summary>Section 7 of docs/COUNTRY_SIZE.md, default parameters (largestArea 1.1, sizeRatio 3).</summary>
        [TestCase(45, 1.145384, 63.875, 4499.0, TestName = "CountrySizing_Table_Turkiye")]
        [TestCase(43, 2.283862, 44.5, 4282.0, TestName = "CountrySizing_Table_France")]
        [TestCase(41, 0.735371, 71.5, 3634.0, TestName = "CountrySizing_Table_Sweden")]
        [TestCase(35, 0.913454, 63.375, 3531.0, TestName = "CountrySizing_Table_UnitedKingdom")]
        [TestCase(21, 0.948928, 52.625, 2509.0, TestName = "CountrySizing_Table_Croatia")]
        [TestCase(1, 1.078615, 39.0, 1541.0, TestName = "CountrySizing_Table_Monaco")]
        [TestCase(0, 1.776508, 30.25, 1499.0, TestName = "CountrySizing_Table_Vatican")]
        public void CountrySizing_TableHalfSizes(int rank, double levelArea, double expectedHalf, double expectedArea)
        {
            double target = CountrySizing.TargetPlayArea(rank, Count, CountrySizing.DefaultLargestArea, CountrySizing.DefaultSizeRatio);
            double half = CountrySizing.HalfSizeFor(target, levelArea);
            Assert.AreEqual(expectedHalf, half, 1e-12);
            Assert.AreEqual(expectedArea, CountrySizing.PlayAreaFor(half, levelArea), 1.0);
        }

        [Test]
        public void CountrySizing_TurkiyeTargetIs4506()
        {
            Assert.AreEqual(4505.6, CountrySizing.TargetPlayArea(45, Count, 1.1, 3.0), 1e-9);
            Assert.AreEqual(63.875, CountrySizing.HalfSizeFor(4506.0, 1.145384), 1e-12);
        }

        [Test]
        public void CountrySizing_PlayAreaAndPolygonArea()
        {
            Assert.AreEqual(4.0 * 32.0 * 32.0, CountrySizing.PlayAreaFor(33.2, 4.0), 1e-9);
            Assert.AreEqual(0.0, CountrySizing.PlayAreaFor(1.0, 4.0));
            Assert.AreEqual(0.0, CountrySizing.PolygonArea(null));
            Assert.AreEqual(0.0, CountrySizing.PolygonArea(new[] { new Vec2d(0, 0), new Vec2d(1, 0) }));
            var square = Square(2.0);
            Array.Reverse(square);
            Assert.AreEqual(16.0, CountrySizing.PolygonArea(square), 1e-12, "clockwise gives a positive area too");
        }

        [Test]
        public void CountrySizing_RanksBySizeThenByCode()
        {
            int[] ranks = CountrySizing.Ranks(new[] { 5.0, 1.0, 3.0, 3.0, double.NaN }, new[] { "FR", "VA", "SI", "BE", "ZZ" });
            CollectionAssert.AreEqual(new[] { 4, 1, 3, 2, 0 }, ranks);
            Assert.AreEqual(0, CountrySizing.Ranks(new double[0], new string[0]).Length);
            Assert.Throws<ArgumentException>(() => CountrySizing.Ranks(new[] { 1.0 }, new string[0]));
            Assert.Throws<ArgumentNullException>(() => CountrySizing.Ranks(null, new string[0]));
        }

        private static Vec2d[] Square(double h)
        {
            return new[] { new Vec2d(-h, -h), new Vec2d(h, -h), new Vec2d(h, h), new Vec2d(-h, h) };
        }
    }
}
