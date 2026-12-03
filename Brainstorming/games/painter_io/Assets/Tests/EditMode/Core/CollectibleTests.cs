// Rule v2.6 (docs/BONUS_LEVEL_PLAN.md 3b): the collectible items of the bonus level and their end of tick sweep. Pure NUnit
// + PainterIO.Core, NUnit 3.5 features only.
//
// The runner (SimTestKit conventions): player 0 owns [-12, 0] x [-4, 4], starts at (-0.9375, 0.0625) heading East and runs
// East at 6 u/s; player 1 idles at (24, 24). The pickup distance is HeadRadius + CollectibleRadius = 1.05, so an item at
// (x, 0.0625) is touched when the head reaches x - 1.05, at t = (x - 1.05 + 0.9375) / 6.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using PainterIO.Core;
using static PainterIO.Tests.SimTestKit;
// Unity compiles the tests against a profile whose System.Diagnostics also has an EventLog: name ours explicitly.
using EventLog = PainterIO.Tests.SimTestKit.EventLog;

namespace PainterIO.Tests
{
    public sealed class CollectibleTests
    {
        private static double ContactTime(double x, double offset = 0.0)
        {
            double reach = Math.Sqrt(1.05 * 1.05 - offset * offset);
            return (x - reach + 0.9375) / 6.0;
        }

        private static Simulation Runner(int rate, CollectibleSpec[] items, out EventLog log, double roundDuration = 90.0,
                                         bool thirdPlayer = false)
        {
            var sb = new SimBuilder(rate);
            sb.Config.RoundDuration = roundDuration;
            sb.AddRect(-12, -4, 0, 4, V(-1 + H, H), East, Legs((East, 60)));
            sb.AddIdle(V(24, 24));
            if (thirdPlayer) sb.AddIdle(V(-24, 24));   // keeps the round going after player 0 dies
            sb.Collectibles = items;
            Simulation sim = sb.Build();
            log = new EventLog(sim);
            return sim;
        }

        private static CollectibleSpec Item(CollectibleKind kind, double x, double y) => new CollectibleSpec(kind, V(x, y));

        [Test]
        public void V26_Collectible_DefaultsAndEmptyRound()
        {
            Assert.AreEqual(Tuning.RingRadius, new SimConfig().CollectibleRadius);
            Assert.That(new SimConfig().CollectiblePickupRadius, Is.EqualTo(1.05).Within(1e-12));
            Simulation none = Runner(60, null, out _);
            Assert.AreEqual(0, none.Collectibles.Count);
            Assert.AreEqual(0, none.CollectiblesLeft);
            Assert.AreEqual(0, none.View.Collectibles.Count);
            Assert.AreEqual(0, none.View.CollectiblesLeft);
            Assert.Throws<ArgumentException>(() => Runner(60, new[] { Item((CollectibleKind)7, 6, H) }, out _));
            Assert.Throws<ArgumentException>(() => Runner(60, new[] { Item(CollectibleKind.Credit, double.NaN, H) }, out _));
        }

        [Test]
        public void V26_Collectible_PickedOnceAtTheContactInstant_SameAt30_60_144Hz()
        {
            CollectibleSpec[] items =
            {
                Item(CollectibleKind.Credit, 6, H),          // on the path
                Item(CollectibleKind.Shield, 6, H + 0.8),    // touched off-centre
                Item(CollectibleKind.Boost, 6, H + 2.0),     // out of reach
            };
            double t0 = ContactTime(6), t1 = ContactTime(6, 0.8);
            CrossRate("collectibles", rate =>
            {
                Simulation sim = Runner(rate, items, out _);
                Assert.AreEqual(3, sim.Collectibles.Count);
                Assert.AreEqual(3, sim.CollectiblesLeft);
                for (int k = 0; k < 3; k++)
                {
                    Collectible c = sim.Collectibles[k];
                    Assert.AreEqual(k, c.Index);
                    Assert.AreEqual(items[k].Kind, c.Kind);
                    Assert.AreEqual(items[k].Pos, c.Pos);
                    Assert.IsFalse(c.Taken);
                    Assert.IsTrue(double.IsNaN(c.TakenAt));
                    Assert.AreEqual(-1, c.TakenBy);
                }
                return sim;
            }, 2.0, (rate, sim, log) =>
            {
                List<SimEvent> picked = log.Of(SimEventType.CollectiblePicked);
                Assert.AreEqual(2, picked.Count, rate + " Hz: each item is picked once\n" + log.Dump());
                Assert.AreEqual(0, (int)picked[0].Value);
                Assert.AreEqual((int)CollectibleKind.Credit, picked[0].Other);
                Assert.AreEqual(0, picked[0].Player);
                AssertNear(items[0].Pos, picked[0].Point, 0.0, "item position");
                Assert.That(picked[0].Time, Is.EqualTo(t0).Within(1e-9), rate + " Hz: contact instant");
                Assert.AreEqual(1, (int)picked[1].Value);
                Assert.AreEqual((int)CollectibleKind.Shield, picked[1].Other);
                Assert.That(picked[1].Time, Is.EqualTo(t1).Within(1e-9), rate + " Hz: off-centre contact instant");

                Collectible c0 = sim.Collectibles[0];
                Assert.IsTrue(c0.Taken);
                Assert.AreEqual(picked[0].Time, c0.TakenAt);
                Assert.AreEqual(0, c0.TakenBy);
                Assert.IsTrue(sim.Collectibles[1].Taken);
                Assert.IsFalse(sim.Collectibles[2].Taken, "out of reach");
                Assert.AreEqual(1, sim.CollectiblesLeft);
                Assert.AreEqual(1, sim.View.CollectiblesLeft);
                Assert.AreSame(sim.Collectibles[0], sim.View.Collectibles[0]);
                // The pickup is raised at the end of the tick that contains the contact instant.
                int k = log.IndexOf(picked[0]);
                long tick = log.Ticks[k];
                Assert.That(t0, Is.GreaterThan((tick - 1) / (double)rate - 1e-12));
                Assert.That(t0, Is.LessThanOrEqualTo(tick / (double)rate + 1e-12));
            });
        }

        [Test]
        public void V26_TwoInOneTick_OrderedByInstantThenIndex()
        {
            // At 60 Hz the head moves 0.1 u per tick: items 0 and 1 are touched in the same tick (x = 4.95 and 4.90), item 1
            // first; items 2 and 3 sit symmetrically about the path (exact binary values), so they share one instant.
            CollectibleSpec[] items =
            {
                Item(CollectibleKind.Boost, 6.0, H),
                Item(CollectibleKind.Shield, 5.95, H),
                Item(CollectibleKind.Credit, 8.0, H - 0.25),
                Item(CollectibleKind.Boost, 8.0, H + 0.25),
            };
            Simulation sim = Runner(60, items, out EventLog log);
            RunUntilTime(sim, 2.0);
            List<SimEvent> picked = log.Of(SimEventType.CollectiblePicked);
            Assert.AreEqual(4, picked.Count, log.Dump());
            Assert.AreEqual(1, (int)picked[0].Value, "the earlier instant first");
            Assert.AreEqual(0, (int)picked[1].Value);
            Assert.AreEqual(2, (int)picked[2].Value, "same instant: item index order");
            Assert.AreEqual(3, (int)picked[3].Value);
            Assert.AreEqual(log.Ticks[log.IndexOf(picked[0])], log.Ticks[log.IndexOf(picked[1])], "one tick");
            Assert.AreEqual(log.Ticks[log.IndexOf(picked[2])], log.Ticks[log.IndexOf(picked[3])], "one tick");
            Assert.Less(picked[0].Time, picked[1].Time);
            Assert.AreEqual(picked[2].Time, picked[3].Time, "exact tie");
            Assert.That(picked[0].Time, Is.EqualTo(ContactTime(5.95)).Within(1e-9));
            Assert.That(picked[2].Time, Is.EqualTo(ContactTime(8.0, 0.25)).Within(1e-9));
            Assert.AreEqual(0, sim.CollectiblesLeft);
        }

        [Test]
        public void V26_DeadOrEndedPicksNothing()
        {
            CollectibleSpec[] items = { Item(CollectibleKind.Credit, 6, H) };

            // A dead head picks nothing (control: the same run without the kill picks the item).
            Simulation alive = Runner(60, items, out EventLog aliveLog, 90.0, true);
            RunUntilTime(alive, 2.0);
            Assert.AreEqual(1, aliveLog.Count(SimEventType.CollectiblePicked));
            Simulation dead = Runner(60, items, out EventLog deadLog, 90.0, true);
            RunUntilTime(dead, 0.5);
            dead.DebugForceCut(0, 1e9, -1);   // caught at the next tick start
            RunUntilTime(dead, 2.0);
            Assert.IsFalse(dead.Players[0].Alive);
            Assert.IsFalse(dead.Ended, "two players left: the round goes on");
            Assert.That(dead.Time, Is.EqualTo(2.0).Within(1e-9));
            Assert.AreEqual(0, deadLog.Count(SimEventType.CollectiblePicked));
            Assert.IsFalse(dead.Collectibles[0].Taken);
            Assert.AreEqual(1, dead.CollectiblesLeft);

            // The tick that ends the round picks nothing: the contact at 0.985 s lies in the last tick [59/60, 0.99]
            // (control: a longer round picks it at that instant).
            CollectibleSpec[] late = { Item(CollectibleKind.Credit, -0.9375 + 6.0 * 0.985 + 1.05, H) };
            Simulation longer = Runner(60, late, out EventLog longerLog, 1.2);
            RunUntilTime(longer, 1.2);
            Assert.That(longerLog.Single(SimEventType.CollectiblePicked).Time, Is.EqualTo(0.985).Within(1e-9));
            Simulation ending = Runner(60, late, out EventLog endingLog, 0.99);
            RunUntilTime(ending, 5.0);
            Assert.IsTrue(ending.Ended);
            Assert.AreEqual(RoundEndReason.TimeUp, ending.Result.Reason);
            for (int k = 0; k < 10; k++) ending.Step();
            Assert.AreEqual(0, endingLog.Count(SimEventType.CollectiblePicked), endingLog.Dump());
            Assert.IsFalse(ending.Collectibles[0].Taken);
        }

        [Test]
        public void V26_CollectiblesHashedOnlyWhenPresent()
        {
            Simulation none = Runner(60, null, out EventLog noneLog);
            Simulation empty = Runner(60, new CollectibleSpec[0], out EventLog emptyLog);
            Simulation offPath = Runner(60, new[] { Item(CollectibleKind.Credit, -20, 20) }, out _);
            Assert.AreEqual(none.StateHash(), empty.StateHash(), "an empty array is no collectible");
            Assert.AreNotEqual(none.StateHash(), offPath.StateHash(), "an item is part of the state");
            for (int k = 0; k < 8; k++)
            {
                RunUntilTime(none, 0.5 * (k + 1));
                RunUntilTime(empty, 0.5 * (k + 1));
                RunUntilTime(offPath, 0.5 * (k + 1));
                Assert.AreEqual(none.StateHash(), empty.StateHash());
                Assert.AreNotEqual(none.StateHash(), offPath.StateHash());
            }
            Assert.AreEqual(Describe(noneLog.All), Describe(emptyLog.All));

            // Same items, same run, same hash; the pickup changes it (the taken flag and instant are hashed).
            CollectibleSpec[] items = { Item(CollectibleKind.Shield, 6, H) };
            Simulation a = Runner(60, items, out EventLog aLog);
            Simulation b = Runner(60, items, out _);
            ulong before = 0;
            while (aLog.Count(SimEventType.CollectiblePicked) == 0)
            {
                Assert.Less(a.Tick, 600, "the item is picked within 10 s");
                before = a.StateHash();
                a.Step();
                b.Step();
                Assert.AreEqual(a.StateHash(), b.StateHash());
            }
            Assert.AreNotEqual(before, a.StateHash());
        }

        [Test]
        public void V26_NoCollectibles_NoStartEffects_EveryPinnedHashUnchanged()
        {
            // The seed 1 row of TraitsClassicTests with empty collectibles and zero start effects: the pinned hash of the
            // default rules. The rest of the suite runs without the feature and keeps every other pinned value.
            const ulong seed = 1UL;
            BotStyle[] styles = TraitTestKit.Lineup;
            var controllers = new IController[4];
            for (int i = 0; i < 4; i++)
                controllers[i] = new BotController(BotPersonality.Preset(styles[i]), seed * 7919UL + (ulong)i * 104729UL + 17UL);
            var config = new SimConfig { Seed = seed, TickRate = 60, LassoEnabled = true };
            var setup = new SimSetup
            {
                HumanIndex = -1, Collectibles = new CollectibleSpec[0], StartBoostSeconds = new double[4], StartShieldSeconds = new double[4],
            };
            var sim = new Simulation(config, controllers, setup);
            var log = new EventLog(sim);
            Assert.AreEqual(TraitsClassicTests.ClassicSeed1V18.ToString("X16"), TraitTestKit.RollingRoundHash(sim, 30, false).ToString("X16"));
            Assert.AreEqual(0, log.Count(SimEventType.CollectiblePicked));
            Assert.AreEqual(0, log.Count(SimEventType.BoostStarted));
            Assert.AreEqual(0, log.Count(SimEventType.ShieldStarted));
        }

        [Test]
        public void V27_OnePlayerFullDomain_FieldOutOfReach_NeverExits_TimeUpAt30s()
        {
            // The bonus level shape: one player at the centre of the arena of ArenaHalfSizeFor(PawnSpeed) it owns entirely,
            // conquest off, the coins of levels 0, 1 and 2 (Race, Hunt, Mixed; one per tick rate). The strong pilot steers from
            // coin to coin and is never anything but Home; a straight run goes the whole reach and never meets the border (no
            // hold, no slide: its end is exactly 180 u away).
            for (int r = 0; r < CrossRates.Length; r++)
            {
                int rate = CrossRates[r];
                CollectibleSpec[] items = CollectibleLayout.CoinFieldForLevel(r, BonusLevelRules.ReachFor(Tuning.PawnSpeed));
                Simulation sim = CollectibleLayoutTests.BonusRound(items, new CollectibleLayoutTests.GreedyCoinController(), 0.0, rate);
                var log = new EventLog(sim);
                Assert.AreEqual(3040, sim.Grid.Size);
                Assert.AreEqual(sim.Grid.ArenaCellCount, sim.Grid.CountOf(1));
                Assert.AreEqual(items.Length, sim.CollectiblesLeft);
                RunUntilTime(sim, 40.0, true, s => Assert.IsTrue(s.Players[0].Home, rate + " Hz: always home at t = " + s.Time));
                Assert.IsTrue(sim.Ended);
                Assert.AreEqual(RoundEndReason.TimeUp, sim.Result.Reason, rate + " Hz");
                Assert.AreEqual(30.0, sim.Result.EndTime);
                Assert.IsTrue(sim.Players[0].Alive);
                Assert.AreEqual(0, log.Count(SimEventType.Exit));
                Assert.AreEqual(0, log.Count(SimEventType.Eliminated));
                Assert.AreEqual(sim.Grid.ArenaCellCount, sim.Grid.CountOf(1), "the whole field stays the player's");
                int picked = log.Count(SimEventType.CollectiblePicked);
                Assert.Greater(picked, 40, rate + " Hz: the greedy route collects coins");
                Assert.AreEqual(items.Length - picked, sim.CollectiblesLeft);

                foreach (double heading in new[] { 0.0, Math.PI / 4.0, 2.0 })
                {
                    Simulation run = CollectibleLayoutTests.BonusRound(items, null, heading, rate);
                    RunUntilTime(run, 40.0, false);
                    Assert.AreEqual(RoundEndReason.TimeUp, run.Result.Reason);
                    Assert.That(run.Players[0].Pos.Length, Is.EqualTo(BonusLevelRules.ReachFor(Tuning.PawnSpeed)).Within(1e-6),
                                rate + " Hz, heading " + heading + ": a straight run never meets the border");
                    Assert.IsTrue(run.Players[0].Home);
                }
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Rule v2.7: the spatial index of the sweep.

        /// <summary>Switches the sim's sweep to the reference linear one (CollectibleField.LinearSweep, through reflection).</summary>
        private static void UseLinearSweep(Simulation sim)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            FieldInfo fieldInfo = typeof(Simulation).GetField("collectibleField", flags);
            Assert.IsNotNull(fieldInfo, "Simulation.collectibleField");
            object field = fieldInfo.GetValue(sim);
            Assert.IsNotNull(field, "the round has collectibles");
            PropertyInfo linear = field.GetType().GetProperty("LinearSweep", flags);
            Assert.IsNotNull(linear, "CollectibleField.LinearSweep");
            linear.SetValue(field, true);
            Assert.AreEqual(true, linear.GetValue(field));
        }

        /// <summary>
        /// A random field of n items over the default arena: uniform points, points on bucket edges (multiples of
        /// CollectibleField.BucketSize from the lowest item), coincident pairs, rows along the axes; plus, with far, two
        /// items very far away so the buckets widen.
        /// </summary>
        private static CollectibleSpec[] RandomField(ulong seed, int n, bool far)
        {
            var rng = new Rng(seed);
            var list = new List<CollectibleSpec>(n + 2);
            double low = -31.0;
            list.Add(new CollectibleSpec(CollectibleKind.Credit, V(low, low)));      // the lowest corner: bucket edges at low + 4 k
            while (list.Count < n)
            {
                int roll = rng.NextInt(10);
                Vec2d p;
                if (roll < 5) p = V(rng.Range(-30.0, 30.0), rng.Range(-30.0, 30.0));
                else if (roll < 7) p = V(low + 4.0 * (1 + rng.NextInt(14)), rng.Range(-30.0, 30.0));                       // on a column edge
                else if (roll < 8) p = V(low + 4.0 * (1 + rng.NextInt(14)), low + 4.0 * (1 + rng.NextInt(14)));             // on a corner
                else if (roll < 9 && list.Count > 1) p = list[rng.NextInt(list.Count)].Pos;                                 // coincident
                else p = V(rng.Range(-30.0, 30.0), 0.0625 + 0.125 * (rng.NextInt(9) - 4));                                 // rows
                list.Add(new CollectibleSpec((CollectibleKind)rng.NextInt(3), p));
            }
            if (far)
            {
                list.Add(new CollectibleSpec(CollectibleKind.Boost, V(-90000.0, 12.0)));
                list.Add(new CollectibleSpec(CollectibleKind.Shield, V(3.0, 75000.0)));
            }
            return list.ToArray();
        }

        private static Simulation BotRound(ulong seed, int rate, CollectibleSpec[] items)
        {
            BotStyle[] styles = TraitTestKit.Lineup;
            var controllers = new IController[4];
            for (int i = 0; i < 4; i++)
                controllers[i] = new BotController(BotPersonality.Preset(styles[i]), seed * 7919UL + (ulong)i * 104729UL + 17UL);
            var config = new SimConfig { Seed = seed, TickRate = rate, LassoEnabled = true, RoundDuration = 40.0 };
            return new Simulation(config, controllers, new SimSetup { HumanIndex = -1, Collectibles = items });
        }

        [Test]
        public void V27_SpatialIndex_SameResultsAsTheLinearSweep_RandomFields()
        {
            // Four bots run over thousands of items; the indexed sweep and the reference linear sweep must raise the same
            // pickups (item, player, instant bit for bit, order) in the same ticks, and keep the same hash.
            var cases = new (ulong seed, int rate, int n, bool far)[]
            {
                (1UL, 60, 3000, false), (2UL, 60, 6000, false), (3UL, 30, 2500, true), (4UL, 144, 2000, false), (5UL, 60, 40, true),
            };
            foreach (var c in cases)
            {
                string ctx = "seed " + c.seed + " at " + c.rate + " Hz, " + c.n + " items" + (c.far ? " + far" : "");
                CollectibleSpec[] items = RandomField(c.seed * 31UL + 7UL, c.n, c.far);
                Simulation indexed = BotRound(c.seed, c.rate, items);
                Simulation linear = BotRound(c.seed, c.rate, items);
                UseLinearSweep(linear);
                var indexedLog = new EventLog(indexed);
                var linearLog = new EventLog(linear);
                Assert.AreEqual(linear.StateHash(), indexed.StateHash(), ctx);
                int ticks = 0;
                while (!indexed.Ended || !linear.Ended)
                {
                    indexed.Step();
                    linear.Step();
                    Assert.AreEqual(linear.Tick, indexed.Tick, ctx);
                    Assert.AreEqual(linear.CollectiblesLeft, indexed.CollectiblesLeft, ctx + ": left at tick " + indexed.Tick);
                    if (++ticks % 15 == 0) Assert.AreEqual(linear.StateHash(), indexed.StateHash(), ctx + ": hash at tick " + indexed.Tick);
                    Assert.Less(ticks, 100000);
                }
                Assert.AreEqual(linear.StateHash(), indexed.StateHash(), ctx + ": final hash");
                List<SimEvent> a = linearLog.Of(SimEventType.CollectiblePicked), b = indexedLog.Of(SimEventType.CollectiblePicked);
                Assert.Greater(a.Count, c.n > 100 ? 30 : 0, ctx + ": the bots pick items up");
                Assert.AreEqual(a.Count, b.Count, ctx);
                for (int k = 0; k < a.Count; k++)
                {
                    Assert.AreEqual(a[k].Value, b[k].Value, ctx + ": item of pickup " + k);
                    Assert.AreEqual(a[k].Player, b[k].Player, ctx + ": picker of pickup " + k);
                    Assert.AreEqual(a[k].Other, b[k].Other, ctx + ": kind of pickup " + k);
                    Assert.AreEqual(a[k].Time, b[k].Time, ctx + ": instant of pickup " + k + " (bit for bit)");
                    Assert.AreEqual(linearLog.Ticks[linearLog.IndexOf(a[k])], indexedLog.Ticks[indexedLog.IndexOf(b[k])], ctx + ": tick of pickup " + k);
                }
                Assert.AreEqual(Describe(linearLog.All), Describe(indexedLog.All), ctx + ": every event");
            }
        }

        [Test]
        public void V27_BonusLevelShape_Timings()
        {
            // Measures (no hard limit) a bonus level shaped round in the dotnet loop: the coin field, the construction (grid of
            // ArenaHalfSizeFor(6), the whole arena owned through Domain, the index), and the ticks of 30 s with a weaving
            // head, with the indexed sweep and with the linear one.
            double reach = BonusLevelRules.ReachFor(Tuning.PawnSpeed);
            CollectibleSpec[] dense = RandomBonusField(15000, reach);
            // Warm the JIT: a field, a round of each kind, a few hundred ticks.
            CollectibleLayout.CoinFieldForLevel(7, reach);
            foreach (bool cellByCell in new[] { false, true })
            {
                Simulation warm = CollectibleLayoutTests.BonusRound(dense, new WeavingController(), 0.0, 60, cellByCell);
                for (int k = 0; k < 300; k++) warm.Step();
                UseLinearSweep(warm);
                for (int k = 0; k < 60; k++) warm.Step();
            }
            var watch = Stopwatch.StartNew();
            CollectibleSpec[] items = CollectibleLayout.CoinFieldForLevel(0, reach);
            double fieldMs = watch.Elapsed.TotalMilliseconds;

            var report = new StringBuilder();
            report.Append("coin field: ").Append(items.Length).Append(" coins in ").Append(fieldMs.ToString("F1", CultureInfo.InvariantCulture)).Append(" ms\n");
            var runs = new (string label, CollectibleSpec[] field, bool linear, bool cellByCell)[]
            {
                ("level field, INDEXED, FillArena", items, false, false),
                ("level field, INDEXED, Set per cell (v2.6 session code)", items, false, true),
                ("level field, LINEAR", items, true, false),
                ("15000 random items, INDEXED", dense, false, false),
                ("15000 random items, LINEAR", dense, true, false),
            };
            foreach (var run in runs)
            {
                bool linearSweep = run.linear;
                watch.Restart();
                var arena = new Arena(BonusLevelRules.ArenaHalfSizeFor(Tuning.PawnSpeed), Tuning.ArenaCornerRadius, Tuning.ArenaMargin);
                var grid = new OwnerGrid(arena, Tuning.CellSize);
                double gridMs = watch.Elapsed.TotalMilliseconds;
                watch.Restart();
                Simulation sim = CollectibleLayoutTests.BonusRound(run.field, new WeavingController(), 0.0, 60, run.cellByCell);
                double buildMs = watch.Elapsed.TotalMilliseconds;
                if (linearSweep) UseLinearSweep(sim);
                double total = 0.0, worst = 0.0;
                int ticks = 0;
                while (!sim.Ended)
                {
                    long t0 = Stopwatch.GetTimestamp();
                    sim.Step();
                    double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                    total += ms;
                    worst = Math.Max(worst, ms);
                    ticks++;
                }
                watch.Restart();
                sim.StateHash();
                double hashMs = watch.Elapsed.TotalMilliseconds;
                int picked = run.field.Length - sim.CollectiblesLeft;
                report.Append(run.label).Append(": ")
                      .Append("grid ").Append(grid.Size).Append("^2 alone ").Append(gridMs.ToString("F1", CultureInfo.InvariantCulture)).Append(" ms; ")
                      .Append("Simulation construction (grid + domain fill + index) ").Append(buildMs.ToString("F1", CultureInfo.InvariantCulture)).Append(" ms; ")
                      .Append(ticks).Append(" ticks, mean ").Append((total / ticks * 1000.0).ToString("F1", CultureInfo.InvariantCulture)).Append(" us, worst ")
                      .Append((worst * 1000.0).ToString("F1", CultureInfo.InvariantCulture)).Append(" us, total ")
                      .Append(total.ToString("F1", CultureInfo.InvariantCulture)).Append(" ms; ")
                      .Append(picked).Append(" picked; StateHash ").Append(hashMs.ToString("F1", CultureInfo.InvariantCulture)).Append(" ms\n");
                Assert.AreEqual(RoundEndReason.TimeUp, sim.Result.Reason);
            }
            TestContext.Progress.WriteLine(report.ToString());
        }

        /// <summary>n random coins over the disc of radius reach (the upper end of the expected field sizes).</summary>
        private static CollectibleSpec[] RandomBonusField(int n, double reach)
        {
            var rng = new Rng(0xC0FFEEUL);
            var items = new CollectibleSpec[n];
            for (int k = 0; k < n; k++)
            {
                double r = BonusLevelRules.StartClear + (reach - BonusLevelRules.StartClear) * Math.Sqrt(rng.NextDouble());
                double a = rng.Range(0.0, 2.0 * Math.PI);
                items[k] = new CollectibleSpec(CollectibleKind.Credit, V(r * Math.Cos(a), r * Math.Sin(a)));
            }
            return items;
        }

        /// <summary>A cheap weaving head: a heading that swings with time (the timing must not measure the controller).</summary>
        private sealed class WeavingController : IController
        {
            public double? DesiredHeading(SimView view, int playerIndex) => 1.2 * Math.Sin(0.9 * view.Time);
        }
    }
}
