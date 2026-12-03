// Rule v2.7 (docs/BONUS_LEVEL_PLAN.md section 9, designer revision of 2026-12-03): the coin fields of the bonus level, built on
// gameplay structures (BonusLevelKind Race, Hunt, Mixed), and the pilots that tune their economy. Pure NUnit +
// PainterIO.Core, NUnit 3.5 features only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using NUnit.Framework;
using PainterIO.Core;

namespace PainterIO.Tests
{
    public sealed class CollectibleLayoutTests
    {
        private static readonly double Reach = BonusLevelRules.ReachFor(Tuning.PawnSpeed);

        private static readonly BonusLevelKind[] Kinds = { BonusLevelKind.Race, BonusLevelKind.Hunt, BonusLevelKind.Mixed };

        /// <summary>The level index of the n-th level (from 0) of that kind.</summary>
        private static int LevelOfKind(BonusLevelKind kind, int n)
        {
            for (int level = 0, seen = 0; ; level++)
            {
                if (BonusLevelRules.KindOf(level) != kind) continue;
                if (seen++ == n) return level;
            }
        }

        /// <summary>
        /// The strong pilot: steers to the coin still on the field with the lowest cost, distance + BehindPenalty x (1 - cos
        /// of the angle between its heading and the coin) / 2, so it follows a line forward instead of turning back for a
        /// straggler, and walks breadcrumbs and caches like the nearest-coin greedy. Keeps its heading once the field is empty.
        /// </summary>
        internal sealed class GreedyCoinController : IController
        {
            public const double BehindPenalty = 4.0;

            public double? DesiredHeading(SimView view, int playerIndex)
            {
                PlayerState me = view.Player(playerIndex);
                Vec2d pos = me.Pos;
                Vec2d facing = new Vec2d(Math.Cos(me.Heading), Math.Sin(me.Heading));
                IReadOnlyList<Collectible> items = view.Collectibles;
                double best = double.PositiveInfinity;
                Vec2d target = pos;
                for (int k = 0; k < items.Count; k++)
                {
                    Collectible c = items[k];
                    if (c.Taken) continue;
                    Vec2d d = c.Pos - pos;
                    double len = d.Length;
                    if (len > 40.0) continue;
                    double cos = len > 0.0 ? Vec2d.Dot(d, facing) / len : 1.0;
                    double cost = len + BehindPenalty * 0.5 * (1.0 - cos);
                    if (cost < best)
                    {
                        best = cost;
                        target = c.Pos;
                    }
                }
                if (double.IsPositiveInfinity(best))
                {
                    // Nothing within 40 u: the nearest coin anywhere.
                    for (int k = 0; k < items.Count; k++)
                    {
                        if (items[k].Taken) continue;
                        double d2 = (items[k].Pos - pos).LengthSq;
                        if (d2 < best)
                        {
                            best = d2;
                            target = items[k].Pos;
                        }
                    }
                }
                if (double.IsPositiveInfinity(best)) return null;
                return (target - pos).Angle();
            }
        }

        /// <summary>
        /// A bonus level shaped round (what BonusLevelSession builds): one player at (0, 0) heading 'heading', owning every
        /// arena cell of a rounded square of ArenaHalfSizeFor(PawnSpeed), conquest off, no lasso, no bonus, Duration long,
        /// with the given items. The domain is filled with OwnerGrid.FillArena, or cell by cell with Set when cellByCell (what
        /// the v2.6 BonusLevelSession does).
        /// </summary>
        internal static Simulation BonusRound(CollectibleSpec[] items, IController controller, double heading = 0.0, int rate = 60,
                                              bool cellByCell = false)
        {
            var config = new SimConfig
            {
                TickRate = rate, ArenaHalfSize = BonusLevelRules.ArenaHalfSizeFor(Tuning.PawnSpeed), ArenaCornerRadius = Tuning.ArenaCornerRadius,
                RoundDuration = BonusLevelRules.Duration, ConquestShare = 0.0, LassoEnabled = false,
            };
            var setup = new SimSetup
            {
                PlayerCount = 1, StartPositions = new[] { Vec2d.Zero }, StartHeadings = new[] { heading }, HumanIndex = 0,
                Domain = g =>
                {
                    if (!cellByCell)
                    {
                        g.FillArena(1);
                        return;
                    }
                    byte[] cells = g.Cells;
                    for (int c = 0; c < cells.Length; c++)
                    {
                        if (cells[c] != OwnerGrid.Void) g.Set(c, 1);
                    }
                },
                Collectibles = items,
            };
            return new Simulation(config, new[] { controller }, setup);
        }

        /// <summary>Runs the round to its end; returns the coins player 0 picked up.</summary>
        internal static int RunToEnd(Simulation sim)
        {
            int guard = 0;
            while (!sim.Ended)
            {
                sim.Step();
                Assert.Less(++guard, 100000, "the round ends");
            }
            int picked = 0;
            for (int k = 0; k < sim.Collectibles.Count; k++) picked += sim.Collectibles[k].TakenBy == 0 ? 1 : 0;
            return picked;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Field analysis helpers.

        /// <summary>A bucket grid over coin positions for neighbour queries.</summary>
        private sealed class CoinIndex
        {
            private const double Cell = 4.0;
            private readonly Dictionary<long, List<int>> buckets = new Dictionary<long, List<int>>();
            public readonly Vec2d[] Pos;

            public CoinIndex(CollectibleSpec[] items)
            {
                Pos = new Vec2d[items.Length];
                for (int k = 0; k < items.Length; k++)
                {
                    Pos[k] = items[k].Pos;
                    long key = Key((long)Math.Floor(Pos[k].X / Cell), (long)Math.Floor(Pos[k].Y / Cell));
                    if (!buckets.TryGetValue(key, out List<int> list)) buckets[key] = list = new List<int>();
                    list.Add(k);
                }
            }

            private static long Key(long i, long j) => j * 1000003L + i;

            /// <summary>Indices of the coins within 'radius' of p (excluding 'self').</summary>
            public void Near(Vec2d p, double radius, int self, List<int> into)
            {
                into.Clear();
                int span = (int)Math.Ceiling(radius / Cell);
                long ci = (long)Math.Floor(p.X / Cell), cj = (long)Math.Floor(p.Y / Cell);
                for (long j = cj - span; j <= cj + span; j++)
                {
                    for (long i = ci - span; i <= ci + span; i++)
                    {
                        if (!buckets.TryGetValue(Key(i, j), out List<int> list)) continue;
                        foreach (int k in list)
                        {
                            if (k != self && Vec2d.Distance(Pos[k], p) <= radius) into.Add(k);
                        }
                    }
                }
            }

            /// <summary>Per coin, the size of its connected group when coins closer than 'link' are linked.</summary>
            public int[] GroupSizes(double link)
            {
                var group = new int[Pos.Length];
                for (int k = 0; k < group.Length; k++) group[k] = -1;
                var sizes = new List<int>();
                var stack = new Stack<int>();
                var near = new List<int>();
                for (int k = 0; k < Pos.Length; k++)
                {
                    if (group[k] >= 0) continue;
                    int id = sizes.Count, size = 0;
                    group[k] = id;
                    stack.Push(k);
                    while (stack.Count > 0)
                    {
                        int q = stack.Pop();
                        size++;
                        Near(Pos[q], link, q, near);
                        foreach (int n in near)
                        {
                            if (group[n] >= 0) continue;
                            group[n] = id;
                            stack.Push(n);
                        }
                    }
                    sizes.Add(size);
                }
                var result = new int[Pos.Length];
                for (int k = 0; k < Pos.Length; k++) result[k] = sizes[group[k]];
                return result;
            }

            /// <summary>Share of the sample points of the disc (step 4 u, clear of the start) with no coin within 'radius'.</summary>
            public double EmptyShare(double reach, double radius)
            {
                var near = new List<int>();
                int empty = 0, total = 0;
                for (double y = -reach; y <= reach; y += 4.0)
                {
                    for (double x = -reach; x <= reach; x += 4.0)
                    {
                        var p = new Vec2d(x, y);
                        double d = p.Length;
                        if (d > reach - radius || d < 10.0) continue;
                        total++;
                        Near(p, radius, -1, near);
                        if (near.Count == 0) empty++;
                    }
                }
                return empty / (double)Math.Max(1, total);
            }
        }

        /// <summary>The share of coins with at least 'min' neighbours within 'radius'.</summary>
        private static double ShareWithNeighbours(CoinIndex index, double radius, int min, int max = int.MaxValue)
        {
            var near = new List<int>();
            int n = 0;
            for (int k = 0; k < index.Pos.Length; k++)
            {
                index.Near(index.Pos[k], radius, k, near);
                if (near.Count >= min && near.Count <= max) n++;
            }
            return n / (double)Math.Max(1, index.Pos.Length);
        }

        /// <summary>Every rule of one field: kind, start clearance, reach, spacing.</summary>
        private static void AssertField(CollectibleSpec[] items, Vec2d start, double reach, string ctx)
        {
            Assert.Greater(items.Length, 0, ctx + ": coins");
            var index = new CoinIndex(items);
            var near = new List<int>();
            for (int k = 0; k < items.Length; k++)
            {
                Vec2d p = items[k].Pos;
                Assert.AreEqual(CollectibleKind.Credit, items[k].Kind, ctx + ": item " + k + " is a coin");
                double d = Vec2d.Distance(p, start);
                Assert.GreaterOrEqual(d, BonusLevelRules.StartClear, ctx + ": item " + k + " clear of the start " + p);
                Assert.LessOrEqual(d, reach, ctx + ": item " + k + " within reach " + p);
                index.Near(p, CollectibleLayout.MinCoinSpacing - 1e-9, k, near);
                Assert.AreEqual(0, near.Count, ctx + ": a coin within MinCoinSpacing of coin " + k + " " + p);
            }
        }

        /// <summary>Line-like coins have 1 to 3 neighbours within 2.5 u (along their line), dense ones 4 or more.</summary>
        private const double NeighbourRadius = 2.5;

        // ------------------------------------------------------------------------------------------------------------
        // Rules common to every kind.

        [Test]
        public void V27_CoinField_EveryRule_EveryKind()
        {
            for (int level = 0; level < 30; level++)
            {
                CollectibleSpec[] items = CollectibleLayout.CoinFieldForLevel(level, Reach);
                AssertField(items, Vec2d.Zero, Reach, "level " + level + " (" + BonusLevelRules.KindOf(level) + ")");
                Assert.That(items.Length, Is.InRange(100, 2000), "level " + level + ": hundreds of coins");
            }
            var start = new Vec2d(-10.0, 6.0);
            foreach (BonusLevelKind kind in Kinds)
                AssertField(CollectibleLayout.CoinField(77UL, start, 60.0, kind), start, 60.0, "custom " + kind);
        }

        [Test]
        public void V27_CoinField_DeterministicPerSeedAndDistinct()
        {
            for (int level = 0; level < 6; level++)
            {
                CollectibleSpec[] a = CollectibleLayout.CoinFieldForLevel(level, Reach);
                CollectibleSpec[] b = CollectibleLayout.CoinFieldForLevel(level, Reach);
                CollectibleSpec[] c = CollectibleLayout.CoinField(BonusLevelRules.LevelSeed(level), Vec2d.Zero, Reach, BonusLevelRules.KindOf(level));
                Assert.AreEqual(a.Length, b.Length);
                Assert.AreEqual(a.Length, c.Length);
                for (int k = 0; k < a.Length; k++)
                {
                    Assert.AreEqual(a[k].Pos, b[k].Pos, "same seed, same field (bit for bit)");
                    Assert.AreEqual(a[k].Pos, c[k].Pos, "CoinFieldForLevel is CoinField with the level seed and kind at (0, 0)");
                }
            }
            CollectibleSpec[] x = CollectibleLayout.CoinFieldForLevel(0, Reach), y = CollectibleLayout.CoinFieldForLevel(3, Reach);
            bool differs = x.Length != y.Length;
            for (int k = 0; k < Math.Min(x.Length, y.Length) && !differs; k++) differs = x[k].Pos != y[k].Pos;
            Assert.IsTrue(differs, "two Race levels, two fields");
        }

        [Test]
        public void V27_CoinField_Arguments()
        {
            Assert.AreEqual(0, CollectibleLayout.CoinField(1UL, Vec2d.Zero, 0.0, BonusLevelKind.Race).Length);
            Assert.AreEqual(0, CollectibleLayout.CoinField(1UL, Vec2d.Zero, BonusLevelRules.StartClear - 0.01, BonusLevelKind.Hunt).Length);
            Assert.Throws<ArgumentOutOfRangeException>(() => CollectibleLayout.CoinField(1UL, Vec2d.Zero, -1.0, BonusLevelKind.Race));
            Assert.Throws<ArgumentOutOfRangeException>(() => CollectibleLayout.CoinField(1UL, Vec2d.Zero, double.NaN, BonusLevelKind.Race));
            Assert.Throws<ArgumentOutOfRangeException>(() => CollectibleLayout.CoinField(1UL, Vec2d.Zero, double.PositiveInfinity, BonusLevelKind.Race));
            Assert.Throws<ArgumentOutOfRangeException>(() => CollectibleLayout.CoinField(1UL, Vec2d.Zero, 40.0, (BonusLevelKind)3));
            Assert.Throws<ArgumentException>(() => CollectibleLayout.CoinField(1UL, new Vec2d(double.NaN, 0.0), 40.0, BonusLevelKind.Mixed));
            // A small reach still gives every kind something to collect near the start.
            foreach (BonusLevelKind kind in Kinds) Assert.Greater(CollectibleLayout.CoinField(5UL, Vec2d.Zero, 30.0, kind).Length, 10, kind.ToString());
        }

        // ------------------------------------------------------------------------------------------------------------
        // Structures.

        [Test]
        public void V27_Race_CoinsFormChainsWithNothingBetweenTheLines()
        {
            var near = new List<int>();
            for (int n = 0; n < 6; n++)
            {
                int level = LevelOfKind(BonusLevelKind.Race, n);
                var index = new CoinIndex(CollectibleLayout.CoinFieldForLevel(level, Reach));
                string ctx = "Race level " + level;
                // Chains: almost every coin has a neighbour one line spacing away (curves and corners make it a bit shorter).
                int linked = 0;
                for (int k = 0; k < index.Pos.Length; k++)
                {
                    index.Near(index.Pos[k], CollectibleLayout.LineSpacing + 0.05, k, near);
                    if (near.Count > 0) linked++;
                }
                Assert.GreaterOrEqual(linked / (double)index.Pos.Length, 0.97, ctx + ": coins in chains");
                Assert.LessOrEqual(ShareWithNeighbours(index, NeighbourRadius, 4), 0.06, ctx + ": no dense group");
                int[] groups = index.GroupSizes(CollectibleLayout.LineSpacing + 0.05);
                double mean = 0.0;
                foreach (int g in groups) mean += g;
                Assert.GreaterOrEqual(mean / groups.Length, 6.0, ctx + ": long chains");
                Assert.GreaterOrEqual(index.EmptyShare(Reach, 8.0), 0.6, ctx + ": nothing between the lines");
                // Every heading finds a line quickly: around the start, every 30 degree sector has a coin within 10 u.
                for (int s = 0; s < 12; s++)
                {
                    bool found = false;
                    for (int k = 0; k < index.Pos.Length && !found; k++)
                    {
                        Vec2d p = index.Pos[k];
                        double a = Math.Atan2(p.Y, p.X);
                        if (a < 0.0) a += 2.0 * Math.PI;
                        found = p.Length <= 10.0 && Math.Abs(Wrap(a - (s + 0.5) * Math.PI / 6.0)) <= Math.PI / 6.0;
                    }
                    Assert.IsTrue(found, ctx + ": a coin near the start around " + (s * 30 + 15) + " degrees");
                }
            }
        }

        [Test]
        public void V27_Hunt_DenseCachesInAnEmptyField_TrailsWithinSight()
        {
            var near = new List<int>();
            for (int n = 0; n < 6; n++)
            {
                int level = LevelOfKind(BonusLevelKind.Hunt, n);
                var index = new CoinIndex(CollectibleLayout.CoinFieldForLevel(level, Reach));
                string ctx = "Hunt level " + level;
                int[] groups = index.GroupSizes(2.6);
                int inCaches = 0;
                foreach (int g in groups) inCaches += g >= 12 ? 1 : 0;
                Assert.GreaterOrEqual(inCaches / (double)index.Pos.Length, 0.7, ctx + ": most coins belong to dense groups (12 coins or more)");
                // Large empty areas: at least half the disc has no coin within 10 u (the trails and the poor spots take the rest).
                Assert.GreaterOrEqual(index.EmptyShare(Reach, 10.0), 0.5, ctx + ": large empty areas");
                // A trail or a cache is always within sight of the start: a coin within 12 u.
                index.Near(Vec2d.Zero, 12.0, -1, near);
                Assert.Greater(near.Count, 0, ctx + ": a hint near the start");
                // From every coin within 60 u of the start, the next coin is never farther than 12 u (no lost player).
                for (int k = 0; k < index.Pos.Length; k++)
                {
                    if (index.Pos[k].Length > 60.0) continue;
                    index.Near(index.Pos[k], 12.0, k, near);
                    Assert.Greater(near.Count, 0, ctx + ": coin " + index.Pos[k] + " has a next hint within 12 u");
                }
            }
        }

        [Test]
        public void V27_Mixed_LinesThatLeadToCaches()
        {
            for (int n = 0; n < 6; n++)
            {
                int level = LevelOfKind(BonusLevelKind.Mixed, n);
                var index = new CoinIndex(CollectibleLayout.CoinFieldForLevel(level, Reach));
                string ctx = "Mixed level " + level;
                double dense = ShareWithNeighbours(index, NeighbourRadius, 4);
                double line = ShareWithNeighbours(index, NeighbourRadius, 1, 3);
                Assert.GreaterOrEqual(dense, 0.2, ctx + ": caches");
                Assert.GreaterOrEqual(line, 0.3, ctx + ": lines");
                Assert.GreaterOrEqual(index.EmptyShare(Reach, 8.0), 0.6, ctx + ": nothing between the structures");
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Economy.

        [Test]
        public void V27_CoinField_PilotsTuneTheEconomy_EveryKind()
        {
            // The economy target: a strong run (the strong pilot, 30 s at 6 u/s, in a real bonus level shaped round) collects
            // 50 to 65 coins on the first 20 levels of each kind; a straight run in a random direction about a third or less.
            var rng = new Rng(0x5354524149474854UL);   // "STRAIGHT"
            var report = new List<string>();
            var failures = new List<string>();
            foreach (BonusLevelKind kind in Kinds)
            {
                int strongMin = int.MaxValue, strongMax = 0, strongSum = 0, straightSum = 0, straightMax = 0, coinsMin = int.MaxValue, coinsMax = 0;
                var row = new List<string>();
                for (int n = 0; n < 20; n++)
                {
                    int level = LevelOfKind(kind, n);
                    CollectibleSpec[] items = CollectibleLayout.CoinFieldForLevel(level, Reach);
                    int strong = RunToEnd(BonusRound(items, new GreedyCoinController()));
                    int straight = RunToEnd(BonusRound(items, null, rng.Range(0.0, 2.0 * Math.PI)));
                    row.Add(level + ":" + strong + "/" + straight);
                    strongMin = Math.Min(strongMin, strong);
                    strongMax = Math.Max(strongMax, strong);
                    strongSum += strong;
                    straightSum += straight;
                    straightMax = Math.Max(straightMax, straight);
                    coinsMin = Math.Min(coinsMin, items.Length);
                    coinsMax = Math.Max(coinsMax, items.Length);
                }
                string line = kind + ": coins " + coinsMin + ".." + coinsMax + "; strong " + strongMin + ".." + strongMax + " (mean "
                              + (strongSum / 20.0).ToString("F1", CultureInfo.InvariantCulture) + "); straight mean "
                              + (straightSum / 20.0).ToString("F1", CultureInfo.InvariantCulture) + ", max " + straightMax
                              + "\n  level:strong/straight " + string.Join(" ", row);
                report.Add(line);
                if (strongMin < 50 || strongMax > 65) failures.Add(kind + ": strong runs outside 50..65");
                if (straightSum * 3 > strongSum) failures.Add(kind + ": straight runs above a third of the strong ones");
            }
            string text = string.Join("\n", report);
            TestContext.Progress.WriteLine(text);
            Assert.AreEqual(0, failures.Count, string.Join("; ", failures) + "\n" + text);
        }

        [Test]
        public void V27_CoinField_BuildTime()
        {
            // Not a hard limit: the field of a level is built once at the level start.
            for (int level = 0; level < 3; level++) CollectibleLayout.CoinFieldForLevel(level + 30, Reach);
            for (int level = 0; level < 3; level++)
            {
                var watch = Stopwatch.StartNew();
                CollectibleSpec[] items = CollectibleLayout.CoinFieldForLevel(level, Reach);
                watch.Stop();
                TestContext.Progress.WriteLine("CoinFieldForLevel(" + level + ", " + Reach + ") " + BonusLevelRules.KindOf(level) + ": "
                                               + items.Length + " coins in " + watch.Elapsed.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture) + " ms");
                Assert.Less(watch.Elapsed.TotalMilliseconds, 2000.0);
            }
        }

        private static double Wrap(double a)
        {
            while (a > Math.PI) a -= 2.0 * Math.PI;
            while (a < -Math.PI) a += 2.0 * Math.PI;
            return a;
        }
    }
}
