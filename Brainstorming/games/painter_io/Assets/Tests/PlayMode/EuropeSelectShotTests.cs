// Renders the Europe map with a selected country to TestResults (europe_select_<code>.png, plus europe_select_FR_rising.png
// taken during the rise), so the selection lift, its lit walls and its glowing contour can be checked without building
// the player. Also europe_tilt_0.png, europe_tilt_65.png and europe_intro_start.png (the map picture on the first frame of
// the opening intro: the whole globe face on, its atmosphere and the stars); these use the map view alone, no campaign storage is
// read or written. europe_intro_screen.png is the whole country screen on that frame, UI included (the sky continued by
// the full screen backdrop), with the campaign and the settings in test storage.
using System.Collections;
using System.IO;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class EuropeSelectShotTests
{
    [UnityTest]
    public IEnumerator EuropeSelectShot_RendersTheRaisedCountry()
    {
        var catalog = EuropeCatalog.Load();
        var map = EuropeMapView.Create(null, catalog.countries);
        try
        {
            var states = new CountryProgress[catalog.countries.Length];
            for (int i = 0; i < states.Length; i++)
                states[i] = i % 4 == 0 ? CountryProgress.Locked : i % 4 == 1 ? CountryProgress.Won : CountryProgress.Unlocked;
            map.ApplyStates(states, Color.red);
            map.SetAspect(1080f / 1500f, 1080f, 1500f);
            map.ShowOverview();
            Camera camera = map.GetComponentInChildren<Camera>();
            Assert.That(camera, Is.Not.Null);

            bool rising = true;
            foreach (string code in new[] { "FR", "BE", "LU" })
            {
                int index = System.Array.FindIndex(catalog.countries, c => c.code == code);
                Assert.That(index, Is.GreaterThanOrEqualTo(0), code);
                map.Select(index, catalog.countries[index]);
                float start = Time.unscaledTime;
                if (rising)
                {
                    while (Time.unscaledTime - start < 0.22f) yield return null;
                    Save(camera, map.Display, "europe_select_" + code + "_rising.png");
                    rising = false;
                }
                while (Time.unscaledTime - start < 2.2f) yield return null;   // the lift and the camera settle
                Save(camera, map.Display, "europe_select_" + code + ".png");
                Vector2 centre = camera.WorldToViewportPoint(map.transform.Find(code + " " + catalog.countries[index].name).GetComponent<Renderer>().bounds.center);
                Assert.That(map.Pick(centre, catalog.countries), Is.EqualTo(index), "a tap on the raised " + code + " picks it");
            }

            // The camera tilt (PC arrow keys): clamped between the top view and a low view, and the map still renders.
            Assert.That(map.Tilt, Is.EqualTo(EuropeMapView.DefaultTilt));
            map.TiltBy(-1000f);
            Assert.That(map.Tilt, Is.EqualTo(EuropeMapView.MinTilt));
            Vector3 down = (map.GlobeCenter - map.ViewCenter).normalized;
            Assert.That(Vector3.Dot(camera.transform.forward, down), Is.EqualTo(1f).Within(1e-4f), "tilt 0 looks straight down at the globe");
            Save(camera, map.Display, "europe_tilt_0.png");
            map.TiltBy(1000f);
            Assert.That(map.Tilt, Is.EqualTo(EuropeMapView.MaxTilt));
            Save(camera, map.Display, "europe_tilt_65.png");
            map.TiltBy(EuropeMapView.DefaultTilt - EuropeMapView.MaxTilt);
            Assert.That(map.Tilt, Is.EqualTo(EuropeMapView.DefaultTilt).Within(1e-4f));

            // The first frame of the opening intro (the country screen plays it at each opening): the whole globe face on
            // (IntroTilt, widest zoom), with the atmosphere around its limb and the stars (europe_intro_start.png).
            map.PlayIntro();
            map.HoldIntro(true);
            Assert.That(map.Tilt, Is.EqualTo(EuropeMapView.IntroTilt));
            Assert.That(map.ViewSize, Is.EqualTo(map.MaxZoomOutSize).Within(1e-4f));
            Assert.That(map.SkyVisible, Is.True, "the whole globe in view: the corners look past it");
            Save(camera, map.Display, "europe_intro_start.png");
            map.FinishIntro();
            Assert.That(map.IntroPlaying, Is.False);
            Assert.That(map.Tilt, Is.EqualTo(EuropeMapView.DefaultTilt));
        }
        finally { Object.Destroy(map.gameObject); }
        yield return null;
    }

    /// <summary>
    /// The whole country screen, UI included, on the first frame of the opening intro (held): the sky of the map picture
    /// continued by the full screen backdrop around the viewport, to TestResults/europe_intro_screen.png (1080 x 1920, the
    /// reference portrait canvas, rendered like OptionsShotTests: the screen's canvas switched to a camera). The campaign
    /// and the settings use test storage only.
    /// </summary>
    [UnityTest]
    public IEnumerator EuropeIntroScreenShot_ContinuesTheSkyAroundTheMap()
    {
        const string testKey = "pio.europe.progress.playmode-intro-shot";
        if (GameDirector.Instance != null)
        {
            Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        EuropeProgress.StorageKey = testKey;
        EuropeProgress.ResetProgress();
        SkillProgress.StorageKey = testKey + ".skills";
        SaveData.MemoryOnly = true;
        SaveData.ResetTestSettings();
        var root = new GameObject("Europe intro screen shot test");
        var cameraObject = new GameObject("Europe intro screen shot camera");
        RenderTexture target = null;
        Texture2D pixels = null;
        try
        {
            var director = root.AddComponent<GameDirector>();
            director.BonusLevelsEnabled = false;
            UiRoot ui = UiRoot.Instance;
            yield return null;
            ui.OpenEurope();
            EuropeScreen screen = EuropeScreen.Active;
            Assert.That(screen, Is.Not.Null);
            Assert.That(screen.Map, Is.Not.Null);
            Assert.That(screen.IntroPlaying, Is.True);
            screen.Map.HoldIntro(true);

            target = new RenderTexture(1080, 1920, 24, RenderTextureFormat.ARGB32);
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.orthographic = true;
            camera.cullingMask = 1 << 5;
            camera.targetTexture = target;
            Canvas canvas = screen.Canvas;
            canvas.gameObject.layer = 5;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 5f;
            // The scaler, the viewport and the map texture settle, and the screen's fade in ends (the intro stays held).
            CanvasGroup group = canvas.GetComponent<CanvasGroup>();
            float start = Time.realtimeSinceStartup;
            for (int k = 0; k < 8; k++) yield return null;
            while (group != null && group.alpha < 1f && Time.realtimeSinceStartup - start < 5f) yield return null;

            EuropeMapView map = screen.Map;
            Assert.That(map.IntroPlaying && map.IntroHeld, Is.True, "the intro is held on its first frame");
            Assert.That(map.Tilt, Is.EqualTo(EuropeMapView.IntroTilt));
            Assert.That(map.SkyVisible, Is.True);
            Assert.That(map.BackdropSkyVisible, Is.True, "the backdrop continues the sky around the viewport");
            Assert.That(screen.Backdrop.material.shader.name, Is.EqualTo(EuropeMapView.BackdropShaderName));
            pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            pixels.Apply();
            RenderTexture.active = previous;
            string dir = Path.Combine(Directory.GetCurrentDirectory(), "TestResults");
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "europe_intro_screen.png"), pixels.EncodeToPNG());

            // Once the intro is over the backdrop follows the arrival pose: the flat ocean image, or still the sky when
            // the limb of the globe shows there.
            screen.FinishIntro();
            if (map.BackdropSkyVisible)
                Assert.That(screen.Backdrop.material.shader.name, Is.EqualTo(EuropeMapView.BackdropShaderName));
            else
                Assert.That(screen.Backdrop.material, Is.SameAs(screen.Backdrop.defaultMaterial));
        }
        finally
        {
            if (pixels != null) Object.Destroy(pixels);
            Object.Destroy(cameraObject);
            Object.Destroy(root);
            if (target != null) target.Release();
            EuropeProgress.ResetProgress();
            PlayerPrefs.DeleteKey(testKey);
            PlayerPrefs.DeleteKey(testKey + ".skills");
            EuropeProgress.StorageKey = null;
            SkillProgress.StorageKey = null;
            SaveData.MemoryOnly = false;
        }
        yield return null;
    }

    private static void Save(Camera camera, RenderTexture target, string file)
    {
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
