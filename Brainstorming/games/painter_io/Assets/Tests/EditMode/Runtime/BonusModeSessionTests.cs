// Rule v2.11 (docs/BONUS_LEVEL_PLAN.md section 10): the sessions of the bonus level games, the rotation GameDirector plays,
// and the camera math of the fitted view (the slalom of rule v2.15: SlalomSessionTests). Every test runs on test storage keys only
// (campaign, skills, bonus level) with SaveData.MemoryOnly on, switched BEFORE any campaign change and restored in the
// teardown, as BonusLevelSessionTests does.
using System;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;

namespace PainterIO.Tests
{
    public sealed class BonusModeSessionTests
    {
        private const string CampaignKey = "pio.europe.progress.bonusmode-test";
        private const string SkillsKey = "pio.skills.owned.bonusmode-test";
        private const string BonusKey = "pio.bonuslevel.bonusmode-test";

        private string previousCampaignKey, previousSkillsKey, previousBonusKey;
        private bool previousMemoryOnly;
        private BonusLevelMode? previousForced;

        [SetUp]
        public void SetUp()
        {
            previousMemoryOnly = SaveData.MemoryOnly;
            previousCampaignKey = EuropeProgress.StorageKey;
            previousSkillsKey = SkillProgress.StorageKey;
            previousBonusKey = BonusLevelProgress.StorageKey;
            previousForced = BonusLevelSession.ForcedMode;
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
            BonusLevelSession.ForcedMode = previousForced;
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

        private static void AssertBonusSession(GameSession s, int index, BonusLevelMode mode)
        {
            Assert.That(s.IsBonusLevel, Is.True);
            Assert.That(s.BonusMode, Is.EqualTo(mode));
            Assert.That(s.BonusLevelIndex, Is.EqualTo(index));
            Assert.That(s.CountsForStats, Is.False);
            Assert.That(s.AwaitingStart, Is.True, "waits at the ready gate");
            Assert.That(s.Sim.Players.Count, Is.EqualTo(1));
            Assert.That(s.HumanIndex, Is.EqualTo(0));
            Assert.That(s.HumanController, Is.Not.Null);
            Assert.That(s.Sim.Config.RoundDuration, Is.EqualTo(BonusLevelRules.DurationOf(mode)));
            Assert.That(s.Sim.Config.ConquestShare, Is.EqualTo(0.0));
            Assert.That(s.Sim.Config.BonusesEnabled, Is.False);
            Assert.That(s.Sim.Collectibles.Count, Is.GreaterThan(mode == BonusLevelMode.Maze ? 0 : 40));   // rule v2.15: the treasure maze has very few coins
            foreach (Collectible c in s.Sim.Collectibles) Assert.That(c.Kind, Is.EqualTo(CollectibleKind.Credit), "coins only");
        }

        [Test]
        public void CreateForLevel_FollowsTheRotation_AndTheForcedMode()
        {
            for (int level = 0; level < 6; level++)
            {
                Assert.That(BonusLevelSession.ModeFor(level), Is.EqualTo(BonusLevelRules.ModeOf(level)));
                GameSession s = BonusLevelSession.CreateForLevel(level);
                try
                {
                    if (BonusLevelRules.ModeOf(level) == BonusLevelMode.Piggy)
                    {
                        // Rule v2.15: the piggy bank level is a round with rivals and no coin on the field (PiggyLevelTests).
                        Assert.That(s.IsBonusLevel, Is.True);
                        Assert.That(s.BonusMode, Is.EqualTo(BonusLevelMode.Piggy));
                        Assert.That(s.BonusLevelIndex, Is.EqualTo(level));
                        Assert.That(s.AwaitingStart, Is.True);
                        Assert.That(s.Sim.Players.Count, Is.EqualTo(1 + BonusPiggyField.PiggyCount));
                        Assert.That(s.Sim.Config.RoundDuration, Is.EqualTo(BonusLevelRules.DurationOf(BonusLevelMode.Piggy)));
                    }
                    else AssertBonusSession(s, level, BonusLevelRules.ModeOf(level));
                    Assert.That(s.LevelView, Is.Not.Null, "the three games carry a view plan");
                }
                finally
                {
                    s.Close();
                }
            }
            BonusLevelSession.ForcedMode = BonusLevelMode.Field;
            GameSession field = BonusLevelSession.CreateForLevel(0);
            try
            {
                Assert.That(field.BonusMode, Is.EqualTo(BonusLevelMode.Field));
                Assert.That(field.LevelView, Is.Null, "the open field of rule v2.7");
                Assert.That(field.Sim.Arena.Polygon, Is.Null);
            }
            finally
            {
                field.Close();
            }
        }

        // The runner: rule v2.15 (the slalom) is tested in SlalomSessionTests.

        // The maze: rule v2.15 (the treasure maze) is tested in TreasureMazeSessionTests.

        [Test]
        public void Loop_PaintsOnNeutralGround_AndTakesWhatItEncloses()
        {
            GameSession s = BonusLevelSession.Create(2, BonusLevelMode.Loop);
            try
            {
                AssertBonusSession(s, 2, BonusLevelMode.Loop);
                Simulation sim = s.Sim;
                Assert.That(sim.Arena.Polygon, Is.Null);
                Assert.That(sim.Arena.HalfSize, Is.EqualTo(BonusLoopField.ArenaHalfSize));
                Assert.That(sim.Config.CollectByDomain, Is.True);
                Assert.That(sim.Config.Skills[0].SelfCross, Is.True, "crossing its own trail never eliminates");
                Assert.That(s.LevelView.Camera, Is.EqualTo(BonusCamera.Wide));
                Assert.That(s.LevelView.ViewWidth, Is.EqualTo(BonusLevelSession.LoopViewWidth));
                Assert.That(s.LevelView.Ground, Is.False, "the composite shows the domain");
                Assert.That(s.LevelView.Walls, Is.False);
                int own = sim.Grid.CountOf(sim.Players[0].Id);
                Assert.That(own, Is.GreaterThan(0), "the start disc");
                Assert.That(own, Is.LessThan(sim.Grid.ArenaCellCount / 10), "the rest is neutral");
                Assert.That(sim.Collectibles.Count, Is.EqualTo(BonusLoopField.Generate(BonusLevelRules.LevelSeed(2)).Length));

                // A loop around the first cluster: out beside it, around its far side, and back to the start disc.
                Vec2d c = sim.Collectibles[0].Pos;
                Vec2d dir = c.Normalized();
                Vec2d side = dir.Perp();
                Vec2d[] way = { c - dir * 3.5 + side * 3.5, c + dir * 3.5 + side * 3.5, c + dir * 3.5 - side * 3.5, c - dir * 3.5 - side * 3.5, Vec2d.Zero };
                s.Begin();
                int next = 0;
                while (!sim.Ended && sim.Time < 15.0)
                {
                    Vec2d pos = sim.Players[0].Pos;
                    while (next < way.Length - 1 && Vec2d.Distance(pos, way[next]) < 0.5) next++;
                    s.HumanController.Desired = (way[next] - pos).Angle();
                    sim.Step();
                    Assert.That(sim.Players[0].Alive, Is.True);
                }
                for (int k = 0; k < 7; k++) Assert.That(sim.Collectibles[k].Taken, Is.True, "coin " + k + " of the enclosed cluster");
                Assert.That(BonusLevelSession.HaulOf(s).Coins, Is.GreaterThanOrEqualTo(7));
                Assert.That(sim.Grid.CountOf(sim.Players[0].Id), Is.GreaterThan(own), "the loop was captured");
            }
            finally
            {
                s.Close();
            }
        }

        [Test]
        public void CameraMath_FitsTheMaze()
        {
            const float portrait = 9f / 16f;
            float fit = CameraRig.FitOrthoSize(36f, 56f, 1.5f, portrait);
            Assert.That(fit, Is.GreaterThanOrEqualTo(29.5f), "the height fits");
            Assert.That(fit * portrait, Is.GreaterThanOrEqualTo(19.5f - 1e-4f), "the width fits");
            Assert.That(fit / CameraRig.BaseOrthoSize(portrait), Is.GreaterThan(1.8f), "a strong zoom out");
            Assert.That(CameraRig.FitOrthoSize(36f, 56f, 1.5f, 16f / 9f), Is.EqualTo(29.5f).Within(1e-4f), "landscape: the height rules");
            // The slalom's camera (rule v2.15): SlalomSessionTests.
        }
    }
}
