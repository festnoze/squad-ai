// Rule v2.5 (docs/skills/SKILLS_CONTRACT.md section 9.3): the bots and the Bomb field bonus. A bot that can pick a bomb up
// walks to it, the weakest bots ignore it, and a bot at home leaves the blast of a bomb a rival is about to set off.
using System;
using NUnit.Framework;
using PainterIO.Core;

namespace PainterIO.Tests
{
    public class BombBotTests
    {
        private static Vec2d V(double x, double y) => new Vec2d(x, y);

        /// <summary>A rival that walks straight at a point (the bomb), at the engine's turn rate.</summary>
        private sealed class WalkTo : IController
        {
            private readonly Vec2d to;
            public WalkTo(Vec2d to) { this.to = to; }
            public double? DesiredHeading(SimView view, int playerIndex)
            {
                Vec2d rel = to - view.Player(playerIndex).Pos;
                return rel.LengthSq < 1e-12 ? (double?)null : rel.Angle();
            }
        }

        /// <summary>Two players far apart (24 u, beyond any sense radius), bombs on with global rules.</summary>
        private static Simulation TwoBots(AiController bot0, AiController bot1)
        {
            var config = new SimConfig { Seed = 3, RoundDuration = 60.0 };
            config.BombBonus = new BonusSpec(true, TraitDefaults.BonusSpawnInterval, 0.0);
            var setup = new SimSetup
            {
                PlayerCount = 2, HumanIndex = -1,
                StartPositions = new[] { V(-12, 0), V(12, 0) },
            };
            return new Simulation(config, new IController[] { bot0, bot1 }, setup);
        }

        private static AiController Bot(AiArchetype archetype, ulong seed, Action<AiTraits> edit = null)
        {
            AiTraits t = AiTraits.Preset(archetype);
            t.AttackDelay = 1000.0;   // no strike gets in the way of what is measured
            edit?.Invoke(t);
            return new AiController(t, seed);
        }

        [Test]
        public void V25_Bot_HeadsToABombItCanPickUp()
        {
            AiController bot = Bot(AiArchetype.Conqueror, 11);
            Simulation sim = TwoBots(bot, Bot(AiArchetype.Guardian, 12));
            sim.Step();
            Vec2d bomb = V(-12, 5.5);   // neutral ground 5.5 u from the head, 2 u beyond the start disc
            sim.DebugPlaceBonus(BonusType.Bomb, bomb);
            double startDist = Vec2d.Distance(sim.Players[0].Pos, bomb);
            bool aimed = false;
            double closest = startDist;
            for (int k = 0; k < sim.Config.TickRate && !sim.Ended; k++)
            {
                sim.Step();
                if (bot.Intent == AiIntent.Ring && bot.TryGetTarget(out Vec2d target) && Vec2d.Distance(target, bomb) < 1e-9) aimed = true;
                closest = Math.Min(closest, Vec2d.Distance(sim.Players[0].Pos, bomb));
                if (sim.BonusOnField(BonusType.Bomb) == null) break;   // picked up (once the engine handles the bomb)
            }
            TestContext.WriteLine("start " + startDist.ToString("F2") + " u, closest " + closest.ToString("F2") + " u, aimed " + aimed);
            Assert.IsTrue(aimed, "the bot walks to the bomb (Intent Ring, target = the bomb)");
            Assert.Greater(startDist - closest, 2.0, "the head came closer to the bomb");
        }

        [Test]
        public void V25_Bot_PicksTheBombUp()
        {
            AiController bot = Bot(AiArchetype.Conqueror, 11);
            Simulation sim = TwoBots(bot, Bot(AiArchetype.Guardian, 12));
            int picker = -1;
            sim.EventRaised += e =>
            {
                if (e.Type == SimEventType.BonusPicked && e.Other == (int)BonusType.Bomb && picker < 0) picker = e.Player;
            };
            sim.Step();
            sim.DebugPlaceBonus(BonusType.Bomb, V(-12, 5.5));
            for (int k = 0; k < 3 * sim.Config.TickRate && !sim.Ended && picker < 0; k++) sim.Step();
            Assert.AreEqual(0, picker, "bot 0 picked the bomb up within 3 s");
            Assert.IsNull(sim.BonusOnField(BonusType.Bomb), "the bomb left the field");
        }

        [Test]
        public void V25_Bot_WeakestBotsIgnoreTheBomb()
        {
            AiController bot = Bot(AiArchetype.Conqueror, 11, t => t.UseBonuses = false);
            Simulation sim = TwoBots(bot, Bot(AiArchetype.Guardian, 12));
            sim.Step();
            sim.DebugPlaceBonus(BonusType.Bomb, V(-12, 5.5));
            for (int k = 0; k < 2 * sim.Config.TickRate && !sim.Ended; k++)
            {
                sim.Step();
                Assert.AreNotEqual(AiIntent.Ring, bot.Intent, "a bot without UseBonuses never walks to a pickup");
            }
        }

        private static Simulation BombRound(ulong seed, double seconds, out int picks, out int escapes)
        {
            AiArchetype[] lineup = { AiArchetype.Opportunist, AiArchetype.Conqueror, AiArchetype.Guardian, AiArchetype.Hunter };
            var config = new SimConfig { Seed = seed, RoundDuration = seconds };
            config.BombBonus = new BonusSpec(true, TraitDefaults.BonusSpawnInterval, 0.0);
            var bots = new AiController[lineup.Length];
            var controllers = new IController[lineup.Length];
            for (int i = 0; i < lineup.Length; i++)
            {
                bots[i] = new AiController(AiTraits.Preset(lineup[i]), unchecked(seed * 7919UL + (ulong)i * 104729UL + 17UL));
                controllers[i] = bots[i];
            }
            var sim = new Simulation(config, controllers, new SimSetup { PlayerCount = lineup.Length, HumanIndex = -1 });
            int count = 0;
            sim.EventRaised += e => { if (e.Type == SimEventType.BonusPicked && e.Other == (int)BonusType.Bomb) count++; };
            long guard = (long)(seconds * config.TickRate) + 10;
            while (!sim.Ended && guard-- > 0) sim.Step();
            picks = count;
            escapes = 0;
            for (int i = 0; i < bots.Length; i++) escapes += bots[i].BombEscapes;
            return sim;
        }

        [Test]
        public void V25_Bot_BombRoundsRunAndAreDeterministic()
        {
            Simulation a = BombRound(9, 150.0, out int picks, out int escapes);
            Simulation b = BombRound(9, 150.0, out int picks2, out _);
            TestContext.WriteLine("bombs picked " + picks + ", escape decisions " + escapes);
            Assert.IsTrue(a.Ended, "the round ended");
            Assert.AreEqual(a.StateHash(), b.StateHash(), "same seed, same round with bombs");
            Assert.AreEqual(picks, picks2);
        }

        [Test]
        public void V25_Bot_LeavesTheBlastOfABombARivalIsAboutToTake()
        {
            // Per-player skills: only the rival (player 1) can pick a bomb up (radius 3 u); the bot (player 0) cannot, so
            // it does not race for it. The bomb lies on neutral ground 1.5 u beyond the bot's border and 2.5 u from its
            // head (the bot owns a 6 u disc); the rival walks straight at it from 10.5 u away.
            Vec2d bomb = V(-0.5, 0);
            var config = new SimConfig { Seed = 5, RoundDuration = 60.0 };
            config.BombBonus = new BonusSpec(true, TraitDefaults.BonusSpawnInterval, 0.0);
            PlayerSkills s0 = PlayerSkills.FromGlobal(config).Clone();
            PlayerSkills s1 = PlayerSkills.FromGlobal(config).Clone();
            s0.BombRadius = 0.0;
            s1.BombRadius = 3.0;
            config.Skills = new[] { s0, s1 };
            AiController bot = Bot(AiArchetype.Guardian, 21);
            var setup = new SimSetup
            {
                PlayerCount = 2, HumanIndex = -1,
                StartPositions = new[] { V(-3, 0), V(10, 0) },
                StartHeadings = new[] { Math.PI / 2.0, Math.PI },
                Domain = g =>
                {
                    g.FillDisc(V(-8, 0), 6.0, 1);
                    g.FillDisc(V(10, 0), 3.5, 2);
                },
            };
            var sim = new Simulation(config, new IController[] { bot, new WalkTo(bomb) }, setup);
            sim.Step();
            sim.DebugPlaceBonus(BonusType.Bomb, bomb);
            Assert.IsFalse(sim.View.CanPickBonus(0, BonusType.Bomb));
            Assert.IsTrue(sim.View.CanPickBonus(1, BonusType.Bomb));
            double radius = sim.View.BombRadiusOf(1);
            double arrive = sim.Config.BonusPickupRadius + 0.3;
            int guard = 3 * sim.Config.TickRate;
            while (guard-- > 0 && !sim.Ended && Vec2d.Distance(sim.Players[1].Pos, bomb) > arrive) sim.Step();
            double dist = Vec2d.Distance(sim.Players[0].Pos, bomb);
            TestContext.WriteLine("rival at the bomb at t = " + sim.Time.ToString("F2") + " s; bot head " + dist.ToString("F2")
                                  + " u from the bomb (radius " + radius + "), escapes " + bot.BombEscapes);
            Assert.IsTrue(Vec2d.Distance(sim.Players[1].Pos, bomb) <= arrive, "the rival reached the bomb");
            Assert.Greater(bot.BombEscapes, 0, "the bot saw the danger");
            Assert.Greater(dist, radius, "the bot is out of the blast when the rival reaches the bomb");
        }
    }
}
