// Rule v2.0 (contract 35): field bonuses (Boost, Shield) and the per-exit lasso charge. Pure NUnit + PainterIO.Core.
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;
using static PainterIO.Tests.SimTestKit;

namespace PainterIO.Tests
{
    public sealed class BonusTests
    {
        // Player 0 owns [-12, 0] x [-4, 4], starts at (-1 + H, H) heading East and runs East forever (exit at x = 0); player 1 idles.
        private static Simulation Runner(SimConfig tweak, out EventLog log, Vec2d? forcedBonus = null)
        {
            var sb = new SimBuilder(60);
            if (tweak != null) CopyBonusConfig(tweak, sb.Config);
            sb.AddRect(-12, -4, 0, 4, V(-1 + H, H), East, Legs((East, 60)));
            sb.AddIdle(V(24, 24));
            sb.ForcedBonusPos = forcedBonus;
            Simulation sim = sb.Build();
            log = new EventLog(sim);
            return sim;
        }

        private static void CopyBonusConfig(SimConfig from, SimConfig to)
        {
            to.BoostBonus = from.BoostBonus;
            to.ShieldBonus = from.ShieldBonus;
            to.BonusLifetime = from.BonusLifetime;
            to.LassoEnabled = from.LassoEnabled;
            to.LassoMode = from.LassoMode;
            to.LassoFirstSpawn = from.LassoFirstSpawn;
        }

        [Test]
        public void Bonuses_DisabledByDefault_NothingSpawnsAndHashIgnoresTheSpec()
        {
            var a = new SimConfig();
            Assert.IsFalse(a.BoostBonus.Enabled);
            Assert.IsFalse(a.ShieldBonus.Enabled);
            Assert.AreEqual(LassoMode.Rings, a.LassoMode);

            var other = new SimConfig();
            other.BoostBonus = new BonusSpec(false, 3.0, 9.0);
            Simulation s1 = Runner(null, out EventLog l1);
            Simulation s2 = Runner(other, out EventLog l2);
            StepN(s1, 600);
            StepN(s2, 600);
            Assert.AreEqual(s1.StateHash(), s2.StateHash());
            Assert.AreEqual(0, l1.Count(SimEventType.BonusSpawned));
            Assert.AreEqual(0, l2.Count(SimEventType.BonusSpawned));
        }

        [Test]
        public void Boost_PickupSpeedsUpTheHeadForItsDuration()
        {
            var cfg = new SimConfig { BoostBonus = new BonusSpec(true, 100.0, 2.0) };
            Simulation sim = Runner(cfg, out EventLog log);
            sim.DebugPlaceBonus(BonusType.Boost, V(3, H));
            Assert.IsNotNull(sim.View.BoostBonus);
            Assert.IsNull(sim.View.ShieldBonus);

            RunUntil(sim, s => log.Count(SimEventType.BoostStarted) > 0, 3.0);
            SimEvent picked = log.Single(SimEventType.BonusPicked, 0);
            SimEvent started = log.Single(SimEventType.BoostStarted, 0);
            Assert.AreEqual((int)BonusType.Boost, picked.Other);
            Assert.That(started.Value, Is.EqualTo(started.Time + 2.0).Within(1e-9));
            Assert.IsNull(sim.View.BoostBonus, "a picked bonus leaves the field");
            Assert.IsTrue(sim.View.IsBoosted(0));
            Assert.That(sim.View.EffectiveSpeed(0), Is.EqualTo(6.0 * 1.3).Within(1e-9));
            Assert.That(sim.View.EffectiveSpeed(1), Is.EqualTo(6.0).Within(1e-9));

            RunUntilTime(sim, started.Value + 0.1);
            Assert.AreEqual(1, log.Count(SimEventType.BoostEnded, 0));
            Assert.IsFalse(sim.View.IsBoosted(0));
            Assert.That(sim.View.EffectiveSpeed(0), Is.EqualTo(6.0).Within(1e-9));
            // Covered distance: 6 u/s before the pickup tick, then 1.3 x faster for the 2 s of the boost, then 6 u/s again.
            double x = sim.Players[0].Pos.X;
            double expected = (-1 + H) + 6.0 * sim.Time + 6.0 * 0.3 * 2.0;
            Assert.That(x, Is.EqualTo(expected).Within(0.35), "boost distance");
        }

        [Test]
        public void Shield_PickupProtectsTheTrailThenEnds()
        {
            var cfg = new SimConfig { ShieldBonus = new BonusSpec(true, 100.0, 1.5) };
            Simulation sim = Runner(cfg, out EventLog log);
            sim.DebugPlaceBonus(BonusType.Shield, V(3, H));
            RunUntil(sim, s => log.Count(SimEventType.ShieldStarted) > 0, 3.0);
            SimEvent started = log.Single(SimEventType.ShieldStarted, 0);
            Assert.AreEqual(-1, started.Other);
            Assert.That(started.Value, Is.EqualTo(started.Time + 1.5).Within(1e-9));
            Assert.IsTrue(sim.View.IsShielded(0));
            Assert.That(sim.View.ShieldEndTime(0), Is.EqualTo(started.Value).Within(1e-9));
            Assert.IsFalse(sim.View.IsBoosted(0));

            RunUntilTime(sim, started.Value + 0.1);
            SimEvent ended = log.Single(SimEventType.ShieldEnded, 0);
            Assert.That(ended.Time, Is.EqualTo(started.Value).Within(1e-9));
            Assert.IsFalse(sim.View.IsShielded(0));
        }

        [Test]
        public void Bonus_SpawnsExpiresAndRespawnsDeterministically()
        {
            ulong first = 0;
            for (int run = 0; run < 2; run++)
            {
                var cfg = new SimConfig { BoostBonus = new BonusSpec(true, 2.0, 5.0), BonusLifetime = 3.0 };
                var sb = new SimBuilder(60);
                CopyBonusConfig(cfg, sb.Config);
                sb.Config.Seed = 77;
                sb.AddIdle(V(-24, -24));
                sb.AddIdle(V(24, 24));
                Simulation sim = sb.Build();
                var log = new EventLog(sim);

                RunUntilTime(sim, 1.9);
                Assert.AreEqual(0, log.Count(SimEventType.BonusSpawned), "nothing before the first interval");
                RunUntilTime(sim, 2.1);
                SimEvent spawned = log.Single(SimEventType.BonusSpawned);
                Assert.That(spawned.Time, Is.EqualTo(2.0).Within(1.0 / 60.0 + 1e-9));
                Assert.That(spawned.Value, Is.EqualTo(spawned.Time + 3.0).Within(1e-9));
                Bonus bonus = sim.View.BoostBonus;
                Assert.IsNotNull(bonus);
                Assert.That(bonus.Pos.X, Is.EqualTo(spawned.Point.X));
                Assert.IsTrue(sim.Arena.SignedDistance(bonus.Pos) <= -(sim.Config.ArenaMargin + sim.Config.BonusRadius));

                RunUntilTime(sim, 5.2);
                Assert.AreEqual(1, log.Count(SimEventType.BonusExpired), "nobody took it in its lifetime");
                Assert.IsNull(sim.View.BoostBonus);
                RunUntilTime(sim, 7.2);
                Assert.AreEqual(2, log.Count(SimEventType.BonusSpawned), "the timer restarted at the expiry");
                RunUntilTime(sim, 12.0);
                if (run == 0) first = sim.StateHash();
                else Assert.AreEqual(first, sim.StateHash(), "same seed, same hash");
            }
        }

        [Test]
        public void Bots_BothBrainsPlayWithBonusesAndPerExitLasso()
        {
            foreach (BotBrain brain in new[] { BotBrain.V2, BotBrain.Legacy })
            {
                var cfg = new SimConfig
                {
                    Seed = 5, TickRate = 60, RoundDuration = 120.0, LassoEnabled = true, LassoMode = LassoMode.PerExit,
                    BoostBonus = new BonusSpec(true, 5.0, 5.0), ShieldBonus = new BonusSpec(true, 5.0, 4.0), ConquestShare = 0.0,
                };
                var controllers = new IController[4];
                for (int i = 0; i < 4; i++) controllers[i] = BotFactory.Create(brain, i, 100UL + (ulong)i, false, true);
                var sim = new Simulation(cfg, controllers, new SimSetup { HumanIndex = -1 });
                var log = new EventLog(sim);
                RunUntilTime(sim, 120.0);
                Assert.AreEqual(0, sim.EventCapHits);
                Assert.Greater(log.Count(SimEventType.BonusSpawned), 4, brain + ": bonuses spawn");
                if (brain == BotBrain.V2) Assert.Greater(log.Count(SimEventType.BonusPicked), 0, "the V2 bots go for the bonuses (the legacy brain ignores them)");
                Assert.AreEqual(0, log.Count(SimEventType.RingSpawned), brain + ": no ring");
            }
        }

        [Test]
        public void Lasso_PerExit_ChargesEveryExitAndNeverSpawnsARing()
        {
            foreach (LassoMode mode in new[] { LassoMode.PerExit, LassoMode.Rings })
            {
                var cfg = new SimConfig { LassoEnabled = true, LassoMode = mode, LassoFirstSpawn = 1.0 };
                var sb = new SimBuilder(60);
                CopyBonusConfig(cfg, sb.Config);
                sb.AddRect(-12, -4, 0, 4, V(-1 + H, H), East, Legs((East, 5), (West, 10)));
                sb.AddIdle(V(24, 24));
                Simulation sim = sb.Build();
                var log = new EventLog(sim);

                RunUntil(sim, s => log.Count(SimEventType.Exit, 0) > 0, 3.0);
                if (mode == LassoMode.PerExit) Assert.IsTrue(sim.Players[0].Charged, "charged at the exit");
                else Assert.IsFalse(sim.Players[0].Charged);
                RunUntil(sim, s => log.Count(SimEventType.Return, 0) > 0, 6.0);
                Assert.IsFalse(sim.Players[0].Charged, "an unused per-exit charge is discarded at the return");
                RunUntilTime(sim, 5.0);
                if (mode == LassoMode.PerExit) Assert.AreEqual(0, log.Count(SimEventType.RingSpawned), "no ring in PerExit mode");
                else Assert.IsTrue(log.Count(SimEventType.RingSpawned) > 0, "the ring still spawns in Rings mode");
            }
        }
    }
}
