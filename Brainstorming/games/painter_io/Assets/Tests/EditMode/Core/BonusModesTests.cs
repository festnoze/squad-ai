// Rule v2.11 (docs/BONUS_LEVEL_PLAN.md section 10): the games of the bonus level in the Core:
// the rotation and the loop field (the treasure maze of rule v2.15: TreasureMazeTests; the slalom of rule v2.15: SlalomTests), the speed ramp, the steering cone and the pickup by enclosure.
// Pure NUnit + PainterIO.Core, NUnit 3.5 features only.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;

namespace PainterIO.Tests
{
    public sealed class BonusModesTests
    {
        // The heading cone of ExternalController (rule v2.11); the slalom of rule v2.15 steers by target x instead (SlalomTests).
        private const double Cone = 55.0 * Math.PI / 180.0;

        // ------------------------------------------------------------------------------------------------------------
        // Rules.

        [Test]
        public void ModeOf_TurnsRunnerMazePiggy_AndNeverRepeats()
        {
            // Rule v2.15 (docs/BONUS_LEVELS_V3.md section 3): Runner, Maze, Piggy; the loop level and the open field are retired.
            Assert.AreEqual(BonusLevelMode.Runner, BonusLevelRules.ModeOf(0));
            Assert.AreEqual(BonusLevelMode.Maze, BonusLevelRules.ModeOf(1));
            Assert.AreEqual(BonusLevelMode.Piggy, BonusLevelRules.ModeOf(2));
            Assert.AreEqual(BonusLevelMode.Runner, BonusLevelRules.ModeOf(3));
            Assert.AreEqual(BonusLevelMode.Piggy, BonusLevelRules.ModeOf(-1), "a negative index counts from the end of the cycle");
            Assert.AreEqual(4, (int)BonusLevelMode.Piggy, "a stable value (launch flag)");
            for (int level = -7; level < 40; level++)
            {
                Assert.AreNotEqual(BonusLevelRules.ModeOf(level), BonusLevelRules.ModeOf(level + 1), "level " + level);
                Assert.AreNotEqual(BonusLevelMode.Field, BonusLevelRules.ModeOf(level), "the open field is out of the rotation");
                Assert.AreNotEqual(BonusLevelMode.Loop, BonusLevelRules.ModeOf(level), "the loop level is out of the rotation");
            }
            Assert.AreEqual(BonusLevelRules.PiggyDuration, BonusLevelRules.DurationOf(BonusLevelMode.Piggy));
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
                ArenaHalfSize = 600.0, CellSize = 1200.0 / 512.0, RoundDuration = duration, ConquestShare = 0.0, LassoEnabled = false,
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
            double nominal = Tuning.PawnSpeed * duration * 0.5 * (BonusTrack.StartFactor + BonusTrack.EndFactor);
            Assert.AreEqual(nominal, sim.Players[0].Pos.X, 0.5, "the run covers the nominal distance");
            Assert.Greater(nominal, 1.5 * Tuning.PawnSpeed * duration, "the ramp makes the run much longer than a plain one");

            var bad = new SimConfig { SpeedRampStart = 0.0, SpeedRampEnd = 2.0, SpeedRampSeconds = 10.0 };
            Assert.Throws<ArgumentException>(() => new Simulation(bad, new IController[] { new ConstantHeadingController(0.0) }, setup));
        }

        // ------------------------------------------------------------------------------------------------------------
        // Runner: rule v2.15 replaced the runner of rule v2.11 (blocks, lanes) by the SLALOM, tested in SlalomTests.

        // Maze: rule v2.15 replaced the maze of rule v2.11 by the treasure maze, tested in TreasureMazeTests.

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
