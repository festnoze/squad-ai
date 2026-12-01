// Display texts of the skill tree screen (docs/skills/SKILLS_CONTRACT.md section 7), French and English together, merged
// into Strings by its static constructor (as PowerSettings.Texts). Owned by the skill tree screen: add every key the
// screen and its card need here ("skilltree.*"), never in Strings.cs.
using System.Collections.Generic;

namespace PainterIO.Runtime
{
    public static class SkillTreeTexts
    {
        private static readonly Dictionary<string, string> fr = new Dictionary<string, string>();
        private static readonly Dictionary<string, string> en = new Dictionary<string, string>();

        static SkillTreeTexts()
        {
            // Screen.
            Text("skilltree.title", "Arbre de compétences", "Skill tree");
            Text("skilltree.credits", "{0} crédits", "{0} credits");
            Text("skilltree.credits.one", "{0} crédit", "{0} credit");
            Text("skilltree.credits.other", "{0} crédits", "{0} credits");
            Text("skilltree.back", "Retour", "Back");
            Text("skilltree.close", "Fermer", "Close");
            Text("skilltree.refund", "Rembourser", "Refund");
            Text("skilltree.refund.title", "Tout rembourser ?", "Refund everything?");
            Text("skilltree.refund.warning",
                 "Tous tes crédits te sont rendus et tu ne possèdes plus aucune compétence. Tu pourras les dépenser autrement.",
                 "You get every credit back and no longer own any skill. You can then spend them another way.");
            Text("skilltree.refund.confirm", "REMBOURSER", "REFUND");
            Text("skilltree.refund.cancel", "ANNULER", "CANCEL");
            // Home screen button.
            Text("skilltree.menu", "Arbre", "Tree");

            // Branches and states.
            Text("skilltree.branch.Mobility", "Mobilité", "Mobility");
            Text("skilltree.branch.Expansion", "Expansion", "Expansion");
            Text("skilltree.branch.Clash", "Affrontement", "Clash");
            Text("skilltree.branch.Protection", "Protection", "Protection");
            Text("skilltree.state.owned", "Acquise", "Owned");
            Text("skilltree.state.available", "Disponible", "Available");
            Text("skilltree.state.locked", "Verrouillée", "Locked");
            Text("skilltree.subtitle", "{0} · {1}", "{0} · {1}");

            // Node card.
            Text("skilltree.buy", "Acquérir ({0})", "Buy ({0})");
            Text("skilltree.buy.label", "Acquérir", "Buy");
            Text("skilltree.owned", "Acquise", "Owned");
            Text("skilltree.reason.locked", "Verrouillée. Acquiers d’abord : {0}", "Locked. Buy first: {0}");
            Text("skilltree.reason.credits.one", "Crédits insuffisants : il te manque {0} crédit.", "Not enough credits: {0} more needed.");
            Text("skilltree.reason.credits.other", "Crédits insuffisants : il te manque {0} crédits.", "Not enough credits: {0} more needed.");
            Text("skilltree.reason.owned", "Tu possèdes déjà cette compétence.", "You already own this skill.");
            Text("skilltree.shared",
                 "Bonus partagé : une fois acquis, il apparaît sur le terrain pour tout le monde, toi comme tes adversaires.",
                 "Shared bonus: once owned, it appears on the field for everyone, you and your opponents alike.");
            Text("skilltree.list", "{0}, {1}", "{0}, {1}");
            Text("skilltree.node", "{0} ({1})", "{0} ({1})");

            // What a node sets (one line per SkillParam: "skilltree.param.<SkillParam>").
            Text("skilltree.param.HomeSpeedFactor", "Vitesse sur ton territoire", "Speed on your territory");
            Text("skilltree.param.ContactScale", "Portée pour couper un fil", "Reach to cut a trail");
            Text("skilltree.param.CoalescenceMaxHoleArea", "Trous comblés jusqu’à", "Holes filled up to");
            Text("skilltree.param.PropagationInterval", "Ton territoire s’étend", "Your territory spreads");
            Text("skilltree.param.PropagationRings", "À chaque fois", "Each time");
            Text("skilltree.param.InheritanceShare", "Territoire hérité", "Territory inherited");
            Text("skilltree.param.KillSpeedBoostPerKill", "Vitesse par élimination", "Speed per elimination");
            Text("skilltree.param.KillSpeedBoostCap", "Maximum", "Maximum");
            Text("skilltree.param.KillShieldDuration", "Invincible après une élimination", "Invincible after an elimination");
            Text("skilltree.param.SelfCross", "Recroiser ton fil sans danger", "Crossing your own trail safely");
            Text("skilltree.param.Lasso", "Lasso", "Lasso");
            Text("skilltree.param.BoostDuration", "Durée de l’accélération", "Boost duration");
            Text("skilltree.param.BoostSpawnInterval", "Le bonus apparaît", "The pickup appears");
            Text("skilltree.param.ShieldDuration", "Durée du bouclier", "Shield duration");
            Text("skilltree.param.ShieldSpawnInterval", "Le bonus apparaît", "The pickup appears");
            Text("skilltree.param.BorderRideFactor", "Vitesse le long de la frontière", "Speed along the border");

            // Value formats ({0} is a number already written in the current language).
            Text("skilltree.fmt.factor", "× {0}", "× {0}");
            Text("skilltree.fmt.seconds", "{0} s", "{0} s");
            Text("skilltree.fmt.every", "toutes les {0} s", "every {0} s");
            Text("skilltree.fmt.area", "{0} u²", "{0} u²");
            Text("skilltree.fmt.plus", "+{0}", "+{0}");
            Text("skilltree.fmt.rings.one", "{0} anneau", "{0} ring");
            Text("skilltree.fmt.rings.other", "{0} anneaux", "{0} rings");
            Text("skilltree.value.on", "Débloqué", "Unlocked");
            Text("skilltree.value.off", "Non", "No");
        }

        /// <summary>The French (0) or English (1) texts.</summary>
        public static IReadOnlyDictionary<string, string> Texts(int language) => language == Strings.English ? en : fr;

        private static void Text(string key, string french, string english)
        {
            fr[key] = french;
            en[key] = english;
        }
    }
}
