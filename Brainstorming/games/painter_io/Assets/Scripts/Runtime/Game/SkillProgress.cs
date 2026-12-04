// The human's skill tree state (docs/skills/SKILLS_CONTRACT.md, docs/skills/EVOLVING_SKILLS.md): the two menu options
// (skill tree mode, biome mix), the credits and the LEVEL of each node (rule v2.13, evolving skills). Credits are DERIVED
// from the campaign: SkillTree.CreditsPerWin per conquered country (EuropeProgress.Current.WonCount), so the test hooks and
// a campaign reset need no extra bookkeeping; only the levels are saved (PlayerPrefs key "pio.skills.owned", entries
// "nodeId:level" separated by commas, sorted). A save of the old format (rule v2.12: the owned node ids, "conduction-2,...")
// is converted on load (SkillTree.ConvertOldIds) and saved back in the new format. Two more sources add spendable credits
// for the human only: the rewarded ad bonus credits (BonusCredits) and the credits bought with the coins of the bonus
// levels (BonusLevelProgress.Credits = BoughtCredits, rule v2.7). When the levels cost more than every spendable credit
// (the campaign was reset), every level is dropped.
using System;
using System.Collections.Generic;
using System.Globalization;
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    /// <summary>
    /// Locked: a prerequisite is missing. Available: prerequisites met, level 0 (buyable when the credits allow). Owned:
    /// level 1 or more (an evolving node under its safety stop can still be bought: CanBuy).
    /// </summary>
    public enum SkillState { Locked, Available, Owned }

    public static class SkillProgress
    {
        /// <summary>PlayerPrefs key of the levels ("nodeId:level" entries; the old format held node ids under the same key).</summary>
        public const string PrefsKey = "pio.skills.owned";

        private const string TreeOnPref = "SkillTree.On";
        private const string BiomeMixPref = "BiomeMix.On";

        private static string storageKey = PrefsKey;
        // The level of each node bought (only levels of 1 or more are kept).
        private static Dictionary<string, int> levels;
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

        /// <summary>Tests only: another PlayerPrefs key (null restores PrefsKey); the levels reload from it.</summary>
        public static string StorageKey
        {
            get => storageKey;
            set
            {
                storageKey = string.IsNullOrEmpty(value) ? PrefsKey : value;
                levels = null;
                bonus = null;
            }
        }

        /// <summary>Credits earned since the start of the campaign: CreditsPerWin per conquered country.</summary>
        public static int CreditsEarned => SkillTree.CreditsPerWin * EuropeProgress.Current.WonCount;

        /// <summary>Credits spent: the sum over the nodes of level x cost.</summary>
        public static int CreditsSpent => SkillTree.CostOf(Levels());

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
        /// (BonusLevelProgress.Credits = BoughtCredits), minus the credits spent. The bought credits are the human's alone,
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
        public static int BotCredits => Math.Max(0, CreditsEarned - SkillTree.SharedCostOf(Levels()));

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

        /// <summary>The level of every node bought (1 or more; a missing id is level 0). Do not mutate.</summary>
        public static IReadOnlyDictionary<string, int> NodeLevels => Levels();

        /// <summary>The level of that node, 0 when not bought (never above its safety stop).</summary>
        public static int LevelOf(SkillNode node) => SkillTree.LevelOf(node, Levels());

        /// <summary>The level of the node of that id (a SkillTree node id such as "conduction"), 0 when not bought or unknown.</summary>
        public static int LevelOf(string nodeId) => SkillTree.LevelOf(nodeId, Levels());

        /// <summary>True when the node of that id has level 1 or more.</summary>
        public static bool Owns(string nodeId) => nodeId != null && LevelOf(nodeId) >= 1;

        /// <summary>True when the node is bought up to its safety stop ("MAX": it cannot be bought further).</summary>
        public static bool IsAtStop(SkillNode node) => node != null && node.IsAtStop(LevelOf(node));

        public static SkillState StateOf(SkillNode node)
        {
            if (node == null) return SkillState.Locked;
            if (LevelOf(node) >= 1) return SkillState.Owned;
            return SkillTree.PrerequisitesMet(node, Levels()) ? SkillState.Available : SkillState.Locked;
        }

        /// <summary>
        /// One more level can be bought: prerequisites met (Available, or Owned for an evolving node), under the safety
        /// stop, and the cost of one level within the credits left.
        /// </summary>
        public static bool CanBuy(SkillNode node)
        {
            return node != null && SkillTree.CanRaise(node, Levels()) && node.Cost <= Credits;
        }

        /// <summary>Buys one level of the node when CanBuy (saved at once, raises Changed). Returns whether it was bought.</summary>
        public static bool Buy(SkillNode node)
        {
            if (!CanBuy(node)) return false;
            Levels()[node.Id] = LevelOf(node) + 1;
            Commit();
            return true;
        }

        /// <summary>Gives every credit back: every level goes back to 0 (saved, raises Changed).</summary>
        public static void Refund()
        {
            if (Levels().Count == 0) return;
            Levels().Clear();
            Commit();
        }

        /// <summary>
        /// What refunding ONE level of that node gives back: the node itself, first; when that takes it back to level 0
        /// (it is at level 1), also every owned node that needs it, directly or through other owned nodes (a node never
        /// stays without one of its prerequisites), in table order, each with all its levels. Empty when the node is not
        /// owned.
        /// </summary>
        public static List<SkillNode> RefundSet(SkillNode node)
        {
            var set = new List<SkillNode>();
            int level = LevelOf(node);
            if (level <= 0) return set;
            set.Add(node);
            if (level > 1) return set;
            var ids = new HashSet<string>(StringComparer.Ordinal) { node.Id };
            IReadOnlyList<SkillNode> nodes = SkillTree.Nodes;
            bool added = true;
            while (added)
            {
                added = false;
                for (int k = 0; k < nodes.Count; k++)
                {
                    SkillNode other = nodes[k];
                    if (ids.Contains(other.Id) || LevelOf(other) <= 0 || other.Requires == null) continue;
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

        /// <summary>
        /// The credits one member of RefundSet(refunded) gives back: one level (its cost) for the refunded node itself,
        /// every level (level x cost) for a node that goes with it. 0 for a node not owned.
        /// </summary>
        public static int RefundCredits(SkillNode member, SkillNode refunded)
        {
            if (member == null || LevelOf(member) <= 0) return 0;
            return refunded != null && member.Id == refunded.Id ? member.Cost : member.CostOfLevels(LevelOf(member));
        }

        /// <summary>The credits given back by refunding one level of that node: RefundCredits of every member of RefundSet.</summary>
        public static int RefundValue(SkillNode node)
        {
            int total = 0;
            foreach (SkillNode n in RefundSet(node)) total += RefundCredits(n, node);
            return total;
        }

        /// <summary>
        /// Refunds ONE level of the node; at level 1 the node goes back to 0 and every owned node that needs it goes with
        /// it, all its levels (RefundSet; saved at once, raises Changed). Returns the credits given back, 0 when the node
        /// was not owned.
        /// </summary>
        public static int Refund(SkillNode node)
        {
            List<SkillNode> set = RefundSet(node);
            if (set.Count == 0) return 0;
            int total = 0;
            for (int k = 0; k < set.Count; k++) total += RefundCredits(set[k], node);
            Dictionary<string, int> map = Levels();
            int left = LevelOf(node) - 1;
            if (left > 0) map[node.Id] = left;
            else map.Remove(node.Id);
            for (int k = 1; k < set.Count; k++) map.Remove(set[k].Id);
            Commit();
            return total;
        }

        /// <summary>The human's skills in a round played with the tree: SkillTree.Resolve of the levels (a new instance).</summary>
        public static PlayerSkills HumanSkills() => SkillTree.Resolve(Levels());

        /// <summary>
        /// The levels, loaded on first use. Each comma separated entry is "nodeId:level" (the format of rule v2.13) or, in
        /// a save of the old format, a node id of rule v2.12: the old ids are converted together (SkillTree.ConvertOldIds,
        /// with the credits the human can spend, so a save that fitted them still fits) and the result is saved back in the
        /// new format at once, under a test key always, under the player's own key only while the game plays and
        /// SaveData.MemoryOnly is off (an EditMode test never rewrites the player's save; until it is rewritten the old
        /// save converts again at each load). Unknown ids are dropped, a level above the safety stop counts as the stop.
        /// </summary>
        private static Dictionary<string, int> Levels()
        {
            if (levels != null) return levels;
            levels = new Dictionary<string, int>(StringComparer.Ordinal);
            string stored = null;
            try { stored = PlayerPrefs.GetString(storageKey, ""); }
            catch (Exception e) { Debug.LogWarning("[PainterIO] Skill progress load failed: " + e.Message); }
            var oldIds = new List<string>();
            if (!string.IsNullOrEmpty(stored))
            {
                string[] entries = stored.Split(',');
                for (int k = 0; k < entries.Length; k++)
                {
                    string entry = entries[k].Trim();
                    if (entry.Length == 0) continue;
                    int colon = entry.IndexOf(':');
                    if (colon < 0)
                    {
                        oldIds.Add(entry);
                        continue;
                    }
                    SkillNode node = SkillTree.Find(entry.Substring(0, colon));
                    if (node == null || !int.TryParse(entry.Substring(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int level)
                        || level <= 0) continue;
                    levels[node.Id] = Math.Min(node.MaxLevel, Math.Max(level, LevelOf(node)));
                }
            }
            bool converted = oldIds.Count > 0;
            if (converted)
            {
                // A save that fitted the credits still fits after the conversion (the bonus levels 2 and 3 cost 2 credits
                // more than before: ConvertOldIds lowers them when needed); a save that did not fit (the campaign was
                // reset) converts as it is and Sanitize drops everything, as before.
                int budget = AffordableTotal - SkillTree.CostOf(levels);
                Dictionary<string, int> fromOld = SkillTree.OldCostOf(oldIds) <= budget ? SkillTree.ConvertOldIds(oldIds, budget) : SkillTree.ConvertOldIds(oldIds);
                foreach (KeyValuePair<string, int> kv in fromOld)
                {
                    levels.TryGetValue(kv.Key, out int have);
                    levels[kv.Key] = Math.Max(have, kv.Value);
                }
            }
            Sanitize();
            // The player's own key is rewritten only by the game itself (playing, not memory-only): an EditMode test or a
            // probe that reads the real save never writes it. A test key is always rewritten (the tests check the format).
            bool persist = storageKey != PrefsKey || (Application.isPlaying && !SaveData.MemoryOnly);
            if (converted && persist)
            {
                Save();
                Debug.Log("[PainterIO] Skill progress converted to levels: " + string.Join(",", oldIds) + " -> " + Serialize(levels));
            }
            return levels;
        }

        /// <summary>
        /// Drops (to level 0) the nodes whose prerequisites are missing, then every level when they cost more than every
        /// credit the human can spend (AffordableTotal: conquests, ad bonus credits, bonus level credits).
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
                    if (levels.ContainsKey(nodes[k].Id) && !SkillTree.PrerequisitesMet(nodes[k], levels))
                    {
                        levels.Remove(nodes[k].Id);
                        removed = true;
                        changed = true;
                    }
                }
            }
            if (SkillTree.CostOf(levels) > AffordableTotal && levels.Count > 0)
            {
                levels.Clear();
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
            foreach (KeyValuePair<string, int> kv in bonus) entries.Add(kv.Key + ":" + kv.Value.ToString(CultureInfo.InvariantCulture));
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
            if (levels != null && Sanitize()) Save();
            Changed?.Invoke();
        }

        private static void OnBonusLevelChanged()
        {
            // A credit bought with coins adds one; BonusLevelProgress.Reset (or a campaign back to 0 wins, which clears the
            // bought credits) can take some back, so the levels are checked again before the screens refresh.
            if (levels != null && Sanitize()) Save();
            Changed?.Invoke();
        }

        private static void Commit()
        {
            Save();
            Changed?.Invoke();
        }

        /// <summary>The saved text of some levels: "nodeId:level" entries, sorted by id, comma separated.</summary>
        public static string Serialize(IReadOnlyDictionary<string, int> nodeLevels)
        {
            var entries = new List<string>();
            if (nodeLevels != null)
            {
                foreach (KeyValuePair<string, int> kv in nodeLevels)
                {
                    if (kv.Value > 0) entries.Add(kv.Key + ":" + kv.Value.ToString(CultureInfo.InvariantCulture));
                }
            }
            entries.Sort(string.CompareOrdinal);
            return string.Join(",", entries);
        }

        private static void Save()
        {
            if (levels == null) return;
            try
            {
                PlayerPrefs.SetString(storageKey, Serialize(levels));
                PlayerPrefs.Save();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] Skill progress save failed: " + e.Message);
            }
        }
    }
}
