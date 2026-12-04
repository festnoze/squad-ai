// Skill tree screen (docs/skills/SKILLS_CONTRACT.md section 7): the texts of a node in the current language. The name
// and the description of a skill are the keys of the skills page ("power.<SkillId>.name" / ".desc"); a missing key gives
// a readable fallback instead of the raw key. The values of a node are written from SkillNode.EffectsAt (rule v2.13: at the
// human's level, level 1 before the first purchase; "× 1,30", "5 s", "toutes les 20 s", "100 %"), one line per SkillParam;
// costs and prerequisites are always read from the node. Rule v2.13 (EVOLVING_SKILLS section 7): the level badge
// (Badge), the short value of a node by its SkillValueKind (ShownValue: "×1,4", "20 s", "3", "+30 %"), the line
// "current › next" (Progress) and the tooltip's second line (Detail).
using System;
using System.Collections.Generic;
using System.Text;
using PainterIO.Core;

namespace PainterIO.Runtime
{
    public static class SkillTreeFormat
    {
        /// <summary>True when the key has a text in the current language or in French (what Strings.Get falls back to).</summary>
        public static bool HasText(string key)
        {
            return Strings.Has(key, Strings.Language) || Strings.Has(key, Strings.French);
        }

        /// <summary>
        /// The name of a skill: "skilltree.skill.&lt;SkillId&gt;.name" when the tree names it differently from the skills
        /// page (a rule of the page that is a skill here), else "power.&lt;SkillId&gt;.name", else the id split into words
        /// ("Kill Speed Boost").
        /// </summary>
        public static string SkillName(string skill)
        {
            string own = "skilltree.skill." + skill + ".name";
            if (HasText(own)) return Strings.Get(own);
            string key = "power." + skill + ".name";
            return HasText(key) ? Strings.Get(key) : Words(skill);
        }

        /// <summary>The description of a skill: "skilltree.skill.&lt;SkillId&gt;.desc", else "power.&lt;SkillId&gt;.desc", empty when both are missing.</summary>
        public static string SkillDescription(string skill)
        {
            string own = "skilltree.skill." + skill + ".desc";
            if (HasText(own)) return Strings.Get(own);
            string key = "power." + skill + ".desc";
            return HasText(key) ? Strings.Get(key) : string.Empty;
        }

        public static string BranchName(SkillBranch branch)
        {
            string key = "skilltree.branch." + branch;
            return HasText(key) ? Strings.Get(key) : branch.ToString();
        }

        public static string StateName(SkillState state)
        {
            switch (state)
            {
                case SkillState.Owned: return Strings.Get("skilltree.state.owned");
                case SkillState.Available: return Strings.Get("skilltree.state.available");
                default: return Strings.Get("skilltree.state.locked");
            }
        }

        /// <summary>"12 crédits" / "1 credit".</summary>
        public static string Credits(int count)
        {
            return Strings.Count("skilltree.credits", count);
        }

        /// <summary>The label of what an effect sets ("Vitesse sur ton territoire"); the SkillParam name when it has no text yet.</summary>
        public static string EffectLabel(SkillEffect effect)
        {
            string key = "skilltree.param." + effect.Param;
            return HasText(key) ? Strings.Get(key) : Words(effect.Param.ToString());
        }

        /// <summary>The value of an effect in the current language ("× 1,30", "5 s", "toutes les 20 s", "100 %", "+10 %").</summary>
        public static string EffectValue(SkillEffect effect)
        {
            double v = effect.Value;
            switch (effect.Param)
            {
                case SkillParam.HomeSpeedFactor:
                case SkillParam.ContactScale:
                case SkillParam.BorderRideFactor:
                    return Strings.Format("skilltree.fmt.factor", Strings.Decimal(v, 2));
                case SkillParam.CoalescenceMaxHoleArea:
                    return Strings.Format("skilltree.fmt.area", Number(v));
                case SkillParam.PropagationInterval:
                case SkillParam.BoostSpawnInterval:
                case SkillParam.ShieldSpawnInterval:
                case SkillParam.BombSpawnInterval:
                case SkillParam.BonusSpawnInterval:
                    return Strings.Format("skilltree.fmt.every", Number(v));
                case SkillParam.PropagationRings:
                    return Strings.Count("skilltree.fmt.rings", (int)Math.Round(v));
                case SkillParam.InheritanceShare:
                    return Percent(v);
                case SkillParam.KillSpeedBoostPerKill:
                case SkillParam.KillSpeedBoostCap:
                    return Strings.Format("skilltree.fmt.plus", Percent(v));
                case SkillParam.KillShieldDuration:
                case SkillParam.BoostDuration:
                case SkillParam.ShieldDuration:
                    return Strings.Format("skilltree.fmt.seconds", Number(v));
                case SkillParam.SelfCross:
                case SkillParam.Lasso:
                    return Strings.Get(v != 0.0 ? "skilltree.value.on" : "skilltree.value.off");
                case SkillParam.SeveredCapture:
                    return Strings.Get(v != 0.0 ? "skilltree.value.yours" : "skilltree.value.off");
                case SkillParam.BridgeHalfWidth:
                case SkillParam.BombRadius:
                    return Strings.Format("power.unit.dist", Number(v));
                // Rule v2.8: "× 4 ta vitesse" (the spark runs at 4 times its owner's speed), "× 1,2" away from home.
                case SkillParam.SparkSpeedFactor:
                    return Strings.Format("skilltree.fmt.yourspeed", Precise(v, Math.Abs(v - 1.0), 2));
                case SkillParam.AwaySpeedFactor:
                    return Strings.Format("skilltree.fmt.factor", Number(v));
                default:
                    return Number(v);
            }
        }

        /// <summary>
        /// The level whose values the card lists for a node (rule v2.13): the human's level, level 1 for a node not bought
        /// yet (what the first purchase gives).
        /// </summary>
        public static int ShownLevel(SkillNode node) => Math.Max(1, SkillProgress.LevelOf(node));

        /// <summary>The label and the value of every effect of a node at ShownLevel, in law order.</summary>
        public static void EffectLines(SkillNode node, List<KeyValuePair<string, string>> lines)
        {
            EffectLines(node, node != null ? ShownLevel(node) : 1, lines);
        }

        /// <summary>The label and the value of every effect of a node at that level (1 or more), in law order.</summary>
        public static void EffectLines(SkillNode node, int level, List<KeyValuePair<string, string>> lines)
        {
            lines.Clear();
            if (node == null) return;
            SkillEffect[] effects = node.EffectsAt(Math.Max(1, level));
            for (int e = 0; e < effects.Length; e++)
                lines.Add(new KeyValuePair<string, string>(EffectLabel(effects[e]), EffectValue(effects[e])));
        }

        /// <summary>
        /// The name of a NODE (card, tooltip, refund dialog): "skilltree.node.&lt;id&gt;.name" when the node has a name of
        /// its own (rule v2.13: the propagation rings share the skill of Propagation, "Anneaux de propagation"), else the
        /// name of its skill.
        /// </summary>
        public static string NodeName(SkillNode node)
        {
            if (node == null) return string.Empty;
            string own = "skilltree.node." + node.Id + ".name";
            return HasText(own) ? Strings.Get(own) : SkillName(node.Skill);
        }

        /// <summary>The description of a NODE: "skilltree.node.&lt;id&gt;.desc" when it has one, else the description of its skill.</summary>
        public static string NodeDescription(SkillNode node)
        {
            if (node == null) return string.Empty;
            string own = "skilltree.node." + node.Id + ".desc";
            return HasText(own) ? Strings.Get(own) : SkillDescription(node.Skill);
        }

        /// <summary>
        /// How a node is named in a list of prerequisites: its own name when it has one (NodeName), else the skill name
        /// ("Bouclier"); for a node without a name of its own that shares its skill with a node before it in the table,
        /// the skill name and its first value at ShownLevel ("Propagation (2 anneaux)").
        /// </summary>
        public static string NodeLabel(SkillNode node)
        {
            if (node == null) return string.Empty;
            if (HasText("skilltree.node." + node.Id + ".name")) return NodeName(node);
            string name = SkillName(node.Skill);
            bool first = true;
            foreach (SkillNode other in SkillTree.Nodes)
            {
                if (other == node) break;
                if (other.Skill == node.Skill) first = false;
            }
            if (first || node.Laws.Count == 0) return name;
            return Strings.Format("skilltree.node", name, EffectValue(node.EffectsAt(ShownLevel(node))[0]));
        }

        /// <summary>The prerequisites of a node that are not owned yet, as one list ("Bouclier, Héritage"); empty when none.</summary>
        public static string MissingPrerequisites(SkillNode node)
        {
            if (node == null || node.Requires == null) return string.Empty;
            string list = null;
            for (int r = 0; r < node.Requires.Count; r++)
            {
                if (SkillProgress.Owns(node.Requires[r])) continue;
                SkillNode required = SkillTree.Find(node.Requires[r]);
                string label = required != null ? NodeLabel(required) : node.Requires[r];
                list = list == null ? label : Strings.Format("skilltree.list", list, label);
            }
            return list ?? string.Empty;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Rule v2.13 (evolving skills, EVOLVING_SKILLS section 7): the level, the badge and the line "current -> next".

        /// <summary>"Niveau 2" / "Level 2".</summary>
        public static string LevelText(int level) => Strings.Format("skilltree.level", Math.Max(0, level).ToString(System.Globalization.CultureInfo.InvariantCulture));

        /// <summary>
        /// The text of a node's level badge: null for a unique node or a node not bought (no badge), "MAX" at its safety
        /// stop, else the level ("3").
        /// </summary>
        public static string Badge(SkillNode node, int level)
        {
            if (node == null || !node.IsEvolving || level < 1) return null;
            return node.IsAtStop(level) ? Strings.Get("skilltree.max") : level.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// The value a node shows at that level, short, by its SkillValueKind: "×1,4" (Factor), "5 s" (Seconds), "20 s"
        /// (Interval: the label says "every"), "3" (Count), "4,5 u" (Distance), "16 u²" (Area), "+30 %" (Percent, a share).
        /// Null when there is nothing to show: a node without value (None), or no value yet at level 0 (a factor or an
        /// interval of 0: no spark, no propagation, no field bonus without the skill).
        /// </summary>
        public static string ShownValue(SkillNode node, int level)
        {
            if (node == null || node.ShownKind == SkillValueKind.None) return null;
            double v = node.ShownValueAt(level);
            // The high levels (no safety stop since 2026-12-04) bring intervals under a second and a spark factor close to
            // x1: DecimalsFor keeps two significant digits there ("0,27 s", "×1,033") instead of "0 s" or "×1".
            switch (node.ShownKind)
            {
                case SkillValueKind.Factor:
                    return v > 0.0 ? Strings.Format("skilltree.short.factor", Precise(v, Math.Abs(v - 1.0), 2)) : null;
                case SkillValueKind.Interval:
                    return v > 0.0 ? Strings.Format("skilltree.fmt.seconds", Precise(v, v, 1)) : null;
                case SkillValueKind.Seconds:
                    return Strings.Format("skilltree.fmt.seconds", Precise(v, v, 1));
                case SkillValueKind.Count:
                    return Compact(v, 0);
                case SkillValueKind.Distance:
                    return Strings.Format("power.unit.dist", Compact(v, 2));
                case SkillValueKind.Area:
                    return Strings.Format("skilltree.fmt.area", Compact(v, 1));
                case SkillValueKind.Percent:
                    return Strings.Format("skilltree.fmt.plus", Percent(v));
                default:
                    return Compact(v, 2);
            }
        }

        /// <summary>
        /// The line of an evolving node at that level in one text: "×1,4 › ×1,6" (current, then what the next level gives;
        /// "›" because the UI font has no arrow glyph), the next value alone when there is no value yet at level 0
        /// ("×4" for the spark), the current value alone at the safety stop. Empty for a node without value.
        /// </summary>
        public static string Progress(SkillNode node, int level)
        {
            if (node == null) return string.Empty;
            string current = ShownValue(node, level);
            if (node.IsAtStop(level)) return current ?? string.Empty;
            string next = ShownValue(node, level + 1);
            if (next == null) return current ?? string.Empty;
            return current == null ? next : Strings.Format("skilltree.fmt.next", current, next);
        }

        /// <summary>
        /// The second line of a node's tooltip (rule v2.13). Evolving node: "Niveau 2 · ×1,4 › ×1,6 · 3 crédits" when
        /// owned, "Disponible · ×1 › ×1,2 · 3 crédits" at level 0, "Verrouillée · ..." when locked, "Niveau 10 · ×3 · MAX"
        /// at its safety stop. Unique node: its state, and its price while it is not owned ("Disponible · 4 crédits").
        /// </summary>
        public static string Detail(SkillNode node, SkillState state, int level)
        {
            if (node == null) return StateName(state);
            if (!node.IsEvolving)
                return state == SkillState.Owned ? StateName(state) : Strings.Format("skilltree.subtitle", StateName(state), Credits(node.Cost));
            int shown = state == SkillState.Owned ? Math.Max(1, level) : 0;
            string head = state == SkillState.Owned ? LevelText(shown) : StateName(state);
            string line = Progress(node, shown);
            string tail = node.IsAtStop(shown) ? Strings.Get("skilltree.max") : Credits(node.Cost);
            return string.IsNullOrEmpty(line)
                ? Strings.Format("skilltree.subtitle", head, tail)
                : Strings.Format("skilltree.subtitle", Strings.Format("skilltree.subtitle", head, line), tail);
        }

        /// <summary>A value rounded to at most that many decimals, without trailing zeros, in the current language ("1,4", "7,1", "16").</summary>
        public static string Compact(double value, int maxDecimals)
        {
            for (int d = 0; d < maxDecimals; d++)
            {
                double scale = Math.Pow(10.0, d);
                if (Math.Abs(value * scale - Math.Round(value * scale)) < 1e-6) return Strings.Decimal(value, d);
            }
            return Strings.Decimal(value, Math.Max(0, maxDecimals));
        }

        /// <summary>A share (0..1) as a percentage of the current language ("100 %", "10%").</summary>
        private static string Percent(double share)
        {
            return Strings.Format("fmt.percent", Strings.Decimal(share * 100.0, 0));
        }

        /// <summary>
        /// The decimals that keep two significant digits of 'magnitude' (a value, or for a factor its distance to 1), never
        /// fewer than 'decimals' and at most 4: 'decimals' itself for every value of 0.1 or more, so only the values of the
        /// high levels change ("0,27 s" every 0.267 s, "×1,033" for a spark of 1.0326, "0,025 s"). 'decimals' for 0.
        /// </summary>
        public static int DecimalsFor(double magnitude, int decimals)
        {
            if (!(magnitude > 0.0) || double.IsInfinity(magnitude)) return decimals;
            int needed = 1 - (int)Math.Floor(Math.Log10(magnitude));
            return Math.Min(Math.Max(decimals, needed), Math.Max(decimals, 4));
        }

        /// <summary>
        /// Compact(value, decimals), with more decimals when 'magnitude' needs them (DecimalsFor); the decimals added that
        /// way lose their trailing zeros ("×1,003", not "×1,0030"). Exactly Compact(value, decimals) for a magnitude of 0.1
        /// or more.
        /// </summary>
        private static string Precise(double value, double magnitude, int decimals)
        {
            int d = DecimalsFor(magnitude, decimals);
            string s = Compact(value, d);
            if (d <= decimals) return s;
            string sep = Strings.Get("fmt.decimal");
            if (string.IsNullOrEmpty(sep) || s.IndexOf(sep, StringComparison.Ordinal) < 0) return s;
            s = s.TrimEnd('0');
            return s.EndsWith(sep, StringComparison.Ordinal) ? s.Substring(0, s.Length - sep.Length) : s;
        }

        /// <summary>A number without useless decimals: "8", "7,5", "1,25" (two significant digits under 0.1: "0,025").</summary>
        private static string Number(double value)
        {
            if (Math.Abs(value - Math.Round(value)) < 1e-6) return Strings.Decimal(value, 0);
            if (Math.Abs(value * 10.0 - Math.Round(value * 10.0)) < 1e-6) return Strings.Decimal(value, 1);
            return Precise(value, Math.Abs(value), 2);
        }

        /// <summary>"KillSpeedBoost" as "Kill Speed Boost" (fallback of a missing text key).</summary>
        private static string Words(string id)
        {
            if (string.IsNullOrEmpty(id)) return string.Empty;
            var sb = new StringBuilder(id.Length + 4);
            for (int k = 0; k < id.Length; k++)
            {
                if (k > 0 && char.IsUpper(id[k]) && !char.IsUpper(id[k - 1])) sb.Append(' ');
                sb.Append(id[k]);
            }
            return sb.ToString();
        }
    }
}
