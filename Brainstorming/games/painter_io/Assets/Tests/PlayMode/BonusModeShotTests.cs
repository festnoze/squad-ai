// Bonus level, rule v2.11 (docs/BONUS_LEVEL_PLAN.md 10): the three games in the real player loop. For each of the runner, the
// maze and the loop level, starts a forced bonus level through GameDirector.StartBonusLevel(true) in that mode
// (BonusLevelSession.ForcedMode), steers the pawn for a few seconds with a scripted pilot and renders the main camera into a
// 540 x 960 target:
//   TestResults/bonus_mode_runner_start.png, bonus_mode_runner_run.png
//   TestResults/bonus_mode_maze_start.png,   bonus_mode_maze_run.png
//   TestResults/bonus_mode_loop_start.png,   bonus_mode_loop_run.png
// with assertions on what each game needs: the walls drawn by the bonus ground (runner, maze), the composite back for the
// loop level, the camera plan (the whole maze on screen, the runner locked on its track with the pawn in the lower part of
// the view), and coins really collected by the pilot.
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
    public IEnumerator BonusModes_RunnerMazeAndLoop_RenderAndPlay()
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
            float aspect = Width / (float)Height;

            foreach (BonusLevelMode mode in new[] { BonusLevelMode.Runner, BonusLevelMode.Maze, BonusLevelMode.Loop })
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
                if (mode == BonusLevelMode.Maze)
                {
                    Assert.That(camera.orthographicSize, Is.EqualTo(CameraRig.FitOrthoSize((float)BonusMaze.Width, (float)BonusMaze.Height, CameraRig.FitPadding, aspect)).Within(0.01f));
                    Assert.That(view.xMin, Is.LessThan(-0.5f * (float)BonusMaze.Width));
                    Assert.That(view.xMax, Is.GreaterThan(0.5f * (float)BonusMaze.Width));
                    Assert.That(view.yMin, Is.LessThan(-0.5f * (float)BonusMaze.Height));
                    Assert.That(view.yMax, Is.GreaterThan(0.5f * (float)BonusMaze.Height), "the whole maze is on screen");
                }
                if (mode == BonusLevelMode.Runner)
                {
                    Assert.That(view.center.x, Is.EqualTo(0f).Within(0.01f), "the runner view is locked on the track");
                    Assert.That(view.width, Is.EqualTo(CameraRig.RunnerViewWidth).Within(0.05f));
                    Assert.That(level.RenderPos(h).y, Is.LessThan(view.center.y - 0.25f * view.height * 0.5f), "the pawn sits in the lower part of the view");
                }
                if (mode == BonusLevelMode.Loop)
                    Assert.That(view.width, Is.EqualTo(BonusLevelSession.LoopViewWidth).Within(0.05f), "loop: a wide view to plan the loops");
                Save(RenderNow(camera, target, scratch), "bonus_mode_" + name + "_start.png");

                // A few seconds of play with a scripted pilot.
                BonusMaze maze = mode == BonusLevelMode.Maze ? BonusMaze.Generate(BonusLevelRules.LevelSeed(level.BonusLevelIndex)) : null;
                Vec2d[] loopWay = null;
                if (mode == BonusLevelMode.Loop)
                {
                    Vec2d c = sim.Collectibles[0].Pos;
                    Vec2d dir = c.Normalized(), side = c.Normalized().Perp();
                    loopWay = new[] { c - dir * 3.5 + side * 3.5, c + dir * 3.5 + side * 3.5, c + dir * 3.5 - side * 3.5, c - dir * 3.5 - side * 3.5, Vec2d.Zero };
                }
                int next = mode == BonusLevelMode.Maze ? 1 : 0;
                double playFor = mode == BonusLevelMode.Loop ? 7.5 : 6.0;
                float guard = Time.realtimeSinceStartup + 40f;
                level.Begin();
                while (!sim.Ended && sim.Time < playFor && Time.realtimeSinceStartup < guard)
                {
                    Vec2d pos = sim.Players[h].Pos;
                    Vec2d aim = pos + new Vec2d(0.0, 1.0);
                    if (mode == BonusLevelMode.Runner)
                    {
                        double bestY = double.PositiveInfinity;
                        foreach (Collectible c in sim.Collectibles)
                        {
                            if (c.Taken || c.Pos.Y < pos.Y + 0.6 || c.Pos.Y >= bestY) continue;
                            bestY = c.Pos.Y;
                            aim = c.Pos;
                        }
                    }
                    else
                    {
                        Vec2d[] way = mode == BonusLevelMode.Maze ? maze.PathToTreasure : loopWay;
                        while (next < way.Length - 1 && Vec2d.Distance(pos, way[next]) < 0.5) next++;
                        aim = way[next];
                    }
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
                Assert.That(coins, Is.GreaterThan(mode == BonusLevelMode.Maze ? 0 : 5), name + ": the pilot collects coins");
                if (mode == BonusLevelMode.Runner)
                    Assert.That(sim.Players[h].Pos.Y - sim.Collectibles[0].Pos.Y, Is.GreaterThan(20.0), "runner: the pawn ran up the track");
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
