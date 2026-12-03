// Rule v2.4 (docs/skills/SKILLS_CONTRACT.md): with the skill tree on, the severed domain and the bridge band are
// skills of the tree, so their rows of the skills page are ignored: the round keeps the base behaviour.
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;

namespace PainterIO.Tests
{
    public class SkillRulesV24Tests
    {
        [Test]
        public void V24_TreeModeIgnoresTheSeveredAndBridgeRowsOfThePage()
        {
            bool memoryOnly = SaveData.MemoryOnly;
            SaveData.MemoryOnly = true;
            bool treeOn = SkillProgress.TreeOn;
            int choice = PowerSettings.GetChoice(PowerIds.SeveredDomain);
            double half = PowerSettings.GetValue(PowerIds.BridgeBand, PowerIds.HalfWidth);
            try
            {
                Assert.IsTrue(PowerSettings.OverriddenByTree(PowerSettings.Get(PowerIds.SeveredDomain)));
                Assert.IsTrue(PowerSettings.OverriddenByTree(PowerSettings.Get(PowerIds.BridgeBand)));
                Assert.IsTrue(PowerSettings.OverriddenByTree(PowerSettings.Get(PowerIds.SparkSpeed)), "rule v2.8: the spark is a skill of the tree");
                PowerSettings.SetChoice(PowerIds.SeveredDomain, 1);   // "Au preneur"
                PowerSettings.SetValue(PowerIds.BridgeBand, PowerIds.HalfWidth, 0.8);

                SkillProgress.TreeOn = true;
                ResolvedPowers tree = PowerSettings.Resolve(false);
                Assert.IsTrue(tree.TreeMode);
                Assert.AreEqual(SeveredDomainRule.Neutral, tree.Severed, "the page's choice is ignored");
                Assert.AreEqual(TraitDefaults.KillInheritanceBandHalfWidth, tree.BridgeBandHalfWidth, 1e-12);

                SkillProgress.TreeOn = false;
                ResolvedPowers page = PowerSettings.Resolve(false);
                Assert.IsFalse(page.TreeMode);
                Assert.AreEqual(SeveredDomainRule.Capturer, page.Severed, "tree off: the page's choice");
                Assert.AreEqual(0.8, page.BridgeBandHalfWidth, 1e-9);
            }
            finally
            {
                SkillProgress.TreeOn = treeOn;
                PowerSettings.SetChoice(PowerIds.SeveredDomain, choice);
                PowerSettings.SetValue(PowerIds.BridgeBand, PowerIds.HalfWidth, half);
                SaveData.MemoryOnly = memoryOnly;
            }
        }
    }
}
