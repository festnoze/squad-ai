// Ads (docs/ADS.md): the display texts of the ad layer, French and English together, merged into Strings by its static
// constructor (as SkillTreeTexts). Every "ads.*" key lives here, never in Strings.cs.
using System.Collections.Generic;

namespace PainterIO.Runtime
{
    public static class AdTexts
    {
        private static readonly Dictionary<string, string> fr = new Dictionary<string, string>();
        private static readonly Dictionary<string, string> en = new Dictionary<string, string>();

        static AdTexts()
        {
            // Rewarded offers on the results screen.
            Text("ads.offer.credit.one", "Pub : +{0} crédit", "Ad: +{0} credit");
            Text("ads.offer.credit.other", "Pub : +{0} crédits", "Ad: +{0} credits");
            Text("ads.offer.help", "Pub : adversaires plus faciles", "Ad: easier opponents");
            Text("ads.offer.done.credit", "Crédit gagné !", "Credit earned!");
            Text("ads.offer.done.help", "Prochaine manche plus facile", "Next round made easier");
            Text("ads.offer.unavailable", "Pas de pub disponible", "No ad available");
            // Options.
            Text("ads.privacy.button", "Confidentialité des pubs", "Ad privacy");
            Text("ads.close", "FERMER", "CLOSE");
            // The simulated provider (development only).
            Text("ads.simulated.badge", "SIMULATION, AUCUNE VRAIE PUB", "SIMULATION, NO REAL AD");
            Text("ads.simulated.title", "Publicité", "Advertisement");
            Text("ads.simulated.body", "Ici s’affichera une vraie publicité.\nFormat : {0}\nEmplacement : {1}",
                 "A real ad will show here.\nFormat: {0}\nPlacement: {1}");
            Text("ads.simulated.interstitial", "interstitiel", "interstitial");
            Text("ads.simulated.rewarded", "vidéo récompensée", "rewarded video");
            Text("ads.simulated.countdown", "Encore {0} s", "{0} s left");
            Text("ads.simulated.skip", "PASSER", "SKIP");
            Text("ads.simulated.collect", "RÉCUPÉRER", "COLLECT");
            Text("ads.privacy.badge", "SIMULATION", "SIMULATION");
            Text("ads.privacy.title", "Confidentialité des pubs", "Ad privacy");
            Text("ads.privacy.body",
                 "Avec une vraie régie, ce bouton rouvre le formulaire de consentement, où tu peux changer d’avis sur les pubs personnalisées.",
                 "With a real ad network, this button reopens the consent form, where you can change your mind about personalised ads.");
        }

        /// <summary>The texts of that language (Strings.French or Strings.English).</summary>
        public static IEnumerable<KeyValuePair<string, string>> Texts(int language)
        {
            return language == Strings.English ? en : fr;
        }

        private static void Text(string key, string french, string english)
        {
            fr[key] = french;
            en[key] = english;
        }
    }
}
