// The bonus level progress of the human (rule v2.7, docs/BONUS_LEVEL_PLAN.md section 9): the coin wallet (Coins, the
// "pieces" picked up in the bonus levels, a currency of its own, never lost when unused), the skill credits bought with
// coins (BoughtCredits), the Boost / Shield stock bought with coins and waiting for the next country round (whole
// seconds, caps BonusLevelRules.BoostStockCap / ShieldStockCap) and the haul of the last level. The shop (BonusOffer,
// PriceOf, CanBuy, Buy) turns coins into a credit or a pack. A level is due only right after the victory that earns it
// (DueAfterWin, LevelIndexFor): nothing is pending, nothing is caught up.
// Its own PlayerPrefs key "pio.bonuslevel" (small JSON via JsonUtility, independent of SaveData, save version 2; a version 1
// save of rule v2.6 is migrated on load: the credits of its paid levels become BoughtCredits, its stock is kept, coins 0),
// a StorageKey test hook and a Changed event, like EuropeProgress and SkillProgress. A campaign back to 0 wins clears the
// wallet, the bought credits and the stock. This class NEVER references SkillProgress (SkillProgress reads Credits and
// listens to Changed), so there is no static initialization cycle.
// Command line test flags, applied once per run, in this order, the first time the progress loads:
//   -bonus-reset                  back to an empty progress (saved)
//   -bonus-stock <boost>,<shield> sets the stock in seconds (saved, clamped to the caps)
//   -bonus-coins <n>              sets the wallet (saved, at least 0)
using System;
using System.Collections.Generic;
using System.Globalization;
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    /// <summary>What the human collected in one bonus level (coins), and the coins that lay on its field.</summary>
    [Serializable]
    public struct BonusHaul
    {
        public int LevelIndex;
        public int Coins;
        public int CoinsOnField;

        /// <summary>True when every coin of the field was collected (false for an empty field).</summary>
        public bool Complete => CoinsOnField > 0 && Coins >= CoinsOnField;
    }

    /// <summary>What the coins of the wallet buy (BonusLevelProgress.PriceOf, CanBuy, Buy).</summary>
    public enum BonusOffer
    {
        /// <summary>One skill credit (BonusLevelRules.CoinsPerCredit coins).</summary>
        Credit = 0,

        /// <summary>BonusLevelRules.SpeedPackSeconds of Boost at the start of the next country round.</summary>
        SpeedPack = 1,

        /// <summary>BonusLevelRules.ShieldPackSeconds of Shield at the start of the next country round.</summary>
        ShieldPack = 2,
    }

    /// <summary>The JSON of BonusLevelProgress, save version 2 (PlayerPrefs key "pio.bonuslevel").</summary>
    [Serializable]
    public sealed class BonusLevelSaveData
    {
        public int version;
        public int coins;
        public int bought;
        public int boost;
        public int shield;
        public BonusHaul last;
    }

    /// <summary>One paid level index of a version 1 save (rule v2.6): the coins collected when it was paid, 1 credit each.</summary>
    [Serializable]
    public sealed class BonusLevelPaid
    {
        public int level;
        public int coins;
    }

    /// <summary>The JSON of a version 1 save (rule v2.6), read only to migrate it to version 2.</summary>
    [Serializable]
    public sealed class BonusLevelSaveDataV1
    {
        public int version;
        public int played;
        public int boost;
        public int shield;
        public List<BonusLevelPaid> credits = new List<BonusLevelPaid>();
    }

    public static class BonusLevelProgress
    {
        /// <summary>PlayerPrefs key of the bonus level JSON (BonusLevelSaveData).</summary>
        public const string PrefsKey = "pio.bonuslevel";

        private const int Version = 2;
        private const int LegacyVersion = 1;

        /// <summary>Rule v2.6: a level paid at most 3 coins, 1 credit each (the migration clamps a version 1 record to it).</summary>
        private const int LegacyCoinsPerLevel = 3;

        private static string storageKey = PrefsKey;
        private static BonusLevelSaveData data;
        private static bool launchArgsApplied;
        private static string loadedCampaignKey;

        /// <summary>
        /// True while the campaign runs on a test key but this progress still points at the player's real key: the real
        /// bonus progress is then neither read nor written (a test campaign at 0 wins would clear the wallet and the stock,
        /// and save that over the player's progress). Tests that want persistence set their own StorageKey.
        /// </summary>
        public static bool Detached => storageKey == PrefsKey && EuropeProgress.StorageKey != EuropeProgress.PrefsKey;

        /// <summary>Raised after every change: a haul added, a purchase, the stock or the wallet set or consumed, a reset, and every campaign change.</summary>
        public static event Action Changed;

        static BonusLevelProgress()
        {
            EuropeProgress.Changed += OnCampaignChanged;
        }

        /// <summary>Tests only: another PlayerPrefs key (null restores PrefsKey); the progress reloads from it.</summary>
        public static string StorageKey
        {
            get => storageKey;
            set
            {
                storageKey = string.IsNullOrEmpty(value) ? PrefsKey : value;
                data = null;
            }
        }

        /// <summary>First wins per bonus level: the one place a future option or remote config plugs in.</summary>
        public static int WinsPerLevel => BonusLevelRules.WinsPerBonusLevel;

        /// <summary>The wallet: coins collected in the bonus levels and not spent yet.</summary>
        public static int Coins => Data().coins;

        /// <summary>
        /// Skill credits bought with coins. The human's alone: SkillProgress adds them to Credits only, never to
        /// CreditsEarned or BotCredits. Cleared when the campaign is back to 0 wins.
        /// </summary>
        public static int BoughtCredits => Data().bought;

        /// <summary>The credits SkillProgress.Credits adds: BoughtCredits (name kept from rule v2.6).</summary>
        public static int Credits => BoughtCredits;

        /// <summary>Boost seconds waiting for the next country round.</summary>
        public static int BoostStock => Data().boost;

        /// <summary>Shield seconds waiting for the next country round.</summary>
        public static int ShieldStock => Data().shield;

        public static bool HasStock => BoostStock > 0 || ShieldStock > 0;

        /// <summary>The haul of the last level added by AddHaul (default when none).</summary>
        public static BonusHaul LastHaul => Data().last;

        /// <summary>True when the win that made WonCount this value earns a bonus level (BonusLevelRules.IsDueAfterWin).</summary>
        public static bool DueAfterWin(int wonCountAfterTheWin) => BonusLevelRules.IsDueAfterWin(wonCountAfterTheWin, WinsPerLevel);

        /// <summary>The level index played after the win that made WonCount this value (BonusLevelRules.LevelIndexFor).</summary>
        public static int LevelIndexFor(int wonCountAfterTheWin) => BonusLevelRules.LevelIndexFor(wonCountAfterTheWin, WinsPerLevel);

        /// <summary>
        /// The end of a bonus level: adds its coins (negatives count as 0) to the wallet, keeps the haul as LastHaul, saves
        /// and raises Changed. Returns the coins added.
        /// </summary>
        public static int AddHaul(BonusHaul haul)
        {
            BonusLevelSaveData d = Data();
            haul = Clean(haul);
            d.coins = AddClamped(d.coins, haul.Coins);
            d.last = haul;
            Debug.Log("[PainterIO] bonus level " + haul.LevelIndex.ToString(CultureInfo.InvariantCulture)
                      + ": coins " + haul.Coins.ToString(CultureInfo.InvariantCulture)
                      + " of " + haul.CoinsOnField.ToString(CultureInfo.InvariantCulture)
                      + ", wallet " + d.coins.ToString(CultureInfo.InvariantCulture));
            Commit();
            return haul.Coins;
        }

        /// <summary>The price of an offer in coins (int.MaxValue for an unknown value, so it can never be bought).</summary>
        public static int PriceOf(BonusOffer offer)
        {
            switch (offer)
            {
                case BonusOffer.Credit: return BonusLevelRules.CoinsPerCredit;
                case BonusOffer.SpeedPack: return BonusLevelRules.SpeedPackCoins;
                case BonusOffer.ShieldPack: return BonusLevelRules.ShieldPackCoins;
                default: return int.MaxValue;
            }
        }

        /// <summary>
        /// True when the wallet pays the offer and, for a pack, the stock stays within its cap once the pack is added
        /// (BoostStock + SpeedPackSeconds &lt;= BoostStockCap, ShieldStock + ShieldPackSeconds &lt;= ShieldStockCap).
        /// </summary>
        public static bool CanBuy(BonusOffer offer)
        {
            int price = PriceOf(offer);
            if (price == int.MaxValue) return false;
            BonusLevelSaveData d = Data();
            if (d.coins < price) return false;
            switch (offer)
            {
                case BonusOffer.SpeedPack: return d.boost + BonusLevelRules.SpeedPackSeconds <= BonusLevelRules.BoostStockCap;
                case BonusOffer.ShieldPack: return d.shield + BonusLevelRules.ShieldPackSeconds <= BonusLevelRules.ShieldStockCap;
                default: return true;
            }
        }

        /// <summary>
        /// Buys the offer when CanBuy: pays its price, then grants it (a credit: BoughtCredits + 1, so SkillProgress.Credits
        /// grows by one at once; a pack: its seconds added to the stock), saves and raises Changed. Returns whether it did.
        /// </summary>
        public static bool Buy(BonusOffer offer)
        {
            if (!CanBuy(offer)) return false;
            BonusLevelSaveData d = Data();
            d.coins -= PriceOf(offer);
            switch (offer)
            {
                case BonusOffer.Credit:
                    d.bought = AddClamped(d.bought, 1);
                    break;
                case BonusOffer.SpeedPack:
                    d.boost = BonusLevelRules.AddToStock(d.boost, BonusLevelRules.SpeedPackSeconds, BonusLevelRules.BoostStockCap);
                    break;
                case BonusOffer.ShieldPack:
                    d.shield = BonusLevelRules.AddToStock(d.shield, BonusLevelRules.ShieldPackSeconds, BonusLevelRules.ShieldStockCap);
                    break;
            }
            Debug.Log("[PainterIO] bonus shop: bought " + offer + ", wallet " + d.coins.ToString(CultureInfo.InvariantCulture)
                      + ", credits " + d.bought.ToString(CultureInfo.InvariantCulture)
                      + ", stock " + d.boost.ToString(CultureInfo.InvariantCulture) + " s / " + d.shield.ToString(CultureInfo.InvariantCulture) + " s");
            Commit();
            return true;
        }

        /// <summary>The next country round started with the stock (first Begin): empties it, saves and raises Changed.</summary>
        public static void ConsumeStock()
        {
            BonusLevelSaveData d = Data();
            if (d.boost == 0 && d.shield == 0) return;
            d.boost = 0;
            d.shield = 0;
            Commit();
        }

        /// <summary>Tests and launch flags: sets the stock in seconds (clamped to 0 and the caps), saves and raises Changed.</summary>
        public static void SetStock(int boostSeconds, int shieldSeconds)
        {
            BonusLevelSaveData d = Data();
            d.boost = Clamp(boostSeconds, 0, BonusLevelRules.BoostStockCap);
            d.shield = Clamp(shieldSeconds, 0, BonusLevelRules.ShieldStockCap);
            Commit();
        }

        /// <summary>Tests and launch flags: sets the wallet (at least 0), saves and raises Changed.</summary>
        public static void SetCoins(int coins)
        {
            Data().coins = Math.Max(0, coins);
            Commit();
        }

        /// <summary>Back to an empty progress: no coin, no bought credit, no stock, no last haul (saved, raises Changed).</summary>
        public static void Reset()
        {
            Data();   // applies the launch flags first, so they never land on top of this reset later
            data = Empty();
            Commit();
        }

        // ------------------------------------------------------------------------------------------------------------
        // Persistence.

        private static BonusLevelSaveData Data()
        {
            if (data != null && loadedCampaignKey != EuropeProgress.StorageKey) data = null;   // the campaign moved to another key
            if (data != null) return data;
            loadedCampaignKey = EuropeProgress.StorageKey;
            bool migrated = false;
            data = Detached ? Sanitize(Empty()) : Load(storageKey, out migrated);
            if (migrated)
            {
                Debug.Log("[PainterIO] Bonus level progress migrated to version " + Version.ToString(CultureInfo.InvariantCulture)
                          + ": " + JsonUtility.ToJson(data));
                Save();
            }
            if (!launchArgsApplied)
            {
                launchArgsApplied = true;
                ApplyLaunchArgs(data);
            }
            return data;
        }

        private static BonusLevelSaveData Load(string key, out bool migrated)
        {
            migrated = false;
            string json = null;
            try { json = PlayerPrefs.GetString(key, null); }
            catch (Exception e) { Debug.LogWarning("[PainterIO] Bonus level progress load failed: " + e.Message); }
            if (string.IsNullOrEmpty(json)) return Empty();
            BonusLevelSaveData loaded = null;
            try { loaded = JsonUtility.FromJson<BonusLevelSaveData>(json); }
            catch (Exception e) { Debug.LogWarning("[PainterIO] Bonus level progress unreadable, starting over: " + e.Message); }
            if (loaded != null && loaded.version == LegacyVersion)
            {
                BonusLevelSaveDataV1 legacy = null;
                try { legacy = JsonUtility.FromJson<BonusLevelSaveDataV1>(json); }
                catch (Exception e) { Debug.LogWarning("[PainterIO] Bonus level progress version 1 unreadable, starting over: " + e.Message); }
                loaded = Migrate(legacy);
                migrated = loaded != null;
            }
            return Sanitize(loaded);
        }

        /// <summary>
        /// A version 1 save (rule v2.6) as version 2: BoughtCredits = the credits of its paid levels that counted in
        /// SkillProgress.Credits then (one record per level index, the first one kept; index below the levels earned by
        /// the campaign, WonCount / WinsPerLevel; coins clamped to the 3 coins of a v2.6 level, 1 credit each), so the
        /// spendable credits are unchanged; the stock kept; no coin; no last haul (the v2.6 haul counted other things).
        /// </summary>
        private static BonusLevelSaveData Migrate(BonusLevelSaveDataV1 old)
        {
            if (old == null) return null;
            int wins = EuropeProgress.Current.WonCount;
            int earned = wins > 0 && WinsPerLevel > 0 ? wins / WinsPerLevel : 0;
            var seen = new HashSet<int>();
            int credits = 0;
            if (old.credits != null)
            {
                foreach (BonusLevelPaid paid in old.credits)
                {
                    if (paid == null || paid.level < 0 || !seen.Add(paid.level)) continue;
                    if (paid.level < earned) credits += Clamp(paid.coins, 0, LegacyCoinsPerLevel);
                }
            }
            return new BonusLevelSaveData
            {
                version = Version,
                coins = 0,
                bought = credits,
                boost = old.boost,
                shield = old.shield,
            };
        }

        /// <summary>
        /// Unknown version or unreadable = empty; negatives = 0; stock clamped to the caps; wallet, bought credits and stock
        /// cleared at 0 wins.
        /// </summary>
        private static BonusLevelSaveData Sanitize(BonusLevelSaveData d)
        {
            if (d == null || d.version != Version) return Empty();
            var clean = new BonusLevelSaveData
            {
                version = Version,
                coins = Math.Max(0, d.coins),
                bought = Math.Max(0, d.bought),
                boost = Clamp(d.boost, 0, BonusLevelRules.BoostStockCap),
                shield = Clamp(d.shield, 0, BonusLevelRules.ShieldStockCap),
                last = Clean(d.last),
            };
            ApplyCampaign(clean);
            return clean;
        }

        private static BonusHaul Clean(BonusHaul haul)
        {
            haul.LevelIndex = Math.Max(0, haul.LevelIndex);
            haul.Coins = Math.Max(0, haul.Coins);
            haul.CoinsOnField = Math.Max(0, haul.CoinsOnField);
            return haul;
        }

        private static BonusLevelSaveData Empty() => new BonusLevelSaveData { version = Version };

        /// <summary>The wallet, the bought credits and the stock cleared when the campaign is back to 0 wins. Returns whether it changed.</summary>
        private static bool ApplyCampaign(BonusLevelSaveData d)
        {
            if (EuropeProgress.Current.WonCount != 0) return false;
            if (d.coins == 0 && d.bought == 0 && d.boost == 0 && d.shield == 0) return false;
            d.coins = 0;
            d.bought = 0;
            d.boost = 0;
            d.shield = 0;
            return true;
        }

        private static int Clamp(int value, int min, int max) => value < min ? min : (value > max ? max : value);

        private static int AddClamped(int value, int added)
        {
            long total = (long)Math.Max(0, value) + Math.Max(0, added);
            return total > int.MaxValue ? int.MaxValue : (int)total;
        }

        private static void Save()
        {
            if (data == null || Detached) return;
            data.version = Version;
            try
            {
                PlayerPrefs.SetString(storageKey, JsonUtility.ToJson(data));
                PlayerPrefs.Save();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] Bonus level progress save failed: " + e.Message);
            }
        }

        private static void Commit()
        {
            Save();
            RaiseChanged();
        }

        private static void RaiseChanged()
        {
            Action handler = Changed;
            if (handler == null) return;
            foreach (Delegate d in handler.GetInvocationList())
            {
                try { ((Action)d)(); }
                catch (Exception e) { Debug.LogError("[PainterIO] BonusLevelProgress.Changed subscriber failed: " + e); }
            }
        }

        /// <summary>A campaign change (win, reset, unlock all, reveal): clear at 0 wins, save when needed, notify.</summary>
        private static void OnCampaignChanged()
        {
            if (data != null && loadedCampaignKey != EuropeProgress.StorageKey) data = null;   // reloaded for the new key at the next read
            if (data != null && ApplyCampaign(data)) Save();
            RaiseChanged();
        }

        private static void ApplyLaunchArgs(BonusLevelSaveData d)
        {
            bool changed = false;
            if (LaunchArgs.Has("-bonus-reset"))
            {
                BonusLevelSaveData empty = Empty();
                d.coins = empty.coins;
                d.bought = empty.bought;
                d.boost = empty.boost;
                d.shield = empty.shield;
                d.last = empty.last;
                changed = true;
            }
            string stock = LaunchArgs.Value("-bonus-stock");
            if (!string.IsNullOrEmpty(stock) && !stock.StartsWith("-", StringComparison.Ordinal))
            {
                string[] parts = stock.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2
                    && int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int boost)
                    && int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int shield))
                {
                    d.boost = Clamp(boost, 0, BonusLevelRules.BoostStockCap);
                    d.shield = Clamp(shield, 0, BonusLevelRules.ShieldStockCap);
                    changed = true;
                }
                else
                {
                    Debug.LogWarning("[PainterIO] -bonus-stock expects <boost>,<shield> in seconds, got " + stock);
                }
            }
            string coins = LaunchArgs.Value("-bonus-coins");
            if (!string.IsNullOrEmpty(coins) && !coins.StartsWith("-", StringComparison.Ordinal))
            {
                if (int.TryParse(coins.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int wallet))
                {
                    d.coins = Math.Max(0, wallet);
                    changed = true;
                }
                else
                {
                    Debug.LogWarning("[PainterIO] -bonus-coins expects a number of coins, got " + coins);
                }
            }
            if (!changed) return;
            Debug.Log("[PainterIO] Bonus level progress from the command line: " + JsonUtility.ToJson(d));
            data = d;
            Save();
        }
    }
}
