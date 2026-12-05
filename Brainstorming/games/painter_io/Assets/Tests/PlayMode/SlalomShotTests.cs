// Bonus level, rule v2.15 (docs/BONUS_LEVELS_V3.md section 4): the SLALOM in the real player loop. Starts a forced bonus
// level in the Runner mode through GameDirector.StartBonusLevel(true) (BonusLevelSession.ForcedMode), drives the pawn the way
// the thumb does (ExternalController.TargetX toward the next gate or coin), and renders the main camera into a 540 x 960
// target at four moments:
//   TestResults/slalom_start.png   the ready gate: the close view, the corridor, the first gates
//   TestResults/slalom_gate.png    just before a gate (the banner, the coin ribbon leading into it)
//   TestResults/slalom_turbo.png   on a turbo strip (the chevrons, the Boost aura)
//   TestResults/slalom_finish.png  right after the finish line (the chequered band, the sparkles)
// with assertions on the camera plan (about 16 u across at the start, the pawn in the lower part of the view), the walls of
// the bonus ground, the driver (gates paid, the finish ends the level through GameDirector.EndBonusLevel) and the haul.
// The world only: the HUD canvases are overlays and do not show in a camera render.
// Runs on test storage keys only (set BEFORE any campaign change, restored in teardown) with SaveData in memory: the player's
// save is never touched.
using System.Collections;
using System.IO;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class SlalomShotTests
{
    private const string CampaignKey = "pio.europe.progress.slalom-shot";
    private const string SkillsKey = "pio.skills.owned.slalom-shot";
    private const string BonusKey = "pio.bonuslevel.slalom-shot";
    private const int Width = 540, Height = 960;

    [UnityTest]
    public IEnumerator Slalom_RendersAndRunsToTheFinish()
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

        var root = new GameObject("Slalom shot test");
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
            target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            scratch = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            camera = CameraRig.Current.Camera;
            camera.targetTexture = target;

            BonusLevelSession.ForcedMode = BonusLevelMode.Runner;
            director.ToMenu();
            yield return null;
            Assert.That(director.StartBonusLevel(true), Is.True, "the forced slalom starts from the menu");
            GameSession level = director.Session;
            Assert.That(level.BonusMode, Is.EqualTo(BonusLevelMode.Runner));
            Assert.That(SlalomLevel.IsSlalom(level), Is.True);
            BonusTrack track = SlalomLevel.TrackOf(level);
            Assert.That(track, Is.Not.Null);
            Simulation sim = level.Sim;
            int h = level.HumanIndex;
            for (int k = 0; k < 5; k++) yield return null;
            yield return new WaitForSecondsRealtime(CollectibleView.PopInSpread + 0.8f);

            Assert.That(ground.Active, Is.True, "the bonus ground covers the slalom");
            Assert.That(ground.WallsOn, Is.True, "and draws its walls");
            Assert.That(director.BonusDriverHost, Is.Not.Null, "the level's driver host");
            SlalomDriver driver = director.BonusDriverHost.GetComponent<SlalomDriver>();
            Assert.That(driver, Is.Not.Null, "BonusLevelView.Attach added the slalom driver");
            Rect view = CameraRig.Current.ViewRect;
            float aspect = (float)Width / Height;
            Assert.That(view.width, Is.EqualTo(SlalomCamera.StartViewWidth).Within(0.3f), "a close view: about 16 u across");
            Assert.That(level.RenderPos(h).y, Is.LessThan(view.center.y - 0.3f * view.height * 0.5f), "the pawn in the lower part of the view");
            Assert.That(aspect, Is.LessThan(1f));
            Save(RenderNow(camera, target, scratch), "slalom_start.png");

            // The run: the thumb aims at the next gate or coin ahead; the level runs three times faster than real time.
            level.Runner.TimeScale = 3f;
            level.Begin();
            bool gateShot = false, turboShot = false;
            int secondGate = track.Gates.Length > 1 ? 1 : 0;
            float guard = Time.realtimeSinceStartup + 60f;
            while (!driver.FinishSeen && !sim.Ended && Time.realtimeSinceStartup < guard)
            {
                Vec2d pos = sim.Players[h].Pos;
                level.HumanController.TargetX = Aim(track, sim, pos);
                if (!gateShot && track.Gates[secondGate].Y - pos.Y < 7.0)
                {
                    gateShot = true;
                    level.Runner.Paused = true;
                    for (int k = 0; k < 2; k++) yield return null;
                    Save(RenderNow(camera, target, scratch), "slalom_gate.png");
                    level.Runner.Paused = false;
                }
                if (!turboShot && track.Turbos.Length > 0 && pos.Y > track.Turbos[0].Y0 + 1.0)
                {
                    turboShot = true;
                    level.Runner.Paused = true;
                    for (int k = 0; k < 2; k++) yield return null;
                    Save(RenderNow(camera, target, scratch), "slalom_turbo.png");
                    level.Runner.Paused = false;
                    Assert.That(sim.Players[h].BoostEnd, Is.GreaterThan(sim.Time), "the strip gave the turbo");
                }
                yield return null;
            }
            Assert.That(driver.FinishSeen, Is.True, "the pawn reaches the finish line");
            for (int k = 0; k < 4; k++) yield return null;
            level.Runner.Paused = true;
            for (int k = 0; k < 2; k++) yield return null;
            Save(RenderNow(camera, target, scratch), "slalom_finish.png");

            SlalomScore score = driver.Score;
            BonusHaul haul = BonusLevelSession.HaulOf(level);
            Debug.Log("[SlalomShot] " + track.Layout + ": " + haul.Coins + " coins (gates " + score.GatesPassed + " / " + score.GateCount + ", gate coins "
                      + score.GateCoins + ", finish " + score.FinishCoins + ") at " + sim.Time.ToString("0.0") + " s, view " + CameraRig.Current.ViewRect);
            Assert.That(gateShot && turboShot, Is.True, "both mid-run shots were taken");
            Assert.That(score.GatesPassed, Is.GreaterThanOrEqualTo(track.Gates.Length - 2), "the gates are paid");
            Assert.That(level.BonusExtraCoins, Is.EqualTo(score.TotalCoins), "the driver paid the gates and the finish to the session");
            Assert.That(haul.Coins, Is.GreaterThan(50));
            Assert.That(director.InResultsBeat || director.State == GameState.Results, Is.True, "the finish ends the level");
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

    /// <summary>The next gate, or the next coin before it, or the corridor centre a little ahead.</summary>
    private static double Aim(BonusTrack track, Simulation sim, Vec2d pos)
    {
        double aim = track.CenterAt(pos.Y + 4.0), bestY = double.PositiveInfinity;
        foreach (SlalomGate g in track.Gates)
        {
            if (g.Y > pos.Y + 0.3 && g.Y < bestY)
            {
                bestY = g.Y;
                aim = g.X;
            }
        }
        foreach (Collectible c in sim.Collectibles)
        {
            if (c.Taken || c.Pos.Y < pos.Y + 0.5 || c.Pos.Y >= bestY) continue;
            bestY = c.Pos.Y;
            aim = c.Pos.X;
        }
        return aim;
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
