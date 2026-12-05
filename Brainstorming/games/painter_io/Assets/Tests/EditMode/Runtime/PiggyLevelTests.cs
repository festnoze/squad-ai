// Rule v2.15 (docs/BONUS_LEVELS_V3.md section 6): the bonus level CASSE-TIRELIRES / PIGGY SMASH on the runtime side: its
// session (speed, shield, duration, coins possible, view plan), the payout of the bursts (once each, the combo extra, the
// jackpot of the last one), a perfect pilot's haul, the rotation Runner, Maze, Piggy with the launch flag, and the hidden
// list (the three games and nothing else). Every test runs on test storage keys only (campaign, skills, bonus level) with
// SaveData.MemoryOnly on, switched BEFORE any campaign change and restored in the teardown, as BonusModeSessionTests does.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;

namespace PainterIO.Tests
{
    public sealed class PiggyLevelTests
    {
        private const string CampaignKey = "pio.europe.progress.piggy-test";
        private const string SkillsKey = "pio.skills.owned.piggy-test";
        private const string BonusKey = "pio.bonuslevel.piggy-test";

        private string previousCampaignKey, previousSkillsKey, previousBonusKey;
        private bool previousMemoryOnly;
        private BonusLevelMode? previousForced;
        private int previousLanguage;

        [SetUp]
        public void SetUp()
        {
            previousMemoryOnly = SaveData.MemoryOnly;
            previousCampaignKey = EuropeProgress.StorageKey;
            previousSkillsKey = SkillProgress.StorageKey;
            previousBonusKey = BonusLevelProgress.StorageKey;
            previousForced = BonusLevelSession.ForcedMode;
            previousLanguage = Strings.Language;
            SaveData.MemoryOnly = true;
            DeleteTestKeys();
            BonusLevelProgress.StorageKey = BonusKey;
            SkillProgress.StorageKey = SkillsKey;
            EuropeProgress.StorageKey = CampaignKey;
            EuropeProgress.ResetProgress();
            BonusLevelProgress.Reset();
            BonusLevelSession.ForcedMode = null;
        }

        [TearDown]
        public void TearDown()
        {
            LaunchArgs.Reload();
            Strings.Language = previousLanguage;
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

        // ------------------------------------------------------------------------------------------------------------
        // The session.

        [Test]
        public void Session_GodModeHuman_SlowGoldPiggyBanks_AndTheViewPlan()
        {
            Strings.Language = Strings.French;
            GameSession s = BonusLevelSession.Create(2, BonusLevelMode.Piggy);
            try
            {
                Simulation sim = s.Sim;
                Assert.That(s.IsBonusLevel, Is.True);
                Assert.That(s.BonusMode, Is.EqualTo(BonusLevelMode.Piggy));
                Assert.That(s.BonusLevelIndex, Is.EqualTo(2));
                Assert.That(s.CountsForStats, Is.False);
                Assert.That(s.AwaitingStart, Is.True, "waits at the ready gate");
                Assert.That(s.HumanIndex, Is.EqualTo(0));
                Assert.That(s.HumanController, Is.Not.Null);
                Assert.That(sim.Players.Count, Is.EqualTo(1 + BonusPiggyField.PiggyCount));
                Assert.That(sim.Config.RoundDuration, Is.EqualTo(BonusLevelRules.PiggyDuration));
                Assert.That(sim.Config.ConquestShare, Is.EqualTo(0.0));
                Assert.That(sim.Config.BonusesEnabled, Is.False);
                Assert.That(sim.Arena.HalfSize, Is.EqualTo(BonusPiggyField.ArenaHalfSize));
                Assert.That(sim.Collectibles.Count, Is.EqualTo(0), "the coins are in the piggy banks");

                // Speed: the human x HumanSpeedFactor (never under x2), the piggy banks slow.
                Assert.That(sim.View.EffectiveSpeed(0), Is.EqualTo(Tuning.PawnSpeed * BonusPiggyField.HumanSpeedFactor).Within(1e-9));
                Assert.That(BonusPiggyField.HumanSpeedFactor, Is.GreaterThanOrEqualTo(2.0));
                // Shield for the whole level, crossing its own trail safe.
                Assert.That(sim.View.IsShielded(0), Is.True);
                Assert.That(sim.View.ShieldEndTime(0), Is.GreaterThan(sim.Config.RoundDuration));
                Assert.That(sim.View.SelfCrossSafe(0), Is.True);
                for (int i = 1; i < sim.Players.Count; i++)
                {
                    Assert.That(sim.View.EffectiveSpeed(i), Is.EqualTo(Tuning.PawnSpeed * BonusPiggyField.PiggySpeedFactor).Within(1e-9));
                    Assert.That(sim.View.DiesOnCut(i), Is.True, "a cut bursts it at once");
                    Assert.That(sim.Config.CapturesNothing(i), Is.True);
                    Assert.That(sim.Players[i].Name, Is.EqualTo("Tirelire " + i));
                }
                Assert.That(s.BonusExtraCoinsPossible, Is.EqualTo(PiggyPayout.MaxCoins(BonusPiggyField.PiggyCount)));
                Assert.That(s.BonusExtraCoins, Is.EqualTo(0));

                BonusLevelView view = s.LevelView;
                Assert.That(view, Is.Not.Null);
                Assert.That(view.Camera, Is.EqualTo(BonusCamera.Wide));
                Assert.That(view.ViewWidth, Is.EqualTo(PiggyLevel.ViewWidth));
                Assert.That(view.ViewWidth, Is.LessThan(BonusLevelSession.LoopViewWidth), "closer than the old loop level");
                Assert.That(view.Walls, Is.True, "the ground draws the arena's edge");
                Assert.That(view.Ground, Is.EqualTo(PiggyPaint.ShaderFound));
                Assert.That(PiggyPaint.ShaderFound, Is.True, "Resources/Shaders/PiggyPaint");
                Assert.That(view.Area.width, Is.EqualTo((float)(2.0 * BonusPiggyField.ArenaHalfSize)));
                Assert.That(view.Attach, Is.Not.Null, "the level's driver");
                Assert.That(view.PlayerColor, Is.Not.Null);
                Assert.That(view.PlayerColor(0).HasValue, Is.False, "the human keeps its colour");
                for (int i = 1; i < sim.Players.Count; i++)
                {
                    Assert.That(view.PlayerColor(i), Is.EqualTo((Color?)PiggyLevel.PiggyColor().linear), "every piggy bank is gold");
                    Assert.That(view.OwnPawn(i), Is.True);
                }
                Assert.That(view.OwnPawn(0), Is.False);
            }
            finally
            {
                s.Close();
            }
        }

        [Test]
        public void Haul_CountsTheBurstCoins()
        {
            GameSession s = BonusLevelSession.Create(5, BonusLevelMode.Piggy);
            try
            {
                Assert.That(BonusLevelSession.HaulOf(s).Coins, Is.EqualTo(0));
                Assert.That(BonusLevelSession.HaulOf(s).CoinsOnField, Is.EqualTo(PiggyPayout.MaxCoins(BonusPiggyField.PiggyCount)));
                s.AddBonusExtraCoins(PiggyPayout.CoinsPerBurst);
                s.AddBonusExtraCoins(PiggyPayout.CoinsPerBurst + 1);
                BonusHaul haul = BonusLevelSession.HaulOf(s);
                Assert.That(haul.Coins, Is.EqualTo(2 * PiggyPayout.CoinsPerBurst + 1));
                Assert.That(haul.LevelIndex, Is.EqualTo(5));
            }
            finally
            {
                s.Close();
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // The payout.

        [Test]
        public void Payout_OncePerPiggyBank_ComboExtra_JackpotOnTheLast()
        {
            const int piggies = 8;
            var p = new PiggyPayout(piggies + 1, piggies);
            Assert.That(p.TryBurst(0, 0.0, out _), Is.False, "the human is not a piggy bank");
            Assert.That(p.TryBurst(piggies + 1, 0.0, out _), Is.False, "out of range");
            Assert.That(p.Paid, Is.EqualTo(0));

            Assert.That(p.TryBurst(3, 1.0, out PiggyPayout.Burst first), Is.True);
            Assert.That(first.Streak, Is.EqualTo(1));
            Assert.That(first.ComboExtra, Is.EqualTo(0));
            Assert.That(first.Total, Is.EqualTo(PiggyPayout.CoinsPerBurst));
            Assert.That(first.Jackpot, Is.False);
            Assert.That(p.TryBurst(3, 1.5, out _), Is.False, "a piggy bank pays once");
            Assert.That(p.BurstCount, Is.EqualTo(1));

            Assert.That(p.TryBurst(4, 1.0 + PiggyPayout.ComboWindow - 0.01, out PiggyPayout.Burst second), Is.True);
            Assert.That(second.Streak, Is.EqualTo(2), "within the window: DOUBLE");
            Assert.That(second.ComboExtra, Is.EqualTo(PiggyPayout.ComboExtraPerStep));
            Assert.That(p.TryBurst(5, 4.5, out PiggyPayout.Burst third), Is.True);
            Assert.That(third.Streak, Is.EqualTo(3), "TRIPLE");
            Assert.That(third.ComboExtra, Is.EqualTo(2 * PiggyPayout.ComboExtraPerStep));
            Assert.That(p.TryBurst(6, 4.5 + PiggyPayout.ComboWindow + 0.5, out PiggyPayout.Burst late), Is.True);
            Assert.That(late.Streak, Is.EqualTo(1), "too late: the streak starts over");
            Assert.That(late.ComboExtra, Is.EqualTo(0));
            Assert.That(p.Left, Is.EqualTo(piggies - 4));

            int paid = first.Total + second.Total + third.Total + late.Total;
            Assert.That(p.Paid, Is.EqualTo(paid));
            PiggyPayout.Burst last = default;
            int[] rest = { 1, 2, 7, 8 };
            for (int k = 0; k < rest.Length; k++)
            {
                Assert.That(p.TryBurst(rest[k], 20.0 + 10.0 * k, out last), Is.True);
                Assert.That(last.Jackpot, Is.EqualTo(k == rest.Length - 1), "only the last one is the jackpot");
                paid += last.Total;
            }
            Assert.That(p.AllBurst, Is.True);
            Assert.That(last.JackpotCoins, Is.EqualTo(PiggyPayout.Jackpot));
            Assert.That(last.Total, Is.EqualTo(PiggyPayout.CoinsPerBurst + PiggyPayout.Jackpot));
            Assert.That(p.Paid, Is.EqualTo(paid));
            Assert.That(p.TryBurst(8, 99.0, out _), Is.False);

            // The cap of the combo extra, and the most a level pays (every piggy bank in one chain).
            Assert.That(PiggyPayout.ComboExtraOf(1), Is.EqualTo(0));
            Assert.That(PiggyPayout.ComboExtraOf(100), Is.EqualTo(PiggyPayout.ComboExtraCap));
            var chain = new PiggyPayout(piggies + 1, piggies);
            for (int i = 1; i <= piggies; i++) chain.TryBurst(i, 0.5 * i, out _);
            Assert.That(chain.Paid, Is.EqualTo(PiggyPayout.MaxCoins(piggies)));
            Assert.That(PiggyPayout.MaxCoins(piggies), Is.InRange(90, 115), "a perfect run pays at most about 110 (spec 3.1)");
            Assert.That(2 * PiggyPayout.CoinsPerBurst, Is.InRange(15, 25), "a poor run of two bursts still pays 15 to 25");
        }

        [Test]
        public void PerfectPilot_BurstsThemAll_AndEarnsAGoodRun()
        {
            GameSession s = BonusLevelSession.Create(2, BonusLevelMode.Piggy);
            try
            {
                Simulation sim = s.Sim;
                var payout = new PiggyPayout(sim.Players.Count, BonusPiggyField.PiggyCount);
                s.Begin();
                bool jackpot = false;
                while (!sim.Ended)
                {
                    // Steer at the middle of the exposed part of the nearest piggy bank's trail, or at it while it is home.
                    Vec2d me = sim.Players[0].Pos;
                    double best = double.PositiveInfinity;
                    Vec2d target = me;
                    for (int i = 1; i < sim.Players.Count; i++)
                    {
                        PlayerState p = sim.Players[i];
                        if (!p.Alive) continue;
                        Vec2d aim = !p.Home && p.Trail.Length > 2.0 ? p.Trail.PointAt(0.5 * (p.Trail.Length - 1.0)) : p.Pos;
                        double d = Vec2d.Distance(me, aim);
                        if (d < best)
                        {
                            best = d;
                            target = aim;
                        }
                    }
                    if ((target - me).LengthSq > 1e-9) s.HumanController.Desired = (target - me).Angle();
                    sim.Step();
                    foreach (SimEvent e in sim.LastEvents)
                    {
                        if (e.Type != SimEventType.Eliminated) continue;
                        Assert.That(e.Player, Is.Not.EqualTo(0), "the human is never eliminated");
                        if (payout.TryBurst(e.Player, e.Time, out PiggyPayout.Burst b))
                        {
                            s.AddBonusExtraCoins(b.Total);
                            jackpot |= b.Jackpot;
                        }
                    }
                }
                Assert.That(jackpot, Is.True, "every piggy bank burst");
                Assert.That(sim.Result.Reason, Is.EqualTo(RoundEndReason.LastSurvivor), "the last burst ends the round before the time");
                Assert.That(sim.Result.EndTime, Is.LessThan(BonusLevelRules.PiggyDuration));
                int coins = BonusLevelSession.HaulOf(s).Coins;
                TestContext.WriteLine("perfect pilot: " + coins + " coins in " + sim.Result.EndTime.ToString("0.0") + " s");
                Assert.That(coins, Is.InRange(80, PiggyPayout.MaxCoins(BonusPiggyField.PiggyCount)));
            }
            finally
            {
                s.Close();
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Rotation, launch flag, hidden list.

        [Test]
        public void Rotation_RunnerMazePiggy_TheLaunchFlag_AndTheForcedMode()
        {
            BonusLevelMode[] expected = { BonusLevelMode.Runner, BonusLevelMode.Maze, BonusLevelMode.Piggy };
            for (int level = 0; level < 9; level++)
            {
                Assert.That(BonusLevelRules.ModeOf(level), Is.EqualTo(expected[level % 3]), "level " + level);
                Assert.That(BonusLevelSession.ModeFor(level), Is.EqualTo(expected[level % 3]));
            }
            GameSession rotated = BonusLevelSession.CreateForLevel(2);
            try
            {
                Assert.That(rotated.BonusMode, Is.EqualTo(BonusLevelMode.Piggy), "the third level of the rotation");
            }
            finally
            {
                rotated.Close();
            }

            LaunchArgs.Reload(new[] { "PainterIO.exe", "-bonusmode", "piggy" });
            Assert.That(BonusLevelSession.ModeFor(0), Is.EqualTo(BonusLevelMode.Piggy), "-bonusmode piggy");
            LaunchArgs.Reload(new[] { "PainterIO.exe", "-bonusmode", "loop" });
            Assert.That(BonusLevelSession.ModeFor(0), Is.EqualTo(BonusLevelMode.Loop), "the retired modes stay playable by flag");
            LaunchArgs.Reload(new[] { "PainterIO.exe" });
            Assert.That(BonusLevelSession.ModeFor(0), Is.EqualTo(BonusLevelMode.Runner));

            BonusLevelSession.ForcedMode = BonusLevelMode.Piggy;
            GameSession forced = BonusLevelSession.CreateForLevel(0);
            try
            {
                Assert.That(forced.BonusMode, Is.EqualTo(BonusLevelMode.Piggy));
            }
            finally
            {
                forced.Close();
            }
        }

        [Test]
        public void HiddenList_HoldsTheThreeGamesOfTheRotation_AndNothingElse()
        {
            IReadOnlyList<BonusLevelListDialog.Entry> entries = BonusLevelListDialog.Entries;
            Assert.That(entries.Count, Is.EqualTo(3));
            Assert.That(entries[0].Mode, Is.EqualTo(BonusLevelMode.Runner));
            Assert.That(entries[1].Mode, Is.EqualTo(BonusLevelMode.Maze));
            Assert.That(entries[2].Mode, Is.EqualTo(BonusLevelMode.Piggy));
            for (int k = 0; k < entries.Count; k++)
            {
                Assert.That(entries[k].Mode, Is.EqualTo(BonusLevelRules.ModeOf(k)), "the list follows the rotation");
                Assert.That(entries[k].Mode, Is.Not.EqualTo(BonusLevelMode.Field), "the open field is retired");
                Assert.That(entries[k].Mode, Is.Not.EqualTo(BonusLevelMode.Loop), "the loop level is retired");
            }
            Assert.That(BonusLevelListDialog.NameKey(entries[2]), Is.EqualTo("bonus.mode.piggy"));
            Assert.That(BonusLevelHud.ModeNameKey(BonusLevelMode.Piggy), Is.EqualTo("bonus.mode.piggy"));
            Assert.That(Strings.Get("bonus.mode.piggy", Strings.French), Is.EqualTo("CASSE-TIRELIRES"));
            Assert.That(Strings.Get("bonus.mode.piggy", Strings.English), Is.EqualTo("PIGGY SMASH"));
            foreach (int language in new[] { Strings.French, Strings.English })
            {
                foreach (string key in new[] { "bonus.mode.piggy_tip", "bonus.piggy.combo2", "bonus.piggy.combo3", "bonus.piggy.jackpot", "bonus.piggy.all" })
                {
                    string text = Strings.Get(key, language);
                    Assert.That(string.IsNullOrEmpty(text), Is.False, key);
                    Assert.That(text, Is.Not.EqualTo(key), key + " has a text");
                    Assert.That(text.ToLowerInvariant().Contains("boost"), Is.False, key + ": never \"boost\"");
                    Assert.That(text.Contains(((char)0x2014).ToString()), Is.False, key + ": no em dash");
                }
            }
        }
    }
}
