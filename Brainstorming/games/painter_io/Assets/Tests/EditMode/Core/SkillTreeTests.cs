// The skill tree table (docs/skills/SKILLS_CONTRACT.md section 2, Assets/Scripts/Core/Skills/SkillTree.cs): the compact
// tree of 2026-12-03 (Coalescence in a branch of its own, SkillBranch.Consolidation, the first Propagation level needs
// nothing) and rule v2.8 (the Spark and Away speed lines, the Tactics branch to the left of the core with the four nodes
// that were the two short lines of Expansion). Pure NUnit + PainterIO.Core (no UnityEngine), NUnit 3.5 features only.
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;

namespace PainterIO.Tests
{
    public class SkillTreeTests
    {
        [Test]
        public void SkillTree_Totals()
        {
            Assert.AreEqual(41, SkillTree.Nodes.Count, "rule v2.8: 34 + 4 spark + 3 away speed");
            Assert.AreEqual(194, SkillTree.TotalCost, "157 + 21 (spark) + 16 (away speed)");
            var ids = new HashSet<string>();
            foreach (SkillNode node in SkillTree.Nodes) Assert.IsTrue(ids.Add(node.Id), "unique id " + node.Id);
            var perBranch = new int[SkillTree.BranchCount];
            foreach (SkillNode node in SkillTree.Nodes) perBranch[(int)node.Branch] += node.Cost;
            CollectionAssert.AreEqual(new[] { 60, 46, 40, 24, 3, 21 }, perBranch, "credits per branch");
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
            Assert.AreEqual(6, SkillTree.BranchCount);
            Assert.AreEqual(19, (int)SkillParam.BombSpawnInterval);
            Assert.AreEqual(20, (int)SkillParam.SparkSpeedFactor, "appended after the bomb");
            Assert.AreEqual(21, (int)SkillParam.AwaySpeedFactor);
        }

        [Test]
        public void Coalescence_IsTheOnlyNodeOfItsOwnBranch_AndARoot()
        {
            SkillNode coalescence = SkillTree.Find("coalescence-1");
            Assert.IsNotNull(coalescence);
            Assert.AreEqual(SkillBranch.Consolidation, coalescence.Branch);
            Assert.AreEqual(SkillIds.Coalescence, coalescence.Skill);
            Assert.AreEqual(3, coalescence.Cost);
            Assert.AreEqual(0, coalescence.Requires.Count, "a root of its branch");
            Assert.IsTrue(coalescence.BotUsable, "bots can still draw Coalescence");
            int inBranch = 0;
            foreach (SkillNode node in SkillTree.Nodes)
            {
                if (node.Branch == SkillBranch.Consolidation) inBranch++;
                foreach (string required in node.Requires)
                    Assert.AreNotEqual("coalescence-1", required, node.Id + " does not need Coalescence");
            }
            Assert.AreEqual(1, inBranch);
            Assert.IsTrue(SkillTree.PrerequisitesMet(coalescence, new HashSet<string>()));
            Assert.AreEqual(8.0, SkillTree.Resolve(new HashSet<string> { "coalescence-1" }).CoalescenceMaxHoleArea, 0.0);
        }

        [Test]
        public void Expansion_HoldsPropagationAndTheSpark()
        {
            var skills = new HashSet<string>();
            foreach (SkillNode node in SkillTree.Nodes)
                if (node.Branch == SkillBranch.Expansion) skills.Add(node.Skill);
            CollectionAssert.AreEquivalent(new[] { SkillIds.Propagation, SkillIds.Spark }, skills);

            SkillNode first = SkillTree.Find("propagation-1");
            Assert.AreEqual(0, first.Requires.Count, "a root, buyable without Coalescence");
            string[] chain = { "propagation-1", "propagation-2", "propagation-3", "propagation-rings-2" };
            int[] costs = { 5, 5, 6, 9 };
            for (int k = 0; k < chain.Length; k++)
            {
                SkillNode node = SkillTree.Find(chain[k]);
                Assert.AreEqual(costs[k], node.Cost, chain[k]);
                if (k > 0) CollectionAssert.AreEqual(new[] { chain[k - 1] }, node.Requires, chain[k]);
            }
            PlayerSkills s = SkillTree.Resolve(new HashSet<string> { "propagation-1" });
            Assert.IsTrue(s.HasPropagation);
            Assert.IsFalse(s.HasCoalescence);
        }

        [Test]
        public void Spark_FourLevels_FromFourTimesTheSpeedDownToOneAndAHalf()
        {
            string[] chain = { "spark-1", "spark-2", "spark-3", "spark-4" };
            int[] costs = { 2, 4, 6, 9 };
            double[] factors = { 4.0, 3.0, 2.0, 1.5 };
            var owned = new HashSet<string>();
            Assert.IsFalse(SkillTree.Resolve(owned).HasSpark, "by default no spark: a cut trail eliminates at once (tree mode)");
            Assert.AreEqual(0.0, SkillTree.Resolve(owned).SparkSpeedFactor, 0.0);
            for (int k = 0; k < chain.Length; k++)
            {
                SkillNode node = SkillTree.Find(chain[k]);
                Assert.IsNotNull(node, chain[k]);
                Assert.AreEqual(SkillBranch.Expansion, node.Branch);
                Assert.AreEqual(SkillIds.Spark, node.Skill);
                Assert.AreEqual(k + 1, node.Level);
                Assert.AreEqual(costs[k], node.Cost, chain[k]);
                Assert.IsTrue(node.BotUsable, "bots draw the spark like the human buys it");
                if (k == 0) Assert.AreEqual(0, node.Requires.Count, "spark-1 is a root");
                else CollectionAssert.AreEqual(new[] { chain[k - 1] }, node.Requires, chain[k]);
                Assert.IsTrue(SkillTree.PrerequisitesMet(node, owned), chain[k] + " after the levels before it");
                owned.Add(chain[k]);
                PlayerSkills s = SkillTree.Resolve(owned);
                Assert.IsTrue(s.HasSpark);
                Assert.AreEqual(factors[k], s.SparkSpeedFactor, 0.0, "the highest owned level wins");
                Assert.IsNull(s.Validate());
            }
            Assert.AreEqual(4, SkillTree.LevelOf(SkillIds.Spark, owned));
            Assert.AreEqual(21, SkillTree.CostOf(owned));
            Assert.IsFalse(SkillTree.IsShared(SkillIds.Spark), "each participant has its own spark");
        }

        [Test]
        public void AwaySpeed_ThreeLevels_DearerAndStronger()
        {
            string[] chain = { "awayspeed-1", "awayspeed-2", "awayspeed-3" };
            int[] costs = { 3, 5, 8 };
            double[] factors = { 1.2, 1.5, 1.8 };
            var owned = new HashSet<string>();
            Assert.AreEqual(1.0, SkillTree.Resolve(owned).AwaySpeedFactor, 0.0, "no bonus by default");
            for (int k = 0; k < chain.Length; k++)
            {
                SkillNode node = SkillTree.Find(chain[k]);
                Assert.IsNotNull(node, chain[k]);
                Assert.AreEqual(SkillBranch.Mobility, node.Branch);
                Assert.AreEqual(SkillIds.AwaySpeed, node.Skill);
                Assert.AreEqual(costs[k], node.Cost, chain[k]);
                if (k == 0) Assert.AreEqual(0, node.Requires.Count, "awayspeed-1 is a root");
                else CollectionAssert.AreEqual(new[] { chain[k - 1] }, node.Requires, chain[k]);
                owned.Add(chain[k]);
                PlayerSkills s = SkillTree.Resolve(owned);
                Assert.IsTrue(s.HasAwaySpeed);
                Assert.AreEqual(factors[k], s.AwaySpeedFactor, 0.0);
                Assert.AreEqual(1.0, s.HomeSpeedFactor, 0.0, "Conduction is the speed at home, untouched");
                Assert.IsNull(s.Validate());
            }
            // Dearer than Conduction (3, 4, 6 for x1.15 .. x1.50 at home) for each level.
            Assert.Greater(SkillTree.Find("awayspeed-3").Cost, SkillTree.Find("conduction-3").Cost);
        }

        [Test]
        public void Tactics_HoldsTheFourMovedNodes_Unchanged()
        {
            var expected = new Dictionary<string, (string skill, int cost, string[] requires)>
            {
                { "selfcross-1", (SkillIds.SelfCross, 3, new string[0]) },
                { "lasso-1", (SkillIds.Lasso, 7, new[] { "selfcross-1" }) },
                { "bridge-1", (SkillIds.BridgeBand, 4, new string[0]) },
                { "severed-1", (SkillIds.SeveredDomain, 7, new[] { "bridge-1" }) },
            };
            int inBranch = 0;
            foreach (SkillNode node in SkillTree.Nodes)
                if (node.Branch == SkillBranch.Tactics) inBranch++;
            Assert.AreEqual(4, inBranch);
            foreach (KeyValuePair<string, (string skill, int cost, string[] requires)> kv in expected)
            {
                SkillNode node = SkillTree.Find(kv.Key);
                Assert.AreEqual(SkillBranch.Tactics, node.Branch, kv.Key);
                Assert.AreEqual(kv.Value.skill, node.Skill, kv.Key);
                Assert.AreEqual(kv.Value.cost, node.Cost, kv.Key);
                CollectionAssert.AreEqual(kv.Value.requires, node.Requires, kv.Key);
            }
            PlayerSkills s = SkillTree.Resolve(new HashSet<string>(expected.Keys));
            Assert.IsTrue(s.HasLasso);
            Assert.IsTrue(s.SeveredCapture);
            Assert.AreEqual(1.0, s.BridgeHalfWidth, 0.0);
        }

        [Test]
        public void EveryRequirementExists_AndComesFirstInTheTable()
        {
            var seen = new HashSet<string>();
            int roots = 0;
            foreach (SkillNode node in SkillTree.Nodes)
            {
                foreach (string required in node.Requires) Assert.IsTrue(seen.Contains(required), node.Id + " needs " + required);
                if (node.Requires.Count == 0) roots++;
                seen.Add(node.Id);
            }
            Assert.AreEqual(11, roots, "purchasable from the start: conduction, bomb, away speed, propagation, spark, arc, borderride, shield, coalescence, selfcross, bridge");
        }

        [Test]
        public void SavedOwnership_StaysValid()
        {
            // Every set that was valid before (ids, requirements and costs of the old nodes unchanged, the requirements
            // only got looser) stays valid: the sanitizing of the runtime removes nothing.
            var owned = new HashSet<string>
            {
                "coalescence-1", "propagation-1", "propagation-2", "propagation-3", "propagation-rings-2",
                "selfcross-1", "lasso-1", "bridge-1", "severed-1", "conduction-1", "boost-1",
            };
            foreach (string id in owned) Assert.IsTrue(SkillTree.PrerequisitesMet(SkillTree.Find(id), owned), id);
            owned.Remove("coalescence-1");
            foreach (string id in owned) Assert.IsTrue(SkillTree.PrerequisitesMet(SkillTree.Find(id), owned), id);
        }

        [Test]
        public void Bots_DrawEveryLine_AndFavourTheOldExpansionNodesWithExpansion()
        {
            int usable = 0;
            foreach (SkillNode node in SkillTree.Nodes)
                if (node.BotUsable && !SkillTree.IsShared(node.Skill)) usable++;
            Assert.AreEqual(BotSkillDraw.FavouriteWeight, BotSkillDraw.Weight(SkillTree.Find("selfcross-1"), SkillBranch.Expansion), "Tactics counts as Expansion");
            Assert.AreEqual(BotSkillDraw.FavouriteWeight, BotSkillDraw.Weight(SkillTree.Find("coalescence-1"), SkillBranch.Expansion), "Consolidation counts as Expansion");
            Assert.AreEqual(BotSkillDraw.FavouriteWeight, BotSkillDraw.Weight(SkillTree.Find("spark-1"), SkillBranch.Expansion));
            Assert.AreEqual(BotSkillDraw.FavouriteWeight, BotSkillDraw.Weight(SkillTree.Find("awayspeed-1"), SkillBranch.Mobility));
            Assert.AreEqual(1.0, BotSkillDraw.Weight(SkillTree.Find("selfcross-1"), SkillBranch.Clash));
            double sumFavourite = 0.0, sumOther = 0.0;
            int favourite = 0, other = 0;
            for (ulong seed = 1; seed <= 200; seed++)
            {
                for (int index = 1; index <= 3; index++)
                {
                    List<string> order = BotSkillDraw.PurchaseOrder(seed, index);
                    Assert.AreEqual(usable, order.Count, "every node a bot may own");
                    foreach (string id in new[] { "coalescence-1", "spark-1", "spark-4", "awayspeed-3", "lasso-1", "severed-1" })
                        Assert.GreaterOrEqual(order.IndexOf(id), 0, id);
                    SkillBranch fav = BotSkillDraw.FavouriteBranch(seed, index);
                    Assert.Less((int)fav, 4, "the favourite is one of the four corner branches");
                    int at = order.IndexOf("selfcross-1");
                    if (fav == SkillBranch.Expansion)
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
                    List<string> owned = BotSkillDraw.Draw(seed, index, SkillTree.CreditsPerWin * conquests, d);
                    if (owned.Contains("spark-1")) withSpark++;
                    spent += SkillTree.CostOf(owned);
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
