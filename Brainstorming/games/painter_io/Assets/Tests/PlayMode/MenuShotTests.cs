// Renders the home screen to TestResults/menu_shot.png (1080 x 1920, the reference portrait canvas), so its layout (the
// biome cards and the round skill tree button in their block, the color row, JOUER) can be checked without building the
// player. Runs on test storage keys with SaveData in memory: the player's save is never touched.
using System.Collections;
using System.IO;
using NUnit.Framework;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class MenuShotTests
{
    private const string CampaignKey = "pio.europe.progress.menu-shot";
    private const string SkillsKey = "pio.skills.owned.menu-shot";
    private const string BonusKey = "pio.bonuslevel.menu-shot";

    [UnityTest]
    public IEnumerator MenuShot_RendersTheHomeScreenWithTheSkillTreeButton()
    {
        if (GameDirector.Instance != null)
        {
            Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        SaveData.MemoryOnly = true;
        PlayerPrefs.DeleteKey(BonusKey);
        PlayerPrefs.DeleteKey(SkillsKey);
        PlayerPrefs.DeleteKey(CampaignKey);
        BonusLevelProgress.StorageKey = BonusKey;
        SkillProgress.StorageKey = SkillsKey;
        EuropeProgress.StorageKey = CampaignKey;
        EuropeProgress.ResetProgress();
        BonusLevelProgress.Reset();
        SaveData.ResetTestSettings();

        var root = new GameObject("Menu shot test");
        var cameraObject = new GameObject("Menu shot camera");
        RenderTexture target = null;
        Texture2D pixels = null;
        try
        {
            Strings.Language = Strings.French;
            var director = root.AddComponent<GameDirector>();
            director.SuppressAutoPause = true;
            UiRoot ui = UiRoot.Instance;
            yield return null;
            yield return null;
            Assert.That(director.State, Is.EqualTo(GameState.Menu));
            Assert.That(ui.Menu, Is.Not.Null);
            Assert.That(SkillProgress.TreeOn, Is.True, "the skill tree mode is on by default: the button is shown");
            Transform button = ui.Menu.Canvas.transform.Find("Safe/CardRow/SkillTree");
            if (button == null)
            {
                foreach (RectTransform rect in ui.Menu.Canvas.GetComponentsInChildren<RectTransform>(true))
                {
                    if (rect.name == "SkillTree") button = rect;
                }
            }
            Assert.That(button, Is.Not.Null, "the skill tree button of the home screen");
            Assert.That(button.gameObject.activeInHierarchy, Is.True);
            Assert.That(((RectTransform)button).sizeDelta.x, Is.EqualTo(MenuScreen.TreeButtonSize).Within(0.01f));
            Assert.That(MenuScreen.TreeButtonSize, Is.GreaterThanOrEqualTo(190f), "as big as its slot allows since 2026-12-04");

            target = new RenderTexture(1080, 1920, 24, RenderTextureFormat.ARGB32);
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(24, 33, 63, 255);
            camera.orthographic = true;
            camera.cullingMask = 1 << 5;
            camera.targetTexture = target;
            Canvas canvas = ui.Menu.Canvas;
            canvas.gameObject.layer = 5;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 5f;
            for (int k = 0; k < 8; k++) yield return null;
            Canvas.ForceUpdateCanvases();
            camera.Render();
            pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            pixels.Apply();
            RenderTexture.active = previous;
            string dir = Path.Combine(Directory.GetCurrentDirectory(), "TestResults");
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "menu_shot.png"), pixels.EncodeToPNG());
        }
        finally
        {
            if (pixels != null) Object.Destroy(pixels);
            Object.Destroy(cameraObject);
            Object.Destroy(root);
            if (target != null) target.Release();
            EuropeProgress.ResetProgress();
            BonusLevelProgress.Reset();
            PlayerPrefs.DeleteKey(CampaignKey);
            PlayerPrefs.DeleteKey(SkillsKey);
            PlayerPrefs.DeleteKey(BonusKey);
            EuropeProgress.StorageKey = null;
            SkillProgress.StorageKey = null;
            BonusLevelProgress.StorageKey = null;
            SaveData.MemoryOnly = false;
        }
        yield return null;
    }
}
