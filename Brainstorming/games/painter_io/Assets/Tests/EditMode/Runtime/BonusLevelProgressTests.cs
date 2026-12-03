// Bonus level progress, rule v2.7 (docs/BONUS_LEVEL_PLAN.md section 9): the trigger right after the earning win, the coin
// wallet fed by the hauls, the shop (a credit, a speed pack, an immunity pack) with its prices and its stock caps, the
// credits bought seen by SkillProgress (Credits counts them at once, CreditsEarned and BotCredits do not), the campaign
// reset, the JSON round trip, the sanitizing of a bad save and the migration of a version 1 (rule v2.6) save.
// Every test runs on test storage keys only (campaign, skills, bonus level) with SaveData.MemoryOnly on: the player's real
// save is never read nor written. The three keys are switched BEFORE any campaign change, because EuropeProgress.Changed
// makes SkillProgress and BonusLevelProgress save under their current key.
using System;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;

namespace PainterIO.Tests
{
    public sealed class BonusLevelProgressTests
    {
        private const string CampaignKey = "pio.europe.progress.bonuslevel-test";
        private const string SkillsKey = "pio.skills.owned.bonuslevel-test";
        private const string BonusKey = "pio.bonuslevel.editmode-test";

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

        private static void Win(params string[] codes)
        {
            foreach (string code in codes) EuropeProgress.RecordWin(code);
        }

        private static BonusHaul Haul(int level, int coins, int onField) => new BonusHaul { LevelIndex = level, Coins = coins, CoinsOnField = onField };

        /// <summary>Drops the cached progress: the next read loads PlayerPrefs.</summary>
        private static void ReloadBonus() => BonusLevelProgress.StorageKey = BonusKey;

        [Test]
        public void Rules_TheFrozenValuesOfRuleV27()
        {
            Assert.That(BonusLevelProgress.WinsPerLevel, Is.EqualTo(BonusLevelRules.WinsPerBonusLevel));
            Assert.That(BonusLevelRules.WinsPerBonusLevel, Is.EqualTo(2));
            Assert.That(BonusLevelRules.CoinsPerCredit, Is.EqualTo(20));
            Assert.That(BonusLevelRules.SpeedPackCoins, Is.EqualTo(20));
            Assert.That(BonusLevelRules.SpeedPackSeconds, Is.EqualTo(60));
            Assert.That(BonusLevelRules.ShieldPackCoins, Is.EqualTo(20));
            Assert.That(BonusLevelRules.ShieldPackSeconds, Is.EqualTo(30));
            Assert.That(BonusLevelRules.BoostStockCap, Is.EqualTo(120));
            Assert.That(BonusLevelRules.ShieldStockCap, Is.EqualTo(60));
        }

        [Test]
        public void DueAfterWin_OnlyTheWinThatMakesAMultipleOfTwo_LevelIndexFollows()
        {
            Assert.That(BonusLevelProgress.DueAfterWin(0), Is.False, "no win");
            Assert.That(BonusLevelProgress.DueAfterWin(1), Is.False);
            Assert.That(BonusLevelProgress.DueAfterWin(2), Is.True);
            Assert.That(BonusLevelProgress.DueAfterWin(3), Is.False, "no catch-up for an earlier victory");
            Assert.That(BonusLevelProgress.DueAfterWin(4), Is.True);
            Assert.That(BonusLevelProgress.DueAfterWin(-2), Is.False);
            Assert.That(BonusLevelProgress.LevelIndexFor(2), Is.EqualTo(0));
            Assert.That(BonusLevelProgress.LevelIndexFor(4), Is.EqualTo(1));
            Assert.That(BonusLevelProgress.LevelIndexFor(6), Is.EqualTo(2));
            Assert.That(BonusLevelProgress.LevelIndexFor(10), Is.EqualTo(BonusLevelRules.LevelIndexFor(10, BonusLevelRules.WinsPerBonusLevel)));
        }

        [Test]
        public void AddHaul_AddsTheCoinsToTheWallet_KeepsTheHaul_AndSaves()
        {
            Win("FR", "ES");
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(0));
            int changes = 0;
            Action onChanged = () => changes++;
            BonusLevelProgress.Changed += onChanged;
            try
            {
                Assert.That(BonusLevelProgress.AddHaul(Haul(0, 37, 80)), Is.EqualTo(37));
                Assert.That(changes, Is.GreaterThanOrEqualTo(1), "Changed raised");
                Assert.That(BonusLevelProgress.Coins, Is.EqualTo(37));
                Assert.That(BonusLevelProgress.LastHaul.LevelIndex, Is.EqualTo(0));
                Assert.That(BonusLevelProgress.LastHaul.Coins, Is.EqualTo(37));
                Assert.That(BonusLevelProgress.LastHaul.CoinsOnField, Is.EqualTo(80));
                Assert.That(BonusLevelProgress.BoughtCredits, Is.EqualTo(0), "coins are not credits");
                Assert.That(BonusLevelProgress.HasStock, Is.False, "coins are not a stock");

                ReloadBonus();
                Assert.That(BonusLevelProgress.Coins, Is.EqualTo(37), "saved");
                Assert.That(BonusLevelProgress.LastHaul.CoinsOnField, Is.EqualTo(80), "saved");

                // Another level adds to the wallet; unused coins are never lost.
                Assert.That(BonusLevelProgress.AddHaul(Haul(1, 25, 90)), Is.EqualTo(25));
                Assert.That(BonusLevelProgress.Coins, Is.EqualTo(62));
                Assert.That(BonusLevelProgress.LastHaul.LevelIndex, Is.EqualTo(1));

                // A bad haul adds nothing.
                Assert.That(BonusLevelProgress.AddHaul(Haul(-3, -5, -1)), Is.EqualTo(0));
                Assert.That(BonusLevelProgress.Coins, Is.EqualTo(62));
                Assert.That(BonusLevelProgress.LastHaul.LevelIndex, Is.EqualTo(0));
                Assert.That(BonusLevelProgress.LastHaul.CoinsOnField, Is.EqualTo(0));
            }
            finally
            {
                BonusLevelProgress.Changed -= onChanged;
            }
        }

        [Test]
        public void PriceOf_TheThreeOffers_AnUnknownOneCanNeverBeBought()
        {
            Win("FR", "ES");
            Assert.That(BonusLevelProgress.PriceOf(BonusOffer.Credit), Is.EqualTo(BonusLevelRules.CoinsPerCredit));
            Assert.That(BonusLevelProgress.PriceOf(BonusOffer.SpeedPack), Is.EqualTo(BonusLevelRules.SpeedPackCoins));
            Assert.That(BonusLevelProgress.PriceOf(BonusOffer.ShieldPack), Is.EqualTo(BonusLevelRules.ShieldPackCoins));
            BonusLevelProgress.SetCoins(1000);
            var unknown = (BonusOffer)99;
            Assert.That(BonusLevelProgress.PriceOf(unknown), Is.EqualTo(int.MaxValue));
            Assert.That(BonusLevelProgress.CanBuy(unknown), Is.False);
            Assert.That(BonusLevelProgress.Buy(unknown), Is.False);
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(1000));
        }

        [Test]
        public void BuyCredit_PaysAndRaisesSkillCreditsAtOnce_ButNotCreditsEarnedNorBotCredits()
        {
            Win("FR", "ES");
            Assert.That(SkillProgress.CreditsEarned, Is.EqualTo(2 * SkillTree.CreditsPerWin));
            BonusLevelProgress.SetCoins(45);
            int before = SkillProgress.Credits;
            int earnedBefore = SkillProgress.CreditsEarned;
            int botBefore = SkillProgress.BotCredits;
            int skillChanges = 0, bonusChanges = 0;
            Action onSkillChanged = () => skillChanges++;
            Action onBonusChanged = () => bonusChanges++;
            SkillProgress.Changed += onSkillChanged;
            BonusLevelProgress.Changed += onBonusChanged;
            try
            {
                Assert.That(BonusLevelProgress.CanBuy(BonusOffer.Credit), Is.True);
                Assert.That(BonusLevelProgress.Buy(BonusOffer.Credit), Is.True);
                Assert.That(skillChanges, Is.GreaterThanOrEqualTo(1), "SkillProgress relays BonusLevelProgress.Changed");
                Assert.That(bonusChanges, Is.EqualTo(1));
                Assert.That(BonusLevelProgress.Coins, Is.EqualTo(45 - BonusLevelRules.CoinsPerCredit));
                Assert.That(BonusLevelProgress.BoughtCredits, Is.EqualTo(1));
                Assert.That(BonusLevelProgress.Credits, Is.EqualTo(1));
                Assert.That(SkillProgress.Credits, Is.EqualTo(before + 1), "one more credit at once");

                Assert.That(BonusLevelProgress.Buy(BonusOffer.Credit), Is.True);
                Assert.That(BonusLevelProgress.Coins, Is.EqualTo(5));
                Assert.That(SkillProgress.Credits, Is.EqualTo(before + 2));

                // Not enough coins: nothing happens, no event.
                int changesBefore = bonusChanges;
                Assert.That(BonusLevelProgress.CanBuy(BonusOffer.Credit), Is.False);
                Assert.That(BonusLevelProgress.Buy(BonusOffer.Credit), Is.False);
                Assert.That(bonusChanges, Is.EqualTo(changesBefore));
                Assert.That(BonusLevelProgress.Coins, Is.EqualTo(5));
                Assert.That(BonusLevelProgress.BoughtCredits, Is.EqualTo(2));
            }
            finally
            {
                SkillProgress.Changed -= onSkillChanged;
                BonusLevelProgress.Changed -= onBonusChanged;
            }
            Assert.That(SkillProgress.CreditsEarned, Is.EqualTo(earnedBefore), "CreditsEarned ignores the bought credits");
            Assert.That(SkillProgress.BotCredits, Is.EqualTo(botBefore), "the opponents' budget ignores the bought credits");

            ReloadBonus();
            Assert.That(BonusLevelProgress.BoughtCredits, Is.EqualTo(2), "saved");
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(5), "saved");
            Assert.That(SkillProgress.Credits, Is.EqualTo(before + 2));
        }

        [Test]
        public void BuyPacks_AddToTheStock_NeverAboveTheCaps()
        {
            Win("FR", "ES");
            BonusLevelProgress.SetCoins(200);

            Assert.That(BonusLevelProgress.Buy(BonusOffer.SpeedPack), Is.True);
            Assert.That(BonusLevelProgress.BoostStock, Is.EqualTo(BonusLevelRules.SpeedPackSeconds));
            Assert.That(BonusLevelProgress.Buy(BonusOffer.SpeedPack), Is.True);
            Assert.That(BonusLevelProgress.BoostStock, Is.EqualTo(2 * BonusLevelRules.SpeedPackSeconds));
            Assert.That(BonusLevelProgress.BoostStock, Is.EqualTo(BonusLevelRules.BoostStockCap), "two packs fill the Boost cap");
            Assert.That(BonusLevelProgress.CanBuy(BonusOffer.SpeedPack), Is.False, "a pack that would exceed the cap");
            Assert.That(BonusLevelProgress.Buy(BonusOffer.SpeedPack), Is.False);
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(200 - 2 * BonusLevelRules.SpeedPackCoins), "a refused pack costs nothing");

            Assert.That(BonusLevelProgress.Buy(BonusOffer.ShieldPack), Is.True);
            Assert.That(BonusLevelProgress.ShieldStock, Is.EqualTo(BonusLevelRules.ShieldPackSeconds));
            Assert.That(BonusLevelProgress.Buy(BonusOffer.ShieldPack), Is.True);
            Assert.That(BonusLevelProgress.ShieldStock, Is.EqualTo(BonusLevelRules.ShieldStockCap), "two packs fill the Shield cap");
            Assert.That(BonusLevelProgress.CanBuy(BonusOffer.ShieldPack), Is.False);
            Assert.That(BonusLevelProgress.Buy(BonusOffer.ShieldPack), Is.False);
            int coins = 200 - 2 * BonusLevelRules.SpeedPackCoins - 2 * BonusLevelRules.ShieldPackCoins;
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(coins));
            Assert.That(BonusLevelProgress.CanBuy(BonusOffer.Credit), Is.True, "a credit has no cap");

            ReloadBonus();
            Assert.That(BonusLevelProgress.BoostStock, Is.EqualTo(BonusLevelRules.BoostStockCap), "saved");
            Assert.That(BonusLevelProgress.ShieldStock, Is.EqualTo(BonusLevelRules.ShieldStockCap), "saved");
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(coins), "saved");

            // A stock part-way: a pack fits only when the whole pack stays within the cap.
            BonusLevelProgress.SetStock(BonusLevelRules.BoostStockCap - BonusLevelRules.SpeedPackSeconds + 1,
                                        BonusLevelRules.ShieldStockCap - BonusLevelRules.ShieldPackSeconds + 1);
            Assert.That(BonusLevelProgress.CanBuy(BonusOffer.SpeedPack), Is.False);
            Assert.That(BonusLevelProgress.CanBuy(BonusOffer.ShieldPack), Is.False);
            BonusLevelProgress.SetStock(BonusLevelRules.BoostStockCap - BonusLevelRules.SpeedPackSeconds,
                                        BonusLevelRules.ShieldStockCap - BonusLevelRules.ShieldPackSeconds);
            Assert.That(BonusLevelProgress.CanBuy(BonusOffer.SpeedPack), Is.True);
            Assert.That(BonusLevelProgress.CanBuy(BonusOffer.ShieldPack), Is.True);

            // Not enough coins for a pack.
            BonusLevelProgress.SetCoins(BonusLevelRules.SpeedPackCoins - 1);
            Assert.That(BonusLevelProgress.CanBuy(BonusOffer.SpeedPack), Is.False);
            Assert.That(BonusLevelProgress.Buy(BonusOffer.SpeedPack), Is.False);
            Assert.That(BonusLevelProgress.BoostStock, Is.EqualTo(BonusLevelRules.BoostStockCap - BonusLevelRules.SpeedPackSeconds));
        }

        [Test]
        public void Sanitize_KeepsTheNodesPaidWithBoughtCredits()
        {
            Win("FR", "ES");                                         // 6 credits from the conquests
            BonusLevelProgress.SetCoins(3 * BonusLevelRules.CoinsPerCredit);
            for (int k = 0; k < 3; k++) Assert.That(BonusLevelProgress.Buy(BonusOffer.Credit), Is.True);   // + 3 bought
            SkillNode c1 = SkillTree.Find("conduction-1");
            SkillNode c2 = SkillTree.Find("conduction-2");
            Assert.That(c1.Cost + c2.Cost, Is.GreaterThan(SkillProgress.CreditsEarned + SkillProgress.BonusCredits),
                "the purchase needs the bought credits");
            Assert.That(c1.Cost + c2.Cost, Is.LessThanOrEqualTo(SkillProgress.Credits));
            Assert.That(SkillProgress.Buy(c1), Is.True);
            Assert.That(SkillProgress.Buy(c2), Is.True);

            SkillProgress.StorageKey = SkillsKey;   // reload: Sanitize runs on the saved nodes
            Assert.That(SkillProgress.Owns(c1.Id) && SkillProgress.Owns(c2.Id), Is.True, "kept on load");

            Win("FR");                              // a replay: a campaign change, Sanitize runs again
            Assert.That(SkillProgress.Owns(c1.Id) && SkillProgress.Owns(c2.Id), Is.True, "kept on a campaign change");

            BonusLevelProgress.AddHaul(Haul(0, 10, 50));   // a haul changes nothing for the nodes
            Assert.That(SkillProgress.Owns(c1.Id) && SkillProgress.Owns(c2.Id), Is.True, "kept on a haul");

            BonusLevelProgress.Reset();             // the bought credits are gone: the nodes are no longer affordable
            Assert.That(SkillProgress.OwnedIds, Is.Empty);
        }

        [Test]
        public void CampaignReset_ClearsTheWalletTheBoughtCreditsAndTheStock()
        {
            Win("FR", "ES", "CH", "IT");
            BonusLevelProgress.SetCoins(70);
            Assert.That(BonusLevelProgress.Buy(BonusOffer.Credit), Is.True);
            Assert.That(BonusLevelProgress.Buy(BonusOffer.SpeedPack), Is.True);
            Assert.That(BonusLevelProgress.Buy(BonusOffer.ShieldPack), Is.True);
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(10));
            Assert.That(BonusLevelProgress.BoughtCredits, Is.EqualTo(1));
            Assert.That(BonusLevelProgress.HasStock, Is.True);
            SkillNode c1 = SkillTree.Find("conduction-1");
            Assert.That(SkillProgress.Buy(c1), Is.True);

            EuropeProgress.ResetProgress();
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(0));
            Assert.That(BonusLevelProgress.BoughtCredits, Is.EqualTo(0));
            Assert.That(BonusLevelProgress.Credits, Is.EqualTo(0));
            Assert.That(BonusLevelProgress.BoostStock, Is.EqualTo(0));
            Assert.That(BonusLevelProgress.ShieldStock, Is.EqualTo(0));
            Assert.That(BonusLevelProgress.HasStock, Is.False);
            Assert.That(SkillProgress.Owns(c1.Id), Is.False, "nodes no longer affordable are dropped");
            Assert.That(SkillProgress.Credits, Is.EqualTo(0));

            ReloadBonus();
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(0), "the clear is saved");
            Assert.That(BonusLevelProgress.BoughtCredits, Is.EqualTo(0), "the clear is saved");
            Assert.That(BonusLevelProgress.HasStock, Is.False, "the clear is saved");

            // Winning again gives nothing back: the coins must be collected again.
            Win("FR", "ES");
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(0));
            Assert.That(BonusLevelProgress.BoughtCredits, Is.EqualTo(0));
            Assert.That(SkillProgress.Credits, Is.EqualTo(SkillProgress.CreditsEarned));
        }

        [Test]
        public void ConsumeStock_EmptiesAndSaves_SetStockAndSetCoinsClamp()
        {
            Win("FR", "ES");
            BonusLevelProgress.SetStock(999, -5);
            Assert.That(BonusLevelProgress.BoostStock, Is.EqualTo(BonusLevelRules.BoostStockCap));
            Assert.That(BonusLevelProgress.ShieldStock, Is.EqualTo(0));
            BonusLevelProgress.SetStock(5, 999);
            Assert.That(BonusLevelProgress.ShieldStock, Is.EqualTo(BonusLevelRules.ShieldStockCap));

            BonusLevelProgress.SetCoins(-5);
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(0));
            BonusLevelProgress.SetCoins(33);
            BonusLevelProgress.SetStock(90, 45);
            ReloadBonus();
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(33), "saved");
            Assert.That(BonusLevelProgress.BoostStock, Is.EqualTo(90), "saved");
            Assert.That(BonusLevelProgress.ShieldStock, Is.EqualTo(45), "saved");

            int changes = 0;
            Action onChanged = () => changes++;
            BonusLevelProgress.Changed += onChanged;
            try
            {
                BonusLevelProgress.ConsumeStock();
                Assert.That(changes, Is.EqualTo(1));
                BonusLevelProgress.ConsumeStock();
                Assert.That(changes, Is.EqualTo(1), "nothing to consume: no event");
            }
            finally
            {
                BonusLevelProgress.Changed -= onChanged;
            }
            Assert.That(BonusLevelProgress.HasStock, Is.False);
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(33), "the wallet is not the stock");
            ReloadBonus();
            Assert.That(BonusLevelProgress.BoostStock, Is.EqualTo(0), "saved");
            Assert.That(BonusLevelProgress.ShieldStock, Is.EqualTo(0), "saved");
        }

        [Test]
        public void Json_RoundTrip_AndSanitizingOfBadValues()
        {
            Win("FR", "ES");
            BonusLevelProgress.SetCoins(30);
            BonusLevelProgress.AddHaul(Haul(0, 12, 70));
            Assert.That(BonusLevelProgress.Buy(BonusOffer.Credit), Is.True);
            Assert.That(BonusLevelProgress.Buy(BonusOffer.ShieldPack), Is.True);
            string json = PlayerPrefs.GetString(BonusKey, "");
            StringAssert.Contains("\"version\":2", json);
            ReloadBonus();
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(2));
            Assert.That(BonusLevelProgress.BoughtCredits, Is.EqualTo(1));
            Assert.That(BonusLevelProgress.BoostStock, Is.EqualTo(0));
            Assert.That(BonusLevelProgress.ShieldStock, Is.EqualTo(BonusLevelRules.ShieldPackSeconds));
            Assert.That(BonusLevelProgress.LastHaul.Coins, Is.EqualTo(12));
            Assert.That(BonusLevelProgress.LastHaul.CoinsOnField, Is.EqualTo(70));
            Assert.That(BonusLevelProgress.LastHaul.Complete, Is.False);

            // Unreadable, missing and unknown versions: an empty progress.
            foreach (string bad in new[] { "not json", "{}", "{\"version\":3,\"coins\":10,\"bought\":2,\"boost\":30}" })
            {
                PlayerPrefs.SetString(BonusKey, bad);
                ReloadBonus();
                Assert.That(BonusLevelProgress.Coins, Is.EqualTo(0), bad);
                Assert.That(BonusLevelProgress.BoughtCredits, Is.EqualTo(0), bad);
                Assert.That(BonusLevelProgress.HasStock, Is.False, bad);
            }

            // Negatives and values above the caps.
            PlayerPrefs.SetString(BonusKey,
                "{\"version\":2,\"coins\":-4,\"bought\":-1,\"boost\":500,\"shield\":-1,"
                + "\"last\":{\"LevelIndex\":-1,\"Coins\":-7,\"CoinsOnField\":-2}}");
            ReloadBonus();
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(0));
            Assert.That(BonusLevelProgress.BoughtCredits, Is.EqualTo(0));
            Assert.That(BonusLevelProgress.BoostStock, Is.EqualTo(BonusLevelRules.BoostStockCap));
            Assert.That(BonusLevelProgress.ShieldStock, Is.EqualTo(0));
            Assert.That(BonusLevelProgress.LastHaul.LevelIndex, Is.EqualTo(0));
            Assert.That(BonusLevelProgress.LastHaul.Coins, Is.EqualTo(0));
            Assert.That(BonusLevelProgress.LastHaul.CoinsOnField, Is.EqualTo(0));

            // A save of a campaign at 0 wins (reset while the progress was not loaded) is cleared on load.
            EuropeProgress.ResetProgress();   // first: the cached progress saves its own clear on this change
            PlayerPrefs.SetString(BonusKey, "{\"version\":2,\"coins\":10,\"bought\":2,\"boost\":20,\"shield\":10}");
            ReloadBonus();
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(0));
            Assert.That(BonusLevelProgress.BoughtCredits, Is.EqualTo(0));
            Assert.That(BonusLevelProgress.HasStock, Is.False);
        }

        [Test]
        public void Migration_Version1Save_PaidCreditsBecomeBoughtCredits_StockKept_NoCoin()
        {
            Win("FR", "ES", "CH", "IT");   // two levels earned under rule v2.6
            int earnedCredits = SkillProgress.CreditsEarned;
            // Level 0 paid 9 coins (above the 3 of a v2.6 level: 3 credits), level 1 paid 2 (its second record ignored),
            // level 2 was played without being earned (it never counted), a negative index is dropped.
            PlayerPrefs.SetString(BonusKey,
                "{\"version\":1,\"played\":2,\"boost\":40,\"shield\":20,"
                + "\"credits\":[{\"level\":0,\"coins\":9},{\"level\":1,\"coins\":2},{\"level\":1,\"coins\":3},"
                + "{\"level\":2,\"coins\":3},{\"level\":-1,\"coins\":3}],"
                + "\"last\":{\"LevelIndex\":1,\"Coins\":2,\"BoostPickups\":4,\"CoinsOnField\":3}}");
            ReloadBonus();
            Assert.That(BonusLevelProgress.BoughtCredits, Is.EqualTo(5), "the credits the v2.6 save counted");
            Assert.That(BonusLevelProgress.Credits, Is.EqualTo(5));
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(0), "no coin from a v2.6 save");
            Assert.That(BonusLevelProgress.BoostStock, Is.EqualTo(40), "the stock is kept");
            Assert.That(BonusLevelProgress.ShieldStock, Is.EqualTo(20), "the stock is kept");
            Assert.That(BonusLevelProgress.LastHaul.Coins, Is.EqualTo(0), "the v2.6 haul is dropped");
            Assert.That(BonusLevelProgress.LastHaul.CoinsOnField, Is.EqualTo(0));
            Assert.That(SkillProgress.Credits, Is.EqualTo(earnedCredits + 5), "the spendable credits are unchanged");

            string json = PlayerPrefs.GetString(BonusKey, "");
            StringAssert.Contains("\"version\":2", json, "the migration is saved at once");
            StringAssert.Contains("\"bought\":5", json);

            ReloadBonus();
            Assert.That(BonusLevelProgress.BoughtCredits, Is.EqualTo(5), "migrated once, read back as version 2");
            Assert.That(BonusLevelProgress.BoostStock, Is.EqualTo(40));

            // A version 1 save of a campaign at 0 wins: nothing counted, the stock cleared.
            EuropeProgress.ResetProgress();
            PlayerPrefs.SetString(BonusKey, "{\"version\":1,\"played\":1,\"boost\":40,\"shield\":20,\"credits\":[{\"level\":0,\"coins\":3}]}");
            ReloadBonus();
            Assert.That(BonusLevelProgress.BoughtCredits, Is.EqualTo(0));
            Assert.That(BonusLevelProgress.HasStock, Is.False);
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(0));
        }

        [Test]
        public void Haul_CompleteOnlyWhenEveryCoinWasCollected()
        {
            Assert.That(default(BonusHaul).Complete, Is.False, "empty field");
            Assert.That(Haul(0, 60, 60).Complete, Is.True);
            Assert.That(Haul(0, 59, 60).Complete, Is.False);
        }
    }
}
