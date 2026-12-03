// Renders the bottom left corner of the HUD during a round on France to TestResults/minimap_<size>.png (one per size of
// the option, over a dark and over a bright background), so the mini-map (contour, domains, the player's dart) can be
// checked without building the player. The domains are painted straight into the round's grid: the shot needs domain of
// every color, not a played round. Runs on test storage keys only.
using System.Collections;
using System.IO;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class MiniMapShotTests
{
    private const string CampaignKey = "pio.europe.progress.minimap-shot";
    private const string SkillsKey = "pio.skills.owned.minimap-shot";

    [UnityTest]
    public IEnumerator MiniMapShot_RendersTheThreeSizes()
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
        var root = new GameObject("Mini-map shot test");
        var cameraObject = new GameObject("Mini-map shot camera");
        RenderTexture target = null;
        Texture2D pixels = null;
        try
        {
            GameDirector director = root.AddComponent<GameDirector>();
            UiRoot ui = UiRoot.Instance;
            yield return null;

            EuropeCatalog.Country france = System.Array.Find(EuropeCatalog.Load().countries, c => c.code == "FR");
            Assert.That(france, Is.Not.Null);
            director.StartCountry(france);
            Assert.That(director.State, Is.EqualTo(GameState.Playing));
            GameSession session = director.Session;
            Simulation sim = session.Sim;
            int h = session.HumanIndex;

            // Domains of every color around each player, and a heading for the human (the round still waits for its start).
            for (int i = 0; i < sim.Players.Count; i++)
                sim.Grid.FillDisc(sim.Players[i].Pos, i == h ? 9.0 : 6.0 + 2.0 * i, sim.Players[i].Id);
            sim.Players[h].Heading = 2.2;

            target = new RenderTexture(1080, 1920, 24, RenderTextureFormat.ARGB32);
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.orthographic = true;
            camera.cullingMask = 1 << 5;   // the UI only, not the round behind it
            camera.targetTexture = target;
            Canvas canvas = ui.Hud.Canvas;
            canvas.gameObject.layer = 5;   // a camera canvas is culled by the layer of its root
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 5f;
            pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);

            MiniMap map = ui.Hud.Map;
            string[] names = { "small", "medium", "large" };
            for (int size = 0; size < MiniMap.Sides.Length; size++)
            {
                SaveData.MiniMapSize = size;
                camera.backgroundColor = size == 2 ? Palette.ColorOf(h) : new Color(0.05f, 0.07f, 0.14f);
                for (int k = 0; k < 12; k++) yield return null;   // the scaler, the size and the repaint settle
                Assert.That(map.Shown, Is.True);
                Assert.That(map.Side, Is.EqualTo(MiniMap.Sides[size]));
                Assert.That(map.Rect.sizeDelta.x, Is.EqualTo(MiniMap.Sides[size]).Within(0.01f));
                Assert.That(map.Arrow.enabled, Is.True);
                Vector2 at = map.MapPoint(session.RenderPos(h));
                Assert.That(at.x, Is.InRange(0f, 1f));
                Assert.That(at.y, Is.InRange(0f, 1f));
                Save(camera, target, pixels, "minimap_" + names[size] + ".png");
                Assert.That(map.Arrow.GetComponent<CanvasRenderer>(), Is.Not.Null, "without a CanvasRenderer the dart is never drawn");
            }

            // The texture holds the contour and the four domains; outside the country it stays transparent.
            Color32[] texels = map.Texture.GetPixels32();
            int clear = 0, opaque = 0;
            foreach (Color32 c in texels)
            {
                if (c.a == 0) clear++;
                else if (c.a > 200) opaque++;
            }
            Assert.That(opaque, Is.GreaterThan(1500), "contour and domains");
            Assert.That(clear, Is.GreaterThan(texels.Length / 3), "transparent background");
            Assert.That(map.Texture.GetPixel(0, 0).a, Is.EqualTo(0f), "a corner of the map is outside France");

            // The dart is lit from the upper left: heading right, its left face (turned up) is the bright one.
            MiniMapArrow.FaceLight(0f, out float left, out float right);
            Assert.That(left, Is.GreaterThan(right));
            MiniMapArrow.FaceLight(Mathf.PI, out left, out right);
            Assert.That(right, Is.GreaterThan(left));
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

    // Saves the bottom left 600 x 600 pixels of the 1080 x 1920 render (the mini-map's corner).
    private static void Save(Camera camera, RenderTexture target, Texture2D pixels, string file)
    {
        Canvas.ForceUpdateCanvases();
        camera.Render();
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        pixels.Apply();
        RenderTexture.active = previous;
        var corner = new Texture2D(600, 600, TextureFormat.RGB24, false);
        corner.SetPixels(pixels.GetPixels(0, 0, 600, 600));
        corner.Apply();
        string dir = Path.Combine(Directory.GetCurrentDirectory(), "TestResults");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, file), corner.EncodeToPNG());
        Object.Destroy(corner);
    }
}
