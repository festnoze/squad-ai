// Ads (docs/ADS.md): the frequency rules of the interstitial that follows a round. Pure: no Unity object, the only state
// is the AdPolicyState passed in, so every rule is covered by EditMode tests.
namespace PainterIO.Runtime
{
    /// <summary>Why a round end is followed by an interstitial or not (logged, and read by the tests).</summary>
    public enum AdDecision
    {
        Show,
        /// <summary>The master switch is off, or no provider is active.</summary>
        Disabled,
        /// <summary>This outcome (a win or a defeat) does not show ads (AdConfig.placement).</summary>
        PlacementOff,
        /// <summary>The player has not played AdConfig.firstEligibleRound rounds yet.</summary>
        TooEarlyRound,
        /// <summary>The round lasted less than AdConfig.minSecondsInRound: not counted.</summary>
        QuickEnd,
        SessionCap,
        TooSoonAfterLaunch,
        /// <summary>Within AdConfig.minSecondsBetweenAds of the last ad (a rewarded one counts).</summary>
        Cooldown,
        /// <summary>Fewer than AdConfig.everyNRoundEnds eligible ends since the last ad.</summary>
        NotEveryRound,
    }

    /// <summary>One round end, as the policy sees it.</summary>
    public struct AdRoundEnd
    {
        public bool Won;
        /// <summary>How long the round lasted (seconds of game).</summary>
        public float SecondsInRound;
        /// <summary>How many rounds the player has played since the first launch, this one included.</summary>
        public int RoundsPlayed;
    }

    /// <summary>The ad bookkeeping of a session (in memory: a new session starts fresh).</summary>
    public sealed class AdPolicyState
    {
        /// <summary>The session start, on the same clock as the "now" given to AdPolicy.Decide.</summary>
        public float SessionStart;
        /// <summary>When the last ad showed; negative when none did this session.</summary>
        public float LastAdAt = -1f;
        /// <summary>Eligible round ends counted since the last interstitial.</summary>
        public int EndsSinceAd;
        public int AdsThisSession;

        /// <summary>An interstitial really showed: the cooldown and the every-N count start again.</summary>
        public void RecordInterstitial(float now)
        {
            LastAdAt = now;
            EndsSinceAd = 0;
            AdsThisSession++;
        }

        /// <summary>A rewarded ad showed: it only starts the cooldown again (the player has just watched an ad).</summary>
        public void RecordRewarded(float now)
        {
            LastAdAt = now;
        }
    }

    /// <summary>
    /// The rules, the way casual games cap their interstitials: never during the player's first rounds, never after a
    /// quick death, never in the first minute and a half of a session, a cooldown between two ads, at most one every N
    /// eligible round ends, an optional cap per session.
    /// </summary>
    public static class AdPolicy
    {
        public static bool PlacementAllows(string placement, bool won)
        {
            return placement == "both" || (won ? placement == "win" : placement == "fail");
        }

        /// <summary>
        /// The decision for that round end at 'now'. An end that passes the round rules (enabled, placement, enough rounds
        /// played, long enough) counts toward everyNRoundEnds (state.EndsSinceAd grows) even when a time rule then holds
        /// the ad back, so the first eligible end after a cooldown shows it. The caller records the ad
        /// (AdPolicyState.RecordInterstitial) only once it really showed.
        /// </summary>
        public static AdDecision Decide(AdConfig config, AdPolicyState state, AdRoundEnd end, float now)
        {
            if (config == null || state == null || !config.enabled) return AdDecision.Disabled;
            if (!PlacementAllows(config.placement, end.Won)) return AdDecision.PlacementOff;
            if (end.RoundsPlayed < config.firstEligibleRound) return AdDecision.TooEarlyRound;
            if (end.SecondsInRound < config.minSecondsInRound) return AdDecision.QuickEnd;
            state.EndsSinceAd++;
            if (config.maxAdsPerSession > 0 && state.AdsThisSession >= config.maxAdsPerSession) return AdDecision.SessionCap;
            if (now - state.SessionStart < config.minSecondsAfterLaunch) return AdDecision.TooSoonAfterLaunch;
            if (state.LastAdAt >= 0f && now - state.LastAdAt < config.minSecondsBetweenAds) return AdDecision.Cooldown;
            if (state.EndsSinceAd < config.everyNRoundEnds) return AdDecision.NotEveryRound;
            return AdDecision.Show;
        }
    }
}
