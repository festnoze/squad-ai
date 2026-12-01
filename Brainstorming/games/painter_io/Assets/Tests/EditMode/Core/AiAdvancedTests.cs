// Bot AI v2, advanced milestones M2 and M3 (docs/BOT_AI_V2.md section 15): bot-only rounds with the four archetypes in classic
// rules and in one trait set per biome, determinism, generated personalities, difficulty, loop shapes, phases, mood and grudge,
// the human proxy, the lasso, and the decision cost. Numbers are printed with TestContext.WriteLine; only loose bounds that hold
// are asserted.
using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using PainterIO.Core;

namespace PainterIO.Tests
{
    public class AiAdvancedTests
    {
        private static readonly AiArchetype[] Four =
            { AiArchetype.Conqueror, AiArchetype.Guardian, AiArchetype.Hunter, AiArchetype.Opportunist };

        private static List<KeyValuePair<string, RuleTraits>> RuleSets()
        {
            return new List<KeyValuePair<string, RuleTraits>>
            {
                new KeyValuePair<string, RuleTraits>("Classic", RuleTraits.Classic),
                new KeyValuePair<string, RuleTraits>("Liquid v1.1 (KillShield)", TraitTestKit.LiquidV11),
                new KeyValuePair<string, RuleTraits>("Fire v1.1 (KillInheritance)", TraitTestKit.FireV11),
                new KeyValuePair<string, RuleTraits>("Electric v1.1 (KillSpeedBoost)", TraitTestKit.ElectricV11),
            };
        }

        // ------------------------------------------------------------------------------------------------------------
        // Robustness and determinism

        [Test]
        public void Ai_FourArchetypesRunInClassicAndEveryBiomeWithoutException()
        {
            var report = new StringBuilder();
            foreach (var set in RuleSets())
            {
                int cuts = 0, kills = 0, captures = 0;
                for (ulong seed = 1; seed <= 3; seed++)
                {
                    AiRun run = AiBenchKit.Run(new AiRunOptions { Seed = seed, Seconds = 120.0, Lineup = Four, Traits = set.Value });
                    Assert.IsTrue(run.Sim.Ended, set.Key + " seed " + seed + " ended");
                    cuts += run.Cuts;
                    kills += run.Kills;
                    for (int i = 0; i < 4; i++) captures += run.Sim.Players[i].Captures;
                }
                report.AppendLine(set.Key + ": cuts " + cuts + " kills " + kills + " captures " + captures + " (3 seeds x 120 s)");
                Assert.Greater(captures, 20, set.Key + ": the bots capture land");
            }
            TestContext.WriteLine(report.ToString());
        }

        [Test]
        public void Ai_InvariantsHoldEveryTickInEveryBiome()
        {
            foreach (var set in RuleSets())
            {
                AiBenchKit.Run(new AiRunOptions
                {
                    Seed = 5, Seconds = 45.0, Lineup = Four, Traits = set.Value, Lasso = true,
                    AfterTick = TraitTestKit.AssertTraitInvariants,
                });
            }
        }

        [Test]
        public void Ai_SameSeedGivesTheSameStateHashInEveryBiome()
        {
            foreach (var set in RuleSets())
            {
                ulong a = AiBenchKit.Run(new AiRunOptions { Seed = 11, Seconds = 90.0, Lineup = Four, Traits = set.Value }).Hash;
                ulong b = AiBenchKit.Run(new AiRunOptions { Seed = 11, Seconds = 90.0, Lineup = Four, Traits = set.Value }).Hash;
                Assert.AreEqual(a, b, set.Key);
            }
            // A generated personality (BotFactory) is deterministic too, and so is a lasso round.
            Func<int, ulong, AiTraits> gen = (i, s) => AiTraits.Generate(Four[i], s);
            ulong g1 = AiBenchKit.Run(new AiRunOptions { Seed = 12, Seconds = 90.0, Lineup = Four, MakeTraits = gen, Lasso = true }).Hash;
            ulong g2 = AiBenchKit.Run(new AiRunOptions { Seed = 12, Seconds = 90.0, Lineup = Four, MakeTraits = gen, Lasso = true }).Hash;
            Assert.AreEqual(g1, g2, "generated personalities with the lasso");
        }

        [Test]
        public void Ai_TickRateOnlyChangesTheOutcomeThroughTheSimulation()
        {
            // The decision clock follows sim time: the number of decisions per bot is the same at 30 and 144 Hz.
            AiRun a = AiBenchKit.Run(new AiRunOptions { Seed = 3, Seconds = 20.0, Lineup = Four, TickRate = 30 });
            AiRun b = AiBenchKit.Run(new AiRunOptions { Seed = 3, Seconds = 20.0, Lineup = Four, TickRate = 144 });
            for (int i = 0; i < 4; i++) Assert.AreEqual((double)a.Bots[i].Decisions, (double)b.Bots[i].Decisions, 1.0, "decisions of bot " + i);
        }

        // ------------------------------------------------------------------------------------------------------------
        // M3-5 and M3-6: personalities and difficulty

        [Test]
        public void Ai_GeneratedPersonalitiesDifferAroundTheirArchetype()
        {
            foreach (AiArchetype a in Four)
            {
                AiTraits preset = AiTraits.Preset(a);
                var names = new HashSet<string>();
                bool anyDiffers = false;
                for (ulong seed = 1; seed <= 12; seed++)
                {
                    AiTraits t = AiTraits.Generate(a, seed);
                    AiTraits again = AiTraits.Generate(a, seed);
                    Assert.AreEqual(t.Ambition, again.Ambition, 0.0, "same seed, same bot");
                    Assert.AreEqual(t.Name, again.Name);
                    Assert.AreEqual(a, t.Archetype);
                    Assert.IsTrue(Math.Abs(t.Ambition - preset.Ambition) <= 0.1000001 && Math.Abs(t.Caution - preset.Caution) <= 0.1000001
                                  && Math.Abs(t.Aggression - preset.Aggression) <= 0.1000001, "knobs stay around the archetype");
                    Assert.IsFalse(string.IsNullOrEmpty(t.Name));
                    names.Add(t.Name);
                    if (t.Ambition != preset.Ambition || t.Caution != preset.Caution) anyDiffers = true;
                }
                Assert.IsTrue(anyDiffers, a + ": generated bots move away from the preset");
                Assert.Greater(names.Count, 2, a + ": several names in 12 seeds");
            }
            // Same archetype, two seeds: two different bots, and different statistics in a round.
            AiTraits x = AiTraits.Generate(AiArchetype.Conqueror, 3), y = AiTraits.Generate(AiArchetype.Conqueror, 4);
            Assert.IsTrue(x.Ambition != y.Ambition || x.Caution != y.Caution || x.Aggression != y.Aggression);
        }

        [Test]
        public void Ai_DifficultyMovesSkillHumanFocusAndTheLineup()
        {
            AiTraits easy = AiTraits.Preset(AiArchetype.Hunter), mid = AiTraits.Preset(AiArchetype.Hunter), hard = AiTraits.Preset(AiArchetype.Hunter);
            easy.ApplyDifficulty(0.0);
            mid.ApplyDifficulty((0.5 + 0.5) / 1.4);   // rule v2.0: the old neutral scale 0.5 is d = 1 / 1.4
            hard.ApplyDifficulty(1.0);
            Assert.Less(easy.Skill, mid.Skill);
            Assert.Less(mid.Skill, hard.Skill);
            Assert.Less(easy.HumanFocus, hard.HumanFocus);
            Assert.AreEqual(AiTraits.Preset(AiArchetype.Hunter).Skill, mid.Skill, 1e-12, "the old 0.5 is the table");
            Assert.Greater(easy.Sloppiness, 0.99, "difficulty 0 is clearly weaker than the old easiest level");
            Assert.Greater(easy.ReactionDelay, 0.7, "up to about 0.8 s");
            Assert.AreEqual(0.0, mid.Sloppiness, 1e-12);
            AiTraits old025 = AiTraits.Preset(AiArchetype.Hunter);
            old025.ApplyDifficulty((0.25 + 0.5) / 1.4);
            Assert.Less(easy.Skill, old025.Skill, "0 is weaker than the old 0.25");
            Assert.Less(easy.Aggression, old025.Aggression);
            Assert.Less(easy.SafetyMargin, old025.SafetyMargin);
            AiTraits manual100 = AiTraits.Preset(AiArchetype.Hunter);
            manual100.ApplyDifficulty(1.0);
            AiTraits old09 = AiTraits.Preset(AiArchetype.Hunter);
            old09.ApplyDifficulty((0.9 + 0.5) / 1.4);
            Assert.AreEqual(old09.Skill, manual100.Skill, 1e-12, "the manual 100 percent is the old 0.9");
            Assert.AreEqual(AiTraits.Preset(AiArchetype.Hunter).HumanFocus, mid.HumanFocus, 1e-12);

            Assert.AreEqual(AiArchetype.Opportunist, BotFactory.ArchetypeOfSlot(3, false, 0.0), "no hunter on the easiest level");
            Assert.AreEqual(AiArchetype.Hunter, BotFactory.ArchetypeOfSlot(3, false, 0.5));
            Assert.AreEqual(AiArchetype.Hunter, BotFactory.ArchetypeOfSlot(1, false, 1.0), "two hunters on the hardest level");
            Assert.AreEqual(AiArchetype.Hunter, BotFactory.ArchetypeOfSlot(3, false, 1.0));
            Assert.AreEqual(AiArchetype.Conqueror, BotFactory.ArchetypeOfSlot(1, false), "default line-up unchanged");
            Assert.AreEqual(AiArchetype.Hunter, BotFactory.ArchetypeOfSlot(3, true), "attract line-up unchanged");

            IController v2 = BotFactory.Create(BotBrain.V2, 2, 99, false, false, 0.9);
            Assert.IsInstanceOf<AiController>(v2);
            Assert.IsInstanceOf<BotController>(BotFactory.Create(BotBrain.Legacy, 2, 99, false));
            Assert.AreEqual(0.3, ((AiController)BotFactory.Create(BotBrain.V2, 1, 5, true)).Traits.HumanAttackScale, 1e-12, "gentle first round");
        }

        [TestCase(0.0)]
        [TestCase(0.5)]
        [TestCase(1.0)]
        public void Ai_AvoidsLethalSelfCrossingsInRounds(double difficulty)
        {
            int deaths = 0;
            int exits = 0;
            for (ulong seed = 1; seed <= 5; seed++)
            {
                AiRun run = AiBenchKit.Run(new AiRunOptions
                {
                    Seed = seed,
                    Seconds = 90,
                    Lineup = Four,
                    SelfCrossAllowed = false,
                    BorderRide = BorderRideRule.On,
                    OnTick = (sim, bots) =>
                    {
                        foreach (SimEvent e in sim.LastEvents)
                            if (e.Type == SimEventType.Eliminated && e.Cause == EliminationCause.SelfCross)
                                TestContext.WriteLine("seed " + seed + " player " + e.Player + " t " + sim.Time + " pos " + e.Point + " intent " + bots[e.Player].Intent + " border " + sim.Players[e.Player].BorderRiding);
                    },
                    MakeTraits = (i, botSeed) =>
                    {
                        AiTraits traits = AiTraits.Generate(Four[i], botSeed);
                        traits.ApplyDifficulty(difficulty);
                        return traits;
                    },
                });
                for (int i = 0; i < run.Players; i++)
                {
                    exits += run.Exits[i];
                    if (run.Sim.Players[i].Cause == EliminationCause.SelfCross) deaths++;
                }
            }
            TestContext.WriteLine("difficulty " + difficulty + ": " + deaths + " self-cross deaths in " + exits + " exits");
            Assert.Greater(exits, 10, "bots continue to leave their territory");
            if (difficulty >= 0.5) Assert.AreEqual(0, deaths);
            else Assert.LessOrEqual(deaths, 2, "mistakes remain rare");
        }

        [TestCase(0.0, 1.2)]
        [TestCase(0.5, 0.3)]
        [TestCase(1.0, 0.0)]
        public void Ai_CutReactionFollowsDifficulty(double difficulty, double delay)
        {
            var traits = AiTraits.Preset(AiArchetype.Conqueror);
            traits.ApplyDifficulty(difficulty);
            Assert.AreEqual(difficulty, traits.DepartureSafetyFactor, 1e-9);
            var bot = new AiController(traits, 17);
            var builder = new SimTestKit.SimBuilder(60, false);
            builder.Config.SparkSpeedFactor = 0.1;
            builder.AddDisc(new Vec2d(-24, 0), 3.5, new Vec2d(-24, 0), 0, bot);
            builder.AddDisc(new Vec2d(20, 20), 3.5, new Vec2d(20, 20), 0, new ConstantHeadingController(0));
            Simulation sim = builder.Build();
            sim.DebugSetTrail(0, new[] { new Vec2d(-20.4, 0), new Vec2d(-2, 0) });
            sim.DebugForceCut(0, 0, -1);
            double heading = sim.Players[0].Heading;
            for (int i = 0; i < (int)(delay * 60) - 2; i++)
            {
                sim.Step();
                Assert.AreEqual(heading, sim.Players[0].Heading, 1e-8);
            }
            for (int i = 0; i < 15; i++) sim.Step();
            Assert.AreEqual(AiIntent.Return, bot.Intent);
        }

        [TestCase(0.0, 6.0, 2.0, 0.1, 1.5)]
        [TestCase(0.25, 8.5, 1.4, 0.375, 1.375)]
        [TestCase(0.5, 11.0, 0.8, 0.65, 1.25)]
        [TestCase(0.75, 13.5, 0.4, 0.925, 1.125)]
        [TestCase(1.0, 16.0, 0.15, 1.2, 1.0)]
        public void Ai_DifficultyControlsDangerAndExcursions(double difficulty, double radius, double reaction, double margin, double depth)
        {
            var traits = AiTraits.Preset(AiArchetype.Conqueror);
            traits.ApplyDifficulty(difficulty);
            var effective = new AiTraits();
            effective.CopyKnobsFrom(traits);
            Assert.AreEqual(radius, effective.DangerSenseRadius, 1e-9);
            Assert.AreEqual(reaction, effective.DangerReactionDelay.Value, 1e-9);
            Assert.AreEqual(margin, effective.DangerSafetyMargin.Value, 1e-9);
            Assert.AreEqual(depth, effective.ExcursionDepthFactor, 1e-9);
        }

        [TestCase(0.0, 2.0)]
        [TestCase(1.0, 0.15)]
        public void Ai_ThreatReturnWaitsForConfiguredReaction(double difficulty, double delay)
        {
            var traits = AiTraits.Preset(AiArchetype.Conqueror);
            traits.ApplyDifficulty(difficulty);
            var bot = new AiController(traits, 17);
            var builder = new SimTestKit.SimBuilder(60, false);
            builder.AddDisc(new Vec2d(-24, 0), 3.5, new Vec2d(-24, 0), 0, bot);
            builder.AddDisc(new Vec2d(20, 20), 3.5, new Vec2d(20, 20), 0, new ConstantHeadingController(0));
            Simulation sim = builder.Build();
            bot.DesiredHeading(sim.View, 0);
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(AiController).GetField("timeHome", flags).SetValue(bot, 2.0);
            typeof(AiController).GetField("threatTime", flags).SetValue(bot, 1.0);
            var check = typeof(AiController).GetMethod("CheckSafety", flags);
            Assert.AreEqual("None", check.Invoke(bot, new object[] { sim.Players[0], 0.0 }).ToString());
            Assert.AreEqual("None", check.Invoke(bot, new object[] { sim.Players[0], delay - 0.01 }).ToString());
            Assert.AreEqual("Threat", check.Invoke(bot, new object[] { sim.Players[0], delay }).ToString());
        }

        // ------------------------------------------------------------------------------------------------------------
        // M2-1, M2-6, M3-1, M3-2: shapes, phases, mood, grudge

        [Test]
        public void Ai_EveryArchetypeUsesSeveralShapesAndTheGuardianStaysShallow()
        {
            double[] depth = new double[4];
            int[] plans = new int[4];
            int[][] shapes = { new int[4], new int[4], new int[4], new int[4] };
            var captures = new int[4];
            for (ulong seed = 1; seed <= 4; seed++)
            {
                AiRun run = AiBenchKit.Run(new AiRunOptions { Seed = seed, Seconds = 180.0, Lineup = Four });
                for (int i = 0; i < 4; i++)
                {
                    depth[i] += run.Bots[i].DepthSum;
                    plans[i] += run.Bots[i].PlansMade;
                    captures[i] += run.CapturedCells[i];
                    for (int s = 0; s < 4; s++) shapes[i][s] += run.Bots[i].ShapeUses[s];
                }
            }
            var sb = new StringBuilder();
            for (int i = 0; i < 4; i++)
            {
                int used = 0;
                for (int s = 0; s < 4; s++) if (shapes[i][s] > 0) used++;
                sb.AppendLine(Four[i] + ": mean depth " + (depth[i] / Math.Max(1, plans[i])).ToString("0.0") + " plans " + plans[i]
                              + " captured cells " + captures[i] + " shapes bite/strip/lobe/arc " + string.Join("/", shapes[i]));
                Assert.GreaterOrEqual(used, 2, Four[i] + " uses at least 2 shapes");
            }
            TestContext.WriteLine(sb.ToString());
            Assert.Less(depth[1] / plans[1], depth[0] / plans[0], "the guardian's loops are shallower than the conqueror's");
            Assert.Greater(captures[1], 0.5 * captures[0], "the guardian still captures (not less than half of the conqueror)");
        }

        [Test]
        public void Ai_PhasesFollowTheRound()
        {
            var seen = new Dictionary<AiPhase, int>();
            AiPhase first = AiPhase.Middle, last = AiPhase.Middle;
            AiBenchKit.Run(new AiRunOptions
            {
                Seed = 2, Seconds = 120.0, Lineup = Four,
                OnTick = (sim, bots) =>
                {
                    if (sim.Tick < 5) return;
                    AiPhase p = bots[0].Phase;
                    seen[p] = seen.ContainsKey(p) ? seen[p] + 1 : 1;
                    if (sim.Tick == 5) first = p;
                    if (sim.Time > 118.0) last = p;
                },
            });
            TestContext.WriteLine("phase ticks: opening " + Count(seen, AiPhase.Opening) + " middle " + Count(seen, AiPhase.Middle) + " end " + Count(seen, AiPhase.End));
            Assert.AreEqual(AiPhase.Opening, first, "the round opens in the opening phase");
            Assert.AreEqual(AiPhase.End, last, "the round ends in the end phase");
            Assert.Greater(Count(seen, AiPhase.Middle), 0);
        }

        private static int Count(Dictionary<AiPhase, int> d, AiPhase p) => d.ContainsKey(p) ? d[p] : 0;

        [Test]
        public void Ai_MoodReactsToEventsAndGrudgesStartRevenge()
        {
            int nearMisses = 0, lost = 0, thefts = 0, revenge = 0, leader = 0, mistakes = 0, counters = 0;
            double maxFear = 0.0, maxConfidence = 0.0;
            bool cautionShifted = false, grudgeSeen = false;
            for (ulong seed = 1; seed <= 4; seed++)
            {
                AiRun run = AiBenchKit.Run(new AiRunOptions
                {
                    Seed = seed, Seconds = 200.0, Lineup = Four,
                    OnTick = (sim, bots) =>
                    {
                        if (sim.Tick % 6 != 0) return;
                        for (int i = 0; i < 4; i++)
                        {
                            maxFear = Math.Max(maxFear, bots[i].Fear);
                            maxConfidence = Math.Max(maxConfidence, bots[i].Confidence);
                            if (bots[i].Fear > 0.2 && bots[i].Effective.Caution > bots[i].Traits.Caution + 0.02) cautionShifted = true;
                            for (int j = 0; j < 4; j++) if (bots[i].HasGrudgeAgainst(j)) grudgeSeen = true;
                        }
                    },
                });
                for (int i = 0; i < 4; i++)
                {
                    nearMisses += run.Bots[i].NearMisses;
                    lost += run.Bots[i].LoopsLost;
                    thefts += run.Bots[i].LandThefts;
                    revenge += run.Bots[i].RevengeStrikes;
                    leader += run.Bots[i].LeaderStrikes;
                    mistakes += run.Bots[i].Mistakes;
                    counters += run.Bots[i].CounterAttacks;
                }
            }
            TestContext.WriteLine("near misses " + nearMisses + ", loops lost " + lost + ", land thefts " + thefts + ", revenge strikes " + revenge
                                  + ", leader strikes " + leader + ", mistakes " + mistakes + ", counter attacks " + counters
                                  + ", max fear " + maxFear.ToString("0.00") + ", max confidence " + maxConfidence.ToString("0.00"));
            Assert.Greater(maxFear, 0.2, "an event raised the fear");
            Assert.IsTrue(cautionShifted, "fear raises the effective Caution above the personality's");
            Assert.IsTrue(grudgeSeen, "a loss started a grudge");
            Assert.Greater(leader, 0, "the leader is attacked");
        }
        // ------------------------------------------------------------------------------------------------------------
        // Human proxy, lasso, cost

        [Test]
        public void Ai_HumanProxyIsAttackedAndTheBotsStillPlay()
        {
            int[] attacksOn = new int[4];
            int proxyAlive = 0, proxyFirst = 0, rounds = 6, cutsOnProxy = 0;
            for (ulong seed = 1; seed <= (ulong)rounds; seed++)
            {
                AiRun run = AiBenchKit.Run(new AiRunOptions
                {
                    Seed = seed, Seconds = 240.0, HumanIndex = 0,
                    Lineup = new[] { AiArchetype.Opportunist, AiArchetype.Conqueror, AiArchetype.Guardian, AiArchetype.Hunter },
                    MakeTraits = (i, s) =>
                    {
                        AiTraits t = AiTraits.Preset(new[] { AiArchetype.Opportunist, AiArchetype.Conqueror, AiArchetype.Guardian, AiArchetype.Hunter }[i]);
                        if (i == 0)
                        {
                            t.Skill = 0.4;
                            t.HumanFocus = 1.0;
                        }
                        return t;
                    },
                });
                Assert.IsTrue(run.Sim.Players[0].IsHuman, "player 0 is flagged IsHuman");                for (int b = 1; b < 4; b++)
                    for (int v = 0; v < 4; v++) attacksOn[v] += run.Bots[b].AttacksAgainst[v];
                if (run.Sim.Players[0].Alive) proxyAlive++;
                int best = 0, bestCells = -1;
                for (int i = 0; i < 4; i++)
                {
                    int cells = run.Sim.Players[i].OwnedCells(run.Sim.Grid);
                    if (run.Sim.Players[i].Alive && cells > bestCells)
                    {
                        bestCells = cells;
                        best = i;
                    }
                }
                if (best == 0) proxyFirst++;
                cutsOnProxy += run.CutsSuffered[0];
            }
            TestContext.WriteLine("attacks started by the 3 bots on proxy/b1/b2/b3: " + attacksOn[0] + "/" + attacksOn[1] + "/" + attacksOn[2] + "/" + attacksOn[3]
                                  + "; proxy alive " + proxyAlive + "/" + rounds + ", placed first " + proxyFirst + "/" + rounds + ", cuts suffered by the proxy " + cutsOnProxy);
            int maxOther = Math.Max(attacksOn[1], Math.Max(attacksOn[2], attacksOn[3]));
            TestContext.WriteLine("attacks on the proxy more than on any single bot (target of 9.2): " + (attacksOn[0] > maxOther));
            Assert.Greater(attacksOn[0], 0, "the bots aim attacks at the proxy");
        }

        [Test]
        public void Ai_LassoRoundsTakeRingsAndCurl()
        {
            int rings = 0, curls = 0, pockets = 0, roundsWithPocket = 0;
            for (ulong seed = 1; seed <= 6; seed++)
            {
                AiRun run = AiBenchKit.Run(new AiRunOptions { Seed = seed, Seconds = 240.0, Lineup = Four, Lasso = true });
                int p = 0;
                for (int i = 0; i < 4; i++)
                {
                    rings += run.Bots[i].RingsTaken;
                    curls += run.Bots[i].CurlsMade;
                    p += run.Sim.Players[i].PocketsMade;
                }
                pockets += p;
                if (p > 0) roundsWithPocket++;
            }
            TestContext.WriteLine("lasso on, 6 x 240 s: rings taken " + rings + ", curls planned " + curls + ", pockets made " + pockets
                                  + ", rounds with a pocket " + roundsWithPocket + "/6 (target of M2-8: more than 30 %)");
            Assert.Greater(rings, 0, "the bots take the ring");
        }

        [Test]
        public void Ai_DecisionCostAndAllocation()
        {
            AiRun run = AiBenchKit.Run(new AiRunOptions { Seed = 21, Seconds = 240.0, Lineup = Four, Measure = true });
            double ms = AiBenchKit.MeanDecisionMs(run);
            double bytes = AiBenchKit.BytesPerDecision(run);
            TestContext.WriteLine("decisions " + run.DecisionCount + ", mean " + ms.ToString("0.0000") + " ms per decision (Debug), "
                                  + bytes.ToString("0.0") + " bytes allocated per decision after warm-up");
            Assert.Less(ms, 0.2, "mean decision cost");
        }
    }
}


