// Renders the Europe map with a selected country to TestResults (europe_select_<code>.png, plus europe_select_FR_rising.png
// taken during the rise), so the selection lift, its lit walls and its glowing contour can be checked without building
// the player. Uses the map view alone: no campaign storage is read or written.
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
            Assert.That(camera.transform.forward.y, Is.EqualTo(-1f).Within(1e-4f), "tilt 0 looks straight down");
            Save(camera, map.Display, "europe_tilt_0.png");
            map.TiltBy(1000f);
            Assert.That(map.Tilt, Is.EqualTo(EuropeMapView.MaxTilt));
            Save(camera, map.Display, "europe_tilt_65.png");
            map.TiltBy(EuropeMapView.DefaultTilt - EuropeMapView.MaxTilt);
            Assert.That(map.Tilt, Is.EqualTo(EuropeMapView.DefaultTilt).Within(1e-4f));
        }
        finally { Object.Destroy(map.gameObject); }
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
