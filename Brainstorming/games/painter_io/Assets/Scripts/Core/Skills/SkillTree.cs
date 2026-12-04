// The skill tree of the campaign (rule v2.13, evolving skills: docs/skills/EVOLVING_SKILLS.md; docs/skills/SKILLS_CONTRACT.md).
// THIS TABLE IS THE SOURCE OF TRUTH for the nodes, their costs, laws, safety stops, prerequisites and effects
// (docs/europe/skill-tree.json is superseded).
// 19 nodes: 15 EVOLVING nodes, bought again and again (each purchase raises the level by one, every level costs the price
// of the first, the value follows a law of the level), and 4 UNIQUE nodes, bought once. There is no total cost of the tree
// any more: an evolving node has no end by design (designer decision 2026-12-04: no safety stop unless the simulation
// really imposes one; four nodes keep their stop (the speed guard, the border ride's cap), propagation-rings and bridge get
// a technical stop (the cost of a growth, of a band), every other evolving node has SkillTree.NoStop, a technical ceiling
// no campaign can reach). A first win on a country
// gives CreditsPerWin credits, so the 46 countries give 138 credits; the rewarded ad bonus credits
// (SkillProgress.BonusCredits, one credit per conquered country at most) and the credits bought with the coins of the bonus
// levels add to that for the human only.
// The state of a participant is a LEVEL PER NODE ID (IReadOnlyDictionary<string, int>; a missing id is level 0). A save of
// the old format (a list of node ids, one node per level) converts with ConvertOldIds.
// Pure C#: the runtime (SkillProgress) stores the human's levels, BotSkillDraw draws a bot's.
using System;
using System.Collections.Generic;

namespace PainterIO.Core
{
    /// <summary>
    /// The branches of the tree (one color each in the screen). The four first grow toward a corner; Consolidation
    /// (designer request 2026-12-03, Coalescence alone) leaves the core to the right and Tactics (rule v2.8: the safe
    /// self-crossing, the lasso, the wider bridge and the severed capture) to the left. Values are never renumbered: a
    /// new branch is appended. Rule v2.10 (designer request 2026-12-03): Bonus holds every field bonus (the speed bonus,
    /// the shield bonus, the bomb bonus) and their common spawn rate, behind one first node.
    /// </summary>
    public enum SkillBranch { Mobility = 0, Expansion = 1, Clash = 2, Protection = 3, Consolidation = 4, Tactics = 5, Bonus = 6 }

    /// <summary>The PlayerSkills value a node sets.</summary>
    public enum SkillParam
    {
        HomeSpeedFactor, ContactScale, CoalescenceMaxHoleArea, PropagationInterval, PropagationRings, InheritanceShare,
        KillSpeedBoostPerKill, KillSpeedBoostCap, KillShieldDuration, SelfCross, Lasso,
        BoostDuration, BoostSpawnInterval, ShieldDuration, ShieldSpawnInterval, BorderRideFactor,
        SeveredCapture, BridgeHalfWidth, BombRadius, BombSpawnInterval,
        // Rule v2.8 (appended, never renumbered).
        SparkSpeedFactor, AwaySpeedFactor,
        // Rule v2.10 (appended): the spawn interval COMMON to every field bonus. It sets the three PlayerSkills intervals
        // at once; no node sets BoostSpawnInterval, ShieldSpawnInterval or BombSpawnInterval alone any more.
        BonusSpawnInterval,
    }

    /// <summary>
    /// Ids of the skills (the tracks of the tree). Same strings as the runtime PowerIds where a power of that name exists,
    /// so the names, descriptions, icons and demo videos of the powers page are reused ("power.&lt;Id&gt;.name" / ".desc").
    /// Since rule v2.13 every skill has one node, except Propagation: "propagation" and "propagation-rings" (the rings of
    /// each wave) share its name, icon and demo.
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
        public const string SeveredDomain = "SeveredTerritory";   // value kept for saved data (owned skills, Strings keys, demo video)
        public const string BridgeBand = "BridgeBand";
        public const string BombBonus = "BombBonus";
        /// <summary>Rule v2.8: the spark that chases a cut trail (without it a cut trail eliminates at once, in tree mode).</summary>
        public const string Spark = "Spark";
        /// <summary>Rule v2.8: speed outside one's own domain (Conduction is the speed inside it).</summary>
        public const string AwaySpeed = "AwaySpeed";
        /// <summary>
        /// Rule v2.10: the field bonuses as a whole. Its first level makes the three bonuses appear (speed, shield, bomb),
        /// its next levels make every bonus appear more often.
        /// </summary>
        public const string FieldBonus = "FieldBonus";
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

    /// <summary>Rule v2.13: a node bought once (Unique) or again and again, one level per purchase (Evolving).</summary>
    public enum SkillNodeKind { Unique = 0, Evolving = 1 }

    /// <summary>
    /// Rule v2.13: the closed set of laws that give a value from a level n &gt;= 1 (docs/skills/EVOLVING_SKILLS.md section
    /// 3). Constant: A. Linear: A + B n (B may be negative; A = 0 gives the kill speed ceiling, 0.3 n). Interval: an
    /// interval whose frequency grows linearly, A / (1 + B (n - 1)) (A at level 1, never 0). Approach: A + B / n (tends to
    /// A without reaching it).
    /// </summary>
    public enum SkillLawKind { Constant = 0, Linear = 1, Interval = 2, Approach = 3 }

    /// <summary>A law of the level (see SkillLawKind). Data only: the node table describes every law with it.</summary>
    public readonly struct SkillLaw
    {
        public readonly SkillLawKind Kind;
        public readonly double A, B;

        public SkillLaw(SkillLawKind kind, double a, double b)
        {
            Kind = kind;
            A = a;
            B = b;
        }

        /// <summary>The value at level n (a level below 1 counts as 1: level 0 means "not bought", see SkillNode).</summary>
        public double At(int level)
        {
            int n = Math.Max(1, level);
            switch (Kind)
            {
                case SkillLawKind.Linear: return A + B * n;
                case SkillLawKind.Interval: return A / (1.0 + B * (n - 1));
                case SkillLawKind.Approach: return A + B / n;
                default: return A;
            }
        }
    }

    /// <summary>One PlayerSkills value a node sets, and the law that gives it from the node's level.</summary>
    public readonly struct SkillLawEffect
    {
        public readonly SkillParam Param;
        public readonly SkillLaw Law;

        public SkillLawEffect(SkillParam param, SkillLaw law)
        {
            Param = param;
            Law = law;
        }

        /// <summary>The effect at that level (level &gt;= 1).</summary>
        public SkillEffect At(int level) => new SkillEffect(Param, Law.At(level));
    }

    /// <summary>
    /// Rule v2.13: how the screen writes the value a node shows (SkillNode.ShownValueAt). Factor: "x1.4" (the value is
    /// the factor). Seconds: a duration, "5 s". Interval: seconds between two events, "every 20 s". Count: a whole number
    /// ("3 rings"). Distance: u. Area: u^2. Percent: the value is a share, 0.3 for "+30 %". None: nothing to show (an
    /// on / off unique node).
    /// </summary>
    public enum SkillValueKind { None = 0, Factor = 1, Seconds = 2, Interval = 3, Count = 4, Distance = 5, Area = 6, Percent = 7 }

    /// <summary>
    /// One node of the tree (rule v2.13). A UNIQUE node is bought once for Cost credits (MaxLevel 1). An EVOLVING node has
    /// a level from 0 (not bought) to MaxLevel (its safety stop, SkillTree.NoStop when it has none): each purchase raises
    /// it by one for Cost credits, and every value it sets follows a law of the level (Laws). A node can be bought when
    /// every node of Requires has level 1 or more and its own level is under MaxLevel.
    /// </summary>
    public sealed class SkillNode
    {
        /// <summary>Stable id (saved): "conduction", "bonus", "selfcross-1" (the unique nodes kept their ids), ...</summary>
        public readonly string Id;
        public readonly SkillBranch Branch;

        /// <summary>The skill (track) this node belongs to: a SkillIds constant (one node per skill, two for Propagation).</summary>
        public readonly string Skill;

        public readonly SkillNodeKind Kind;

        /// <summary>Credits per level (the price of a unique node). Every level of an evolving node costs the same.</summary>
        public readonly int Cost;

        /// <summary>
        /// The safety stop: the highest level that can be bought (1 for a unique node). Not a design limit: the laws go on.
        /// Since 2026-12-04 an evolving node has a stop only where the simulation imposes one (EVOLVING_SKILLS section 4);
        /// the others carry SkillTree.NoStop, a technical ceiling far above what a campaign can pay (see HasStop).
        /// </summary>
        public readonly int MaxLevel;

        /// <summary>Ids of the nodes that must ALL have level 1 or more first (empty: purchasable from the start).</summary>
        public readonly IReadOnlyList<string> Requires;

        /// <summary>The PlayerSkills values this node sets and their laws, the value it shows first.</summary>
        public readonly IReadOnlyList<SkillLawEffect> Laws;

        /// <summary>
        /// False when the bot AI cannot make use of this node: BotSkillDraw never gives it to a bot. Owned by the bot AI
        /// (set it in the table below).
        /// </summary>
        public readonly bool BotUsable;

        /// <summary>How the screen writes the value this node shows (None: an on / off node, nothing to show).</summary>
        public readonly SkillValueKind ShownKind;

        /// <summary>The value shown at level 0 (the value without the skill, or what the nodes before it give).</summary>
        public readonly double ShownBase;

        internal SkillNode(string id, SkillBranch branch, string skill, SkillNodeKind kind, int cost, int maxLevel, string[] requires,
                           bool botUsable, SkillValueKind shownKind, double shownBase, SkillLawEffect[] laws)
        {
            Id = id;
            Branch = branch;
            Skill = skill;
            Kind = kind;
            Cost = cost;
            MaxLevel = kind == SkillNodeKind.Unique ? 1 : Math.Max(1, maxLevel);
            Requires = Array.AsReadOnly(requires ?? Array.Empty<string>());
            Laws = Array.AsReadOnly(laws ?? Array.Empty<SkillLawEffect>());
            BotUsable = botUsable;
            ShownKind = Laws.Count > 0 ? shownKind : SkillValueKind.None;
            ShownBase = shownBase;
        }

        public bool IsEvolving => Kind == SkillNodeKind.Evolving;

        /// <summary>
        /// True when the node has a real stop: a unique node (bought once) or an evolving node whose MaxLevel is a safety
        /// stop the simulation imposes. False for an evolving node without a stop (MaxLevel is SkillTree.NoStop).
        /// </summary>
        public bool HasStop => MaxLevel < SkillTree.NoStop;

        /// <summary>
        /// True when that level is the safety stop or above it: the node cannot be bought further ("MAX"). For a node
        /// without a stop this only happens at SkillTree.NoStop, which no campaign can pay.
        /// </summary>
        public bool IsAtStop(int level) => level >= MaxLevel;

        /// <summary>The credits of that many levels: levels x Cost (0 for 0 or less).</summary>
        public int CostOfLevels(int levels) => Math.Max(0, levels) * Cost;

        /// <summary>The PlayerSkills param of the shown value (the first law); meaningful only when ShownKind is not None.</summary>
        public SkillParam ShownParam => Laws.Count > 0 ? Laws[0].Param : default;

        /// <summary>The values this node sets at that level, in law order (empty at level 0 or less). Not clamped to MaxLevel.</summary>
        public SkillEffect[] EffectsAt(int level)
        {
            if (level <= 0) return Array.Empty<SkillEffect>();
            var effects = new SkillEffect[Laws.Count];
            for (int k = 0; k < effects.Length; k++) effects[k] = Laws[k].At(level);
            return effects;
        }

        /// <summary>
        /// The value this node shows at that level (the first law): ShownBase at level 0 or less, else the law. The screen
        /// shows ShownValueAt(level) -&gt; ShownValueAt(level + 1) while the node is under its stop, formatted by ShownKind.
        /// </summary>
        public double ShownValueAt(int level)
        {
            if (level <= 0 || Laws.Count == 0) return ShownBase;
            return Laws[0].Law.At(level);
        }
    }

    public static class SkillTree
    {
        /// <summary>Credits given by the FIRST win on a country (replaying a won country gives none).</summary>
        public const int CreditsPerWin = 3;

        /// <summary>Number of SkillBranch values (7 since the Bonus branch of rule v2.10).</summary>
        public const int BranchCount = 7;

        /// <summary>
        /// The MaxLevel of an evolving node WITHOUT a safety stop (designer decision 2026-12-04: the mechanism stays, it is
        /// used only where the simulation imposes a limit). A finite technical ceiling rather than int.MaxValue, so every
        /// reader of MaxLevel stays safe: MaxLevel + n and MaxLevel x Cost never overflow, a loop up to MaxLevel ends, and
        /// the level badge stays three digits. No campaign reaches it: a campaign gives at most 184 credits (138 for the
        /// first wins, 46 bonus credits), 92 levels of the cheapest node, and 999 levels of the cheapest node without a
        /// stop (spark, 2 credits) cost 1998. Every law was checked up to it (EVOLVING_SKILLS section 4).
        /// </summary>
        public const int NoStop = 999;

        /// <summary>
        /// The safety stop of propagation-rings (a TECHNICAL stop, 2026-12-04): rings = 1 + n, so 21 rings. Validate alone
        /// would allow 63 (PlayerSkills.Validate and TraitDefaults.Validate accept at most 64 rings), but the cost of ONE
        /// growth grows with the rings: PropagationTrait scans the whole grid and filters the claimants' trail rasters once
        /// per ring, so a growth whose candidates keep being filtered costs one full pass per ring. Measured outside Unity
        /// (4 bots, 60 s rounds with a wave at almost every tick, worst tick, desktop .NET, noisy): about 40 ms at 64 rings
        /// on the x1 arena, but on the x8 arena (1448 x 1448 cells) 120 to 230 ms up to 5 rings (the old stop), 230 to 460
        /// ms at 13 to 25 rings and 920 ms at 64 rings, a freeze of several seconds on a phone. The stop keeps the worst
        /// growth within about twice what the old stop already cost. No campaign meets it: with Propagation bought once,
        /// 184 credits pay 19 levels (20 rings).
        /// </summary>
        public const int PropagationRingsStop = 20;

        /// <summary>
        /// The safety stop of bridge (a TECHNICAL stop, 2026-12-04): half width 0.5 + 0.5 n, so 10.5 u. A band
        /// (InheritanceBridge.BandCells: a return that would split the domain, the kill line, a bomb that closes an
        /// excursion) tests every cell of a square of side 2 x half width around EACH segment of the trail (one segment per
        /// tick), so its cost grows with the square of the half width until the square covers the grid. Measured outside
        /// Unity (desktop .NET, the band of a 20 s excursion, 1200 points): 16 to 19 ms at the old stop (5, 3 u), 160 ms
        /// (x1 arena) to 250 ms (x8) at 20, 0.6 to 1 s at 46 (every credit of a campaign) and 1.6 s (x1) to 18 s (x8) at
        /// NoStop. Level 20 keeps one band within about twice the worst tick the old stops already had on the x8 arena.
        /// </summary>
        public const int BridgeStop = 20;

        private static readonly SkillNode[] nodes = Build();

        /// <summary>Every node, branch by branch, a prerequisite always before the nodes that need it.</summary>
        public static IReadOnlyList<SkillNode> Nodes => nodes;

        /// <summary>The node of that id, or null.</summary>
        public static SkillNode Find(string id)
        {
            for (int k = 0; k < nodes.Length; k++)
            {
                if (nodes[k].Id == id) return nodes[k];
            }
            return null;
        }

        /// <summary>
        /// The level of that node in 'levels', clamped to [0, node.MaxLevel] (a missing id, a null map or a negative
        /// entry is 0; an entry above the safety stop counts as the stop).
        /// </summary>
        public static int LevelOf(SkillNode node, IReadOnlyDictionary<string, int> levels)
        {
            if (node == null || levels == null || !levels.TryGetValue(node.Id, out int level) || level <= 0) return 0;
            return Math.Min(level, node.MaxLevel);
        }

        /// <summary>The level of the node of that id (0 for an unknown id), as LevelOf(SkillNode, ...).</summary>
        public static int LevelOf(string nodeId, IReadOnlyDictionary<string, int> levels) => LevelOf(Find(nodeId), levels);

        /// <summary>True when every prerequisite of the node has level 1 or more in 'levels'.</summary>
        public static bool PrerequisitesMet(SkillNode node, IReadOnlyDictionary<string, int> levels)
        {
            if (node == null) return false;
            for (int k = 0; k < node.Requires.Count; k++)
            {
                if (LevelOf(node.Requires[k], levels) < 1) return false;
            }
            return true;
        }

        /// <summary>True when one more level of the node can be bought (credits aside): prerequisites met and under its stop.</summary>
        public static bool CanRaise(SkillNode node, IReadOnlyDictionary<string, int> levels)
        {
            return node != null && LevelOf(node, levels) < node.MaxLevel && PrerequisitesMet(node, levels);
        }

        /// <summary>Credits spent on these levels: the sum over the nodes of level x cost (unknown ids count for nothing).</summary>
        public static int CostOf(IReadOnlyDictionary<string, int> levels)
        {
            int total = 0;
            for (int k = 0; k < nodes.Length; k++) total += nodes[k].CostOfLevels(LevelOf(nodes[k], levels));
            return total;
        }

        /// <summary>
        /// The skills of a participant with these levels. Nodes apply in table order, so a node further down sets a value
        /// over the one of a node before it (the bonus lines over the first bonus node, the rings over Propagation's one
        /// ring). Unknown ids are ignored; an empty or null map gives PlayerSkills.None.
        /// </summary>
        public static PlayerSkills Resolve(IReadOnlyDictionary<string, int> levels)
        {
            var s = PlayerSkills.None;
            if (levels == null) return s;
            for (int k = 0; k < nodes.Length; k++)
            {
                int level = LevelOf(nodes[k], levels);
                if (level <= 0) continue;
                for (int e = 0; e < nodes[k].Laws.Count; e++) Apply(s, nodes[k].Laws[e].At(level));
            }
            return s;
        }

        /// <summary>
        /// Shared skills (designer rule 2026-12-01): the field bonuses (Boost, Shield and, rule v2.5, Bomb) and, rule
        /// v2.10, the node that makes them appear and their common spawn rate (FieldBonus). What the HUMAN buys puts the
        /// bonus on the field for EVERYONE (same spawn interval, same duration for whoever picks it up), so a bot never
        /// buys these nodes and its budget does not count the credits the human spent on them (BotSkillDraw, SharedCostOf).
        /// </summary>
        public static bool IsShared(string skill)
        {
            return skill == SkillIds.BoostBonus || skill == SkillIds.ShieldBonus || skill == SkillIds.BombBonus || skill == SkillIds.FieldBonus;
        }

        /// <summary>Credits spent on the levels of the shared skills (level x cost).</summary>
        public static int SharedCostOf(IReadOnlyDictionary<string, int> levels)
        {
            int total = 0;
            for (int k = 0; k < nodes.Length; k++)
            {
                if (IsShared(nodes[k].Skill)) total += nodes[k].CostOfLevels(LevelOf(nodes[k], levels));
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
            to.BombRadius = from.BombRadius;
            to.BombSpawnInterval = from.BombSpawnInterval;
        }

        // ------------------------------------------------------------------------------------------------------------
        // The old save format (rule v2.12 and before: one node per level, a list of node ids).

        /// <summary>
        /// The ids of rule v2.10 that rule v2.12 still mapped on load: the three nodes that unlocked a field bonus became
        /// the first node of the Bonus branch, the three spawn rate nodes the common one. Applied before OldIds.
        /// </summary>
        private static readonly KeyValuePair<string, string>[] OlderRenames =
        {
            new KeyValuePair<string, string>("boost-1", "bonus-1"),
            new KeyValuePair<string, string>("shield-1", "bonus-1"),
            new KeyValuePair<string, string>("bomb-1", "bonus-1"),
            new KeyValuePair<string, string>("boost-rate-2", "bonus-rate-2"),
            new KeyValuePair<string, string>("shield-rate-2", "bonus-rate-2"),
            new KeyValuePair<string, string>("bomb-rate-2", "bonus-rate-2"),
        };

        /// <summary>
        /// Every node id of rule v2.12 (38 nodes, 191 credits), the node it became, the level it stands for
        /// (EVOLVING_SKILLS section 5) and its price then.
        /// </summary>
        private static readonly (string old, string node, int level, int cost)[] OldIds =
        {
            ("conduction-1", "conduction", 1, 3), ("conduction-2", "conduction", 2, 4), ("conduction-3", "conduction", 3, 6),
            ("awayspeed-1", "awayspeed", 1, 3), ("awayspeed-2", "awayspeed", 2, 5), ("awayspeed-3", "awayspeed", 3, 8),
            ("propagation-1", "propagation", 1, 5), ("propagation-2", "propagation", 2, 5), ("propagation-3", "propagation", 3, 6),
            ("propagation-rings-2", "propagation-rings", 1, 9),
            ("spark-1", "spark", 1, 2), ("spark-2", "spark", 2, 4), ("spark-3", "spark", 3, 6), ("spark-4", "spark", 4, 9),
            ("arc-1", "arc", 1, 3), ("arc-2", "arc", 2, 4), ("arc-3", "arc", 3, 6),
            ("inheritance-1", "inheritance-1", 1, 7),
            ("killspeed-1", "killspeed", 1, 4),
            ("borderride-1", "borderride", 1, 3), ("borderride-2", "borderride", 2, 5), ("borderride-3", "borderride", 3, 8),
            ("bonus-1", "bonus", 1, 6), ("bonus-rate-2", "bonus", 2, 4), ("bonus-rate-3", "bonus", 3, 6),
            ("boost-duration-2", "boost-duration", 1, 3), ("boost-duration-3", "boost-duration", 2, 5),
            ("shield-duration-2", "shield-duration", 1, 4), ("shield-duration-3", "shield-duration", 2, 5),
            ("bomb-power-2", "bomb-power", 1, 4), ("bomb-power-3", "bomb-power", 2, 6),
            ("killshield-1", "killshield", 1, 4), ("killshield-2", "killshield", 2, 5),
            ("coalescence-1", "coalescence", 1, 3),
            ("selfcross-1", "selfcross-1", 1, 3), ("lasso-1", "lasso-1", 1, 7),
            ("bridge-1", "bridge", 1, 4), ("severed-1", "severed-1", 1, 7),
        };

        /// <summary>The index in OldIds of an id of the old format (after the older renames), -1 when unknown.</summary>
        private static int OldIndex(string oldId)
        {
            if (string.IsNullOrEmpty(oldId)) return -1;
            string id = oldId.Trim();
            for (int k = 0; k < OlderRenames.Length; k++)
            {
                if (OlderRenames[k].Key == id)
                {
                    id = OlderRenames[k].Value;
                    break;
                }
            }
            for (int k = 0; k < OldIds.Length; k++)
            {
                if (OldIds[k].old == id) return k;
            }
            return -1;
        }

        /// <summary>
        /// The node and the level an id of the old save format stands for (the older ids of rule v2.10 go through their
        /// rename first: "boost-1" is "bonus-1", so bonus level 1). False for an unknown id.
        /// </summary>
        public static bool TryMapOldId(string oldId, out string nodeId, out int level)
        {
            int k = OldIndex(oldId);
            nodeId = k >= 0 ? OldIds[k].node : null;
            level = k >= 0 ? OldIds[k].level : 0;
            return k >= 0;
        }

        /// <summary>
        /// What a save of the old format had spent: the rule v2.12 price of each distinct known id (an older id at the price
        /// of the id it maps to; two older ids that map to the same id count once, as the old runtime kept one).
        /// </summary>
        public static int OldCostOf(IEnumerable<string> oldIds)
        {
            if (oldIds == null) return 0;
            var seen = new HashSet<int>();
            int total = 0;
            foreach (string old in oldIds)
            {
                int k = OldIndex(old);
                if (k >= 0 && seen.Add(k)) total += OldIds[k].cost;
            }
            return total;
        }

        /// <summary>
        /// Converts a save of the old format (the owned node ids of rule v2.12, one node per level) into levels: each new
        /// node gets the highest level among its old ids (EVOLVING_SKILLS section 5). Unknown ids are ignored; null gives
        /// an empty map. Prerequisites are not checked (the runtime's sanitizing does it, SkillProgress).
        /// Every level costs the price of the first now, so a line spends less than it did, EXCEPT the field bonus: its old
        /// level 2 ("bonus-rate-2") cost 4 credits and a level of "bonus" costs 6, so bonus levels 2 and 3 cost 2 credits
        /// more than before. When the converted levels cost more than 'credits' (what the player can spend), the levels
        /// that cost more than their old ids did are lowered one at a time (the largest excess first, table order on a
        /// tie) until the levels fit or no level costs more than before. So a save that fitted the player's credits still
        /// fits: CostOf(result) &lt;= credits whenever OldCostOf(oldIds) &lt;= credits.
        /// </summary>
        public static Dictionary<string, int> ConvertOldIds(IEnumerable<string> oldIds, int credits)
        {
            var levels = new Dictionary<string, int>(StringComparer.Ordinal);
            if (oldIds == null) return levels;
            var paid = new Dictionary<string, int>(StringComparer.Ordinal);   // old price paid per new node
            var seen = new HashSet<int>();
            foreach (string old in oldIds)
            {
                int k = OldIndex(old);
                if (k < 0) continue;
                var (_, node, level, cost) = OldIds[k];
                if (!levels.TryGetValue(node, out int have) || level > have) levels[node] = level;
                if (!seen.Add(k)) continue;
                paid.TryGetValue(node, out int p);
                paid[node] = p + cost;
            }
            while (CostOf(levels) > credits)
            {
                SkillNode worst = null;
                int excess = 0;
                for (int n = 0; n < nodes.Length; n++)
                {
                    int level = LevelOf(nodes[n], levels);
                    if (level <= 0) continue;
                    paid.TryGetValue(nodes[n].Id, out int p);
                    int more = nodes[n].CostOfLevels(level) - p;
                    if (more > excess)
                    {
                        excess = more;
                        worst = nodes[n];
                    }
                }
                if (worst == null) break;
                int lowered = levels[worst.Id] - 1;
                if (lowered > 0) levels[worst.Id] = lowered;
                else levels.Remove(worst.Id);
            }
            return levels;
        }

        /// <summary>ConvertOldIds without a credit limit: the table of EVOLVING_SKILLS section 5 alone.</summary>
        public static Dictionary<string, int> ConvertOldIds(IEnumerable<string> oldIds) => ConvertOldIds(oldIds, int.MaxValue);

        // ------------------------------------------------------------------------------------------------------------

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
                case SkillParam.SeveredCapture: s.SeveredCapture = e.Value != 0.0; break;
                case SkillParam.BridgeHalfWidth: s.BridgeHalfWidth = e.Value; break;
                case SkillParam.BombRadius: s.BombRadius = e.Value; break;
                case SkillParam.BombSpawnInterval: s.BombSpawnInterval = e.Value; break;
                case SkillParam.SparkSpeedFactor: s.SparkSpeedFactor = e.Value; break;
                case SkillParam.AwaySpeedFactor: s.AwaySpeedFactor = e.Value; break;
                // Rule v2.10: one interval for every field bonus. A bonus this player does not have ignores its interval
                // (TraitRegistry only reads the interval of a player that has the bonus).
                case SkillParam.BonusSpawnInterval:
                    s.BoostSpawnInterval = e.Value;
                    s.ShieldSpawnInterval = e.Value;
                    s.BombSpawnInterval = e.Value;
                    break;
            }
        }

        // Table helpers: the laws (EVOLVING_SKILLS section 3) and the two kinds of nodes.

        /// <summary>A value that does not depend on the level.</summary>
        private static SkillLawEffect Const(SkillParam p, double value) => new SkillLawEffect(p, new SkillLaw(SkillLawKind.Constant, value, 0.0));

        /// <summary>a + b n.</summary>
        private static SkillLawEffect Lin(SkillParam p, double a, double b) => new SkillLawEffect(p, new SkillLaw(SkillLawKind.Linear, a, b));

        /// <summary>a / (1 + b (n - 1)): an interval whose frequency grows.</summary>
        private static SkillLawEffect Every(SkillParam p, double a, double b) => new SkillLawEffect(p, new SkillLaw(SkillLawKind.Interval, a, b));

        /// <summary>a + b / n: tends to a.</summary>
        private static SkillLawEffect Toward(SkillParam p, double a, double b) => new SkillLawEffect(p, new SkillLaw(SkillLawKind.Approach, a, b));

        /// <summary>
        /// An evolving node: cost per level, safety stop, how its value is shown and the value at level 0. Its FIRST law
        /// is the value it shows.
        /// </summary>
        private static SkillNode Evolving(string id, SkillBranch branch, string skill, int cost, int stop, string[] requires,
                                          SkillValueKind shown, double shownBase, params SkillLawEffect[] laws)
        {
            return new SkillNode(id, branch, skill, SkillNodeKind.Evolving, cost, stop, requires, true, shown, shownBase, laws);
        }

        /// <summary>A unique node (bought once). Its first law is the value it shows (None for an on / off node).</summary>
        private static SkillNode Unique(string id, SkillBranch branch, string skill, int cost, string[] requires, SkillValueKind shown,
                                        params SkillLawEffect[] laws)
        {
            return new SkillNode(id, branch, skill, SkillNodeKind.Unique, cost, 1, requires, true, shown, 0.0, laws);
        }

        private static string[] Req(params string[] ids) => ids;

        private static SkillNode[] Build()
        {
            const SkillBranch mob = SkillBranch.Mobility, exp = SkillBranch.Expansion, cla = SkillBranch.Clash, pro = SkillBranch.Protection,
                              con = SkillBranch.Consolidation, tac = SkillBranch.Tactics, bon = SkillBranch.Bonus;
            const SkillValueKind factor = SkillValueKind.Factor, seconds = SkillValueKind.Seconds, every = SkillValueKind.Interval,
                                 count = SkillValueKind.Count, distance = SkillValueKind.Distance, area = SkillValueKind.Area,
                                 percent = SkillValueKind.Percent, none = SkillValueKind.None;
            // The safety stops (the int after the cost of each evolving node). Designer decision 2026-12-04: the mechanism
            // stays but a node gets a stop only where the simulation imposes one (EVOLVING_SKILLS section 4); every other
            // evolving node has NoStop. The kept stops:
            // - conduction 10, awayspeed 10, killspeed 5: the largest own speed factor, Vitesse interne or externe x3 times
            //   the kill speed ceiling +150 %, is 7.5; with the speed bonus (x1.3) 9.75, just under
            //   PowerSettings.MaxSpeedProduct (9.8) and the HeadGrace check of the Simulation (10 at 60 Hz). One more level
            //   of any of the three would push that product past both (10.4 or 10.9: the Simulation would refuse a round
            //   where that player has the speed bonus).
            // - borderride 8 (x5): it comes on top of that product, and ResolvedPowers.CapSpeedFor lowers a player's border
            //   ride factor so the product stays within 9.8; beyond x5 a level would buy nothing.
            // - propagation-rings PropagationRingsStop (20, so 21 rings) and bridge BridgeStop (20, half width 10.5 u):
            //   TECHNICAL stops, the cost of one growth or one band grows with the level (see the two constants; the rings
            //   could otherwise go to 63, the 64 rings PlayerSkills.Validate accepts).
            // Every other evolving node has NoStop: checked up to it, no loop, no flood, no validation failure
            // (EVOLVING_SKILLS section 4).
            return new[]
            {
                // Mobility: the two speeds. Their names on screen since 2026-12-03: "Vitesse interne" (Conduction, the speed
                // inside one's domain) and "Vitesse externe" (away speed, outside it). 1 + 0.2 n, stop x3 (speed guard).
                Evolving("conduction", mob, SkillIds.Conduction, 3, 10, Req(), factor, 1.0, Lin(SkillParam.HomeSpeedFactor, 1.0, 0.2)),
                Evolving("awayspeed", mob, SkillIds.AwaySpeed, 3, 10, Req(), factor, 1.0, Lin(SkillParam.AwaySpeedFactor, 1.0, 0.2)),

                // Expansion: Propagation (one wave every 10 / (1 + 0.4 (n - 1)) s, one ring; no stop: a wave never comes
                // more than once per tick, PropagationTrait), the rings of each wave behind it (1 + n; technical stop 21
                // rings, PropagationRingsStop) and the Spark (rule v2.8: without it, a cut trail eliminates at once
                // in tree mode; it runs up the cut trail at 1 + 3 / n times its owner's speed, x4 at level 1; no stop, the
                // law tends to x1 without reaching it).
                Evolving("propagation", exp, SkillIds.Propagation, 5, NoStop, Req(), every, 0.0,
                    Every(SkillParam.PropagationInterval, 10.0, 0.4), Const(SkillParam.PropagationRings, 1.0)),
                Evolving("propagation-rings", exp, SkillIds.Propagation, 9, PropagationRingsStop, Req("propagation"), count, 1.0,
                    Lin(SkillParam.PropagationRings, 1.0, 1.0)),
                Evolving("spark", exp, SkillIds.Spark, 2, NoStop, Req(), factor, 0.0, Toward(SkillParam.SparkSpeedFactor, 1.0, 3.0)),

                // Clash: the arc reach (1 + 0.25 n, no stop), the kill inheritance (unique), the kill speed behind it (0.10
                // per kill, ceiling 0.3 n, stop +150 %, speed guard) and the border ride (designer request 2026-12-01, rule
                // v2.3: 1 + 0.5 n, stop x5, see above; it sits in this branch because its quadrant has room on a phone).
                Evolving("arc", cla, SkillIds.ArcReach, 3, NoStop, Req(), factor, 1.0, Lin(SkillParam.ContactScale, 1.0, 0.25)),
                Unique("inheritance-1", cla, SkillIds.KillInheritance, 7, Req("arc"), percent, Const(SkillParam.InheritanceShare, 1.0)),
                Evolving("killspeed", cla, SkillIds.KillSpeedBoost, 4, 5, Req("inheritance-1"), percent, 0.0,
                    Lin(SkillParam.KillSpeedBoostCap, 0.0, 0.3), Const(SkillParam.KillSpeedBoostPerKill, 0.10)),
                Evolving("borderride", cla, SkillIds.BorderRide, 3, 8, Req(), factor, 1.0, Lin(SkillParam.BorderRideFactor, 1.0, 0.5)),

                // Bonus (rule v2.10, designer request 2026-12-03): every field bonus in one branch, SHARED (what the human
                // buys appears for everyone). Level 1 of "bonus" makes the three bonuses appear (the speed bonus and the
                // shield bonus 3 s each, the bomb bonus radius 3 u), one of each every 30 s; its next levels are the spawn
                // rate common to every bonus, 30 / (1 + 0.5 (n - 1)) s (no stop: at most one bonus of each type is on the
                // field, BonusSpawner). The three lines behind it start from those base values: speed bonus and shield
                // bonus 3 + 2 n s, bomb radius 3 + 1.5 n u (no stop; the disc is clamped to the grid). They come after
                // "bonus" in the table, so their values replace its base ones.
                Evolving("bonus", bon, SkillIds.FieldBonus, 6, NoStop, Req(), every, 0.0,
                    Every(SkillParam.BonusSpawnInterval, 30.0, 0.5), Const(SkillParam.BoostDuration, 3.0),
                    Const(SkillParam.ShieldDuration, 3.0), Const(SkillParam.BombRadius, 3.0)),
                Evolving("boost-duration", bon, SkillIds.BoostBonus, 3, NoStop, Req("bonus"), seconds, 3.0, Lin(SkillParam.BoostDuration, 3.0, 2.0)),
                Evolving("shield-duration", bon, SkillIds.ShieldBonus, 4, NoStop, Req("bonus"), seconds, 3.0, Lin(SkillParam.ShieldDuration, 3.0, 2.0)),
                Evolving("bomb-power", bon, SkillIds.BombBonus, 4, NoStop, Req("bonus"), distance, 3.0, Lin(SkillParam.BombRadius, 3.0, 1.5)),

                // Protection: the kill shield (1 + 2 n s, no stop), a branch apart from the bonuses (designer request
                // 2026-12-03); it needs nothing since 2026-12-04.
                Evolving("killshield", pro, SkillIds.KillShield, 4, NoStop, Req(), seconds, 0.0, Lin(SkillParam.KillShieldDuration, 1.0, 2.0)),

                // Consolidation (designer request 2026-12-03): Coalescence alone, a branch of its own drawn to the right of
                // the core. The largest hole closed: 8 n u^2, no stop.
                Evolving("coalescence", con, SkillIds.Coalescence, 3, NoStop, Req(), area, 0.0, Lin(SkillParam.CoalescenceMaxHoleArea, 0.0, 8.0)),

                // Tactics (rule v2.8), drawn to the left of the core: the safe self-crossing and the lasso (unique), the
                // bridge band (designer request 2026-12-02, rule v2.4: half width 0.5 + 0.5 n u, technical stop 10.5 u,
                // BridgeStop; without it the round's band, TraitDefaults.KillInheritanceBandHalfWidth) and the severed
                // capture behind it (unique).
                Unique("selfcross-1", tac, SkillIds.SelfCross, 3, Req(), none, Const(SkillParam.SelfCross, 1.0)),
                Unique("lasso-1", tac, SkillIds.Lasso, 7, Req("selfcross-1"), none, Const(SkillParam.Lasso, 1.0)),
                Evolving("bridge", tac, SkillIds.BridgeBand, 4, BridgeStop, Req(), distance, TraitDefaults.KillInheritanceBandHalfWidth,
                    Lin(SkillParam.BridgeHalfWidth, 0.5, 0.5)),
                Unique("severed-1", tac, SkillIds.SeveredDomain, 7, Req("bridge"), none, Const(SkillParam.SeveredCapture, 1.0)),
            };
        }
    }
}
