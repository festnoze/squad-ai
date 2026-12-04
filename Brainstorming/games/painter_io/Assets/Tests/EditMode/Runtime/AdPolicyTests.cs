// Ads (docs/ADS.md): the frequency rules of the end-of-round interstitial, the config overlay, the provider choice and the
// one-round help of a rewarded ad. Pure logic: no provider, no screen.
using NUnit.Framework;
using PainterIO.Runtime;

public sealed class AdPolicyTests
{
    private static AdConfig Config()
    {
        return new AdConfig
        {
            enabled = true, placement = "both", firstEligibleRound = 4, everyNRoundEnds = 2, minSecondsBetweenAds = 150f,
            minSecondsAfterLaunch = 90f, minSecondsInRound = 20f, maxAdsPerSession = 0,
        }.Clamped();
    }

    private static AdRoundEnd End(int roundsPlayed, float seconds = 60f, bool won = false)
    {
        return new AdRoundEnd { Won = won, SecondsInRound = seconds, RoundsPlayed = roundsPlayed };
    }

    [Test]
    public void Ads_NoInterstitialDuringTheFirstRoundsNorAfterAQuickEnd()
    {
        AdConfig config = Config();
        var state = new AdPolicyState { SessionStart = 0f };
        Assert.That(AdPolicy.Decide(config, state, End(1), 1000f), Is.EqualTo(AdDecision.TooEarlyRound));
        Assert.That(AdPolicy.Decide(config, state, End(3), 1000f), Is.EqualTo(AdDecision.TooEarlyRound));
        Assert.That(AdPolicy.Decide(config, state, End(4, 5f), 1000f), Is.EqualTo(AdDecision.QuickEnd));
        Assert.That(state.EndsSinceAd, Is.EqualTo(0), "none of these ends counts");
    }

    [Test]
    public void Ads_OneInterstitialEveryTwoEligibleEndsThenTheCooldown()
    {
        AdConfig config = Config();
        var state = new AdPolicyState { SessionStart = 0f };
        Assert.That(AdPolicy.Decide(config, state, End(4), 200f), Is.EqualTo(AdDecision.NotEveryRound));
        Assert.That(AdPolicy.Decide(config, state, End(5), 260f), Is.EqualTo(AdDecision.Show));
        state.RecordInterstitial(260f);
        Assert.That(state.EndsSinceAd, Is.EqualTo(0));
        Assert.That(AdPolicy.Decide(config, state, End(6), 300f), Is.EqualTo(AdDecision.Cooldown));
        // The end held back by the cooldown still counted: the first eligible end after it shows the ad.
        Assert.That(AdPolicy.Decide(config, state, End(7), 420f), Is.EqualTo(AdDecision.Show));
    }

    [Test]
    public void Ads_NothingRightAfterLaunchAndTheSessionCapHolds()
    {
        AdConfig config = Config();
        var state = new AdPolicyState { SessionStart = 1000f, EndsSinceAd = 5 };
        Assert.That(AdPolicy.Decide(config, state, End(9), 1030f), Is.EqualTo(AdDecision.TooSoonAfterLaunch));
        config.maxAdsPerSession = 1;
        state.AdsThisSession = 1;
        Assert.That(AdPolicy.Decide(config, state, End(9), 5000f), Is.EqualTo(AdDecision.SessionCap));
    }

    [Test]
    public void Ads_MasterSwitchPlacementAndARewardedAdStartsTheCooldown()
    {
        AdConfig config = Config();
        var state = new AdPolicyState { SessionStart = 0f, EndsSinceAd = 5 };
        config.enabled = false;
        Assert.That(AdPolicy.Decide(config, state, End(9), 500f), Is.EqualTo(AdDecision.Disabled));
        config.enabled = true;
        config.placement = "win";
        Assert.That(AdPolicy.Decide(config, state, End(9, 60f, false), 500f), Is.EqualTo(AdDecision.PlacementOff));
        Assert.That(AdPolicy.Decide(config, state, End(9, 60f, true), 500f), Is.EqualTo(AdDecision.Show));
        // The player just watched a rewarded ad: no interstitial on top of it.
        state.RecordRewarded(500f);
        Assert.That(AdPolicy.Decide(config, state, End(10, 60f, true), 520f), Is.EqualTo(AdDecision.Cooldown));
        Assert.That(state.AdsThisSession, Is.EqualTo(0), "a rewarded ad is not counted as an interstitial");
    }

    [Test]
    public void Ads_ConfigOverlayKeepsDefaultsAndClampsBrokenValues()
    {
        AdConfig parsed = AdConfig.Parse("{ \"_comment\": \"x\", \"everyNRoundEnds\": 3, \"provider\": \" AdMob \", \"placement\": \"nonsense\", "
                                         + "\"minSecondsInRound\": -4, \"admob\": { \"interstitialAdUnitId\": \"abc\" } }",
                                         AdConfig.Defaults(), out string problem);
        Assert.That(problem, Is.Null);
        Assert.That(parsed.everyNRoundEnds, Is.EqualTo(3));
        Assert.That(parsed.provider, Is.EqualTo(AdConfig.ProviderAdMob));
        Assert.That(parsed.placement, Is.EqualTo("both"));
        Assert.That(parsed.minSecondsInRound, Is.EqualTo(0f));
        Assert.That(parsed.firstEligibleRound, Is.EqualTo(AdConfig.Defaults().firstEligibleRound), "a key left out keeps its default");
        Assert.That(parsed.admob.interstitialAdUnitId, Is.EqualTo("abc"));

        AdConfig broken = AdConfig.Parse("{ not json", parsed, out problem);
        Assert.That(problem, Is.Not.Null);
        Assert.That(broken.everyNRoundEnds, Is.EqualTo(3), "a broken text keeps the config it was laid over");
    }

    [Test]
    public void Ads_ProviderChoice()
    {
        AdConfig config = AdConfig.Defaults().Clamped();
        Assert.That(config.mode, Is.EqualTo(AdConfig.ModeSimulated), "the code default is the stand-in");
        Assert.That(config.ResolveProvider(false, true), Is.EqualTo(AdConfig.ProviderSimulated), "the stand-in also runs on the desktop");
        Assert.That(config.ResolveProvider(true, true), Is.EqualTo(AdConfig.ProviderSimulated));
        Assert.That(config.ResolveProvider(true, false), Is.EqualTo(AdConfig.ProviderNone), "never in batch mode nor under a probe");
        config.simulatedOnDesktop = false;
        Assert.That(config.ResolveProvider(false, true), Is.EqualTo(AdConfig.ProviderNone));

        // Test and real: the network on Android only, the stand-in on the desktop when it is allowed there.
        foreach (string mode in new[] { AdConfig.ModeTest, AdConfig.ModeReal })
        {
            config.mode = mode;
            config.simulatedOnDesktop = false;
            Assert.That(config.ResolveProvider(false, true), Is.EqualTo(AdConfig.ProviderNone), mode + ": a real network runs on Android only");
            Assert.That(config.ResolveProvider(true, true), Is.EqualTo(AdConfig.ProviderAdMob), mode);
            config.simulatedOnDesktop = true;
            Assert.That(config.ResolveProvider(false, true), Is.EqualTo(AdConfig.ProviderSimulated), mode + ": the desktop keeps the stand-in");
            Assert.That(config.ResolveProvider(true, true), Is.EqualTo(AdConfig.ProviderAdMob), mode);
        }

        // The old spelling ("provider": "simulated", "-ads simulated") still means the stand-in; "none" still means no ad.
        config.provider = AdConfig.ProviderSimulated;
        Assert.That(config.ResolveProvider(true, true), Is.EqualTo(AdConfig.ProviderSimulated));
        config.provider = AdConfig.ProviderNone;
        Assert.That(config.ResolveProvider(true, true), Is.EqualTo(AdConfig.ProviderNone));
        config.provider = AdConfig.ProviderAdMob;
        config.enabled = false;
        Assert.That(config.ResolveProvider(true, true), Is.EqualTo(AdConfig.ProviderNone));
    }

    [Test]
    public void Ads_ModeChoosesTheAdUnitIds()
    {
        AdConfig config = AdConfig.Parse("{ \"mode\": \" Test \", \"admob\": { \"interstitialAdUnitId\": \"real-unit\" } }",
                                         AdConfig.Defaults(), out string problem);
        Assert.That(problem, Is.Null);
        Assert.That(config.mode, Is.EqualTo(AdConfig.ModeTest));
        Assert.That(config.AdMobIds().interstitialAdUnitId, Is.EqualTo(AdConfig.GoogleTestIds().interstitialAdUnitId),
                    "the test mode never reads the real ids");
        Assert.That(config.AdMobIds().rewardedAdUnitId, Is.Not.Empty);
        config.mode = AdConfig.ModeReal;
        Assert.That(config.AdMobIds().interstitialAdUnitId, Is.EqualTo("real-unit"));
        Assert.That(config.AdMobIds().rewardedAdUnitId, Is.Empty, "a real id left out stays empty: that format loads nothing");
        config.mode = "nonsense";
        Assert.That(config.Clamped().mode, Is.EqualTo(AdConfig.ModeSimulated), "an unknown mode is the stand-in, never a real ad");
    }

    [Test]
    public void Ads_TheShippedConfigIsValidAndConservative()
    {
        AdConfig config = AdService.LoadConfig();
        Assert.That(config.firstEligibleRound, Is.GreaterThanOrEqualTo(3), "no interstitial during the player's first rounds");
        Assert.That(config.everyNRoundEnds, Is.GreaterThanOrEqualTo(2));
        Assert.That(config.minSecondsBetweenAds, Is.GreaterThanOrEqualTo(120f));
        Assert.That(config.rewardCredits, Is.EqualTo(1));
        Assert.That(AdProviderRegistry.Has(config.provider) || config.provider == AdConfig.ProviderAdMob, Is.True);
    }

    [Test]
    public void Ads_TheHelpOfARewardedAdLastsOneRound()
    {
        AdRewards.Clear();
        try
        {
            Assert.That(AdRewards.Apply(0.6), Is.EqualTo(0.6));
            AdRewards.GrantHelp(0.25);
            Assert.That(AdRewards.Apply(0.6), Is.EqualTo(0.35).Within(1e-9));
            Assert.That(AdRewards.Apply(0.1), Is.EqualTo(0.0), "never below zero");
            AdRewards.OnRoundEnded();
            Assert.That(AdRewards.HelpActive, Is.True, "the round that just ended was not played with the help");
            AdRewards.OnRoundStarted();
            Assert.That(AdRewards.Apply(0.6), Is.EqualTo(0.35).Within(1e-9), "the help holds during its round");
            AdRewards.OnRoundEnded();
            Assert.That(AdRewards.HelpActive, Is.False);
        }
        finally
        {
            AdRewards.Clear();
        }
    }
}
