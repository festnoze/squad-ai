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
            Text("skilltree.refund", "Tout rembourser", "Refund all");
            // The button that shows or hides the locked nodes: its text says what a tap does.
            Text("skilltree.locked.show", "Montrer tous", "Show all");
            Text("skilltree.locked.hide", "Cacher verrouillés", "Hide locked");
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
            // 2026-12-03: Coalescence alone, the red branch to the right of the core.
            Text("skilltree.branch.Consolidation", "Consolidation", "Consolidation");
            // Rule v2.8: the safe self-crossing, the lasso, the wider bridge and the severed capture, to the left of the core.
            Text("skilltree.branch.Tactics", "Tactique", "Tactics");
            // Rule v2.10: every field bonus and their common spawn rate.
            Text("skilltree.branch.Bonus", "Bonus", "Bonuses");
            Text("skilltree.state.owned", "Acquise", "Owned");
            Text("skilltree.state.available", "Disponible", "Available");
            Text("skilltree.state.locked", "Verrouillée", "Locked");
            Text("skilltree.subtitle", "{0} · {1}", "{0} · {1}");

            // Node card.
            Text("skilltree.buy", "Acheter ({0})", "Buy ({0})");
            // Rule v2.13 (EVOLVING_SKILLS section 7): "Acheter" at level 0, "Améliorer" for each next level.
            Text("skilltree.buy.label", "Acheter", "Buy");
            Text("skilltree.upgrade.label", "Améliorer", "Upgrade");
            Text("skilltree.owned", "Acquise", "Owned");
            // Rule v2.13: the level of an evolving node (card, tooltip), its badge at the safety stop and the reason shown there.
            Text("skilltree.level", "Niveau {0}", "Level {0}");
            Text("skilltree.max", "MAX", "MAX");
            Text("skilltree.reason.max", "Niveau maximal atteint : cette compétence ne peut plus progresser.",
                 "Highest level reached: this skill cannot go further.");
            // Refund of one owned node (the card's button, and the confirmation when other owned nodes need it).
            Text("skilltree.refund.label", "Rembourser", "Refund");
            Text("skilltree.refundnode.title", "Rembourser {0} ?", "Refund {0}?");
            Text("skilltree.refundnode.warning",
                 "D’autres compétences acquises en dépendent. Voici tout ce qui sera remboursé :",
                 "Other skills you own depend on it. Here is everything that will be refunded:");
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
            Text("skilltree.param.PropagationRings", "Anneaux par vague", "Rings per wave");
            Text("skilltree.param.InheritanceShare", "Territoire hérité", "Territory inherited");
            Text("skilltree.param.KillSpeedBoostPerKill", "Vitesse par élimination", "Speed per elimination");
            Text("skilltree.param.KillSpeedBoostCap", "Maximum", "Maximum");
            Text("skilltree.param.KillShieldDuration", "Invincible après une élimination", "Invincible after an elimination");
            Text("skilltree.param.SelfCross", "Recroiser ton fil sans danger", "Crossing your own trail safely");
            Text("skilltree.param.Lasso", "Lasso", "Lasso");
            Text("skilltree.param.BoostDuration", "Durée du bonus de vitesse", "Speed bonus duration");
            Text("skilltree.param.BoostSpawnInterval", "Le bonus apparaît", "The pickup appears");
            Text("skilltree.param.ShieldDuration", "Durée du bonus bouclier", "Shield bonus duration");
            Text("skilltree.param.ShieldSpawnInterval", "Le bonus apparaît", "The pickup appears");
            Text("skilltree.param.BorderRideFactor", "Vitesse le long de la frontière", "Speed along the border");
            Text("skilltree.param.SeveredCapture", "Terrain adverse que tu coupes du reste", "Rival land you cut off from the rest");
            Text("skilltree.param.BridgeHalfWidth", "Demi-largeur du pont", "Half width of the bridge");
            // Rule v2.5: the Bomb field bonus.
            Text("skilltree.param.BombRadius", "Rayon de l’explosion", "Blast radius");
            Text("skilltree.param.BombSpawnInterval", "La bombe apparaît", "The bomb appears");
            // Rule v2.8: the spark and the away speed.
            Text("skilltree.param.SparkSpeedFactor", "Étincelle", "Spark");
            Text("skilltree.param.AwaySpeedFactor", "Vitesse hors de ton territoire", "Speed outside your territory");
            // Rule v2.10: the spawn interval common to every field bonus.
            Text("skilltree.param.BonusSpawnInterval", "Chaque bonus apparaît", "Each bonus appears");

            // Rule v2.13: the label of the card's line "current › next" when it says more than the value's own label
            // (an interval is written "20 s" there: the label carries the "every").
            Text("skilltree.progress.PropagationInterval", "Une vague toutes les", "One wave every");
            Text("skilltree.progress.BonusSpawnInterval", "Chaque bonus apparaît toutes les", "Each bonus appears every");
            Text("skilltree.progress.SparkSpeedFactor", "Vitesse de l’étincelle, fois la tienne", "Spark speed, times yours");
            Text("skilltree.progress.KillSpeedBoostCap", "Vitesse gagnée au maximum", "Most speed gained");

            // Value formats ({0} is a number already written in the current language).
            Text("skilltree.fmt.factor", "× {0}", "× {0}");
            // Rule v2.13: the short values of the line "current › next" and of the tooltip ("×1,4 › ×1,6"). The UI font has
            // no arrow glyph: the text uses "›" and the card draws an arrow (SkillTreeArt.ArrowSprite).
            Text("skilltree.short.factor", "×{0}", "×{0}");
            Text("skilltree.fmt.next", "{0} › {1}", "{0} › {1}");
            Text("skilltree.fmt.yourspeed", "× {0} ta vitesse", "× {0} your speed");
            Text("skilltree.fmt.seconds", "{0} s", "{0} s");
            Text("skilltree.fmt.every", "toutes les {0} s", "every {0} s");
            Text("skilltree.fmt.area", "{0} u²", "{0} u²");
            Text("skilltree.fmt.plus", "+{0}", "+{0}");
            Text("skilltree.fmt.rings.one", "{0} anneau", "{0} ring");
            Text("skilltree.fmt.rings.other", "{0} anneaux", "{0} rings");
            Text("skilltree.value.on", "Débloqué", "Unlocked");
            Text("skilltree.value.off", "Non", "No");
            Text("skilltree.value.yours", "Il devient le tien", "It becomes yours");
            // Skills that are a rule on the skills page: the tree gives them a name and a description of their own.
            Text("skilltree.skill.SeveredTerritory.name", "Conquête du terrain coupé", "Severed land conquest");
            Text("skilltree.skill.SeveredTerritory.desc", "Quand ta capture coupe le terrain d’un rival en morceaux, les morceaux séparés deviennent les tiens",
                 "When your capture cuts a rival’s land into pieces, the pieces cut off become yours");
            Text("skilltree.skill.BridgeBand.name", "Pont élargi", "Wider bridge");
            Text("skilltree.skill.BridgeBand.desc", "La bande qui relie ton domaine à un terrain hérité ou coupé est plus large",
                 "The band that joins your domain to inherited or cut land is wider");
            // Rule v2.8: two skills of the tree only.
            Text("skilltree.skill.Spark.name", "Étincelle", "Spark");
            Text("skilltree.skill.Spark.desc",
                 "Sans cette compétence, si ton fil est coupé hors de ton domaine, tu es éliminé sur-le-champ. Avec elle, une traînée de poudre s’allume : une étincelle remonte ton fil coupé et tu survis si tu rentres dans ton domaine avant qu’elle ne te rattrape. Niveau 1 : elle file à 4 fois ta vitesse ; chaque niveau la ralentit, jusqu’à 1,25 fois.",
                 "Without this skill, if your trail is cut outside your domain you are eliminated at once. With it, a powder trail lights up: a spark runs up your cut trail and you survive if you get back to your domain before it catches you. Level 1: it runs at 4 times your speed; each level slows it down, to 1.25 times.");
            // Designer request 2026-12-03: the two speeds are named after where they apply, inside or outside one's domain
            // (the skills page keeps "Conduction", the name of the biome power).
            Text("skilltree.skill.Conduction.name", "Vitesse interne", "Inner speed");
            Text("skilltree.skill.Conduction.desc",
                 "Tu vas plus vite dans ton domaine. La vitesse externe, elle, accélère tes sorties.",
                 "You move faster inside your domain. Outer speed is the speed of your trips out.");
            Text("skilltree.skill.AwaySpeed.name", "Vitesse externe", "Outer speed");
            Text("skilltree.skill.AwaySpeed.desc",
                 "Tu vas plus vite hors de ton domaine, pendant que tu traces ton fil : tes sorties sont plus courtes et plus sûres. La vitesse interne, elle, accélère dans ton domaine.",
                 "You move faster outside your domain, while you draw your trail: your trips out are shorter and safer. Inner speed is the speed inside your domain.");
            // Rule v2.10 (designer request 2026-12-03): the Bonus branch. Its first node makes the bonuses appear, its
            // upgrades make every bonus appear more often.
            Text("skilltree.skill.FieldBonus.name", "Bonus", "Bonuses");
            Text("skilltree.skill.FieldBonus.desc",
                 "Des bonus apparaissent sur le terrain, pour tout le monde : le bonus de vitesse, le bonus bouclier et le bonus bombe. Le premier qui en touche un, toi ou un adversaire, le gagne. Chaque niveau les fait tous apparaître plus souvent ; la suite de la branche renforce chacun d’eux.",
                 "Bonuses appear on the field, for everyone: the speed bonus, the shield bonus and the bomb bonus. The first to touch one, you or an opponent, gets it. Each level makes them all appear more often; the rest of the branch makes each of them stronger.");
            // Rule v2.13: the two nodes of Propagation share its skill (name, icon, demo); the rings node has a name and a
            // description of its own so the card, the tooltip and the refund list tell them apart.
            Text("skilltree.node.propagation-rings.name", "Anneaux de propagation", "Propagation rings");
            Text("skilltree.node.propagation-rings.desc",
                 "Chaque vague de ta propagation fait avancer ton domaine de plusieurs anneaux d’un coup. Chaque niveau ajoute un anneau par vague.",
                 "Each wave of your propagation moves your domain out by several rings at once. Each level adds one ring per wave.");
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
