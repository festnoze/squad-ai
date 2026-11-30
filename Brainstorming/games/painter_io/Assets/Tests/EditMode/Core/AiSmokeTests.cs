// Bot AI v2 (docs/BOT_AI_V2.md, simplified build): smoke tests. Bot-only rounds with the four archetypes must run without
// exception, grow the territory, be deterministic from the seed, and the presets must follow the personality table.
using System;
using System.Text;
using NUnit.Framework;
using PainterIO.Core;

namespace PainterIO.Tests
{
    public class AiSmokeTests
    {
        private static readonly AiArchetype[] Lineup =
            { AiArchetype.Opportunist, AiArchetype.Conqueror, AiArchetype.Guardian, AiArchetype.Hunter };

        private static Simulation Play(ulong seed, double seconds, out AiController[] bots)
        {
            var config = new SimConfig { Seed = seed, RoundDuration = seconds };
            var controllers = new IController[Lineup.Length];
            bots = new AiController[Lineup.Length];
            for (int i = 0; i < Lineup.Length; i++)
            {
                ulong botSeed = unchecked(seed * 7919UL + (ulong)i * 104729UL + 17UL);
                bots[i] = new AiController(AiTraits.Preset(Lineup[i]), botSeed);
                controllers[i] = bots[i];
            }
            var sim = new Simulation(config, controllers, new SimSetup { PlayerCount = Lineup.Length, HumanIndex = -1 });
            long guard = (long)(seconds * config.TickRate) + 10;
            while (!sim.Ended && guard-- > 0) sim.Step();
            return sim;
        }

        [Test]
        public void Ai_BotOnlyRoundsRunWithoutExceptionAndGrow()
        {
            var report = new StringBuilder();
            int cuts = 0, kills = 0;
            for (ulong seed = 1; seed <= 3; seed++)
            {
                Simulation sim = Play(seed, 240.0, out AiController[] bots);
                for (int i = 0; i < Lineup.Length; i++)
                {
                    cuts += sim.Players[i].CutsMade;
                    kills += sim.Players[i].Kills;
                }
                Assert.IsTrue(sim.Ended, "round ended, seed " + seed);
                int start = (int)Math.Round(Math.PI * 3.5 * 3.5 / (0.125 * 0.125));
                int totalCaptures = 0;
                report.Append("seed ").Append(seed).Append(": ");
                for (int i = 0; i < Lineup.Length; i++)
                {
                    PlayerState p = sim.Players[i];
                    totalCaptures += p.Captures;
                    report.Append(Lineup[i]).Append(" cells=").Append(p.OwnedCells(sim.Grid)).Append(" cap=").Append(p.Captures)
                          .Append(" cuts=").Append(p.CutsMade).Append(" kills=").Append(p.Kills).Append(" alive=").Append(p.Alive)
                          .Append(" decisions=").Append(bots[i].Decisions).Append("; ");
                }
                report.AppendLine();
                Assert.Greater(totalCaptures, 3, "the bots capture land, seed " + seed);
                int owned = 0;
                for (int i = 0; i < Lineup.Length; i++) owned += sim.Players[i].OwnedCells(sim.Grid);
                Assert.Greater(owned, Lineup.Length * start, "total territory grew, seed " + seed);
            }
            TestContext.WriteLine(report.ToString());
            TestContext.WriteLine("total cuts " + cuts + ", kills " + kills);
            Assert.Greater(cuts, 0, "the bots cut each other in long rounds");
        }

        [Test]
        public void Ai_DeterministicFromTheSeed()
        {
            ulong a = Play(7, 30.0, out _).StateHash();
            ulong b = Play(7, 30.0, out _).StateHash();
            Assert.AreEqual(a, b);
        }

        [Test]
        public void Ai_PresetsFollowThePersonalityTable()
        {
            AiTraits conq = AiTraits.Preset(AiArchetype.Conqueror);
            AiTraits guard = AiTraits.Preset(AiArchetype.Guardian);
            AiTraits hunt = AiTraits.Preset(AiArchetype.Hunter);
            Assert.Greater(conq.MaxTrailLength, guard.MaxTrailLength);
            Assert.Greater(guard.SafetyMargin, conq.SafetyMargin);
            Assert.Greater(guard.CompactWeight, conq.CompactWeight);
            Assert.Greater(hunt.AttackRange, conq.AttackRange);
            Assert.Greater(hunt.HumanFocus, guard.HumanFocus);
            Assert.AreNotSame(AiTraits.Preset(AiArchetype.Hunter), hunt, "Preset returns a new instance each time");
            Assert.AreEqual(16.0, hunt.SenseRadius, 1e-12);
        }
    }
}
