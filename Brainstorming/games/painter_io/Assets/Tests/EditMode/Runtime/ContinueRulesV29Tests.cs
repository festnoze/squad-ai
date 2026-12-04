// Rule v2.9 (docs/CONTRACT.md section 38): continue after a rewarded ad, the Runtime side without a running game: the ads
// config switch, when the offer is available, the session's revive and its event forwarding, the texts and the layout of
// the three defeat buttons. No test writes PlayerPrefs.
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;

namespace PainterIO.Tests
{
    public class ContinueRulesV29Tests
    {
        private sealed class ReadyAds : IAdProvider
        {
            public bool Ready = true;
            public string Name => "ready";
            public bool Initialized => true;
            public bool SupportsPrivacyOptions => false;
            public Task<bool> aInitialize(AdConfig config) => Task.FromResult(true);
            public bool IsReady(AdFormat format) => Ready;
            public Task<AdShowResult> aShow(AdFormat format, string placement) => Task.FromResult(AdShowResult.Of(AdOutcome.Completed));
            public Task<bool> aShowPrivacyOptions() => Task.FromResult(false);
        }

        /// <summary>A real round (square arena) whose human is caught by a forced spark at its first step.</summary>
        private static GameSession DeadHuman(out List<SimEvent> events)
        {
            GameSession s = GameSession.CreateRound(4242UL, false);
            var log = new List<SimEvent>();
            s.EventRaised += log.Add;
            s.Begin();
            s.Sim.DebugSetTrail(0, new[] { new Vec2d(-1.0, 0.0625), new Vec2d(1.0, 0.0625) });
            s.Sim.DebugForceCut(0, 5.0, 1);
            Assert.That(s.Runner.Advance(1f / 60f + 1e-4f), Is.EqualTo(1));
            Assert.IsFalse(s.HumanAlive, "caught at its first step");
            events = log;
            return s;
        }

        [Test]
        public void V29_TheAdsConfigHasTheContinueSwitch()
        {
            AdConfig defaults = AdConfig.Defaults();
            Assert.IsTrue(defaults.rewardedContinue);
            Assert.AreEqual(10f, defaults.continueSeconds);
            AdConfig parsed = AdConfig.Parse("{\"rewardedContinue\": false, \"continueSeconds\": 99}", AdConfig.Defaults(), out string problem);
            Assert.IsNull(problem);
            Assert.IsFalse(parsed.rewardedContinue);
            Assert.AreEqual(30f, parsed.continueSeconds, "clamped to 3..30");
            Assert.AreEqual(3f, AdConfig.Parse("{\"continueSeconds\": 0}", AdConfig.Defaults(), out _).continueSeconds);
            TextAsset shipped = Resources.Load<TextAsset>(AdService.ConfigResource);
            Assert.IsNotNull(shipped);
            AdConfig file = AdConfig.Parse(shipped.text, AdConfig.Defaults(), out problem);
            Assert.IsNull(problem);
            Assert.IsTrue(file.rewardedContinue, "on in the shipped ads.json");
            Assert.AreEqual(10f, file.continueSeconds);
            Assert.AreEqual("reward_continue", AdDirector.ContinuePlacement);
        }

        [Test]
        public void V29_TheOfferIsAvailableOnlyForARealRoundWithAReadyRewardedAd()
        {
            var ads = new ReadyAds();
            GameSession round = GameSession.CreateRound(11UL, false);
            GameSession attract = GameSession.CreateAttract(11UL);
            try
            {
                AdService.UseForTests(null, null);
                Assert.IsFalse(AdDirector.ContinueAvailable(round), "no provider");
                AdService.UseForTests(ads, new AdConfig());
                Assert.IsTrue(AdDirector.ContinueAvailable(round));
                Assert.IsFalse(AdDirector.ContinueAvailable(attract), "never in the attract match");
                Assert.IsFalse(AdDirector.ContinueAvailable(null));
                ads.Ready = false;
                Assert.IsFalse(AdDirector.ContinueAvailable(round), "no rewarded ad loaded: no button");
                ads.Ready = true;
                AdService.UseForTests(ads, new AdConfig { rewardedContinue = false });
                Assert.IsFalse(AdDirector.ContinueAvailable(round), "the switch of ads.json");
                AdService.UseForTests(ads, new AdConfig { enabled = false });
                Assert.IsFalse(AdDirector.ContinueAvailable(round), "the master switch");
                round.IsBonusLevel = true;
                AdService.UseForTests(ads, new AdConfig());
                Assert.IsFalse(AdDirector.ContinueAvailable(round), "never in a bonus level");
            }
            finally
            {
                AdService.UseForTests(null, null);
                round.Close();
                attract.Close();
            }
        }

        [Test]
        public void V29_ARealRoundRevivesItsHumanAndForwardsTheEventsWhenAsked()
        {
            GameSession s = DeadHuman(out List<SimEvent> events);
            try
            {
                Assert.IsTrue(s.Sim.IsRevivable(0), "CreateRound flags the human");
                for (int i = 1; i < s.Sim.Players.Count; i++) Assert.IsFalse(s.Sim.IsRevivable(i), "never a bot");
                Assert.IsTrue(s.CanReviveHuman);
                int[] record = s.Sim.ReviveRecordOf(0);
                Assert.IsNotNull(record);
                Assert.That(record.Length, Is.GreaterThan(100), "its start disc");
                double t = s.Sim.Time;
                int heard = events.Count;
                Assert.IsTrue(s.ReviveHuman(GameDirector.ContinueShieldSeconds));
                Assert.AreEqual(heard, events.Count, "not forwarded before ForwardPendingEvents");
                s.ForwardPendingEvents();
                Assert.AreEqual(SimEventType.Revived, events[heard].Type);
                Assert.AreEqual(SimEventType.ShieldStarted, events[heard + 1].Type);
                int after = events.Count;
                s.ForwardPendingEvents();
                Assert.AreEqual(after, events.Count, "forwarded once");
                Assert.IsTrue(s.HumanAlive);
                Assert.That(s.Sim.Players[0].ShieldEnd, Is.EqualTo(t + 3.0).Within(1e-9));
                Assert.AreEqual(record.Length, s.Sim.Grid.CountOf(1));
                Assert.IsFalse(s.CanReviveHuman);
                Assert.IsFalse(s.ReviveHuman(3.0));
            }
            finally
            {
                s.Close();
            }
            Assert.IsFalse(GameSession.CreateAttract(3UL).CanReviveHuman, "no human in the attract match");
        }

        [Test]
        public void V29_TheTextsExistInBothLanguages()
        {
            foreach (int lang in new[] { Strings.French, Strings.English })
            {
                foreach (string key in new[] { "results.continue", "results.continue_hint" })
                    Assert.IsTrue(Strings.Has(key, lang), key + ", language " + lang);
            }
            Assert.AreEqual("CONTINUER", Strings.Get("results.continue", Strings.French));
            Assert.AreEqual("CONTINUE", Strings.Get("results.continue", Strings.English));
            Assert.IsFalse(Strings.Get("results.continue_hint", Strings.French).Contains(((char)0x2014).ToString()), "no long dash");
            Assert.AreEqual("UI/ad-continue", ResultsScreen.ContinueIconPath);
            Assert.IsNotNull(Resources.Load<Texture2D>(ResultsScreen.ContinueIconPath), "the icon is in Resources");
        }

        [Test]
        public void V29_TheThreeDefeatButtonsFitUnderTheStatsAndApart()
        {
            // A defeat's tallest stack: a two-line cause, a WHY line ("all eliminated"), two stats lines and the tuning tag.
            ResultsScreen.LineStack stack = ResultsScreen.StackLines(132f, 60f, 104f);
            float canvasHeight = 1920f;
            float continueTop = ResultsScreen.ContinueY + ResultsScreen.ContinueSize.y * 0.5f + 6f;
            Assert.That(canvasHeight + stack.Bottom, Is.GreaterThan(continueTop), "CONTINUER stays under the stats");
            float continueBottom = ResultsScreen.ContinueY - ResultsScreen.ContinueSize.y * 0.5f - 6f;
            float replayTop = ResultsScreen.ReplayYWithContinue + ResultsScreen.ReplaySize.y * 0.5f + 6f;
            Assert.That(continueBottom, Is.GreaterThan(replayTop), "CONTINUER above REJOUER");
            float replayBottom = ResultsScreen.ReplayYWithContinue - ResultsScreen.ReplaySize.y * 0.5f - 14f;   // with its shadow
            float secondaryTop = ResultsScreen.SecondaryYWithContinue + 124f * 0.5f;
            Assert.That(replayBottom, Is.GreaterThan(secondaryTop), "REJOUER above RETOUR");
            Assert.That(ResultsScreen.SecondaryYWithContinue - 124f * 0.5f, Is.GreaterThan(0f), "RETOUR inside the safe area");
            Assert.That(ResultsScreen.ContinueSize.x, Is.LessThanOrEqualTo(1080f - 2f * 60f), "readable margins on a 1080 wide screen");
        }
    }
}
