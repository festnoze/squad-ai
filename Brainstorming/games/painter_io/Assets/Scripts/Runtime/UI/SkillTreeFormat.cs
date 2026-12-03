// Skill tree screen (docs/skills/SKILLS_CONTRACT.md section 7): the texts of a node in the current language. The name
// and the description of a skill are the keys of the skills page ("power.<SkillId>.name" / ".desc"); a missing key gives
// a readable fallback instead of the raw key. The values of a node are written from SkillNode.Effects ("× 1,30", "5 s",
// "toutes les 20 s", "100 %"), one line per SkillParam; costs and prerequisites are always read from the node.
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
                    return Strings.Format("skilltree.fmt.yourspeed", Number(v));
                case SkillParam.AwaySpeedFactor:
                    return Strings.Format("skilltree.fmt.factor", Number(v));
                default:
                    return Number(v);
            }
        }

        /// <summary>The label and the value of every effect of a node, in table order.</summary>
        public static void EffectLines(SkillNode node, List<KeyValuePair<string, string>> lines)
        {
            lines.Clear();
            if (node == null || node.Effects == null) return;
            for (int e = 0; e < node.Effects.Count; e++)
                lines.Add(new KeyValuePair<string, string>(EffectLabel(node.Effects[e]), EffectValue(node.Effects[e])));
        }

        /// <summary>
        /// How a node is named in a list of prerequisites: the skill name for the node that unlocks it ("Bouclier"), the
        /// skill name and its values for an upgrade ("Conduction (× 1,30)").
        /// </summary>
        public static string NodeLabel(SkillNode node)
        {
            if (node == null) return string.Empty;
            string name = SkillName(node.Skill);
            if (node.UnlocksSkill || node.Effects == null || node.Effects.Count == 0) return name;
            string values = EffectValue(node.Effects[0]);
            for (int e = 1; e < node.Effects.Count; e++) values = Strings.Format("skilltree.list", values, EffectValue(node.Effects[e]));
            return Strings.Format("skilltree.node", name, values);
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

        /// <summary>A share (0..1) as a percentage of the current language ("100 %", "10%").</summary>
        private static string Percent(double share)
        {
            return Strings.Format("fmt.percent", Strings.Decimal(share * 100.0, 0));
        }

        /// <summary>A number without useless decimals: "8", "7,5", "1,25".</summary>
        private static string Number(double value)
        {
            if (Math.Abs(value - Math.Round(value)) < 1e-6) return Strings.Decimal(value, 0);
            if (Math.Abs(value * 10.0 - Math.Round(value * 10.0)) < 1e-6) return Strings.Decimal(value, 1);
            return Strings.Decimal(value, 2);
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
