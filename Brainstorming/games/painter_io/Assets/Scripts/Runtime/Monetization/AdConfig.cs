// Ads (docs/ADS.md): the configuration. The code defaults below are overlaid by Resources/Config/ads.json (a key left out
// of the file keeps its default), and could later be overlaid again by a remote config (AdService.ApplyRemoteConfig).
// Parsed with JsonUtility, so the field names ARE the json keys.
using System;
using UnityEngine;

namespace PainterIO.Runtime
{
    /// <summary>The two ad formats of the game. No banner: steering uses the whole screen, a banner would be tapped by accident.</summary>
    public enum AdFormat
    {
        /// <summary>Full screen, shown by the game at a natural break (leaving the results of a round).</summary>
        Interstitial,
        /// <summary>Full screen, asked for by the player with a button, in exchange for a reward.</summary>
        Rewarded,
    }

    /// <summary>The ids of one network (the AdMob block of ads.json).</summary>
    [Serializable]
    public sealed class AdNetworkIds
    {
        public string appId = "";
        public string interstitialAdUnitId = "";
        public string rewardedAdUnitId = "";
    }

    [Serializable]
    public sealed class AdConfig
    {
        public const string ProviderNone = "none";
        public const string ProviderSimulated = "simulated";
        public const string ProviderAdMob = "admob";

        /// <summary>The three values of <see cref="mode"/>.</summary>
        public const string ModeSimulated = "simulated";
        public const string ModeTest = "test";
        public const string ModeReal = "real";

        /// <summary>Master switch: false = no ad of any kind, no reward button.</summary>
        public bool enabled = true;

        /// <summary>
        /// The one switch between the three stages of the ads. "simulated": the development stand-in, no SDK, no network
        /// call. "test": the network of <see cref="provider"/> with Google's TEST ad units (the real SDK and its consent
        /// flow, test ads, no revenue, no account needed). "real": that network with the ids of ads.json (the release).
        /// Anything else is read as "simulated".
        /// </summary>
        public string mode = ModeSimulated;

        /// <summary>
        /// The ad network of the test and real modes: "admob" (needs the SDK and the define PIO_ADS_ADMOB), or "none" for
        /// no ad at all. "simulated" is still understood here and means the simulated mode.
        /// </summary>
        public string provider = ProviderAdMob;

        /// <summary>
        /// Windows and the editor have no ad SDK (a real network only ever runs on Android): true shows the stand-in there
        /// in every mode, false shows no ad there.
        /// </summary>
        public bool simulatedOnDesktop = true;

        // ----- Interstitial at the end of a round: the frequency rules (AdPolicy) -----

        /// <summary>"both", "win" or "fail": which round ends may be followed by an interstitial.</summary>
        public string placement = "both";

        /// <summary>No interstitial before the player's Nth round ever played (1 = from the first one).</summary>
        public int firstEligibleRound = 4;

        /// <summary>At most one interstitial every N eligible round ends.</summary>
        public int everyNRoundEnds = 2;

        public float minSecondsBetweenAds = 150f;

        /// <summary>No interstitial in the first seconds of a session.</summary>
        public float minSecondsAfterLaunch = 90f;

        /// <summary>A round shorter than this (a quick death, a retry) is not followed by an ad and does not count.</summary>
        public float minSecondsInRound = 20f;

        /// <summary>0 = no cap.</summary>
        public int maxAdsPerSession = 0;

        // ----- Rewarded ads: what the player gets -----

        /// <summary>After a victory on a country: watch an ad for bonus skill credits, once per conquered country.</summary>
        public bool rewardedCredit = true;
        public int rewardCredits = 1;

        /// <summary>After a defeat: watch an ad to play the next round against weaker opponents.</summary>
        public bool rewardedHelp = true;

        /// <summary>How many points of bot difficulty (0..100) the help takes off for one round.</summary>
        public float helpDifficultyPoints = 25f;

        /// <summary>The help is only offered when the round's difficulty is at least this (percent): below, it would change nothing.</summary>
        public float helpMinDifficultyPercent = 5f;

        /// <summary>
        /// Rule v2.9: on the defeat screen of a real round, CONTINUER revives the human after a rewarded ad watched to the
        /// end (GameDirector.Continue). No limit per round; offered at every death that can be undone.
        /// </summary>
        public bool rewardedContinue = true;

        /// <summary>Seconds the CONTINUER button stays on the defeat screen (its countdown); at 0 it disappears.</summary>
        public float continueSeconds = 10f;

        // ----- Audience -----

        /// <summary>"unspecified", "teen" or "child": passed to the network (AdMob AgeRestrictedTreatment).</summary>
        public string ageTreatment = "unspecified";

        /// <summary>"G", "PG", "T" or "MA": the highest content rating of the ads the network may serve.</summary>
        public string maxAdContentRating = "PG";

        // ----- The simulated provider -----

        /// <summary>Length of a simulated ad, and when its Skip button unlocks (seconds).</summary>
        public float simulatedSeconds = 6f;
        public float simulatedSkippableAfter = 3f;

        // ----- Networks -----

        /// <summary>The REAL AdMob ids (the real mode). The test mode never reads them: it uses <see cref="GoogleTestIds"/>.</summary>
        public AdNetworkIds admob = new AdNetworkIds();

        public static AdConfig Defaults() => new AdConfig();

        /// <summary>
        /// Google's official AdMob TEST ids for Android: public, the same for every app, they always fill and never pay.
        /// The ids of the test mode. The app id is also the one of Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset
        /// until the real one replaces it.
        /// </summary>
        public static AdNetworkIds GoogleTestIds()
        {
            return new AdNetworkIds
            {
                appId = "ca-app-pub-3940256099942544~3347511713",
                interstitialAdUnitId = "ca-app-pub-3940256099942544/1033173712",
                rewardedAdUnitId = "ca-app-pub-3940256099942544/5224354917",
            };
        }

        /// <summary>The AdMob ids of this mode: the admob block of ads.json in real mode only, Google's test ids otherwise.</summary>
        public AdNetworkIds AdMobIds()
        {
            return mode == ModeReal ? admob ?? new AdNetworkIds() : GoogleTestIds();
        }

        /// <summary>True for one of the three mode names.</summary>
        public static bool IsMode(string name)
        {
            return name == ModeSimulated || name == ModeTest || name == ModeReal;
        }

        /// <summary>
        /// 'json' overlaid on a copy of 'over' (the keys it holds replace the values, the others are kept). A broken text
        /// returns the copy unchanged and says why in 'problem' (null when all went well).
        /// </summary>
        public static AdConfig Parse(string json, AdConfig over, out string problem)
        {
            problem = null;
            AdConfig config = JsonUtility.FromJson<AdConfig>(JsonUtility.ToJson(over ?? Defaults()));
            if (string.IsNullOrWhiteSpace(json))
            {
                problem = "empty text";
                return config.Clamped();
            }
            try
            {
                JsonUtility.FromJsonOverwrite(json, config);
            }
            catch (Exception e)
            {
                problem = e.Message;
                return JsonUtility.FromJson<AdConfig>(JsonUtility.ToJson(over ?? Defaults())).Clamped();
            }
            return config.Clamped();
        }

        /// <summary>Puts every value back in a sane range (a hand-edited file never breaks the game).</summary>
        public AdConfig Clamped()
        {
            mode = NormalizeName(mode);
            if (!IsMode(mode)) mode = ModeSimulated;
            provider = NormalizeName(provider) ?? ProviderNone;
            placement = NormalizeName(placement) ?? "both";
            if (placement != "win" && placement != "fail") placement = "both";
            firstEligibleRound = Mathf.Max(1, firstEligibleRound);
            everyNRoundEnds = Mathf.Max(1, everyNRoundEnds);
            minSecondsBetweenAds = Mathf.Max(0f, Finite(minSecondsBetweenAds, 150f));
            minSecondsAfterLaunch = Mathf.Max(0f, Finite(minSecondsAfterLaunch, 90f));
            minSecondsInRound = Mathf.Max(0f, Finite(minSecondsInRound, 20f));
            maxAdsPerSession = Mathf.Max(0, maxAdsPerSession);
            rewardCredits = Mathf.Clamp(rewardCredits, 0, 5);
            helpDifficultyPoints = Mathf.Clamp(Finite(helpDifficultyPoints, 25f), 0f, 100f);
            helpMinDifficultyPercent = Mathf.Clamp(Finite(helpMinDifficultyPercent, 5f), 0f, 100f);
            continueSeconds = Mathf.Clamp(Finite(continueSeconds, 10f), 3f, 30f);
            ageTreatment = NormalizeName(ageTreatment) ?? "unspecified";
            if (ageTreatment != "teen" && ageTreatment != "child") ageTreatment = "unspecified";
            maxAdContentRating = string.IsNullOrWhiteSpace(maxAdContentRating) ? "PG" : maxAdContentRating.Trim().ToUpperInvariant();
            if (maxAdContentRating != "G" && maxAdContentRating != "T" && maxAdContentRating != "MA") maxAdContentRating = "PG";
            simulatedSeconds = Mathf.Clamp(Finite(simulatedSeconds, 6f), 1f, 60f);
            simulatedSkippableAfter = Mathf.Clamp(Finite(simulatedSkippableAfter, 3f), 0f, simulatedSeconds);
            if (admob == null) admob = new AdNetworkIds();
            return this;
        }

        /// <summary>
        /// The provider this process uses: "none" when the switch is off or ads may not run here (batch mode, probes). In
        /// simulated mode, the stand-in. In test and real mode, the network on Android only: the desktop has no SDK and
        /// gets the stand-in instead. On the desktop the stand-in needs simulatedOnDesktop, in every mode.
        /// </summary>
        public string ResolveProvider(bool android, bool runtimeAllowed)
        {
            if (!enabled || !runtimeAllowed || provider == ProviderNone) return ProviderNone;
            bool standIn = (mode != ModeTest && mode != ModeReal) || provider == ProviderSimulated;
            if (standIn || !android) return android || simulatedOnDesktop ? ProviderSimulated : ProviderNone;
            return provider;
        }

        /// <summary>A provider or option name as the code compares it: trimmed, lower case; null for an empty one.</summary>
        public static string NormalizeName(string name)
        {
            return string.IsNullOrWhiteSpace(name) ? null : name.Trim().ToLowerInvariant();
        }

        private static float Finite(float value, float fallback)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? fallback : value;
        }
    }
}
