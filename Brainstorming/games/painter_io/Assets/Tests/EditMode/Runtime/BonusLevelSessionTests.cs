// Bonus level session and stock injection, rule v2.7 (docs/BONUS_LEVEL_PLAN.md section 9): the bonus level session (one
// human at the centre of a square too big to reach its edge in the level, owned entirely, conquest off, no field bonus,
// NO speed skill in tree mode nor page mode, the coin field of the level seed, kept out of the stats), a scripted 30 s run
// that never leaves home, the haul read back, the stock (bought as packs) given to a COUNTRY round only (never the square
// arena, never a bonus level) and not consumed by CreateRound, and the speed product margin of a start boost (largest tree
// product x BoostSpeedFactor below PowerSettings.MaxSpeedProduct).
// Every test runs on test storage keys only (campaign, skills, bonus level) with SaveData.MemoryOnly on, switched BEFORE any
// campaign change (EuropeProgress.Changed makes SkillProgress and BonusLevelProgress save under their current key), and
// restored in the teardown, as BonusLevelProgressTests does. SkillProgress.TreeOn and the page powers a test changes are
// restored too.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;

namespace PainterIO.Tests
{
    public sealed class BonusLevelSessionTests
    {
        private const string CampaignKey = "pio.europe.progress.bonussession-test";
        private const string SkillsKey = "pio.skills.owned.bonussession-test";
        private const string BonusKey = "pio.bonuslevel.bonussession-test";

        private string previousCampaignKey;
        private string previousSkillsKey;
        private string previousBonusKey;
        private bool previousMemoryOnly;
        private bool previousTreeOn;

        [SetUp]
        public void SetUp()
        {
            previousMemoryOnly = SaveData.MemoryOnly;
            previousCampaignKey = EuropeProgress.StorageKey;
            previousSkillsKey = SkillProgress.StorageKey;
            previousBonusKey = BonusLevelProgress.StorageKey;
            SaveData.MemoryOnly = true;
            previousTreeOn = SkillProgress.TreeOn;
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
            SkillProgress.TreeOn = previousTreeOn;   // still in memory only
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

        private static void Win(params string[] codes)
        {
            foreach (string code in codes) EuropeProgress.RecordWin(code);
        }

        private static EuropeCatalog.Country Country(string code) => EuropeCatalog.Load().countries.Single(c => c.code == code);

        /// <summary>The coin field a level index must show: the plain pawn speed gives the reach.</summary>
        private static CollectibleSpec[] ExpectedField(int index) =>
            CollectibleLayout.CoinFieldForLevel(index, BonusLevelRules.ReachFor(Tuning.PawnSpeed));

        // ------------------------------------------------------------------------------------------------------------
        // The bonus level session.

        [Test]
        public void Create_OneHumanAtTheCentre_UnreachableSquareOwnedEntirely_NoGoalNoBonus_OutOfTheStats()
        {
            GameSession s = BonusLevelSession.Create(0);
            try
            {
                Simulation sim = s.Sim;
                Assert.That(sim.Players.Count, Is.EqualTo(1));
                Assert.That(s.HumanIndex, Is.EqualTo(0));
                Assert.That(s.HumanController, Is.Not.Null, "the usual human controller");
                Assert.That(s.IsAttract, Is.False);
                Assert.That(sim.Players[0].Pos, Is.EqualTo(Vec2d.Zero));
                Assert.That(sim.Players[0].IsHuman, Is.True);
                Assert.That(sim.Players[0].Home, Is.True);

                SimConfig c = sim.Config;
                Assert.That(BonusLevelSession.TopSpeedOf(c), Is.EqualTo(Tuning.PawnSpeed), "the plain pawn speed");
                Assert.That(c.PawnSpeed, Is.EqualTo(Tuning.PawnSpeed));
                Assert.That(c.ArenaHalfSize, Is.EqualTo(BonusLevelRules.ArenaHalfSizeFor(Tuning.PawnSpeed)));
                Assert.That(c.ArenaHalfSize - c.ArenaMargin, Is.GreaterThan(Tuning.PawnSpeed * BonusLevelRules.Duration),
                    "the edge is out of reach in the level");
                Assert.That(c.ArenaBoundary, Is.Null, "a square, no country shape");
                Assert.That(sim.Grid.Size, Is.GreaterThan(0));
                Assert.That(sim.Grid.Size, Is.LessThanOrEqualTo(BonusLevelSession.GridCells), "coarse cells: a grid the size of a round");
                Assert.That(sim.Grid.CountOf(sim.Players[0].Id), Is.EqualTo(sim.Grid.ArenaCellCount), "the whole field is the human's");

                Assert.That(c.ConquestShare, Is.EqualTo(0.0), "conquest goal off");
                Assert.That(c.RoundDuration, Is.EqualTo(BonusLevelRules.Duration));
                Assert.That(c.BonusesEnabled, Is.False, "no field bonus");
                Assert.That(c.LassoEnabled, Is.False);
                Assert.That(c.BorderRide, Is.EqualTo(BorderRideRule.Off), "no border ride");
                Assert.That(c.PawnSpeedFactors, Is.Null);
                PlayerSkills skills = s.SkillsOf(0);
                Assert.That(skills.HasBoost || skills.HasShield || skills.HasBomb, Is.False);
                Assert.That(skills.MaxOwnSpeedFactor, Is.EqualTo(1.0), "no speed skill");
                Assert.That(c.HomeSpeedFactorOf(0), Is.EqualTo(1.0), "no Conduction");

                Assert.That(s.CountsForStats, Is.False);
                Assert.That(s.IsBonusLevel, Is.True);
                Assert.That(s.BonusLevelIndex, Is.EqualTo(0));
                Assert.That(s.AwaitingStart, Is.True, "waits at the ready gate");
                Assert.That(s.Runner.Paused, Is.True);
                Assert.That(s.StartBoostSeconds, Is.EqualTo(0));
                Assert.That(s.StartShieldSeconds, Is.EqualTo(0));
                Assert.That(s.Biome.HasValue, Is.False, "the current biome");
            }
            finally
            {
                s.Close();
            }
        }

        [Test]
        public void Create_LaysTheCoinFieldOfTheLevelSeed_SameIndexSameField()
        {
            GameSession a = BonusLevelSession.Create(3);
            GameSession again = BonusLevelSession.Create(3);
            GameSession other = BonusLevelSession.Create(4);
            GameSession negative = BonusLevelSession.Create(-2);
            try
            {
                CollectibleSpec[] expected = ExpectedField(3);
                IReadOnlyList<Collectible> items = a.Sim.Collectibles;
                int total = expected.Length;
                Assert.That(total, Is.GreaterThan(0));
                Assert.That(items.Count, Is.EqualTo(total));
                Assert.That(a.Sim.CollectiblesLeft, Is.EqualTo(total));
                Assert.That(a.BonusLevelIndex, Is.EqualTo(3));
                Assert.That(a.Sim.Config.Seed, Is.EqualTo(BonusLevelRules.LevelSeed(3)));
                double inside = a.Sim.Config.ArenaHalfSize - a.Sim.Config.ArenaMargin;
                for (int k = 0; k < total; k++)
                {
                    Assert.That(items[k].Kind, Is.EqualTo(CollectibleKind.Credit), "only coins, item " + k);
                    Assert.That(items[k].Kind, Is.EqualTo(expected[k].Kind), "item " + k);
                    Assert.That(items[k].Pos, Is.EqualTo(expected[k].Pos), "item " + k);
                    Assert.That(items[k].Pos, Is.EqualTo(again.Sim.Collectibles[k].Pos), "a retry shows the same field");
                    Assert.That(items[k].Taken, Is.False);
                    Assert.That(Math.Abs(items[k].Pos.X) < inside && Math.Abs(items[k].Pos.Y) < inside, Is.True, "inside the field, item " + k);
                }
                IReadOnlyList<Collectible> others = other.Sim.Collectibles;
                bool differs = others.Count != total;
                for (int k = 0; !differs && k < total; k++) differs |= items[k].Pos != others[k].Pos;
                Assert.That(differs, Is.True, "another index, another field");

                BonusHaul empty = BonusLevelSession.HaulOf(a);
                Assert.That(empty.LevelIndex, Is.EqualTo(3));
                Assert.That(empty.CoinsOnField, Is.EqualTo(total));
                Assert.That(empty.Coins, Is.EqualTo(0));
                Assert.That(empty.Complete, Is.False);
                Assert.That(BonusLevelSession.HaulOf(null).CoinsOnField, Is.EqualTo(0));
                Assert.That(negative.BonusLevelIndex, Is.EqualTo(0), "a negative index counts as 0");
                Assert.That(negative.Sim.Collectibles.Count, Is.EqualTo(ExpectedField(0).Length));
            }
            finally
            {
                a.Close();
                again.Close();
                other.Close();
                negative.Close();
            }
        }

        [Test]
        public void Create_TreeOn_StripsEverySpeedSkillAndTheFieldBonuses_KeepsTheOthers()
        {
            SkillProgress.TreeOn = true;
            Assume.That(PowerSettings.TreeActive(), Is.True, "no command line flag forces the global rules");
            Win("FR", "ES", "CH", "IT", "DE", "BE");   // 18 credits
            string[] ids = { "conduction", "bonus", "borderride", "arc", "inheritance-1", "killspeed" };   // rule v2.13: one level each
            int cost = ids.Sum(id => SkillTree.Find(id).Cost);
            int missing = Math.Max(0, cost - SkillProgress.Credits);
            BonusLevelProgress.SetCoins(missing * BonusLevelRules.CoinsPerCredit);
            for (int k = 0; k < missing; k++) Assert.That(BonusLevelProgress.Buy(BonusOffer.Credit), Is.True, "credit " + k);
            foreach (string id in ids) Assert.That(SkillProgress.Buy(SkillTree.Find(id)), Is.True, id);
            PlayerSkills owned = SkillProgress.HumanSkills();
            Assert.That(owned.HasConduction && owned.HasBorderRide && owned.HasKillSpeedBoost, Is.True, "precondition: the speed skills");
            Assert.That(owned.HasBoost && owned.HasShield && owned.HasBomb, Is.True, "precondition: the field bonuses");

            GameSession s = BonusLevelSession.Create(0);
            try
            {
                PlayerSkills skills = s.SkillsOf(0);
                Assert.That(skills.HasConduction, Is.False);
                Assert.That(skills.HomeSpeedFactor, Is.EqualTo(1.0));
                Assert.That(skills.HasKillSpeedBoost, Is.False);
                Assert.That(skills.HasBorderRide, Is.False);
                Assert.That(skills.MaxOwnSpeedFactor, Is.EqualTo(1.0));
                Assert.That(skills.HasBoost, Is.False);
                Assert.That(skills.HasShield, Is.False);
                Assert.That(skills.HasBomb, Is.False);
                Assert.That(skills.ContactScale, Is.EqualTo(owned.ContactScale), "a skill that does not move the pawn stays");
                Assert.That(skills.InheritanceShare, Is.EqualTo(owned.InheritanceShare));
                Assert.That(s.Sim.Config.BorderRide, Is.EqualTo(BorderRideRule.Off));
                Assert.That(s.Sim.Config.BonusesEnabled, Is.False, "nothing spawns");
                Assert.That(s.Sim.Config.ArenaHalfSize, Is.EqualTo(BonusLevelRules.ArenaHalfSizeFor(Tuning.PawnSpeed)));
                Assert.That(SkillProgress.HumanSkills().HasConduction, Is.True, "the purchases are untouched");
                Assert.That(SkillProgress.HumanSkills().HasBoost, Is.True, "the purchases are untouched");

                // A straight run of the whole level: the plain pawn speed, the edge never reached.
                s.Begin();
                Simulation sim = s.Sim;
                double inside = sim.Config.ArenaHalfSize - sim.Config.ArenaMargin;
                double farthest = 0.0;
                long guard = (long)sim.Config.TickRate * 40;
                while (!sim.Ended && sim.Tick < guard)
                {
                    s.HumanController.Desired = 0.0;
                    sim.Step();
                    Vec2d p = sim.Players[0].Pos;
                    farthest = Math.Max(farthest, Vec2d.Distance(Vec2d.Zero, p));
                    Assert.That(Math.Abs(p.X) < inside && Math.Abs(p.Y) < inside, Is.True, "never at the edge, t = " + sim.Time);
                    Assert.That(sim.Players[0].Home, Is.True, "always home at t = " + sim.Time);
                }
                Assert.That(sim.Ended, Is.True);
                Assert.That(farthest, Is.LessThanOrEqualTo(Tuning.PawnSpeed * BonusLevelRules.Duration + 1e-6), "no speed factor");
                Assert.That(farthest, Is.GreaterThan(0.8 * Tuning.PawnSpeed * BonusLevelRules.Duration), "it did run");
            }
            finally
            {
                s.Close();
            }
        }

        [Test]
        public void Create_TreeOff_ThePageSpeedPowersAreStripped_NoBonusNoLassoNoGoal()
        {
            SkillProgress.TreeOn = false;
            Assume.That(PowerSettings.TreeActive(), Is.False, "no command line flag forces the tree");
            bool conductionWas = PowerSettings.IsOn(PowerIds.Conduction);
            bool borderRideWas = PowerSettings.IsOn(PowerIds.BorderRide);
            bool boostWas = PowerSettings.IsOn(PowerIds.BoostBonus);
            try
            {
                PowerSettings.SetOn(PowerIds.Conduction, true);
                PowerSettings.SetOn(PowerIds.BorderRide, true);
                PowerSettings.SetOn(PowerIds.BoostBonus, true);
                ResolvedPowers page = PowerSettings.Resolve();
                Assume.That(page.Traits.Has(TraitId.Conduction), Is.True, "precondition: the page gives Conduction");

                GameSession s = BonusLevelSession.Create(1);
                try
                {
                    SimConfig c = s.Sim.Config;
                    Assert.That(s.SkillsKey, Is.Null, "the global rules of the page");
                    Assert.That(c.Traits.Has(TraitId.Conduction), Is.False, "Conduction stripped");
                    Assert.That(c.Traits.Has(TraitId.KillSpeedBoost), Is.False);
                    Assert.That(c.HomeSpeedFactorOf(0), Is.EqualTo(1.0));
                    Assert.That(s.SkillsOf(0).MaxOwnSpeedFactor, Is.EqualTo(1.0));
                    Assert.That(c.BorderRide, Is.EqualTo(BorderRideRule.Off), "border ride stripped");
                    Assert.That(c.BonusesEnabled, Is.False, "the Boost of the page stripped");
                    Assert.That(c.LassoEnabled, Is.False);
                    Assert.That(c.ConquestShare, Is.EqualTo(0.0));
                    Assert.That(c.ArenaHalfSize, Is.EqualTo(BonusLevelRules.ArenaHalfSizeFor(Tuning.PawnSpeed)));
                    Assert.That(c.RoundDuration, Is.EqualTo(BonusLevelRules.Duration));
                    Assert.That(s.Sim.Collectibles.Count, Is.EqualTo(ExpectedField(1).Length));
                }
                finally
                {
                    s.Close();
                }
            }
            finally
            {
                PowerSettings.SetOn(PowerIds.Conduction, conductionWas);
                PowerSettings.SetOn(PowerIds.BorderRide, borderRideWas);
                PowerSettings.SetOn(PowerIds.BoostBonus, boostWas);
            }
        }

        [Test]
        public void ScriptedRun_StaysHomeForThirtySeconds_TimeUp_HaulMatchesThePickups()
        {
            GameSession s = BonusLevelSession.Create(0);
            try
            {
                s.Begin();
                Assert.That(s.AwaitingStart, Is.False);
                Simulation sim = s.Sim;
                int total = sim.Collectibles.Count;
                int picked = 0;
                long guard = (long)sim.Config.TickRate * 40;
                while (!sim.Ended && sim.Tick < guard)
                {
                    s.HumanController.Desired = HeadingToNearestItem(sim);
                    sim.Step();
                    foreach (SimEvent e in sim.LastEvents)
                    {
                        Assert.That(e.Type, Is.Not.EqualTo(SimEventType.Exit), "never leaves home at t = " + sim.Time);
                        Assert.That(e.Type, Is.Not.EqualTo(SimEventType.Eliminated));
                        if (e.Type == SimEventType.CollectiblePicked)
                        {
                            picked++;
                            Assert.That(e.Other, Is.EqualTo((int)CollectibleKind.Credit), "only coins");
                        }
                    }
                    Assert.That(sim.Players[0].Home, Is.True, "always home at t = " + sim.Time);
                    Assert.That(sim.Players[0].Alive, Is.True);
                }
                Assert.That(sim.Ended, Is.True);
                Assert.That(sim.Result.Reason, Is.EqualTo(RoundEndReason.TimeUp));
                Assert.That(sim.Time, Is.EqualTo(BonusLevelRules.Duration));
                Assert.That(sim.Grid.CountOf(sim.Players[0].Id), Is.EqualTo(sim.Grid.ArenaCellCount), "the field stays the human's");
                Assert.That(picked, Is.GreaterThan(5), "the scripted route collects coins");
                Assert.That(sim.CollectiblesLeft, Is.EqualTo(total - picked));

                BonusHaul haul = BonusLevelSession.HaulOf(s);
                Assert.That(haul.LevelIndex, Is.EqualTo(0));
                Assert.That(haul.Coins, Is.EqualTo(picked));
                Assert.That(haul.CoinsOnField, Is.EqualTo(total));
                int taken = 0;
                foreach (Collectible c in sim.Collectibles)
                {
                    if (!c.Taken) continue;
                    Assert.That(c.TakenBy, Is.EqualTo(0));
                    taken++;
                }
                Assert.That(haul.Coins, Is.EqualTo(taken));
                Assert.That(haul.Complete, Is.EqualTo(picked == total));

                // The haul goes to the wallet.
                Win("FR", "ES");
                Assert.That(BonusLevelProgress.AddHaul(haul), Is.EqualTo(picked));
                Assert.That(BonusLevelProgress.Coins, Is.EqualTo(picked));
            }
            finally
            {
                s.Close();
            }
        }

        /// <summary>The heading from the head to the nearest item left (null when none: keep going).</summary>
        private static double? HeadingToNearestItem(Simulation sim)
        {
            Vec2d head = sim.Players[0].Pos;
            double best = double.PositiveInfinity;
            double? heading = null;
            foreach (Collectible c in sim.Collectibles)
            {
                if (c.Taken) continue;
                double d = Vec2d.Distance(head, c.Pos);
                if (d >= best) continue;
                best = d;
                heading = (c.Pos - head).Angle();
            }
            return heading;
        }

        // ------------------------------------------------------------------------------------------------------------
        // The stock: a country round only, never consumed by CreateRound.

        [Test]
        public void CountryRound_WithBoughtPacks_StartsBoostedAndShielded_TheStockIsNotConsumed()
        {
            Win("FR", "ES");
            BonusLevelProgress.SetCoins(BonusLevelRules.SpeedPackCoins + BonusLevelRules.ShieldPackCoins);
            Assert.That(BonusLevelProgress.Buy(BonusOffer.SpeedPack), Is.True);
            Assert.That(BonusLevelProgress.Buy(BonusOffer.ShieldPack), Is.True);
            int boostSeconds = BonusLevelRules.SpeedPackSeconds, shieldSeconds = BonusLevelRules.ShieldPackSeconds;
            GameSession round = GameSession.CreateRound(7UL, false, Country("FR"));
            try
            {
                Assert.That(round.CountsForStats, Is.True);
                Assert.That(round.IsBonusLevel, Is.False);
                Assert.That(round.StartBoostSeconds, Is.EqualTo(boostSeconds));
                Assert.That(round.StartShieldSeconds, Is.EqualTo(shieldSeconds));
                PlayerState human = round.Sim.Players[0];
                Assert.That(human.BoostEnd, Is.EqualTo((double)boostSeconds));
                Assert.That(human.ShieldEnd, Is.EqualTo((double)shieldSeconds));
                Assert.That(human.Boosted && human.Shielded, Is.True);
                for (int i = 1; i < round.Sim.Players.Count; i++)
                {
                    Assert.That(round.Sim.Players[i].Boosted, Is.False, "bots never get a stock (" + i + ")");
                    Assert.That(round.Sim.Players[i].Shielded, Is.False, "bots never get a stock (" + i + ")");
                }
                Assert.That(BonusLevelProgress.BoostStock, Is.EqualTo(boostSeconds), "GameDirector consumes it at the first Begin");
                Assert.That(BonusLevelProgress.ShieldStock, Is.EqualTo(shieldSeconds));

                // The first Step raises the started events of the stock at t = 0.
                round.Begin();
                round.Sim.Step();
                SimEvent boost = round.Sim.LastEvents.FirstOrDefault(e => e.Type == SimEventType.BoostStarted && e.Player == 0);
                SimEvent shield = round.Sim.LastEvents.FirstOrDefault(e => e.Type == SimEventType.ShieldStarted && e.Player == 0);
                Assert.That(boost, Is.Not.Null);
                Assert.That(boost.Time, Is.EqualTo(0.0));
                Assert.That(boost.Value, Is.EqualTo((double)boostSeconds));
                Assert.That(shield, Is.Not.Null);
                Assert.That(shield.Time, Is.EqualTo(0.0));
                Assert.That(shield.Other, Is.EqualTo(-1));
                Assert.That(shield.Value, Is.EqualTo((double)shieldSeconds));
                Assert.That(Hud.IsStartEffect(boost) && Hud.IsStartEffect(shield), Is.True);
            }
            finally
            {
                round.Close();
            }
        }

        [Test]
        public void CountryRound_FullBoostStock_NoShield_AndNoStockNoEffect()
        {
            Win("FR", "ES");
            BonusLevelProgress.SetStock(BonusLevelRules.BoostStockCap, 0);
            GameSession boostOnly = GameSession.CreateRound(8UL, false, Country("ES"));
            try
            {
                Assert.That(boostOnly.StartBoostSeconds, Is.EqualTo(BonusLevelRules.BoostStockCap));
                Assert.That(boostOnly.StartShieldSeconds, Is.EqualTo(0));
                Assert.That(boostOnly.Sim.Players[0].BoostEnd, Is.EqualTo((double)BonusLevelRules.BoostStockCap));
                Assert.That(boostOnly.Sim.Players[0].Shielded, Is.False);
            }
            finally
            {
                boostOnly.Close();
            }

            BonusLevelProgress.ConsumeStock();
            GameSession none = GameSession.CreateRound(9UL, false, Country("FR"));
            try
            {
                Assert.That(none.StartBoostSeconds, Is.EqualTo(0));
                Assert.That(none.StartShieldSeconds, Is.EqualTo(0));
                Assert.That(none.Sim.Players[0].Boosted, Is.False);
                Assert.That(none.Sim.Players[0].Shielded, Is.False);
            }
            finally
            {
                none.Close();
            }
        }

        [Test]
        public void SquareArenaAndBonusLevel_NeverGetTheStock()
        {
            Win("FR", "ES");
            BonusLevelProgress.SetStock(BonusLevelRules.BoostStockCap, BonusLevelRules.ShieldStockCap);

            GameSession square = GameSession.CreateRound(7UL, false);
            try
            {
                Assert.That(square.StartBoostSeconds, Is.EqualTo(0));
                Assert.That(square.StartShieldSeconds, Is.EqualTo(0));
                Assert.That(square.Sim.Players[0].Boosted, Is.False, "the square arena never gets the stock");
                Assert.That(square.Sim.Players[0].Shielded, Is.False);
            }
            finally
            {
                square.Close();
            }

            GameSession level = BonusLevelSession.Create(BonusLevelProgress.LevelIndexFor(EuropeProgress.Current.WonCount));
            try
            {
                Assert.That(level.BonusLevelIndex, Is.EqualTo(0));
                Assert.That(level.StartBoostSeconds, Is.EqualTo(0));
                Assert.That(level.StartShieldSeconds, Is.EqualTo(0));
                Assert.That(level.Sim.Players[0].Boosted, Is.False, "a bonus level never gets the stock");
                Assert.That(level.Sim.Players[0].Shielded, Is.False);
            }
            finally
            {
                level.Close();
            }
            Assert.That(BonusLevelProgress.BoostStock, Is.EqualTo(BonusLevelRules.BoostStockCap), "still waiting for a country round");
            Assert.That(BonusLevelProgress.ShieldStock, Is.EqualTo(BonusLevelRules.ShieldStockCap));
        }

        // ------------------------------------------------------------------------------------------------------------
        // Speed margin of a start boost (3c): no edit of PowerSettings needed.

        [Test]
        public void SpeedProductMargin_LargestTreeProductTimesBoost_StaysBelowMaxSpeedProduct()
        {
            // Rule v2.13 (evolving skills): every node at its safety stop (SkillTree.NoStop for a node without one since
            // 2026-12-04: none of those sets a speed, the speed nodes keep their stops).
            var every = new Dictionary<string, int>();
            foreach (SkillNode node in SkillTree.Nodes) every[node.Id] = node.MaxLevel;
            PlayerSkills full = SkillTree.Resolve(every);
            double boost = new SimConfig().BoostSpeedFactor;
            Assert.That(boost, Is.EqualTo(TraitDefaults.BoostSpeedFactor));
            // Rule v2.8: the away speed and Conduction (x3 each at their stop) never multiply: the larger counts.
            Assert.That(full.MaxOwnSpeedFactor, Is.EqualTo(3.0 * 2.5).Within(1e-9), "max(Conduction, away) x KillSpeedBoost (1 + 1.5)");
            Assert.That(full.MaxOwnSpeedFactor * boost, Is.LessThan(PowerSettings.MaxSpeedProduct),
                        "without the border ride the safety stops stay under the HeadGrace bound, Boost included");
            Assert.That(full.BorderRideFactor, Is.EqualTo(5.0).Within(1e-9));
            Assert.That(full.MaxOwnSpeedFactor * full.BorderRideFactor * boost, Is.GreaterThan(PowerSettings.MaxSpeedProduct),
                        "with the border ride on top the product needs CapSpeedFor (rule v2.13: the stops allow it)");

            // CapSpeedFor lowers the border ride of both (it counts the Boost only for HasBoost). The game lowers it again
            // for a player given a start boost without the Boost skill (GameSession.CapSpeedForStartBoost, same formula with
            // the Boost factor), so the Simulation accepts both with a full start boost.
            PlayerSkills noBoost = full.Clone();
            noBoost.BoostDuration = 0.0;
            noBoost.BoostSpawnInterval = 0.0;
            var lineup = new[] { noBoost, full.Clone() };
            new ResolvedPowers().CapSpeedFor(lineup);
            Assert.That(lineup[1].MaxOwnSpeedFactor * boost * lineup[1].BorderRideFactor, Is.LessThanOrEqualTo(PowerSettings.MaxSpeedProduct + 1e-9));
            Assert.That(lineup[1].BorderRideFactor, Is.GreaterThan(1.0), "it still owns the skill");
            Assert.That(lineup[0].MaxOwnSpeedFactor * lineup[0].BorderRideFactor, Is.LessThanOrEqualTo(PowerSettings.MaxSpeedProduct + 1e-9));
            double others = lineup[0].MaxOwnSpeedFactor * boost;
            if (others * lineup[0].BorderRideFactor > PowerSettings.MaxSpeedProduct)
                lineup[0].BorderRideFactor = Math.Max(1.0001, PowerSettings.MaxSpeedProduct / others);
            foreach (PlayerSkills skills in lineup)
            {
                var config = new SimConfig { TickRate = Tuning.TickRate, BorderRide = BorderRideRule.On, Skills = new[] { skills.Clone() } };
                var setup = new SimSetup
                {
                    PlayerCount = 1, StartPositions = new[] { Vec2d.Zero }, HumanIndex = 0,
                    StartBoostSeconds = new[] { (double)BonusLevelRules.BoostStockCap },
                };
                Simulation sim = null;
                Assert.DoesNotThrow(() => sim = new Simulation(config, new IController[] { new ExternalController() }, setup));
                Assert.That(sim.Players[0].BoostEnd, Is.EqualTo((double)BonusLevelRules.BoostStockCap));
            }
        }
    }
}
