// Rule v2.15 (docs/BONUS_LEVELS_V3.md section 5): the TREASURE MAZE session and its chest without rendering. The session
// (speed, turn rate, duration, camera plan, very few coins, the extra coins it can pay), the chest logic driven frame by
// frame (reaching the chest asks the level to end once and pays 50 plus the time bonus progressively, once, never twice;
// time up without the chest pays only the coins picked), and the camera math of the maze view. Every test runs on test
// storage keys only (campaign, skills, bonus level) with SaveData.MemoryOnly on, switched BEFORE any campaign change and
// restored in the teardown, as BonusModeSessionTests does.
using System;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;

namespace PainterIO.Tests
{
    public sealed class TreasureMazeSessionTests
    {
        private const string CampaignKey = "pio.europe.progress.treasuremaze-test";
        private const string SkillsKey = "pio.skills.owned.treasuremaze-test";
        private const string BonusKey = "pio.bonuslevel.treasuremaze-test";

        private string previousCampaignKey, previousSkillsKey, previousBonusKey;
        private bool previousMemoryOnly;

        [SetUp]
        public void SetUp()
        {
            previousMemoryOnly = SaveData.MemoryOnly;
            previousCampaignKey = EuropeProgress.StorageKey;
            previousSkillsKey = SkillProgress.StorageKey;
            previousBonusKey = BonusLevelProgress.StorageKey;
            SaveData.MemoryOnly = true;
            DeleteTestKeys();
            BonusLevelProgress.StorageKey = BonusKey;
            SkillProgress.StorageKey = SkillsKey;
            EuropeProgress.StorageKey = CampaignKey;
            EuropeProgress.ResetProgress();
            BonusLevelProgress.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            EuropeProgress.StorageKey = previousCampaignKey;
            SkillProgress.StorageKey = previousSkillsKey;
            BonusLevelProgress.StorageKey = previousBonusKey;
            DeleteTestKeys();
            SaveData.MemoryOnly = previousMemoryOnly;
        }

        private static void DeleteTestKeys()
        {
            PlayerPrefs.DeleteKey(CampaignKey);
            PlayerPrefs.DeleteKey(SkillsKey);
            PlayerPrefs.DeleteKey(SkillsKey + ".bonus");
            PlayerPrefs.DeleteKey(BonusKey);
        }

        /// <summary>Steers the session's human along a way (a point counts as reached within 1.2 u).</summary>
        private static void Steer(GameSession s, Vec2d[] way, ref int next)
        {
            Vec2d pos = s.Sim.Players[s.HumanIndex].Pos;
            while (next < way.Length - 1 && Vec2d.Distance(pos, way[next]) < 1.2) next++;
            s.HumanController.Desired = (way[next] - pos).Angle();
        }

        [Test]
        public void Session_IsFast_WithAFollowCamera_AndVeryFewCoins()
        {
            GameSession s = BonusLevelSession.Create(1, BonusLevelMode.Maze);
            try
            {
                Simulation sim = s.Sim;
                BonusMaze maze = BonusMaze.Generate(BonusLevelRules.LevelSeed(1));
                Assert.That(s.IsBonusLevel, Is.True);
                Assert.That(s.BonusMode, Is.EqualTo(BonusLevelMode.Maze));
                Assert.That(s.CountsForStats, Is.False);
                Assert.That(s.AwaitingStart, Is.True, "waits at the ready gate");
                Assert.That(sim.Players.Count, Is.EqualTo(1));
                Assert.That(sim.Arena.Polygon, Is.Not.Null, "the maze is the arena");
                Assert.That(sim.Players[0].Pos, Is.EqualTo(maze.Start), "the start on the rim");
                Assert.That(sim.Config.RoundDuration, Is.EqualTo(BonusLevelRules.MazeDuration));
                Assert.That(sim.Config.HasSpeedRamp, Is.True);
                Assert.That(sim.Config.SpeedRampStart, Is.EqualTo(BonusLevelRules.MazeSpeedFactor));
                Assert.That(sim.Config.SpeedRampEnd, Is.EqualTo(BonusLevelRules.MazeSpeedFactor), "a flat speed: x2.2 the whole level");
                Assert.That(sim.Config.SpeedRampSeconds, Is.EqualTo(BonusLevelRules.MazeDuration));
                Assert.That(sim.Config.TurnRateDeg, Is.EqualTo(BonusLevelRules.MazeTurnRateDeg));
                Assert.That(sim.Config.BonusesEnabled, Is.False);
                Assert.That(s.HumanController.ConeAxis, Is.Null, "the pawn turns freely");
                Assert.That(s.LevelView.Camera, Is.EqualTo(BonusCamera.Maze));
                Assert.That(s.LevelView.Walls, Is.True);
                Assert.That(s.LevelView.Ground, Is.True);
                Assert.That(s.LevelView.Area.width, Is.EqualTo((float)BonusMaze.Width));
                Assert.That(s.LevelView.Area.height, Is.EqualTo((float)BonusMaze.Height));
                Assert.That(s.LevelView.Area.center, Is.EqualTo(Vector2.zero));
                Assert.That(s.LevelView.Attach, Is.Not.Null, "the chest, the compass and the opening sequence");
                Assert.That(sim.Grid.CountOf(sim.Players[0].Id), Is.EqualTo(sim.Grid.ArenaCellCount), "the corridors are the human's");
                Assert.That(sim.Collectibles.Count, Is.EqualTo(maze.Coins.Length));
                Assert.That(sim.Collectibles.Count, Is.InRange(1, BonusMaze.MaxCoins), "very few coins");
                foreach (Collectible c in sim.Collectibles) Assert.That(c.Kind, Is.EqualTo(CollectibleKind.Credit));
                Assert.That(s.BonusExtraCoinsPossible, Is.EqualTo(TreasureChestPayout.ChestCoins + (int)BonusLevelRules.MazeDuration), "50 + the whole duration");
                Assert.That(s.BonusExtraCoins, Is.EqualTo(0));

                // The pawn runs at x2.2 (a straight stretch of the way: the first cells go up from the start).
                s.Begin();
                Vec2d before = sim.Players[0].Pos;
                int next = 1;
                for (int k = 0; k < 6; k++)
                {
                    Steer(s, maze.PathToTreasure, ref next);
                    sim.Step();
                }
                double speed = Vec2d.Distance(before, sim.Players[0].Pos) / sim.Time;
                Assert.That(speed, Is.GreaterThan(0.8 * BonusLevelRules.MazeSpeedFactor * Tuning.PawnSpeed));
                Assert.That(speed, Is.LessThan(1.01 * BonusLevelRules.MazeSpeedFactor * Tuning.PawnSpeed));
            }
            finally
            {
                s.Close();
            }
        }

        [Test]
        public void Chest_Reached_EndsTheLevelOnce_AndPaysFiftyPlusTheTimeBonus_Progressively()
        {
            GameSession s = BonusLevelSession.Create(4, BonusLevelMode.Maze);
            try
            {
                Simulation sim = s.Sim;
                BonusMaze maze = BonusMaze.Generate(BonusLevelRules.LevelSeed(4));
                int endCalls = 0;
                float beat = 0f;
                var logic = new TreasureChestLogic(s, maze.Treasure, b =>
                {
                    endCalls++;
                    beat = b;
                    s.Runner.Paused = true;   // what GameDirector.EndBonusLevel(beat, true) does
                    return true;
                });
                Assert.That(logic.Tick(0.016f), Is.False, "nothing at the ready gate");
                s.Begin();
                int next = 1, opens = 0;
                const float frame = 1f / 60f;
                while (!sim.Ended && !logic.Opened)
                {
                    Steer(s, maze.PathToTreasure, ref next);
                    sim.Step();
                    if (logic.Tick(frame)) opens++;
                }
                Assert.That(logic.Opened, Is.True, "the way leads to the chest");
                Assert.That(opens, Is.EqualTo(1));
                Assert.That(endCalls, Is.EqualTo(1), "the level is asked to end once");
                Assert.That(beat, Is.EqualTo((float)logic.Payout.SequenceSeconds).Within(0.1f), "after the opening sequence");
                Assert.That(logic.EndAccepted, Is.True);
                int bonus = TreasureChestPayout.TimeBonusFor(sim.Time, sim.Config.RoundDuration);
                Assert.That(logic.Payout.TimeBonus, Is.EqualTo(bonus));
                Assert.That(bonus, Is.GreaterThan(10), "the straight way leaves time");
                int picked = 0;
                foreach (Collectible c in sim.Collectibles) picked += c.Taken ? 1 : 0;
                Assert.That(picked, Is.EqualTo(0), "no coin on the way");
                Assert.That(s.BonusExtraCoins, Is.EqualTo(0), "nothing paid before the coins land");

                // The sequence, frame by frame: the counter rolls up, never beyond the payout.
                int last = 0;
                bool partial = false;
                for (float t = 0f; t < (float)logic.Payout.SequenceSeconds + 1f; t += frame)
                {
                    Assert.That(logic.Tick(frame), Is.False, "never opens twice");
                    int now = s.BonusExtraCoins;
                    Assert.That(now, Is.GreaterThanOrEqualTo(last));
                    Assert.That(now, Is.LessThanOrEqualTo(TreasureChestPayout.ChestCoins + bonus));
                    if (now > 0 && now < TreasureChestPayout.ChestCoins + bonus) partial = true;
                    last = now;
                }
                Assert.That(partial, Is.True, "paid progressively");
                Assert.That(s.BonusExtraCoins, Is.EqualTo(TreasureChestPayout.ChestCoins + bonus), "50 plus the time bonus");
                Assert.That(logic.Paid, Is.EqualTo(s.BonusExtraCoins));
                logic.Flush();
                for (int k = 0; k < 30; k++) logic.Tick(frame);
                Assert.That(s.BonusExtraCoins, Is.EqualTo(TreasureChestPayout.ChestCoins + bonus), "never twice");
                Assert.That(endCalls, Is.EqualTo(1));

                BonusHaul haul = BonusLevelSession.HaulOf(s);
                Assert.That(haul.Coins, Is.EqualTo(TreasureChestPayout.ChestCoins + bonus));
                Assert.That(haul.CoinsOnField, Is.EqualTo(sim.Collectibles.Count + s.BonusExtraCoinsPossible));
            }
            finally
            {
                s.Close();
            }
        }

        [Test]
        public void Flush_PaysWhatTheSequenceStillOwes_Once()
        {
            GameSession s = BonusLevelSession.Create(2, BonusLevelMode.Maze);
            try
            {
                BonusMaze maze = BonusMaze.Generate(BonusLevelRules.LevelSeed(2));
                var logic = new TreasureChestLogic(s, maze.Treasure, null);
                s.Begin();
                int next = 1;
                while (!s.Sim.Ended && !logic.Opened)
                {
                    Steer(s, maze.PathToTreasure, ref next);
                    s.Sim.Step();
                    logic.Tick(1f / 60f);
                }
                Assert.That(logic.Opened, Is.True);
                logic.Tick(0.5f);   // a little of the sequence
                Assert.That(s.BonusExtraCoins, Is.LessThan(logic.Payout.Total));
                logic.Flush();   // the session goes away early
                Assert.That(s.BonusExtraCoins, Is.EqualTo(logic.Payout.Total));
                logic.Flush();
                for (int k = 0; k < 400; k++) logic.Tick(1f / 60f);
                Assert.That(s.BonusExtraCoins, Is.EqualTo(logic.Payout.Total), "nothing more after the flush");
            }
            finally
            {
                s.Close();
            }
        }

        [Test]
        public void TimeUp_WithoutTheChest_PaysOnlyTheCoinsPicked()
        {
            GameSession s = BonusLevelSession.Create(3, BonusLevelMode.Maze);
            try
            {
                Simulation sim = s.Sim;
                BonusMaze maze = BonusMaze.Generate(BonusLevelRules.LevelSeed(3));
                int endCalls = 0;
                var logic = new TreasureChestLogic(s, maze.Treasure, b =>
                {
                    endCalls++;
                    return true;
                });
                // Toward the first coin's dead end and no farther: the chest is never reached.
                var way = new System.Collections.Generic.List<Vec2d>();
                int cell = maze.CoinCells[0];
                while (cell != BonusMaze.CellAt(maze.Start))
                {
                    way.Add(BonusMaze.CellCentre(cell % BonusMaze.Cols, cell / BonusMaze.Cols));
                    int c = cell % BonusMaze.Cols, r = cell / BonusMaze.Cols, back = -1;
                    for (int dir = 0; dir < 4 && back < 0; dir++)
                    {
                        if (!maze.Linked(c, r, dir)) continue;
                        int n = (r + (dir == 1 ? 1 : dir == 3 ? -1 : 0)) * BonusMaze.Cols + c + (dir == 0 ? 1 : dir == 2 ? -1 : 0);
                        if (maze.StepsFromStart(n) == maze.StepsFromStart(cell) - 1) back = n;
                    }
                    cell = back;
                }
                way.Add(maze.Start);
                way.Reverse();
                Vec2d[] path = way.ToArray();
                s.Begin();
                int next = 1;
                while (!sim.Ended)
                {
                    Steer(s, path, ref next);
                    sim.Step();
                    Assert.That(logic.Tick(1f / 60f), Is.False);
                }
                for (int k = 0; k < 60; k++) Assert.That(logic.Tick(1f / 60f), Is.False, "an ended level never opens the chest");
                Assert.That(sim.Result.Reason, Is.EqualTo(RoundEndReason.TimeUp));
                Assert.That(endCalls, Is.EqualTo(0));
                Assert.That(s.BonusExtraCoins, Is.EqualTo(0));
                BonusHaul haul = BonusLevelSession.HaulOf(s);
                Assert.That(haul.Coins, Is.EqualTo(1), "only the coin picked");
                Assert.That(haul.CoinsOnField, Is.EqualTo(sim.Collectibles.Count + s.BonusExtraCoinsPossible));
            }
            finally
            {
                s.Close();
            }
        }

        [Test]
        public void CameraMath_TheMazeView()
        {
            const float portrait = 9f / 16f;
            Assert.That(CameraRig.MazeOrthoSize(portrait) * portrait * 2f, Is.EqualTo(CameraRig.MazeViewWidth).Within(1e-4f), "22 u across in portrait");
            Assert.That(CameraRig.MazeOrthoSize(16f / 9f) * 2f, Is.EqualTo(CameraRig.MazeViewWidth).Within(1e-4f), "22 u high in landscape");
            Assert.That(CameraRig.MazeViewWidth, Is.InRange(4f * (float)BonusMaze.Pitch, 5f * (float)BonusMaze.Pitch), "four to five corridors");
            float wide = CameraRig.FitOrthoSize((float)BonusMaze.Width, (float)BonusMaze.Height, CameraRig.FitPadding, portrait);
            Assert.That(wide, Is.GreaterThan(2.5f * CameraRig.MazeOrthoSize(portrait)), "the opening shot is far wider than the follow view");
            Assert.That(CameraRig.MazeOverviewSeconds, Is.InRange(1f, 2f));
            // The opening shot runs on its own clock: not tied to the ready gate, cut only by a steer (or the level's end).
            Assert.That(CameraRig.MazeOverviewHolds(0f, false, false), Is.True);
            Assert.That(CameraRig.MazeOverviewHolds(CameraRig.MazeOverviewSeconds - 0.01f, false, false), Is.True);
            Assert.That(CameraRig.MazeOverviewHolds(CameraRig.MazeOverviewSeconds, false, false), Is.False, "then the zoom");
            Assert.That(CameraRig.MazeOverviewHolds(0.2f, true, false), Is.False, "the player steered: straight to the zoom");
            Assert.That(CameraRig.MazeOverviewHolds(0.2f, false, true), Is.False);
            Assert.That(CameraRig.MaxDeltaTime * 2f, Is.LessThan(CameraRig.MazeOverviewSeconds), "a long frame eats at most MaxDeltaTime of it");
            Assert.That(CameraRig.MazeZoomAt(0.5f, -1f), Is.EqualTo(0f), "still in the opening shot");
            Assert.That(CameraRig.MazeZoomAt(1.5f, 1.5f), Is.EqualTo(0f));
            Assert.That(CameraRig.MazeZoomAt(1.5f + 0.5f * CameraRig.MazeZoomSeconds, 1.5f), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(CameraRig.MazeZoomAt(1.5f + CameraRig.MazeZoomSeconds, 1.5f), Is.EqualTo(1f));
            var area = new Rect(-33f, -38f, 66f, 76f);
            Assert.That(CameraRig.ClampToArea(new Vector2(-40f, 0f), area, 11f, 19.6f, 3f).x, Is.EqualTo(-33f - 3f + 11f).Within(1e-4f), "kept within the maze");
            Assert.That(CameraRig.ClampToArea(new Vector2(5f, 2f), area, 11f, 19.6f, 3f), Is.EqualTo(new Vector2(5f, 2f)));
            Assert.That(CameraRig.ClampToArea(new Vector2(5f, 2f), area, 50f, 60f, 3f), Is.EqualTo(area.center), "a view wider than the maze is centred");
        }
    }
}
