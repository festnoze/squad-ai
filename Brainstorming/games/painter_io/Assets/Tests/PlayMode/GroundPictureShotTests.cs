// Ground pictures: renders a round of each biome to TestResults/ground_<biome>_<picture>.png with the Auto choice (the
// biome's own picture) and with other pictures, so the look of the free ground under the domains can be checked without
// building the player. Also checks which picture each choice gives, that every PNG of Resources/Backgrounds is found by
// the scan, and that the Random choice shows another picture at every round. Settings stay in memory.
// Five biomes (decision D5 of docs/NEW_BIOMES_AIR_VIRUS.md): Liquid's Auto picture is the water ripples, Air shows the
// clouds and Virus the cells tile; the new tile is also shown under an older biome and older tiles under the new ones.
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
            Assert.That(onDisk.Length, Is.GreaterThanOrEqualTo(10));
            Assert.That(GroundPictures.Entries.Count, Is.EqualTo(onDisk.Length));
            foreach (string path in onDisk)
                Assert.That(GroundPictures.IndexOf(Path.GetFileNameWithoutExtension(path)), Is.GreaterThanOrEqualTo(0), path);

            var plan = new (BiomeId biome, string auto, string[] others)[]
            {
                // The three light tiles of 2026-12-04 (sandstone, frosted circuit, frost) are shot under one biome each.
                (BiomeId.Liquid, "water-ripples-tile", new[] { "brushed-metal-horizontal-tile", "clouds-tile", "clouds-light-tile", "sandstone-tile" }),
                // Since 2026-12-04 Fire's Auto picture is the warm embers and Electric's the gold circuit.
                (BiomeId.Fire, "embers-warm-tile", new[] { "brushed-metal-horizontal-tile", "sandstone-tile" }),
                (BiomeId.Electric, "circuit-gold-tile", new[] { "cells-tile", "circuit-frost-tile" }),
                (BiomeId.Air, "clouds-tile", new[] { "clouds-light-tile", "water-ripples-tile", "frost-tile" }),
                (BiomeId.Virus, "cells-tile", new[] { "embers-warm-tile", "circuit-gold-tile", "frost-tile" }),
            };
            Assert.That(plan.Length, Is.EqualTo(BiomeTheme.Count), "every biome is shot");
            foreach (var step in plan)
                Assert.That(GroundPictures.BiomePicture[(int)step.biome], Is.EqualTo(step.auto), step.biome + "'s Auto picture");
            foreach (var step in plan)
            {
                if (GameDirector.Instance != null)
                {
                    Object.Destroy(GameDirector.Instance.gameObject);
                    yield return null;
                }
                SaveData.Biome = (int)step.biome;
                SaveData.GroundPicture = GroundPictures.Auto;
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

                var files = new System.Collections.Generic.List<string> { step.auto };
                files.AddRange(step.others);
                foreach (string file in files)
                {
                    if (file != step.auto)
                    {
                        Assert.That(GroundPictures.IndexOf(file), Is.GreaterThanOrEqualTo(0), file);
                        SaveData.GroundPicture = file;
                    }
                    for (int k = 0; k < 20; k++) yield return null;
                    Assert.That(liquid.GroundPicture, Is.Not.Null, step.biome + " " + file);
                    Assert.That(liquid.GroundPicture.File, Is.EqualTo(file), "the picture of " + step.biome);
                    Assert.That(Shader.GetGlobalVector("_PIO_GroundTexParams").x, Is.EqualTo(1f));
                    Assert.That(Shader.GetGlobalTexture("_PIO_GroundTex"), Is.Not.Null);
                    RenderTexture previous = RenderTexture.active;
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    pixels.Apply();
                    RenderTexture.active = previous;
                    string dir = Path.Combine(Directory.GetCurrentDirectory(), "TestResults");
                    Directory.CreateDirectory(dir);
                    File.WriteAllBytes(Path.Combine(dir, "ground_" + BiomeTheme.CommandNameOf(step.biome) + "_" + file + ".png"), pixels.EncodeToPNG());
                }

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
}
