// Ads (docs/ADS.md): the flow around the results of a round, with a stand-in provider that "shows" its ads at once: the
// rewarded help after a defeat, the bonus credit after a victory, the interstitial when the results are left, and the
// rule that a rewarded ad just watched replaces the interstitial. Runs on test storage keys only.
using System.Collections;
using System.Threading.Tasks;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class AdFlowTests
{
    private const string CampaignKey = "pio.europe.progress.ads-test";
    private const string SkillsKey = "pio.skills.owned.ads-test";

    /// <summary>An ad that is always ready and ends the moment it is shown.</summary>
    private sealed class InstantAds : IAdProvider
    {
        public int Interstitials, Rewardeds;
        public string Name => "instant";
        public bool Initialized => true;
        public bool SupportsPrivacyOptions => true;
        public Task<bool> aInitialize(AdConfig config) => Task.FromResult(true);
        public bool IsReady(AdFormat format) => true;

        public Task<AdShowResult> aShow(AdFormat format, string placement)
        {
            if (format == AdFormat.Rewarded) Rewardeds++;
            else Interstitials++;
            return Task.FromResult(new AdShowResult { Outcome = AdOutcome.Completed, Rewarded = format == AdFormat.Rewarded });
        }

        public Task<bool> aShowPrivacyOptions() => Task.FromResult(true);
    }

    [UnityTest]
    public IEnumerator Ads_RewardsAndTheInterstitialAroundTheResults()
    {
        if (GameDirector.Instance != null)
        {
            Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        EuropeProgress.StorageKey = CampaignKey;
        EuropeProgress.ResetProgress();
        PlayerPrefs.DeleteKey(SkillsKey);
        PlayerPrefs.DeleteKey(SkillsKey + ".bonus");
        SkillProgress.StorageKey = SkillsKey;
        SaveData.MemoryOnly = true;
        SaveData.ResetTestSettings();
        var ads = new InstantAds();
        var config = new AdConfig
        {
            firstEligibleRound = 1, everyNRoundEnds = 1, minSecondsBetweenAds = 0f, minSecondsAfterLaunch = 0f, minSecondsInRound = 0f,
        };
        AdService.UseForTests(ads, config);
        AdRewards.Clear();
        AdDirector.Clear();
        var root = new GameObject("Ad flow test");
        try
        {
            var director = root.AddComponent<GameDirector>();
            UiRoot ui = UiRoot.Instance;
            yield return null;
            Assert.That(AdService.Active, Is.True);

            // Twelve conquered countries: the automatic difficulty is well above the help's threshold.
            foreach (string code in new[] { "FR", "BE", "LU", "DE", "CH", "NL", "ES", "IT", "AT", "PT", "DK", "PL" }) EuropeProgress.RecordWin(code);
            double difficulty = PowerSettings.BotDifficulty();
            Assert.That(difficulty, Is.GreaterThan(0.2));

            ui.OpenEurope();
            yield return null;
            EuropeScreen screen = EuropeScreen.Active;
            Assert.That(screen.SelectCode("FR"), Is.True);
            Assert.That(screen.PlaySelected(), Is.True);

            // 1. A defeat offers the help; the rewarded ad arms it and replaces the interstitial of this results screen.
            director.ShowResults();
            ui.Results.ShowOutcome(new HumanOutcome { Rank = 2, Reason = RoundEndReason.TimeUp });
            yield return new WaitForSecondsRealtime(ResultsScreen.InputGuardSeconds + 0.15f);
            Assert.That(AdService.LastDecision, Is.EqualTo(AdDecision.Show), "the round end was eligible");
            Assert.That(ui.Results.Offer, Is.EqualTo(AdOffer.Help));
            Button[] buttons = ui.Results.Canvas.GetComponentsInChildren<Button>(true);
            Button offer = System.Array.Find(buttons, b => b.name == "AdOffer");
            Button main = System.Array.Find(buttons, b => b.name == "Face" && b.transform.parent.name == "NextCountry");
            Button secondary = System.Array.Find(buttons, b => b.name == "Replay");
            offer.onClick.Invoke();
            yield return null;
            Assert.That(ads.Rewardeds, Is.EqualTo(1));
            Assert.That(AdRewards.HelpActive, Is.True);
            Assert.That(GameSession.RoundDifficulty(null), Is.EqualTo(System.Math.Max(0.0, difficulty - 0.25)).Within(1e-9));
            main.onClick.Invoke();   // "REJOUER" after a defeat
            yield return null;
            Assert.That(ads.Interstitials, Is.EqualTo(0), "no interstitial right after a rewarded ad");
            Assert.That(director.State, Is.EqualTo(GameState.Playing));

            // 2. That round was the helped one: the help is spent when it ends. A victory offers the bonus credit, once.
            int credits = SkillProgress.Credits;
            director.ShowResults();
            Assert.That(AdRewards.HelpActive, Is.False);
            ui.Results.ShowOutcome(new HumanOutcome { Rank = 1, Reason = RoundEndReason.Conquest });
            yield return new WaitForSecondsRealtime(ResultsScreen.InputGuardSeconds + 0.15f);
            Assert.That(ui.Results.Offer, Is.EqualTo(AdOffer.Credit));
            offer.onClick.Invoke();
            yield return null;
            Assert.That(ads.Rewardeds, Is.EqualTo(2));
            Assert.That(SkillProgress.BonusCredits, Is.EqualTo(1));
            Assert.That(SkillProgress.Credits, Is.EqualTo(credits + 1));
            Assert.That(SkillProgress.BotCredits, Is.EqualTo(SkillProgress.CreditsEarned), "the bonus is the human's alone");
            Assert.That(SkillProgress.CanGrantBonus("FR"), Is.False, "one bonus per conquered country");
            secondary.onClick.Invoke();   // "REJOUER" after a victory
            yield return null;
            Assert.That(ads.Interstitials, Is.EqualTo(0));
            Assert.That(director.State, Is.EqualTo(GameState.Playing));

            // 3. No rewarded ad this time: leaving the results shows the interstitial, then does what the button does.
            director.ShowResults();
            ui.Results.ShowOutcome(new HumanOutcome { Rank = 1, Reason = RoundEndReason.Conquest });
            yield return new WaitForSecondsRealtime(ResultsScreen.InputGuardSeconds + 0.15f);
            Assert.That(ui.Results.Offer, Is.EqualTo(AdOffer.None), "the country already gave its bonus");
            Assert.That(AdDirector.InterstitialDue, Is.True);
            secondary.onClick.Invoke();
            yield return null;
            Assert.That(ads.Interstitials, Is.EqualTo(1));
            Assert.That(director.State, Is.EqualTo(GameState.Playing), "the button's action ran after the ad");
        }
        finally
        {
            Object.Destroy(root);
            AdService.UseForTests(null, null);
            AdRewards.Clear();
            AdDirector.Clear();
            EuropeProgress.ResetProgress();
            PlayerPrefs.DeleteKey(CampaignKey);
            PlayerPrefs.DeleteKey(SkillsKey);
            PlayerPrefs.DeleteKey(SkillsKey + ".bonus");
            EuropeProgress.StorageKey = null;
            SkillProgress.StorageKey = null;
            SaveData.MemoryOnly = false;
        }
        yield return null;
    }
}
