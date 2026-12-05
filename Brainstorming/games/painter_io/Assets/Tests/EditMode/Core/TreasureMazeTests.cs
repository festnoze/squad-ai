// Rule v2.15 (docs/BONUS_LEVELS_V3.md section 5): the TREASURE MAZE in the Core. The maze over many seeds (one simple
// polygon, a perfect maze with a single door to the room, every cell reachable, the start on the rim, the way to the room
// within its range, a few coins in deep dead ends and never on the way), the way walked in the simulation at the level's
// speed within its time, and the chest payout (50 coins plus the time bonus, once; nothing at time up without the chest).
// Pure NUnit + PainterIO.Core, NUnit 3.5 features only.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;

namespace PainterIO.Tests
{
    public sealed class TreasureMazeTests
    {
        private const int Seeds = 120;
        private static readonly int[] Dx = { 1, 0, -1, 0 };
        private static readonly int[] Dy = { 0, 1, 0, -1 };

        // ------------------------------------------------------------------------------------------------------------
        // The maze.

        [Test]
        public void Rules_SizeSpeedAndTime()
        {
            Assert.That(BonusMaze.Cols, Is.InRange(13, 15));
            Assert.That(BonusMaze.Rows, Is.InRange(13, 15));
            Assert.AreEqual(BonusMaze.Cols * BonusMaze.Pitch + BonusMaze.Wall, BonusMaze.Width);
            Assert.AreEqual(BonusMaze.Rows * BonusMaze.Pitch + BonusMaze.Wall, BonusMaze.Height);
            Assert.GreaterOrEqual(BonusMaze.ArenaHalfSize, 0.5 * Math.Max(BonusMaze.Width, BonusMaze.Height) + 1.0);
            Assert.That(BonusMaze.MinPathCells, Is.GreaterThanOrEqualTo(25));
            Assert.That(BonusMaze.MaxPathCells, Is.LessThanOrEqualTo(45));
            Assert.That(BonusLevelRules.MazeSpeedFactor, Is.InRange(2.0, 4.0), "principle 1: never under x2");
            Assert.AreEqual(BonusLevelRules.MazeDuration, BonusLevelRules.DurationOf(BonusLevelMode.Maze));
            Assert.That(BonusLevelRules.MazeDuration, Is.InRange(40.0, 50.0));
        }

        [Test]
        public void Maze_IsOneSimplePolygon_APerfectMazeWithOneDoor_StartOnTheRim()
        {
            int cells = BonusMaze.Cols * BonusMaze.Rows;
            int room = BonusMaze.RoomSize * BonusMaze.RoomSize;
            int inner = 2 * BonusMaze.RoomSize * (BonusMaze.RoomSize - 1);
            var lengths = new List<int>();
            for (int level = 0; level < Seeds; level++)
            {
                ulong seed = BonusLevelRules.LevelSeed(level);
                BonusMaze maze = BonusMaze.Generate(seed);
                BonusMaze again = BonusMaze.Generate(seed);
                string ctx = "level " + level;
                Assert.AreEqual(maze.Outline.Length, again.Outline.Length, ctx);
                for (int k = 0; k < maze.Outline.Length; k++) Assert.AreEqual(maze.Outline[k], again.Outline[k], ctx + " vertex " + k);
                Assert.AreEqual(maze.Coins.Length, again.Coins.Length, ctx);
                for (int k = 0; k < maze.Coins.Length; k++) Assert.AreEqual(maze.Coins[k].Pos, again.Coins[k].Pos, ctx + " coin " + k);

                // A perfect maze: the cells outside the room form a tree, the room adds its inner links and ONE door.
                int links = 0, doors = 0;
                for (int r = 0; r < BonusMaze.Rows; r++)
                for (int c = 0; c < BonusMaze.Cols; c++)
                {
                    for (int dir = 0; dir < 2; dir++)
                    {
                        if (!maze.Linked(c, r, dir)) continue;
                        links++;
                        if (BonusMaze.InRoom(c, r) != BonusMaze.InRoom(c + Dx[dir], r + Dy[dir])) doors++;
                    }
                }
                Assert.AreEqual(1, doors, ctx + ": the room has one door");
                Assert.AreEqual(cells - room - 1 + 1 + inner, links, ctx + ": the corridors form a tree");

                // One simple polygon whose area is the open space: cells, open wall slots, the room's inner posts.
                var polygon = new ArenaPolygon(maze.Outline, maze.Start);
                double cellArea = (BonusMaze.Pitch - BonusMaze.Wall) * (BonusMaze.Pitch - BonusMaze.Wall);
                double slotArea = (BonusMaze.Pitch - BonusMaze.Wall) * BonusMaze.Wall;
                double postArea = BonusMaze.Wall * BonusMaze.Wall;
                double open = cells * cellArea + links * slotArea + (BonusMaze.RoomSize - 1) * (BonusMaze.RoomSize - 1) * postArea;
                Assert.AreEqual(open, polygon.Area, 1e-6, ctx + ": the outline encloses exactly the open space");

                // Every cell is reachable from the start, and lies inside the polygon.
                for (int r = 0; r < BonusMaze.Rows; r++)
                for (int c = 0; c < BonusMaze.Cols; c++)
                {
                    Assert.GreaterOrEqual(maze.StepsFromStart(r * BonusMaze.Cols + c), 0, ctx + ": cell " + c + "," + r + " reachable");
                    Assert.LessOrEqual(polygon.Distance(BonusMaze.CellCentre(c, r), out _), -0.5 * (BonusMaze.Pitch - BonusMaze.Wall) + 1e-9, ctx);
                    Assert.AreEqual(r * BonusMaze.Cols + c, BonusMaze.CellAt(BonusMaze.CellCentre(c, r)), ctx);
                }

                // The start on the rim (bottom row), the treasure room in the middle.
                Assert.AreEqual(BonusMaze.CellCentre(BonusMaze.StartCol, 0), maze.Start, ctx);
                Assert.AreEqual(0, BonusMaze.StartRow);
                Assert.AreEqual(BonusMaze.Wall + 0.5 * (BonusMaze.Pitch - BonusMaze.Wall), maze.Start.Y + 0.5 * BonusMaze.Height, 1e-9, ctx + ": next to the outer wall");
                Assert.AreEqual(0.0, maze.Treasure.X, 1e-9);
                Assert.AreEqual(0.0, maze.Treasure.Y, 1e-9);
                Assert.Less(polygon.Distance(maze.Treasure, out _), -6.0, ctx + ": the room is open around the chest");

                // The way: from the start, cell to linked cell, to the room, then the chest.
                Assert.That(maze.PathCells, Is.InRange(BonusMaze.MinPathCells, BonusMaze.MaxPathCells), ctx + ": way to the room");
                lengths.Add(maze.PathCells);
                int[] way = maze.PathCellIndices;
                Assert.AreEqual(maze.PathCells + 1, way.Length, ctx);
                Assert.AreEqual(BonusMaze.CellAt(maze.Start), way[0], ctx);
                Assert.IsTrue(BonusMaze.InRoom(way[way.Length - 1] % BonusMaze.Cols, way[way.Length - 1] / BonusMaze.Cols), ctx + ": the way ends in the room");
                for (int k = 1; k < way.Length; k++)
                {
                    Assert.IsFalse(k < way.Length - 1 && BonusMaze.InRoom(way[k] % BonusMaze.Cols, way[k] / BonusMaze.Cols), ctx + ": only its last cell is in the room");
                    Assert.IsTrue(Adjacent(maze, way[k - 1], way[k]), ctx + ": step " + k + " of the way goes through a link");
                }
                Assert.AreEqual(maze.PathCells, maze.StepsFromStart(way[way.Length - 1]), ctx + ": the way is the shortest (the only) one");
                Assert.AreEqual(maze.Treasure, maze.PathToTreasure[maze.PathToTreasure.Length - 1], ctx);
                Assert.AreEqual(maze.Start, maze.PathToTreasure[0], ctx);
                Assert.Greater(maze.DeadEnds, 8, ctx + ": real dead ends");
            }
            lengths.Sort();
            TestContext.Progress.WriteLine("treasure maze: way " + lengths[0] + " to " + lengths[lengths.Count - 1] + " cells, median "
                                           + lengths[lengths.Count / 2] + " over " + Seeds + " levels");
        }

        [Test]
        public void Coins_VeryFew_InDeepDeadEnds_NeverOnTheWay()
        {
            int total = 0, fewest = int.MaxValue;
            for (int level = 0; level < Seeds; level++)
            {
                BonusMaze maze = BonusMaze.Generate(BonusLevelRules.LevelSeed(level));
                string ctx = "level " + level;
                var polygon = new ArenaPolygon(maze.Outline, maze.Start);
                var onWay = new HashSet<int>(maze.PathCellIndices);
                Assert.That(maze.Coins.Length, Is.InRange(4, BonusMaze.MaxCoins), ctx + ": very few coins");
                Assert.AreEqual(maze.Coins.Length, maze.CoinCells.Length, ctx);
                total += maze.Coins.Length;
                fewest = Math.Min(fewest, maze.Coins.Length);
                for (int k = 0; k < maze.Coins.Length; k++)
                {
                    int cell = maze.CoinCells[k];
                    int c = cell % BonusMaze.Cols, r = cell / BonusMaze.Cols;
                    Assert.AreEqual(CollectibleKind.Credit, maze.Coins[k].Kind);
                    Assert.AreEqual(BonusMaze.CellCentre(c, r), maze.Coins[k].Pos, ctx);
                    Assert.AreEqual(1, maze.LinkCount(c, r), ctx + ": coin " + k + " lies in a dead end");
                    Assert.IsFalse(BonusMaze.InRoom(c, r), ctx);
                    Assert.IsFalse(onWay.Contains(cell), ctx + ": coin " + k + " is not on the way");
                    Assert.GreaterOrEqual(DepthOffTheWay(maze, cell), BonusMaze.CoinMinDepth, ctx + ": coin " + k + " rewards a real wrong turn");
                    Assert.LessOrEqual(polygon.Distance(maze.Coins[k].Pos, out _), -1.5, ctx);
                    Assert.Greater(Vec2d.Distance(maze.Coins[k].Pos, maze.Start), BonusLevelRules.StartClear, ctx);
                    for (int o = 0; o < k; o++)
                        Assert.GreaterOrEqual(Steps(maze, maze.CoinCells[o], cell), BonusMaze.CoinMinCells, ctx + ": coins " + o + " and " + k + " are apart, no trail");
                }
            }
            TestContext.Progress.WriteLine("treasure maze coins: " + (total / (double)Seeds).ToString("0.0") + " on average, " + fewest + " at least");
        }

        [Test]
        public void WallDistance_AgreesWithThePolygonDistance_OverTheWallMap()
        {
            // The grid of the ground's wall map (the maze grown by 2 u, 4 texels per unit) shifted by an odd step, plus the
            // lattice lines themselves (points on the outline), over several seeds.
            const double wallRange = 2.0;   // BonusGround.WallRange: the map clamps beyond it
            int compared = 0, exact = 0;
            for (int level = 0; level < 8; level++)
            {
                BonusMaze maze = BonusMaze.Generate(BonusLevelRules.LevelSeed(level));
                var polygon = new ArenaPolygon(maze.Outline, maze.Start);
                string ctx = "level " + level;
                double x0 = -0.5 * BonusMaze.Width - 3.0, y0 = -0.5 * BonusMaze.Height - 3.0;
                double step = level % 2 == 0 ? 0.25 : 0.2371;
                for (double y = y0 + 0.5 * step * (level % 3); y <= -y0; y += step)
                for (double x = x0 + 0.5 * step * (level % 5) / 4.0; x <= -x0; x += step)
                {
                    var p = new Vec2d(x, y);
                    double generic = polygon.Distance(p, out _);
                    double fast = maze.WallDistance(p);
                    compared++;
                    if (Math.Abs(generic) < BonusMaze.WallDistanceFar - 1e-9)
                    {
                        Assert.AreEqual(generic, fast, 1e-9, ctx + ": at " + p);
                        exact++;
                    }
                    else
                    {
                        Assert.AreEqual(Math.Sign(generic), Math.Sign(fast), ctx + ": side at " + p);
                        Assert.GreaterOrEqual(Math.Abs(fast), wallRange, ctx + ": beyond the map's range at " + p);
                    }
                }
                foreach (Vec2d v in maze.Outline)
                {
                    Assert.AreEqual(0.0, maze.WallDistance(v), 1e-9, ctx + ": an outline vertex is on the outline");
                    Assert.AreEqual(polygon.Distance(v + new Vec2d(0.3, 0.17), out _), maze.WallDistance(v + new Vec2d(0.3, 0.17)), 1e-9, ctx);
                }
            }
            TestContext.Progress.WriteLine("wall distance: " + compared + " points compared, " + exact + " within " + BonusMaze.WallDistanceFar + " u");
            Assert.Greater(exact, compared / 2);
        }

        // ------------------------------------------------------------------------------------------------------------
        // In the simulation.

        /// <summary>The config of the level (as BonusLevelSession.CreateMaze builds it, minus the player's powers).</summary>
        internal static SimConfig MazeConfig(BonusMaze maze)
        {
            double duration = BonusLevelRules.MazeDuration;
            return new SimConfig
            {
                ArenaHalfSize = BonusMaze.ArenaHalfSize, ArenaCornerRadius = 0.0, ArenaBoundary = new ArenaPolygon(maze.Outline, maze.Start),
                CellSize = Tuning.CellSize, RoundDuration = duration, ConquestShare = 0.0, LassoEnabled = false,
                SpeedRampStart = BonusLevelRules.MazeSpeedFactor, SpeedRampEnd = BonusLevelRules.MazeSpeedFactor, SpeedRampSeconds = duration,
                TurnRateDeg = BonusLevelRules.MazeTurnRateDeg,
            };
        }

        /// <summary>Steers at the next point of a way; a point counts as reached within 1.2 u (the head cuts the corners).</summary>
        internal sealed class WayPilot : IController
        {
            private readonly Vec2d[] way;
            private int next = 1;

            public WayPilot(Vec2d[] way)
            {
                this.way = way;
            }

            public double? DesiredHeading(SimView view, int playerIndex)
            {
                Vec2d pos = view.Player(playerIndex).Pos;
                while (next < way.Length - 1 && Vec2d.Distance(pos, way[next]) < 1.2) next++;
                Vec2d to = way[Math.Min(next, way.Length - 1)] - pos;
                return to.LengthSq > 1e-12 ? to.Angle() : (double?)null;
            }
        }

        private static Simulation MazeRound(BonusMaze maze, IController pilot)
        {
            var setup = new SimSetup
            {
                PlayerCount = 1, StartPositions = new[] { maze.Start }, StartHeadings = new[] { maze.StartHeading }, HumanIndex = 0,
                Domain = g => g.FillArena(1), Collectibles = maze.Coins,
            };
            return new Simulation(MazeConfig(maze), new[] { pilot }, setup);
        }

        [Test]
        public void TheWay_IsWalkedAtTheLevelSpeed_WellWithinTheTime()
        {
            double slowest = 0.0;
            for (int level = 0; level < 16; level++)
            {
                BonusMaze maze = BonusMaze.Generate(BonusLevelRules.LevelSeed(level));
                var polygon = new ArenaPolygon(maze.Outline, maze.Start);
                Simulation sim = MazeRound(maze, new WayPilot(maze.PathToTreasure));
                var chest = new TreasureChestPayout(maze.Treasure, sim.Config.RoundDuration);
                double travelled = 0.0;
                while (!sim.Ended && !chest.Opened)
                {
                    Vec2d before = sim.Players[0].Pos;
                    sim.Step();
                    travelled += Vec2d.Distance(before, sim.Players[0].Pos);
                    Assert.IsTrue(sim.Players[0].Alive);
                    Assert.IsTrue(sim.Players[0].Trail.IsEmpty, "the pawn never trails in its own maze");
                    Assert.LessOrEqual(polygon.Distance(sim.Players[0].Pos, out _), -Tuning.ArenaMargin + 1e-6, "the head stays in the corridors");
                    chest.TryOpen(sim.Players[0].Pos, sim.Time, sim.Ended);
                }
                string ctx = "level " + level;
                Assert.IsTrue(chest.Opened, ctx + ": the way leads to the chest");
                double speed = travelled / sim.Time;
                TestContext.Progress.WriteLine("maze level " + level + ": way " + maze.PathCells + " cells, chest at " + chest.OpenedAt.ToString("0.0")
                                               + " s (time bonus " + chest.TimeBonus + "), mean speed " + speed.ToString("0.0") + " u/s, "
                                               + maze.Coins.Length + " coins, " + maze.DeadEnds + " dead ends, " + maze.Outline.Length + " vertices");
                Assert.Greater(speed, 0.9 * BonusLevelRules.MazeSpeedFactor * Tuning.PawnSpeed, ctx + ": the pawn runs at the level's speed");
                Assert.Less(chest.OpenedAt, 0.5 * BonusLevelRules.MazeDuration, ctx + ": half the time is left for wrong turns");
                Assert.Greater(chest.OpenedAt, 8.0, ctx + ": a search, not a sprint");
                slowest = Math.Max(slowest, chest.OpenedAt);
            }
            TestContext.Progress.WriteLine("slowest straight way: " + slowest.ToString("0.0") + " s of " + BonusLevelRules.MazeDuration + " s");
        }

        [Test]
        public void Chest_ReachedInTheSimulation_PaysFiftyPlusTheTimeBonusOnce()
        {
            BonusMaze maze = BonusMaze.Generate(BonusLevelRules.LevelSeed(1));
            Simulation sim = MazeRound(maze, new WayPilot(maze.PathToTreasure));
            var chest = new TreasureChestPayout(maze.Treasure, sim.Config.RoundDuration);
            int opened = 0;
            while (!sim.Ended)
            {
                sim.Step();
                if (chest.TryOpen(sim.Players[0].Pos, sim.Time, sim.Ended)) opened++;
                if (chest.Opened && sim.Time > chest.OpenedAt + 2.0) break;   // the pawn sits on the chest: it never opens again
            }
            Assert.AreEqual(1, opened, "the chest opens once");
            int bonus = (int)Math.Ceiling(BonusLevelRules.MazeDuration - chest.OpenedAt - 1e-6);
            Assert.AreEqual(bonus, chest.TimeBonus);
            Assert.AreEqual(TreasureChestPayout.ChestCoins + bonus, chest.Total);
            Assert.That(chest.Total, Is.LessThanOrEqualTo(TreasureChestPayout.MostCoins(BonusLevelRules.MazeDuration)));
            Assert.IsFalse(chest.TryOpen(maze.Treasure, chest.OpenedAt + 1.0, false), "never twice");
            Assert.AreEqual(TreasureChestPayout.ChestCoins + bonus, chest.Total, "the payout does not change");
        }

        [Test]
        public void TimeUpWithoutTheChest_PaysOnlyTheCoinsPicked()
        {
            BonusMaze maze = BonusMaze.Generate(BonusLevelRules.LevelSeed(2));
            // A pilot that walks to the first coin's dead end and stays there.
            var toCoin = new List<Vec2d>();
            int coinCell = maze.CoinCells[0];
            int cur = coinCell;
            while (cur != BonusMaze.CellAt(maze.Start))
            {
                toCoin.Add(BonusMaze.CellCentre(cur % BonusMaze.Cols, cur / BonusMaze.Cols));
                cur = Back(maze, cur);
            }
            toCoin.Add(maze.Start);
            toCoin.Reverse();
            Simulation sim = MazeRound(maze, new WayPilot(toCoin.ToArray()));
            var chest = new TreasureChestPayout(maze.Treasure, sim.Config.RoundDuration);
            while (!sim.Ended)
            {
                sim.Step();
                Assert.IsFalse(chest.TryOpen(sim.Players[0].Pos, sim.Time, sim.Ended));
            }
            Assert.AreEqual(RoundEndReason.TimeUp, sim.Result.Reason);
            Assert.IsFalse(chest.TryOpen(maze.Treasure, sim.Time, true), "an ended level never opens the chest");
            Assert.AreEqual(0, chest.Total);
            Assert.AreEqual(0, chest.DueAt(10.0));
            int picked = 0;
            foreach (Collectible c in sim.Collectibles) picked += c.Taken ? 1 : 0;
            Assert.AreEqual(1, picked, "the coin of the dead end, nothing else");
        }

        // ------------------------------------------------------------------------------------------------------------
        // Payout and sequence.

        [Test]
        public void Payout_TimeBonusAndMost()
        {
            Assert.AreEqual(50, TreasureChestPayout.ChestCoins);
            Assert.AreEqual(45, TreasureChestPayout.TimeBonusFor(0.0, 45.0));
            Assert.AreEqual(25, TreasureChestPayout.TimeBonusFor(20.0, 45.0));
            Assert.AreEqual(25, TreasureChestPayout.TimeBonusFor(20.3, 45.0), "rounded up like the countdown (0:25 on screen)");
            Assert.AreEqual(1, TreasureChestPayout.TimeBonusFor(44.99, 45.0));
            Assert.AreEqual(0, TreasureChestPayout.TimeBonusFor(45.0, 45.0));
            Assert.AreEqual(0, TreasureChestPayout.TimeBonusFor(50.0, 45.0));
            Assert.AreEqual(0, TreasureChestPayout.TimeBonusFor(double.NaN, 45.0));
            Assert.AreEqual(95, TreasureChestPayout.MostCoins(45.0));
            Assert.AreEqual(TreasureChestPayout.ChestCoins + (int)BonusLevelRules.MazeDuration, TreasureChestPayout.MostCoins(BonusLevelRules.MazeDuration));

            var chest = new TreasureChestPayout(new Vec2d(3.0, 4.0), 45.0);
            Assert.IsFalse(chest.Opened);
            Assert.AreEqual(0, chest.Total);
            Assert.IsTrue(double.IsNaN(chest.OpenedAt));
            Assert.IsFalse(chest.TryOpen(new Vec2d(3.0, 4.0 + TreasureChestPayout.Reach + 0.01), 10.0, false), "out of reach");
            Assert.IsFalse(chest.TryOpen(new Vec2d(3.0, 4.0), 10.0, true), "the level has ended");
            Assert.IsTrue(chest.TryOpen(new Vec2d(3.0, 4.0 + TreasureChestPayout.Reach - 0.01), 18.5, false));
            Assert.AreEqual(27, chest.TimeBonus);
            Assert.AreEqual(77, chest.Total);
            Assert.AreEqual(18.5, chest.OpenedAt);
            Assert.IsFalse(chest.TryOpen(new Vec2d(3.0, 4.0), 19.0, false), "once");
            Assert.AreEqual(77, chest.Total);
        }

        [Test]
        public void Sequence_PaysProgressively_EverythingOnce_BeforeTheResults()
        {
            foreach (double openAt in new[] { 9.0, 21.4, 37.0, 44.7 })
            {
                var chest = new TreasureChestPayout(Vec2d.Zero, 45.0);
                Assert.AreEqual(0, chest.DueAt(5.0), "nothing before the opening");
                Assert.IsTrue(chest.TryOpen(Vec2d.Zero, openAt, false));
                string ctx = "opened at " + openAt;
                int last = 0, paid = 0;
                bool sawPartial = false;
                for (double t = 0.0; t <= chest.SequenceSeconds + 0.5; t += 1.0 / 60.0)
                {
                    int due = chest.DueAt(t);
                    Assert.GreaterOrEqual(due, last, ctx + ": never taken back");
                    Assert.LessOrEqual(due, chest.Total, ctx + ": never more than the payout");
                    if (due > 0 && due < chest.Total) sawPartial = true;
                    paid += due - last;   // what a driver pays frame by frame
                    last = due;
                    if (t < TreasureChestPayout.LandingTime(0)) Assert.AreEqual(0, due, ctx + ": nothing before the first coin lands");
                }
                Assert.AreEqual(chest.Total, paid, ctx + ": everything is paid, once");
                Assert.AreEqual(chest.Total, chest.DueAt(chest.PaidBy), ctx);
                Assert.IsTrue(sawPartial, ctx + ": the counter rolls up");
                Assert.AreEqual(TreasureChestPayout.ChestCoins, TreasureChestPayout.ChestCoinsDueAt(TreasureChestPayout.LandingTime(TreasureChestPayout.BurstCoins - 1)));
                Assert.Less(TreasureChestPayout.LandingTime(TreasureChestPayout.BurstCoins - 1), TreasureChestPayout.CountStart, "the chest coins land before the count");
                Assert.Less(chest.PaidBy, chest.SequenceSeconds, ctx);
                Assert.That(chest.SequenceSeconds, Is.InRange(2.5, 4.6), ctx + ": a short climax");
            }
            Assert.AreEqual(0.0, TreasureChestPayout.CountSeconds(0));
            Assert.AreEqual(TreasureChestPayout.CountMaxSeconds, TreasureChestPayout.CountSeconds(1000));
        }

        // ------------------------------------------------------------------------------------------------------------

        private static bool Adjacent(BonusMaze maze, int a, int b)
        {
            int c = a % BonusMaze.Cols, r = a / BonusMaze.Cols;
            for (int dir = 0; dir < 4; dir++)
            {
                if (maze.Linked(c, r, dir) && (r + Dy[dir]) * BonusMaze.Cols + c + Dx[dir] == b) return true;
            }
            return false;
        }

        /// <summary>The neighbour one step closer to the start.</summary>
        private static int Back(BonusMaze maze, int cell)
        {
            int c = cell % BonusMaze.Cols, r = cell / BonusMaze.Cols;
            for (int dir = 0; dir < 4; dir++)
            {
                if (!maze.Linked(c, r, dir)) continue;
                int n = (r + Dy[dir]) * BonusMaze.Cols + c + Dx[dir];
                if (maze.StepsFromStart(n) == maze.StepsFromStart(cell) - 1) return n;
            }
            throw new InvalidOperationException("no way back from " + cell);
        }

        /// <summary>Steps between two cells along the corridors.</summary>
        private static int Steps(BonusMaze maze, int from, int to)
        {
            var dist = new Dictionary<int, int> { { from, 0 } };
            var queue = new Queue<int>();
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                int cell = queue.Dequeue();
                if (cell == to) return dist[cell];
                int c = cell % BonusMaze.Cols, r = cell / BonusMaze.Cols;
                for (int dir = 0; dir < 4; dir++)
                {
                    if (!maze.Linked(c, r, dir)) continue;
                    int n = (r + Dy[dir]) * BonusMaze.Cols + c + Dx[dir];
                    if (dist.ContainsKey(n)) continue;
                    dist[n] = dist[cell] + 1;
                    queue.Enqueue(n);
                }
            }
            return int.MaxValue;
        }

        /// <summary>Steps from a cell to the nearest cell of the way.</summary>
        private static int DepthOffTheWay(BonusMaze maze, int cell)
        {
            int best = int.MaxValue;
            foreach (int w in maze.PathCellIndices) best = Math.Min(best, Steps(maze, cell, w));
            return best;
        }
    }
}
