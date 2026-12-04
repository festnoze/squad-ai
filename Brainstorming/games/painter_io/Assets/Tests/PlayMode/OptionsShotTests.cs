// Renders the Options panel to TestResults/options_shot.png (1080 x 1920, the reference portrait canvas), so the rows
// (the round time among them) can be checked without building the player. Settings stay in memory.
using System.Collections;
using System.IO;
using NUnit.Framework;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class OptionsShotTests
{
    [UnityTest]
    public IEnumerator OptionsShot_RendersThePanelWithTheRoundSettings()
    {
        if (GameDirector.Instance != null)
        {
            Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        SaveData.MemoryOnly = true;
        var root = new GameObject("Options shot test");
        var cameraObject = new GameObject("Options shot camera");
        RenderTexture target = null;
        Texture2D pixels = null;
        try
        {
            root.AddComponent<GameDirector>();
            UiRoot ui = UiRoot.Instance;
            yield return null;
            ui.OpenOptions();
            yield return null;

            // The round time is a row of this panel and shows the saved value. The country size row is gone since
            // 2026-12-04 (docs/COUNTRY_SIZE.md): its label key no longer exists.
            SaveData.RoundSeconds = SaveData.RoundSecondsChoices[1];
            ui.Settings.Relabel();
            Assert.That(ui.Settings.RoundTime.Selected, Is.EqualTo(1));
            Assert.That(Strings.Has("options.country_size", Strings.French), Is.False);
            Assert.That(Strings.Has("options.country_size", Strings.English), Is.False);

            target = new RenderTexture(1080, 1920, 24, RenderTextureFormat.ARGB32);
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.orthographic = true;
            camera.cullingMask = 1 << 5;
            camera.targetTexture = target;
            Canvas canvas = ui.Settings.Canvas;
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
            File.WriteAllBytes(Path.Combine(dir, "options_shot.png"), pixels.EncodeToPNG());
        }
        finally
        {
            if (pixels != null) Object.Destroy(pixels);
            Object.Destroy(cameraObject);
            Object.Destroy(root);
            if (target != null) target.Release();
            SaveData.MemoryOnly = false;
        }
        yield return null;
    }
}
