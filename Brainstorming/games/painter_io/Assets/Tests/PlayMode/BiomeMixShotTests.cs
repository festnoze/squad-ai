// "Biome mix": renders a round of each biome with the option on to TestResults/biomemix_<round biome>.png, the three
// bots' domains painted around the human, so one can check that each bot's domain takes the look of its own biome while
// the ground and the human's domain keep the round's. Runs on test storage keys only (settings in memory).
// Five biomes (decision D6 of docs/NEW_BIOMES_AIR_VIRUS.md): the bots draw three distinct biomes among the five, so two or
// three of them differ from the round's depending on the seed; the expected overlays are read from the draw.
using System.Collections;
using System.IO;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class BiomeMixShotTests
{
    private const string CampaignKey = "pio.europe.progress.biomemix-shot";
    private const string SkillsKey = "pio.skills.owned.biomemix-shot";

    [UnityTest]
    public IEnumerator BiomeMixShot_DomainsFollowTheBiomeOfTheirOwner()
    {
        LogAssert.ignoreFailingMessages = false;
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
            SkillProgress.BiomeMixOn = true;
            SaveData.AutoZoomOn = false;
            SaveData.CameraZoom = SaveData.MinCameraZoom;
            target = new RenderTexture(540, 960, 24, RenderTextureFormat.ARGB32);
            pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            EuropeCatalog.Country france = System.Array.Find(EuropeCatalog.Load().countries, c => c.code == "FR");
            Assert.That(france, Is.Not.Null);

            foreach (BiomeId round in new[] { BiomeId.Fire, BiomeId.Liquid, BiomeId.Electric, BiomeId.Air, BiomeId.Virus })
            {
                if (GameDirector.Instance != null)
                {
                    Object.Destroy(GameDirector.Instance.gameObject);
                    yield return null;
                }
                SaveData.Biome = (int)round;
                root = new GameObject("Biome mix shot test");
                GameDirector director = root.AddComponent<GameDirector>();
                director.SuppressAutoPause = true;
                yield return null;
                director.StartCountry(france);
                Assert.That(director.State, Is.EqualTo(GameState.Playing));
                Assert.That(BiomeTheme.Current.Id, Is.EqualTo(round));
                GameSession session = director.Session;
                Simulation sim = session.Sim;
                int h = session.HumanIndex;

                // The bots' domains around the human, so one view shows them all.
                Vec2d centre = sim.Players[h].Pos;
                int bot = 0, others = 0;
                var botBiomes = new System.Collections.Generic.HashSet<BiomeId>();
                var guestBiomes = new System.Collections.Generic.HashSet<BiomeId>();
                for (int i = 0; i < sim.Players.Count; i++)
                {
                    if (i == h) continue;
                    double angle = (90.0 + 120.0 * bot++) * System.Math.PI / 180.0;
                    sim.Grid.FillDisc(new Vec2d(centre.X + 6.5 * System.Math.Cos(angle), centre.Y + 6.5 * System.Math.Sin(angle)), 3.2, sim.Players[i].Id);
                    BiomeId own = session.CharacterBiome(i);
                    Assert.That(botBiomes.Add(own), Is.True, "bot " + i + ": the bots draw distinct biomes");
                    if (own == round) continue;
                    others++;
                    guestBiomes.Add(own);
                }
                Assert.That(session.CharacterBiome(h), Is.EqualTo(round), "the human keeps the round's biome");
                Assert.That(others, Is.InRange(2, 3), "three bots draw three of the five biomes: at most one shares the round's");

                Camera camera = CameraRig.Current.Camera;
                camera.targetTexture = target;
                for (int k = 0; k < 30; k++) yield return null;   // the camera, the domain field and the overlays settle
                BiomeMixRenderer mix = LiquidRenderer.Instance.BiomeMix;
                Assert.That(mix, Is.Not.Null);
                Assert.That(mix.ActiveBiomes, Is.EqualTo(guestBiomes.Count), "one overlay per other biome");
                for (int b = 0; b < BiomeTheme.Count; b++)
                {
                    var biome = (BiomeId)b;
                    Assert.That(mix.PictureOf(biome) != null, Is.EqualTo(guestBiomes.Contains(biome)), biome + " in a " + round + " round");
                }

                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply();
                RenderTexture.active = previous;
                string dir = Path.Combine(Directory.GetCurrentDirectory(), "TestResults");
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir, "biomemix_" + BiomeTheme.CommandNameOf(round) + ".png"), pixels.EncodeToPNG());

                // Without the option nothing is drawn over the composite.
                SkillProgress.BiomeMixOn = false;
                for (int k = 0; k < 3; k++) yield return null;
                Assert.That(mix.ActiveBiomes, Is.EqualTo(0));
                SkillProgress.BiomeMixOn = true;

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
            SkillProgress.BiomeMixOn = false;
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
