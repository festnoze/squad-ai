// The human's skill tree state (docs/skills/SKILLS_CONTRACT.md): the two menu options (skill tree mode, biome mix), the
// credits and the owned nodes. Credits are DERIVED from the campaign: SkillTree.CreditsPerWin per conquered country
// (EuropeProgress.Current.WonCount), so the test hooks and a campaign reset need no extra bookkeeping; only the owned
// node ids are saved (PlayerPrefs key "pio.skills.owned", comma separated). When the owned nodes cost more than the
// credits earned (the campaign was reset), every node is dropped.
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

        /// <summary>Raised after a purchase, a refund, a reload, and when the campaign (so the credits) changes.</summary>
        public static event Action Changed;

        static SkillProgress()
        {
            EuropeProgress.Changed += OnCampaignChanged;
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
            }
        }

        /// <summary>Credits earned since the start of the campaign: CreditsPerWin per conquered country.</summary>
        public static int CreditsEarned => SkillTree.CreditsPerWin * EuropeProgress.Current.WonCount;

        /// <summary>Cost of the owned nodes.</summary>
        public static int CreditsSpent => SkillTree.CostOf(Owned());

        /// <summary>Credits left to spend.</summary>
        public static int Credits => Math.Max(0, CreditsEarned - CreditsSpent);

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

        /// <summary>Drops nodes whose prerequisites are missing, then everything when the nodes cost more than the credits earned.</summary>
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
            if (SkillTree.CostOf(owned) > CreditsEarned && owned.Count > 0)
            {
                owned.Clear();
                changed = true;
            }
            return changed;
        }

        private static void OnCampaignChanged()
        {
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
