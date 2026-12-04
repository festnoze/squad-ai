// Rule v2.9 (docs/CONTRACT.md section 38): continue after a rewarded ad, the Core revive. Pure NUnit + PainterIO.Core
// (no UnityEngine), NUnit 3.5 features only. Every test checks the invariants after every tick.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;
using static PainterIO.Tests.SimTestKit;

namespace PainterIO.Tests
{
    public class ReviveV29Tests
    {
        private const double Eps = 1e-7;

        // ------------------------------------------------------------------------------------------------------------
        // Helpers.

        private static int[] CellsOf(Simulation sim, int player)
        {
            var list = new List<int>();
            byte id = sim.Players[player].Id;
            byte[] cells = sim.Grid.Cells;
            for (int c = 0; c < cells.Length; c++)
            {
                if (cells[c] == id) list.Add(c);
            }
            return list.ToArray();
        }

        /// <summary>Number of 8-connected pieces of the player's cells.</summary>
        private static int Pieces(Simulation sim, int player)
        {
            OwnerGrid g = sim.Grid;
            byte id = sim.Players[player].Id;
            int size = g.Size;
            var seen = new bool[g.Cells.Length];
            var stack = new Stack<int>();
            int pieces = 0;
            for (int start = 0; start < g.Cells.Length; start++)
            {
                if (seen[start] || g.Cells[start] != id) continue;
                pieces++;
                seen[start] = true;
                stack.Push(start);
                while (stack.Count > 0)
                {
                    int c = stack.Pop();
                    int ci = c % size, cj = c / size;
                    for (int dj = -1; dj <= 1; dj++)
                    {
                        for (int di = -1; di <= 1; di++)
                        {
                            int i = ci + di, j = cj + dj;
                            if (i < 0 || j < 0 || i >= size || j >= size) continue;
                            int k = j * size + i;
                            if (seen[k] || g.Cells[k] != id) continue;
                            seen[k] = true;
                            stack.Push(k);
                        }
                    }
                }
            }
            return pieces;
        }

        private static bool[] Flag(int count, int player)
        {
            var flags = new bool[count];
            flags[player] = true;
            return flags;
        }

        /// <summary>
        /// The V28 cut scenario: the victim (0) owns [-6, 0] x [-3, 3] and runs East along y = 0.0625; the attacker (1) comes
        /// South along x = 7.0625 and touches the victim's trail at t = 2 (arc 7.0625); players 2 and 3 idle. Page mode
        /// (skills null): the victim gets a 1.8 spark and is caught at t = 2 + 4 / 4.8 + eps.
        /// </summary>
        private static Simulation CutScenario(int rate, PlayerSkills[] skills, bool revivable = true)
        {
            var b = new SimBuilder(rate);
            b.AddRect(-6, -3, 0, 3, V(-1 + H, H), East, new ConstantHeadingController(East));
            b.AddRect(5, 12, 9, 16, V(7 + H, 12.6925), South, new ConstantHeadingController(South));
            b.AddIdle(IdleCorners[2]);
            b.AddIdle(IdleCorners[3]);
            b.Config.Skills = skills;
            if (revivable) b.Revivable = Flag(4, 0);
            return b.Build();
        }

        /// <summary>
        /// The revive checks every death cause shares: the record is the domain before the death, Revive gives it back cell
        /// for cell, the player is alive, home, shielded for 3 s from now, with no trail or spark, its head on the deepest
        /// cell, and a second Revive does nothing.
        /// </summary>
        private static SimEvent ReviveAndCheck(Simulation sim, int player, int[] before, EventLog log)
        {
            Assert.IsFalse(sim.Players[player].Alive);
            CollectionAssert.AreEqual(before, sim.ReviveRecordOf(player), "the record is the domain just before the death");
            Assert.IsTrue(sim.CanRevive(player));
            double t = sim.Time;
            int logged = log.All.Count;
            Assert.IsTrue(sim.Revive(player, Simulation.DefaultReviveShieldSeconds));
            Assert.That(sim.LastEvents.Count, Is.GreaterThanOrEqualTo(2));
            SimEvent revived = sim.LastEvents[0];
            Assert.AreEqual(SimEventType.Revived, revived.Type);
            Assert.AreEqual(player, revived.Player);
            Assert.AreEqual(t, revived.Time);
            CollectionAssert.AreEqual(before, revived.Cells, "Revived.Cells = the restored cells");
            SimEvent shield = sim.LastEvents[1];
            Assert.AreEqual(SimEventType.ShieldStarted, shield.Type);
            Assert.AreEqual(player, shield.Player);
            Assert.AreEqual(-1, shield.Other);
            Assert.That(shield.Value, Is.EqualTo(t + 3.0).Within(1e-12));
            Assert.AreEqual(revived, log.All[logged], "the revive's events reach the EventRaised subscribers");

            CollectionAssert.AreEqual(before, CellsOf(sim, player), "the domain is back cell for cell");
            PlayerState p = sim.Players[player];
            Assert.IsTrue(p.Alive && p.Home);
            Assert.IsTrue(p.Trail.IsEmpty);
            Assert.IsNull(p.Spark);
            Assert.IsFalse(p.ExitWasCut);
            Assert.AreEqual(0, p.Pocket.Count);
            Assert.AreEqual(EliminationCause.None, p.Cause);
            Assert.IsTrue(double.IsNaN(p.EliminatedAt));
            Assert.AreEqual(1.0, p.SpeedMultiplier);
            Assert.IsTrue(p.Shielded);
            Assert.That(p.ShieldEnd, Is.EqualTo(t + 3.0).Within(1e-12));
            Assert.AreEqual(revived.Point, p.Pos);
            Assert.AreEqual(p.Pos, p.PrevPos);
            Assert.AreEqual(p.Id, sim.Grid.Cells[p.Cell], "the head stands on its own domain");
            Assert.That(Array.BinarySearch(before, p.Cell), Is.GreaterThanOrEqualTo(0));
            Assert.IsNull(sim.ReviveRecordOf(player), "the record is used up");
            Assert.IsFalse(sim.CanRevive(player));
            Assert.IsFalse(sim.Revive(player, 3.0), "a second revive does nothing");
            AssertInvariants(sim);
            return revived;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Every death cause.

        [Test]
        public void V29_SparkDeath_DomainBackCellForCell_DeepestCell_ShieldOfExactlyThreeSeconds()
        {
            Simulation sim = CutScenario(60, null);
            var log = new EventLog(sim);
            int[] before = CellsOf(sim, 0);
            Assert.AreEqual(48 * 48, before.Length);
            Assert.IsNull(sim.ReviveRecordOf(0), "nothing recorded while alive");
            Assert.IsFalse(sim.CanRevive(0));
            RunUntil(sim, s => !s.Players[0].Alive, 4.0);
            SimEvent death = log.Single(SimEventType.Eliminated, 0);
            Assert.AreEqual(EliminationCause.Spark, death.Cause);
            Assert.AreEqual(0, sim.Grid.CountOf(1), "freed by the elimination");

            SimEvent revived = ReviveAndCheck(sim, 0, before, log);
            // The deepest cell of the 48 x 48 square: local (23, 23), the lowest index of the four centre cells.
            AssertNear(V(-3 - H, -H), revived.Point, 1e-12, "deepest cell");
            double t = revived.Time;
            Assert.IsTrue(RunUntil(sim, s => log.Count(SimEventType.ShieldEnded, 0) > 0, t + 3.5));
            Assert.That(log.Single(SimEventType.ShieldEnded, 0).Time, Is.EqualTo(t + 3.0).Within(1e-9), "the field Shield end, exact");
        }

        [Test]
        public void V29_TrailCutDeath_WithoutTheSparkSkill()
        {
            var skills = new[] { new PlayerSkills(), new PlayerSkills { SparkSpeedFactor = 1.8 }, new PlayerSkills(), new PlayerSkills() };
            Simulation sim = CutScenario(60, skills);
            var log = new EventLog(sim);
            int[] before = CellsOf(sim, 0);
            RunUntil(sim, s => !s.Players[0].Alive, 2.5);
            Assert.AreEqual(EliminationCause.TrailCut, log.Single(SimEventType.Eliminated, 0).Cause);
            ReviveAndCheck(sim, 0, before, log);
        }

        [Test]
        public void V29_BombDeath()
        {
            var sb = new SimBuilder(60);
            sb.Config.BombBonus = new BonusSpec(true, 100.0, 0.0);
            sb.Config.BombRadius = 3.0;
            sb.AddRect(-12, -4, 0, 4, V(-1 + H, H), East, Legs((East, 60)));
            sb.AddRect(12, 0, 16, 2, V(14 + H, 1 + H), West, Legs((West, 60)));
            sb.AddIdle(IdleCorners[0]);
            sb.Revivable = Flag(3, 1);
            Simulation sim = sb.Build();
            sim.DebugPlaceBonus(BonusType.Bomb, new Vec2d(6, H));
            var log = new EventLog(sim);
            int[] before = CellsOf(sim, 1);
            RunUntil(sim, s => !s.Players[1].Alive, 2.0);
            Assert.AreEqual(EliminationCause.Bomb, log.Single(SimEventType.Eliminated, 1).Cause);
            ReviveAndCheck(sim, 1, before, log);
        }

        [Test]
        public void V29_DomainLostDeath_TheCapturerGivesItBack_AndTheEndedRoundReopens()
        {
            // RulesTests R9: A (0) returns at t = 2.0925 / 6 around B's whole domain [6, 9] x [-3, 3]; B (1) is eliminated
            // (DomainLost) and, with two players, the round ends (LastSurvivor) in that very group.
            var b = new SimBuilder(60);
            b.AddRect(-8, -8, 0, 8, V(-4, H), West, new ConstantHeadingController(West));
            b.AddRect(6, -3, 9, 3, V(7 + H, -2.4375), North, new ConstantHeadingController(North));
            b.Revivable = Flag(2, 1);
            Simulation sim = b.Build();
            sim.DebugSetTrail(0, new[] { V(0, 6 + H), V(10 + H, 6 + H), V(10 + H, -6 + H), V(2.0925, -6 + H) });
            var log = new EventLog(sim);
            int[] before = CellsOf(sim, 1);
            Assert.AreEqual(24 * 48, before.Length);
            RunUntilTime(sim, 0.45);
            SimEvent death = log.Single(SimEventType.Eliminated, 1);
            Assert.AreEqual(EliminationCause.DomainLost, death.Cause);
            Assert.IsTrue(sim.Ended);
            Assert.AreEqual(RoundEndReason.LastSurvivor, sim.Result.Reason);
            int aBefore = sim.Grid.CountOf(1);

            ReviveAndCheck(sim, 1, before, log);
            Assert.IsFalse(sim.Ended, "the round the death had ended is open again");
            Assert.IsNull(sim.Result);
            Assert.AreEqual(aBefore - before.Length, sim.Grid.CountOf(1), "the capturer gave back exactly the restored cells");
            Assert.AreEqual(1, Pieces(sim, 0), "the capturer's domain is still one piece");
            Assert.That(sim.RankOf(1), Is.GreaterThan(0), "a provisional rank again");
            long tick = sim.Tick;
            StepN(sim, 30);
            Assert.AreEqual(tick + 30, sim.Tick, "the round goes on");
        }

        [Test]
        public void V29_SelfCrossDeath()
        {
            var b = new SimBuilder(60);
            b.Config.SelfCrossAllowed = false;
            b.AddRect(-12, -4, 0, 4, V(-1 + H, H), East, Legs((East, 4), (North, 2), (West, 2), (South, 4), (East, 10)));
            b.AddIdle(IdleCorners[0]);
            b.AddIdle(IdleCorners[1]);
            b.Revivable = Flag(3, 0);
            Simulation sim = b.Build();
            var log = new EventLog(sim);
            int[] before = CellsOf(sim, 0);
            RunUntil(sim, s => !s.Players[0].Alive, 3.0);
            Assert.AreEqual(EliminationCause.SelfCross, log.Single(SimEventType.Eliminated, 0).Cause);
            ReviveAndCheck(sim, 0, before, log);
        }

        [Test]
        public void V29_KillInheritance_TheKillerGivesBackTheInheritedDomain_AndKeepsItsBand()
        {
            var killer = new PlayerSkills { SparkSpeedFactor = 1.8, InheritanceShare = 1.0 };
            var skills = new[] { new PlayerSkills(), killer, new PlayerSkills(), new PlayerSkills() };
            Simulation sim = CutScenario(60, skills);
            var log = new EventLog(sim);
            int[] before = CellsOf(sim, 0);
            RunUntil(sim, s => !s.Players[0].Alive, 2.5);
            Assert.AreEqual(1, log.Count(SimEventType.DomainInherited, 1));
            Assert.AreEqual(2, OwnerAt(sim, -3, 0), "inherited");
            ReviveAndCheck(sim, 0, before, log);
            Assert.AreEqual(1, OwnerAt(sim, -3, 0), "given back");
            Assert.AreEqual(2, OwnerAt(sim, 3 + H, H), "the killer keeps its bridge band outside the restored domain");
            Assert.AreEqual(1, Pieces(sim, 1), "the killer keeps one domain");
        }

        // ------------------------------------------------------------------------------------------------------------
        // The rivals around the restored domain.

        /// <summary>
        /// H (0) owns [-6, 0] x [-3, 3] and circles at home; R (1) owns [-12, -6] x [-3, 3] (left of H, touching it);
        /// player 2 idles. H is killed at t = 0.5 (a forced spark of player 2, far away). Then the test hands H's old cells
        /// to R (as a capture would), so R holds them when H is revived.
        /// </summary>
        private static Simulation RivalScenario(IController rival, out int[] before, out EventLog log, double paintAt = 0.6)
        {
            var b = new SimBuilder(60);
            b.AddRect(-6, -3, 0, 3, V(-3, H), East, new HomeCirclerController(V(-3, H)));
            b.AddRect(-12, -3, -6, 3, V(-7, H), West, rival);
            b.AddIdle(IdleCorners[2]);
            b.Revivable = Flag(3, 0);
            Simulation sim = b.Build();
            int[] domain = CellsOf(sim, 0);
            before = domain;
            KillTestKit.ForceKillAt(sim, 0.5, 0, 2, V(10, 20));
            bool painted = false;
            sim.BeforeTick += s =>
            {
                if (painted || s.Time < paintAt - 1e-9) return;
                painted = true;
                int[] record = s.ReviveRecordOf(0);
                Assert.IsNotNull(record, "H died at 0.5");
                byte r = s.Players[1].Id;
                foreach (int c in record) s.Grid.Set(c, r);
            };
            log = new EventLog(sim);
            return sim;
        }

        [Test]
        public void V29_ARivalCutInTwoByTheRestorationKeepsThePieceOfItsHead()
        {
            // R circles at home on its left part; a strip of its own at the far right of H's old domain makes R three
            // parts once H's cells go back: the left one (its head) stays, the right strip turns neutral.
            Simulation sim = RivalScenario(new HomeCirclerController(V(-9, H)), out int[] before, out EventLog log);
            bool strip = false;
            sim.BeforeTick += s =>
            {
                if (strip || s.Time < 0.7 - 1e-9) return;
                strip = true;
                FillRect(s.Grid, s.Players[1].Id, 0, -3, 1, 3);   // R owns [0, 1] x [-3, 3] too, joined through H's old cells
            };
            RunUntilTime(sim, 1.0);
            Assert.IsFalse(sim.Players[0].Alive);
            Assert.AreEqual(1, Pieces(sim, 1), "R is one domain through H's old cells");
            int left = RectCellCount(sim.Grid, -12, -3, -6, 3);
            int stripCells = RectCellCount(sim.Grid, 0, -3, 1, 3);

            ReviveAndCheck(sim, 0, before, log);
            SimEvent severed = log.Single(SimEventType.DomainSevered, 1);
            Assert.AreEqual(0, severed.Other, "Other = the revived player");
            Assert.AreEqual(-1, severed.Recipient, "never given to the revived player");
            Assert.AreEqual(stripCells, severed.Cells.Length);
            Assert.AreEqual(left, sim.Grid.CountOf(2), "R keeps the piece of its head");
            Assert.AreEqual(OwnerGrid.Neutral, OwnerAt(sim, 0.5, 0), "the strip turned neutral");
            Assert.AreEqual(1, Pieces(sim, 1));
            Assert.IsTrue(sim.Players[1].Alive && sim.Players[1].Home);
        }

        [Test]
        public void V29_AHomeRivalStandingOnTheRestoredDomainExitsAtItsHead()
        {
            // R walks West inside its domain, then East from t = 0.5: it enters H's old cells (its own since 0.6) at
            // x = -6 and stands at x = -4 when H is revived at t = 1.5.
            var rival = new HeadingScheduleController((0.0, West), (0.5, East));
            Simulation sim = RivalScenario(rival, out int[] before, out EventLog log);
            RunUntilTime(sim, 1.5);
            Assert.IsTrue(sim.Players[1].Home, "R is home on H's old cells");
            Assert.That(sim.Players[1].Pos.X, Is.EqualTo(-4.0).Within(1e-9));
            ReviveAndCheck(sim, 0, before, log);
            SimEvent stolen = log.Single(SimEventType.DomainStolen, 1);
            Assert.AreEqual(0, stolen.Other);
            Assert.AreEqual(sim.Players[1].Pos, stolen.Point);
            Assert.AreEqual(log.IndexOf(stolen) + 1, log.IndexOf(log.Single(SimEventType.Exit, 1)));
            Assert.IsFalse(sim.Players[1].Home, "R now trails over H's domain");
            StepN(sim, 30);   // a foreign domain, as in normal play
            Assert.IsTrue(sim.Players[1].Alive);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Repeated deaths, the cases that cannot revive, the hash, the tick rates.

        [Test]
        public void V29_UnlimitedDeathsAndRevives()
        {
            var b = new SimBuilder(60);
            b.AddRect(-6, -3, 0, 3, V(-3, H), East, new HomeCirclerController(V(-3, H)));
            b.AddIdle(IdleCorners[1]);
            b.AddIdle(IdleCorners[2]);
            b.Revivable = Flag(3, 0);
            Simulation sim = b.Build();
            var log = new EventLog(sim);
            int[] before = CellsOf(sim, 0);
            for (int round = 0; round < 3; round++)
            {
                double at = 0.5 + 4.0 * round;   // after the 3 s shield of the previous revive (a shielded trail cannot be cut)
                bool done = false;
                sim.BeforeTick += s =>
                {
                    if (done || s.Time < at - 1e-9) return;
                    done = true;
                    s.DebugSetTrail(0, new[] { V(10, 20), V(12, 20) });
                    s.DebugForceCut(0, 3.0, 1);
                };
                RunUntil(sim, s => !s.Players[0].Alive, at + 0.5);
                ReviveAndCheck(sim, 0, before, log);
                RunUntilTime(sim, at + 1.0);
            }
            Assert.AreEqual(3, sim.Players[1].Kills, "each death is a kill of its own");
            Assert.AreEqual(3, log.Count(SimEventType.Revived, 0));
        }

        [Test]
        public void V29_CasesThatCannotRevive()
        {
            // Not flagged: nothing recorded, nothing revived.
            Simulation plain = CutScenario(60, null, false);
            RunUntil(plain, s => !s.Players[0].Alive, 4.0);
            Assert.IsFalse(plain.IsRevivable(0));
            Assert.IsNull(plain.ReviveRecordOf(0));
            Assert.IsFalse(plain.CanRevive(0));
            Assert.IsFalse(plain.Revive(0, 3.0));
            Assert.Throws<ArgumentException>(() => plain.Revive(0, -1.0));
            Assert.Throws<ArgumentException>(() => plain.Revive(0, double.NaN));

            // Alive, or another player.
            Simulation live = CutScenario(60, null);
            Assert.IsFalse(live.CanRevive(0), "alive");
            Assert.IsFalse(live.CanRevive(1), "not flagged");
            Assert.IsFalse(live.CanRevive(7), "out of range");

            // The round ended at time up after the death: the clock is at its end.
            var b = new SimBuilder(60);
            b.Config.RoundDuration = 3.5;
            b.AddRect(-6, -3, 0, 3, V(-1 + H, H), East, new ConstantHeadingController(East));
            b.AddRect(5, 12, 9, 16, V(7 + H, 12.6925), South, new ConstantHeadingController(South));
            b.AddIdle(IdleCorners[2]);
            b.AddIdle(IdleCorners[3]);
            b.Revivable = Flag(4, 0);
            Simulation shortRound = b.Build();
            RunUntilTime(shortRound, 3.0);
            Assert.IsTrue(shortRound.CanRevive(0), "dead at 2.83, the round still runs");
            RunUntilTime(shortRound, 4.0);
            Assert.IsTrue(shortRound.Ended);
            Assert.AreEqual(RoundEndReason.TimeUp, shortRound.Result.Reason);
            Assert.IsFalse(shortRound.CanRevive(0), "a round over at time up is not re-opened");
            Assert.IsFalse(shortRound.Revive(0, 3.0));

            // A later death ended the round: not the revivable player's elimination.
            var c = new SimBuilder(60);
            c.AddRect(-6, -3, 0, 3, V(-3, H), East, new HomeCirclerController(V(-3, H)));
            c.AddIdle(IdleCorners[1]);
            c.AddIdle(IdleCorners[2]);
            c.Revivable = Flag(3, 0);
            Simulation later = c.Build();
            KillTestKit.ForceKillAt(later, 0.5, 0, 1, V(10, 20));
            KillTestKit.ForceKillAt(later, 1.0, 2, 1, V(-10, -20));
            RunUntilTime(later, 1.5);
            Assert.IsTrue(later.Ended);
            Assert.AreEqual(RoundEndReason.LastSurvivor, later.Result.Reason);
            Assert.IsFalse(later.CanRevive(0), "the round ended at 1.0 by another death");
        }

        [Test]
        public void V29_HashesAreBitIdenticalWithoutTheFlag()
        {
            Func<bool[], Simulation> build = flags =>
            {
                var b = new SimBuilder(60);
                b.AddRect(-6, -3, 0, 3, V(-1 + H, H), East, new ConstantHeadingController(East));
                b.AddRect(5, 12, 9, 16, V(7 + H, 12.6925), South, new ConstantHeadingController(South));
                b.AddIdle(IdleCorners[2]);
                b.AddIdle(IdleCorners[3]);
                b.Revivable = flags;
                return b.Build();
            };
            Simulation none = build(null), allOff = build(new bool[4]), shortArray = build(new bool[1]);
            Simulation flagged = build(Flag(4, 0)), otherFlagged = build(Flag(4, 2));
            for (int k = 0; k < 4 * 60; k++)
            {
                none.Step();
                allOff.Step();
                shortArray.Step();
                flagged.Step();
                otherFlagged.Step();
                ulong h = none.StateHash();
                Assert.AreEqual(h, allOff.StateHash(), "all false, tick " + k);
                Assert.AreEqual(h, shortArray.StateHash(), "a short array, tick " + k);
                Assert.AreEqual(h, otherFlagged.StateHash(), "a flagged player that never dies, tick " + k);
                if (flagged.Players[0].Alive) Assert.AreEqual(h, flagged.StateHash(), "no record yet, tick " + k);
                else Assert.AreNotEqual(h, flagged.StateHash(), "the record is hashed, tick " + k);
            }
            Assert.IsFalse(flagged.Players[0].Alive, "the victim died in the run");
        }

        [Test]
        public void V29_TheSameReviveAtEveryTickRate()
        {
            CrossRate("V29 revive", rate =>
            {
                Simulation sim = CutScenario(rate, null);
                bool done = false;
                sim.BeforeTick += s =>
                {
                    if (done || s.Time < 3.5 - 1e-9) return;
                    done = true;
                    Assert.IsTrue(s.Revive(0, 3.0));
                };
                return sim;
            }, 7.0, (rate, sim, log) =>
            {
                SimEvent revived = log.Single(SimEventType.Revived, 0);
                Assert.That(revived.Time, Is.EqualTo(3.5).Within(1e-9));
                Assert.That(log.First(SimEventType.ShieldEnded, 0).Time, Is.EqualTo(6.5).Within(1e-9));
                Assert.IsTrue(sim.Players[0].Alive);
            });
        }
    }
}
