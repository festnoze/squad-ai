// Rule v2.7 (docs/BONUS_LEVEL_PLAN.md section 9): the constants and pure helpers of the bonus level. Pure NUnit +
// PainterIO.Core, NUnit 3.5 features only.
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;

namespace PainterIO.Tests
{
    public sealed class BonusLevelRulesTests
    {
        [Test]
        public void V27_Rules_ConstantsOfTheDesigner()
        {
            Assert.AreEqual(2, BonusLevelRules.WinsPerBonusLevel);
            Assert.AreEqual(30.0, BonusLevelRules.Duration);
            Assert.AreEqual(3.0, BonusLevelRules.GateSeconds);
            Assert.AreEqual(3.0, BonusLevelRules.StartClear);
            Assert.AreEqual(20, BonusLevelRules.CoinsPerCredit);
            Assert.AreEqual(20, BonusLevelRules.SpeedPackCoins);
            Assert.AreEqual(60, BonusLevelRules.SpeedPackSeconds);
            Assert.AreEqual(20, BonusLevelRules.ShieldPackCoins);
            Assert.AreEqual(30, BonusLevelRules.ShieldPackSeconds);
            Assert.AreEqual(120, BonusLevelRules.BoostStockCap);
            Assert.AreEqual(60, BonusLevelRules.ShieldStockCap);
            Assert.AreEqual(120, BonusLevelRules.StockCapOf(CollectibleKind.Boost));
            Assert.AreEqual(60, BonusLevelRules.StockCapOf(CollectibleKind.Shield));
            Assert.AreEqual(0, BonusLevelRules.StockCapOf(CollectibleKind.Credit));
            // The kinds keep their values (hash stability, SimEvent.Other).
            Assert.AreEqual(0, (int)CollectibleKind.Credit);
            Assert.AreEqual(1, (int)CollectibleKind.Boost);
            Assert.AreEqual(2, (int)CollectibleKind.Shield);
        }

        [Test]
        public void V27_Rules_DueOnlyAfterTheWinThatEarnsIt()
        {
            for (int won = -2; won <= 46; won++)
            {
                bool due = won > 0 && won % 2 == 0;
                Assert.AreEqual(due, BonusLevelRules.IsDueAfterWin(won), "won " + won);
                Assert.AreEqual(won >= 2 ? won / 2 - 1 : -1, BonusLevelRules.LevelIndexFor(won), "won " + won);
            }
            Assert.AreEqual(0, BonusLevelRules.LevelIndexFor(2), "the first level has index 0");
            Assert.AreEqual(0, BonusLevelRules.LevelIndexFor(3), "won 3: still the first level's index");
            Assert.AreEqual(22, BonusLevelRules.LevelIndexFor(46), "23 levels over the campaign");
            Assert.IsTrue(BonusLevelRules.IsDueAfterWin(9, 3), "a configurable step");
            Assert.IsFalse(BonusLevelRules.IsDueAfterWin(10, 3));
            Assert.AreEqual(2, BonusLevelRules.LevelIndexFor(9, 3));
            Assert.IsTrue(BonusLevelRules.IsDueAfterWin(1, 1));
            Assert.AreEqual(0, BonusLevelRules.LevelIndexFor(1, 1));
            Assert.IsFalse(BonusLevelRules.IsDueAfterWin(4, 0), "no level for an invalid step");
            Assert.AreEqual(-1, BonusLevelRules.LevelIndexFor(4, 0));
            Assert.IsFalse(BonusLevelRules.IsDueAfterWin(4, -2));
        }

        [Test]
        public void V26_Rules_EarnedLevelsIsWonCountOverTwo()
        {
            for (int won = 0; won <= 46; won++) Assert.AreEqual(won / 2, BonusLevelRules.EarnedLevels(won), "won " + won);
            Assert.AreEqual(0, BonusLevelRules.EarnedLevels(-3));
            Assert.AreEqual(3, BonusLevelRules.EarnedLevels(10, 3), "a configurable step");
            Assert.AreEqual(0, BonusLevelRules.EarnedLevels(10, 0), "no level for an invalid step");
        }

        [Test]
        public void V27_Rules_ArenaHalfSizeFor_GridAndArenaAcceptIt_EdgeOutOfReach()
        {
            Assert.AreEqual(190.0, BonusLevelRules.ArenaHalfSizeFor(Tuning.PawnSpeed));
            Assert.AreEqual(180.0, BonusLevelRules.ReachFor(Tuning.PawnSpeed));
            Assert.AreEqual(BonusLevelRules.ArenaHalfSizeFor(Tuning.PawnSpeed), BonusLevelRules.ArenaHalfSizeFor(double.NaN), "NaN counts as PawnSpeed");
            Assert.AreEqual(BonusLevelRules.ArenaHalfSizeFor(Tuning.PawnSpeed), BonusLevelRules.ArenaHalfSizeFor(0.0));
            Assert.AreEqual(BonusLevelRules.ArenaHalfSizeFor(Tuning.PawnSpeed), BonusLevelRules.ArenaHalfSizeFor(double.PositiveInfinity));
            Assert.AreEqual(BonusLevelRules.ReachFor(Tuning.PawnSpeed), BonusLevelRules.ReachFor(-3.0));
            foreach (double speed in new[] { 1.0, 4.5, 6.0, 7.2, 6.0 * 1.35, 9.0, 12.345 })
            {
                double half = BonusLevelRules.ArenaHalfSizeFor(speed);
                double reach = BonusLevelRules.ReachFor(speed);
                string ctx = "speed " + speed;
                Assert.AreEqual(speed * BonusLevelRules.Duration, reach, 1e-12, ctx);
                // A whole number of units: the grid side is an exact even integer at the default cell.
                Assert.AreEqual(System.Math.Floor(half), half, ctx);
                double side = 2.0 * half / Tuning.CellSize;
                Assert.AreEqual(System.Math.Floor(side), side, ctx);
                Assert.AreEqual(0.0, side % 2.0, ctx);
                // Out of reach: the inscribed circle of the inset shape is wider than a straight run of the whole level.
                Assert.Greater(half - Tuning.ArenaMargin, speed * BonusLevelRules.Duration + 1.0, ctx);
                // The Arena and the grid accept it (corner radius from 0 to the default).
                var arena = new Arena(half, Tuning.ArenaCornerRadius, Tuning.ArenaMargin);
                Assert.Less(arena.SignedDistance(new Vec2d(reach, 0.0)), -Tuning.ArenaMargin, ctx);
                Assert.Less(arena.SignedDistance(new Vec2d(reach * 0.7071, reach * 0.7071)), -Tuning.ArenaMargin, ctx);
            }
            var config = new SimConfig { ArenaHalfSize = BonusLevelRules.ArenaHalfSizeFor(Tuning.PawnSpeed) };
            Assert.AreEqual(3040, config.GridSize);
        }

        [Test]
        public void V27_Rules_StockAddsUpAndClampsToTheCap()
        {
            Assert.AreEqual(60, BonusLevelRules.AddToStock(0, BonusLevelRules.SpeedPackSeconds, BonusLevelRules.BoostStockCap));
            Assert.AreEqual(120, BonusLevelRules.AddToStock(60, BonusLevelRules.SpeedPackSeconds, BonusLevelRules.BoostStockCap), "two packs fill the cap");
            Assert.AreEqual(120, BonusLevelRules.AddToStock(100, 60, 120), "clamped to the cap");
            Assert.AreEqual(60, BonusLevelRules.AddToStock(30, BonusLevelRules.ShieldPackSeconds, BonusLevelRules.ShieldStockCap));
            Assert.AreEqual(60, BonusLevelRules.AddToStock(80, 0, 60), "a stock above the cap is clamped");
            Assert.AreEqual(120, BonusLevelRules.AddToStock(int.MaxValue, int.MaxValue, 120), "no overflow");
            Assert.AreEqual(10, BonusLevelRules.AddToStock(-5, 10, 120), "a negative stock counts as 0");
            Assert.AreEqual(15, BonusLevelRules.AddToStock(15, -3, 60), "negative seconds count as 0");
            Assert.AreEqual(0, BonusLevelRules.AddToStock(15, 3, 0), "no cap, no stock");
            Assert.AreEqual(0, BonusLevelRules.AddToStock(15, 3, -4));
        }

        [Test]
        public void V27_OwnerGrid_RowSpans_SameVoidCellsAsTestingEveryCentre()
        {
            // The rounded square grid is built from two binary searches per row (rule v2.7, the 3040 x 3040 bonus grid): it must
            // give exactly the Void cells of Arena.Contains at every cell centre, whatever the size, corner, margin and cell.
            var shapes = new (double half, double corner, double margin, double cell)[]
            {
                (Tuning.ArenaHalfSize, Tuning.ArenaCornerRadius, Tuning.ArenaMargin, Tuning.CellSize),
                (16.0, 5.0, 0.45, 0.125), (45.25, 10.0, 0.45, 0.125), (55.375, 10.0, 0.45, 0.125), (7.3, 7.3, 0.45, 0.125),
                (5.0, 0.0, 0.45, 0.125), (3.1, 1.2, 0.3, 0.37), (1.0, 0.5, 0.1, 0.125), (0.06, 0.0, 0.0, 0.125),
                (12.34567, 3.21, 0.45, 0.1), (BonusLevelRules.ArenaHalfSizeFor(Tuning.PawnSpeed), Tuning.ArenaCornerRadius, Tuning.ArenaMargin, Tuning.CellSize),
            };
            foreach (var s in shapes)
            {
                var arena = new Arena(s.half, s.corner, s.margin);
                var grid = new OwnerGrid(arena, s.cell);
                string ctx = "half " + s.half + ", corner " + s.corner + ", cell " + s.cell;
                int inside = 0;
                byte[] cells = grid.Cells;
                for (int j = 0; j < grid.Size; j++)
                {
                    for (int i = 0; i < grid.Size; i++)
                    {
                        bool arenaCell = arena.Contains(grid.CellCenter(i, j));
                        if (arenaCell) inside++;
                        if (arenaCell != (cells[grid.Index(i, j)] != OwnerGrid.Void))
                            Assert.Fail(ctx + ": cell (" + i + ", " + j + ") at " + grid.CellCenter(i, j));
                    }
                }
                Assert.AreEqual(inside, grid.ArenaCellCount, ctx);
                Assert.AreEqual(inside, grid.CountOf(OwnerGrid.Neutral), ctx);
                Assert.AreEqual(cells.Length - inside, grid.CountOf(OwnerGrid.Void), ctx);
            }
        }

        [Test]
        public void V27_OwnerGrid_FillArena_SameAsSettingEveryCell()
        {
            var arena = new Arena(Tuning.ArenaHalfSize, Tuning.ArenaCornerRadius, Tuning.ArenaMargin);
            var bulk = new OwnerGrid(arena, Tuning.CellSize);
            var loop = new OwnerGrid(arena, Tuning.CellSize);
            foreach (OwnerGrid g in new[] { bulk, loop })
            {
                g.FillDisc(new Vec2d(-16, -16), 3.5, 1);
                g.FillDisc(new Vec2d(16, 16), 3.5, 2);
            }
            int version = bulk.Version;
            bulk.FillArena(3);
            for (int c = 0; c < loop.Cells.Length; c++)
            {
                if (loop.Cells[c] != OwnerGrid.Void) loop.Set(c, 3);
            }
            Assert.AreEqual(loop.Cells, bulk.Cells);
            for (int v = 0; v < 256; v++) Assert.AreEqual(loop.CountOf((byte)v), bulk.CountOf((byte)v), "count of " + v);
            Assert.AreEqual(bulk.ArenaCellCount, bulk.CountOf(3));
            Assert.AreEqual(version + 1, bulk.Version, "one version step");
            bulk.FillArena(3);
            Assert.AreEqual(version + 1, bulk.Version, "nothing changed");
            Assert.Throws<System.ArgumentException>(() => bulk.FillArena(OwnerGrid.Void));
        }

        [Test]
        public void V26_Rules_LevelSeedIsStableAndDistinct()
        {
            var seen = new HashSet<ulong>();
            for (int level = 0; level < 200; level++)
            {
                ulong seed = BonusLevelRules.LevelSeed(level);
                Assert.AreEqual(seed, BonusLevelRules.LevelSeed(level), "deterministic");
                Assert.AreNotEqual(0UL, seed);
                Assert.IsTrue(seen.Add(seed), "distinct seed for level " + level);
            }
            Assert.IsTrue(seen.Add(BonusLevelRules.LevelSeed(-1)), "a negative index is valid and distinct");
            // Pinned: the field of a level must never change between versions (a retry shows the same field).
            Assert.AreEqual(0x0AECD078C505107AUL.ToString("X16"), BonusLevelRules.LevelSeed(0).ToString("X16"));
            Assert.AreEqual(0x9285476544644BDAUL.ToString("X16"), BonusLevelRules.LevelSeed(1).ToString("X16"));
        }
    }
}
