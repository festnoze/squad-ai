// Rule v2.8 (docs/CONTRACT.md section 37): the spark becomes a per-player skill and the away speed. Pure NUnit +
// PainterIO.Core (no UnityEngine), NUnit 3.5 features only. Every test checks the invariants after every tick.
//
// The cut scenario (the geometry of R11_TwoAttackersSameInstantLargestSWins): the victim (player 0) owns [-6, 0] x
// [-3, 3] and runs East along y = 0.0625 from (-0.9375, 0.0625), so it exits at x = 0 at t = 0.15625; the attacker
// (player 1) owns [5, 9] x [12, 16] and comes South along x = 7.0625 from y = 12.6925 + 6 shift: its head touches the
// victim's trail point (7.0625, 0.0625) (arc 7.0625) at t = 2 + shift. Players 2 and 3 idle in far corners.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;
using static PainterIO.Tests.SimTestKit;

namespace PainterIO.Tests
{
    public class SparkSkillV28Tests
    {
        private const double Eps = 1e-7;      // EventEpsilonSeconds (catch candidates are shifted by it)
        private const double CutS = 7 + H;    // arc of the cut point of the cut scenario
        private const int VictimCells = 48 * 48;

        private static PlayerSkills NoSpark(double away = 1.0) => new PlayerSkills { AwaySpeedFactor = away };

        private static PlayerSkills WithSpark(double factor, double away = 1.0) => new PlayerSkills { SparkSpeedFactor = factor, AwaySpeedFactor = away };

        /// <summary>The cut scenario. skills null = a round without per-player skills (page mode).</summary>
        private static Simulation CutScenario(int rate, PlayerSkills[] skills, double shift = 0.0, double[] startShield = null)
        {
            var b = new SimBuilder(rate);
            b.AddRect(-6, -3, 0, 3, V(-1 + H, H), East, new ConstantHeadingController(East));
            b.AddRect(5, 12, 9, 16, V(7 + H, 12.6925 + 6.0 * shift), South, new ConstantHeadingController(South));
            b.AddIdle(IdleCorners[2]);
            b.AddIdle(IdleCorners[3]);
            b.Config.Skills = skills;
            b.StartShieldSeconds = startShield;
            return b.Build();
        }

        private static PlayerSkills[] Four(PlayerSkills victim, PlayerSkills attacker = null)
        {
            return new[] { victim, attacker ?? WithSpark(1.8), WithSpark(1.8), WithSpark(1.8) };
        }

        // ------------------------------------------------------------------------------------------------------------
        // Without the spark skill: death at the cut instant.

        [Test]
        public void V28_NoSparkDiesAtTheCutInstantAtEveryTickRate()
        {
            CrossRate("V28 no spark", rate => CutScenario(rate, Four(NoSpark())), 2.5, (rate, sim, log) =>
            {
                SimEvent cut = log.Single(SimEventType.Cut, 0);
                Assert.AreEqual(1, cut.Other);
                Assert.That(cut.Time, Is.EqualTo(2.0).Within(1e-9));
                Assert.That(cut.S, Is.EqualTo(CutS).Within(1e-9));
                SimEvent elim = log.Single(SimEventType.Eliminated, 0);
                Assert.AreEqual(EliminationCause.TrailCut, elim.Cause);
                Assert.AreEqual(1, elim.Other, "Other = the cutter");
                Assert.AreEqual(cut.Time, elim.Time, "the elimination has the group time of the cut");
                Assert.AreEqual(log.IndexOf(cut) + 1, log.IndexOf(elim), "Cut, then Eliminated right after it");
                Assert.AreEqual(VictimCells, elim.Cells.Length, "the victim's domain is freed");
                Assert.AreEqual(0, log.Count(SimEventType.SparkCaught), "no spark, no SparkCaught");
                PlayerState v = sim.Players[0];
                Assert.IsFalse(v.Alive);
                Assert.AreEqual(EliminationCause.TrailCut, v.Cause);
                Assert.AreEqual(VictimCells, v.FinalCells);
                Assert.That(v.EliminatedAt, Is.EqualTo(2.0).Within(1e-9));
                Assert.AreEqual(0, sim.Grid.CountOf(1));
                Assert.AreEqual(1, sim.Players[1].Kills, "a kill of the cutter");
                Assert.AreEqual(1, sim.Players[1].CutsMade);
                Assert.AreEqual(4, sim.RankOf(0), "ranked when it died: three players still alive");
            }, s => Assert.IsNull(s.Players[0].Spark, "never a spark on a player without the skill"));
        }

        [Test]
        public void V28_KillConsequencesOfAnInstantDeathEqualThoseOfASparkKill()
        {
            // The killer owns every kill reward: inheritance (whole domain), kill speed boost, kill shield.
            Func<PlayerSkills> killer = () => new PlayerSkills
            {
                SparkSpeedFactor = 1.8, InheritanceShare = 1.0, KillSpeedBoostPerKill = 0.1, KillSpeedBoostCap = 0.3, KillShieldDuration = 2.0,
            };
            Simulation instant = CutScenario(60, Four(NoSpark(), killer()));
            var li = new EventLog(instant);
            RunUntilTime(instant, 2.5);
            Simulation spark = CutScenario(60, Four(WithSpark(1.8), killer()));
            var ls = new EventLog(spark);
            RunUntilTime(spark, 3.5);

            SimEvent ei = li.Single(SimEventType.Eliminated, 0), es = ls.Single(SimEventType.Eliminated, 0);
            Assert.AreEqual(EliminationCause.TrailCut, ei.Cause);
            Assert.AreEqual(EliminationCause.Spark, es.Cause);
            Assert.That(es.Time, Is.EqualTo(2.0 + (11 + H - CutS) / 4.8 + Eps).Within(1e-9), "the spark race of the control");
            foreach (var pair in new[] { (instant, li, ei), (spark, ls, es) })
            {
                Simulation sim = pair.Item1;
                EventLog log = pair.Item2;
                string label = pair.Item3.Cause.ToString();
                SimEvent inherited = log.Single(SimEventType.DomainInherited, 1);
                Assert.AreEqual(0, inherited.Other, label);
                Assert.AreEqual(VictimCells, inherited.Cells.Length, label + ": the whole domain is inherited");
                Assert.AreEqual(pair.Item3.Time, inherited.Time, label + ": rewards at the kill's group time");
                Assert.AreEqual(1, log.Count(SimEventType.InheritanceBridged, 1), label + ": the kill line becomes a bridge band");
                SimEvent boosted = log.Single(SimEventType.SpeedBoosted, 1);
                Assert.That(boosted.Value, Is.EqualTo(1.1).Within(1e-12), label);
                SimEvent shield = log.Single(SimEventType.ShieldStarted, 1);
                Assert.That(shield.Value, Is.EqualTo(pair.Item3.Time + 2.0).Within(1e-12), label);
                Assert.AreEqual(1, sim.Players[1].Kills, label);
                Assert.AreEqual(2, OwnerAt(sim, -3, 0), label + ": inherited domain");
                Assert.AreEqual(2, OwnerAt(sim, 7 + H, 6 + H), label + ": the bridge band along the killer's trail");
                Assert.AreEqual(2, OwnerAt(sim, 3 + H, H), label + ": the bridge band along the victim's trail");
                Assert.AreEqual(0, log.Count(SimEventType.DomainSevered), label + ": one domain, nothing severed");
            }
        }

        [Test]
        public void V28_AShieldStillProtectsATrailWithoutSpark()
        {
            Simulation sim = CutScenario(60, Four(NoSpark()), 0.0, new[] { 3.0, 0.0, 0.0, 0.0 });
            var log = new EventLog(sim);
            RunUntilTime(sim, 3.5);
            Assert.AreEqual(0, log.Count(SimEventType.Cut), "a shielded trail cannot be cut");
            Assert.AreEqual(0, log.Count(SimEventType.Eliminated));
            Assert.IsTrue(sim.Players[0].Alive);

            Simulation control = CutScenario(60, Four(NoSpark()), 0.0, new[] { 1.0, 0.0, 0.0, 0.0 });
            var lc = new EventLog(control);
            RunUntilTime(control, 2.5);
            Assert.AreEqual(EliminationCause.TrailCut, lc.Single(SimEventType.Eliminated, 0).Cause, "the shield ended at 1 s: the cut at 2 s kills");
        }

        [Test]
        public void V28_TwoCutsOfTheSameTrailInOneInstantGiveOneDeathToTheLargestS()
        {
            var b = new SimBuilder(60);
            b.AddRect(-6, -3, 0, 3, V(-1 + H, H), East, new ConstantHeadingController(East));
            int a1 = b.AddRect(1, 12, 5, 16, V(3 + H, 12.6925), South, new ConstantHeadingController(South));
            int a2 = b.AddRect(5, 12, 9, 16, V(7 + H, 12.6925), South, new ConstantHeadingController(South));
            b.AddIdle(IdleCorners[3]);
            b.Config.Skills = new[] { NoSpark(), NoSpark(), NoSpark(), NoSpark() };
            Simulation sim = b.Build();
            var log = new EventLog(sim);
            RunUntilTime(sim, 2.5);
            SimEvent cut = log.Single(SimEventType.Cut, 0);
            Assert.AreEqual(a2, cut.Other, "the cut closest to the head (largest s) wins");
            SimEvent elim = log.Single(SimEventType.Eliminated, 0);
            Assert.AreEqual(a2, elim.Other);
            Assert.AreEqual(1, sim.Players[a2].Kills);
            Assert.AreEqual(1, sim.Players[a2].CutsMade);
            Assert.AreEqual(0, sim.Players[a1].CutsMade);
            Assert.AreEqual(0, sim.Players[a1].Kills);
        }

        [Test]
        public void V28_ACutterCaughtInTheSameInstantStillKillsButGetsNoReward()
        {
            // The cut at t = 2.005 (not a tick boundary); the cutter's own spark catches it 0.5 eps before + the eps shift,
            // so both fall in the same event group: step b eliminates the cutter, step c still applies its cut (it was
            // alive at the start of the instant): the victim dies, the dead cutter is credited, no kill reward runs.
            const double shift = 0.005;
            PlayerSkills cutter = new PlayerSkills { SparkSpeedFactor = 1.8, KillSpeedBoostPerKill = 0.1, KillSpeedBoostCap = 0.3 };
            Simulation sim = CutScenario(60, Four(NoSpark(), cutter), shift);
            bool done = false;
            sim.BeforeTick += s =>
            {
                if (done || s.Time < 1.5 - 1e-9) return;
                done = true;
                double l0 = s.Players[1].Trail.Length;
                double closing = s.View.SparkSpeedFor(1) - s.Config.PawnSpeed;
                Assert.That(closing, Is.EqualTo(4.8).Within(1e-12));
                s.DebugForceCut(1, l0 - closing * (2.0 + shift - 0.5 * Eps - s.Time), 2);
            };
            var log = new EventLog(sim);
            RunUntilTime(sim, 2.5);
            SimEvent caught = log.Single(SimEventType.SparkCaught, 1);
            SimEvent elim = log.Single(SimEventType.Eliminated, 0);
            Assert.AreEqual(EliminationCause.TrailCut, elim.Cause);
            Assert.AreEqual(1, elim.Other);
            Assert.AreEqual(caught.Time, elim.Time, "one event group");
            Assert.That(log.IndexOf(caught), Is.LessThan(log.IndexOf(elim)), "step b before step c");
            Assert.AreEqual(1, sim.Players[1].Kills, "credited although it died first");
            Assert.AreEqual(0, log.Count(SimEventType.SpeedBoosted), "a dead killer gets no reward");
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        [TestCase(240)]
        public void V28_ACutAtTheClosureInstantHasNoEffect(int rate)
        {
            // R14 with the RulesTests race: the cut and the return both at t = 0.51 (across a tick boundary at 144 and 240 Hz).
            Simulation sim = RaceSetup(rate, 6.0 * 0.51, 4 + H + 0.63 + 6.0 * 0.51);
            var log = new EventLog(sim);
            RunUntilTime(sim, 0.6);
            SimEvent ret = log.Single(SimEventType.Return, 0);
            Assert.That(ret.Time, Is.EqualTo(0.51).Within(1e-9));
            Assert.IsFalse(ret.Chased);
            Assert.AreEqual(0, log.Count(SimEventType.Cut), "no Cut event\n" + log.Dump());
            Assert.AreEqual(0, log.Count(SimEventType.Eliminated));
            Assert.IsTrue(sim.Players[0].Alive);
            Assert.AreEqual(0, sim.Players[1].CutsMade);
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        [TestCase(240)]
        public void V28_ACutLessThanEpsBeforeTheReturnAcrossATickBoundaryHasNoEffect(int rate)
        {
            // The cut 0.3 eps before t = 0.5 (a tick end at every rate), the return 0.3 eps after it, in the next tick: R14
            // (closer than EventEpsilonSeconds = simultaneous, the closure wins). The victim must not die in the first tick.
            const double tc = 0.5 - 0.3 * Eps, tr = 0.5 + 0.3 * Eps;
            Simulation sim = RaceSetup(rate, 6.0 * tr, 4 + H + 0.63 + 6.0 * tc);
            var log = new EventLog(sim);
            RunUntilTime(sim, 0.6);
            SimEvent ret = log.Single(SimEventType.Return, 0);
            Assert.That(ret.Time, Is.EqualTo(tr).Within(1e-12));
            Assert.IsFalse(ret.Chased);
            Assert.AreEqual(0, log.Count(SimEventType.Cut), "no Cut event\n" + log.Dump());
            Assert.IsTrue(sim.Players[0].Alive);
            Assert.AreEqual(0, sim.Players[1].CutsMade);
        }

        [Test]
        public void V28_ACutBeforeTheReturnKillsAndThereIsNoReturn()
        {
            // The R13b race: cut at t = 0.51, return due at t = 0.52333 (same tick at 30 Hz): with a spark the victim is
            // saved (chased); without the skill it dies at the cut.
            Simulation sim = RaceSetup(30, 6.0 * (0.5 + 0.7 / 30.0), 4 + H + 0.63 + 6.0 * (0.5 + 0.3 / 30.0));
            var log = new EventLog(sim);
            RunUntilTime(sim, 0.6);
            SimEvent elim = log.Single(SimEventType.Eliminated, 0);
            Assert.AreEqual(EliminationCause.TrailCut, elim.Cause);
            Assert.That(elim.Time, Is.EqualTo(0.51).Within(1e-9));
            Assert.AreEqual(0, log.Count(SimEventType.Return, 0));
        }

        private static Simulation RaceSetup(int rate, double headX, double attackerX)
        {
            var b = new SimBuilder(rate);
            b.AddRect(-12, -4, 0, 4, V(-6, H), West, new ConstantHeadingController(West));
            b.AddRect(7, -2, 10, 2, V(attackerX, H), West, new ConstantHeadingController(West));
            b.AddIdle(IdleCorners[0]);
            b.Config.Skills = new[] { NoSpark(), NoSpark(), NoSpark() };
            Simulation sim = b.Build();
            sim.DebugSetTrail(0, new[] { V(0, 3 + H), V(4 + H, 3 + H), V(4 + H, -2 + H), V(headX, -2 + H) });
            return sim;
        }

        [Test]
        public void V28_AnInstantDeathErasesAPendingLassoPocket()
        {
            // The PocketScenario path (pocket at t = 3.5) with the cutter touching the loop's bottom leg at t = 4.0.
            var sb = new SimBuilder(60);
            sb.Config.LassoFirstSpawn = 1000.0;   // no ring on the field: the charge is given by the test
            sb.AddRect(-12, -4, 0, 4, V(-1 + H, H), East,
                       Legs((East, 9), (South, 4), (West, 4), (North, 5), (East, 2), (South, 4), (West, 7)));
            sb.AddRect(6, -6, 13, -1, V(10.5, -3.5), West, new HomeCirclerController(V(10.5, -3.5)));
            int c = sb.AddRect(3, -30, 7, -27, V(5 + H, -3.9375 - 0.63 - 24.0), North,
                               new HeadingScheduleController((0.0, North), (4.0 + 1.0 / 12.0, South)));
            // The cutter turns back on its own line: SelfCross so that never matters.
            sb.Config.Skills = new[] { new PlayerSkills { SelfCross = true, Lasso = true }, NoSpark(), new PlayerSkills { SelfCross = true } };
            Simulation sim = sb.Build();
            sim.DebugSetCharged(0, true);
            int bCells = sim.Grid.CountOf(2);
            var log = new EventLog(sim);
            RunUntilTime(sim, 5.0);
            SimEvent pocket = log.Single(SimEventType.LassoPocket, 0);
            Assert.That(pocket.Time, Is.EqualTo(3.5).Within(1e-9));
            SimEvent elim = log.Single(SimEventType.Eliminated, 0);
            Assert.AreEqual(EliminationCause.TrailCut, elim.Cause);
            Assert.AreEqual(c, elim.Other);
            Assert.That(elim.Time, Is.EqualTo(4.0).Within(1e-9));
            Assert.AreEqual(0, sim.Players[0].Pocket.Count, "the pending pocket is erased");
            Assert.AreEqual(0, log.Count(SimEventType.Return, 0));
            Assert.AreEqual(2, OwnerAt(sim, 7 + H, -2 + H), "the rival cell inside the pocket keeps its owner");
            Assert.AreEqual(bCells, sim.Grid.CountOf(2));
        }

        // ------------------------------------------------------------------------------------------------------------
        // Without per-player skills nothing changes.

        [Test]
        public void V28_PageModeKeepsTheRoundsSparkForEveryone()
        {
            Simulation sim = CutScenario(60, null);
            var log = new EventLog(sim);
            Assert.IsFalse(sim.View.DiesOnCut(0));
            Assert.AreEqual(sim.Config.SparkSpeedFactor, sim.Config.SparkFactorOf(0));
            Assert.AreEqual(1.0, sim.View.AwaySpeedFactorOf(0));
            RunUntilTime(sim, 2.1);
            Assert.AreEqual(1, log.Count(SimEventType.Cut, 0));
            Assert.IsNotNull(sim.Players[0].Spark);
            Assert.AreEqual(sim.Config.SparkSpeed, sim.Players[0].Spark.Speed, "exactly SparkSpeedFactor x PawnSpeed");
            RunUntilTime(sim, 3.5);
            Assert.AreEqual(EliminationCause.Spark, log.Single(SimEventType.Eliminated, 0).Cause);
            Assert.AreEqual(1, log.Count(SimEventType.SparkCaught, 0));
        }

        [Test]
        public void V28_TreeModeWithTheRoundsSparkPlaysTheSameRoundAsPageMode()
        {
            // Every player with the page's spark (1.8) and no away speed: the same events at the same times and the same
            // positions (the hash differs only because a round with per-player skills hashes the skills).
            foreach (int rate in CrossRates)
            {
                Simulation page = CutScenario(rate, null);
                Simulation tree = CutScenario(rate, Four(WithSpark(Tuning.SparkSpeedFactor), WithSpark(Tuning.SparkSpeedFactor)));
                var lp = new EventLog(page);
                var lt = new EventLog(tree);
                for (int k = 0; k < 4 * rate; k++)
                {
                    page.Step();
                    tree.Step();
                    for (int i = 0; i < 4; i++) Assert.AreEqual(page.Players[i].Pos, tree.Players[i].Pos, "rate " + rate + " tick " + k);
                }
                Assert.AreEqual(Describe(lp.All), Describe(lt.All), "rate " + rate);
                for (int k = 0; k < lp.All.Count; k++) Assert.AreEqual(lp.All[k].Time, lt.All[k].Time, "rate " + rate + " event " + k);
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // The spark factors.

        [TestCase(4.0, 1.0)]
        [TestCase(3.0, 1.0)]
        [TestCase(2.0, 1.0)]
        [TestCase(1.5, 1.0)]
        [TestCase(4.0, 1.5)]
        [TestCase(3.0, 1.2)]
        [TestCase(2.0, 1.2)]
        [TestCase(1.5, 1.2)]
        public void V28_EachSparkFactorRunsThatManyTimesTheVictimsSpeed(double factor, double away)
        {
            Simulation sim = CutScenario(60, Four(WithSpark(factor, away)));
            var log = new EventLog(sim);
            Assert.AreEqual(factor, sim.View.SparkFactorOf(0));
            Assert.That(sim.View.SparkSpeedFor(0), Is.EqualTo(factor * 6.0 * away).Within(1e-12));
            RunUntil(sim, s => s.Players[0].Spark != null, 2.5);
            Spark spark = sim.Players[0].Spark;
            Assert.IsNotNull(spark, "a spark with the skill");
            double victimSpeed = sim.View.EffectiveSpeed(0);
            Assert.That(victimSpeed, Is.EqualTo(6.0 * away).Within(1e-12), "a trailing victim runs at its away speed");
            Assert.That(spark.Speed, Is.EqualTo(factor * victimSpeed).Within(1e-12), "x factor of the speed the victim runs at");
            // The closed form of the catch (SimView.SparkCatchEta counts the away speed): the victim keeps running East.
            double catchAt = sim.Time + sim.View.SparkCatchEta(0);
            RunUntilTime(sim, catchAt + 0.5);
            SimEvent caught = log.Single(SimEventType.SparkCaught, 0);
            Assert.That(caught.Time, Is.EqualTo(catchAt + Eps).Within(1e-9));
        }

        [Test]
        public void V28_TheSparkFollowsABoostedVictimAndItsKillSpeedBoost()
        {
            Simulation sim = CutScenario(60, Four(WithSpark(3.0, 1.2)), 0.0);
            sim.Players[0].SpeedMultiplier = 1.3;
            sim.Players[0].BoostEnd = 10.0;   // boosted through the cut
            RunUntil(sim, s => s.Players[0].Spark != null, 2.5);
            double expected = 3.0 * 6.0 * 1.3 * sim.Config.BoostSpeedFactor * 1.2;
            Assert.That(sim.Players[0].Spark.Speed, Is.EqualTo(expected).Within(1e-9));
            Assert.That(sim.Players[0].Spark.Speed, Is.EqualTo(3.0 * sim.View.EffectiveSpeed(0)).Within(1e-9));
        }

        // ------------------------------------------------------------------------------------------------------------
        // Away speed.

        private static Simulation RunEast(int rate, PlayerSkills mover)
        {
            var b = new SimBuilder(rate);
            // East until t = 2, North until t = 13/6 (so the way back does not run over its own trail), then West home.
            b.AddRect(-6, -3, 0, 3, V(-1 + H, H), East, Legs((East, 12), (North, 1), (West, 30)));
            b.AddIdle(IdleCorners[2]);
            b.Config.Skills = new[] { mover, NoSpark() };
            return b.Build();
        }

        [TestCase(30, 5)]
        [TestCase(60, 10)]
        [TestCase(144, 23)]
        public void V28_AwaySpeedAppliesFromTheFirstTickThatStartsOffTheDomain(int rate, int firstAwayTick)
        {
            // The exit at x = 0 is at t = 0.15625; the first tick that starts with the head off its domain is
            // ceil(0.15625 rate) (like Conduction, the factor is read at tick start for the whole tick).
            Simulation sim = RunEast(rate, NoSpark(1.5));
            var log = new EventLog(sim);
            RunUntilTime(sim, 1.0);
            Assert.That(log.Single(SimEventType.Exit, 0).Time, Is.EqualTo(0.15625).Within(1e-9), "the exit instant is exact");
            double home = 6.0 * firstAwayTick / rate;
            double expected = -1 + H + home + 9.0 * (1.0 - (double)firstAwayTick / rate);
            Assert.That(sim.Players[0].Pos.X, Is.EqualTo(expected).Within(1e-9));
        }

        [Test]
        public void V28_AwaySpeedExactDistancesAndTheSwitchBackAtTheReturn()
        {
            // 60 Hz: East for 2 s, North for 1/6 s, then West. Ticks 0..9 at 6 u/s (home), then 9 u/s off the domain.
            Simulation sim = RunEast(60, NoSpark(1.5));
            var log = new EventLog(sim);
            double previous = sim.Players[0].Pos.X;
            int tick = 0;
            RunUntilTime(sim, 2.0, true, s =>
            {
                double step = s.Players[0].Pos.X - previous;
                previous = s.Players[0].Pos.X;
                Assert.That(step, Is.EqualTo(tick < 10 ? 0.1 : 0.15).Within(1e-12), "tick " + tick);
                tick++;
            });
            double xTurn = sim.Players[0].Pos.X;
            Assert.That(xTurn, Is.EqualTo(-1 + H + 1.0 + 9.0 * (110.0 / 60.0)).Within(1e-9));
            // North for 10 ticks, then West at 9 u/s until the return at x = 0 (inside a tick: the return instant uses that
            // tick's speed).
            double returnAt = 13.0 / 6.0 + xTurn / 9.0;
            RunUntilTime(sim, 4.5);
            Assert.That(sim.Players[0].Pos.Y, Is.EqualTo(H + 1.5).Within(1e-9), "the North leg at 9 u/s");
            SimEvent ret = log.Single(SimEventType.Return, 0);
            Assert.That(ret.Time, Is.EqualTo(returnAt).Within(1e-9));
            // From the first tick that starts on the domain, 6 u/s again.
            int back = (int)Math.Ceiling(returnAt * 60.0 - 1e-9);
            double xBack = 0.0 - 9.0 * (back / 60.0 - returnAt);
            double expected = xBack - 6.0 * (4.5 - back / 60.0);
            Assert.That(sim.Players[0].Pos.X, Is.EqualTo(expected).Within(1e-9));
            Assert.That(sim.View.EffectiveSpeed(0), Is.EqualTo(6.0).Within(1e-12), "home: no away speed");
        }

        [Test]
        public void V28_ConductionAndAwaySpeedNeverMultiply()
        {
            // Home factor 1.3 (7.8 u/s) until the first tick start off the domain (8/60 s at 60 Hz), then away 1.5 (9 u/s).
            Simulation sim = RunEast(60, new PlayerSkills { HomeSpeedFactor = 1.3, AwaySpeedFactor = 1.5 });
            Assert.That(sim.View.EffectiveSpeed(0), Is.EqualTo(7.8).Within(1e-12));
            RunUntilTime(sim, 1.0);
            Assert.That(sim.Players[0].Pos.X, Is.EqualTo(-1 + H + 7.8 * 8.0 / 60.0 + 9.0 * 52.0 / 60.0).Within(1e-9));
            Assert.That(sim.View.EffectiveSpeed(0), Is.EqualTo(9.0).Within(1e-12));
            Assert.That(sim.View.AwaySpeedOf(0), Is.EqualTo(9.0).Within(1e-12));
        }

        [Test]
        public void V28_PageModeHasNoAwaySpeed()
        {
            var b = new SimBuilder(60);
            b.AddRect(-6, -3, 0, 3, V(-1 + H, H), East, new ConstantHeadingController(East));
            b.AddIdle(IdleCorners[2]);
            Simulation sim = b.Build();
            RunUntilTime(sim, 1.0);
            Assert.That(sim.Players[0].Pos.X, Is.EqualTo(-1 + H + 6.0).Within(1e-9));
            Assert.AreEqual(6.0, sim.View.AwaySpeedOf(0));
        }

        // ------------------------------------------------------------------------------------------------------------
        // HeadGrace, the largest speed product, validation.

        [Test]
        public void V28_HeadGraceCheckCountsTheAwaySpeed()
        {
            // TickRate 10: PawnSpeed x Dt = 0.6 u < HeadGrace 1. Away x1.8: 1.08 u >= HeadGrace: rejected.
            Func<PlayerSkills, Simulation> build = s =>
            {
                var cfg = new SimConfig { TickRate = 10, TurnRateDeg = 0.0, Skills = new[] { s, NoSpark() } };
                return new Simulation(cfg, new IController[] { new ConstantHeadingController(0.0), new ConstantHeadingController(0.0) },
                                      new SimSetup { StartPositions = new[] { V(-10, 0), V(10, 0) } });
            };
            Assert.DoesNotThrow(() => build(NoSpark(1.5)));
            Assert.Throws<ArgumentException>(() => build(NoSpark(1.8)));
            Assert.Throws<ArgumentException>(() => build(new PlayerSkills { HomeSpeedFactor = 1.2, AwaySpeedFactor = 1.8 }));
        }

        [Test]
        public void V28_TheLargestOwnSpeedFactorCountsTheLargerOfHomeAndAway()
        {
            Assert.AreEqual(1.8 * 1.3, new PlayerSkills { HomeSpeedFactor = 1.5, AwaySpeedFactor = 1.8, KillSpeedBoostCap = 0.3 }.MaxOwnSpeedFactor, 1e-12);
            Assert.AreEqual(1.5 * 1.3, new PlayerSkills { HomeSpeedFactor = 1.5, AwaySpeedFactor = 1.2, KillSpeedBoostCap = 0.3 }.MaxOwnSpeedFactor, 1e-12);
            Assert.AreEqual(1.8, new PlayerSkills { AwaySpeedFactor = 1.8 }.MaxOwnSpeedFactor, 1e-12);
            Assert.AreEqual(1.0, new PlayerSkills { AwaySpeedFactor = 0.8 }.MaxOwnSpeedFactor, 1e-12);
            Assert.AreEqual(1.0, PlayerSkills.None.MaxOwnSpeedFactor);
        }

        [Test]
        public void V28_ValidationOfTheTwoNewFields()
        {
            Assert.IsNull(new PlayerSkills().Validate(), "defaults: no spark, no away speed");
            Assert.IsNull(new PlayerSkills { SparkSpeedFactor = 1.5, AwaySpeedFactor = 1.8 }.Validate());
            Assert.IsNotNull(new PlayerSkills { SparkSpeedFactor = -1.0 }.Validate());
            Assert.IsNotNull(new PlayerSkills { SparkSpeedFactor = double.NaN }.Validate());
            Assert.IsNotNull(new PlayerSkills { SparkSpeedFactor = double.PositiveInfinity }.Validate());
            Assert.IsNotNull(new PlayerSkills { AwaySpeedFactor = 0.0 }.Validate());
            Assert.IsNotNull(new PlayerSkills { AwaySpeedFactor = double.NaN }.Validate());
            Assert.IsNotNull(new PlayerSkills { AwaySpeedFactor = double.PositiveInfinity }.Validate());
            Assert.IsFalse(PlayerSkills.None.HasSpark);
            Assert.IsFalse(PlayerSkills.None.HasAwaySpeed);
            Assert.AreEqual(Tuning.SparkSpeedFactor, PlayerSkills.FromGlobal(new SimConfig()).SparkSpeedFactor, "page mode: the round's spark");
            Assert.AreEqual(1.0, PlayerSkills.FromGlobal(new SimConfig()).AwaySpeedFactor);
            var cfg = new SimConfig { Skills = new[] { NoSpark(1.2), WithSpark(4.0) } };
            Assert.AreEqual(0.0, cfg.SparkFactorOf(0));
            Assert.IsFalse(cfg.HasSparkOf(0));
            Assert.AreEqual(4.0, cfg.SparkFactorOf(1));
            Assert.AreEqual(1.2, cfg.AwaySpeedFactorOf(0));
            Assert.AreEqual(Tuning.SparkSpeedFactor, new SimConfig().SparkFactorOf(0), "Skills null: the round's factor");
            Assert.AreEqual(4.0 * 6.0 * 1.0, cfg.PlayerSparkSpeedOf(1, 1.0), 1e-12);
        }

        [Test]
        public void V28_TreeModeHashesTheNewSkills()
        {
            Simulation a = CutScenario(60, Four(WithSpark(2.0)));
            Simulation b = CutScenario(60, Four(WithSpark(3.0)));
            Simulation c = CutScenario(60, Four(WithSpark(2.0, 1.2)));
            Assert.AreNotEqual(a.StateHash(), b.StateHash());
            Assert.AreNotEqual(a.StateHash(), c.StateHash());
        }
    }
}
