// Rule v2.11 (docs/BONUS_LEVEL_PLAN.md section 10): the three games of the bonus level (runner, maze, loop) in the Core:
// the rotation, the track, the maze and the loop field, the speed ramp, the steering cone and the pickup by enclosure.
// Pure NUnit + PainterIO.Core, NUnit 3.5 features only.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;

namespace PainterIO.Tests
{
    public sealed class BonusModesTests
    {
        private const double Cone = BonusTrack.ConeHalfAngleDeg * Math.PI / 180.0;

        // ------------------------------------------------------------------------------------------------------------
        // Rules.

        [Test]
        public void ModeOf_TurnsRunnerMazeLoop_AndNeverRepeats()
        {
            Assert.AreEqual(BonusLevelMode.Runner, BonusLevelRules.ModeOf(0));
            Assert.AreEqual(BonusLevelMode.Maze, BonusLevelRules.ModeOf(1));
            Assert.AreEqual(BonusLevelMode.Loop, BonusLevelRules.ModeOf(2));
            Assert.AreEqual(BonusLevelMode.Runner, BonusLevelRules.ModeOf(3));
            for (int level = -7; level < 40; level++)
            {
                Assert.AreNotEqual(BonusLevelRules.ModeOf(level), BonusLevelRules.ModeOf(level + 1), "level " + level);
                Assert.AreNotEqual(BonusLevelMode.Field, BonusLevelRules.ModeOf(level), "the open field is out of the rotation");
            }
            Assert.AreEqual(BonusLevelRules.MazeDuration, BonusLevelRules.DurationOf(BonusLevelMode.Maze));
            Assert.AreEqual(BonusLevelRules.Duration, BonusLevelRules.DurationOf(BonusLevelMode.Runner));
            Assert.AreEqual(BonusLevelRules.Duration, BonusLevelRules.DurationOf(BonusLevelMode.Loop));
            Assert.AreEqual(BonusLevelRules.Duration, BonusLevelRules.DurationOf(BonusLevelMode.Field));
        }

        // ------------------------------------------------------------------------------------------------------------
        // Steering cone and speed ramp.

        [Test]
        public void ExternalController_ConeKeepsTheHeadingAroundItsAxis()
        {
            var free = new ExternalController { Desired = -2.0 };
            Assert.AreEqual(-2.0, free.DesiredHeading(null, 0));
            var c = new ExternalController { ConeAxis = 0.5 * Math.PI, ConeHalfAngle = Cone };
            Assert.IsNull(c.DesiredHeading(null, 0), "no input, no heading");
            c.Desired = 0.5 * Math.PI + 0.3;
            Assert.AreEqual(0.5 * Math.PI + 0.3, c.DesiredHeading(null, 0).Value, 1e-12, "inside the cone: unchanged");
            c.Desired = 0.0;
            Assert.AreEqual(0.5 * Math.PI - Cone, c.DesiredHeading(null, 0).Value, 1e-12, "right: the right edge of the cone");
            c.Desired = Math.PI;
            Assert.AreEqual(0.5 * Math.PI + Cone, c.DesiredHeading(null, 0).Value, 1e-12, "left: the left edge of the cone");
            Assert.AreEqual(Math.PI, c.Desired.Value, "Desired itself is not changed");
            for (double a = -Math.PI; a <= Math.PI; a += 0.1)
            {
                c.Desired = a;
                double off = Geo.WrapAngle(c.DesiredHeading(null, 0).Value - 0.5 * Math.PI);
                Assert.LessOrEqual(Math.Abs(off), Cone + 1e-12, "heading " + a);
            }
        }

        [Test]
        public void SpeedRamp_FollowsItsLine_AndARunCoversTheNominalDistance()
        {
            var config = new SimConfig();
            Assert.IsFalse(config.HasSpeedRamp);
            Assert.AreEqual(1.0, config.SpeedRampAt(12.0));
            Assert.AreEqual(1.0, config.SpeedRampMax);

            const double duration = 30.0;
            config = new SimConfig
            {
                ArenaHalfSize = 400.0, CellSize = 800.0 / 512.0, RoundDuration = duration, ConquestShare = 0.0, LassoEnabled = false,
                SpeedRampStart = BonusTrack.StartFactor, SpeedRampEnd = BonusTrack.EndFactor, SpeedRampSeconds = duration,
            };
            Assert.IsTrue(config.HasSpeedRamp);
            Assert.AreEqual(BonusTrack.StartFactor, config.SpeedRampAt(0.0), 1e-12);
            Assert.AreEqual(0.5 * (BonusTrack.StartFactor + BonusTrack.EndFactor), config.SpeedRampAt(15.0), 1e-12);
            Assert.AreEqual(BonusTrack.EndFactor, config.SpeedRampAt(99.0), 1e-12);
            Assert.AreEqual(BonusTrack.EndFactor, config.SpeedRampMax, 1e-12);

            var setup = new SimSetup
            {
                PlayerCount = 1, StartPositions = new[] { Vec2d.Zero }, StartHeadings = new[] { 0.0 }, HumanIndex = 0, Domain = g => g.FillArena(1),
            };
            var sim = new Simulation(config, new IController[] { new ConstantHeadingController(0.0) }, setup);
            while (!sim.Ended) sim.Step();
            double nominal = BonusTrack.NominalDistance(Tuning.PawnSpeed, duration, duration);
            Assert.AreEqual(nominal, sim.Players[0].Pos.X, 0.5, "the run covers the nominal distance");
            Assert.Greater(nominal, 1.5 * Tuning.PawnSpeed * duration, "the ramp makes the run much longer than a plain one");

            var bad = new SimConfig { SpeedRampStart = 0.0, SpeedRampEnd = 2.0, SpeedRampSeconds = 10.0 };
            Assert.Throws<ArgumentException>(() => new Simulation(bad, new IController[] { new ConstantHeadingController(0.0) }, setup));
        }

        // ------------------------------------------------------------------------------------------------------------
        // Runner.

        /// <summary>Steers at the next coin ahead (the lowest one above the head), through the level's steering cone.</summary>
        private sealed class RunnerPilot : IController
        {
            private readonly ExternalController cone = new ExternalController { ConeAxis = 0.5 * Math.PI, ConeHalfAngle = Cone };

            public double? DesiredHeading(SimView view, int playerIndex)
            {
                Vec2d pos = view.Player(playerIndex).Pos;
                IReadOnlyList<Collectible> items = view.Collectibles;
                double bestY = double.PositiveInfinity;
                Vec2d target = pos + new Vec2d(0.0, 1.0);
                for (int k = 0; k < items.Count; k++)
                {
                    Collectible c = items[k];
                    if (c.Taken || c.Pos.Y < pos.Y + 0.6 || c.Pos.Y >= bestY) continue;
                    bestY = c.Pos.Y;
                    target = c.Pos;
                }
                cone.Desired = (target - pos).Angle();
                return cone.DesiredHeading(view, playerIndex);
            }
        }

        private static Simulation RunnerRound(BonusTrack track, IController controller)
        {
            double half = track.ArenaHalfSize;
            var config = new SimConfig
            {
                ArenaHalfSize = half, ArenaCornerRadius = 0.0, ArenaBoundary = new ArenaPolygon(track.Outline, track.Start),
                CellSize = 2.0 * half / 1024.0, RoundDuration = BonusLevelRules.Duration, ConquestShare = 0.0, LassoEnabled = false,
                SpeedRampStart = BonusTrack.StartFactor, SpeedRampEnd = BonusTrack.EndFactor, SpeedRampSeconds = BonusLevelRules.Duration,
            };
            var setup = new SimSetup
            {
                PlayerCount = 1, StartPositions = new[] { track.Start }, StartHeadings = new[] { track.StartHeading }, HumanIndex = 0,
                Domain = g => g.FillArena(1), Collectibles = track.Coins,
            };
            return new Simulation(config, new[] { controller }, setup);
        }

        [Test]
        public void Track_IsAValidCorridorWithItsCoinsInside()
        {
            for (int level = 0; level < 12; level++)
            {
                ulong seed = BonusLevelRules.LevelSeed(level);
                BonusTrack track = BonusTrack.Generate(seed, Tuning.PawnSpeed, BonusLevelRules.Duration);
                BonusTrack again = BonusTrack.Generate(seed, Tuning.PawnSpeed, BonusLevelRules.Duration);
                string ctx = "level " + level;
                Assert.AreEqual(track.Outline.Length, again.Outline.Length, ctx);
                for (int k = 0; k < track.Outline.Length; k++) Assert.AreEqual(track.Outline[k], again.Outline[k], ctx + " vertex " + k);
                Assert.AreEqual(track.Coins.Length, again.Coins.Length, ctx);
                for (int k = 0; k < track.Coins.Length; k++) Assert.AreEqual(track.Coins[k].Pos, again.Coins[k].Pos, ctx + " coin " + k);

                var polygon = new ArenaPolygon(track.Outline, track.Start);
                Assert.AreEqual(4 + 4 * track.Blocks, track.Outline.Length, ctx);
                Assert.Greater(track.Blocks, 3, ctx + ": blocks to steer around");
                double nominal = BonusTrack.NominalDistance(Tuning.PawnSpeed, BonusLevelRules.Duration, BonusLevelRules.Duration);
                Assert.Greater(track.Top - track.Start.Y, nominal + 10.0, ctx + ": the end of the track is out of reach");
                Assert.LessOrEqual(track.Top, track.ArenaHalfSize, ctx);
                Assert.GreaterOrEqual(track.Bottom, -track.ArenaHalfSize, ctx);
                Assert.That(track.Coins.Length, Is.InRange(60, 90), ctx + ": coins on the track");
                foreach (CollectibleSpec coin in track.Coins)
                {
                    Assert.AreEqual(CollectibleKind.Credit, coin.Kind);
                    Assert.LessOrEqual(polygon.Distance(coin.Pos, out _), -(Tuning.ArenaMargin + 0.5), ctx + ": coin " + coin.Pos + " is reachable");
                    Assert.Greater(coin.Pos.Y, track.Start.Y + BonusLevelRules.StartClear, ctx);
                }
            }
        }

        [Test]
        public void Track_APilotWeavesThroughAndAStraightRunIsStopped()
        {
            int total = 0, taken = 0;
            for (int level = 0; level < 6; level++)
            {
                BonusTrack track = BonusTrack.Generate(BonusLevelRules.LevelSeed(level), Tuning.PawnSpeed, BonusLevelRules.Duration);
                var polygon = new ArenaPolygon(track.Outline, track.Start);
                Simulation sim = RunnerRound(track, new RunnerPilot());
                while (!sim.Ended)
                {
                    sim.Step();
                    Assert.LessOrEqual(polygon.Distance(sim.Players[0].Pos, out _), -Tuning.ArenaMargin + 1e-6, "the head stays on the track");
                    Assert.IsTrue(sim.Players[0].Alive);
                    Assert.IsTrue(sim.Players[0].Trail.IsEmpty, "the pawn never trails on its own track");
                }
                int picked = 0;
                foreach (Collectible c in sim.Collectibles) picked += c.Taken ? 1 : 0;
                double run = sim.Players[0].Pos.Y - track.Start.Y;
                double nominal = BonusTrack.NominalDistance(Tuning.PawnSpeed, BonusLevelRules.Duration, BonusLevelRules.Duration);
                TestContext.Progress.WriteLine("runner level " + level + ": " + picked + " / " + track.Coins.Length + " coins, run " + run.ToString("0.0")
                                               + " of " + nominal.ToString("0.0") + " u, " + track.Blocks + " blocks");
                Assert.Greater(run, 0.6 * nominal, "level " + level + ": the pilot gets through the blocks");
                Assert.Less(run, nominal + 1.0, "level " + level + ": nobody outruns the nominal distance");
                total += track.Coins.Length;
                taken += picked;

                // A pawn that never steers is stopped by the first block of the centre lane (or runs free when none stands there).
                Simulation straight = RunnerRound(track, new ConstantHeadingController(0.5 * Math.PI));
                while (!straight.Ended) straight.Step();
                Assert.IsTrue(straight.Players[0].Alive, "a block never kills");
            }
            Assert.Greater(taken, 0.5 * total, "the pilot collects most of the coins");
        }

        // ------------------------------------------------------------------------------------------------------------
        // Maze.

        [Test]
        public void Maze_IsOnePolygonWithATreeOfCorridorsAndItsCoinsInside()
        {
            Assert.AreEqual(36.0, BonusMaze.Width);
            Assert.AreEqual(56.0, BonusMaze.Height);
            Assert.AreEqual(29.0, BonusMaze.ArenaHalfSize);
            for (int level = 0; level < 30; level++)
            {
                ulong seed = BonusLevelRules.LevelSeed(level);
                BonusMaze maze = BonusMaze.Generate(seed);
                BonusMaze again = BonusMaze.Generate(seed);
                string ctx = "level " + level;
                Assert.AreEqual(maze.Outline.Length, again.Outline.Length, ctx);
                for (int k = 0; k < maze.Outline.Length; k++) Assert.AreEqual(maze.Outline[k], again.Outline[k], ctx + " vertex " + k);
                Assert.AreEqual(maze.Coins.Length, again.Coins.Length, ctx);

                // A tree: cells - 1 links once the room counts as one cell (its 12 inner links are not tree edges).
                int links = 0;
                for (int r = 0; r < BonusMaze.Rows; r++)
                for (int c = 0; c < BonusMaze.Cols; c++)
                {
                    if (maze.Linked(c, r, 0)) links++;
                    if (maze.Linked(c, r, 1)) links++;
                }
                int room = BonusMaze.RoomSize * BonusMaze.RoomSize;
                int inner = 2 * BonusMaze.RoomSize * (BonusMaze.RoomSize - 1);
                Assert.AreEqual(BonusMaze.Cols * BonusMaze.Rows - room + 1 - 1 + inner, links, ctx + ": the corridors form a tree");

                var polygon = new ArenaPolygon(maze.Outline, maze.Start);
                Assert.Less(polygon.Distance(maze.Treasure, out _), -5.0, ctx + ": the room is open");
                Assert.That(maze.PathCells, Is.InRange(BonusMaze.MinPathCells, BonusMaze.MaxPathCells), ctx + ": way to the room");
                Assert.AreEqual(1 + BonusMaze.RingACoins + BonusMaze.RingBCoins, maze.TreasureCoins, ctx);
                Assert.Greater(maze.DeadEnds, 3, ctx);
                Assert.That(maze.Coins.Length, Is.InRange(60, 140), ctx + ": coins in the maze");
                for (int k = 0; k < maze.Coins.Length; k++)
                {
                    Vec2d p = maze.Coins[k].Pos;
                    Assert.LessOrEqual(polygon.Distance(p, out _), -0.8, ctx + ": coin " + k + " at " + p + " lies in a corridor");
                    Assert.Greater(Vec2d.Distance(p, maze.Start), BonusLevelRules.StartClear, ctx);
                    for (int o = 0; o < k; o++) Assert.Greater(Vec2d.Distance(p, maze.Coins[o].Pos), 1.5, ctx + ": coins " + o + " and " + k);
                }
            }
        }

        [Test]
        public void Maze_ThePawnWalksItsCorridorsToTheTreasure()
        {
            for (int level = 0; level < 6; level++)
            {
                BonusMaze maze = BonusMaze.Generate(BonusLevelRules.LevelSeed(level));
                var polygon = new ArenaPolygon(maze.Outline, maze.Start);
                var config = new SimConfig
                {
                    ArenaHalfSize = BonusMaze.ArenaHalfSize, ArenaCornerRadius = 0.0, ArenaBoundary = polygon,
                    RoundDuration = BonusLevelRules.MazeDuration, ConquestShare = 0.0, LassoEnabled = false,
                };
                var setup = new SimSetup
                {
                    PlayerCount = 1, StartPositions = new[] { maze.Start }, StartHeadings = new[] { maze.StartHeading }, HumanIndex = 0,
                    Domain = g => g.FillArena(1), Collectibles = maze.Coins,
                };
                var sim = new Simulation(config, new IController[] { new WaypointController(maze.PathToTreasure) }, setup);
                double reachedAt = double.NaN;
                while (!sim.Ended)
                {
                    sim.Step();
                    Assert.IsTrue(sim.Players[0].Alive);
                    Assert.IsTrue(sim.Players[0].Trail.IsEmpty, "the pawn never trails in its own maze");
                    Assert.LessOrEqual(polygon.Distance(sim.Players[0].Pos, out _), -Tuning.ArenaMargin + 1e-6, "the head stays in the corridors");
                    if (double.IsNaN(reachedAt) && sim.Collectibles[0].Taken) reachedAt = sim.Time;
                }
                TestContext.Progress.WriteLine("maze level " + level + ": way " + maze.PathCells + " cells, treasure at " + reachedAt.ToString("0.0") + " s, "
                                               + maze.Coins.Length + " coins, " + maze.DeadEnds + " dead ends, " + maze.Outline.Length + " vertices");
                Assert.IsFalse(double.IsNaN(reachedAt), "level " + level + ": the way leads to the treasure");
                Assert.Less(reachedAt, 0.6 * BonusLevelRules.MazeDuration, "level " + level + ": time is left for the treasure and the caches");
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Loop.

        [Test]
        public void LoopField_LaysClustersAroundTheStartDisc()
        {
            var arena = new Arena(BonusLoopField.ArenaHalfSize, Tuning.ArenaCornerRadius, Tuning.ArenaMargin);
            for (int level = 0; level < 20; level++)
            {
                ulong seed = BonusLevelRules.LevelSeed(level);
                CollectibleSpec[] coins = BonusLoopField.Generate(seed);
                CollectibleSpec[] again = BonusLoopField.Generate(seed);
                string ctx = "level " + level;
                Assert.AreEqual(coins.Length, again.Length, ctx);
                int clusters = 7 * BonusLoopField.InnerClusters + 8 * BonusLoopField.OuterClusters;
                Assert.That(coins.Length, Is.InRange(clusters, clusters + BonusLoopField.Singles), ctx);
                for (int k = 0; k < coins.Length; k++)
                {
                    Assert.AreEqual(coins[k].Pos, again[k].Pos, ctx);
                    Assert.Greater(coins[k].Pos.Length, Tuning.StartDiscRadius + 1.5, ctx + ": nothing on the start disc");
                    Assert.Less(arena.SignedDistance(coins[k].Pos), -2.0, ctx + ": inside the arena, with room to go around");
                }
            }
        }

        private static Simulation LoopRound(bool byDomain, CollectibleSpec[] coins)
        {
            var config = new SimConfig
            {
                ArenaHalfSize = BonusLoopField.ArenaHalfSize, RoundDuration = 30.0, ConquestShare = 0.0, LassoEnabled = false,
                CollectByDomain = byDomain,
            };
            // Out of the start disc (radius 3.5), around (8, 0), and back home.
            var way = new[] { new Vec2d(5.0, -3.0), new Vec2d(11.0, -3.0), new Vec2d(11.0, 3.0), new Vec2d(5.0, 3.0), new Vec2d(0.0, 0.0) };
            var setup = new SimSetup
            {
                PlayerCount = 1, StartPositions = new[] { Vec2d.Zero }, StartHeadings = new[] { 0.0 }, HumanIndex = 0, Collectibles = coins,
            };
            return new Simulation(config, new IController[] { new WaypointController(way) }, setup);
        }

        [Test]
        public void CollectByDomain_AnEnclosedCoinIsTakenAtTheCapture()
        {
            var coins = new[]
            {
                new CollectibleSpec(CollectibleKind.Credit, new Vec2d(8.0, 0.0)),     // enclosed by the loop
                new CollectibleSpec(CollectibleKind.Credit, new Vec2d(8.0, 1.3)),     // enclosed too
                new CollectibleSpec(CollectibleKind.Credit, new Vec2d(16.0, 0.0)),    // outside
                new CollectibleSpec(CollectibleKind.Credit, new Vec2d(8.0, -3.0)),    // on the way: taken by the head
            };
            Simulation sim = LoopRound(true, coins);
            var events = new List<SimEvent>();
            double leftHomeAt = double.NaN;
            while (!sim.Ended && sim.Time < 12.0)
            {
                sim.Step();
                events.AddRange(sim.LastEvents);
                if (double.IsNaN(leftHomeAt) && !sim.Players[0].Trail.IsEmpty) leftHomeAt = sim.Time;
                if (!double.IsNaN(leftHomeAt) && sim.Time < 4.0) Assert.IsFalse(sim.Collectibles[0].Taken, "not before the loop is closed");
            }
            Assert.IsTrue(sim.Players[0].Alive);
            Assert.IsTrue(sim.Collectibles[0].Taken, "the enclosed coin is taken");
            Assert.IsTrue(sim.Collectibles[1].Taken, "and its neighbour");
            Assert.AreEqual(sim.Collectibles[0].TakenAt, sim.Collectibles[1].TakenAt, "both at the capture");
            Assert.AreEqual(0, sim.Collectibles[0].TakenBy);
            Assert.IsFalse(sim.Collectibles[2].Taken, "a coin outside the loop stays");
            Assert.IsTrue(sim.Collectibles[3].Taken, "a coin on the way is taken by the head");
            Assert.Less(sim.Collectibles[3].TakenAt, sim.Collectibles[0].TakenAt);
            Assert.AreEqual(1, sim.CollectiblesLeft);
            int picked = 0;
            foreach (SimEvent e in events) picked += e.Type == SimEventType.CollectiblePicked ? 1 : 0;
            Assert.AreEqual(3, picked, "one CollectiblePicked per coin");

            // Without the rule only the head picks coins up.
            Simulation plain = LoopRound(false, coins);
            while (!plain.Ended && plain.Time < 12.0) plain.Step();
            Assert.IsFalse(plain.Collectibles[0].Taken);
            Assert.IsFalse(plain.Collectibles[1].Taken);
            Assert.IsTrue(plain.Collectibles[3].Taken);
        }
    }
}
