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

        /// <summary>Master switch: false = no ad of any kind, no reward button.</summary>
        public bool enabled = true;

        /// <summary>"none", "simulated" (the development stand-in, no SDK) or "admob" (needs the SDK and the define PIO_ADS_ADMOB).</summary>
        public string provider = ProviderSimulated;

        /// <summary>The simulated provider also runs on Windows and in the editor (a real network only ever runs on Android).</summary>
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

        public AdNetworkIds admob = new AdNetworkIds();

        public static AdConfig Defaults() => new AdConfig();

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
        /// The provider this process uses: "none" when the switch is off or ads may not run here (batch mode, probes); the
        /// simulated one on Android, and on the desktop when simulatedOnDesktop; a real network on Android only.
        /// </summary>
        public string ResolveProvider(bool android, bool runtimeAllowed)
        {
            if (!enabled || !runtimeAllowed || provider == ProviderNone) return ProviderNone;
            if (provider == ProviderSimulated) return android || simulatedOnDesktop ? ProviderSimulated : ProviderNone;
            return android ? provider : ProviderNone;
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
