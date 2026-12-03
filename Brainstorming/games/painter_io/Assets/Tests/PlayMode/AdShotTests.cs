// Renders the two ad surfaces to TestResults (1080 x 1920), so their look can be checked without building the player:
// ads_results.png (the results of a defeat with the rewarded offer button) and ads_overlay.png (the simulated ad).
// Runs on test storage keys only.
using System.Collections;
using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class AdShotTests
{
    private const string CampaignKey = "pio.europe.progress.ads-shot";
    private const string SkillsKey = "pio.skills.owned.ads-shot";

    private sealed class ReadyAds : IAdProvider
    {
        public string Name => "ready";
        public bool Initialized => true;
        public bool SupportsPrivacyOptions => true;
        public Task<bool> aInitialize(AdConfig config) => Task.FromResult(true);
        public bool IsReady(AdFormat format) => true;
        public Task<AdShowResult> aShow(AdFormat format, string placement) => Task.FromResult(AdShowResult.Of(AdOutcome.Completed));
        public Task<bool> aShowPrivacyOptions() => Task.FromResult(true);
    }

    [UnityTest]
    public IEnumerator AdShot_RendersTheOfferAndTheSimulatedAd()
    {
        if (GameDirector.Instance != null)
        {
            Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        EuropeProgress.StorageKey = CampaignKey;
        EuropeProgress.ResetProgress();
        SkillProgress.StorageKey = SkillsKey;
        SaveData.MemoryOnly = true;
        SaveData.ResetTestSettings();
        AdService.UseForTests(new ReadyAds(), new AdConfig());
        AdRewards.Clear();
        AdDirector.Clear();
        var root = new GameObject("Ad shot test");
        var cameraObject = new GameObject("Ad shot camera");
        RenderTexture target = null;
        try
        {
            var director = root.AddComponent<GameDirector>();
            UiRoot ui = UiRoot.Instance;
            yield return null;
            foreach (string code in new[] { "FR", "BE", "LU", "DE", "CH", "NL", "ES", "IT", "AT", "PT", "DK", "PL" }) EuropeProgress.RecordWin(code);
            ui.OpenEurope();
            yield return null;
            Assert.That(EuropeScreen.Active.SelectCode("FR"), Is.True);
            Assert.That(EuropeScreen.Active.PlaySelected(), Is.True);
            director.ShowResults();
            ui.Results.ShowOutcome(new HumanOutcome { Rank = 2, Reason = RoundEndReason.TimeUp, AreaPercent = 23.0 });
            Assert.That(ui.Results.Offer, Is.EqualTo(AdOffer.Help));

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
            for (int k = 0; k < 40; k++) yield return null;   // the appear animation and the layout settle
            Save(camera, target, "ads_results.png");
            results.renderMode = RenderMode.ScreenSpaceOverlay;

            Task<AdShowResult> shown = SimulatedAdOverlay.aShowAd(AdFormat.Rewarded, AdDirector.HelpPlacement, 6f, 3f);
            Canvas overlay = SimulatedAdOverlay.Current.GetComponent<Canvas>();
            overlay.renderMode = RenderMode.ScreenSpaceCamera;
            overlay.worldCamera = camera;
            overlay.planeDistance = 4f;
            for (int k = 0; k < 6; k++) yield return null;
            Save(camera, target, "ads_overlay.png");
            Object.Destroy(SimulatedAdOverlay.Current.gameObject);
            yield return null;
            Assert.That(shown.IsCompleted, Is.True, "a destroyed overlay completes its ad");
        }
        finally
        {
            Object.Destroy(cameraObject);
            Object.Destroy(root);
            if (target != null) target.Release();
            AdService.UseForTests(null, null);
            AdRewards.Clear();
            AdDirector.Clear();
            EuropeProgress.ResetProgress();
            PlayerPrefs.DeleteKey(CampaignKey);
            PlayerPrefs.DeleteKey(SkillsKey);
            EuropeProgress.StorageKey = null;
            SkillProgress.StorageKey = null;
            SaveData.MemoryOnly = false;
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
