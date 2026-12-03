// Rule v2.5 (docs/skills/SKILLS_CONTRACT.md section 9): the Bomb field bonus. Pure NUnit + PainterIO.Core, NUnit 3.5
// features only.
//
// The blast scenario (SimTestKit conventions: integer coordinates are cell edges, n + H is a cell-center line):
// A (0, the picker) owns [-12, 0] x [-4, 4], starts at (-0.9375, 0.0625) heading East: exit at x = 0 (t = 0.15625), the
// bomb lies at (6, 0.0625), the pickup distance is HeadRadius + BonusRadius = 1.05, so the head reaches it at x = 4.95,
// t = 0.98125 s (not a tick time at 30, 60 or 144 Hz). Radius 3: the disc spans [3, 9] around y = 0.0625.
// B (1), C (2) and D (3) leave their domains at x = 12 and run West; at the pickup their heads are at x = 8.175:
// B at y = 1.0625 (2.39 u from the bomb: a victim), C at y = 3.0625 (3.66 u: outside), D at y = -1.4375 (2.64 u, but
// shielded). E (4) owns [6.5, 11] x [-8, -2] and orbits at home around (9, -5.5), far from the blast: it loses the corner
// of its domain the disc covers.
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;
using static PainterIO.Tests.SimTestKit;

namespace PainterIO.Tests
{
    public sealed class BombBonusTests
    {
        private static readonly Vec2d BombPos = new Vec2d(6, H);
        private const double PickupTime = (4.95 + 0.9375) / 6.0;

        private static Simulation Blast(int rate, out EventLog log)
        {
            var sb = new SimBuilder(rate);
            sb.Config.BombBonus = new BonusSpec(true, 100.0, 0.0);
            sb.Config.BombRadius = 3.0;
            sb.AddRect(-12, -4, 0, 4, V(-1 + H, H), East, Legs((East, 60)));
            sb.AddRect(12, 0, 16, 2, V(14 + H, 1 + H), West, Legs((West, 60)));
            sb.AddRect(12, 2.5, 16, 5, V(14 + H, 3 + H), West, Legs((West, 60)));
            sb.AddRect(12, -2.5, 16, -0.5, V(14 + H, -1.5 + H), West, Legs((West, 60)));
            sb.AddRect(6.5, -8, 11, -2, V(10.5, -5.5), North, new HomeCirclerController(V(9, -5.5)));
            Simulation sim = sb.Build();
            sim.Players[3].ShieldEnd = 50.0;   // D is shielded for the whole scenario
            sim.DebugPlaceBonus(BonusType.Bomb, BombPos);
            log = new EventLog(sim);
            return sim;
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

        [Test]
        public void V25_Bomb_DisabledByDefault_AndSpawnsAtItsIntervalThenExpires()
        {
            Assert.IsFalse(new SimConfig().BombBonus.Enabled);
            var sb = new SimBuilder(60);
            sb.Config.Seed = 77;
            sb.Config.BombBonus = new BonusSpec(true, 2.0, 0.0);
            sb.Config.BonusLifetime = 3.0;
            sb.AddIdle(V(-24, -24));
            sb.AddIdle(V(24, 24));
            Simulation sim = sb.Build();
            var log = new EventLog(sim);

            RunUntilTime(sim, 1.9);
            Assert.AreEqual(0, log.Count(SimEventType.BonusSpawned), "nothing before the first interval");
            RunUntilTime(sim, 2.1);
            SimEvent spawned = log.Single(SimEventType.BonusSpawned);
            Assert.AreEqual((int)BonusType.Bomb, spawned.Other);
            Assert.That(spawned.Time, Is.EqualTo(2.0).Within(1.0 / 60.0 + 1e-9));
            Bonus bomb = sim.View.BonusOnField(BonusType.Bomb);
            Assert.IsNotNull(bomb);
            Assert.AreEqual(BonusType.Bomb, bomb.Type);
            Assert.IsNull(sim.View.BoostBonus);
            Assert.IsNull(sim.View.ShieldBonus);

            RunUntilTime(sim, 5.2);
            SimEvent expired = log.Single(SimEventType.BonusExpired);
            Assert.AreEqual((int)BonusType.Bomb, expired.Other);
            Assert.IsNull(sim.View.BonusOnField(BonusType.Bomb));
            RunUntilTime(sim, 7.2);
            Assert.AreEqual(2, log.Count(SimEventType.BonusSpawned), "the timer restarted at the expiry");
            Assert.AreEqual(0, log.Count(SimEventType.BombExploded));
        }

        [Test]
        public void V25_Bomb_KeepsItsDistanceFromEveryOtherBonus()
        {
            for (ulong seed = 1; seed <= 6; seed++)
            {
                var sb = new SimBuilder(60);
                sb.Config.Seed = seed;
                sb.Config.BoostBonus = new BonusSpec(true, 1.0, 3.0);
                sb.Config.ShieldBonus = new BonusSpec(true, 1.0, 3.0);
                sb.Config.BombBonus = new BonusSpec(true, 1.0, 0.0);
                sb.AddIdle(V(-24, -24));
                sb.AddIdle(V(24, 24));
                Simulation sim = sb.Build();
                RunUntilTime(sim, 1.1);
                Bonus a = sim.View.BonusOnField(BonusType.Boost);
                Bonus b = sim.View.BonusOnField(BonusType.Shield);
                Bonus c = sim.View.BonusOnField(BonusType.Bomb);
                Assert.IsNotNull(a);
                Assert.IsNotNull(b);
                Assert.IsNotNull(c);
                Assert.That(Vec2d.Distance(a.Pos, c.Pos), Is.GreaterThanOrEqualTo(2.0));
                Assert.That(Vec2d.Distance(b.Pos, c.Pos), Is.GreaterThanOrEqualTo(2.0));
                Assert.That(Vec2d.Distance(a.Pos, b.Pos), Is.GreaterThanOrEqualTo(2.0));
            }
        }

        [Test]
        public void V25_Bomb_PickupExplodes_VictimsAndCapture()
        {
            Simulation sim = Blast(60, out EventLog log);
            byte a = sim.Players[0].Id, e = sim.Players[4].Id;
            Assert.AreEqual(e, OwnerAt(sim, 7 + H, -2.5 + H), "E owns the corner of its domain under the disc");
            Assert.IsTrue(RunUntil(sim, s => log.Count(SimEventType.BombExploded) > 0, 2.0), "the bomb exploded");

            SimEvent picked = log.Single(SimEventType.BonusPicked, 0);
            SimEvent boom = log.Single(SimEventType.BombExploded, 0);
            Assert.AreEqual((int)BonusType.Bomb, picked.Other);
            Assert.AreEqual(log.IndexOf(picked) + 1, log.IndexOf(boom), "BombExploded right after BonusPicked");
            Assert.That(boom.Time, Is.EqualTo(PickupTime).Within(1e-6));
            AssertNear(BombPos, boom.Point, 1e-12, "bomb position");
            Assert.That(boom.Value, Is.EqualTo(3.0).Within(1e-12));
            Assert.IsNull(sim.View.BonusOnField(BonusType.Bomb), "the bomb left the field");
            Assert.That(sim.NextBonusTime(BonusType.Bomb), Is.EqualTo(boom.Time + 100.0).Within(1e-9));

            // Victims: B (inside) is eliminated by the bomb, C (outside) and D (shielded) survive, E is far.
            SimEvent dead = log.Single(SimEventType.Eliminated, 1);
            Assert.AreEqual(EliminationCause.Bomb, dead.Cause);
            Assert.AreEqual(0, dead.Other);
            Assert.Greater(log.IndexOf(dead), log.IndexOf(boom), "the eliminations follow BombExploded");
            Assert.IsFalse(sim.Players[1].Alive);
            Assert.AreEqual(EliminationCause.Bomb, sim.Players[1].Cause);
            Assert.IsTrue(sim.Players[2].Alive, "outside the radius");
            Assert.IsTrue(sim.Players[3].Alive, "shielded");
            Assert.IsTrue(sim.Players[4].Alive);
            Assert.AreEqual(1, sim.Players[0].Kills, "the picker counts the kill");

            // Capture: every disc cell (rim safe, not Void) is A's, E's corner included; beyond the radius E keeps its domain.
            OwnerGrid g = sim.Grid;
            for (int j = 0; j < g.Size; j++)
            {
                for (int i = 0; i < g.Size; i++)
                {
                    if (Vec2d.Distance(g.CellCenter(i, j), BombPos) <= 3.0)
                        Assert.AreEqual(a, g.Cells[g.Index(i, j)], "disc cell " + g.CellCenter(i, j));
                }
            }
            Assert.AreEqual(e, OwnerAt(sim, 7 + H, -3.5 + H), "beyond the radius");
            Assert.IsTrue(System.Array.BinarySearch(boom.Cells, CellIndex(g, 7 + H, -2.5 + H)) >= 0, "E's former cell is listed");
            Assert.IsTrue(System.Array.BinarySearch(boom.Cells, CellIndex(g, 6 + H, H)) >= 0);
            Assert.IsTrue(System.Array.BinarySearch(boom.Cells, CellIndex(g, -1 + H, H)) < 0, "A's own cells are not listed");
            for (int k = 1; k < boom.Cells.Length; k++) Assert.Less(boom.Cells[k - 1], boom.Cells[k], "ascending");
            Assert.AreEqual(1, Pieces(sim, 4), "E keeps one piece");

            // The picker was out on an uncut trail: home now, trail cleared, its domain one piece through the band.
            PlayerState p = sim.Players[0];
            Assert.IsTrue(p.Home);
            Assert.IsTrue(p.Trail.IsEmpty);
            Assert.IsNull(p.Spark);
            Assert.AreEqual(a, OwnerAt(sim, 1 + H, H), "band along the trail");
            Assert.AreEqual(a, OwnerAt(sim, 2 + H, H + 0.25), "band along the trail");
            Assert.IsTrue(System.Array.BinarySearch(boom.Cells, CellIndex(g, 1 + H, H)) >= 0, "band cells are listed");
            Assert.AreEqual(1, Pieces(sim, 0), "one domain");
            Assert.AreEqual(0, log.Count(SimEventType.Return, 0), "the bomb closes the excursion without a Return");
        }

        [Test]
        public void V25_Bomb_ChasedPicker_KeepsItsTrailAndTheChase()
        {
            var sb = new SimBuilder(60);
            sb.Config.BombBonus = new BonusSpec(true, 100.0, 0.0);
            sb.AddRect(-12, -4, 0, 4, V(-1 + H, H), East, Legs((East, 60)));
            // F comes up x = 1.0625 and touches A's trail (contact 0.63) at t = 0.81, then turns back South.
            double startY = (H - 0.63) - 6.0 * 0.81;
            int f = sb.AddRect(0, -7, 2.5, -5, V(1 + H, startY), North,
                               new HeadingScheduleController((0.0, North), (0.81 + 1.0 / 12.0, South)));
            sb.AddIdle(V(-24, 24));
            Simulation sim = sb.Build();
            sim.DebugPlaceBonus(BonusType.Bomb, BombPos);
            var log = new EventLog(sim);

            Assert.IsTrue(RunUntil(sim, s => log.Count(SimEventType.BombExploded) > 0, 2.0));
            SimEvent cut = log.Single(SimEventType.Cut, 0);
            Assert.AreEqual(f, cut.Other);
            SimEvent boom = log.Single(SimEventType.BombExploded, 0);
            Assert.Greater(boom.Time, cut.Time);
            PlayerState p = sim.Players[0];
            Assert.IsTrue(p.Alive);
            Assert.IsFalse(p.Home, "a chased picker stays out");
            Assert.IsFalse(p.Trail.IsEmpty, "and keeps its trail");
            Assert.IsNotNull(p.Spark, "and its spark");
            Assert.IsTrue(p.ExitWasCut);
            // No band; the disc lies apart from A's domain, so the single-domain rule severs it.
            SimEvent severed = null;
            foreach (SimEvent ev in log.Of(SimEventType.DomainSevered, 0))
            {
                if (log.IndexOf(ev) > log.IndexOf(boom)) severed = ev;
            }
            Assert.IsNotNull(severed, "the disc apart from the domain is severed");
            Assert.AreEqual(-1, severed.Other);
            Assert.AreEqual(OwnerGrid.Neutral, OwnerAt(sim, 6 + H, H));
            Assert.AreEqual(OwnerGrid.Neutral, OwnerAt(sim, 1 + H, H), "no band");
            Assert.AreEqual(1, Pieces(sim, 0));

            RunUntilTime(sim, 2.5);
            Assert.IsFalse(p.Alive, "the chase went on");
            Assert.AreEqual(EliminationCause.Spark, p.Cause);
            Assert.AreEqual(f, log.Single(SimEventType.Eliminated, 0).Other);
        }

        [Test]
        public void V25_Bomb_PerPlayerSkills_OnlyAPlayerWithTheSkillPicksItUp()
        {
            for (int run = 0; run < 2; run++)
            {
                bool runnerHasIt = run == 1;
                var runner = PlayerSkills.None;
                var idle = PlayerSkills.None;
                idle.BombRadius = 2.0;
                idle.BombSpawnInterval = 100.0;
                if (runnerHasIt)
                {
                    runner.BombRadius = 4.5;
                    runner.BombSpawnInterval = 100.0;
                }
                var sb = new SimBuilder(60);
                sb.Config.Skills = new[] { runner, idle };
                sb.AddRect(-12, -4, 0, 4, V(-1 + H, H), East, Legs((East, 60)));
                sb.AddIdle(V(-24, 24));
                Simulation sim = sb.Build();
                Assert.IsTrue(sim.Config.BombBonus.Enabled, "a player has the skill");
                sim.DebugPlaceBonus(BonusType.Bomb, BombPos);
                var log = new EventLog(sim);
                RunUntilTime(sim, 1.5);
                if (!runnerHasIt)
                {
                    Assert.AreEqual(0, log.Count(SimEventType.BonusPicked), "a head without the skill passes over the bomb");
                    Assert.AreEqual(0, log.Count(SimEventType.BombExploded));
                    Assert.IsNotNull(sim.View.BonusOnField(BonusType.Bomb));
                    Assert.IsFalse(sim.View.CanPickBonus(0, BonusType.Bomb));
                }
                else
                {
                    SimEvent boom = log.Single(SimEventType.BombExploded, 0);
                    Assert.That(boom.Value, Is.EqualTo(4.5).Within(1e-12), "the picker's own radius");
                    Assert.AreEqual(sim.Players[0].Id, OwnerAt(sim, 6 + H, 4 + H), "4 u from the bomb, inside 4.5");
                    Assert.AreNotEqual(sim.Players[0].Id, OwnerAt(sim, 6 + H, 5 + H), "beyond 4.5");
                }
            }
        }

        [Test]
        public void V25_Bomb_SameOutcomeAt30_60_144Hz()
        {
            int[] reference = null;
            CrossRate("bomb blast", rate => Blast(rate, out EventLog _), 1.3, (rate, sim, log) =>
            {
                SimEvent boom = log.Single(SimEventType.BombExploded, 0);
                Assert.That(boom.Time, Is.EqualTo(PickupTime).Within(1e-6), rate + " Hz");
                Assert.AreEqual(EliminationCause.Bomb, sim.Players[1].Cause, rate + " Hz");
                if (reference == null) reference = boom.Cells;
                else Assert.IsTrue(SameCells(reference, boom.Cells), rate + " Hz: same cells");
            });
        }

        [Test]
        public void V25_Bomb_RoundWithoutBombs_KeepsItsHash()
        {
            // A Boost + Shield round with the Bomb disabled: its spec values never reach the state (draw order and hash).
            ulong first = 0;
            for (int run = 0; run < 2; run++)
            {
                var sb = new SimBuilder(60);
                sb.Config.Seed = 9;
                sb.Config.BoostBonus = new BonusSpec(true, 1.5, 3.0);
                sb.Config.ShieldBonus = new BonusSpec(true, 2.5, 3.0);
                sb.Config.BonusLifetime = 2.0;
                if (run == 1)
                {
                    sb.Config.BombBonus = new BonusSpec(false, 1.0, 0.0);
                    sb.Config.BombRadius = 7.0;
                }
                sb.AddRect(-12, -4, 0, 4, V(-1 + H, H), East, Legs((East, 8), (North, 2), (West, 9)));
                sb.AddIdle(V(24, 24));
                Simulation sim = sb.Build();
                RunUntilTime(sim, 12.0);
                if (run == 0) first = sim.StateHash();
                else Assert.AreEqual(first, sim.StateHash());
            }
        }
    }
}
