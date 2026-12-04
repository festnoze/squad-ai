// Ads (docs/ADS.md): where the ads meet the game.
//
// Interstitial: GameDirector tells OnRoundEnded when a real round ends; the policy decides (AdPolicy). The ad itself shows
// when the player LEAVES the results (Replay, Next country, Back to the map): the results buttons go through
// aLeaveResults, which shows the ad first and then does what the button does. A natural break, never in the middle of a
// round, and the player is not about to tap something else.
//
// Rewarded: the results screen shows at most one offer (OfferFor) and claims it (aClaim):
// - after a victory on a country, bonus skill credits, once per conquered country (SkillProgress.GrantBonus);
// - after a defeat, weaker opponents for the next round (AdRewards.GrantHelp).
// Rule v2.9: on the defeat screen of a real round, CONTINUER (ContinueAvailable, aClaimContinue) revives the human and the
// round resumes (GameDirector.Continue); while it is offered the help offer waits, and comes back once it is gone.
using System;
using System.Threading.Tasks;
using UnityEngine;

namespace PainterIO.Runtime
{
    /// <summary>What a rewarded ad gives on the results screen.</summary>
    public enum AdOffer
    {
        None,
        /// <summary>Bonus skill credits for the country just won.</summary>
        Credit,
        /// <summary>The next round is played against weaker opponents.</summary>
        Help,
        /// <summary>Rule v2.9: the round resumes with the human revived (the CONTINUER button of the defeat screen).</summary>
        Continue,
    }

    /// <summary>The one-round effects a rewarded ad gave (in memory: lost when the app closes).</summary>
    public static class AdRewards
    {
        private static bool helpUsed;

        /// <summary>Bot difficulty (0..1) taken off the next round; 0 when no help is armed.</summary>
        public static double HelpPoints { get; private set; }

        public static bool HelpActive => HelpPoints > 0.0;

        /// <summary>Arms the help: the next real round is played 'points' (0..1) of difficulty lower.</summary>
        public static void GrantHelp(double points)
        {
            HelpPoints = Math.Max(0.0, Math.Min(1.0, points));
            helpUsed = false;
        }

        /// <summary>The difficulty of a round once the armed help is applied (never below 0).</summary>
        public static double Apply(double difficulty)
        {
            return HelpActive ? Math.Max(0.0, difficulty - HelpPoints) : difficulty;
        }

        /// <summary>A real round starts: the armed help is now being used.</summary>
        public static void OnRoundStarted()
        {
            if (HelpActive) helpUsed = true;
        }

        /// <summary>A real round ended: a help that was used is spent.</summary>
        public static void OnRoundEnded()
        {
            if (!helpUsed) return;
            HelpPoints = 0.0;
            helpUsed = false;
        }

        /// <summary>Tests: no help armed.</summary>
        public static void Clear()
        {
            HelpPoints = 0.0;
            helpUsed = false;
        }
    }

    public static class AdDirector
    {
        public const string RoundEndPlacement = "round_end";
        public const string CreditPlacement = "reward_credit";
        public const string HelpPlacement = "reward_help";
        /// <summary>Rule v2.9: the rewarded ad of the CONTINUER button.</summary>
        public const string ContinuePlacement = "reward_continue";

        private static bool interstitialDue;

        /// <summary>An ad started by the director is on screen: the results buttons wait.</summary>
        public static bool Busy { get; private set; }

        /// <summary>An interstitial is due when the player leaves the results (tests, logs).</summary>
        public static bool InterstitialDue => interstitialDue;

        /// <summary>GameDirector, when a real round ends (after the stats were recorded, before the results show). Never throws.</summary>
        public static void OnRoundEnded(GameSession session, HumanOutcome outcome)
        {
            try
            {
                AdRewards.OnRoundEnded();
                interstitialDue = false;
                if (session == null || session.IsAttract || outcome == null) return;
                var end = new AdRoundEnd
                {
                    Won = outcome.Rank == 1,
                    SecondsInRound = (float)session.Sim.Time,
                    RoundsPlayed = SaveData.RoundsPlayed,
                };
                AdDecision decision = AdService.EvaluateRoundEnd(end);
                interstitialDue = decision == AdDecision.Show;
                if (AdService.Active) Debug.Log("[Ads] round end: " + decision);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ads] round end failed: " + e.Message);
                interstitialDue = false;
            }
        }

        /// <summary>
        /// The player leaves the results: shows the interstitial when one is due and ready, then runs 'then' (what the
        /// button does). 'then' always runs, exactly once, ad or not. Ignored while an ad is already on screen.
        /// </summary>
        public static async void aLeaveResults(Action then)
        {
            if (Busy) return;
            bool show = interstitialDue && AdService.Active && AdService.IsReady(AdFormat.Interstitial);
            interstitialDue = false;
            if (show)
            {
                Busy = true;
                try
                {
                    await AdService.aShowAd(AdFormat.Interstitial, RoundEndPlacement);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Ads] interstitial failed: " + e.Message);
                }
                finally
                {
                    Busy = false;
                }
            }
            try
            {
                then?.Invoke();
            }
            catch (Exception e)
            {
                Debug.LogError("[Ads] the action after the results failed: " + e);
            }
        }

        /// <summary>The rewarded offer of this results screen, None when there is none (or no provider is active).</summary>
        public static AdOffer OfferFor(GameDirector director, GameSession session, HumanOutcome outcome)
        {
            try
            {
                AdConfig config = AdService.Config;
                if (!AdService.Active || !config.enabled || director == null || session == null || outcome == null || session.IsAttract) return AdOffer.None;
                EuropeCatalog.Country country = director.SelectedCountry;
                if (outcome.Rank == 1)
                {
                    if (!config.rewardedCredit || config.rewardCredits <= 0 || country == null || !SkillProgress.TreeOn) return AdOffer.None;
                    bool tuned = SaveData.TuningModified || LaunchArgs.HasTuningOverride;
                    if (!EuropeProgress.IsCountedWin(session.CountsForStats, tuned, outcome)) return AdOffer.None;
                    return SkillProgress.CanGrantBonus(country.code) ? AdOffer.Credit : AdOffer.None;
                }
                if (!config.rewardedHelp || config.helpDifficultyPoints <= 0f || AdRewards.HelpActive) return AdOffer.None;
                double difficulty = PowerSettings.BotDifficulty() * 100.0;
                return difficulty >= config.helpMinDifficultyPercent ? AdOffer.Help : AdOffer.None;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ads] offer check failed: " + e.Message);
                return AdOffer.None;
            }
        }

        /// <summary>
        /// Shows the rewarded ad of that offer and gives its reward when it was earned. True when the reward was given;
        /// false when no ad was ready, the ad was closed early, or the reward no longer applies. An ad the player just
        /// watched replaces the interstitial of this results screen.
        /// </summary>
        public static async Task<bool> aClaim(AdOffer offer, GameDirector director)
        {
            if (Busy || offer == AdOffer.None || offer == AdOffer.Continue) return false;   // Continue: aClaimContinue
            Busy = true;
            try
            {
                bool earned = await AdService.aShowRewardedAd(offer == AdOffer.Credit ? CreditPlacement : HelpPlacement);
                if (!earned) return false;
                interstitialDue = false;
                AdConfig config = AdService.Config;
                if (offer == AdOffer.Credit)
                {
                    EuropeCatalog.Country country = director != null ? director.SelectedCountry : null;
                    return country != null && SkillProgress.GrantBonus(country.code, config.rewardCredits);
                }
                AdRewards.GrantHelp(config.helpDifficultyPoints / 100.0);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ads] reward failed: " + e.Message);
                return false;
            }
            finally
            {
                Busy = false;
            }
        }

        /// <summary>
        /// Rule v2.9: the CONTINUER offer can be shown for this session now: a provider is active, the master switch and
        /// rewardedContinue are on, a rewarded ad is ready (and none is on screen), and the session is a real round (never
        /// the attract match nor a bonus level; probes and capture tools have no provider). Never throws.
        /// </summary>
        public static bool ContinueAvailable(GameSession session)
        {
            try
            {
                AdConfig config = AdService.Config;
                if (session == null || session.IsAttract || session.IsBonusLevel || session.IsClosed) return false;
                if (!AdService.Active || !config.enabled || !config.rewardedContinue || Busy) return false;
                return AdService.IsReady(AdFormat.Rewarded);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ads] continue check failed: " + e.Message);
                return false;
            }
        }

        /// <summary>
        /// Rule v2.9: shows the rewarded ad of the CONTINUER button. True when it was watched to the end (the caller then
        /// revives: GameDirector.Continue); false when no ad was ready, it was closed early or it failed. Like the other
        /// rewarded ads it starts the cooldown of the interstitial (AdService records it), and an earned continue drops any
        /// interstitial that was due: none plays on top of it.
        /// </summary>
        public static async Task<bool> aClaimContinue()
        {
            if (Busy) return false;
            Busy = true;
            try
            {
                bool earned = await AdService.aShowRewardedAd(ContinuePlacement);
                if (earned) interstitialDue = false;
                return earned;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ads] continue failed: " + e.Message);
                return false;
            }
            finally
            {
                Busy = false;
            }
        }

        /// <summary>Tests: nothing due, nothing on screen.</summary>
        public static void Clear()
        {
            interstitialDue = false;
            Busy = false;
        }
    }
}
