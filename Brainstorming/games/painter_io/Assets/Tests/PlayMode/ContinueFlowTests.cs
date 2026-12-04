// Rule v2.9 (docs/CONTRACT.md section 38, docs/ADS.md): CONTINUER on the defeat screen, played through the real flow with
// a stand-in provider whose rewarded ad ends at once (watched to the end, or closed early): the round freezes at the
// human's death, the button and its countdown show only for that defeat, the help offer waits, a watched ad resumes the
// SAME session with the human alive and shielded, an abandoned ad or the end of the countdown records the defeat once, the
// offer comes back at every death (the bonus level case is in ContinueRulesV29Tests). ContinueShot renders
// TestResults/results_continue.png. Runs on
// test storage keys only.
using System.Collections;
using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class ContinueFlowTests
{
    private const string CampaignKey = "pio.europe.progress.continue-test";
    private const string SkillsKey = "pio.skills.owned.continue-test";

    /// <summary>Always ready; a rewarded ad ends at once, watched to the end unless Abandon is set.</summary>
    private sealed class StandInAds : IAdProvider
    {
        public bool Abandon;
        public int Rewardeds, Interstitials;
        public string Name => "stand-in";
        public bool Initialized => true;
        public bool SupportsPrivacyOptions => false;
        public Task<bool> aInitialize(AdConfig config) => Task.FromResult(true);
        public bool IsReady(AdFormat format) => true;

        public Task<AdShowResult> aShow(AdFormat format, string placement)
        {
            if (format == AdFormat.Interstitial)
            {
                Interstitials++;
                return Task.FromResult(AdShowResult.Of(AdOutcome.Completed));
            }
            Rewardeds++;
            return Task.FromResult(Abandon ? AdShowResult.Of(AdOutcome.Skipped) : new AdShowResult { Outcome = AdOutcome.Completed, Rewarded = true });
        }

        public Task<bool> aShowPrivacyOptions() => Task.FromResult(false);
    }

    private static void Prepare(StandInAds ads)
    {
        EuropeProgress.StorageKey = CampaignKey;
        EuropeProgress.ResetProgress();
        PlayerPrefs.DeleteKey(SkillsKey);
        PlayerPrefs.DeleteKey(SkillsKey + ".bonus");
        SkillProgress.StorageKey = SkillsKey;
        SaveData.MemoryOnly = true;
        SaveData.ResetTestSettings();
        // The interstitial rules out of the way, a 3 s countdown (the shortest) so the test does not wait 10 s.
        var config = new AdConfig
        {
            firstEligibleRound = 1, everyNRoundEnds = 1, minSecondsBetweenAds = 0f, minSecondsAfterLaunch = 0f, minSecondsInRound = 0f,
            continueSeconds = 3f,
        };
        AdService.UseForTests(ads, config);
        AdRewards.Clear();
        AdDirector.Clear();
    }

    private static void Restore()
    {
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

    /// <summary>
    /// A real round on the classic square arena (GameDirector.StartRound without a country), started at once; then the
    /// human is caught by a forced spark at its next step (a trail at the arena center, a spark beyond its head).
    /// </summary>
    private static IEnumerator KillHuman(GameDirector director)
    {
        GameSession s = director.Session;
        s.Begin();
        yield return null;
        Assert.IsTrue(s.HumanAlive);
        s.Sim.DebugSetTrail(0, new[] { new Vec2d(-1.0, 0.0625), new Vec2d(1.0, 0.0625) });
        s.Sim.DebugForceCut(0, 5.0, 1);
        for (int k = 0; k < 30 && s.HumanAlive; k++) yield return null;
        Assert.IsFalse(s.HumanAlive, "the human was caught");
    }

    private static Button ContinueButton(UiRoot ui)
    {
        Button[] buttons = ui.Results.Canvas.GetComponentsInChildren<Button>(true);
        return System.Array.Find(buttons, b => b.name == "Face" && b.transform.parent.name == "Continue");
    }

    private static IEnumerator WaitForResults(GameDirector director)
    {
        float until = Time.realtimeSinceStartup + GameDirector.DeathBeatSeconds + 2f;
        while (director.State != GameState.Results && Time.realtimeSinceStartup < until) yield return null;
        Assert.AreEqual(GameState.Results, director.State);
        yield return new WaitForSecondsRealtime(ResultsScreen.InputGuardSeconds + 0.1f);
    }

    [UnityTest]
    public IEnumerator Continue_TheDefeatScreenOffersItAndAWatchedAdResumesTheSameRound()
    {
        if (GameDirector.Instance != null)
        {
            Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        var ads = new StandInAds();
        Prepare(ads);
        var root = new GameObject("Continue flow test");
        try
        {
            var director = root.AddComponent<GameDirector>();
            UiRoot ui = UiRoot.Instance;
            yield return null;
            // Twelve conquered countries: the help offer of a defeat exists (it must wait while CONTINUER is offered).
            foreach (string code in new[] { "FR", "BE", "LU", "DE", "CH", "NL", "ES", "IT", "AT", "PT", "DK", "PL" }) EuropeProgress.RecordWin(code);
            director.StartRound();
            yield return null;
            GameSession session = director.Session;
            Assert.IsTrue(session.Sim.IsRevivable(0), "a real round flags its human");
            int rounds = SaveData.RoundsPlayed;

            // 1. The death: the round freezes, the defeat screen shows CONTINUER with its countdown, the help offer waits,
            //    nothing of the defeat is recorded.
            yield return KillHuman(director);
            Assert.IsTrue(director.ContinueOffered);
            Assert.IsTrue(session.Runner.Paused, "frozen at the death instant");
            long frozenTick = session.Sim.Tick;
            yield return WaitForResults(director);
            Assert.AreEqual(frozenTick, session.Sim.Tick, "nothing moved behind the defeat screen");
            Assert.IsTrue(ui.Results.ContinueShown);
            Assert.AreEqual(AdOffer.None, ui.Results.Offer, "the help offer waits");
            Assert.AreEqual(rounds, SaveData.RoundsPlayed, "the defeat is not recorded yet");
            Assert.AreEqual(AdDecision.Disabled, AdService.LastDecision, "no ad round end yet");
            Assert.That(ui.Results.ContinueSecondsLeft, Is.LessThan(3f).And.GreaterThan(2f));
            Assert.AreEqual("3", ui.Results.ContinueCountdownText);

            // 2. Watched to the end: the same session plays on, the human alive in its domain, shielded for 3 s of sim
            //    time behind the ready gate; still nothing recorded, no interstitial due.
            double t = session.Sim.Time;
            ContinueButton(ui).onClick.Invoke();
            yield return null;
            Assert.AreEqual(1, ads.Rewardeds);
            Assert.AreEqual(GameState.Playing, director.State);
            Assert.AreSame(session, director.Session, "the SAME session");
            Assert.IsTrue(session.HumanAlive);
            Assert.IsTrue(session.Sim.Players[0].Home);
            Assert.That(session.Sim.Players[0].ShieldEnd, Is.EqualTo(t + GameDirector.ContinueShieldSeconds).Within(1e-9));
            Assert.IsTrue(session.AwaitingStart, "the ready gate");
            Assert.IsFalse(director.ContinueOffered);
            Assert.AreEqual(rounds, SaveData.RoundsPlayed, "a cancelled defeat is never counted");
            Assert.IsFalse(AdDirector.InterstitialDue);
            Assert.AreEqual(0, ads.Interstitials);
            yield return new WaitForSecondsRealtime(GameDirector.AutoStartDelay + 0.2f);
            Assert.IsFalse(session.AwaitingStart, "the gate opened by itself");
            Assert.That(session.Sim.Time, Is.GreaterThan(t), "the round goes on");

            // 3. Unlimited: the next death offers it again. This time the countdown runs out: the button goes, the help offer
            //    comes back, the defeat is recorded once and the background match plays on.
            session.Sim.Players[0].ShieldEnd = double.NegativeInfinity;   // test shortcut: a shielded trail cannot be cut
            yield return KillHuman(director);
            Assert.IsTrue(director.ContinueOffered);
            yield return WaitForResults(director);
            Assert.IsTrue(ui.Results.ContinueShown, "offered again");
            yield return new WaitForSecondsRealtime(3.2f);
            Assert.IsFalse(ui.Results.ContinueShown, "gone at 0");
            Assert.IsFalse(director.ContinueOffered);
            Assert.AreEqual(AdOffer.Help, ui.Results.Offer, "the help offer is back");
            Assert.AreEqual(rounds + 1, SaveData.RoundsPlayed, "recorded once");
            Assert.AreNotEqual(AdDecision.Disabled, AdService.LastDecision, "the ad round end ran");
            Assert.IsFalse(session.Runner.Paused, "the background match plays on");

            // 4. An abandoned ad: no revive, the button is gone, the defeat recorded.
            Button main = System.Array.Find(ui.Results.Canvas.GetComponentsInChildren<Button>(true),
                                            b => b.name == "Face" && b.transform.parent.name == "NextCountry");
            main.onClick.Invoke();   // REJOUER
            yield return null;
            Assert.AreEqual(GameState.Playing, director.State);
            int roundsBefore = SaveData.RoundsPlayed;
            ads.Abandon = true;
            yield return KillHuman(director);
            yield return WaitForResults(director);
            Assert.IsTrue(ui.Results.ContinueShown);
            ContinueButton(ui).onClick.Invoke();
            yield return null;
            Assert.AreEqual(GameState.Results, director.State, "no revive");
            Assert.IsFalse(director.Session.HumanAlive);
            Assert.IsFalse(ui.Results.ContinueShown, "gone for this death");
            Assert.AreEqual(roundsBefore + 1, SaveData.RoundsPlayed, "recorded");
            // (Never in a bonus level: ContinueRulesV29Tests, AdDirector.ContinueAvailable on a bonus session.)
        }
        finally
        {
            Object.Destroy(root);
            Restore();
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator ContinueShot_RendersTheDefeatScreenWithTheButton()
    {
        if (GameDirector.Instance != null)
        {
            Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        var ads = new StandInAds();
        Prepare(ads);
        var root = new GameObject("Continue shot test");
        var cameraObject = new GameObject("Continue shot camera");
        RenderTexture target = null;
        try
        {
            var director = root.AddComponent<GameDirector>();
            UiRoot ui = UiRoot.Instance;
            yield return null;
            director.StartRound();
            yield return null;
            yield return KillHuman(director);
            yield return WaitForResults(director);
            Assert.IsTrue(ui.Results.ContinueShown);

            target = new RenderTexture(1080, 1920, 24, RenderTextureFormat.ARGB32);
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.05f, 0.08f, 0.18f);
            camera.orthographic = true;
            camera.targetTexture = target;
            Canvas results = ui.Results.Canvas;
            results.renderMode = RenderMode.ScreenSpaceCamera;
            results.worldCamera = camera;
            results.planeDistance = 5f;
            for (int k = 0; k < 20; k++) yield return null;   // the appear animation and the layout settle
            Save(camera, target, "results_continue.png");
            results.renderMode = RenderMode.ScreenSpaceOverlay;
        }
        finally
        {
            Object.Destroy(cameraObject);
            Object.Destroy(root);
            if (target != null) target.Release();
            Restore();
        }
        yield return null;
    }

    private static void Save(Camera camera, RenderTexture target, string file)
    {
        Canvas.ForceUpdateCanvases();
        camera.Render();
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        pixels.Apply();
        RenderTexture.active = previous;
        string dir = Path.Combine(Directory.GetCurrentDirectory(), "TestResults");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, file), pixels.EncodeToPNG());
        Object.Destroy(pixels);
    }
}
