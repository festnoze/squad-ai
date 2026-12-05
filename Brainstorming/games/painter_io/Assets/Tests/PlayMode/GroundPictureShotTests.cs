// Ground pictures: renders a round of each biome to TestResults/ground_<biome>_<picture>.png (the picture's name in ASCII,
// for example ground_liquid_carrelage-tiles.png), every picture of the folder once, spread over the five biomes, so the
// look of the free ground under the domains can be checked without building the player. Also checks which picture each
// choice gives, that every PNG of Resources/Backgrounds is found by the scan, that a stored name the folder no longer
// holds acts as Random, and that the Random choice shows another picture at every round. Settings stay in memory. No
// picture name is written here: the designer adds and removes pictures freely.
using System.Collections;
using System.IO;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class GroundPictureShotTests
{
    private const string CampaignKey = "pio.europe.progress.ground-shot";
    private const string SkillsKey = "pio.skills.owned.ground-shot";

    [UnityTest]
    public IEnumerator GroundPictureShot_EachBiomeShowsItsPictureAndTheChosenOne()
    {
        EuropeProgress.StorageKey = CampaignKey;
        EuropeProgress.ResetProgress();
        PlayerPrefs.DeleteKey(SkillsKey);
        SkillProgress.StorageKey = SkillsKey;
        SaveData.MemoryOnly = true;
        RenderTexture target = null;
        Texture2D pixels = null;
        GameObject root = null;
        try
        {
            SkillProgress.BiomeMixOn = false;
            SaveData.AutoZoomOn = false;
            SaveData.CameraZoom = 2f;
            target = new RenderTexture(540, 960, 24, RenderTextureFormat.ARGB32);
            pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            EuropeCatalog.Country france = System.Array.Find(EuropeCatalog.Load().countries, c => c.code == "FR");
            Assert.That(france, Is.Not.Null);

            // The scan: every picture dropped in Resources/Backgrounds is a choice, without any code listing it.
            string[] onDisk = Directory.GetFiles(Path.Combine(Application.dataPath, "Resources", GroundPictures.Folder), "*.png");
            Assert.That(onDisk.Length, Is.GreaterThan(0));
            Assert.That(GroundPictures.Entries.Count, Is.EqualTo(onDisk.Length));
            foreach (string path in onDisk)
                Assert.That(GroundPictures.IndexOf(Path.GetFileNameWithoutExtension(path)), Is.GreaterThanOrEqualTo(0), path);

            // Every picture of the folder is shot once, whatever the folder holds (no name in the code): picture i under
            // biome i % 5, so each biome shows several pictures and the lead can judge scale and seams in the game.
            for (int b = 0; b < BiomeTheme.Count; b++)
            {
                var files = new System.Collections.Generic.List<string>();
                for (int i = b; i < GroundPictures.Entries.Count; i += BiomeTheme.Count) files.Add(GroundPictures.Entries[i].File);
                BiomeId biome = (BiomeId)b;
                if (GameDirector.Instance != null)
                {
                    Object.Destroy(GameDirector.Instance.gameObject);
                    yield return null;
                }
                SaveData.Biome = b;
                SaveData.GroundPicture = GroundPictures.Classic;
                root = new GameObject("Ground picture shot test");
                GameDirector director = root.AddComponent<GameDirector>();
                director.SuppressAutoPause = true;
                yield return null;
                director.StartCountry(france);
                Assert.That(director.State, Is.EqualTo(GameState.Playing));
                GameSession session = director.Session;
                Simulation sim = session.Sim;
                int h = session.HumanIndex;
                Vec2d centre = sim.Players[h].Pos;
                int bot = 0;
                for (int i = 0; i < sim.Players.Count; i++)
                {
                    if (i == h) continue;
                    double angle = (90.0 + 120.0 * bot++) * System.Math.PI / 180.0;
                    sim.Grid.FillDisc(new Vec2d(centre.X + 4.2 * System.Math.Cos(angle), centre.Y + 4.2 * System.Math.Sin(angle)), 1.6, sim.Players[i].Id);
                }
                Camera camera = CameraRig.Current.Camera;
                camera.targetTexture = target;
                LiquidRenderer liquid = LiquidRenderer.Instance;

                foreach (string file in files)
                {
                    SaveData.GroundPicture = file;
                    for (int k = 0; k < 20; k++) yield return null;
                    Assert.That(liquid.GroundPicture, Is.Not.Null, biome + " " + file);
                    Assert.That(liquid.GroundPicture.File, Is.EqualTo(file), "the picture chosen in " + biome);
                    Assert.That(Shader.GetGlobalVector("_PIO_GroundTexParams").x, Is.EqualTo(1f));
                    Assert.That(Shader.GetGlobalTexture("_PIO_GroundTex"), Is.Not.Null);
                    RenderTexture previous = RenderTexture.active;
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    pixels.Apply();
                    RenderTexture.active = previous;
                    string dir = Path.Combine(Directory.GetCurrentDirectory(), "TestResults");
                    Directory.CreateDirectory(dir);
                    File.WriteAllBytes(Path.Combine(dir, "ground_" + BiomeTheme.CommandNameOf(biome) + "_" + Slug(file) + ".png"), pixels.EncodeToPNG());
                }

                // A stored choice whose file left the folder (here a name of before 2026-12-05) acts as Random: a picture
                // of the folder, no error.
                SaveData.GroundPicture = "clouds-tile";
                for (int k = 0; k < 5; k++) yield return null;
                Assert.That(liquid.GroundPicture, Is.Not.Null, "a file that left the folder gives Random");
                Assert.That(GroundPictures.IndexOf(liquid.GroundPicture.File), Is.GreaterThanOrEqualTo(0), liquid.GroundPicture.File);

                // Classic: no picture, the procedural ground of the biome.
                SaveData.GroundPicture = GroundPictures.Classic;
                yield return null;
                Assert.That(liquid.GroundPicture, Is.Null);
                Assert.That(Shader.GetGlobalVector("_PIO_GroundTexParams").x, Is.EqualTo(0f));

                // Random: a picture of the folder, and another one at every new round.
                SaveData.GroundPicture = GroundPictures.Random;
                yield return null;
                for (int round = 0; round < 4; round++)
                {
                    GroundPictures.Entry before = liquid.GroundPicture;
                    Assert.That(before, Is.Not.Null, "random picture");
                    Assert.That(GroundPictures.IndexOf(before.File), Is.GreaterThanOrEqualTo(0));
                    Assert.That(Shader.GetGlobalVector("_PIO_GroundTexParams").x, Is.EqualTo(1f));
                    yield return null;
                    director.StartRound();
                    yield return null;
                    Assert.That(liquid.GroundPicture, Is.Not.Null);
                    Assert.That(liquid.GroundPicture.File, Is.Not.EqualTo(before.File), "another picture at every round");
                }

                camera.targetTexture = null;
                Object.Destroy(root);
                root = null;
                yield return null;
            }
        }
        finally
        {
            if (root != null) Object.Destroy(root);
            if (pixels != null) Object.Destroy(pixels);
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

    /// <summary>An ASCII file name for a capture: "Tôle antidérapante (Tread plate)" gives "tole-antiderapante-tread-plate".</summary>
    private static string Slug(string file)
    {
        string key = GroundPictures.SortKey(file);
        var sb = new System.Text.StringBuilder(key.Length);
        foreach (char c in key)
        {
            bool keep = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9');
            if (keep) sb.Append(c);
            else if (sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-');
        }
        return sb.ToString().TrimEnd('-');
    }
}
