// Rule v2.13 (evolving skills, docs/skills/EVOLVING_SKILLS.md section 5): the human's levels in SkillProgress. Buying
// raises a level for the same cost each time up to the safety stop; a refund from a node gives back ONE level, and taking
// a node back to level 0 also refunds what needs it; the global refund gives everything back; credits spent = the sum of
// level x cost; the save holds "nodeId:level" entries and a save of the old format (node ids) converts on load and is
// written back in the new format.
// Every test runs on test storage keys only (campaign, skills, bonus level) with SaveData.MemoryOnly on: the player's real
// save is never read nor written. The keys are switched BEFORE any campaign change, because EuropeProgress.Changed makes
// SkillProgress and BonusLevelProgress save under their current key.
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;

namespace PainterIO.Tests
{
    public sealed class SkillProgressLevelsTests
    {
        private const string CampaignKey = "pio.europe.progress.skilllevels-test";
        private const string SkillsKey = "pio.skills.owned.skilllevels-test";
        private const string BonusKey = "pio.bonuslevel.skilllevels-test";

        private string previousCampaignKey;
        private string previousSkillsKey;
        private string previousBonusKey;
        private bool previousMemoryOnly;

        [SetUp]
        public void SetUp()
        {
            previousMemoryOnly = SaveData.MemoryOnly;
            previousCampaignKey = EuropeProgress.StorageKey;
            previousSkillsKey = SkillProgress.StorageKey;
            previousBonusKey = BonusLevelProgress.StorageKey;
            SaveData.MemoryOnly = true;
            DeleteTestKeys();
            BonusLevelProgress.StorageKey = BonusKey;
            SkillProgress.StorageKey = SkillsKey;
            EuropeProgress.StorageKey = CampaignKey;
            EuropeProgress.ResetProgress();
            BonusLevelProgress.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            // Setting a StorageKey raises no event and only drops the cache: the real save reloads lazily, unwritten.
            EuropeProgress.StorageKey = previousCampaignKey;
            SkillProgress.StorageKey = previousSkillsKey;
            BonusLevelProgress.StorageKey = previousBonusKey;
            DeleteTestKeys();
            SaveData.MemoryOnly = previousMemoryOnly;
        }

        private static void DeleteTestKeys()
        {
            PlayerPrefs.DeleteKey(CampaignKey);
            PlayerPrefs.DeleteKey(SkillsKey);
            PlayerPrefs.DeleteKey(SkillsKey + ".bonus");
            PlayerPrefs.DeleteKey(BonusKey);
        }

        /// <summary>Conquers that many countries (the first playable one each time): CreditsPerWin credits each.</summary>
        private static void Conquer(int count)
        {
            int before = EuropeProgress.Current.WonCount;
            for (int k = 0; k < count; k++)
            {
                List<string> pool = EuropeProgress.Current.PlayablePool();
                Assert.That(pool.Count, Is.GreaterThan(0), "a country to conquer");
                EuropeProgress.RecordWin(pool[0]);
            }
            Assert.That(SkillProgress.CreditsEarned, Is.EqualTo((before + count) * SkillTree.CreditsPerWin));
        }

        /// <summary>Drops the cached levels: the next read loads PlayerPrefs (and converts an old save).</summary>
        private static void Reload() => SkillProgress.StorageKey = SkillsKey;

        private static SkillNode N(string id) => SkillTree.Find(id);

        [Test]
        public void Buy_RaisesTheLevel_ForTheSameCost_UpToTheSafetyStop()
        {
            Conquer(11);   // 33 credits
            SkillNode conduction = N("conduction");
            Assert.That(SkillProgress.StateOf(conduction), Is.EqualTo(SkillState.Available));
            for (int level = 1; level <= conduction.MaxLevel; level++)
            {
                Assert.That(SkillProgress.CanBuy(conduction), Is.True, "level " + level);
                Assert.That(SkillProgress.Buy(conduction), Is.True, "level " + level);
                Assert.That(SkillProgress.LevelOf(conduction), Is.EqualTo(level));
                Assert.That(SkillProgress.StateOf(conduction), Is.EqualTo(SkillState.Owned));
                Assert.That(SkillProgress.CreditsSpent, Is.EqualTo(level * conduction.Cost), "every level costs the price of the first");
            }
            Assert.That(SkillProgress.IsAtStop(conduction), Is.True);
            Assert.That(SkillProgress.CanBuy(conduction), Is.False, "never past the safety stop");
            Assert.That(SkillProgress.Buy(conduction), Is.False);
            Assert.That(SkillProgress.LevelOf(conduction), Is.EqualTo(10));
            Assert.That(SkillProgress.Credits, Is.EqualTo(3));
            Assert.That(SkillProgress.HumanSkills().HomeSpeedFactor, Is.EqualTo(3.0).Within(1e-9));
            Assert.That(PlayerPrefs.GetString(SkillsKey, ""), Is.EqualTo("conduction:10"), "saved at once, in the level format");

            // A unique node is bought once; an evolving node behind a prerequisite waits for level 1 of it.
            SkillNode selfcross = N("selfcross-1");
            Assert.That(SkillProgress.Buy(selfcross), Is.True);
            Assert.That(SkillProgress.CanBuy(selfcross), Is.False, "a unique node is bought once");
            Assert.That(SkillProgress.StateOf(N("propagation-rings")), Is.EqualTo(SkillState.Locked));
            Reload();
            Assert.That(SkillProgress.LevelOf("conduction"), Is.EqualTo(10), "kept on load");
            Assert.That(SkillProgress.Owns("selfcross-1"), Is.True);
        }

        [Test]
        public void BuyAgain_IsLimitedByTheCredits()
        {
            Conquer(2);   // 6 credits
            SkillNode spark = N("spark");
            Assert.That(SkillProgress.Buy(spark), Is.True);
            Assert.That(SkillProgress.Buy(spark), Is.True);
            Assert.That(SkillProgress.Buy(spark), Is.True);
            Assert.That(SkillProgress.Credits, Is.EqualTo(0));
            Assert.That(SkillProgress.CanBuy(spark), Is.False, "no credit left for level 4");
            Assert.That(SkillProgress.StateOf(spark), Is.EqualTo(SkillState.Owned));
            Assert.That(SkillProgress.HumanSkills().SparkSpeedFactor, Is.EqualTo(2.0).Within(1e-9), "1 + 3 / 3");
        }

        [Test]
        public void RefundFromANode_GivesBackOneLevel_AndAtZeroWhatNeedsIt()
        {
            Conquer(10);   // 30 credits
            SkillNode arc = N("arc"), inheritance = N("inheritance-1"), killspeed = N("killspeed"), borderride = N("borderride");
            foreach (SkillNode node in new[] { arc, arc, inheritance, killspeed, killspeed, borderride }) Assert.That(SkillProgress.Buy(node), Is.True, node.Id);
            int spent = 2 * 3 + 7 + 2 * 4 + 3;
            Assert.That(SkillProgress.CreditsSpent, Is.EqualTo(spent));

            // Arc at level 2: one level back, nothing loses its prerequisite.
            CollectionAssert.AreEqual(new[] { arc }, SkillProgress.RefundSet(arc));
            Assert.That(SkillProgress.RefundValue(arc), Is.EqualTo(arc.Cost));
            Assert.That(SkillProgress.Refund(arc), Is.EqualTo(arc.Cost));
            Assert.That(SkillProgress.LevelOf(arc), Is.EqualTo(1));
            Assert.That(SkillProgress.LevelOf(killspeed), Is.EqualTo(2));
            Assert.That(SkillProgress.CreditsSpent, Is.EqualTo(spent - arc.Cost));
            Assert.That(PlayerPrefs.GetString(SkillsKey, ""), Is.EqualTo("arc:1,borderride:1,inheritance-1:1,killspeed:2"), "saved at once");

            // Kill speed at level 2: one level back.
            Assert.That(SkillProgress.Refund(killspeed), Is.EqualTo(killspeed.Cost));
            Assert.That(SkillProgress.LevelOf(killspeed), Is.EqualTo(1));
            Assert.That(SkillProgress.Buy(killspeed), Is.True);

            // Arc at level 1: back to 0, and the inheritance and the kill speed (every level) go with it, in table order.
            CollectionAssert.AreEqual(new[] { arc, inheritance, killspeed }, SkillProgress.RefundSet(arc));
            Assert.That(SkillProgress.RefundCredits(arc, arc), Is.EqualTo(arc.Cost), "one level of the node itself");
            Assert.That(SkillProgress.RefundCredits(killspeed, arc), Is.EqualTo(2 * killspeed.Cost), "every level of a node that goes with it");
            int value = arc.Cost + inheritance.Cost + 2 * killspeed.Cost;
            Assert.That(SkillProgress.RefundValue(arc), Is.EqualTo(value));
            Assert.That(SkillProgress.Refund(arc), Is.EqualTo(value));
            Assert.That(SkillProgress.LevelOf(arc), Is.EqualTo(0));
            Assert.That(SkillProgress.LevelOf(inheritance), Is.EqualTo(0));
            Assert.That(SkillProgress.LevelOf(killspeed), Is.EqualTo(0));
            Assert.That(SkillProgress.LevelOf(borderride), Is.EqualTo(1), "a node of another line stays");
            Assert.That(SkillProgress.CreditsSpent, Is.EqualTo(borderride.Cost));

            // Nothing to refund on a node not owned.
            Assert.That(SkillProgress.RefundSet(arc), Is.Empty);
            Assert.That(SkillProgress.Refund(arc), Is.EqualTo(0));
        }

        [Test]
        public void GlobalRefund_GivesEverythingBack()
        {
            Conquer(6);   // 18 credits
            foreach (string id in new[] { "bonus", "bonus", "boost-duration", "coalescence" }) Assert.That(SkillProgress.Buy(N(id)), Is.True, id);
            Assert.That(SkillProgress.CreditsSpent, Is.EqualTo(18));
            Assert.That(SkillProgress.BotCredits, Is.EqualTo(18 - 15), "the bot budget leaves out the shared bonus levels (2 x 6 + 3)");
            SkillProgress.Refund();
            Assert.That(SkillProgress.NodeLevels, Is.Empty);
            Assert.That(SkillProgress.Credits, Is.EqualTo(18));
            Assert.That(PlayerPrefs.GetString(SkillsKey, "x"), Is.EqualTo(""));
        }

        [Test]
        public void OldSave_ConvertsOnLoad_AndIsWrittenBackInTheNewFormat()
        {
            Conquer(7);   // 21 credits; the old save below cost 19 then (boost-1 is the older name of bonus-1), 20 now
            PlayerPrefs.SetString(SkillsKey, "conduction-1,conduction-2,spark-1,bonus-1,bonus-rate-2,boost-1,junk-3");
            Reload();
            Assert.That(SkillProgress.LevelOf("conduction"), Is.EqualTo(2));
            Assert.That(SkillProgress.LevelOf("spark"), Is.EqualTo(1));
            Assert.That(SkillProgress.LevelOf("bonus"), Is.EqualTo(2));
            Assert.That(SkillProgress.NodeLevels.Count, Is.EqualTo(3), "an unknown id is dropped");
            Assert.That(SkillProgress.CreditsSpent, Is.EqualTo(2 * 3 + 2 + 2 * 6));
            Assert.That(SkillProgress.Credits, Is.EqualTo(1));
            Assert.That(PlayerPrefs.GetString(SkillsKey, ""), Is.EqualTo("bonus:2,conduction:2,spark:1"), "written back in the new format");
            Reload();
            Assert.That(SkillProgress.LevelOf("bonus"), Is.EqualTo(2), "the new format reloads as it is");

            // A larger save of a late campaign (the whole old tree converts in Core: SkillTreeTests).
            SkillProgress.Refund();
            Conquer(17);   // 72 credits in all; the save below cost 70 then, 56 now
            PlayerPrefs.SetString(SkillsKey, "propagation-1,propagation-2,propagation-3,propagation-rings-2,arc-1,inheritance-1,killspeed-1,"
                                             + "spark-1,spark-2,spark-3,spark-4,selfcross-1,lasso-1");
            Reload();
            Assert.That(SkillProgress.LevelOf("propagation"), Is.EqualTo(3));
            Assert.That(SkillProgress.LevelOf("propagation-rings"), Is.EqualTo(1));
            Assert.That(SkillProgress.LevelOf("spark"), Is.EqualTo(4));
            Assert.That(SkillProgress.LevelOf("killspeed"), Is.EqualTo(1));
            Assert.That(SkillProgress.LevelOf("lasso-1"), Is.EqualTo(1));
            Assert.That(SkillProgress.CreditsSpent, Is.EqualTo(3 * 5 + 9 + 3 + 7 + 4 + 4 * 2 + 3 + 7));
            Assert.That(SkillProgress.Credits, Is.EqualTo(72 - 56), "the 14 credits the conversion saves come back as free credits");
            Assert.That(SkillProgress.HumanSkills().Validate(), Is.Null);
        }

        [Test]
        public void OldSave_ThatFittedTheCredits_StillFits_TheBonusLevelThatCostsMoreIsLowered()
        {
            // The old bonus-rate-2 cost 4 credits, a level of "bonus" costs 6: 10 credits then, 12 now.
            Conquer(3);   // 9 credits
            BonusLevelProgress.SetCoins(BonusLevelRules.CoinsPerCredit);
            Assert.That(BonusLevelProgress.Buy(BonusOffer.Credit), Is.True);   // + 1: 10 credits, what the old save spent
            PlayerPrefs.SetString(SkillsKey, "bonus-1,bonus-rate-2");
            Reload();
            Assert.That(SkillProgress.LevelOf("bonus"), Is.EqualTo(1), "lowered by one level instead of losing everything");
            Assert.That(SkillProgress.Credits, Is.EqualTo(4));

            // With enough credits (22) nothing is lowered.
            SkillProgress.Refund();
            Conquer(4);
            PlayerPrefs.SetString(SkillsKey, "bonus-1,bonus-rate-2");
            Reload();
            Assert.That(SkillProgress.LevelOf("bonus"), Is.EqualTo(2));
        }

        [Test]
        public void OldSave_ThatDidNotFitTheCredits_IsDropped_AsBefore()
        {
            Conquer(1);   // 3 credits; the old save below cost 7
            PlayerPrefs.SetString(SkillsKey, "conduction-1,conduction-2");
            Reload();
            Assert.That(SkillProgress.NodeLevels, Is.Empty, "the campaign was reset: every level is dropped");
            Assert.That(SkillProgress.Credits, Is.EqualTo(3));
        }

        [Test]
        public void NewSave_UnknownIdsDropped_LevelsClampedToTheStop_MissingPrerequisitesDropped()
        {
            Conquer(25);   // 75 credits
            PlayerPrefs.SetString(SkillsKey, "conduction:14,lasso-1:3,selfcross-1:1,spark:13,unknown:2,arc:x,killspeed:2,bad");
            Reload();
            Assert.That(SkillProgress.LevelOf("conduction"), Is.EqualTo(10), "above the safety stop counts as the stop");
            Assert.That(SkillProgress.LevelOf("selfcross-1"), Is.EqualTo(1));
            Assert.That(SkillProgress.LevelOf("lasso-1"), Is.EqualTo(1), "a unique node is level 1 at most");
            Assert.That(SkillProgress.LevelOf("spark"), Is.EqualTo(13), "no safety stop since 2026-12-04: above its old stop (12)");
            Assert.That(SkillProgress.LevelOf("killspeed"), Is.EqualTo(0), "its prerequisite (the inheritance) is missing");
            Assert.That(SkillProgress.LevelOf("arc"), Is.EqualTo(0));
            Assert.That(SkillProgress.NodeLevels.Count, Is.EqualTo(4));
            Assert.That(SkillProgress.CreditsSpent, Is.EqualTo(10 * 3 + 7 + 3 + 13 * 2));
            Assert.That(SkillProgress.CanBuy(SkillTree.Find("spark")), Is.True, "and it can still be raised");
        }

        [Test]
        public void NewSave_AHugeLevel_ClampsToTheTechnicalCeiling_ThenToTheCredits()
        {
            // A node without a safety stop: a corrupted level counts as SkillTree.NoStop, whose cost no campaign can pay,
            // so the sanitizing drops the levels (as for any save that costs more than the credits).
            Conquer(40);   // 120 credits
            PlayerPrefs.SetString(SkillsKey, "spark:2147483647,selfcross-1:1");
            Reload();
            Assert.That(SkillProgress.CreditsSpent, Is.EqualTo(0), "999 spark levels cost 1998 credits: dropped");
            Assert.That(SkillProgress.NodeLevels.Count, Is.EqualTo(0));
            PlayerPrefs.SetString(SkillsKey, "spark:50,selfcross-1:1");
            Reload();
            Assert.That(SkillProgress.LevelOf("spark"), Is.EqualTo(50), "a high level the credits pay is kept");
            Assert.That(SkillProgress.CreditsSpent, Is.EqualTo(50 * 2 + 3));
            Assert.That(SkillProgress.HumanSkills().SparkSpeedFactor, Is.EqualTo(1.06).Within(1e-9));
            Assert.That(SkillProgress.HumanSkills().Validate(), Is.Null);
        }
    }
}
