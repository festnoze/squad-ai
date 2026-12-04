// Bot difficulty model (docs/BOT_AI_V2.md section 16): one input in 0..1 drives every lever. These tests hold the contract
// of the model: every lever is monotonic over the whole range, the switches never go back off, the line-up never gets
// weaker; the per-player pawn speed factor of the simulation (null or 1 is the untouched simulation, the spark of a slowed
// pawn keeps its speed); the skill budget share of a bot grows with the difficulty and a higher difficulty owns a superset.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;

namespace PainterIO.Tests
{
    public class AiDifficultyTests
    {
        private static readonly AiArchetype[] Four =
            { AiArchetype.Conqueror, AiArchetype.Guardian, AiArchetype.Hunter, AiArchetype.Opportunist };

        // ------------------------------------------------------------------------------------------------------------
        // The model

        [Test]
        public void Difficulty_EveryLeverIsMonotonicOverTheWholeRange()
        {
            AiDifficultyProfile prev = AiDifficulty.At(0.0);
            int prevThreat = LineupThreat(0.0);
            for (int k = 1; k <= 200; k++)
            {
                double d = k / 200.0;
                AiDifficultyProfile p = AiDifficulty.At(d);
                string at = "at " + d + ": ";
                Assert.AreEqual(d, p.Difficulty, 1e-12);

                // Levers that go UP with the difficulty.
                Assert.GreaterOrEqual(p.SpeedFactor, prev.SpeedFactor, at + "speed");
                Assert.GreaterOrEqual(p.Skill, prev.Skill, at + "skill");
                Assert.GreaterOrEqual(p.DangerSenseRadius, prev.DangerSenseRadius, at + "danger radius");
                Assert.GreaterOrEqual(p.WaryRange, prev.WaryRange, at + "wary range");
                Assert.GreaterOrEqual(p.MemorySeconds, prev.MemorySeconds, at + "memory");
                Assert.GreaterOrEqual(p.FocusCount, prev.FocusCount, at + "focus count");
                Assert.GreaterOrEqual(p.SafetyMarginOffset, prev.SafetyMarginOffset, at + "safety margin");
                Assert.GreaterOrEqual(p.DepartureSafety, prev.DepartureSafety, at + "departure safety");
                Assert.GreaterOrEqual(p.DepthFactor, prev.DepthFactor, at + "depth");
                Assert.GreaterOrEqual(p.AggressionOffset, prev.AggressionOffset, at + "aggression");
                Assert.GreaterOrEqual(p.HumanFocusFactor, prev.HumanFocusFactor, at + "human focus");
                Assert.GreaterOrEqual(p.AttackRangeFactor, prev.AttackRangeFactor, at + "attack range");
                Assert.GreaterOrEqual(p.LeaderFocus, prev.LeaderFocus, at + "leader focus");
                Assert.GreaterOrEqual(p.Learning, prev.Learning, at + "learning");
                Assert.GreaterOrEqual(p.SkillShareMin, prev.SkillShareMin, at + "skill share min");
                Assert.GreaterOrEqual(p.SkillShareMax, prev.SkillShareMax, at + "skill share max");

                // Levers that go DOWN with the difficulty (handicaps).
                Assert.LessOrEqual(p.ReactionExtra, prev.ReactionExtra, at + "reaction");
                Assert.LessOrEqual(p.AimExtra, prev.AimExtra, at + "aim noise");
                Assert.LessOrEqual(p.StrikeAimError, prev.StrikeAimError, at + "strike aim");
                Assert.LessOrEqual(p.Sloppiness, prev.Sloppiness, at + "sloppiness");
                Assert.LessOrEqual(p.UnfocusedReaction, prev.UnfocusedReaction, at + "attention");
                Assert.LessOrEqual(p.CutReactionDelay, prev.CutReactionDelay, at + "cut reaction");
                Assert.LessOrEqual(p.HomeLeash, prev.HomeLeash, at + "leash");
                Assert.LessOrEqual(p.DwellExtra, prev.DwellExtra, at + "rest");
                Assert.LessOrEqual(p.HesitationBonus, prev.HesitationBonus, at + "hesitation");
                Assert.LessOrEqual(p.Shyness, prev.Shyness, at + "shyness");
                Assert.LessOrEqual(p.PersonalSpace, prev.PersonalSpace, at + "personal space");
                Assert.LessOrEqual(p.AttackDelay, prev.AttackDelay, at + "attack delay");

                // A behaviour that is on stays on.
                Assert.IsTrue(!prev.UseBonuses || p.UseBonuses, at + "bonuses");
                Assert.IsTrue(!prev.UseLasso || p.UseLasso, at + "lasso");
                Assert.IsTrue(!prev.UseChase || p.UseChase, at + "chase");
                Assert.IsTrue(!prev.UseIntercept || p.UseIntercept, at + "intercept");
                Assert.IsTrue(!prev.UseBlock || p.UseBlock, at + "block");
                Assert.IsTrue(!prev.UseStalk || p.UseStalk, at + "stalk");
                Assert.IsTrue(!prev.UseCounter || p.UseCounter, at + "counter");
                Assert.IsTrue(!prev.WatchWayHome || p.WatchWayHome, at + "way home");

                // Bounds that keep the bots beatable and fair.
                Assert.LessOrEqual(p.SpeedFactor, 1.0, at + "never faster than the human");
                Assert.Greater(p.SpeedFactor, 0.5, at + "never a crawl");
                Assert.LessOrEqual(p.SkillShareMax, 1.0, at + "never more skills than the human could own");
                Assert.LessOrEqual(p.SkillShareMin, p.SkillShareMax, at + "share bounds");
                Assert.Greater(p.StrikeAimError, 0.0, at + "no perfect aim");
                Assert.AreEqual(p.SpeedFactor, AiDifficulty.SpeedFactor(d), 0.0);
                Assert.AreEqual(p.SkillShareMin, AiDifficulty.SkillShareMin(d), 0.0);
                Assert.AreEqual(p.SkillShareMax, AiDifficulty.SkillShareMax(d), 0.0);

                int threat = LineupThreat(d);
                Assert.GreaterOrEqual(threat, prevThreat, at + "the line-up never gets weaker");
                prevThreat = threat;
                prev = p;
            }
        }

        private static int LineupThreat(double d)
        {
            AiArchetype[] lineup = AiDifficulty.Lineup(d);
            Assert.AreEqual(3, lineup.Length);
            int sum = 0;
            for (int k = 0; k < lineup.Length; k++) sum += AiDifficulty.ThreatRank(lineup[k]);
            return sum;
        }

        [Test]
        public void Difficulty_TheEndsOfTheScaleAreWhatTheDesignAsks()
        {
            AiDifficultyProfile easy = AiDifficulty.At(0.0), hard = AiDifficulty.At(1.0);
            Assert.AreEqual(0.80, easy.SpeedFactor, 1e-12, "slow at 0");
            Assert.AreEqual(1.0, hard.SpeedFactor, 0.0, "the human's top speed at 1");
            Assert.AreEqual(1.0, AiDifficulty.SpeedFactor(0.75), 0.0, "no handicap from 0.75 on");
            Assert.Greater(easy.ReactionExtra, 0.5);
            Assert.AreEqual(0.0, hard.ReactionExtra, 0.0);
            Assert.AreEqual(1.0, hard.SkillShareMax, 0.0);
            Assert.Less(easy.SkillShareMax, 0.5, "a bot of the first country owns less than half of what the human could");
            Assert.IsFalse(easy.UseBonuses || easy.UseLasso || easy.UseChase || easy.UseIntercept || easy.UseBlock || easy.UseStalk
                           || easy.UseCounter || easy.WatchWayHome, "nothing fancy at 0");
            Assert.IsTrue(hard.UseBonuses && hard.UseLasso && hard.UseChase && hard.UseIntercept && hard.UseBlock && hard.UseStalk
                          && hard.UseCounter && hard.WatchWayHome, "everything at 1");
            Assert.AreEqual(1, easy.FocusCount);
            Assert.AreEqual(2, hard.FocusCount);

            // Each switch goes on exactly at its threshold.
            Assert.IsFalse(AiDifficulty.At(AiDifficulty.BonusesFrom - 0.001).UseBonuses);
            Assert.IsTrue(AiDifficulty.At(AiDifficulty.BonusesFrom).UseBonuses);
            Assert.IsFalse(AiDifficulty.At(AiDifficulty.LassoFrom - 0.001).UseLasso);
            Assert.IsTrue(AiDifficulty.At(AiDifficulty.LassoFrom).UseLasso);
            Assert.IsFalse(AiDifficulty.At(AiDifficulty.ChaseFrom - 0.001).UseChase);
            Assert.IsTrue(AiDifficulty.At(AiDifficulty.ChaseFrom).UseChase);
            Assert.IsFalse(AiDifficulty.At(AiDifficulty.InterceptFrom - 0.001).UseIntercept);
            Assert.IsTrue(AiDifficulty.At(AiDifficulty.InterceptFrom).UseIntercept);
            Assert.IsFalse(AiDifficulty.At(AiDifficulty.BlockFrom - 0.001).UseBlock);
            Assert.IsTrue(AiDifficulty.At(AiDifficulty.BlockFrom).UseBlock);
            Assert.IsFalse(AiDifficulty.At(AiDifficulty.StalkFrom - 0.001).UseStalk);
            Assert.IsTrue(AiDifficulty.At(AiDifficulty.StalkFrom).UseStalk);
            Assert.IsFalse(AiDifficulty.At(AiDifficulty.CounterFrom - 0.001).UseCounter);
            Assert.IsTrue(AiDifficulty.At(AiDifficulty.CounterFrom).UseCounter);
            Assert.IsFalse(AiDifficulty.At(AiDifficulty.WatchWayHomeFrom - 0.001).WatchWayHome);
            Assert.IsTrue(AiDifficulty.At(AiDifficulty.WatchWayHomeFrom).WatchWayHome);

            // Out of range and NaN are clamped.
            Assert.AreEqual(easy.ReactionExtra, AiDifficulty.At(-3.0).ReactionExtra, 0.0);
            Assert.AreEqual(hard.SafetyMarginOffset, AiDifficulty.At(7.0).SafetyMarginOffset, 0.0);
            Assert.AreEqual(0.0, AiDifficulty.At(double.NaN).Difficulty, 0.0);

            // The line-up: timid archetypes at the bottom, two hunters at the top.
            CollectionAssert.AreEqual(new[] { AiArchetype.Guardian, AiArchetype.Conqueror, AiArchetype.Guardian }, AiDifficulty.Lineup(0.0));
            CollectionAssert.AreEqual(new[] { AiArchetype.Conqueror, AiArchetype.Guardian, AiArchetype.Opportunist }, AiDifficulty.Lineup(0.3));
            CollectionAssert.AreEqual(new[] { AiArchetype.Conqueror, AiArchetype.Guardian, AiArchetype.Hunter }, AiDifficulty.Lineup(0.5));
            CollectionAssert.AreEqual(new[] { AiArchetype.Conqueror, AiArchetype.Opportunist, AiArchetype.Hunter }, AiDifficulty.Lineup(0.75));
            CollectionAssert.AreEqual(new[] { AiArchetype.Hunter, AiArchetype.Conqueror, AiArchetype.Hunter }, AiDifficulty.Lineup(1.0));
        }

        [Test]
        public void Difficulty_APersonalityGetsHarderStepByStep()
        {
            foreach (AiArchetype a in Four)
            {
                AiTraits prev = null;
                for (int k = 0; k <= 40; k++)
                {
                    double d = k / 40.0;
                    AiTraits t = AiTraits.Generate(a, 77UL);
                    t.ApplyDifficulty(d);
                    string at = a + " at " + d + ": ";
                    Assert.AreEqual(d, t.Difficulty, 1e-12);
                    Assert.AreEqual(AiDifficulty.MinReactionFloor, t.MinReaction, 0.0, at + "no superhuman reaction");
                    Assert.Greater(t.AimNoise, 0.0, at + "no perfect steering");
                    Assert.Greater(t.StrikeAimError, 0.0, at + "no perfect aim");
                    if (prev != null)
                    {
                        Assert.GreaterOrEqual(t.Skill, prev.Skill, at + "Skill");
                        Assert.GreaterOrEqual(t.Aggression, prev.Aggression, at + "Aggression");
                        Assert.GreaterOrEqual(t.HumanFocus, prev.HumanFocus, at + "HumanFocus");
                        Assert.LessOrEqual(t.ReactionDelay, prev.ReactionDelay + 1e-12, at + "ReactionDelay");
                        Assert.LessOrEqual(t.AimNoise, prev.AimNoise + 1e-12, at + "AimNoise");
                        Assert.GreaterOrEqual(t.SafetyMargin, prev.SafetyMargin - 1e-12, at + "SafetyMargin");
                        Assert.GreaterOrEqual(t.AttackRange, prev.AttackRange - 1e-12, at + "AttackRange");
                        Assert.LessOrEqual(t.DwellExtra, prev.DwellExtra + 1e-12, at + "DwellExtra");
                        Assert.LessOrEqual(t.RiskWeight, prev.RiskWeight + 1e-12, at + "RiskWeight");
                    }
                    prev = t;
                }
            }

            // The bot keeps its character: a hunter stays sharper than a conqueror at the same difficulty.
            AiTraits hunter = AiTraits.Preset(AiArchetype.Hunter), conqueror = AiTraits.Preset(AiArchetype.Conqueror);
            hunter.ApplyDifficulty(0.5);
            conqueror.ApplyDifficulty(0.5);
            Assert.AreEqual(0.1, hunter.Skill - conqueror.Skill, 1e-12);
            Assert.Greater(hunter.Aggression, conqueror.Aggression);

            // A copy carries every lever (the controller reads its own copy at every decision).
            AiTraits source = AiTraits.Preset(AiArchetype.Opportunist);
            source.ApplyDifficulty(0.2);
            var copy = new AiTraits();
            copy.CopyKnobsFrom(source);
            foreach (System.Reflection.FieldInfo f in typeof(AiTraits).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public))
            {
                if (f.Name == nameof(AiTraits.Name)) continue;
                Assert.AreEqual(f.GetValue(source), f.GetValue(copy), "CopyKnobsFrom copies " + f.Name);
            }
        }

        [Test]
        public void Difficulty_APersonalityThatNeverMetItIsNeutral()
        {
            foreach (AiArchetype a in Four)
            {
                AiTraits t = AiTraits.Preset(a);
                Assert.AreEqual(0.0, t.Sloppiness + t.ReactionExtra + t.MinReaction + t.AimExtra + t.StrikeAimError + t.SafetyMarginOffset
                                     + t.CutReactionDelay + t.RestExtra + t.HesitationBonus + t.Shyness + t.PersonalSpace + t.AttackDelay, 0.0, a.ToString());
                Assert.AreEqual(1.0, t.DepartureSafetyFactor * t.ExcursionDepthFactor * t.AttackRangeFactor * t.LeaderFocus * t.Learning, 0.0);
                Assert.IsTrue(double.IsPositiveInfinity(t.DangerSenseRadius) && double.IsPositiveInfinity(t.HomeLeash));
                Assert.AreEqual(AiTraits.MemorySeconds, t.MemorySpan, 0.0);
                Assert.AreEqual(AiTraits.DefaultAttentionLag, t.AttentionLag, 0.0);
                Assert.AreEqual(3.0, t.WaryRange, 0.0);
                Assert.AreEqual(2, t.FocusCount);
                Assert.IsTrue(t.UseBonuses && t.UseLasso && t.UseChase && t.UseIntercept && t.UseBlock && t.UseStalk && t.UseCounter);
                Assert.IsFalse(t.WatchWayHome);
            }
            // The attract match never applies the difficulty, whatever value it is given.
            AiTraits attract = ((AiController)BotFactory.Create(BotBrain.V2, 1, 5UL, false, true, 0.0)).Traits;
            Assert.AreEqual(0.0, attract.ReactionExtra, 0.0);
            Assert.AreEqual(0.0, attract.Shyness, 0.0);
            Assert.AreEqual(AiArchetype.Conqueror, attract.Archetype, "attract line-up");
            // A real round does.
            AiTraits real = ((AiController)BotFactory.Create(BotBrain.V2, 1, 5UL, false, false, 0.0)).Traits;
            Assert.AreEqual(AiDifficulty.At(0.0).ReactionExtra, real.ReactionExtra, 0.0);
            Assert.AreEqual(AiArchetype.Guardian, real.Archetype, "the line-up of difficulty 0");
        }

        // ------------------------------------------------------------------------------------------------------------
        // The pawn speed factor of the simulation

        private static ulong BotRoundHash(double[] factors, ulong seed)
        {
            var controllers = new IController[4];
            for (int i = 0; i < 4; i++) controllers[i] = new AiController(AiTraits.Preset(Four[i]), AiBenchKit.BotSeed(seed, i));
            var config = new SimConfig { Seed = seed, RoundDuration = 40.0, PawnSpeedFactors = factors };
            var sim = new Simulation(config, controllers, new SimSetup { PlayerCount = 4, HumanIndex = -1 });
            while (!sim.Ended) sim.Step();
            return sim.StateHash();
        }

        [Test]
        public void SpeedFactor_NullAndOnesAreTheUntouchedSimulation()
        {
            for (ulong seed = 1; seed <= 3; seed++)
            {
                ulong plain = BotRoundHash(null, seed);
                Assert.AreEqual(plain, BotRoundHash(new[] { 1.0, 1.0, 1.0, 1.0 }, seed), "all ones, seed " + seed);
                Assert.AreEqual(plain, BotRoundHash(new[] { 1.0 }, seed), "a shorter array leaves the others at 1");
                Assert.AreNotEqual(plain, BotRoundHash(new[] { 1.0, 0.8, 0.8, 0.8 }, seed), "a handicap changes the round, seed " + seed);
            }
            Assert.IsNull(BotFactory.SpeedFactors(4, 0, 0.75), "no handicap from 0.75 on: the game passes null");
            Assert.IsNull(BotFactory.SpeedFactors(4, 0, 1.0));
            CollectionAssert.AreEqual(new[] { 1.0, 0.8, 0.8, 0.8 }, BotFactory.SpeedFactors(4, 0, 0.0), "the human is never slowed");
            double[] mid = BotFactory.SpeedFactors(4, 0, 0.5);
            Assert.AreEqual(AiDifficulty.SpeedFactor(0.5), mid[2], 0.0);
            Assert.Less(mid[2], 1.0);
        }

        [Test]
        public void SpeedFactor_SlowsThePawnAndNotItsSpark()
        {
            var b = new SimTestKit.SimBuilder(60, false);
            b.Config.PawnSpeedFactors = new[] { 0.5, 1.0 };
            b.AddRect(-30, -4, -20, 4, new Vec2d(-24, 0), 0.0, new ConstantHeadingController(0.0));
            b.AddRect(20, 10, 30, 18, new Vec2d(24, 14), Math.PI, new ConstantHeadingController(Math.PI));
            Simulation sim = b.Build();
            SimView v = sim.View;
            Assert.AreEqual(0.5, v.PawnSpeedFactorOf(0), 0.0);
            Assert.AreEqual(1.0, v.PawnSpeedFactorOf(1), 0.0);
            Assert.AreEqual(3.0, v.EffectiveSpeed(0), 1e-12, "half of PawnSpeed");
            Assert.AreEqual(6.0, v.EffectiveSpeed(1), 1e-12);
            Assert.AreEqual(0.5, v.MoveSpeedMultiplier(0), 1e-12);
            Assert.AreEqual(1.0, v.TotalSpeedMultiplier(0), 0.0, "the handicap is not a bonus multiplier");
            Assert.AreEqual(3.0, v.HomeSpeedOf(0), 1e-12);

            Vec2d a0 = sim.Players[0].Pos, a1 = sim.Players[1].Pos;
            for (int k = 0; k < 120; k++) sim.Step();   // 2 s: player 0 is out of its domain by now
            Assert.AreEqual(6.0, Vec2d.Distance(a0, sim.Players[0].Pos), 1e-9, "2 s at 3 u/s");
            Assert.AreEqual(12.0, Vec2d.Distance(a1, sim.Players[1].Pos), 1e-9, "2 s at 6 u/s");
            Assert.IsFalse(sim.Players[0].Home);

            // The spark of the slowed pawn runs at the normal spark speed: it closes at 10.8 - 3 instead of 10.8 - 6.
            Assert.AreEqual(sim.Config.SparkSpeed, v.SparkSpeedFor(0), 0.0);
            double length = sim.Players[0].Trail.Length;
            sim.DebugForceCut(0, 0.0, 1);
            Assert.AreEqual(sim.Config.SparkSpeed, sim.Players[0].Spark.Speed, 0.0, "the handicap does not slow the spark");
            Assert.AreEqual(length / (10.8 - 3.0), v.SparkCatchEta(0), 1e-9, "caught sooner than a normal pawn");
        }

        [Test]
        public void SpeedFactor_RejectsValuesThatAreNotPositive()
        {
            foreach (double bad in new[] { 0.0, -0.5, double.NaN, double.PositiveInfinity })
            {
                var config = new SimConfig { PawnSpeedFactors = new[] { 1.0, bad } };
                Assert.Throws<ArgumentException>(() => new Simulation(config, new IController[4]), "factor " + bad);
            }
            // The caller's array is cloned with the config.
            double[] mine = { 0.9, 0.9, 0.9, 0.9 };
            var sim = new Simulation(new SimConfig { PawnSpeedFactors = mine }, new IController[4]);
            mine[0] = 0.1;
            Assert.AreEqual(0.9, sim.Config.PawnSpeedFactorOf(0), 0.0);
            Assert.AreEqual(1.0, new SimConfig().PawnSpeedFactorOf(2), 0.0, "no array: 1");
            // A factor above 1 (never given by the game) counts in the HeadGrace check like any speed bonus.
            var tooFast = new SimConfig { PawnSpeedFactors = new[] { 20.0 } };
            Assert.Throws<ArgumentException>(() => new Simulation(tooFast, new IController[4]));
        }

        // ------------------------------------------------------------------------------------------------------------
        // The skill budget of a bot

        [Test]
        public void BotSkillDraw_TheBudgetShareGrowsWithTheDifficulty()
        {
            var shares = new HashSet<double>();
            for (ulong seed = 1; seed <= 40; seed++)
            {
                for (int index = 1; index <= 3; index++)
                {
                    double prev = -1.0;
                    for (int k = 0; k <= 20; k++)
                    {
                        double d = k / 20.0;
                        double share = BotSkillDraw.BudgetShare(seed, index, d);
                        Assert.GreaterOrEqual(share, AiDifficulty.SkillShareMin(d) - 1e-12);
                        Assert.LessOrEqual(share, AiDifficulty.SkillShareMax(d) + 1e-12);
                        Assert.LessOrEqual(share, 1.0, "never more than the human could own");
                        Assert.GreaterOrEqual(share, prev, "seed " + seed + " bot " + index + " at " + d);
                        prev = share;
                        Assert.LessOrEqual(BotSkillDraw.Budget(seed, index, 90, d), 90);
                    }
                    shares.Add(BotSkillDraw.BudgetShare(seed, index, 0.5));
                    Assert.AreEqual(BotSkillDraw.BudgetShare(seed, index, 0.5), BotSkillDraw.BudgetShare(seed, index, 0.5), 0.0, "deterministic");
                }
            }
            Assert.Greater(shares.Count, 100, "the bots of a round still differ");
            Assert.AreEqual(0, BotSkillDraw.Budget(3UL, 1, 0, 1.0));
            Assert.AreEqual(0, BotSkillDraw.Draw(3UL, 1, 0, 1.0).Count);
        }

        [Test]
        public void BotSkillDraw_AHigherDifficultyOwnsASupersetAndNeverASharedNode()
        {
            int[] creditSteps = { 6, 15, 45, 90, 135 };
            int totalAtZero = 0, totalAtOne = 0;
            for (ulong seed = 1; seed <= 30; seed++)
            {
                for (int index = 1; index <= 3; index++)
                {
                    List<string> order = BotSkillDraw.PurchaseOrder(seed, index);
                    foreach (int credits in creditSteps)
                    {
                        Dictionary<string, int> prev = null;
                        for (int k = 0; k <= 10; k++)
                        {
                            double d = k / 10.0;
                            Dictionary<string, int> owned = BotSkillDraw.Draw(seed, index, credits, d);
                            string at = "seed " + seed + " bot " + index + " credits " + credits + " at " + d;
                            Assert.LessOrEqual(SkillTree.CostOf(owned), BotSkillDraw.Budget(seed, index, credits, d), at + ": within the budget");
                            // Rule v2.13: the levels are the first purchases of the order, whatever the budget.
                            int purchases = 0;
                            foreach (int level in owned.Values) purchases += level;
                            var prefix = new Dictionary<string, int>();
                            for (int n = 0; n < purchases; n++)
                            {
                                prefix.TryGetValue(order[n], out int level);
                                prefix[order[n]] = level + 1;
                            }
                            CollectionAssert.AreEquivalent(prefix, owned, at + ": the purchase order does not depend on the budget");
                            foreach (KeyValuePair<string, int> kv in owned)
                            {
                                SkillNode node = SkillTree.Find(kv.Key);
                                Assert.IsNotNull(node, at);
                                Assert.IsFalse(SkillTree.IsShared(node.Skill), at + ": a bot never buys " + node.Id);
                                Assert.IsTrue(node.BotUsable, at);
                                Assert.LessOrEqual(kv.Value, node.MaxLevel, at + ": never past the safety stop of " + node.Id);
                                foreach (string required in node.Requires)
                                {
                                    SkillNode r = SkillTree.Find(required);
                                    Assert.IsTrue(SkillTree.IsShared(r.Skill) || SkillTree.LevelOf(r, owned) >= 1, at + ": prerequisite " + required);
                                }
                            }
                            if (prev != null)
                            {
                                foreach (KeyValuePair<string, int> kv in prev)
                                    Assert.GreaterOrEqual(SkillTree.LevelOf(kv.Key, owned), kv.Value, at + ": a step up never takes a level away");
                            }
                            prev = owned;
                            if (credits == 90 && k == 0) totalAtZero += SkillTree.CostOf(owned);
                            if (credits == 90 && k == 10) totalAtOne += SkillTree.CostOf(owned);
                        }
                    }
                    // The skills of a real round: the draw, plus the human's shared bonus values.
                    var human = new PlayerSkills { BoostDuration = 5.0, BoostSpawnInterval = 20.0 };
                    PlayerSkills s = BotSkillDraw.Skills(seed, index, 90, human, 0.6);
                    Assert.AreEqual(5.0, s.BoostDuration, 0.0);
                    Assert.AreEqual(20.0, s.BoostSpawnInterval, 0.0);
                    Assert.AreEqual(0.0, s.ShieldDuration, 0.0);
                    Assert.IsNull(s.Validate());
                }
            }
            TestContext.WriteLine("mean credits spent of 90: " + totalAtZero / 90.0 + " at difficulty 0, " + totalAtOne / 90.0 + " at 1");
            Assert.Greater(totalAtOne, 2 * totalAtZero, "the bots of the last country own much more than those of the first");
        }

        // ------------------------------------------------------------------------------------------------------------
        // The whole thing: weak bots are weaker in play

        /// <summary>
        /// A fixed reference (an Opportunist of Skill 0.5 that the difficulty never touches, flagged as the human) against
        /// the three bots of a real round, with the pawn speed factors of the same difficulty: over the same seeds, the
        /// reference ends with a clearly larger domain against difficulty 0 than against difficulty 1.
        /// </summary>
        [Test]
        public void Difficulty_TheReferencePlayerDoesBetterAgainstDifficultyZeroThanOne()
        {
            double shareEasy = 0.0, shareHard = 0.0;
            int aliveEasy = 0, aliveHard = 0;
            const int Seeds = 8;
            for (ulong seed = 1; seed <= Seeds; seed++)
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    double d = pass == 0 ? 0.0 : 1.0;
                    var controllers = new IController[4];
                    AiTraits reference = AiTraits.Generate(AiArchetype.Opportunist, seed * 13UL + 5UL);
                    reference.Skill = 0.5;
                    controllers[0] = new AiController(reference, seed * 13UL + 5UL);
                    for (int i = 1; i < 4; i++) controllers[i] = BotFactory.Create(BotBrain.V2, i, AiBenchKit.BotSeed(seed, i), false, false, d);
                    var config = new SimConfig
                    {
                        Seed = seed, RoundDuration = 150.0, BorderRide = BorderRideRule.On,
                        PawnSpeedFactors = BotFactory.SpeedFactors(4, 0, d),
                    };
                    var sim = new Simulation(config, controllers, new SimSetup { PlayerCount = 4, HumanIndex = 0 });
                    while (!sim.Ended) sim.Step();
                    double share = sim.Grid.CountOf(sim.Players[0].Id) / (double)sim.Grid.ArenaCellCount;
                    if (pass == 0)
                    {
                        shareEasy += share;
                        if (sim.Players[0].Alive) aliveEasy++;
                    }
                    else
                    {
                        shareHard += share;
                        if (sim.Players[0].Alive) aliveHard++;
                    }
                }
            }
            TestContext.WriteLine("reference share: " + shareEasy / Seeds + " against 0, " + shareHard / Seeds + " against 1; alive "
                                  + aliveEasy + " and " + aliveHard + " of " + Seeds);
            Assert.Greater(shareEasy, shareHard, "the reference owns a larger domain against the weakest bots");
            Assert.GreaterOrEqual(aliveEasy, aliveHard, "and survives at least as often");
        }
    }
}
