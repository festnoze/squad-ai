// Rule v2.15 (docs/BONUS_LEVELS_V3.md section 4): the SLALOM session (BonusLevelSession.Create in the Runner mode), a run
// driven through the human controller as the runtime drives it (TargetX moved, the score fed and paid like SlalomDriver),
// the camera math (SlalomCamera), the input math (SlalomSteering) and the texts. Every test runs on test storage keys only
// (campaign, skills, bonus level) with SaveData.MemoryOnly on, switched BEFORE any campaign change and restored in the
// teardown, as BonusModeSessionTests does.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;

namespace PainterIO.Tests
{
    public sealed class SlalomSessionTests
    {
        private const string CampaignKey = "pio.europe.progress.slalom-test";
        private const string SkillsKey = "pio.skills.owned.slalom-test";
        private const string BonusKey = "pio.bonuslevel.slalom-test";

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

        [Test]
        public void Runner_IsTheSlalom()
        {
            GameSession s = BonusLevelSession.Create(0, BonusLevelMode.Runner);
            try
            {
                Assert.That(s.IsBonusLevel, Is.True);
                Assert.That(s.BonusMode, Is.EqualTo(BonusLevelMode.Runner));
                Assert.That(s.AwaitingStart, Is.True, "waits at the ready gate");
                Assert.That(s.CountsForStats, Is.False);
                Simulation sim = s.Sim;
                SimConfig c = sim.Config;
                BonusTrack track = SlalomLevel.TrackOf(s);
                Assert.That(track, Is.Not.Null, "the session remembers its track");
                BonusTrack again = BonusTrack.Generate(BonusLevelRules.LevelSeed(0), c.PawnSpeed);
                Assert.That(track.Outline.Length, Is.EqualTo(again.Outline.Length), "the track of the level's seed");
                Assert.That(SlalomLevel.IsSlalom(s), Is.True);

                Assert.That(sim.Arena.Polygon, Is.Not.Null, "the track is the arena");
                Assert.That(c.Slalom, Is.Not.Null, "the slalom control is on");
                Assert.That(c.Slalom.LateralSpeed, Is.EqualTo(BonusTrack.LateralSpeed));
                Assert.That(c.Slalom.Turbos.Length, Is.EqualTo(track.Turbos.Length));
                Assert.That(c.SpeedRampStart, Is.EqualTo(BonusTrack.StartFactor));
                Assert.That(c.SpeedRampEnd, Is.EqualTo(BonusTrack.EndFactor));
                Assert.That(c.SpeedRampSeconds, Is.EqualTo(track.FinishTime));
                Assert.That(c.SpeedRampStart * Tuning.PawnSpeed, Is.GreaterThanOrEqualTo(2.0 * Tuning.PawnSpeed), "never under x2 (principle 1)");
                Assert.That(c.BoostSpeedFactor, Is.EqualTo(BonusTrack.TurboFactor));
                Assert.That(c.HeadGrace, Is.GreaterThanOrEqualTo(BonusTrack.HeadGrace));
                Assert.That(c.RoundDuration, Is.EqualTo(BonusLevelRules.DurationOf(BonusLevelMode.Runner)));
                Assert.That(c.BonusesEnabled, Is.False);
                Assert.That(c.ConquestShare, Is.EqualTo(0.0));
                Assert.That(sim.Grid.CountOf(sim.Players[0].Id), Is.EqualTo(sim.Grid.ArenaCellCount), "the track is the human's");
                Assert.That(sim.Grid.CellSize, Is.LessThan(Tuning.ArenaMargin), "cells finer than the head's margin");
                Assert.That(sim.Collectibles.Count, Is.EqualTo(track.Coins.Length));

                Assert.That(s.HumanController.TargetX, Is.EqualTo(track.Start.X), "the pawn starts going straight");
                Assert.That(s.HumanController.Corridor, Is.SameAs(track));
                Assert.That(s.HumanController.ConeAxis, Is.Null, "the heading cone of rule v2.11 is not used");

                Assert.That(s.LevelView.Camera, Is.EqualTo(BonusCamera.Runner));
                Assert.That(s.LevelView.Walls, Is.True);
                Assert.That(s.LevelView.Ground, Is.True);
                Assert.That(s.LevelView.Attach, Is.Not.Null, "the slalom driver");
                Assert.That(s.LevelView.Area.xMin, Is.EqualTo((float)track.MinX).Within(1e-3f));
                Assert.That(s.LevelView.Area.xMax, Is.EqualTo((float)track.MaxX).Within(1e-3f));
                Assert.That(s.LevelView.Area.yMin, Is.EqualTo((float)track.Bottom).Within(1e-3f));
                Assert.That(s.LevelView.Area.yMax, Is.EqualTo((float)track.Top).Within(1e-2f));
                Assert.That(s.LevelView.WallDistance, Is.Not.Null, "a cheap wall distance for the ground's wall map");
                for (double y = track.Start.Y; y < track.Top; y += 7.3)
                {
                    track.WallsAt(y, out double left, out double right);
                    foreach (double x in new[] { left - 1.0, left + 0.7, 0.5 * (left + right), right - 1.3, right + 0.4 })
                    {
                        var p = new Vec2d(x, y);
                        Assert.That(s.LevelView.WallDistance(p), Is.EqualTo(sim.Arena.SignedDistance(p)).Within(1e-9), "wall distance at " + p);
                    }
                }
                Assert.That(s.BonusExtraCoinsPossible, Is.EqualTo(SlalomScore.MaxCoins(track.Gates.Length)), "the gates and the finish");
            }
            finally
            {
                s.Close();
            }
        }

        [Test]
        public void Run_ToTheFinish_PaysTheCoinsTheGatesAndTheFinish()
        {
            GameSession s = BonusLevelSession.Create(1, BonusLevelMode.Runner);
            try
            {
                Simulation sim = s.Sim;
                BonusTrack track = SlalomLevel.TrackOf(s);
                var score = new SlalomScore(track);
                var events = new List<SlalomEvent>();
                ExternalController c = s.HumanController;
                s.Begin();
                Vec2d last = sim.Players[0].Pos;
                while (!sim.Ended && !score.Finished)
                {
                    // The thumb: aims at the next gate or coin ahead (what a drag does to TargetX), never at Desired.
                    Vec2d pos = sim.Players[0].Pos;
                    double aim = track.CenterAt(pos.Y + 4.0), bestY = double.PositiveInfinity;
                    foreach (SlalomGate g in track.Gates)
                    {
                        if (g.Y > pos.Y + 0.3 && g.Y < bestY)
                        {
                            bestY = g.Y;
                            aim = g.X;
                        }
                    }
                    foreach (Collectible coin in sim.Collectibles)
                    {
                        if (coin.Taken || coin.Pos.Y < pos.Y + 0.5 || coin.Pos.Y >= bestY) continue;
                        bestY = coin.Pos.Y;
                        aim = coin.Pos.X;
                    }
                    c.TargetX = aim;
                    c.Desired = 0.0;   // Desired never steers in the slalom (it only opens the gate)
                    double before = pos.Y;
                    sim.Step();
                    Assert.That(sim.Players[0].Alive, Is.True);
                    Assert.That(sim.Players[0].Home, Is.True, "never leaves its track");
                    Assert.That(sim.Players[0].Pos.Y, Is.GreaterThan(before), "always goes up");
                    // SlalomDriver's part: the score, paid through the session.
                    events.Clear();
                    score.Advance(last, sim.Players[0].Pos, events);
                    last = sim.Players[0].Pos;
                    foreach (SlalomEvent e in events) s.AddBonusExtraCoins(e.Coins);
                }
                Assert.That(score.Finished, Is.True, "the finish line is reached");
                Assert.That(sim.Time, Is.LessThan(BonusLevelRules.DurationOf(BonusLevelMode.Runner) - 2.0), "before time up");
                Assert.That(score.GatesPassed, Is.GreaterThanOrEqualTo(BonusTrack.GateCount - 1));
                BonusHaul haul = BonusLevelSession.HaulOf(s);
                int taken = 0;
                foreach (Collectible coin in sim.Collectibles) taken += coin.Taken ? 1 : 0;
                Assert.That(haul.Coins, Is.EqualTo(taken + score.TotalCoins), "coins of the field plus the gates and the finish");
                Assert.That(haul.CoinsOnField, Is.EqualTo(sim.Collectibles.Count + s.BonusExtraCoinsPossible));
                Assert.That(haul.Coins, Is.InRange(85, 130), "a near perfect run pays about 110 (docs/BONUS_LEVELS_V3.md 3.1)");
            }
            finally
            {
                s.Close();
            }
        }

        [Test]
        public void CameraMath_StartsCloseAndWidensWithTheSpeed()
        {
            Assert.That(SlalomCamera.ViewWidthFor(BonusTrack.StartFactor), Is.EqualTo(16f).Within(1e-4f), "about 16 u across at the start");
            float atTop = SlalomCamera.ViewWidthFor(BonusTrack.EndFactor);
            Assert.That(atTop, Is.GreaterThan(18f), "a little wider at the top speed");
            Assert.That(SlalomCamera.ViewWidthFor(BonusTrack.EndFactor * BonusTrack.TurboFactor), Is.EqualTo(SlalomCamera.TopViewWidth), "capped");
            Assert.That(SlalomCamera.ViewWidthFor(1.0), Is.EqualTo(SlalomCamera.StartViewWidth));
            const float portrait = 9f / 19.5f;
            Assert.That(SlalomCamera.OrthoFor(16f, portrait) * portrait * 2f, Is.EqualTo(16f).Within(1e-3f), "portrait: the width is the view width");
            Assert.That(SlalomCamera.OrthoFor(16f, 16f / 9f), Is.EqualTo(0.5f * 16f * SlalomCamera.LandscapeHeightPerWidth).Within(1e-4f));

            GameSession s = BonusLevelSession.Create(0, BonusLevelMode.Runner);
            try
            {
                Assert.That(SlalomCamera.Frame(s, portrait, 0.016f, true, out Vector2 goal, out float ortho), Is.True);
                Vector2 head = s.RenderPos(s.HumanIndex);
                Assert.That((goal.y - head.y) / ortho, Is.EqualTo(SlalomCamera.Ahead).Within(1e-4f), "the pawn in the lower third");
                Assert.That(Mathf.Abs(goal.x - head.x), Is.LessThanOrEqualTo(SlalomCamera.MaxLean * 16f + 1e-4f), "the pawn stays in view");
                Assert.That(ortho * portrait * 2f, Is.EqualTo(16f).Within(1e-3f));
                GameSession other = BonusLevelSession.Create(1, BonusLevelMode.Loop);
                try
                {
                    Assert.That(SlalomCamera.Frame(other, portrait, 0.016f, true, out _, out _), Is.True, "any session with a human frames");
                    Assert.That(SlalomLevel.IsSlalom(other), Is.False, "but only the slalom runs the control");
                }
                finally
                {
                    other.Close();
                }
            }
            finally
            {
                s.Close();
            }
        }

        [Test]
        public void InputMath_ARelativeDragMovesTheTarget()
        {
            float upp = SlalomSteering.UnitsPerPixel(17.33f, 1950f);
            Assert.That(upp, Is.EqualTo(2f * 17.33f / 1950f).Within(1e-6f));
            Assert.That(SlalomSteering.UnitsPerPixel(0f, 100f), Is.EqualTo(0f));
            Assert.That(SlalomSteering.DragMove(100f, upp), Is.EqualTo(100.0 * upp * SlalomSteering.DragGain).Within(1e-9), "1:1 and a little more");
            Assert.That(SlalomSteering.DragMove(-50f, upp), Is.LessThan(0.0));
            Assert.That(SlalomSteering.KeyMove(true, false, 0.5f), Is.EqualTo(-0.5 * SlalomSteering.KeySpeed).Within(1e-9));
            Assert.That(SlalomSteering.KeyMove(true, true, 0.5f), Is.EqualTo(0.0), "opposite keys cancel");
            Assert.That(SlalomSteering.KeyMove(false, true, -1f), Is.EqualTo(0.0));
            Assert.That(SlalomSteering.MoveTarget(null, 3.0, 1.5), Is.EqualTo(4.5), "no target yet: from the pawn");
            Assert.That(SlalomSteering.MoveTarget(-2.0, 3.0, 1.5), Is.EqualTo(-0.5), "relative to the target, not to the finger");

            GameSession s = BonusLevelSession.Create(0, BonusLevelMode.Runner);
            try
            {
                Assert.That(SlalomSteering.Applies(s), Is.True);
            }
            finally
            {
                s.Close();
            }
            Assert.That(SlalomSteering.Applies(null), Is.False);
        }

        [Test]
        public void Texts_NameTheSlalom_InBothLanguages()
        {
            IReadOnlyDictionary<string, string> fr = BonusLevelTexts.Texts(Strings.French);
            IReadOnlyDictionary<string, string> en = BonusLevelTexts.Texts(Strings.English);
            Assert.That(fr["bonus.mode.runner"], Is.EqualTo("SLALOM"));
            Assert.That(en["bonus.mode.runner"], Is.EqualTo("SLALOM"));
            foreach (string key in new[] { "bonus.mode.runner_tip", "bonus.slalom.streak", "bonus.slalom.gates", "bonus.slalom.gate_pay", "bonus.slalom.miss",
                                           "bonus.slalom.turbo", "bonus.slalom.finish", "bonus.slalom.finish_pay" })
            {
                Assert.That(fr.ContainsKey(key) && en.ContainsKey(key), Is.True, key);
                Assert.That(fr[key].ToLowerInvariant().Contains("boost"), Is.False, key + ": never \"boost\" in French");
                Assert.That(fr[key].IndexOf((char)0x2014) >= 0 || en[key].IndexOf((char)0x2014) >= 0, Is.False, key + ": no em dash");
            }
            Assert.That(string.Format(fr["bonus.slalom.streak"], 3), Is.EqualTo("SÉRIE x3"));
            Assert.That(string.Format(en["bonus.slalom.gates"], 2, 8), Is.EqualTo("Gates 2/8"));
        }
    }
}
