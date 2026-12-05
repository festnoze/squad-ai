// Rule v2.15 (docs/BONUS_LEVELS_V3.md section 6): the bonus level CASSE-TIRELIRES / PIGGY SMASH in the real player loop. Starts
// a forced piggy bank level through GameDirector.StartBonusLevel(true) (BonusLevelSession.ForcedMode), steers the pawn with a
// scripted pilot that cuts the nearest piggy bank's trail, and renders the main camera into a 540 x 960 target:
//   TestResults/piggy_start.png  the level at its ready gate (the human on its disc, the gold piggy banks around)
//   TestResults/piggy_burst.png  a fraction of a second after the first burst (the gold dust)
//   TestResults/piggy_end.png    during the celebration after the last burst (the coin fountain)
// with assertions on what the level needs: the bonus ground with the arena walls and the paint layer over it, the level's
// driver and markers, the close camera, the human never eliminated, every burst paid once, the jackpot and the early end
// (the results come before the time is up, with the coins of the bursts in the haul). The overlay canvas (flying coins,
// combo banner, arrows) is a screen space overlay: camera.Render does not draw it, so the pictures show the world only.
// Runs on test storage keys only (set BEFORE any campaign change, restored in teardown) with SaveData in memory: the
// player's save is never touched.
using System.Collections;
using System.IO;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class PiggyLevelShotTests
{
    private const string CampaignKey = "pio.europe.progress.piggy-shot";
    private const string SkillsKey = "pio.skills.owned.piggy-shot";
    private const string BonusKey = "pio.bonuslevel.piggy-shot";
    private const int Width = 540, Height = 960;

    [UnityTest]
    public IEnumerator PiggyLevel_RendersBurstsAndEndsWithTheJackpot()
    {
        if (GameDirector.Instance != null)
        {
            Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        SaveData.MemoryOnly = true;
        PlayerPrefs.DeleteKey(BonusKey);
        PlayerPrefs.DeleteKey(SkillsKey);
        PlayerPrefs.DeleteKey(CampaignKey);
        BonusLevelProgress.StorageKey = BonusKey;
        EuropeProgress.StorageKey = CampaignKey;
        SkillProgress.StorageKey = SkillsKey;
        EuropeProgress.ResetProgress();
        SaveData.ResetTestSettings();
        BonusLevelProgress.Reset();

        var root = new GameObject("Piggy level shot test");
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

            BonusLevelSession.ForcedMode = BonusLevelMode.Piggy;
            director.ToMenu();
            yield return null;
            Assert.That(director.StartBonusLevel(true), Is.True, "the forced level starts from the menu");
            GameSession level = director.Session;
            Assert.That(level.BonusMode, Is.EqualTo(BonusLevelMode.Piggy));
            Simulation sim = level.Sim;
            int h = level.HumanIndex;
            for (int k = 0; k < 5; k++) yield return null;

            Assert.That(ground.Active, Is.True, "the bonus ground is the floor");
            Assert.That(ground.WallsOn, Is.True, "the ground draws the arena's edge");
            Assert.That(composite.enabled, Is.False);
            PiggyLevelDriver driver = PiggyLevelDriver.Current;
            Assert.That(driver, Is.Not.Null, "the level's driver is attached");
            Assert.That(director.BonusDriverHost, Is.Not.Null);
            Assert.That(driver.Paint, Is.Not.Null, "the paint layer over the bonus ground");
            Assert.That(driver.Paint.Renderer.enabled, Is.True);
            Assert.That(driver.Paint.Uploads, Is.GreaterThan(0), "the ownership mask");
            Assert.That(driver.Markers, Is.Not.Null);
            Assert.That(driver.Markers.BodiesDrawn, Is.EqualTo(BonusPiggyField.PiggyCount), "every piggy bank is drawn");
            Rect view = CameraRig.Current.ViewRect;
            Assert.That(view.width, Is.EqualTo(PiggyLevel.ViewWidth).Within(0.05f), "a close view");
            Save(RenderNow(camera, target, scratch), "piggy_start.png");

            // The pilot: the middle of the exposed part of the nearest piggy bank's trail, or the piggy bank while it is home.
            level.Begin();
            bool burstShot = false, endShot = false;
            float jackpotAt = -1f;
            float guard = Time.realtimeSinceStartup + 70f;
            int lastBursts = 0;
            while (director.State == GameState.Playing && Time.realtimeSinceStartup < guard)
            {
                Vec2d me = sim.Players[h].Pos;
                double best = double.PositiveInfinity;
                Vec2d aim = me;
                for (int i = 1; i < sim.Players.Count; i++)
                {
                    PlayerState p = sim.Players[i];
                    if (!p.Alive) continue;
                    Vec2d at = !p.Home && p.Trail.Length > 2.0 ? p.Trail.PointAt(0.5 * (p.Trail.Length - 1.0)) : p.Pos;
                    double d = Vec2d.Distance(me, at);
                    if (d < best)
                    {
                        best = d;
                        aim = at;
                    }
                }
                if ((aim - me).LengthSq > 1e-9) level.HumanController.Desired = (aim - me).Angle();
                yield return null;

                Assert.That(sim.Players[h].Alive, Is.True, "the human is never eliminated");
                int bursts = driver.Payout.BurstCount;
                Assert.That(bursts, Is.GreaterThanOrEqualTo(lastBursts));
                lastBursts = bursts;
                if (!burstShot && bursts >= 1)
                {
                    yield return new WaitForSecondsRealtime(0.12f);
                    Save(RenderNow(camera, target, scratch), "piggy_burst.png");
                    burstShot = true;
                    Assert.That(driver.Markers.ParticleCount, Is.GreaterThan(0), "gold dust");
                }
                if (driver.Payout.AllBurst && jackpotAt < 0f) jackpotAt = Time.realtimeSinceStartup;
                if (!endShot && jackpotAt > 0f && Time.realtimeSinceStartup > jackpotAt + 0.45f)
                {
                    Save(RenderNow(camera, target, scratch), "piggy_end.png");
                    endShot = true;
                }
            }
            Debug.Log("[PiggyLevelShot] " + driver.Payout.BurstCount + " bursts, " + level.BonusExtraCoins + " coins, sim time "
                      + sim.Time.ToString("0.0") + " s, state " + director.State);
            Assert.That(burstShot, Is.True, "the pilot burst a piggy bank");
            Assert.That(driver.Payout.AllBurst, Is.True, "the pilot burst them all");
            Assert.That(sim.Ended, Is.True);
            Assert.That(sim.Result.Reason, Is.EqualTo(RoundEndReason.LastSurvivor));
            Assert.That(sim.Result.EndTime, Is.LessThan(BonusLevelRules.PiggyDuration), "the early end");
            Assert.That(level.BonusExtraCoins, Is.EqualTo(driver.Payout.Paid), "every burst paid once");
            Assert.That(director.State, Is.EqualTo(GameState.Results), "the results after the celebration");
            if (!endShot) Save(RenderNow(camera, target, scratch), "piggy_end.png");
            Assert.That(director.LastBonusHaul.Coins, Is.EqualTo(driver.Payout.Paid), "the haul holds the coins of the bursts");
            Assert.That(director.LastBonusHaul.Coins, Is.GreaterThanOrEqualTo(PiggyPayout.CoinsPerBurst * BonusPiggyField.PiggyCount + PiggyPayout.Jackpot));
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
