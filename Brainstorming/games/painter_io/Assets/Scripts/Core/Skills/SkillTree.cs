// The skill tree of the campaign (designer validation 2026-12-01, docs/skills/SKILLS_CONTRACT.md). THIS TABLE IS THE
// SOURCE OF TRUTH for the nodes, their costs, prerequisites and effects (docs/europe/skill-tree.json is superseded).
// 28 nodes, 129 credits; a first win on a country gives CreditsPerWin credits, so the tree completes at the 43rd of
// the 46 countries. Pure C#: the runtime (SkillProgress) stores what the human bought, BotSkillDraw draws what a bot has.
using System;
using System.Collections.Generic;

namespace PainterIO.Core
{
    /// <summary>The four branches of the tree (one color each in the screen).</summary>
    public enum SkillBranch { Mobility = 0, Expansion = 1, Clash = 2, Protection = 3 }

    /// <summary>The PlayerSkills value a node sets.</summary>
    public enum SkillParam
    {
        HomeSpeedFactor, ContactScale, CoalescenceMaxHoleArea, PropagationInterval, PropagationRings, InheritanceShare,
        KillSpeedBoostPerKill, KillSpeedBoostCap, KillShieldDuration, SelfCross, Lasso,
        BoostDuration, BoostSpawnInterval, ShieldDuration, ShieldSpawnInterval, BorderRideFactor,
    }

    /// <summary>
    /// Ids of the skills (the tracks of the tree). Same strings as the runtime PowerIds where a power of that name exists,
    /// so the names, descriptions, icons and demo videos of the powers page are reused ("power.&lt;Id&gt;.name" / ".desc").
    /// </summary>
    public static class SkillIds
    {
        public const string Conduction = "Conduction";
        public const string BoostBonus = "BoostBonus";
        public const string Coalescence = "Coalescence";
        public const string Propagation = "Propagation";
        public const string SelfCross = "SelfCross";
        public const string Lasso = "Lasso";
        public const string ArcReach = "ArcReach";
        public const string KillInheritance = "KillInheritance";
        public const string KillSpeedBoost = "KillSpeedBoost";
        public const string ShieldBonus = "ShieldBonus";
        public const string KillShield = "KillShield";
        public const string BorderRide = "BorderRide";
    }

    /// <summary>One value a node sets (a bool param is on when Value is not 0).</summary>
    public struct SkillEffect
    {
        public readonly SkillParam Param;
        public readonly double Value;

        public SkillEffect(SkillParam param, double value)
        {
            Param = param;
            Value = value;
        }
    }

    /// <summary>One node of the tree: bought once, for Cost credits, when every node of Requires is owned.</summary>
    public sealed class SkillNode
    {
        /// <summary>Stable id (saved): "conduction-2", "boost-rate-2", ...</summary>
        public readonly string Id;
        public readonly SkillBranch Branch;

        /// <summary>The skill (track) this node belongs to: a SkillIds constant.</summary>
        public readonly string Skill;

        /// <summary>1 for the node that unlocks the skill, 2, 3 for its upgrades (two upgrades of different values may share a level).</summary>
        public readonly int Level;
        public readonly int Cost;

        /// <summary>Ids of the nodes that must ALL be owned first (empty: purchasable from the start).</summary>
        public readonly IReadOnlyList<string> Requires;

        /// <summary>The PlayerSkills values this node sets (it replaces the value of a lower level of the same param).</summary>
        public readonly IReadOnlyList<SkillEffect> Effects;

        /// <summary>
        /// False when the bot AI cannot make use of this node: BotSkillDraw never gives it to a bot. Owned by the bot AI
        /// (set it in the table below).
        /// </summary>
        public readonly bool BotUsable;

        internal SkillNode(string id, SkillBranch branch, string skill, int level, int cost, string[] requires, bool botUsable,
                           SkillEffect[] effects)
        {
            Id = id;
            Branch = branch;
            Skill = skill;
            Level = level;
            Cost = cost;
            Requires = Array.AsReadOnly(requires ?? Array.Empty<string>());
            Effects = Array.AsReadOnly(effects ?? Array.Empty<SkillEffect>());
            BotUsable = botUsable;
        }

        /// <summary>True when this node unlocks its skill (no lower level of the same skill exists).</summary>
        public bool UnlocksSkill => Level == 1;
    }

    public static class SkillTree
    {
        /// <summary>Credits given by the FIRST win on a country (replaying a won country gives none).</summary>
        public const int CreditsPerWin = 3;

        private static readonly SkillNode[] nodes = Build();

        /// <summary>Every node, branch by branch, a prerequisite always before the nodes that need it.</summary>
        public static IReadOnlyList<SkillNode> Nodes => nodes;

        /// <summary>Sum of every cost (129).</summary>
        public static int TotalCost
        {
            get
            {
                int total = 0;
                for (int k = 0; k < nodes.Length; k++) total += nodes[k].Cost;
                return total;
            }
        }

        /// <summary>The node of that id, or null.</summary>
        public static SkillNode Find(string id)
        {
            for (int k = 0; k < nodes.Length; k++)
            {
                if (nodes[k].Id == id) return nodes[k];
            }
            return null;
        }

        /// <summary>True when every prerequisite of the node is in 'owned'.</summary>
        public static bool PrerequisitesMet(SkillNode node, ICollection<string> owned)
        {
            if (node == null) return false;
            for (int k = 0; k < node.Requires.Count; k++)
            {
                if (owned == null || !owned.Contains(node.Requires[k])) return false;
            }
            return true;
        }

        /// <summary>Total cost of the owned nodes (unknown ids count for nothing).</summary>
        public static int CostOf(ICollection<string> owned)
        {
            int total = 0;
            for (int k = 0; k < nodes.Length; k++)
            {
                if (owned != null && owned.Contains(nodes[k].Id)) total += nodes[k].Cost;
            }
            return total;
        }

        /// <summary>
        /// The skills of a participant who owns these nodes. Nodes apply in table order, so the highest owned level of a
        /// value wins. Unknown ids are ignored; an empty or null set gives PlayerSkills.None.
        /// </summary>
        public static PlayerSkills Resolve(ICollection<string> owned)
        {
            var s = PlayerSkills.None;
            if (owned == null) return s;
            for (int k = 0; k < nodes.Length; k++)
            {
                if (!owned.Contains(nodes[k].Id)) continue;
                for (int e = 0; e < nodes[k].Effects.Count; e++) Apply(s, nodes[k].Effects[e]);
            }
            return s;
        }

        /// <summary>The highest owned level of a skill (0 when none of its nodes is owned).</summary>
        public static int LevelOf(string skill, ICollection<string> owned)
        {
            int level = 0;
            for (int k = 0; k < nodes.Length; k++)
            {
                if (nodes[k].Skill == skill && owned != null && owned.Contains(nodes[k].Id) && nodes[k].Level > level) level = nodes[k].Level;
            }
            return level;
        }

        /// <summary>
        /// Shared skills (designer rule 2026-12-01): the field bonuses. What the HUMAN buys puts the bonus on the field for
        /// EVERYONE (same spawn interval, same duration for whoever picks it up), so a bot never buys these nodes and its
        /// budget does not count the credits the human spent on them (BotSkillDraw, SharedCostOf).
        /// </summary>
        public static bool IsShared(string skill) => skill == SkillIds.BoostBonus || skill == SkillIds.ShieldBonus;

        /// <summary>Total cost of the owned nodes of the shared skills.</summary>
        public static int SharedCostOf(ICollection<string> owned)
        {
            int total = 0;
            for (int k = 0; k < nodes.Length; k++)
            {
                if (IsShared(nodes[k].Skill) && owned != null && owned.Contains(nodes[k].Id)) total += nodes[k].Cost;
            }
            return total;
        }

        /// <summary>Copies the shared (field bonus) values of 'from' into 'to': every participant of a round gets the human's.</summary>
        public static void CopyShared(PlayerSkills from, PlayerSkills to)
        {
            if (from == null || to == null) return;
            to.BoostDuration = from.BoostDuration;
            to.BoostSpawnInterval = from.BoostSpawnInterval;
            to.ShieldDuration = from.ShieldDuration;
            to.ShieldSpawnInterval = from.ShieldSpawnInterval;
        }

        private static void Apply(PlayerSkills s, SkillEffect e)
        {
            switch (e.Param)
            {
                case SkillParam.HomeSpeedFactor: s.HomeSpeedFactor = e.Value; break;
                case SkillParam.ContactScale: s.ContactScale = e.Value; break;
                case SkillParam.CoalescenceMaxHoleArea: s.CoalescenceMaxHoleArea = e.Value; break;
                case SkillParam.PropagationInterval: s.PropagationInterval = e.Value; break;
                case SkillParam.PropagationRings: s.PropagationRings = (int)Math.Round(e.Value); break;
                case SkillParam.InheritanceShare: s.InheritanceShare = e.Value; break;
                case SkillParam.KillSpeedBoostPerKill: s.KillSpeedBoostPerKill = e.Value; break;
                case SkillParam.KillSpeedBoostCap: s.KillSpeedBoostCap = e.Value; break;
                case SkillParam.KillShieldDuration: s.KillShieldDuration = e.Value; break;
                case SkillParam.SelfCross: s.SelfCross = e.Value != 0.0; break;
                case SkillParam.Lasso: s.Lasso = e.Value != 0.0; break;
                case SkillParam.BoostDuration: s.BoostDuration = e.Value; break;
                case SkillParam.BoostSpawnInterval: s.BoostSpawnInterval = e.Value; break;
                case SkillParam.ShieldDuration: s.ShieldDuration = e.Value; break;
                case SkillParam.ShieldSpawnInterval: s.ShieldSpawnInterval = e.Value; break;
                case SkillParam.BorderRideFactor: s.BorderRideFactor = e.Value; break;
            }
        }

        private static SkillEffect E(SkillParam param, double value) => new SkillEffect(param, value);

        private static SkillNode N(string id, SkillBranch branch, string skill, int level, int cost, string[] requires,
                                   params SkillEffect[] effects)
        {
            return new SkillNode(id, branch, skill, level, cost, requires, true, effects);
        }

        /// <summary>A node the bot AI cannot use (never drawn for a bot).</summary>
        private static SkillNode HumanOnly(string id, SkillBranch branch, string skill, int level, int cost, string[] requires,
                                           params SkillEffect[] effects)
        {
            return new SkillNode(id, branch, skill, level, cost, requires, false, effects);
        }

        private static string[] Req(params string[] ids) => ids;

        private static SkillNode[] Build()
        {
            const SkillBranch mob = SkillBranch.Mobility, exp = SkillBranch.Expansion, cla = SkillBranch.Clash, pro = SkillBranch.Protection;
            return new[]
            {
                // Mobility (27 credits).
                N("conduction-1", mob, SkillIds.Conduction, 1, 3, Req(), E(SkillParam.HomeSpeedFactor, 1.15)),
                N("conduction-2", mob, SkillIds.Conduction, 2, 4, Req("conduction-1"), E(SkillParam.HomeSpeedFactor, 1.30)),
                N("conduction-3", mob, SkillIds.Conduction, 3, 6, Req("conduction-2"), E(SkillParam.HomeSpeedFactor, 1.50)),
                N("boost-1", mob, SkillIds.BoostBonus, 1, 3, Req("conduction-1"),
                    E(SkillParam.BoostDuration, 3), E(SkillParam.BoostSpawnInterval, 30)),
                N("boost-duration-2", mob, SkillIds.BoostBonus, 2, 3, Req("boost-1"), E(SkillParam.BoostDuration, 5)),
                N("boost-duration-3", mob, SkillIds.BoostBonus, 3, 5, Req("boost-duration-2"), E(SkillParam.BoostDuration, 8)),
                N("boost-rate-2", mob, SkillIds.BoostBonus, 2, 3, Req("boost-1"), E(SkillParam.BoostSpawnInterval, 20)),


                // Expansion (38 credits).
                N("coalescence-1", exp, SkillIds.Coalescence, 1, 3, Req(), E(SkillParam.CoalescenceMaxHoleArea, 8)),
                N("propagation-1", exp, SkillIds.Propagation, 1, 5, Req("coalescence-1"),
                    E(SkillParam.PropagationInterval, 10), E(SkillParam.PropagationRings, 1)),
                N("propagation-2", exp, SkillIds.Propagation, 2, 5, Req("propagation-1"), E(SkillParam.PropagationInterval, 7)),
                N("propagation-3", exp, SkillIds.Propagation, 3, 6, Req("propagation-2"), E(SkillParam.PropagationInterval, 5)),
                N("propagation-rings-2", exp, SkillIds.Propagation, 4, 9, Req("propagation-3"), E(SkillParam.PropagationRings, 2)),
                N("selfcross-1", exp, SkillIds.SelfCross, 1, 3, Req(), E(SkillParam.SelfCross, 1)),
                N("lasso-1", exp, SkillIds.Lasso, 1, 7, Req("selfcross-1"), E(SkillParam.Lasso, 1)),

                // Clash (40 credits).
                N("arc-1", cla, SkillIds.ArcReach, 1, 3, Req(), E(SkillParam.ContactScale, 1.2)),
                N("arc-2", cla, SkillIds.ArcReach, 2, 4, Req("arc-1"), E(SkillParam.ContactScale, 1.5)),
                N("arc-3", cla, SkillIds.ArcReach, 3, 6, Req("arc-2"), E(SkillParam.ContactScale, 2.0)),
                N("inheritance-1", cla, SkillIds.KillInheritance, 1, 7, Req("arc-1"), E(SkillParam.InheritanceShare, 1.0)),
                N("killspeed-1", cla, SkillIds.KillSpeedBoost, 1, 4, Req("inheritance-1"),
                    E(SkillParam.KillSpeedBoostPerKill, 0.10), E(SkillParam.KillSpeedBoostCap, 0.30)),
                // Border ride (designer request 2026-12-01, rule v2.3): faster and faster along the border of the country,
                // up to x3. It sits in this branch because its quadrant is the one with room on a phone screen.
                N("borderride-1", cla, SkillIds.BorderRide, 1, 3, Req(), E(SkillParam.BorderRideFactor, 1.5)),
                N("borderride-2", cla, SkillIds.BorderRide, 2, 5, Req("borderride-1"), E(SkillParam.BorderRideFactor, 2.0)),
                N("borderride-3", cla, SkillIds.BorderRide, 3, 8, Req("borderride-2"), E(SkillParam.BorderRideFactor, 3.0)),

                // Protection (24 credits).
                N("shield-1", pro, SkillIds.ShieldBonus, 1, 3, Req(),
                    E(SkillParam.ShieldDuration, 3), E(SkillParam.ShieldSpawnInterval, 30)),
                N("shield-duration-2", pro, SkillIds.ShieldBonus, 2, 4, Req("shield-1"), E(SkillParam.ShieldDuration, 5)),
                N("shield-duration-3", pro, SkillIds.ShieldBonus, 3, 5, Req("shield-duration-2"), E(SkillParam.ShieldDuration, 7)),
                N("shield-rate-2", pro, SkillIds.ShieldBonus, 2, 3, Req("shield-1"), E(SkillParam.ShieldSpawnInterval, 20)),
                N("killshield-1", pro, SkillIds.KillShield, 1, 4, Req("shield-1", "inheritance-1"), E(SkillParam.KillShieldDuration, 3)),
                N("killshield-2", pro, SkillIds.KillShield, 2, 5, Req("killshield-1"), E(SkillParam.KillShieldDuration, 5)),
            };
        }
    }
}
