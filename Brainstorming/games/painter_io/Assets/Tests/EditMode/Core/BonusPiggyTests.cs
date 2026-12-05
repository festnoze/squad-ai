// Rule v2.15 (docs/BONUS_LEVELS_V3.md section 6): the bonus level CASSE-TIRELIRES / PIGGY SMASH in the Core: the layout,
// the piggy banks (PiggyBankController: long exposed trails, never a threat), the human that cannot lose, the burst by a
// cut, determinism and the cross-rate checks, and the switch SimConfig.NonCapturingPlayers. Many seeds per check.
// Pure NUnit + PainterIO.Core, NUnit 3.5 features only.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;

namespace PainterIO.Tests
{
    public sealed class BonusPiggyTests
    {
        private static readonly int[] Rates = { 30, 60, 144 };

        private static Simulation Build(ulong seed, int rate, IController human, double duration, out BonusPiggyField field)
        {
            field = BonusPiggyField.Generate(seed);
            var config = new SimConfig { Seed = seed, TickRate = rate };
            field.ApplyTo(config, null, duration);
            return new Simulation(config, field.Controllers(human), field.Setup(null, duration));
        }

        private static ulong SeedOf(int k) => BonusLevelRules.LevelSeed(k);

        /// <summary>The human of the tests that cuts: it steers at the middle of the exposed part of the nearest live piggy bank's trail, or at the piggy bank itself while it is home.</summary>
        private sealed class Cutter : IController
        {
            public double? DesiredHeading(SimView view, int playerIndex)
            {
                PlayerState me = view.Player(playerIndex);
                double best = double.PositiveInfinity;
                Vec2d target = me.Pos + Vec2d.FromAngle(me.Heading);
                for (int i = 0; i < view.PlayerCount; i++)
                {
                    if (i == playerIndex) continue;
                    PlayerState p = view.Player(i);
                    if (!p.Alive) continue;
                    Vec2d aim = !p.Home && p.Trail.Length > 2.0 ? p.Trail.PointAt(0.5 * (p.Trail.Length - 1.0)) : p.Pos;
                    double d = Vec2d.Distance(me.Pos, aim);
                    if (d < best)
                    {
                        best = d;
                        target = aim;
                    }
                }
                Vec2d to = target - me.Pos;
                return to.LengthSq > 1e-12 ? to.Angle() : me.Heading;
            }
        }

        /// <summary>A human steering at random: a new heading every Interval seconds (its own seed).</summary>
        private sealed class RandomPilot : IController
        {
            private const double Interval = 0.4;
            private readonly Rng rng;
            private double nextAt = -1.0, heading;

            public RandomPilot(ulong seed)
            {
                rng = new Rng(seed);
            }

            public double? DesiredHeading(SimView view, int playerIndex)
            {
                if (view.Time >= nextAt - 1e-9)
                {
                    nextAt = view.Time + Interval;
                    heading = rng.Range(-Math.PI, Math.PI);
                }
                return heading;
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Layout and round.

        [Test]
        public void Layout_NestsApart_InsideTheArena_ClearOfTheHuman_SameSeedSameLayout()
        {
            Assert.GreaterOrEqual(BonusPiggyField.MinNestSpacing, 2.0 * BonusPiggyField.ZoneRadius, "two piggy banks never reach each other");
            double inner = Tuning.ArenaHalfSize > 0 ? BonusPiggyField.ArenaHalfSize - Tuning.ArenaMargin : 0.0;
            for (int s = 0; s < 200; s++)
            {
                BonusPiggyField f = BonusPiggyField.Generate(SeedOf(s));
                BonusPiggyField again = BonusPiggyField.Generate(SeedOf(s));
                Assert.AreEqual(BonusPiggyField.PiggyCount, f.Nests.Length);
                for (int k = 0; k < f.Nests.Length; k++)
                {
                    Assert.AreEqual(f.Nests[k], again.Nests[k], "same seed, same layout");
                    Assert.AreEqual(f.PetalSeeds[k], again.PetalSeeds[k]);
                    double r = f.Nests[k].Length;
                    Assert.LessOrEqual(r + BonusPiggyField.ZoneRadius, inner, "seed " + s + " nest " + k + ": the petals stay in the arena");
                    Assert.GreaterOrEqual(r - BonusPiggyField.ZoneRadius, Tuning.StartDiscRadius + 1.0, "clear of the human's start disc");
                    for (int j = 0; j < k; j++)
                        Assert.GreaterOrEqual(Vec2d.Distance(f.Nests[k], f.Nests[j]), 2.0 * BonusPiggyField.ZoneRadius, "seed " + s);
                }
            }
            Assert.AreNotEqual(BonusPiggyField.Generate(SeedOf(0)).Nests[0], BonusPiggyField.Generate(SeedOf(1)).Nests[0], "another level, another layout");
        }

        [Test]
        public void Round_GodModeHuman_SlowPiggyBanksWithoutSpark()
        {
            Simulation sim = Build(SeedOf(2), 60, new ExternalController(), BonusLevelRules.PiggyDuration, out BonusPiggyField field);
            Assert.AreEqual(1 + BonusPiggyField.PiggyCount, sim.Players.Count);
            Assert.IsTrue(sim.PerPlayerSkills);
            Assert.AreEqual(BonusLevelRules.PiggyDuration, sim.Config.RoundDuration);
            Assert.AreEqual(BonusPiggyField.ArenaHalfSize, sim.Arena.HalfSize);
            Assert.IsNull(sim.Arena.Polygon);
            Assert.IsTrue(sim.Config.Skills[0].SelfCross, "the human crosses its own trail safely");
            Assert.IsFalse(sim.Config.CapturesNothing(0), "the human captures");
            Assert.That(sim.View.EffectiveSpeed(0), Is.EqualTo(Tuning.PawnSpeed * BonusPiggyField.HumanSpeedFactor).Within(1e-9));
            Assert.IsTrue(sim.View.IsShielded(0), "shielded from the start");
            Assert.That(sim.View.ShieldEndTime(0), Is.GreaterThan(sim.Config.RoundDuration));
            for (int i = 1; i < sim.Players.Count; i++)
            {
                Assert.IsTrue(BonusPiggyField.IsPiggy(i));
                Assert.IsTrue(sim.View.DiesOnCut(i), "a cut bursts a piggy bank at once");
                Assert.IsTrue(sim.Config.CapturesNothing(i));
                Assert.IsTrue(sim.View.SelfCrossSafe(i));
                Assert.That(sim.View.EffectiveSpeed(i), Is.EqualTo(Tuning.PawnSpeed * BonusPiggyField.PiggySpeedFactor).Within(1e-9));
                Assert.AreEqual(field.Nests[i - 1], sim.Players[i].Pos);
                Assert.Greater(sim.Grid.CountOf(sim.Players[i].Id), 0, "its nest");
            }
            Assert.IsFalse(BonusPiggyField.IsPiggy(0));
            Assert.IsFalse(BonusPiggyField.IsPiggy(BonusPiggyField.PiggyCount + 1));
        }

        // ------------------------------------------------------------------------------------------------------------
        // The piggy banks.

        [Test]
        public void PiggyBanks_SpendMostOfTheTimeOutWithLongTrails_AndNeverHarmTheHuman()
        {
            double sumOut = 0.0, sumTrail = 0.0;
            long samples = 0;
            for (int s = 0; s < 24; s++)
            {
                // An idle human circling on its start disc: the piggy banks alone.
                Simulation sim = Build(SeedOf(s), 60, new HomeCirclerController(Vec2d.Zero), BonusLevelRules.PiggyDuration, out BonusPiggyField field);
                int n = sim.Players.Count;
                int humanCells = sim.Grid.CountOf(sim.Players[0].Id);
                var nestCells = new int[n];
                var outTicks = new int[n];
                var returns = new int[n];
                for (int i = 1; i < n; i++) nestCells[i] = sim.Grid.CountOf(sim.Players[i].Id);
                int ticks = 0;
                while (!sim.Ended)
                {
                    sim.Step();
                    ticks++;
                    foreach (SimEvent e in sim.LastEvents)
                    {
                        Assert.AreNotEqual(SimEventType.Eliminated, e.Type, "seed " + s + ": nobody is eliminated without a cutter: " + e);
                        if (e.Type == SimEventType.Return && e.Player > 0)
                        {
                            returns[e.Player]++;
                            Assert.AreEqual(0, e.Cells.Length, "a piggy bank captures nothing");
                        }
                    }
                    Assert.IsTrue(sim.Players[0].Alive);
                    Assert.AreEqual(humanCells, sim.Grid.CountOf(sim.Players[0].Id), "seed " + s + ": nothing takes the human's land");
                    for (int i = 1; i < n; i++)
                    {
                        PlayerState p = sim.Players[i];
                        Assert.LessOrEqual(sim.Grid.CountOf(p.Id), nestCells[i], "a nest never grows");
                        Assert.LessOrEqual(Vec2d.Distance(p.Pos, field.Nests[i - 1]), PiggyBankController.MaxExtent,
                                           "seed " + s + " piggy " + i + ": stays in its zone");
                        if (!p.Home) outTicks[i]++;
                        sumTrail += p.Trail.Length;
                        samples++;
                    }
                }
                Assert.AreEqual(RoundEndReason.TimeUp, sim.Result.Reason);
                for (int i = 1; i < n; i++)
                {
                    double share = outTicks[i] / (double)ticks;
                    sumOut += share;
                    Assert.GreaterOrEqual(share, 0.75, "seed " + s + " piggy " + i + ": out of its nest most of the time");
                    Assert.GreaterOrEqual(returns[i], 5, "seed " + s + " piggy " + i + ": it keeps coming back and leaving again");
                }
            }
            double meanOut = sumOut / (24.0 * BonusPiggyField.PiggyCount);
            double meanTrail = sumTrail / samples;
            TestContext.WriteLine("piggy banks: out " + meanOut.ToString("0.000") + " of the time, mean trail " + meanTrail.ToString("0.00") + " u");
            Assert.GreaterOrEqual(meanOut, 0.85);
            Assert.GreaterOrEqual(meanTrail, 4.0, "long exposed trails");
        }

        [Test]
        public void Cutter_BurstsThePiggyBanks_EachOnce_AndIsNeverHarmed()
        {
            int total = 0, allBurst = 0, fewest = int.MaxValue;
            double sumEnd = 0.0;
            for (int s = 0; s < 24; s++)
            {
                Simulation sim = Build(SeedOf(s), 60, new Cutter(), BonusLevelRules.PiggyDuration, out _);
                var burst = new HashSet<int>();
                while (!sim.Ended)
                {
                    sim.Step();
                    foreach (SimEvent e in sim.LastEvents)
                    {
                        if (e.Type != SimEventType.Eliminated) continue;
                        Assert.AreNotEqual(0, e.Player, "seed " + s + ": the human is never eliminated");
                        Assert.AreEqual(0, e.Other, "only the human bursts a piggy bank: " + e);
                        Assert.IsTrue(e.Cause == EliminationCause.TrailCut || e.Cause == EliminationCause.DomainLost, e.ToString());
                        Assert.IsTrue(burst.Add(e.Player), "a piggy bank bursts once");
                    }
                    Assert.IsTrue(sim.Players[0].Alive);
                    Assert.Greater(sim.Grid.CountOf(sim.Players[0].Id), 0);
                }
                total += burst.Count;
                fewest = Math.Min(fewest, burst.Count);
                if (burst.Count == BonusPiggyField.PiggyCount)
                {
                    allBurst++;
                    Assert.AreEqual(RoundEndReason.LastSurvivor, sim.Result.Reason, "the last burst ends the round");
                    sumEnd += sim.Result.EndTime;
                }
            }
            TestContext.WriteLine("cutter: " + (total / 24.0).ToString("0.00") + " bursts per run, fewest " + fewest + ", all burst in " + allBurst
                                  + " runs" + (allBurst > 0 ? " after " + (sumEnd / allBurst).ToString("0.0") + " s on average" : ""));
            Assert.GreaterOrEqual(fewest, 5, "cutting is easy");
            Assert.GreaterOrEqual(allBurst, 12, "a good pilot bursts them all before the time is up");
        }

        [Test]
        public void RandomSteering_LongRuns_NeverEliminateTheHuman()
        {
            for (int s = 0; s < 16; s++)
            {
                Simulation sim = Build(SeedOf(100 + s), 60, new RandomPilot(0xABCDUL + (ulong)s), 60.0, out _);
                while (!sim.Ended)
                {
                    sim.Step();
                    foreach (SimEvent e in sim.LastEvents)
                    {
                        if (e.Type != SimEventType.Eliminated) continue;
                        Assert.AreNotEqual(0, e.Player, "seed " + s + ": " + e);
                        Assert.AreEqual(0, e.Other, "only the human bursts a piggy bank: " + e);
                    }
                    Assert.IsTrue(sim.Players[0].Alive, "seed " + s);
                    Assert.Greater(sim.Grid.CountOf(sim.Players[0].Id), 0, "seed " + s + ": the human always keeps land");
                    Assert.IsTrue(sim.View.IsShielded(0), "shielded the whole time");
                }
                Assert.IsTrue(sim.Result.Reason == RoundEndReason.TimeUp || sim.Result.Reason == RoundEndReason.LastSurvivor, sim.Result.Reason.ToString());
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Determinism and tick rates.

        [Test]
        public void SameSeed_SameRun()
        {
            for (int s = 0; s < 4; s++)
            {
                Simulation a = Build(SeedOf(s), 60, new Cutter(), BonusLevelRules.PiggyDuration, out _);
                Simulation b = Build(SeedOf(s), 60, new Cutter(), BonusLevelRules.PiggyDuration, out _);
                while (!a.Ended)
                {
                    a.Step();
                    b.Step();
                    Assert.AreEqual(a.StateHash(), b.StateHash(), "seed " + s + " tick " + a.Tick);
                }
                Assert.IsTrue(b.Ended);
                Assert.AreEqual(a.Result.EndTime, b.Result.EndTime);
            }
        }

        [Test]
        public void CrossRates_SamePictureAt30_60And144Hz()
        {
            foreach (int rate in Rates)
            {
                int bursts = 0, runs = 0;
                double outShare = 0.0;
                for (int s = 0; s < 6; s++)
                {
                    Simulation idle = Build(SeedOf(s), rate, new HomeCirclerController(Vec2d.Zero), BonusLevelRules.PiggyDuration, out _);
                    long ticks = 0, outTicks = 0;
                    while (!idle.Ended)
                    {
                        idle.Step();
                        ticks++;
                        for (int i = 1; i < idle.Players.Count; i++)
                        {
                            Assert.IsTrue(idle.Players[i].Alive, rate + " Hz seed " + s + ": no piggy bank dies alone");
                            if (!idle.Players[i].Home) outTicks++;
                        }
                    }
                    outShare += outTicks / (double)(ticks * BonusPiggyField.PiggyCount);

                    Simulation cut = Build(SeedOf(s), rate, new Cutter(), BonusLevelRules.PiggyDuration, out _);
                    while (!cut.Ended)
                    {
                        cut.Step();
                        Assert.IsTrue(cut.Players[0].Alive, rate + " Hz seed " + s);
                    }
                    for (int i = 1; i < cut.Players.Count; i++)
                    {
                        if (!cut.Players[i].Alive) bursts++;
                    }
                    runs++;
                }
                TestContext.WriteLine(rate + " Hz: out " + (outShare / runs).ToString("0.000") + ", " + (bursts / (double)runs).ToString("0.00") + " bursts per run");
                Assert.GreaterOrEqual(outShare / runs, 0.85, rate + " Hz");
                Assert.GreaterOrEqual(bursts / (double)runs, 6.0, rate + " Hz");
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // The switch SimConfig.NonCapturingPlayers.

        [Test]
        public void NonCapturingPlayers_ReturnsCaptureNothing_TheDefaultCapturesAsBefore()
        {
            foreach (bool flagged in new[] { false, true })
            {
                var config = new SimConfig { Seed = 7, TurnRateDeg = 0.0 };
                if (flagged) config.NonCapturingPlayers = new[] { true, false };
                // Player 0 leaves its disc east, turns north, west, and comes back south into its disc: a square loop.
                var square = new HeadingScheduleController((0.0, 0.0), (1.0, 0.5 * Math.PI), (2.0, Math.PI), (3.0, -0.5 * Math.PI));
                var setup = new SimSetup
                {
                    PlayerCount = 2,
                    StartPositions = new[] { new Vec2d(-8.0, -8.0), new Vec2d(10.0, 10.0) },
                    StartHeadings = new[] { 0.0, 0.0 },
                    HumanIndex = -1,
                };
                var sim = new Simulation(config, new IController[] { square, new HomeCirclerController(new Vec2d(10.0, 10.0)) }, setup);
                int before = sim.Grid.CountOf(1);
                int captured = 0, returns = 0;
                while (sim.Time < 4.5)
                {
                    sim.Step();
                    foreach (SimEvent e in sim.LastEvents)
                    {
                        if (e.Type != SimEventType.Return || e.Player != 0) continue;
                        returns++;
                        captured += e.Cells.Length;
                    }
                }
                Assert.Greater(returns, 0, "the loop came home");
                if (flagged)
                {
                    Assert.AreEqual(0, captured, "flagged: the return captures nothing");
                    Assert.AreEqual(before, sim.Grid.CountOf(1), "flagged: the domain does not grow");
                    Assert.IsTrue(sim.Players[0].Trail.IsEmpty, "flagged: the trail is cleared at the return");
                }
                else Assert.Greater(sim.Grid.CountOf(1), before + 100, "default: the loop is captured");
            }
            var c = new SimConfig { NonCapturingPlayers = new[] { false, true } };
            SimConfig copy = c.Clone();
            Assert.AreNotSame(c.NonCapturingPlayers, copy.NonCapturingPlayers, "Clone copies the flags");
            Assert.IsTrue(copy.CapturesNothing(1));
            Assert.IsFalse(copy.CapturesNothing(0));
            Assert.IsFalse(copy.CapturesNothing(5), "out of range: captures as usual");
            Assert.IsFalse(new SimConfig().CapturesNothing(0), "null: captures as usual");
        }
    }
}
