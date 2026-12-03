// Rule v2.6 (docs/BONUS_LEVEL_PLAN.md 3c): a round that starts with active Boost / Shield time (SimSetup.StartBoostSeconds,
// StartShieldSeconds). Pure NUnit + PainterIO.Core, NUnit 3.5 features only.
//
// The runner (SimTestKit conventions): player 0 owns [-12, 0] x [-4, 4], starts at (-0.9375, 0.0625) heading East and runs
// East; player 1 idles at (24, 24).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;
using static PainterIO.Tests.SimTestKit;

namespace PainterIO.Tests
{
    public sealed class StartEffectsTests
    {
        private enum Bonuses { None, ShieldOnly, Boost, PerPlayerWithout }

        private static Simulation Runner(int rate, Bonuses bonuses, double[] boost, double[] shield, out EventLog log)
        {
            var sb = new SimBuilder(rate);
            switch (bonuses)
            {
                case Bonuses.ShieldOnly: sb.Config.ShieldBonus = new BonusSpec(true, 100.0, 3.0); break;
                case Bonuses.Boost: sb.Config.BoostBonus = new BonusSpec(true, 100.0, 3.0); break;
                case Bonuses.PerPlayerWithout: sb.Config.Skills = new[] { PlayerSkills.None, PlayerSkills.None }; break;
            }
            sb.AddRect(-12, -4, 0, 4, V(-1 + H, H), East, Legs((East, 60)));
            sb.AddIdle(V(24, 24));
            sb.StartBoostSeconds = boost;
            sb.StartShieldSeconds = shield;
            Simulation sim = sb.Build();
            log = new EventLog(sim);
            return sim;
        }

        [Test]
        public void V26_StartBoost_FactorUntilEnd_EventsAtFirstStep_BoostEndedWithoutBonuses()
        {
            foreach (Bonuses bonuses in new[] { Bonuses.None, Bonuses.ShieldOnly, Bonuses.Boost, Bonuses.PerPlayerWithout })
            {
                foreach (int rate in CrossRates)
                {
                    string ctx = bonuses + " " + rate + " Hz: ";
                    Simulation sim = Runner(rate, bonuses, new[] { 2.0, 0.0 }, null, out EventLog log);
                    Assert.AreEqual(bonuses == Bonuses.ShieldOnly, sim.Config.BonusesEnabled && !sim.Config.BoostBonus.Enabled, ctx + "variant");
                    Assert.IsTrue(sim.View.IsBoosted(0), ctx + "boosted from t = 0");
                    Assert.AreEqual(2.0, sim.View.BoostEndTime(0));
                    Assert.IsFalse(sim.View.IsBoosted(1), ctx + "only the player given a start boost");

                    sim.Step();
                    Assert.Greater(log.All.Count, 0);
                    SimEvent started = log.All[0];
                    Assert.AreEqual(SimEventType.BoostStarted, started.Type, ctx + "the first event of the first Step\n" + log.Dump());
                    Assert.AreEqual(0.0, started.Time);
                    Assert.AreEqual(0, started.Player);
                    Assert.AreEqual(2.0, started.Value);
                    Assert.AreEqual(0L, log.Ticks[0], ctx + "raised before the motion of tick 0");
                    Assert.That(sim.View.EffectiveSpeed(0), Is.EqualTo(6.0 * 1.3).Within(1e-9), ctx + "boosted speed");
                    Assert.That(sim.Players[0].Pos.X, Is.EqualTo(-0.9375 + 7.8 / rate).Within(1e-9), ctx + "the first tick is boosted");

                    RunUntilTime(sim, 3.0);
                    Assert.AreEqual(1, log.Count(SimEventType.BoostStarted), ctx + "raised once");
                    SimEvent ended = log.Single(SimEventType.BoostEnded, 0);
                    Assert.AreEqual(2.0, ended.Value);
                    Assert.That(ended.Time, Is.EqualTo(2.0).Within(1e-9), ctx + "cleared at the end of the tick that reaches 2 s");
                    Assert.IsFalse(sim.View.IsBoosted(0));
                    Assert.That(sim.View.EffectiveSpeed(0), Is.EqualTo(6.0).Within(1e-9));
                    // 2 s x rate ticks start before the end: 6 u/s for 3 s plus 0.3 x 6 u/s for 2 s.
                    Assert.That(sim.Players[0].Pos.X, Is.EqualTo(-0.9375 + 18.0 + 3.6).Within(1e-6), ctx + "boost distance");
                    Assert.AreEqual(0, sim.EventCapHits);
                }
            }
        }

        [Test]
        public void V26_StartEffects_HashedOnlyWhenGiven_AndFieldBonusExtendsOnlyWhenLater()
        {
            Simulation two = Runner(60, Bonuses.None, new[] { 2.0, 0.0 }, null, out _);
            Simulation three = Runner(60, Bonuses.None, new[] { 3.0, 0.0 }, null, out _);
            Simulation shield = Runner(60, Bonuses.None, null, new[] { 2.0, 0.0 }, out _);
            Simulation none = Runner(60, Bonuses.None, null, null, out _);
            Assert.AreNotEqual(two.StateHash(), three.StateHash(), "the start boost is hashed");
            Assert.AreNotEqual(two.StateHash(), none.StateHash());
            Assert.AreNotEqual(shield.StateHash(), none.StateHash(), "the start shield is hashed");
            Assert.AreNotEqual(shield.StateHash(), two.StateHash());

            // A field Boost of 2 s picked at about 0.63 s never shortens a 10 s start boost; a field Shield of 3 s picked at
            // about 0.88 s extends a 1.5 s start shield (the boosted head runs at 7.8 u/s).
            var sb = new SimBuilder(60);
            sb.Config.BoostBonus = new BonusSpec(true, 100.0, 2.0);
            sb.Config.ShieldBonus = new BonusSpec(true, 100.0, 3.0);
            sb.AddRect(-12, -4, 0, 4, V(-1 + H, H), East, Legs((East, 60)));
            sb.AddIdle(V(24, 24));
            sb.StartBoostSeconds = new[] { 10.0, 0.0 };
            sb.StartShieldSeconds = new[] { 1.5, 0.0 };
            Simulation sim = sb.Build();
            var log = new EventLog(sim);
            sim.Step();
            Assert.AreEqual(SimEventType.BoostStarted, log.All[0].Type);
            Assert.AreEqual(SimEventType.ShieldStarted, log.All[1].Type, "boost then shield for one player");
            sim.DebugPlaceBonus(BonusType.Boost, V(5, H));
            sim.DebugPlaceBonus(BonusType.Shield, V(7, H));
            RunUntilTime(sim, 2.5);
            Assert.AreEqual(2, log.Count(SimEventType.BonusPicked, 0), log.Dump());
            Assert.AreEqual(10.0, sim.Players[0].BoostEnd, "the end never moves earlier");
            Assert.That(sim.Players[0].ShieldEnd, Is.GreaterThan(2.5), "a later field shield end wins");
            Assert.AreEqual(0, log.Count(SimEventType.ShieldEnded, 0), "the start shield end was replaced");
        }

        /// <summary>
        /// A (0) runs East from its domain [-12, 0] x [-4, 4]; F (1) comes up x = 1.0625 and comes within contact distance (0.63)
        /// of A's trail at t = 0.81, goes on 0.5 u and turns back South at 0.81 + 1/12 (contact until about 0.976 s); a third
        /// player idles.
        /// </summary>
        private static Simulation Crossing(int rate, double[] shield, out EventLog log)
        {
            var sb = new SimBuilder(rate);
            sb.AddRect(-12, -4, 0, 4, V(-1 + H, H), East, Legs((East, 60)));
            double startY = (H - 0.63) - 6.0 * 0.81;
            sb.AddRect(0, -7, 2.5, -5, V(1 + H, startY), North, new HeadingScheduleController((0.0, North), (0.81 + 1.0 / 12.0, South)));
            sb.AddIdle(V(-24, 24));
            sb.StartShieldSeconds = shield;
            Simulation sim = sb.Build();
            log = new EventLog(sim);
            return sim;
        }

        [Test]
        public void V26_StartShield_NoCutUntilEnd_ShieldEndedAtExactTime()
        {
            foreach (int rate in CrossRates)
            {
                // Control: without the shield F cuts A's trail at 0.81 s.
                Simulation open = Crossing(rate, null, out EventLog openLog);
                RunUntilTime(open, 0.9);
                Assert.That(openLog.Single(SimEventType.Cut, 0).Time, Is.EqualTo(0.81).Within(1e-6), rate + " Hz control");

                // A 1.37 s start shield covers the whole contact: no cut, the shield ends at exactly 1.37 s.
                Simulation sim = Crossing(rate, new[] { 1.37, 0.0, 0.0 }, out EventLog log);
                sim.Step();
                SimEvent started = log.All[0];
                Assert.AreEqual(SimEventType.ShieldStarted, started.Type, rate + " Hz\n" + log.Dump());
                Assert.AreEqual(0.0, started.Time);
                Assert.AreEqual(0, started.Player);
                Assert.AreEqual(-1, started.Other);
                AssertNear(V(-1 + H, H), started.Point, 0.0, "the head at t = 0");
                Assert.AreEqual(1.37, started.Value);
                RunUntilTime(sim, 2.0);
                Assert.AreEqual(0, log.Count(SimEventType.Cut), rate + " Hz: a shielded trail is never cut\n" + log.Dump());
                SimEvent ended = log.Single(SimEventType.ShieldEnded, 0);
                Assert.That(ended.Time, Is.EqualTo(1.37).Within(1e-9), rate + " Hz: exact end");
                Assert.AreEqual(1.37, ended.Value);
                Assert.IsFalse(sim.View.IsShielded(0));
                Assert.IsTrue(sim.Players[0].Alive);

                // A 0.9 s start shield ends while F is still over the trail: the cut happens at that exact instant.
                Simulation shortShield = Crossing(rate, new[] { 0.9, 0.0, 0.0 }, out EventLog shortLog);
                RunUntilTime(shortShield, 1.2);
                Assert.That(shortLog.Single(SimEventType.ShieldEnded, 0).Time, Is.EqualTo(0.9).Within(1e-9));
                Assert.That(shortLog.Single(SimEventType.Cut, 0).Time, Is.EqualTo(0.9).Within(1e-9), rate + " Hz: cut at the end instant");
            }
        }

        [Test]
        public void V26_StartShield_SurvivesABomb()
        {
            for (int run = 0; run < 2; run++)
            {
                bool shielded = run == 1;
                var sb = new SimBuilder(60);
                sb.Config.BombBonus = new BonusSpec(true, 100.0, 0.0);
                sb.Config.BombRadius = 3.0;
                sb.AddRect(-12, -4, 0, 4, V(-1 + H, H), East, Legs((East, 60)));
                sb.AddRect(12, 0, 16, 2, V(14 + H, 1 + H), West, Legs((West, 60)));   // 2.39 u from the bomb at the pickup
                sb.AddIdle(V(-24, 24));
                if (shielded) sb.StartShieldSeconds = new[] { 0.0, 5.0, 0.0 };
                Simulation sim = sb.Build();
                sim.DebugPlaceBonus(BonusType.Bomb, V(6, H));
                var log = new EventLog(sim);
                Assert.IsTrue(RunUntil(sim, s => log.Count(SimEventType.BombExploded) > 0, 2.0), "the bomb exploded");
                if (shielded)
                {
                    Assert.IsTrue(sim.Players[1].Alive, "a start shield survives the blast");
                    Assert.AreEqual(0, log.Count(SimEventType.Eliminated));
                }
                else
                {
                    Assert.AreEqual(EliminationCause.Bomb, log.Single(SimEventType.Eliminated, 1).Cause, "control: the blast kills");
                }
            }
        }

        [Test]
        public void V26_StartBoost_CountsInHeadGraceCheck()
        {
            // 30 Hz: a tick moves 0.2 u, a boosted tick 0.26 u; HeadGrace 0.22 fits only without the boost.
            Func<double[], Simulation> build = boost =>
            {
                var config = new SimConfig { TickRate = 30, HeadGrace = 0.22 };
                var setup = new SimSetup { StartPositions = new[] { IdleCorners[0], IdleCorners[2] }, HumanIndex = -1, StartBoostSeconds = boost };
                return new Simulation(config, new IController[] { null, null }, setup);
            };
            Assert.IsNotNull(build(null));
            Assert.IsNotNull(build(new[] { 0.0, 0.0 }));
            Assert.Throws<ArgumentException>(() => build(new[] { 0.0, 5.0 }), "a start boost counts in the check");
            Assert.Throws<ArgumentException>(() => build(new[] { -1.0, 0.0 }), "negative seconds");
            Assert.Throws<ArgumentException>(() => build(new[] { double.NaN }), "NaN seconds");
            Assert.Throws<ArgumentException>(() => build(new[] { double.PositiveInfinity }), "infinite seconds");
            var shieldSetup = new SimSetup
            {
                StartPositions = new[] { IdleCorners[0], IdleCorners[2] }, HumanIndex = -1, StartShieldSeconds = new[] { -0.5, 0.0 },
            };
            Assert.Throws<ArgumentException>(() => new Simulation(new SimConfig(), new IController[] { null, null }, shieldSetup));
        }

        [Test]
        public void V26_ZeroOrNullStartEffects_BitIdentical()
        {
            foreach (bool bonuses in new[] { false, true })
            {
                var runs = new List<Simulation>();
                var logs = new List<EventLog>();
                double[][] boosts = { null, new[] { 0.0, 0.0 }, new[] { 0.0 }, new double[0] };
                double[][] shields = { null, new[] { 0.0, 0.0 }, null, new[] { 0.0, 0.0, 0.0 } };
                for (int v = 0; v < boosts.Length; v++)
                {
                    var sb = new SimBuilder(60);
                    sb.Config.Seed = 9;
                    if (bonuses)
                    {
                        sb.Config.BoostBonus = new BonusSpec(true, 1.5, 3.0);
                        sb.Config.ShieldBonus = new BonusSpec(true, 2.5, 3.0);
                        sb.Config.BonusLifetime = 2.0;
                    }
                    sb.AddRect(-12, -4, 0, 4, V(-1 + H, H), East, Legs((East, 8), (North, 2), (West, 9)));
                    sb.AddIdle(V(24, 24));
                    sb.StartBoostSeconds = boosts[v];
                    sb.StartShieldSeconds = shields[v];
                    Simulation sim = sb.Build();
                    runs.Add(sim);
                    logs.Add(new EventLog(sim));
                }
                for (int k = 0; k < 24; k++)
                {
                    foreach (Simulation sim in runs) RunUntilTime(sim, 0.5 * (k + 1));
                    for (int v = 1; v < runs.Count; v++) Assert.AreEqual(runs[0].StateHash(), runs[v].StateHash(), "variant " + v + " at " + runs[0].Time);
                }
                for (int v = 1; v < runs.Count; v++) Assert.AreEqual(Describe(logs[0].All), Describe(logs[v].All), "variant " + v + " events");
                if (bonuses) Assert.Greater(logs[0].Count(SimEventType.BonusSpawned), 0, "the bonus run is live");
            }
        }
    }
}
