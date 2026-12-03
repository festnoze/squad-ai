// Rule v2.8 (docs/CONTRACT.md section 37): the spark and the away speed are skills of the tree. EditMode checks of the
// Runtime side: the page's spark row is overridden by the tree, the skills text, the speed bound, the bonus level strips the
// away speed, and an instant death by cut reads correctly (results line, strings). No test writes PlayerPrefs.
using System.Reflection;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;

namespace PainterIO.Tests
{
    public class SkillRulesV28Tests
    {
        [Test]
        public void V28_TreeModeOverridesTheSparkRowOfThePage()
        {
            bool memoryOnly = SaveData.MemoryOnly;
            SaveData.MemoryOnly = true;
            bool treeOn = SkillProgress.TreeOn;
            double factor = PowerSettings.GetValue(PowerIds.SparkSpeed, PowerIds.Factor);
            try
            {
                Assert.IsTrue(PowerSettings.OverriddenByTree(PowerSettings.Get(PowerIds.SparkSpeed)));
                PowerSettings.SetValue(PowerIds.SparkSpeed, PowerIds.Factor, 2.5);

                SkillProgress.TreeOn = true;
                ResolvedPowers tree = PowerSettings.Resolve(false);
                Assert.IsTrue(tree.TreeMode);
                Assert.AreEqual(Tuning.SparkSpeedFactor, tree.SparkSpeedFactor, 1e-12, "the page's factor is ignored");
                Assert.AreEqual("skill-tree", tree.Key);

                SkillProgress.TreeOn = false;
                ResolvedPowers page = PowerSettings.Resolve(false);
                Assert.IsFalse(page.TreeMode);
                Assert.AreEqual(2.5, page.SparkSpeedFactor, 1e-9, "tree off: the page's factor for everyone");
            }
            finally
            {
                SkillProgress.TreeOn = treeOn;
                PowerSettings.SetValue(PowerIds.SparkSpeed, PowerIds.Factor, factor);
                SaveData.MemoryOnly = memoryOnly;
            }
        }

        [Test]
        public void V28_DescribeShowsTheSparkAndTheAwaySpeed()
        {
            string text = GameSession.Describe(new PlayerSkills { SparkSpeedFactor = 4.0, AwaySpeedFactor = 1.5 });
            StringAssert.Contains("spark=4", text);
            StringAssert.Contains("away=1.5", text);
            StringAssert.Contains("spark=1.5", GameSession.Describe(new PlayerSkills { SparkSpeedFactor = 1.5 }));
            Assert.AreEqual("none", GameSession.Describe(PlayerSkills.None), "no spark, no away speed: a classic tree player");
        }

        [Test]
        public void V28_TheLargestTreeSpeedProductFitsWithoutLoweringTheBorderRide()
        {
            // The tree's top levels: Conduction x1.5, away x1.8, kill speed cap 0.3, the Boost, border ride x3.
            var top = new PlayerSkills
            {
                HomeSpeedFactor = 1.5, AwaySpeedFactor = 1.8, KillSpeedBoostPerKill = 0.1, KillSpeedBoostCap = 0.3,
                BoostDuration = 8.0, BoostSpawnInterval = 30.0, BorderRideFactor = 3.0, SparkSpeedFactor = 1.5,
            };
            double product = top.MaxOwnSpeedFactor * TraitDefaults.BoostSpeedFactor * top.BorderRideFactor;
            Assert.AreEqual(1.8 * 1.3 * 1.3 * 3.0, product, 1e-12, "away and Conduction never multiply");
            Assert.That(product, Is.LessThan(PowerSettings.MaxSpeedProduct));
            var lineup = new[] { top.Clone(), top.Clone() };
            new ResolvedPowers().CapSpeedFor(lineup);
            Assert.AreEqual(3.0, lineup[0].BorderRideFactor, "nothing to lower");

            // A faster away speed would be capped like the border ride always was.
            var faster = new[] { new PlayerSkills { AwaySpeedFactor = 2.5, KillSpeedBoostCap = 0.3, BoostDuration = 8.0, BorderRideFactor = 3.0 } };
            new ResolvedPowers().CapSpeedFor(faster);
            Assert.That(faster[0].MaxOwnSpeedFactor * TraitDefaults.BoostSpeedFactor * faster[0].BorderRideFactor,
                        Is.LessThanOrEqualTo(PowerSettings.MaxSpeedProduct + 1e-9));

            // The Simulation accepts the top lineup at the game's tick rate (HeadGrace check).
            var config = new SimConfig { TickRate = Tuning.TickRate, BorderRide = BorderRideRule.On, Skills = lineup };
            Assert.DoesNotThrow(() => new Simulation(config, new IController[] { new ConstantHeadingController(0.0), new ConstantHeadingController(0.0) },
                                                     new SimSetup { StartPositions = new[] { new Vec2d(-10, 0), new Vec2d(10, 0) } }));
        }

        [Test]
        public void V28_TheBonusLevelStripsTheAwaySpeed()
        {
            MethodInfo strip = typeof(BonusLevelSession).GetMethod("StripSpeedSkills", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(strip);
            var s = new PlayerSkills { AwaySpeedFactor = 1.8, HomeSpeedFactor = 1.3, SparkSpeedFactor = 2.0 };
            strip.Invoke(null, new object[] { s });
            Assert.AreEqual(1.0, s.AwaySpeedFactor);
            Assert.AreEqual(1.0, s.MaxOwnSpeedFactor);
            Assert.AreEqual(2.0, s.SparkSpeedFactor, "the spark does not move the pawn: kept");
        }

        [Test]
        public void V28_AnInstantDeathByCutReadsInTheResults()
        {
            foreach (int lang in new[] { Strings.French, Strings.English })
            {
                foreach (string key in new[] { "results.trail_cut", "results.trail_cut_unknown", "toast.cut_kill" })
                    Assert.IsTrue(Strings.Has(key, lang), key + ", language " + lang);
            }
            Assert.AreEqual("Ton trait a été coupé par {0}.", Strings.Get("results.trail_cut", Strings.French));
            Assert.AreEqual("Your trail was cut by {0}.", Strings.Get("results.trail_cut", Strings.English));
            Assert.AreEqual("Ton trait a été coupé.", Strings.Get("results.trail_cut_unknown", Strings.French));
            Assert.AreEqual("Your trail was cut.", Strings.Get("results.trail_cut_unknown", Strings.English));

            int lang0 = Strings.Language;
            string attacker = Strings.PlayerName(2, -1);
            ResultsScreen.BuildLines(new HumanOutcome { Cause = EliminationCause.TrailCut, Attacker = 2 }, out string cause, out string why);
            Assert.AreEqual(Strings.FormatIn(lang0, "results.trail_cut", attacker), cause);
            Assert.IsNull(why);
            ResultsScreen.BuildLines(new HumanOutcome { Cause = EliminationCause.TrailCut, Attacker = -1 }, out cause, out why);
            Assert.AreEqual(Strings.Get("results.trail_cut_unknown", lang0), cause);
        }
    }
}
