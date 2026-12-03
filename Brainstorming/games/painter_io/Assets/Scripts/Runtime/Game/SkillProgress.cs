// The human's skill tree state (docs/skills/SKILLS_CONTRACT.md): the two menu options (skill tree mode, biome mix), the
// credits and the owned nodes. Credits are DERIVED from the campaign: SkillTree.CreditsPerWin per conquered country
// (EuropeProgress.Current.WonCount), so the test hooks and a campaign reset need no extra bookkeeping; only the owned
// node ids are saved (PlayerPrefs key "pio.skills.owned", comma separated). Two more sources add spendable credits for the
// human only: the rewarded ad bonus credits (BonusCredits) and the credits bought with the coins of the bonus levels
// (BonusLevelProgress.Credits = BoughtCredits, rule v2.7). When the owned nodes cost more than every spendable credit (the campaign was reset), every
// node is dropped.
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    /// <summary>Locked: a prerequisite is missing. Available: prerequisites owned (buyable when the credits allow). Owned: bought.</summary>
    public enum SkillState { Locked, Available, Owned }

    public static class SkillProgress
    {
        /// <summary>PlayerPrefs key of the owned node ids.</summary>
        public const string PrefsKey = "pio.skills.owned";

        private const string TreeOnPref = "SkillTree.On";
        private const string BiomeMixPref = "BiomeMix.On";

        private static string storageKey = PrefsKey;
        private static HashSet<string> owned;
        // Bonus credits given by rewarded ads (docs/ADS.md): credits by country code, saved under storageKey + ".bonus".
        private static Dictionary<string, int> bonus;

        /// <summary>Raised after a purchase, a refund, a reload, and when the campaign (so the credits) changes.</summary>
        public static event Action Changed;

        static SkillProgress()
        {
            EuropeProgress.Changed += OnCampaignChanged;
            // The credits bought with bonus coins (BonusLevelProgress.Credits) are part of the spendable credits; BonusLevelProgress never
            // references SkillProgress, so subscribing here creates no static initialization cycle.
            BonusLevelProgress.Changed += OnBonusLevelChanged;
        }

        /// <summary>
        /// The "Skill tree" option of the skills page (default on). On: every participant plays the skills of ITS tree
        /// (the human's purchases, a draw for each bot) and the power switches of the page are ignored. Off: the page's
        /// switches apply to everyone, as before. Raises SaveData.Changed.
        /// </summary>
        public static bool TreeOn
        {
            get => SaveData.GetPowerBool(TreeOnPref, true);
            set => SaveData.SetPowerBool(TreeOnPref, true, value);
        }

        /// <summary>The "Biome mix" option (default off): each opponent shows the character of a biome of its own. Raises SaveData.Changed.</summary>
        public static bool BiomeMixOn
        {
            get => SaveData.GetPowerBool(BiomeMixPref, false);
            set => SaveData.SetPowerBool(BiomeMixPref, false, value);
        }

        /// <summary>Tests only: another PlayerPrefs key (null restores PrefsKey); the owned nodes reload from it.</summary>
        public static string StorageKey
        {
            get => storageKey;
            set
            {
                storageKey = string.IsNullOrEmpty(value) ? PrefsKey : value;
                owned = null;
                bonus = null;
            }
        }

        /// <summary>Credits earned since the start of the campaign: CreditsPerWin per conquered country.</summary>
        public static int CreditsEarned => SkillTree.CreditsPerWin * EuropeProgress.Current.WonCount;

        /// <summary>Cost of the owned nodes.</summary>
        public static int CreditsSpent => SkillTree.CostOf(Owned());

        /// <summary>
        /// Bonus credits given by rewarded ads (docs/ADS.md): at most one grant per conquered country, and only the
        /// countries still conquered count (a campaign reset takes them back). They are the human's alone: the budget of
        /// the opponents (BotCredits) does not count them.
        /// </summary>
        public static int BonusCredits
        {
            get
            {
                int total = 0;
                EuropeProgression campaign = EuropeProgress.Current;
                foreach (KeyValuePair<string, int> kv in Bonus())
                {
                    if (campaign.StateOf(kv.Key) == CountryProgress.Won) total += kv.Value;
                }
                return total;
            }
        }

        /// <summary>True when that country is conquered and gave no bonus credit yet.</summary>
        public static bool CanGrantBonus(string countryCode)
        {
            return !string.IsNullOrEmpty(countryCode) && EuropeProgress.Current.StateOf(countryCode) == CountryProgress.Won
                   && !Bonus().ContainsKey(countryCode);
        }

        /// <summary>Gives the bonus credits of that country when CanGrantBonus (saved at once, raises Changed). Returns whether it did.</summary>
        public static bool GrantBonus(string countryCode, int credits)
        {
            if (credits <= 0 || !CanGrantBonus(countryCode)) return false;
            Bonus()[countryCode] = credits;
            SaveBonus();
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// Credits left to spend: the conquests, the rewarded ad bonus credits and the credits bought with bonus coins
        /// (BonusLevelProgress.Credits = BoughtCredits), minus the owned nodes. The bought credits are the human's alone,
        /// like BonusCredits: neither CreditsEarned nor BotCredits counts them. BonusLevelProgress.Buy(Credit) raises
        /// BonusLevelProgress.Changed, so this grows by one at once.
        /// </summary>
        public static int Credits => Math.Max(0, AffordableTotal - CreditsSpent);

        /// <summary>Every credit the human can spend: CreditsEarned + BonusCredits + BonusLevelProgress.Credits.</summary>
        private static int AffordableTotal => CreditsEarned + BonusCredits + BonusLevelProgress.Credits;

        /// <summary>
        /// The budget base of each opponent's skill draw (BotSkillDraw): the credits earned minus what the human spent on
        /// the shared skills (the field bonuses, which appear for everyone and which a bot never buys).
        /// </summary>
        public static int BotCredits => Math.Max(0, CreditsEarned - SkillTree.SharedCostOf(Owned()));

        /// <summary>
        /// Rule v2.2 (designer request): the bot difficulty of the campaign, 0..1, used while the skill tree is on
        /// (PowerSettings.BotDifficulty): 0 on the first country, 1 when a single country is left to conquer, so each
        /// conquest adds about 2.2 percent (conquered countries over the number of countries minus one).
        /// </summary>
        public static double AutoDifficulty
        {
            get
            {
                int countries = 46;
                try { countries = EuropeCatalog.Load().countries.Length; }
                catch (Exception) { }
                if (countries < 2) return 0.0;
                double d = EuropeProgress.Current.WonCount / (double)(countries - 1);
                return d < 0.0 ? 0.0 : (d > 1.0 ? 1.0 : d);
            }
        }

        /// <summary>The owned node ids (do not mutate).</summary>
        public static ICollection<string> OwnedIds => Owned();

        public static bool Owns(string nodeId) => nodeId != null && Owned().Contains(nodeId);

        public static SkillState StateOf(SkillNode node)
        {
            if (node == null) return SkillState.Locked;
            if (Owned().Contains(node.Id)) return SkillState.Owned;
            return SkillTree.PrerequisitesMet(node, Owned()) ? SkillState.Available : SkillState.Locked;
        }

        /// <summary>Available and affordable.</summary>
        public static bool CanBuy(SkillNode node)
        {
            return StateOf(node) == SkillState.Available && node.Cost <= Credits;
        }

        /// <summary>Buys the node when CanBuy (saved at once, raises Changed). Returns whether it was bought.</summary>
        public static bool Buy(SkillNode node)
        {
            if (!CanBuy(node)) return false;
            Owned().Add(node.Id);
            Commit();
            return true;
        }

        /// <summary>Gives every credit back: no node is owned any more (saved, raises Changed).</summary>
        public static void Refund()
        {
            if (Owned().Count == 0) return;
            Owned().Clear();
            Commit();
        }

        /// <summary>
        /// What refunding that node gives back: the node itself, first, then every owned node that needs it, directly or
        /// through other owned nodes (a node never stays without one of its prerequisites), in table order. Empty when
        /// the node is not owned.
        /// </summary>
        public static List<SkillNode> RefundSet(SkillNode node)
        {
            var set = new List<SkillNode>();
            if (node == null || !Owned().Contains(node.Id)) return set;
            var ids = new HashSet<string>(StringComparer.Ordinal) { node.Id };
            set.Add(node);
            IReadOnlyList<SkillNode> nodes = SkillTree.Nodes;
            bool added = true;
            while (added)
            {
                added = false;
                for (int k = 0; k < nodes.Count; k++)
                {
                    SkillNode other = nodes[k];
                    if (ids.Contains(other.Id) || !owned.Contains(other.Id) || other.Requires == null) continue;
                    for (int r = 0; r < other.Requires.Count; r++)
                    {
                        if (!ids.Contains(other.Requires[r])) continue;
                        ids.Add(other.Id);
                        added = true;
                        break;
                    }
                }
            }
            for (int k = 0; k < nodes.Count; k++)
            {
                if (nodes[k].Id != node.Id && ids.Contains(nodes[k].Id)) set.Add(nodes[k]);
            }
            return set;
        }

        /// <summary>The credits given back by refunding that node: its cost and the cost of the rest of RefundSet.</summary>
        public static int RefundValue(SkillNode node)
        {
            int total = 0;
            foreach (SkillNode n in RefundSet(node)) total += n.Cost;
            return total;
        }

        /// <summary>
        /// Refunds one node and every owned node that needs it (RefundSet; saved at once, raises Changed). Returns the
        /// credits given back, 0 when the node was not owned.
        /// </summary>
        public static int Refund(SkillNode node)
        {
            List<SkillNode> set = RefundSet(node);
            if (set.Count == 0) return 0;
            int total = 0;
            for (int k = 0; k < set.Count; k++)
            {
                owned.Remove(set[k].Id);
                total += set[k].Cost;
            }
            Commit();
            return total;
        }

        /// <summary>The highest owned level of a skill (a SkillIds constant), 0 when not unlocked.</summary>
        public static int LevelOf(string skill) => SkillTree.LevelOf(skill, Owned());

        /// <summary>The human's skills in a round played with the tree: SkillTree.Resolve of the owned nodes (a new instance).</summary>
        public static PlayerSkills HumanSkills() => SkillTree.Resolve(Owned());

        private static HashSet<string> Owned()
        {
            if (owned != null) return owned;
            owned = new HashSet<string>();
            string stored = null;
            try { stored = PlayerPrefs.GetString(storageKey, ""); }
            catch (Exception e) { Debug.LogWarning("[PainterIO] Skill progress load failed: " + e.Message); }
            if (!string.IsNullOrEmpty(stored))
            {
                string[] ids = stored.Split(',');
                for (int k = 0; k < ids.Length; k++)
                {
                    if (SkillTree.Find(ids[k]) != null) owned.Add(ids[k]);
                }
            }
            Sanitize();
            return owned;
        }

        /// <summary>
        /// Drops nodes whose prerequisites are missing, then everything when the nodes cost more than every credit the human
        /// can spend (AffordableTotal: conquests, ad bonus credits, bonus level credits).
        /// </summary>
        private static bool Sanitize()
        {
            bool changed = false;
            bool removed = true;
            while (removed)
            {
                removed = false;
                IReadOnlyList<SkillNode> nodes = SkillTree.Nodes;
                for (int k = 0; k < nodes.Count; k++)
                {
                    if (owned.Contains(nodes[k].Id) && !SkillTree.PrerequisitesMet(nodes[k], owned))
                    {
                        owned.Remove(nodes[k].Id);
                        removed = true;
                        changed = true;
                    }
                }
            }
            if (SkillTree.CostOf(owned) > AffordableTotal && owned.Count > 0)
            {
                owned.Clear();
                changed = true;
            }
            return changed;
        }

        private static Dictionary<string, int> Bonus()
        {
            if (bonus != null) return bonus;
            bonus = new Dictionary<string, int>(StringComparer.Ordinal);
            string stored = null;
            try { stored = PlayerPrefs.GetString(storageKey + ".bonus", ""); }
            catch (Exception e) { Debug.LogWarning("[PainterIO] Bonus credits load failed: " + e.Message); }
            if (!string.IsNullOrEmpty(stored))
            {
                string[] entries = stored.Split(',');
                for (int k = 0; k < entries.Length; k++)
                {
                    string[] parts = entries[k].Split(':');
                    if (parts.Length == 2 && parts[0].Length > 0 && int.TryParse(parts[1], out int credits) && credits > 0)
                        bonus[parts[0]] = Math.Min(credits, 5);
                }
            }
            return bonus;
        }

        private static void SaveBonus()
        {
            if (bonus == null) return;
            var entries = new List<string>();
            foreach (KeyValuePair<string, int> kv in bonus) entries.Add(kv.Key + ":" + kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            entries.Sort(string.CompareOrdinal);
            try
            {
                PlayerPrefs.SetString(storageKey + ".bonus", string.Join(",", entries));
                PlayerPrefs.Save();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] Bonus credits save failed: " + e.Message);
            }
        }

        private static void OnCampaignChanged()
        {
            // Nothing to do for the bonus credits: only the countries still conquered count (BonusCredits), so a campaign
            // reset takes them back and winning such a country again gives its bonus back.
            if (owned != null && Sanitize()) Save();
            Changed?.Invoke();
        }

        private static void OnBonusLevelChanged()
        {
            // A credit bought with coins adds one; BonusLevelProgress.Reset (or a campaign back to 0 wins, which clears the
            // bought credits) can take some back, so the owned nodes are checked again before the screens refresh.
            if (owned != null && Sanitize()) Save();
            Changed?.Invoke();
        }

        private static void Commit()
        {
            Save();
            Changed?.Invoke();
        }

        private static void Save()
        {
            if (owned == null) return;
            var ids = new List<string>(owned);
            ids.Sort(string.CompareOrdinal);
            try
            {
                PlayerPrefs.SetString(storageKey, string.Join(",", ids));
                PlayerPrefs.Save();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] Skill progress save failed: " + e.Message);
            }
        }
    }
}
