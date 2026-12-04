// The skill tree table (rule v2.13, evolving skills: docs/skills/EVOLVING_SKILLS.md; docs/skills/SKILLS_CONTRACT.md
// section 2; Assets/Scripts/Core/Skills/SkillTree.cs): 19 nodes, 15 evolving (a level per purchase, every level at the
// cost of the first, a law per value; a safety stop only where the simulation imposes one since 2026-12-04, else
// SkillTree.NoStop) and 4 unique. Covers the laws at levels 0 to 4, at the kept stops and far above the removed ones (the
// 92 levels a campaign can pay at most, and NoStop), the cost of n levels, the prerequisites by level, Resolve on levels,
// the conversion of the old save format (every old id) and the bot draw (one purchase at a time, bounded by the budget,
// never past a stop, never a shared node, within the budget, deterministic).
// Pure NUnit + PainterIO.Core (no UnityEngine), NUnit 3.5 features only.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;

namespace PainterIO.Tests
{
    public class SkillTreeTests
    {
        private const double Eps = 1e-9;

        /// <summary>One row of EVOLVING_SKILLS section 3 as the tests expect it.</summary>
        private sealed class Row
        {
            public string Id, Skill;
            public SkillBranch Branch;
            public int Cost, Stop;    // Stop: SkillTree.NoStop for a node without a safety stop
            public string[] Requires;
            public SkillValueKind Kind;
            public double[] Values;   // shown value at levels 0, 1, 2, 3, 4
            public double AtStop;     // NaN for a node without a safety stop
        }

        /// <summary>The largest number of credits a campaign gives (138 for the 46 first wins, 46 bonus credits).</summary>
        private const int CampaignCredits = 184;

        /// <summary>The most levels a campaign can pay: every credit in the cheapest node (2 credits).</summary>
        private const int CampaignLevels = CampaignCredits / 2;

        private const double NoValue = double.NaN;

        private static Row R(string id, SkillBranch branch, string skill, int cost, int stop, string[] requires, SkillValueKind kind,
                             double[] values, double atStop)
        {
            return new Row { Id = id, Branch = branch, Skill = skill, Cost = cost, Stop = stop, Requires = requires, Kind = kind, Values = values, AtStop = atStop };
        }

        private static readonly string[] None = new string[0];

        // Designer decision 2026-12-04: a safety stop only where the simulation imposes one. Kept: the speed guard
        // (conduction, awayspeed, killspeed), the border ride's cap (borderride), the 64 rings of PlayerSkills.Validate and
        // the cost of the rings (propagation-rings), the cost of a band (bridge). Every other evolving node: NoStop.
        private const int NoStop = SkillTree.NoStop;

        /// <summary>The technical stops of 2026-12-04 (SkillTree.PropagationRingsStop, SkillTree.BridgeStop: the cost of a growth, of a band).</summary>
        private const int RingsStop = 20, BridgeStop = 20;

        private static readonly Row[] Evolving =
        {
            R("conduction", SkillBranch.Mobility, SkillIds.Conduction, 3, 10, None, SkillValueKind.Factor, new[] { 1.0, 1.2, 1.4, 1.6, 1.8 }, 3.0),
            R("awayspeed", SkillBranch.Mobility, SkillIds.AwaySpeed, 3, 10, None, SkillValueKind.Factor, new[] { 1.0, 1.2, 1.4, 1.6, 1.8 }, 3.0),
            R("propagation", SkillBranch.Expansion, SkillIds.Propagation, 5, NoStop, None, SkillValueKind.Interval,
              new[] { 0.0, 10.0, 10.0 / 1.4, 10.0 / 1.8, 10.0 / 2.2 }, NoValue),
            R("propagation-rings", SkillBranch.Expansion, SkillIds.Propagation, 9, RingsStop, new[] { "propagation" }, SkillValueKind.Count,
              new[] { 1.0, 2.0, 3.0, 4.0, 5.0 }, 1.0 + RingsStop),
            R("spark", SkillBranch.Expansion, SkillIds.Spark, 2, NoStop, None, SkillValueKind.Factor, new[] { 0.0, 4.0, 2.5, 2.0, 1.75 }, NoValue),
            R("arc", SkillBranch.Clash, SkillIds.ArcReach, 3, NoStop, None, SkillValueKind.Factor, new[] { 1.0, 1.25, 1.5, 1.75, 2.0 }, NoValue),
            R("killspeed", SkillBranch.Clash, SkillIds.KillSpeedBoost, 4, 5, new[] { "inheritance-1" }, SkillValueKind.Percent,
              new[] { 0.0, 0.3, 0.6, 0.9, 1.2 }, 1.5),
            R("borderride", SkillBranch.Clash, SkillIds.BorderRide, 3, 8, None, SkillValueKind.Factor, new[] { 1.0, 1.5, 2.0, 2.5, 3.0 }, 5.0),
            R("bonus", SkillBranch.Bonus, SkillIds.FieldBonus, 6, NoStop, None, SkillValueKind.Interval, new[] { 0.0, 30.0, 20.0, 15.0, 12.0 }, NoValue),
            R("boost-duration", SkillBranch.Bonus, SkillIds.BoostBonus, 3, NoStop, new[] { "bonus" }, SkillValueKind.Seconds,
              new[] { 3.0, 5.0, 7.0, 9.0, 11.0 }, NoValue),
            R("shield-duration", SkillBranch.Bonus, SkillIds.ShieldBonus, 4, NoStop, new[] { "bonus" }, SkillValueKind.Seconds,
              new[] { 3.0, 5.0, 7.0, 9.0, 11.0 }, NoValue),
            R("bomb-power", SkillBranch.Bonus, SkillIds.BombBonus, 4, NoStop, new[] { "bonus" }, SkillValueKind.Distance,
              new[] { 3.0, 4.5, 6.0, 7.5, 9.0 }, NoValue),
            R("killshield", SkillBranch.Protection, SkillIds.KillShield, 4, NoStop, None, SkillValueKind.Seconds, new[] { 0.0, 3.0, 5.0, 7.0, 9.0 }, NoValue),
            R("coalescence", SkillBranch.Consolidation, SkillIds.Coalescence, 3, NoStop, None, SkillValueKind.Area,
              new[] { 0.0, 8.0, 16.0, 24.0, 32.0 }, NoValue),
            R("bridge", SkillBranch.Tactics, SkillIds.BridgeBand, 4, BridgeStop, None, SkillValueKind.Distance,
              new[] { TraitDefaults.KillInheritanceBandHalfWidth, 1.0, 1.5, 2.0, 2.5 }, 0.5 + 0.5 * BridgeStop),
        };

        private static readonly (string id, SkillBranch branch, string skill, int cost, string[] requires)[] Uniques =
        {
            ("inheritance-1", SkillBranch.Clash, SkillIds.KillInheritance, 7, new[] { "arc" }),
            ("selfcross-1", SkillBranch.Tactics, SkillIds.SelfCross, 3, None),
            ("lasso-1", SkillBranch.Tactics, SkillIds.Lasso, 7, new[] { "selfcross-1" }),
            ("severed-1", SkillBranch.Tactics, SkillIds.SeveredDomain, 7, new[] { "bridge" }),
        };

        /// <summary>Every node id of rule v2.12 with its cost then (191 credits in all), for the conversion checks.</summary>
        private static readonly (string id, int cost)[] OldTree =
        {
            ("conduction-1", 3), ("conduction-2", 4), ("conduction-3", 6),
            ("awayspeed-1", 3), ("awayspeed-2", 5), ("awayspeed-3", 8),
            ("propagation-1", 5), ("propagation-2", 5), ("propagation-3", 6), ("propagation-rings-2", 9),
            ("spark-1", 2), ("spark-2", 4), ("spark-3", 6), ("spark-4", 9),
            ("arc-1", 3), ("arc-2", 4), ("arc-3", 6), ("inheritance-1", 7), ("killspeed-1", 4),
            ("borderride-1", 3), ("borderride-2", 5), ("borderride-3", 8),
            ("bonus-1", 6), ("boost-duration-2", 3), ("boost-duration-3", 5), ("shield-duration-2", 4), ("shield-duration-3", 5),
            ("bomb-power-2", 4), ("bomb-power-3", 6), ("bonus-rate-2", 4), ("bonus-rate-3", 6),
            ("killshield-1", 4), ("killshield-2", 5), ("coalescence-1", 3),
            ("selfcross-1", 3), ("lasso-1", 7), ("bridge-1", 4), ("severed-1", 7),
        };

        private static Dictionary<string, int> L(params (string id, int level)[] entries)
        {
            var levels = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach ((string id, int level) e in entries) levels[e.id] = e.level;
            return levels;
        }

        /// <summary>The PlayerSkills value of a param (the bonus interval reads the speed bonus one, they are all set together).</summary>
        private static double Read(PlayerSkills s, SkillParam p)
        {
            switch (p)
            {
                case SkillParam.HomeSpeedFactor: return s.HomeSpeedFactor;
                case SkillParam.AwaySpeedFactor: return s.AwaySpeedFactor;
                case SkillParam.ContactScale: return s.ContactScale;
                case SkillParam.CoalescenceMaxHoleArea: return s.CoalescenceMaxHoleArea;
                case SkillParam.PropagationInterval: return s.PropagationInterval;
                case SkillParam.PropagationRings: return s.PropagationRings;
                case SkillParam.InheritanceShare: return s.InheritanceShare;
                case SkillParam.KillSpeedBoostPerKill: return s.KillSpeedBoostPerKill;
                case SkillParam.KillSpeedBoostCap: return s.KillSpeedBoostCap;
                case SkillParam.KillShieldDuration: return s.KillShieldDuration;
                case SkillParam.BoostDuration: return s.BoostDuration;
                case SkillParam.ShieldDuration: return s.ShieldDuration;
                case SkillParam.BorderRideFactor: return s.BorderRideFactor;
                case SkillParam.BridgeHalfWidth: return s.BridgeHalfWidth;
                case SkillParam.BombRadius: return s.BombRadius;
                case SkillParam.SparkSpeedFactor: return s.SparkSpeedFactor;
                case SkillParam.BonusSpawnInterval: return s.BoostSpawnInterval;
                default: throw new ArgumentOutOfRangeException(nameof(p), p.ToString());
            }
        }

        /// <summary>Levels with every prerequisite of the node (transitively) at 1 and the node at 'level'.</summary>
        private static Dictionary<string, int> WithPrerequisites(SkillNode node, int level)
        {
            var levels = new Dictionary<string, int>(StringComparer.Ordinal);
            var todo = new List<string>(node.Requires);
            while (todo.Count > 0)
            {
                string id = todo[todo.Count - 1];
                todo.RemoveAt(todo.Count - 1);
                if (levels.ContainsKey(id)) continue;
                levels[id] = 1;
                todo.AddRange(SkillTree.Find(id).Requires);
            }
            levels[node.Id] = level;
            return levels;
        }

        // ------------------------------------------------------------------------------------------------------------
        // The table

        [Test]
        public void SkillTree_NineteenNodes_FifteenEvolvingAndFourUnique()
        {
            Assert.AreEqual(19, SkillTree.Nodes.Count, "rule v2.13: 19 nodes instead of 38");
            var ids = new HashSet<string>();
            int evolving = 0;
            var perBranch = new int[SkillTree.BranchCount];
            foreach (SkillNode node in SkillTree.Nodes)
            {
                Assert.IsTrue(ids.Add(node.Id), "unique id " + node.Id);
                Assert.IsFalse(node.Id.Contains(":") || node.Id.Contains(","), node.Id + ": the save separators never appear in an id");
                if (node.IsEvolving) evolving++;
                perBranch[(int)node.Branch]++;
                Assert.IsTrue(node.BotUsable, node.Id);
                Assert.Greater(node.Cost, 0, node.Id);
                Assert.Greater(node.Laws.Count, 0, node.Id + " sets something");
            }
            Assert.AreEqual(15, evolving);
            CollectionAssert.AreEqual(new[] { 2, 3, 4, 1, 1, 4, 4 }, perBranch, "nodes per branch: Mobility, Expansion, Clash, Protection, Consolidation, Tactics, Bonus");
        }

        [Test]
        public void SkillEnums_AreNeverRenumbered()
        {
            Assert.AreEqual(0, (int)SkillBranch.Mobility);
            Assert.AreEqual(1, (int)SkillBranch.Expansion);
            Assert.AreEqual(2, (int)SkillBranch.Clash);
            Assert.AreEqual(3, (int)SkillBranch.Protection);
            Assert.AreEqual(4, (int)SkillBranch.Consolidation);
            Assert.AreEqual(5, (int)SkillBranch.Tactics, "rule v2.8: appended");
            Assert.AreEqual(6, (int)SkillBranch.Bonus, "rule v2.10: appended");
            Assert.AreEqual(7, SkillTree.BranchCount);
            Assert.AreEqual(0, (int)SkillParam.HomeSpeedFactor);
            Assert.AreEqual(19, (int)SkillParam.BombSpawnInterval);
            Assert.AreEqual(20, (int)SkillParam.SparkSpeedFactor, "appended after the bomb");
            Assert.AreEqual(21, (int)SkillParam.AwaySpeedFactor);
            Assert.AreEqual(22, (int)SkillParam.BonusSpawnInterval, "rule v2.10: appended");
        }

        [Test]
        public void EvolvingNodes_MatchTheTable_CostStopPrerequisitesAndShownKind()
        {
            foreach (Row row in Evolving)
            {
                SkillNode node = SkillTree.Find(row.Id);
                Assert.IsNotNull(node, row.Id);
                Assert.AreEqual(SkillNodeKind.Evolving, node.Kind, row.Id);
                Assert.AreEqual(row.Branch, node.Branch, row.Id);
                Assert.AreEqual(row.Skill, node.Skill, row.Id);
                Assert.AreEqual(row.Cost, node.Cost, row.Id);
                Assert.AreEqual(row.Stop, node.MaxLevel, row.Id + ": safety stop");
                Assert.AreEqual(row.Kind, node.ShownKind, row.Id);
                CollectionAssert.AreEqual(row.Requires, node.Requires, row.Id);
            }
            foreach ((string id, SkillBranch branch, string skill, int cost, string[] requires) u in Uniques)
            {
                SkillNode node = SkillTree.Find(u.id);
                Assert.IsNotNull(node, u.id);
                Assert.AreEqual(SkillNodeKind.Unique, node.Kind, u.id);
                Assert.AreEqual(1, node.MaxLevel, u.id + ": bought once");
                Assert.AreEqual(u.branch, node.Branch, u.id);
                Assert.AreEqual(u.skill, node.Skill, u.id);
                Assert.AreEqual(u.cost, node.Cost, u.id);
                CollectionAssert.AreEqual(u.requires, node.Requires, u.id);
            }
            Assert.AreEqual(SkillTree.Nodes.Count, Evolving.Length + Uniques.Length, "every node is checked");
        }

        [Test]
        public void EveryLaw_AtLevelsZeroToFour_AndAtItsSafetyStop()
        {
            foreach (Row row in Evolving)
            {
                SkillNode node = SkillTree.Find(row.Id);
                for (int n = 0; n <= 4; n++)
                {
                    Assert.AreEqual(row.Values[n], node.ShownValueAt(n), Eps, row.Id + " shown at level " + n);
                    if (n == 0) continue;
                    // The shown value is what a round plays: Resolve with the node at that level.
                    PlayerSkills s = SkillTree.Resolve(WithPrerequisites(node, n));
                    Assert.AreEqual(row.Values[n], Read(s, node.ShownParam), Eps, row.Id + " resolved at level " + n);
                    Assert.IsNull(s.Validate(), row.Id + " level " + n);
                }
                Assert.AreEqual(row.Stop != NoStop, node.HasStop, row.Id + ": has a safety stop");
                if (!node.HasStop)
                {
                    // No safety stop (checked far above it in NoStopNodes_AcceptLevelsFarAboveTheOldStops): the technical
                    // ceiling alone, which no campaign reaches.
                    Assert.AreEqual(NoStop, node.MaxLevel, row.Id);
                    Assert.IsFalse(node.IsAtStop(CampaignLevels), row.Id + ": never at its stop in a campaign");
                    continue;
                }
                Assert.AreEqual(row.AtStop, node.ShownValueAt(node.MaxLevel), Eps, row.Id + " at its stop");
                PlayerSkills top = SkillTree.Resolve(WithPrerequisites(node, node.MaxLevel));
                Assert.AreEqual(row.AtStop, Read(top, node.ShownParam), Eps, row.Id + " resolved at its stop");
                Assert.IsNull(top.Validate(), row.Id + " at its stop");
                Assert.IsFalse(node.IsAtStop(node.MaxLevel - 1), row.Id);
                Assert.IsTrue(node.IsAtStop(node.MaxLevel), row.Id);
                Assert.IsTrue(node.IsAtStop(node.MaxLevel + 1), row.Id);
                // Above the stop the level counts as the stop (a corrupted save never goes further).
                Assert.AreEqual(node.MaxLevel, SkillTree.LevelOf(node, L((row.Id, node.MaxLevel + 5))), row.Id);
                PlayerSkills over = SkillTree.Resolve(WithPrerequisites(node, node.MaxLevel + 5));
                Assert.AreEqual(row.AtStop, Read(over, node.ShownParam), Eps, row.Id + " clamped to its stop");
                // The laws keep going past the stop by design: the stop is a choice of the table, not of the law.
                Assert.AreNotEqual(node.ShownValueAt(node.MaxLevel), node.ShownValueAt(node.MaxLevel + 1), row.Id);
            }
            // Level 0 sets nothing.
            foreach (SkillNode node in SkillTree.Nodes) Assert.AreEqual(0, node.EffectsAt(0).Length, node.Id);
        }

        [Test]
        public void KeptStops_AreTheOnesTheSimulationImposes()
        {
            // Designer decision 2026-12-04: the MAX mechanism stays, used only where the simulation imposes a limit.
            var kept = new Dictionary<string, int>
            {
                { "conduction", 10 }, { "awayspeed", 10 }, { "killspeed", 5 },   // the speed guard (9.75 < 9.8 with the speed bonus)
                { "borderride", 8 },                                              // ResolvedPowers.CapSpeedFor caps it beyond x5
                { "propagation-rings", RingsStop },                               // the cost of a growth with many rings
                { "bridge", BridgeStop },                                         // the cost of a band
            };
            Assert.AreEqual(RingsStop, SkillTree.PropagationRingsStop);
            Assert.AreEqual(BridgeStop, SkillTree.BridgeStop);
            Assert.LessOrEqual(1 + SkillTree.PropagationRingsStop, 64, "never more rings than PlayerSkills.Validate accepts");
            foreach (SkillNode node in SkillTree.Nodes)
            {
                if (!node.IsEvolving)
                {
                    Assert.IsTrue(node.HasStop, node.Id + ": a unique node stops at 1");
                    continue;
                }
                if (kept.TryGetValue(node.Id, out int stop))
                {
                    Assert.AreEqual(stop, node.MaxLevel, node.Id);
                    Assert.IsTrue(node.HasStop, node.Id);
                }
                else
                {
                    Assert.AreEqual(SkillTree.NoStop, node.MaxLevel, node.Id + " has no safety stop");
                    Assert.IsFalse(node.HasStop, node.Id);
                }
            }
            // One more level of a speed node would break the speed guard: that is why their stops stay.
            var cfg = new SimConfig();
            foreach (string id in new[] { "conduction", "awayspeed", "killspeed" })
            {
                var over = L(("conduction", 10), ("awayspeed", 10), ("arc", 1), ("inheritance-1", 1), ("killspeed", 5));
                over[id] = SkillTree.Find(id).MaxLevel + 1;
                double factor = (Math.Max(SkillTree.Find("conduction").ShownValueAt(over["conduction"]), SkillTree.Find("awayspeed").ShownValueAt(over["awayspeed"])))
                                * (1.0 + SkillTree.Find("killspeed").ShownValueAt(over["killspeed"])) * cfg.BoostSpeedFactor;
                Assert.Greater(factor, 9.8, id + " one level past its stop");
            }
        }

        [Test]
        public void NoStopNodes_AcceptLevelsFarAboveTheOldStops()
        {
            // The stops of before 2026-12-04; every node without a stop now goes far above, up to what a campaign can pay
            // (92 levels of the cheapest node) and up to the technical ceiling NoStop, with values a Simulation accepts.
            var oldStops = new Dictionary<string, int>
            {
                { "propagation", 11 }, { "spark", 12 }, { "arc", 12 }, { "bonus", 11 }, { "boost-duration", 8 },
                { "shield-duration", 8 }, { "bomb-power", 8 }, { "killshield", 7 }, { "coalescence", 10 },
            };
            int checkedNodes = 0;
            foreach (SkillNode node in SkillTree.Nodes)
            {
                if (!node.IsEvolving || node.HasStop) continue;
                Assert.IsTrue(oldStops.ContainsKey(node.Id), node.Id + " is one of the nodes whose stop was removed");
                checkedNodes++;
                double previous = double.NaN;
                foreach (int level in new[] { oldStops[node.Id], oldStops[node.Id] + 1, 46, CampaignLevels, NoStop - 1, NoStop })
                {
                    var levels = WithPrerequisites(node, level);
                    Assert.AreEqual(level, SkillTree.LevelOf(node, levels), node.Id + " level " + level + " is not clamped");
                    Assert.AreEqual(level < NoStop, SkillTree.CanRaise(node, levels), node.Id + " can be raised at level " + level);
                    PlayerSkills s = SkillTree.Resolve(levels);
                    Assert.IsNull(s.Validate(), node.Id + " level " + level);
                    double v = Read(s, node.ShownParam);
                    Assert.AreEqual(node.ShownValueAt(level), v, Eps, node.Id + " level " + level + " plays its law");
                    Assert.IsFalse(double.IsNaN(v) || double.IsInfinity(v), node.Id + " level " + level);
                    Assert.Greater(v, 0.0, node.Id + " level " + level);
                    if (!double.IsNaN(previous)) Assert.AreNotEqual(previous, v, node.Id + ": every level changes the value");
                    previous = v;
                }
                Assert.IsTrue(node.IsAtStop(NoStop), node.Id + ": the technical ceiling shows MAX");
                Assert.AreEqual(NoStop, SkillTree.LevelOf(node, L((node.Id, int.MaxValue))), node.Id + ": a corrupted save counts as the ceiling");
                Assert.AreEqual(NoStop * node.Cost, node.CostOfLevels(NoStop), node.Id + ": no overflow");
            }
            Assert.AreEqual(9, checkedNodes);
            // The intervals of the high levels: far below a tick, never 0. The spark: above x1, never x1.
            Assert.AreEqual(10.0 / (1.0 + 0.4 * (NoStop - 1)), SkillTree.Find("propagation").ShownValueAt(NoStop), Eps);
            Assert.Less(SkillTree.Find("bonus").ShownValueAt(NoStop), 0.1);
            Assert.Greater(SkillTree.Find("spark").ShownValueAt(NoStop), 1.0);

            // Every node at the most a campaign can pay, then at the ceiling (each capped at its own stop): one set of skills
            // that a Simulation accepts and plays without a runaway (a propagation wave and a field bonus far more often than
            // a tick, huge durations, radius, band and hole area).
            foreach (int level in new[] { CampaignLevels, NoStop })
            {
                var levels = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (SkillNode node in SkillTree.Nodes) levels[node.Id] = Math.Min(level, node.MaxLevel);
                levels.Remove("borderride");   // capped by the runtime (ResolvedPowers.CapSpeedFor), not by the Simulation
                PlayerSkills s = SkillTree.Resolve(levels);
                Assert.IsNull(s.Validate(), "every node at " + level);
                var controllers = new IController[4];
                var config = new SimConfig { Seed = 7UL, RoundDuration = 8.0, Skills = new PlayerSkills[4] };
                for (int i = 0; i < 4; i++)
                {
                    controllers[i] = new AiController(AiTraits.Preset((AiArchetype)i), 100UL + (ulong)i);
                    config.Skills[i] = s.Clone();
                }
                var sim = new Simulation(config, controllers, new SimSetup { PlayerCount = 4, HumanIndex = -1 });
                int guard = (int)(config.RoundDuration * config.TickRate) + 10;
                while (!sim.Ended && guard-- > 0) sim.Step();
                Assert.IsTrue(sim.Ended, "every node at " + level + ": the round ends");
            }
        }

        [Test]
        public void Laws_TheClosedSet()
        {
            Assert.AreEqual(7.0, new SkillLaw(SkillLawKind.Constant, 7.0, 3.0).At(5), 0.0);
            Assert.AreEqual(1.6, new SkillLaw(SkillLawKind.Linear, 1.0, 0.2).At(3), Eps);
            Assert.AreEqual(15.0, new SkillLaw(SkillLawKind.Interval, 30.0, 0.5).At(3), Eps);
            Assert.AreEqual(1.75, new SkillLaw(SkillLawKind.Approach, 1.0, 3.0).At(4), Eps);
            Assert.AreEqual(new SkillLaw(SkillLawKind.Linear, 1.0, 0.2).At(1), new SkillLaw(SkillLawKind.Linear, 1.0, 0.2).At(0), 0.0,
                            "a level below 1 counts as 1 in a law (level 0 is the node's ShownBase)");
            // The spark tends to x1 and never reaches it; the intervals never reach 0.
            SkillNode spark = SkillTree.Find("spark"), bonus = SkillTree.Find("bonus"), propagation = SkillTree.Find("propagation");
            for (int n = 1; n <= 200; n++)
            {
                Assert.Greater(spark.ShownValueAt(n), 1.0);
                Assert.Greater(bonus.ShownValueAt(n), 0.0);
                Assert.Greater(propagation.ShownValueAt(n), 0.0);
                if (n > 1) Assert.Less(spark.ShownValueAt(n), spark.ShownValueAt(n - 1), "each level slows the spark down");
            }
        }

        [Test]
        public void UniqueNodes_SetTheirOnOffValues()
        {
            PlayerSkills s = SkillTree.Resolve(L(("arc", 1), ("inheritance-1", 1), ("selfcross-1", 1), ("lasso-1", 1), ("bridge", 1), ("severed-1", 1)));
            Assert.AreEqual(1.0, s.InheritanceShare, 0.0);
            Assert.IsTrue(s.SelfCross);
            Assert.IsTrue(s.HasLasso);
            Assert.IsTrue(s.SeveredCapture);
            Assert.AreEqual(1.0, s.BridgeHalfWidth, 0.0);
            Assert.AreEqual(SkillValueKind.Percent, SkillTree.Find("inheritance-1").ShownKind);
            Assert.AreEqual(SkillValueKind.None, SkillTree.Find("selfcross-1").ShownKind, "an on / off node shows nothing");
            Assert.AreEqual(1, SkillTree.LevelOf("lasso-1", L(("lasso-1", 3))), "a unique node never goes above 1");
            Assert.AreEqual(7, SkillTree.CostOf(L(("lasso-1", 3))));
        }

        [Test]
        public void CostOfNLevels_IsNTimesTheCost()
        {
            foreach (SkillNode node in SkillTree.Nodes)
            {
                // Every level a campaign can pay, and the stop (NoStop for a node without a safety stop).
                for (int n = 0; n <= Math.Min(node.MaxLevel, CampaignLevels); n++)
                {
                    Assert.AreEqual(n * node.Cost, node.CostOfLevels(n), node.Id);
                    Assert.AreEqual(n * node.Cost, SkillTree.CostOf(L((node.Id, n))), node.Id + " level " + n);
                }
                Assert.AreEqual(node.MaxLevel * node.Cost, SkillTree.CostOf(L((node.Id, node.MaxLevel))), node.Id + " at its stop");
                Assert.AreEqual(0, node.CostOfLevels(-2), node.Id);
            }
            var levels = L(("conduction", 4), ("spark", 3), ("bonus", 2), ("unknown", 9), ("arc", -1));
            Assert.AreEqual(4 * 3 + 3 * 2 + 2 * 6, SkillTree.CostOf(levels), "unknown ids and negative levels count for nothing");
            Assert.AreEqual(2 * 6, SkillTree.SharedCostOf(levels), "only the bonus is shared");
            Assert.AreEqual(0, SkillTree.CostOf(null));
            Assert.AreEqual(0, SkillTree.LevelOf("conduction", null));
        }

        [Test]
        public void Prerequisites_AreMetFromLevelOne()
        {
            SkillNode rings = SkillTree.Find("propagation-rings");
            Assert.IsFalse(SkillTree.PrerequisitesMet(rings, L()));
            Assert.IsFalse(SkillTree.PrerequisitesMet(rings, L(("propagation", 0))));
            Assert.IsTrue(SkillTree.PrerequisitesMet(rings, L(("propagation", 1))));
            Assert.IsTrue(SkillTree.PrerequisitesMet(rings, L(("propagation", 7))));
            SkillNode killspeed = SkillTree.Find("killspeed");
            Assert.IsFalse(SkillTree.PrerequisitesMet(killspeed, L(("arc", 3))), "the inheritance is missing");
            Assert.IsTrue(SkillTree.PrerequisitesMet(killspeed, L(("arc", 1), ("inheritance-1", 1))));
            Assert.IsFalse(SkillTree.PrerequisitesMet(null, L()));

            // CanRaise: prerequisites met and under the stop.
            Assert.IsTrue(SkillTree.CanRaise(SkillTree.Find("conduction"), L()));
            Assert.IsTrue(SkillTree.CanRaise(SkillTree.Find("conduction"), L(("conduction", 9))));
            Assert.IsFalse(SkillTree.CanRaise(SkillTree.Find("conduction"), L(("conduction", 10))), "at its stop");
            Assert.IsTrue(SkillTree.CanRaise(SkillTree.Find("bonus"), L(("bonus", 11))), "the old stop of the bonus is gone");
            Assert.IsTrue(SkillTree.CanRaise(SkillTree.Find("propagation-rings"), L(("propagation", 1), ("propagation-rings", 4))), "the old stop of the rings is gone");
            Assert.IsFalse(SkillTree.CanRaise(SkillTree.Find("selfcross-1"), L(("selfcross-1", 1))), "a unique node is bought once");
            Assert.IsFalse(SkillTree.CanRaise(rings, L()));
        }

        [Test]
        public void EveryRequirementExists_ComesFirstInTheTable_AndElevenRoots()
        {
            var seen = new HashSet<string>();
            int roots = 0;
            foreach (SkillNode node in SkillTree.Nodes)
            {
                foreach (string required in node.Requires) Assert.IsTrue(seen.Contains(required), node.Id + " needs " + required);
                if (node.Requires.Count == 0) roots++;
                seen.Add(node.Id);
            }
            Assert.AreEqual(11, roots, "purchasable from the start: conduction, away speed, propagation, spark, arc, borderride, bonus, kill shield, coalescence, selfcross, bridge");
        }

        [Test]
        public void Bonus_OneFirstNode_ThenThreeLines_AllShared()
        {
            foreach (SkillNode node in SkillTree.Nodes)
            {
                Assert.AreEqual(node.Branch == SkillBranch.Bonus, SkillTree.IsShared(node.Skill), node.Id + ": the shared nodes are the Bonus branch");
                if (node.Branch == SkillBranch.Bonus) continue;
                foreach (string required in node.Requires)
                    Assert.AreNotEqual(SkillBranch.Bonus, SkillTree.Find(required).Branch, node.Id + " does not need a bonus");
            }

            // Level 1: the three bonuses (3 s, 3 s, radius 3 u), one of each every 30 s.
            PlayerSkills s = SkillTree.Resolve(L(("bonus", 1)));
            Assert.IsTrue(s.HasBoost && s.HasShield && s.HasBomb);
            Assert.AreEqual(3.0, s.BoostDuration, 0.0);
            Assert.AreEqual(3.0, s.ShieldDuration, 0.0);
            Assert.AreEqual(3.0, s.BombRadius, 0.0);
            Assert.AreEqual(30.0, s.BoostSpawnInterval, Eps);
            Assert.AreEqual(30.0, s.ShieldSpawnInterval, Eps);
            Assert.AreEqual(30.0, s.BombSpawnInterval, Eps);
            Assert.IsNull(s.Validate());

            // The next levels speed every bonus up at once; the lines replace the base values of the first node.
            s = SkillTree.Resolve(L(("bonus", 3), ("boost-duration", 1), ("shield-duration", 2), ("bomb-power", 1)));
            Assert.AreEqual(15.0, s.BoostSpawnInterval, Eps);
            Assert.AreEqual(15.0, s.ShieldSpawnInterval, Eps);
            Assert.AreEqual(15.0, s.BombSpawnInterval, Eps);
            Assert.AreEqual(5.0, s.BoostDuration, Eps);
            Assert.AreEqual(7.0, s.ShieldDuration, Eps);
            Assert.AreEqual(4.5, s.BombRadius, Eps);
            var all = L(("bonus", 3), ("boost-duration", 1), ("shield-duration", 2), ("bomb-power", 1));
            Assert.AreEqual(SkillTree.CostOf(all), SkillTree.SharedCostOf(all), "every node of the branch is shared");
            Assert.AreEqual(3 * 6 + 3 + 2 * 4 + 4, SkillTree.CostOf(all));
        }

        [Test]
        public void Propagation_LevelOneGivesOneRing_TheRingsNodeMore()
        {
            PlayerSkills s = SkillTree.Resolve(L(("propagation", 1)));
            Assert.IsTrue(s.HasPropagation);
            Assert.AreEqual(1, s.PropagationRings);
            Assert.AreEqual(10.0, s.PropagationInterval, Eps);
            s = SkillTree.Resolve(L(("propagation", 3), ("propagation-rings", 2)));
            Assert.AreEqual(3, s.PropagationRings);
            Assert.AreEqual(10.0 / 1.8, s.PropagationInterval, Eps);
            Assert.IsFalse(s.HasCoalescence);
            Assert.IsNull(s.Validate());
        }

        [Test]
        public void Resolve_OnASetOfLevels_AndTheDefaults()
        {
            PlayerSkills none = SkillTree.Resolve(L());
            Assert.AreEqual(1.0, none.HomeSpeedFactor, 0.0);
            Assert.AreEqual(1.0, none.AwaySpeedFactor, 0.0);
            Assert.IsFalse(none.HasSpark, "by default no spark: a cut trail eliminates at once (tree mode)");
            Assert.IsFalse(none.SeveredCapture);
            Assert.AreEqual(0.0, none.BridgeHalfWidth, 0.0);
            Assert.AreEqual(0.0, SkillTree.Resolve(null).SparkSpeedFactor, 0.0);

            var levels = L(("conduction", 2), ("awayspeed", 4), ("spark", 3), ("arc", 2), ("inheritance-1", 1), ("killspeed", 2),
                           ("borderride", 1), ("killshield", 2), ("coalescence", 3), ("bridge", 2), ("unknown-1", 4));
            PlayerSkills s = SkillTree.Resolve(levels);
            Assert.AreEqual(1.4, s.HomeSpeedFactor, Eps);
            Assert.AreEqual(1.8, s.AwaySpeedFactor, Eps);
            Assert.AreEqual(2.0, s.SparkSpeedFactor, Eps);
            Assert.AreEqual(1.5, s.ContactScale, Eps);
            Assert.AreEqual(1.0, s.InheritanceShare, 0.0);
            Assert.AreEqual(0.10, s.KillSpeedBoostPerKill, Eps);
            Assert.AreEqual(0.6, s.KillSpeedBoostCap, Eps);
            Assert.AreEqual(1.5, s.BorderRideFactor, Eps);
            Assert.AreEqual(5.0, s.KillShieldDuration, Eps);
            Assert.AreEqual(24.0, s.CoalescenceMaxHoleArea, Eps);
            Assert.AreEqual(1.5, s.BridgeHalfWidth, Eps);
            Assert.IsFalse(s.HasBoost, "no bonus without the bonus node");
            Assert.IsNull(s.Validate());
            Assert.AreEqual(1.8 * 1.6, s.MaxOwnSpeedFactor, Eps);
        }

        [Test]
        public void SafetyStops_HoldInTheSimulationsSpeedGuard()
        {
            // Everything at its stop (NoStop for a node without one): the largest own speed factor times the speed bonus
            // stays under the HeadGrace check, and the rings within the 64 PlayerSkills.Validate accepts.
            var levels = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (SkillNode node in SkillTree.Nodes) levels[node.Id] = node.MaxLevel;
            PlayerSkills s = SkillTree.Resolve(levels);
            Assert.IsNull(s.Validate());
            Assert.AreEqual(3.0 * 2.5, s.MaxOwnSpeedFactor, Eps, "x3 times the kill speed ceiling 1 + 1.5");
            var cfg = new SimConfig();
            double withBoost = s.MaxOwnSpeedFactor * cfg.BoostSpeedFactor;
            Assert.Less(withBoost, 9.8, "under PowerSettings.MaxSpeedProduct (the border ride is lowered on top of it)");
            Assert.Less(cfg.PawnSpeed * withBoost * cfg.Dt, cfg.HeadGrace, "the Simulation's HeadGrace check at 60 Hz");
            Assert.LessOrEqual(s.PropagationRings, 64);
            Assert.AreEqual(1 + RingsStop, s.PropagationRings);
            Assert.Greater(s.SparkSpeedFactor, 1.0, "the spark stays faster than its owner");
        }

        [Test]
        public void PropagationRings_GrowOneRingPerLevel_UpToItsStop()
        {
            // Designer decision 2026-12-04: the rings keep growing by one ring per level (they stopped at level 4 before),
            // up to the technical stop (21 rings), above what a campaign can pay with Propagation bought once.
            SkillNode rings = SkillTree.Find("propagation-rings");
            Assert.Greater(RingsStop, (CampaignCredits - SkillTree.Find("propagation").Cost) / rings.Cost, "no campaign meets it");
            for (int n = 1; n <= RingsStop; n++)
            {
                PlayerSkills s = SkillTree.Resolve(L(("propagation", 1), ("propagation-rings", n)));
                Assert.AreEqual(1 + n, s.PropagationRings, "level " + n);
                Assert.IsNull(s.Validate(), "level " + n);
                Assert.AreEqual(n < RingsStop, SkillTree.CanRaise(rings, L(("propagation", 1), ("propagation-rings", n))), "level " + n);
            }
            Assert.IsTrue(rings.IsAtStop(RingsStop));
            Assert.AreEqual(RingsStop, SkillTree.LevelOf(rings, L(("propagation-rings", RingsStop + 40))), "a save above it counts as the stop");
            Assert.AreEqual(1 + RingsStop, SkillTree.Resolve(L(("propagation", 1), ("propagation-rings", 500))).PropagationRings);
            // The law itself goes on; at level 64 it would pass the 64 rings PlayerSkills.Validate accepts: the stop keeps the
            // rings far below that.
            var past = new PlayerSkills { PropagationInterval = 1.0, PropagationRings = (int)rings.ShownValueAt(64) };
            Assert.IsNotNull(past.Validate(), "65 rings: refused by the Simulation");
            Assert.Less(1 + RingsStop, 64);
        }

        [Test]
        public void Bridge_GrowsPastItsOldStop_UpToItsTechnicalStop()
        {
            // The bridge band stopped at 3 u (level 5) before 2026-12-04; its technical stop is the cost of a band.
            SkillNode bridge = SkillTree.Find("bridge");
            Assert.IsTrue(SkillTree.CanRaise(bridge, L(("bridge", 5))), "the old stop is an ordinary level");
            Assert.AreEqual(0.5 + 0.5 * BridgeStop, SkillTree.Resolve(L(("bridge", BridgeStop))).BridgeHalfWidth, Eps);
            Assert.IsFalse(SkillTree.CanRaise(bridge, L(("bridge", BridgeStop))));
            Assert.AreEqual(0.5 + 0.5 * BridgeStop, SkillTree.Resolve(L(("bridge", 400))).BridgeHalfWidth, Eps, "a save above it counts as the stop");
            Assert.IsNull(SkillTree.Resolve(L(("bridge", BridgeStop), ("severed-1", 1))).Validate());
        }

        // ------------------------------------------------------------------------------------------------------------
        // The old save format

        [Test]
        public void OldIds_EveryOneConverts_ToTheTableOfSectionFive()
        {
            var expected = new Dictionary<string, (string node, int level)>
            {
                { "conduction-1", ("conduction", 1) }, { "conduction-2", ("conduction", 2) }, { "conduction-3", ("conduction", 3) },
                { "awayspeed-1", ("awayspeed", 1) }, { "awayspeed-2", ("awayspeed", 2) }, { "awayspeed-3", ("awayspeed", 3) },
                { "propagation-1", ("propagation", 1) }, { "propagation-2", ("propagation", 2) }, { "propagation-3", ("propagation", 3) },
                { "propagation-rings-2", ("propagation-rings", 1) },
                { "spark-1", ("spark", 1) }, { "spark-2", ("spark", 2) }, { "spark-3", ("spark", 3) }, { "spark-4", ("spark", 4) },
                { "arc-1", ("arc", 1) }, { "arc-2", ("arc", 2) }, { "arc-3", ("arc", 3) },
                { "borderride-1", ("borderride", 1) }, { "borderride-2", ("borderride", 2) }, { "borderride-3", ("borderride", 3) },
                { "killspeed-1", ("killspeed", 1) },
                { "bonus-1", ("bonus", 1) }, { "bonus-rate-2", ("bonus", 2) }, { "bonus-rate-3", ("bonus", 3) },
                { "boost-duration-2", ("boost-duration", 1) }, { "boost-duration-3", ("boost-duration", 2) },
                { "shield-duration-2", ("shield-duration", 1) }, { "shield-duration-3", ("shield-duration", 2) },
                { "bomb-power-2", ("bomb-power", 1) }, { "bomb-power-3", ("bomb-power", 2) },
                { "killshield-1", ("killshield", 1) }, { "killshield-2", ("killshield", 2) },
                { "coalescence-1", ("coalescence", 1) }, { "bridge-1", ("bridge", 1) },
                { "inheritance-1", ("inheritance-1", 1) }, { "selfcross-1", ("selfcross-1", 1) }, { "lasso-1", ("lasso-1", 1) },
                { "severed-1", ("severed-1", 1) },
                // The older ids of rule v2.10 go through their mapping first.
                { "boost-1", ("bonus", 1) }, { "shield-1", ("bonus", 1) }, { "bomb-1", ("bonus", 1) },
                { "boost-rate-2", ("bonus", 2) }, { "shield-rate-2", ("bonus", 2) }, { "bomb-rate-2", ("bonus", 2) },
            };
            foreach ((string id, int cost) old in OldTree) Assert.IsTrue(expected.ContainsKey(old.id), old.id + " is covered");
            Assert.AreEqual(38, OldTree.Length);
            foreach (KeyValuePair<string, (string node, int level)> kv in expected)
            {
                Assert.IsTrue(SkillTree.TryMapOldId(kv.Key, out string node, out int level), kv.Key);
                Assert.AreEqual(kv.Value.node, node, kv.Key);
                Assert.AreEqual(kv.Value.level, level, kv.Key);
                Assert.IsNotNull(SkillTree.Find(node), kv.Key + " maps to a node of the table");
                Dictionary<string, int> one = SkillTree.ConvertOldIds(new[] { kv.Key });
                Assert.AreEqual(1, one.Count, kv.Key);
                Assert.AreEqual(kv.Value.level, one[kv.Value.node], kv.Key);
            }
            Assert.IsFalse(SkillTree.TryMapOldId("conduction", out _, out _), "a new id is not an old one");
            Assert.IsFalse(SkillTree.TryMapOldId("nothing-9", out _, out _));
            Assert.IsFalse(SkillTree.TryMapOldId(null, out _, out _));
            Assert.AreEqual(0, SkillTree.ConvertOldIds(null).Count);
        }

        [Test]
        public void OldSave_HighestOwnedLevelWins_AndTheWholeOldTreeConverts()
        {
            Dictionary<string, int> levels = SkillTree.ConvertOldIds(new[] { "spark-2", "spark-1", "conduction-1", "bonus-rate-3", "bonus-1", "boost-1", "junk", "" });
            Assert.AreEqual(2, levels["spark"]);
            Assert.AreEqual(1, levels["conduction"]);
            Assert.AreEqual(3, levels["bonus"]);
            Assert.AreEqual(3, levels.Count);

            var every = new List<string>();
            foreach ((string id, int cost) old in OldTree) every.Add(old.id);
            Dictionary<string, int> full = SkillTree.ConvertOldIds(every);
            Assert.AreEqual(19, full.Count, "every node of the new tree");
            foreach (SkillNode node in SkillTree.Nodes)
                Assert.IsTrue(SkillTree.PrerequisitesMet(node, full), node.Id + " keeps its prerequisites");
            Assert.AreEqual(151, SkillTree.CostOf(full), "191 credits of the old tree are 151 now: 40 credits come back");
            Assert.IsNull(SkillTree.Resolve(full).Validate());
        }

        [Test]
        public void OldSave_SpendingAfterConversion_IsNeverAboveBefore()
        {
            var cost = new Dictionary<string, int>();
            foreach ((string id, int c) old in OldTree) cost[old.id] = old.c;
            Assert.AreEqual(191, SkillTree.OldCostOf(cost.Keys), "the price list of rule v2.12");
            Assert.AreEqual(6, SkillTree.OldCostOf(new[] { "boost-1", "shield-1", "bonus-1" }), "the older ids count once, at the price of bonus-1");

            // The one line that costs more now: the old bonus-rate-2 cost 4, a level of "bonus" costs 6.
            string[] bonusTwo = { "bonus-1", "bonus-rate-2" };
            Assert.AreEqual(12, SkillTree.CostOf(SkillTree.ConvertOldIds(bonusTwo)), "2 credits above the 10 spent");
            Dictionary<string, int> fitted = SkillTree.ConvertOldIds(bonusTwo, 10);
            Assert.AreEqual(1, fitted["bonus"], "with 10 credits to spend the level that costs more is lowered");
            Assert.AreEqual(2, SkillTree.ConvertOldIds(bonusTwo, 12)["bonus"], "with 12 credits nothing is lowered");

            // Pseudo-random saves the old runtime could write (each line holds its lower levels, the old prerequisites) and
            // any subset at all, including gaps, for the conversion with a credit limit.
            var rng = new Rng(20261204UL);
            for (int trial = 0; trial < 800; trial++)
            {
                var picked = new List<string>();
                for (int k = 0; k < OldTree.Length; k++)
                {
                    bool take = trial < OldTree.Length ? k <= trial : rng.NextDouble() < 0.5;
                    if (take) picked.Add(OldTree[k].id);
                }
                // The closed save: every old id of a picked line up to the level picked.
                var closed = new List<string>();
                foreach ((string id, int c) old in OldTree)
                {
                    SkillTree.TryMapOldId(old.id, out string node, out int level);
                    foreach (string p in picked)
                    {
                        SkillTree.TryMapOldId(p, out string pNode, out int pLevel);
                        if (pNode != node || pLevel < level) continue;
                        closed.Add(old.id);
                        break;
                    }
                }
                int before = 0;
                foreach (string id in closed) before += cost[id];
                Assert.AreEqual(before, SkillTree.OldCostOf(closed));
                Dictionary<string, int> converted = SkillTree.ConvertOldIds(closed);
                int after = SkillTree.CostOf(converted);
                string at = "trial " + trial + ": " + string.Join(",", closed);
                if (SkillTree.LevelOf("bonus", converted) >= 2) Assert.LessOrEqual(after, before + 2, at + " (the bonus line: 2 credits more at most)");
                else Assert.LessOrEqual(after, before, at);

                // With the credits limited to what was spent, the conversion always fits.
                int spentBefore = SkillTree.OldCostOf(picked);
                Assert.LessOrEqual(SkillTree.CostOf(SkillTree.ConvertOldIds(picked, spentBefore)), spentBefore, "any subset, " + at);
                Assert.LessOrEqual(SkillTree.CostOf(SkillTree.ConvertOldIds(closed, before)), before, at);
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Bots

        [Test]
        public void Bots_FavourTheOldExpansionNodesWithExpansion()
        {
            Assert.AreEqual(BotSkillDraw.FavouriteWeight, BotSkillDraw.Weight(SkillTree.Find("selfcross-1"), SkillBranch.Expansion), "Tactics counts as Expansion");
            Assert.AreEqual(BotSkillDraw.FavouriteWeight, BotSkillDraw.Weight(SkillTree.Find("coalescence"), SkillBranch.Expansion), "Consolidation counts as Expansion");
            Assert.AreEqual(BotSkillDraw.FavouriteWeight, BotSkillDraw.Weight(SkillTree.Find("spark"), SkillBranch.Expansion));
            Assert.AreEqual(BotSkillDraw.FavouriteWeight, BotSkillDraw.Weight(SkillTree.Find("awayspeed"), SkillBranch.Mobility));
            Assert.AreEqual(1.0, BotSkillDraw.Weight(SkillTree.Find("selfcross-1"), SkillBranch.Clash));
            double sumFavourite = 0.0, sumOther = 0.0;
            int favourite = 0, other = 0;
            for (ulong seed = 1; seed <= 200; seed++)
            {
                for (int index = 1; index <= 3; index++)
                {
                    // Since 2026-12-04 the order ends with its credits (it held every purchase before): an order of 2000
                    // credits, and a node it never reaches counts as bought after its last purchase.
                    List<string> order = BotSkillDraw.PurchaseOrder(seed, index, 2000);
                    int at = order.IndexOf("selfcross-1");
                    if (at < 0) at = order.Count;
                    if (BotSkillDraw.FavouriteBranch(seed, index) == SkillBranch.Expansion)
                    {
                        sumFavourite += at;
                        favourite++;
                    }
                    else
                    {
                        sumOther += at;
                        other++;
                    }
                }
            }
            Assert.Greater(favourite, 20);
            Assert.Less(sumFavourite / favourite, sumOther / other, "a bot that favours Expansion buys the Tactics nodes earlier");
        }

        /// <summary>The total cost of a purchase order.</summary>
        private static int CostOfOrder(List<string> order)
        {
            int total = 0;
            foreach (string id in order) total += SkillTree.Find(id).Cost;
            return total;
        }

        [Test]
        public void Bots_PurchaseOrder_OnePurchaseAtATime_BoundedByTheCredits()
        {
            // Since 2026-12-04 most evolving nodes have no stop: the order ends where its credits end (every purchase a bot
            // could ever make would be thousands of entries), the order for fewer credits is a prefix of the order for more,
            // and it never passes a stop that remains.
            Assert.GreaterOrEqual(BotSkillDraw.PurchaseOrderCredits, CampaignCredits, "the default order covers every campaign budget");
            int minCost = int.MaxValue;
            foreach (SkillNode node in SkillTree.Nodes)
                if (BotSkillDraw.BotMayBuy(node)) minCost = Math.Min(minCost, node.Cost);
            for (ulong seed = 1; seed <= 60; seed++)
            {
                for (int index = 1; index <= 3; index++)
                {
                    List<string> order = BotSkillDraw.PurchaseOrder(seed, index);
                    CollectionAssert.AreEqual(order, BotSkillDraw.PurchaseOrder(seed, index), "deterministic");
                    CollectionAssert.AreEqual(order, BotSkillDraw.PurchaseOrder(seed, index, BotSkillDraw.PurchaseOrderCredits), "the default credits");
                    int cost = CostOfOrder(order);
                    Assert.LessOrEqual(cost, BotSkillDraw.PurchaseOrderCredits, "within its credits");
                    Assert.LessOrEqual(order.Count, BotSkillDraw.PurchaseOrderCredits / minCost);
                    List<string> longer = BotSkillDraw.PurchaseOrder(seed, index, 2000);
                    Assert.Greater(longer.Count, order.Count);
                    CollectionAssert.AreEqual(order, longer.GetRange(0, order.Count), "the order for fewer credits is a prefix of the order for more");
                    // It ends at the first purchase that does not fit: the next purchase of the longer order costs more than
                    // what is left.
                    Assert.Greater(SkillTree.Find(longer[order.Count]).Cost, BotSkillDraw.PurchaseOrderCredits - cost, "it stops where the credits stop");
                    var levels = new Dictionary<string, int>(StringComparer.Ordinal);
                    foreach (string id in longer)
                    {
                        SkillNode node = SkillTree.Find(id);
                        Assert.IsTrue(BotSkillDraw.BotMayBuy(node), id);
                        foreach (string required in node.Requires)
                            Assert.IsTrue(SkillTree.IsShared(SkillTree.Find(required).Skill) || SkillTree.LevelOf(required, levels) >= 1, id + " after " + required);
                        levels.TryGetValue(id, out int level);
                        levels[id] = level + 1;
                        Assert.LessOrEqual(levels[id], node.MaxLevel, id + ": never past its stop");
                    }
                    Assert.AreEqual(0, BotSkillDraw.PurchaseOrder(seed, index, 0).Count);
                    Assert.AreEqual(0, BotSkillDraw.PurchaseOrder(seed, index, -5).Count);
                }
            }
        }

        [Test]
        public void Bots_AHugeBudget_EndsQuickly_AtTheStopsThatRemain()
        {
            // A budget far above any campaign: the draw ends when every node a bot may buy is at its stop (NoStop for most),
            // in a few milliseconds, never past a stop, deterministic.
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int index = 1; index <= 3; index++)
            {
                Dictionary<string, int> plain = BotSkillDraw.Draw(5UL, index, 10000000);
                Dictionary<string, int> real = BotSkillDraw.Draw(5UL, index, 10000000, 1.0);
                CollectionAssert.AreEquivalent(plain, BotSkillDraw.Draw(5UL, index, 10000000), "deterministic");
                CollectionAssert.AreEquivalent(real, BotSkillDraw.Draw(5UL, index, 10000000, 1.0), "deterministic");
                foreach (Dictionary<string, int> levels in new[] { plain, real })
                {
                    foreach (SkillNode node in SkillTree.Nodes)
                    {
                        if (!BotSkillDraw.BotMayBuy(node)) Assert.AreEqual(0, SkillTree.LevelOf(node, levels), node.Id);
                        else Assert.AreEqual(node.MaxLevel, levels[node.Id], node.Id + ": at its stop, never past it");
                    }
                    Assert.IsNull(SkillTree.Resolve(levels).Validate());
                }
            }
            Assert.Less(watch.ElapsedMilliseconds, 5000, "measured about 0.2 s for these 12 draws outside Unity");
        }

        [Test]
        public void Bots_PlainDraw_NeverPastAStop_NeverShared_WithinTheBudget_Deterministic()
        {
            int[] credits = { 0, 3, 12, 45, 90, 138, 400, 2000 };
            int atStop = 0;
            for (ulong seed = 1; seed <= 40; seed++)
            {
                for (int index = 1; index <= 3; index++)
                {
                    foreach (int c in credits)
                    {
                        Dictionary<string, int> levels = BotSkillDraw.Draw(seed, index, c);
                        CollectionAssert.AreEquivalent(levels, BotSkillDraw.Draw(seed, index, c), "deterministic");
                        Assert.LessOrEqual(SkillTree.CostOf(levels), (int)(c * BotSkillDraw.MaxBudgetShare), "within the budget");
                        if (c == 0) Assert.AreEqual(0, levels.Count);
                        foreach (KeyValuePair<string, int> kv in levels)
                        {
                            SkillNode node = SkillTree.Find(kv.Key);
                            Assert.IsNotNull(node, kv.Key);
                            Assert.IsFalse(SkillTree.IsShared(node.Skill), "a bot never buys " + kv.Key);
                            Assert.Greater(kv.Value, 0, kv.Key);
                            Assert.LessOrEqual(kv.Value, node.MaxLevel, kv.Key + ": never past its stop");
                            if (kv.Value == node.MaxLevel && node.IsEvolving && node.HasStop) atStop++;
                            foreach (string required in node.Requires)
                                Assert.IsTrue(SkillTree.IsShared(SkillTree.Find(required).Skill) || SkillTree.LevelOf(required, levels) >= 1, kv.Key);
                        }
                        Assert.IsNull(SkillTree.Resolve(levels).Validate());
                    }
                }
            }
            Assert.Greater(atStop, 0, "a large budget reaches the stops that remain, and stops there");
        }

        [Test]
        public void Bots_UpToTheOldStops_TheOrderIsTheOneOfBefore()
        {
            // The order of before 2026-12-04, rebuilt with the old stops: the new order is the same purchase by purchase up
            // to the first purchase that would have passed an old stop (the draws are the same, a node at its old stop left
            // the candidates then, it stays one now).
            var oldStops = new Dictionary<string, int>
            {
                { "conduction", 10 }, { "awayspeed", 10 }, { "propagation", 11 }, { "propagation-rings", 4 }, { "spark", 12 },
                { "arc", 12 }, { "inheritance-1", 1 }, { "killspeed", 5 }, { "borderride", 8 }, { "killshield", 7 },
                { "coalescence", 10 }, { "selfcross-1", 1 }, { "lasso-1", 1 }, { "bridge", 5 }, { "severed-1", 1 },
            };
            int fullySame = 0, orders = 0;
            for (ulong seed = 1; seed <= 100; seed++)
            {
                for (int index = 1; index <= 3; index++)
                {
                    List<string> order = BotSkillDraw.PurchaseOrder(seed, index);
                    // Until a node reaches its old stop the candidates are the old ones: the same draws give the same
                    // purchases, that one included.
                    List<string> old = OldOrder(seed, index, oldStops);
                    int same = 0;
                    while (same < order.Count && same < old.Count && order[same] == old[same]) same++;
                    int expected = Math.Min(Math.Min(order.Count, old.Count), FirstAtOldStop(old, oldStops) + 1);
                    Assert.GreaterOrEqual(same, expected, "seed " + seed + " bot " + index);
                    if (FirstAtOldStop(old, oldStops) >= old.Count) CollectionAssert.AreEqual(old, order, "no old stop met: the same order");
                    if (same == order.Count && same == old.Count) fullySame++;
                    orders++;
                }
            }
            TestContext.WriteLine(fullySame + " of " + orders + " orders of 184 credits are the same as before");
            Assert.Greater(fullySame, 0, "an order that never meets a removed stop is the order of before");
        }

        /// <summary>
        /// The index of the purchase that first brings a node whose stop was removed or changed to its old stop (the
        /// candidates change after it); the order's length when none.
        /// </summary>
        private static int FirstAtOldStop(List<string> order, Dictionary<string, int> oldStops)
        {
            var levels = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int k = 0; k < order.Count; k++)
            {
                levels.TryGetValue(order[k], out int level);
                levels[order[k]] = level + 1;
                if (level + 1 >= oldStops[order[k]] && SkillTree.Find(order[k]).MaxLevel != oldStops[order[k]]) return k;
            }
            return order.Count;
        }

        /// <summary>The purchase order of before 2026-12-04 (the old stops), for PurchaseOrderCredits, as BotSkillDraw drew it then.</summary>
        private static List<string> OldOrder(ulong seed, int index, Dictionary<string, int> oldStops)
        {
            ulong mixed;
            unchecked { mixed = seed * 6364136223846793005UL + (ulong)(index + 1) * 1442695040888963407UL + 0x51C17UL; }
            var rng = new Rng(mixed);
            var favourite = (SkillBranch)rng.NextInt(4);
            rng.NextDouble();
            var order = new List<string>();
            var levels = new Dictionary<string, int>(StringComparer.Ordinal);
            int left = BotSkillDraw.PurchaseOrderCredits;
            while (true)
            {
                var candidates = new List<SkillNode>();
                double total = 0.0;
                foreach (SkillNode n in SkillTree.Nodes)
                {
                    if (!BotSkillDraw.BotMayBuy(n)) continue;
                    levels.TryGetValue(n.Id, out int level);
                    if (level >= oldStops[n.Id]) continue;
                    bool met = true;
                    foreach (string r in n.Requires)
                    {
                        if (SkillTree.IsShared(SkillTree.Find(r).Skill)) continue;
                        levels.TryGetValue(r, out int lr);
                        if (lr < 1) met = false;
                    }
                    if (!met) continue;
                    candidates.Add(n);
                    total += BotSkillDraw.Weight(n, favourite);
                }
                if (candidates.Count == 0) break;
                double pick = rng.NextDouble() * total;
                SkillNode chosen = candidates[candidates.Count - 1];
                foreach (SkillNode c in candidates)
                {
                    pick -= BotSkillDraw.Weight(c, favourite);
                    if (pick < 0.0)
                    {
                        chosen = c;
                        break;
                    }
                }
                if (chosen.Cost > left) break;
                levels.TryGetValue(chosen.Id, out int have);
                levels[chosen.Id] = have + 1;
                order.Add(chosen.Id);
                left -= chosen.Cost;
            }
            return order;
        }

        /// <summary>
        /// The share of bots that own the spark in a campaign round after that many conquests (the budget base is 3 credits
        /// per conquest, the round difficulty the automatic one, conquests / 45), over many seeds and bot indexes.
        /// </summary>
        private static double SparkShare(int conquests, out double meanCredits)
        {
            int withSpark = 0, bots = 0;
            long spent = 0;
            double d = conquests / 45.0;
            for (ulong seed = 1; seed <= 400; seed++)
            {
                for (int index = 1; index <= 3; index++)
                {
                    Dictionary<string, int> levels = BotSkillDraw.Draw(seed, index, SkillTree.CreditsPerWin * conquests, d);
                    if (SkillTree.LevelOf("spark", levels) > 0) withSpark++;
                    spent += SkillTree.CostOf(levels);
                    bots++;
                }
            }
            meanCredits = spent / (double)bots;
            return withSpark / (double)bots;
        }

        [Test]
        public void Bots_GetTheSparkMoreOftenAsTheCampaignGoesOn()
        {
            double five = SparkShare(5, out double c5), fifteen = SparkShare(15, out double c15), thirty = SparkShare(30, out double c30);
            TestContext.WriteLine("bots with the spark: " + (five * 100).ToString("0") + " % after 5 conquests (" + c5.ToString("0.0")
                                  + " credits spent), " + (fifteen * 100).ToString("0") + " % after 15 (" + c15.ToString("0.0") + "), "
                                  + (thirty * 100).ToString("0") + " % after 30 (" + c30.ToString("0.0") + ")");
            Assert.Greater(five, 0.1, "the draw can give the spark from the start");
            Assert.Greater(fifteen, five);
            Assert.GreaterOrEqual(thirty, fifteen);
            Assert.Greater(thirty, 0.7, "most bots of the late campaign survive a cut");
        }
    }
}
