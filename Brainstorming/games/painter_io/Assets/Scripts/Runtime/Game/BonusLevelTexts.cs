// Display texts of the bonus level (docs/BONUS_LEVEL_PLAN.md section 9, rule v2.7), French and English together, merged
// into Strings by its static constructor (as SkillTreeTexts). Every "bonus.*" key lives here, never in Strings.cs: the
// bonus level HUD and its intro card (BonusLevelHud), the post-level screen (BonusSummaryScreen), the coin shop
// (BonusShopPanel, also in the CONVERTIR popup of SkillTreeScreen) and the start stock line of the country screen
// (EuropeScreen). The currency of the level is the "pièce" / "coin", never to be confused with the skill "crédit".
using System.Collections.Generic;

namespace PainterIO.Runtime
{
    public static class BonusLevelTexts
    {
        private static readonly Dictionary<string, string> fr = new Dictionary<string, string>();
        private static readonly Dictionary<string, string> en = new Dictionary<string, string>();

        static BonusLevelTexts()
        {
            // The currency: "12 pièces" (Strings.Count: French 0 and 1 are singular).
            Text("bonus.coins.one", "{0} pièce", "{0} coin");
            Text("bonus.coins.other", "{0} pièces", "{0} coins");

            // Intro card (shown while the level waits at its ready gate). {0} = the length of the level in seconds.
            Text("bonus.intro.title", "NIVEAU BONUS", "BONUS LEVEL");
            Text("bonus.intro.text", "Ramasse un maximum de pièces en {0} s !", "Grab as many coins as you can in {0} s!");
            Text("bonus.intro.use", "Échange-les ensuite contre des crédits ou des bonus.", "Then trade them for credits or bonuses.");
            Text("bonus.intro.swipe", "Glisse pour commencer", "Swipe to start");
            // The kind of the level (BonusLevelRules.KindOf), under the intro card's title: its name and a one-line tip.
            Text("bonus.kind.race", "COURSE", "RACE");
            Text("bonus.kind.race_tip", "Suis les lignes de pièces sans en sortir.", "Follow the coin lines without leaving them.");
            Text("bonus.kind.hunt", "CHASSE AU TRÉSOR", "TREASURE HUNT");
            Text("bonus.kind.hunt_tip", "Trouve les cachettes : les petites pistes y mènent.", "Find the caches: the thin trails lead to them.");
            Text("bonus.kind.mixed", "COURSE AU TRÉSOR", "TREASURE RACE");
            Text("bonus.kind.mixed_tip", "Suis les lignes : elles mènent aux cachettes.", "Follow the lines: they lead to the caches.");
            // Rule v2.11: the game of the level (BonusLevelRules.ModeOf), same place on the card.
            // Rule v2.15: the runner is the SLALOM (docs/BONUS_LEVELS_V3.md section 4).
            Text("bonus.mode.runner", "SLALOM", "SLALOM");
            Text("bonus.mode.runner_tip", "Ton pion suit ton doigt : passe entre les piquets et fonce jusqu’à l’arrivée !", "Your pawn follows your finger: go through the gates and race to the finish!");
            // The slalom's own HUD (SlalomDriver). {0} of streak = gates passed in a row; gates = passed, total; pays = coins.
            Text("bonus.slalom.streak", "SÉRIE x{0}", "STREAK x{0}");
            Text("bonus.slalom.gates", "Portes {0}/{1}", "Gates {0}/{1}");
            Text("bonus.slalom.gate_pay", "+{0}", "+{0}");
            Text("bonus.slalom.miss", "RATÉ", "MISSED");
            Text("bonus.slalom.turbo", "TURBO !", "TURBO!");
            Text("bonus.slalom.finish", "ARRIVÉE !", "FINISH!");
            Text("bonus.slalom.finish_pay", "+{0} pièces", "+{0} coins");
            // Rule v2.15: the treasure maze (TreasureMazeFx). {0} of distance = metres to the chest, of chest = its coins,
            // of time_bonus = the coins of the time bonus.
            Text("bonus.mode.maze", "LABYRINTHE AU TRÉSOR", "TREASURE MAZE");
            Text("bonus.mode.maze_tip", "Suis la boussole dorée jusqu’au coffre : 50 pièces t’attendent !", "Follow the golden compass to the chest: 50 coins await!");
            Text("bonus.maze.distance", "{0} m", "{0} m");
            Text("bonus.maze.found", "TRÉSOR !", "TREASURE!");
            Text("bonus.maze.chest", "+{0}", "+{0}");
            Text("bonus.maze.time_bonus", "+{0} RAPIDITÉ", "+{0} SPEED");
            Text("bonus.mode.loop", "COUP DE FILET", "ROUND-UP");
            Text("bonus.mode.loop_tip", "Entoure les pièces puis reviens chez toi : tout ce que tu encercles est à toi.", "Circle the coins, then come home: all you enclose is yours.");
            // Rule v2.15 (docs/BONUS_LEVELS_V3.md section 6): the piggy bank level. {0} of name = its number, {0} of combo
            // = the streak, {0} / {1} of left = piggy banks still whole / all of them, {0} of gain = coins.
            Text("bonus.mode.piggy", "CASSE-TIRELIRES", "PIGGY SMASH");
            Text("bonus.mode.piggy_tip", "Tu es invincible ! Coupe la traînée des tirelires pour les faire éclater.", "You're invincible! Cut the piggy banks' trails to burst them.");
            Text("bonus.piggy.name", "Tirelire {0}", "Piggy {0}");
            Text("bonus.piggy.combo2", "DOUBLE !", "DOUBLE!");
            Text("bonus.piggy.combo3", "TRIPLE !", "TRIPLE!");
            Text("bonus.piggy.combo4", "QUADRUPLE !", "QUADRUPLE!");
            Text("bonus.piggy.comboN", "COMBO x{0} !", "COMBO x{0}!");
            Text("bonus.piggy.jackpot", "JACKPOT !", "JACKPOT!");
            Text("bonus.piggy.all", "Toutes les tirelires sont cassées !", "Every piggy bank is smashed!");
            Text("bonus.piggy.left", "Tirelires : {0}/{1}", "Piggies: {0}/{1}");
            Text("bonus.piggy.gain", "+{0}", "+{0}");
            // Rule v2.11: the hidden list of the bonus levels (country screen, typing "bonus"). {0} of field = a structure's name.
            Text("bonus.list.title", "NIVEAUX BONUS", "BONUS LEVELS");
            Text("bonus.list.hint", "Choisis un niveau pour y jouer tout de suite.", "Pick a level to play it right away.");
            Text("bonus.list.field", "{0} (champ libre)", "{0} (open field)");

            // HUD counter: the coins collected in this level.
            Text("bonus.hud.coins", "{0}", "{0}");

            // Post-level screen.
            Text("bonus.summary.title", "Niveau bonus terminé !", "Bonus level complete!");
            Text("bonus.summary.gain.one", "+{0} pièce", "+{0} coin");
            Text("bonus.summary.gain.other", "+{0} pièces", "+{0} coins");
            Text("bonus.summary.none", "Aucune pièce cette fois", "No coin this time");
            Text("bonus.summary.kept", "Les pièces non dépensées sont conservées.", "Unspent coins are kept.");
            Text("bonus.summary.next", "CONTINUER", "CONTINUE");

            // Shop (BonusShopPanel). {0} of wallet = "125 pièces" (bonus.coins).
            Text("bonus.shop.wallet", "Tu as {0}", "You have {0}");
            Text("bonus.shop.credit.one", "{0} crédit", "{0} credit");
            Text("bonus.shop.credit.other", "{0} crédits", "{0} credits");
            Text("bonus.shop.credit_detail", "À dépenser dans l’arbre de compétences", "To spend in the skill tree");
            Text("bonus.shop.speed", "Vitesse : {0} s", "Speed: {0} s");
            Text("bonus.shop.shield", "Immunité : {0} s", "Immunity: {0} s");
            Text("bonus.shop.next_round", "au début de la prochaine manche", "at the start of your next round");
            // Why an offer cannot be bought: coins missing ({0} = how many), the stock would pass its cap ({0} = the cap in s).
            Text("bonus.shop.missing.one", "Il te manque {0} pièce", "{0} more coin needed");
            Text("bonus.shop.missing.other", "Il te manque {0} pièces", "{0} more coins needed");
            Text("bonus.shop.full", "Stock plein ({0} s max)", "Stock full ({0} s max)");
            Text("bonus.shop.unavailable", "Indisponible", "Unavailable");
            // The start stock waiting for the next country round ({0} boost seconds, {1} shield seconds).
            Text("bonus.shop.stock", "Au départ : vitesse {0} s · immunité {1} s", "At the start: speed {0} s · immunity {1} s");
            Text("bonus.shop.stock_boost", "Au départ : vitesse {0} s", "At the start: speed {0} s");
            Text("bonus.shop.stock_shield", "Au départ : immunité {0} s", "At the start: immunity {0} s");
            // The shop popup of the skill tree.
            Text("bonus.shop.title", "CONVERTIR TES PIÈCES", "CONVERT YOUR COINS");
            Text("bonus.shop.close", "FERMER", "CLOSE");

            // Skill tree (SkillTreeScreen): the button next to the wallet that opens the shop popup.
            Text("bonus.tree.convert", "CONVERTIR", "CONVERT");

            // Country screen (EuropeScreen, Flow agent): the stock line under the difficulty line ({0} boost seconds,
            // {1} shield seconds).
            Text("bonus.europe.stock", "Bonus de départ : vitesse {0} s · bouclier {1} s", "Starting bonus: speed {0} s · shield {1} s");
            Text("bonus.europe.stock_boost", "Bonus de départ : vitesse {0} s", "Starting bonus: speed {0} s");
            Text("bonus.europe.stock_shield", "Bonus de départ : bouclier {0} s", "Starting bonus: shield {0} s");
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
