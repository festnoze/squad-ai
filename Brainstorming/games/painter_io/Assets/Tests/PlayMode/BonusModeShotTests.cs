// Bonus level, rule v2.11 (docs/BONUS_LEVEL_PLAN.md 10): the games in the real player loop. For the loop level (the
// treasure maze of rule v2.15 has its own shots: TreasureMazeShotTests; the slalom of rule v2.15, which replaced the runner:
// SlalomShotTests), starts a forced bonus level through GameDirector.StartBonusLevel(true) in that mode
// (BonusLevelSession.ForcedMode), steers the pawn for a few seconds with a scripted pilot and renders the main camera into a
// 540 x 960 target:
//   TestResults/bonus_mode_loop_start.png,   bonus_mode_loop_run.png
// with assertions on what the game needs: the composite back for the loop level, the camera plan, and coins really
// collected by the pilot.
// Runs on test storage keys only (set BEFORE any campaign change, restored in teardown) with SaveData in memory: the player's
// save is never touched.
using System.Collections;
using System.IO;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class BonusModeShotTests
{
    private const string CampaignKey = "pio.europe.progress.bonus-mode-shot";
    private const string SkillsKey = "pio.skills.owned.bonus-mode-shot";
    private const string BonusKey = "pio.bonuslevel.bonus-mode-shot";
    private const int Width = 540, Height = 960;

    [UnityTest]
    public IEnumerator BonusModes_Loop_RenderAndPlay()
    {
        if (GameDirector.Instance != null)
        {
            Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        PlayerPrefs.DeleteKey(BonusKey);
        BonusLevelProgress.StorageKey = BonusKey;
        EuropeProgress.StorageKey = CampaignKey;
        EuropeProgress.ResetProgress();
        PlayerPrefs.DeleteKey(SkillsKey);
        SkillProgress.StorageKey = SkillsKey;
        SaveData.MemoryOnly = true;
        SaveData.ResetTestSettings();
        BonusLevelProgress.Reset();

        var root = new GameObject("Bonus mode shot test");
        RenderTexture target = null;
        Texture2D scratch = null;
        Camera camera = null;
        try
        {
            SkillProgress.BiomeMixOn = false;
            SaveData.Biome = (int)BiomeId.Liquid;
            Palette.HumanColor = 0;
            GameDirector director = root.AddComponent<GameDirector>();
            director.SuppressAutoPause = true;
            yield return null;

            LiquidRenderer liquid = LiquidRenderer.Instance;
            Assert.That(liquid, Is.Not.Null);
            BonusGround ground = liquid.BonusGround;
            MeshRenderer composite = liquid.Surface.Renderer;
            target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            scratch = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            camera = CameraRig.Current.Camera;
            camera.targetTexture = target;

            foreach (BonusLevelMode mode in new[] { BonusLevelMode.Loop })
            {
                string name = mode.ToString().ToLowerInvariant();
                BonusLevelSession.ForcedMode = mode;
                director.ToMenu();
                yield return null;
                Assert.That(director.StartBonusLevel(true), Is.True, name + ": the forced level starts from the menu");
                GameSession level = director.Session;
                Assert.That(level.IsBonusLevel, Is.True);
                Assert.That(level.BonusMode, Is.EqualTo(mode));
                Simulation sim = level.Sim;
                int h = level.HumanIndex;
                for (int k = 0; k < 5; k++) yield return null;
                yield return new WaitForSecondsRealtime(CollectibleView.PopInSpread + 0.8f);

                if (mode == BonusLevelMode.Loop)
                {
                    Assert.That(ground.Active, Is.False, "loop: the bonus ground does not cover the level");
                    Assert.That(composite.enabled, Is.True, "loop: the composite draws the domain");
                    Assert.That(liquid.Domain.Session, Is.SameAs(level), "loop: the domain field is bound");
                }
                else
                {
                    Assert.That(ground.Active, Is.True, name + ": the bonus ground covers the level");
                    Assert.That(ground.WallsOn, Is.True, name + ": the ground draws the walls");
                    Assert.That(ground.WallMap, Is.Not.Null);
                    Assert.That(composite.enabled, Is.False);
                }
                Rect view = CameraRig.Current.ViewRect;
                if (mode == BonusLevelMode.Loop)
                    Assert.That(view.width, Is.EqualTo(BonusLevelSession.LoopViewWidth).Within(0.05f), "loop: a wide view to plan the loops");
                Save(RenderNow(camera, target, scratch), "bonus_mode_" + name + "_start.png");

                // A few seconds of play with a scripted pilot.
                Vec2d[] loopWay = null;
                if (mode == BonusLevelMode.Loop)
                {
                    Vec2d c = sim.Collectibles[0].Pos;
                    Vec2d dir = c.Normalized(), side = c.Normalized().Perp();
                    loopWay = new[] { c - dir * 3.5 + side * 3.5, c + dir * 3.5 + side * 3.5, c + dir * 3.5 - side * 3.5, c - dir * 3.5 - side * 3.5, Vec2d.Zero };
                }
                int next = 0;
                double playFor = 7.5;
                float guard = Time.realtimeSinceStartup + 40f;
                level.Begin();
                while (!sim.Ended && sim.Time < playFor && Time.realtimeSinceStartup < guard)
                {
                    Vec2d pos = sim.Players[h].Pos;
                    Vec2d[] way = loopWay;
                    while (next < way.Length - 1 && Vec2d.Distance(pos, way[next]) < 0.5) next++;
                    Vec2d aim = way[next];
                    level.HumanController.Desired = (aim - pos).Angle();
                    yield return null;
                }
                level.Runner.Paused = true;
                for (int k = 0; k < 3; k++) yield return null;
                Save(RenderNow(camera, target, scratch), "bonus_mode_" + name + "_run.png");

                int coins = BonusLevelSession.HaulOf(level).Coins;
                Debug.Log("[BonusModeShot] " + name + ": " + coins + " coins of " + sim.Collectibles.Count + " after " + sim.Time.ToString("0.0")
                          + " s, pawn at " + sim.Players[h].Pos + ", view " + CameraRig.Current.ViewRect);
                Assert.That(sim.Players[h].Alive, Is.True, name);
                Assert.That(coins, Is.GreaterThan(5), name + ": the pilot collects coins");
            }
        }
        finally
        {
            BonusLevelSession.ForcedMode = null;
            if (camera != null && camera.targetTexture == target) camera.targetTexture = null;
            if (scratch != null) Object.Destroy(scratch);
            Object.Destroy(root);
            if (target != null) target.Release();
            BonusLevelProgress.Reset();          // still on the test key
            EuropeProgress.ResetProgress();
            PlayerPrefs.DeleteKey(BonusKey);
            PlayerPrefs.DeleteKey(CampaignKey);
            PlayerPrefs.DeleteKey(SkillsKey);
            BonusLevelProgress.StorageKey = null;
            EuropeProgress.StorageKey = null;
            SkillProgress.StorageKey = null;
            SaveData.MemoryOnly = false;
        }
        yield return null;
    }

    private static Color32[] RenderNow(Camera camera, RenderTexture target, Texture2D scratch)
    {
        camera.Render();
        RenderTexture previous = RenderTexture.active;
        try
        {
            RenderTexture.active = target;
            scratch.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            scratch.Apply();
        }
        finally
        {
            RenderTexture.active = previous;
        }
        return scratch.GetPixels32();
    }

    private static void Save(Color32[] pixels, string file)
    {
        var tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
        try
        {
            tex.SetPixels32(pixels);
            tex.Apply();
            string dir = Path.Combine(Directory.GetCurrentDirectory(), "TestResults");
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG());
        }
        finally
        {
            Object.Destroy(tex);
        }
    }
}
