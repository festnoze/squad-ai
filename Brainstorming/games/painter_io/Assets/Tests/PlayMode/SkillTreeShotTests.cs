// Renders the skill tree screen to TestResults/skilltree_shot.png (1080 x 1920, the reference portrait canvas) with a
// node of each state, so its look can be checked without building the player. Runs on test storage keys only.
using System.Collections;
using System.IO;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class SkillTreeShotTests
{
    private const string CampaignKey = "pio.europe.progress.skilltree-shot";
    private const string SkillsKey = "pio.skills.owned.skilltree-shot";

    [UnityTest]
    public IEnumerator SkillTreeShot_RendersTheTree()
    {
        if (GameDirector.Instance != null)
        {
            Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        EuropeProgress.StorageKey = CampaignKey;
        EuropeProgress.ResetProgress();
        PlayerPrefs.DeleteKey(SkillsKey);
        SkillProgress.StorageKey = SkillsKey;
        SaveData.MemoryOnly = true;
        SaveData.ResetTestSettings();
        var root = new GameObject("Skill tree shot test");
        var cameraObject = new GameObject("Skill tree shot camera");
        RenderTexture target = null;
        Texture2D pixels = null;
        try
        {
            root.AddComponent<GameDirector>();
            UiRoot ui = UiRoot.Instance;
            yield return null;

            // Credits for a few purchases: owned, available and locked nodes all show.
            foreach (string code in new[] { "FR", "BE", "LU", "DE", "CH", "NL", "ES", "IT" }) EuropeProgress.RecordWin(code);
            foreach (string id in new[] { "conduction-1", "coalescence-1", "propagation-1", "arc-1" })
                Assert.That(SkillProgress.Buy(SkillTree.Find(id)), Is.True, id);

            ui.OpenSkillTree();
            yield return null;
            Assert.That(ui.IsSkillTreeOpen, Is.True);

            target = new RenderTexture(1080, 1920, 24, RenderTextureFormat.ARGB32);
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.orthographic = true;
            camera.targetTexture = target;
            Canvas canvas = ui.Tree.Canvas;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 5f;
            for (int k = 0; k < 6; k++) yield return null;   // the scaler and the layout settle
            float waited = Time.realtimeSinceStartup;
            while (!ui.Tree.LinksPainted && Time.realtimeSinceStartup - waited < 20f) yield return null;
            Assert.That(ui.Tree.LinksPainted, Is.True, "the connectors are painted");
            Canvas.ForceUpdateCanvases();
            camera.Render();

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            pixels.Apply();
            RenderTexture.active = previous;
            string dir = Path.Combine(Directory.GetCurrentDirectory(), "TestResults");
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "skilltree_shot.png"), pixels.EncodeToPNG());

            float zoom = 1f;
            SkillTreeLayoutResult layout = SkillTreeScreen.FitTree(1080f,
                1920f - SkillTreeScreen.HeaderHeight - SkillTreeScreen.BottomMargin, ref zoom);
            Debug.Log("[SkillTreeShot] content " + layout.ContentSize + " fits " + layout.Fits + " zoom " + zoom + " core " + layout.Core
                      + " paint ms " + SkillTreeLiquid.LastBuildMs.ToString("0"));
            Assert.That(layout.Fits, Is.True, "the tree fits the reference portrait screen without scrolling");
        }
        finally
        {
            if (pixels != null) Object.Destroy(pixels);
            Object.Destroy(cameraObject);
            Object.Destroy(root);
            if (target != null) target.Release();
            EuropeProgress.ResetProgress();
            PlayerPrefs.DeleteKey(CampaignKey);
            PlayerPrefs.DeleteKey(SkillsKey);
            EuropeProgress.StorageKey = null;
            SkillProgress.StorageKey = null;
            SaveData.MemoryOnly = false;
        }
        yield return null;
    }
}
