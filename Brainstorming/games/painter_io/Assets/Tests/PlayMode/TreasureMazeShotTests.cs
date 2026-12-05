// Rule v2.15 (docs/BONUS_LEVELS_V3.md section 5): the TREASURE MAZE in the real player loop. Starts a forced maze level
// through GameDirector.StartBonusLevelOf, then renders the main camera into a 540 x 960 target (the level's own overlay
// canvas switched to the camera for the pictures, so the compass and the texts are in them):
//   TestResults/treasure_maze_overview.png      the opening shot: the whole maze, the chest glowing in the middle
//   TestResults/treasure_maze_follow.png        the close follow view of the running pawn, the golden compass around it
//   TestResults/treasure_maze_chest_closed.png  the pawn entering the room, the chest closed in view
//   TestResults/treasure_maze_chest_open.png    the opening: the 3D lid open, rays, coins flying to the counter, "+50"
//   TestResults/treasure_maze_time_bonus.png    the time bonus counted up ("+N RAPIDITÉ")
// with assertions on the camera plan (opening shot, zoom, follow width), the compass, the 3D chest (ChestLit, its lid), the end of the
// level after the sequence and the haul (50 + the time bonus). Runs on test storage keys only (set BEFORE any campaign
// change, restored in teardown) with SaveData in memory: the player's save is never touched.
using System.Collections;
using System.IO;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class TreasureMazeShotTests
{
    private const string CampaignKey = "pio.europe.progress.treasure-maze-shot";
    private const string SkillsKey = "pio.skills.owned.treasure-maze-shot";
    private const string BonusKey = "pio.bonuslevel.treasure-maze-shot";
    private const int Width = 540, Height = 960;
    private const int Level = 1;

    [UnityTest]
    public IEnumerator TreasureMaze_OpeningShotFollowAndChest_RenderAndPay()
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

        var root = new GameObject("Treasure maze shot test");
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
            director.ToMenu();
            yield return null;

            target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            scratch = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            camera = CameraRig.Current.Camera;
            camera.targetTexture = target;
            float aspect = Width / (float)Height;

            Assert.That(director.StartBonusLevelOf(BonusLevelMode.Maze, Level), Is.True, "the maze starts from the menu");
            GameSession level = director.Session;
            Assert.That(level.BonusMode, Is.EqualTo(BonusLevelMode.Maze));
            TreasureMazeDriver driver = TreasureMazeDriver.Current;
            Assert.That(driver, Is.Not.Null, "BonusLevelView.Attach built the driver");
            Assert.That(driver.Session, Is.SameAs(level));
            Assert.That(director.BonusDriverHost, Is.Not.Null);
            Assert.That(driver.transform.IsChildOf(director.BonusDriverHost.transform) || driver.gameObject == director.BonusDriverHost, Is.True);
            Canvas fxCanvas = driver.Fx.Canvas;
            fxCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            fxCanvas.worldCamera = camera;
            fxCanvas.planeDistance = 5f;
            fxCanvas.sortingOrder = 100;   // over the world sprites in the picture
            BonusMaze maze = BonusMaze.Generate(BonusLevelRules.LevelSeed(Level));
            Simulation sim = level.Sim;
            int h = level.HumanIndex;

            // The opening shot: the whole maze. It runs on the camera's own clock (frame time capped at CameraRig.MaxDeltaTime)
            // and does not depend on the ready gate, which may open on its own after long first frames; only a steer cuts it.
            // Two frames: at most 2 x MaxDeltaTime of its MazeOverviewSeconds are gone, however long they were.
            for (int k = 0; k < 2; k++) yield return null;
            Assert.That(level.HumanController.Desired.HasValue, Is.False, "nobody steered");
            Assert.That(CameraRig.Current.MazeOpeningOn(level), Is.True, "the opening shot runs");
            // The chest is a 3D model built at once; its light rays are drawn on a worker thread: wait for them here (one long
            // frame, capped on the camera's clock).
            Assert.That(driver.View.ClosedReady, Is.True, "the chest is built");
            Assert.That(driver.View.UsesShader, Is.True, "the chest is drawn with ChestLit");
            driver.View.CompleteFrames();
            Assert.That(driver.View.FramesReady, Is.True, "the rays are drawn");
            yield return null;
            float wide = CameraRig.FitOrthoSize((float)BonusMaze.Width, (float)BonusMaze.Height, CameraRig.FitPadding, aspect);
            Assert.That(camera.orthographicSize, Is.EqualTo(wide).Within(0.05f), "the opening shot shows the whole maze");
            Rect view = CameraRig.Current.ViewRect;
            Assert.That(view.xMin, Is.LessThan(-0.5f * (float)BonusMaze.Width));
            Assert.That(view.yMax, Is.GreaterThan(0.5f * (float)BonusMaze.Height));
            Assert.That(LiquidRenderer.Instance.BonusGround.WallsOn, Is.True, "the ground draws the walls");
            Assert.That(driver.View.LidAngle, Is.EqualTo(0f), "the chest is closed");
            Save(RenderNow(camera, target, scratch), "treasure_maze_overview.png");

            // The zoom onto the pawn, then the close follow.
            // (The gate starts the level on its own after BonusLevelRules.GateSeconds: the zoom ends before that, and the
            // pilot below starts from wherever the pawn is.)
            float follow = CameraRig.MazeOrthoSize(aspect);
            float until = Time.realtimeSinceStartup + CameraRig.MazeOverviewSeconds + CameraRig.MazeZoomSeconds + 10f;
            while (Time.realtimeSinceStartup < until && Mathf.Abs(camera.orthographicSize - follow) > 0.02f) yield return null;
            float settle = Time.realtimeSinceStartup + TreasureMazeFx.CompassFadeSeconds + 0.15f;
            while (Time.realtimeSinceStartup < settle) yield return null;
            Assert.That(camera.orthographicSize, Is.EqualTo(follow).Within(0.05f), "the close follow view");
            Assert.That(CameraRig.Current.ViewRect.width, Is.EqualTo(CameraRig.MazeViewWidth).Within(0.05f));
            if (level.AwaitingStart) Assert.That(driver.Fx.CompassAlpha, Is.LessThan(0.01f), "no compass over the intro card");

            // Along the way to the room; a picture when the chest comes into view.
            if (level.AwaitingStart) level.Begin();
            Vec2d[] way = WayFrom(maze, sim.Players[h].Pos);
            int next = 1;
            bool closedShot = false, followShot = false;
            float guard = Time.realtimeSinceStartup + 60f;
            while (!driver.Logic.Opened && !sim.Ended && Time.realtimeSinceStartup < guard)
            {
                Vec2d pos = sim.Players[h].Pos;
                while (next < way.Length - 1 && Vec2d.Distance(pos, way[next]) < 1.2) next++;
                level.HumanController.Desired = (way[next] - pos).Angle();
                if (!followShot && sim.Time >= 1.2 && Vec2d.Distance(pos, maze.Treasure) > 15.0)
                {
                    // The close follow view with the golden compass around the running pawn.
                    followShot = true;
                    level.Runner.Paused = true;
                    for (int k = 0; k < 3; k++) yield return null;
                    Assert.That(driver.Fx.CompassAlpha, Is.GreaterThan(0.5f), "the golden compass shows");
                    Assert.That(driver.Fx.DistanceText, Does.EndWith("m"));
                    Assert.That(camera.orthographicSize, Is.EqualTo(follow).Within(0.05f));
                    Save(RenderNow(camera, target, scratch), "treasure_maze_follow.png");
                    level.Runner.Paused = false;
                }
                if (!closedShot && Vec2d.Distance(pos, maze.Treasure) < 8.5)
                {
                    closedShot = true;
                    level.Runner.Paused = true;
                    for (int k = 0; k < 3; k++) yield return null;
                    Assert.That(driver.View.LidAngle, Is.EqualTo(0f), "still closed");
                    Save(RenderNow(camera, target, scratch), "treasure_maze_chest_closed.png");
                    level.Runner.Paused = false;
                }
                yield return null;
            }
            Assert.That(driver.Logic.Opened, Is.True, "the pilot reaches the chest");
            Assert.That(closedShot, Is.True);
            Assert.That(followShot, Is.True);
            Assert.That(director.InResultsBeat, Is.True, "the level ends after the opening sequence");
            Assert.That(level.Runner.Paused, Is.True, "the level freezes");
            int bonus = driver.Logic.Payout.TimeBonus;
            Assert.That(bonus, Is.GreaterThan(0));

            // The opening: lid open, rays, coins in flight, "+50".
            while (driver.Logic.SequenceTime < 1.6f && Time.realtimeSinceStartup < guard) yield return null;   // a third of the coins landed
            Assert.That(driver.View.LidAngle, Is.EqualTo(TreasureChestView.LidOpenDegrees).Within(0.5f), "the lid is open");
            Assert.That(driver.Fx.PlusAlpha, Is.GreaterThan(0.5f), "+50 pops");
            Assert.That(driver.Fx.PlusText, Is.EqualTo("+50"));
            if (driver.Logic.SequenceTime < TreasureChestPayout.LandingTime(TreasureChestPayout.BurstCoins - 1) - 0.05)
            {
                Assert.That(driver.Fx.CoinsInFlight, Is.GreaterThan(0), "coins fly to the counter");
                Assert.That(level.BonusExtraCoins, Is.GreaterThan(0).And.LessThan(TreasureChestPayout.ChestCoins), "the counter rolls up as they land");
            }
            else Debug.LogWarning("[TreasureMazeShot] slow frames: the open picture comes after the last coin landed");
            Save(RenderNow(camera, target, scratch), "treasure_maze_chest_open.png");

            // The time bonus counted up.
            float countMid = (float)(TreasureChestPayout.CountStart + 0.7 * TreasureChestPayout.CountSeconds(bonus));
            while (driver.Logic.SequenceTime < countMid && Time.realtimeSinceStartup < guard) yield return null;
            Assert.That(driver.Fx.BonusAlpha, Is.GreaterThan(0.5f));
            Assert.That(driver.Fx.BonusText, Does.Contain("+"));
            Save(RenderNow(camera, target, scratch), "treasure_maze_time_bonus.png");

            // The results, with everything paid.
            while (!director.InBonusSummary && Time.realtimeSinceStartup < guard) yield return null;
            Assert.That(director.InBonusSummary, Is.True, "the results come after the sequence");
            Assert.That(level.BonusExtraCoins, Is.EqualTo(TreasureChestPayout.ChestCoins + bonus));
            Assert.That(director.LastBonusHaul.Coins, Is.EqualTo(TreasureChestPayout.ChestCoins + bonus), "the haul: 50 + the time bonus (no coin on the way)");
            Debug.Log("[TreasureMazeShot] chest at " + driver.Logic.Payout.OpenedAt.ToString("0.0") + " s, time bonus " + bonus
                      + ", haul " + director.LastBonusHaul.Coins + " of " + director.LastBonusHaul.CoinsOnField);
        }
        finally
        {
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

    /// <summary>The way from a point to the chest: back toward the start until the main way, then along it.</summary>
    private static Vec2d[] WayFrom(BonusMaze maze, Vec2d from)
    {
        var onWay = new System.Collections.Generic.Dictionary<int, int>();
        for (int k = 0; k < maze.PathCellIndices.Length; k++) onWay[maze.PathCellIndices[k]] = k;
        var points = new System.Collections.Generic.List<Vec2d> { from };
        int cell = BonusMaze.CellAt(from);
        int[] dx = { 1, 0, -1, 0 }, dy = { 0, 1, 0, -1 };
        while (cell >= 0 && !onWay.ContainsKey(cell))
        {
            points.Add(BonusMaze.CellCentre(cell % BonusMaze.Cols, cell / BonusMaze.Cols));
            int c = cell % BonusMaze.Cols, r = cell / BonusMaze.Cols, back = -1;
            for (int dir = 0; dir < 4 && back < 0; dir++)
            {
                if (!maze.Linked(c, r, dir)) continue;
                int n = (r + dy[dir]) * BonusMaze.Cols + c + dx[dir];
                if (maze.StepsFromStart(n) == maze.StepsFromStart(cell) - 1) back = n;
            }
            cell = back;
        }
        int first = cell >= 0 ? onWay[cell] : 0;
        for (int k = first; k < maze.PathCellIndices.Length; k++)
        {
            int w = maze.PathCellIndices[k];
            points.Add(BonusMaze.CellCentre(w % BonusMaze.Cols, w / BonusMaze.Cols));
        }
        points.Add(maze.Treasure);
        return points.ToArray();
    }

    private static Color32[] RenderNow(Camera camera, RenderTexture target, Texture2D scratch)
    {
        Canvas.ForceUpdateCanvases();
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
