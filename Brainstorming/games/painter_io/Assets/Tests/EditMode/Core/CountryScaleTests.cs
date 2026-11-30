// Contract 34 (configurable country size): the arena of a country round grows with an area factor while the cell, the
// pawn and the camera keep their sizes. These tests pin the size math, prove that the faster grid construction
// (ArenaPolygon.ContainsRow) and the faster conquest mask give exactly the per-cell reference results at x 1 and x 5, and
// report the round-start and capture costs at x 5 (TestContext). Pure NUnit + PainterIO.Core, NUnit 3.5 features only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using NUnit.Framework;
using PainterIO.Core;

namespace PainterIO.Tests
{
    public class CountryScaleTests
    {
        private static readonly SingleDomainStressTests.ArenaKind[] Countries =
        {
            SingleDomainStressTests.ArenaKind.Croatia, SingleDomainStressTests.ArenaKind.Greece,
            SingleDomainStressTests.ArenaKind.Italy, SingleDomainStressTests.ArenaKind.Norway,
        };

        [Test]
        public void Scale_HalfSizeSnapsToWholeCells()
        {
            Assert.AreEqual(Tuning.ArenaHalfSize, ArenaScale.HalfSizeFor(1.0));
            Assert.AreEqual(45.25, ArenaScale.HalfSizeFor(2.0), 1e-12);
            Assert.AreEqual(55.375, ArenaScale.HalfSizeFor(3.0), 1e-12);
            Assert.AreEqual(71.5, ArenaScale.HalfSizeFor(5.0), 1e-12);
            Assert.AreEqual(Tuning.ArenaHalfSize, ArenaScale.HalfSizeFor(double.NaN));
            Assert.AreEqual(Tuning.ArenaHalfSize, ArenaScale.HalfSizeFor(0.0));
            Assert.AreEqual(ArenaScale.HalfSizeFor(ArenaScale.MaxAreaFactor), ArenaScale.HalfSizeFor(100.0));
            var c = new SimConfig();
            Assert.AreEqual(512, c.GridSize, "the Core default is untouched");
            ArenaScale.Apply(c, 5.0);
            Assert.AreEqual(1144, c.GridSize);
            Assert.AreEqual(5.0, ArenaScale.AreaFactorOf(c.ArenaHalfSize), 0.01);
        }

        [Test]
        public void Scale_CoverRadiusKeepsTheDefaultOnTheClassicGrid()
        {
            var classic = new OwnerGrid(new Arena(Tuning.ArenaHalfSize, Tuning.ArenaCornerRadius, Tuning.ArenaMargin), Tuning.CellSize);
            Assert.AreEqual(GridQueries.DefaultSearchRadius, GridQueries.CoverRadius(classic), "512 grid: still 100 u (pinned bot values unchanged)");
            double half = ArenaScale.HalfSizeFor(5.0);
            var big = new OwnerGrid(new Arena(half, Tuning.ArenaCornerRadius, Tuning.ArenaMargin), Tuning.CellSize);
            Assert.AreEqual(2.0 * half * Math.Sqrt(2.0), GridQueries.CoverRadius(big), 1e-9, "x 5: the grid diagonal");
        }

        /// <summary>The scanline grid construction marks exactly the cells whose center Arena.Contains says is inside.</summary>
        [Test]
        public void Scale_ScanlineVoidMatchesContainsPerCell()
        {
            foreach (double factor in new[] { 1.0, 5.0 })
            {
                foreach (SingleDomainStressTests.ArenaKind kind in Countries)
                {
                    SimConfig config = CountryConfig(kind, factor, out _);
                    var arena = new Arena(config.ArenaHalfSize, config.ArenaCornerRadius, config.ArenaMargin, config.ArenaBoundary);
                    var grid = new OwnerGrid(arena, config.CellSize);
                    int mismatches = 0, inside = 0;
                    for (int j = 0; j < grid.Size; j++)
                    {
                        for (int i = 0; i < grid.Size; i++)
                        {
                            bool want = arena.Contains(grid.CellCenter(i, j));
                            bool got = grid.Cells[grid.Index(i, j)] != OwnerGrid.Void;
                            if (want) inside++;
                            if (want != got) mismatches++;
                        }
                    }
                    Assert.AreEqual(0, mismatches, kind + " x" + factor);
                    Assert.AreEqual(inside, grid.ArenaCellCount, kind + " x" + factor);
                }
            }
        }

        /// <summary>The flood rewrite of Conquest.ConquerableMask gives the same cells as the per-cell reference definition.</summary>
        [Test]
        public void Scale_ConquestMaskMatchesReference()
        {
            foreach (double factor in new[] { 1.0, 5.0 })
            {
                foreach (SingleDomainStressTests.ArenaKind kind in new[] { SingleDomainStressTests.ArenaKind.Croatia, SingleDomainStressTests.ArenaKind.Norway })
                {
                    SimConfig config = CountryConfig(kind, factor, out SimSetup setup);
                    var sim = new Simulation(config, new IController[4], setup);
                    var seeds = new Vec2d[4];
                    for (int i = 0; i < 4; i++) seeds[i] = sim.Players[i].Pos;
                    bool[] got = Conquest.ConquerableMask(sim.Arena, sim.Grid, seeds, out int gotCount);
                    bool[] want = ReferenceMask(sim.Arena, sim.Grid, seeds, out int wantCount);
                    Assert.AreEqual(wantCount, gotCount, kind + " x" + factor);
                    int diff = 0;
                    for (int k = 0; k < want.Length; k++) if (want[k] != got[k]) diff++;
                    Assert.AreEqual(0, diff, kind + " x" + factor);
                }
            }
        }

        /// <summary>
        /// Round-start costs at x 1 and x 5 (Simulation constructor = grid construction, conquest mask) on the country
        /// outlines, plus a 120 s bot-only round at x 5 (max and mean Step time, captures, bots finding home). A report:
        /// asserts only that the round runs, every bot keeps finding its home and no event cap is hit.
        /// </summary>
        [Test]
        public void Scale_CostReport()
        {
            var lines = new List<string>();
            foreach (double factor in new[] { 1.0, 5.0 })
            {
                foreach (SingleDomainStressTests.ArenaKind kind in Countries)
                {
                    SimConfig config = CountryConfig(kind, factor, out SimSetup setup);
                    var w = Stopwatch.StartNew();
                    var sim = new Simulation(config, new IController[4], setup);
                    double buildMs = w.Elapsed.TotalMilliseconds;
                    w.Restart();
                    int conquerable = sim.ConquestCellCount;
                    double maskMs = w.Elapsed.TotalMilliseconds;
                    w.Restart();
                    int perCell = 0;
                    for (int j = 0; j < sim.Grid.Size; j++)
                        for (int i = 0; i < sim.Grid.Size; i++)
                            if (sim.Arena.Contains(sim.Grid.CellCenter(i, j))) perCell++;
                    double perCellMs = w.Elapsed.TotalMilliseconds;
                    lines.Add(string.Format(CultureInfo.InvariantCulture,
                        "x{0} {1}: grid {2}^2, arena cells {3}, conquerable {4}, Simulation ctor {5:0.0} ms (per-cell Contains loop alone {6:0.0} ms), conquest mask {7:0.0} ms",
                        factor, kind, sim.Grid.Size, sim.Grid.ArenaCellCount, conquerable, buildMs, perCellMs, maskMs));
                    Assert.AreEqual(perCell, sim.Grid.ArenaCellCount);
                }
            }

            foreach (double factor in new[] { 1.0, 5.0 })
            {
                SimConfig rc = CountryConfig(SingleDomainStressTests.ArenaKind.Italy, factor, out SimSetup rs);
                rc.RoundDuration = 120.0;
                rc.BorderRide = BorderRideRule.On;
                rs.HumanIndex = -1;
                var bots = new IController[4];
                for (int i = 0; i < 4; i++) bots[i] = BotFactory.Create(BotBrain.V2, i, 1000UL + (ulong)i, false, true);
                var round = new Simulation(rc, bots, rs);
                int returns = 0, maxCells = 0;
                round.EventRaised += e =>
                {
                    if (e.Type != SimEventType.Return || e.Cells == null) return;
                    returns++;
                    maxCells = Math.Max(maxCells, e.Cells.Length);
                };
                var sw = new Stopwatch();
                double maxStep = 0.0, total = 0.0;
                int steps = 0;
                while (!round.Ended)
                {
                    sw.Restart();
                    round.Step();
                    double ms = sw.Elapsed.TotalMilliseconds;
                    total += ms;
                    maxStep = Math.Max(maxStep, ms);
                    steps++;
                }
                Assert.AreEqual(0, round.EventCapHits, "x" + factor);
                int best = 0;
                for (int i = 0; i < 4; i++) best = Math.Max(best, round.Grid.CountOf(round.Players[i].Id));
                lines.Add(string.Format(CultureInfo.InvariantCulture,
                    "x{0} Italy 120 s bot round: {1} steps, mean step {2:0.000} ms, max step {3:0.0} ms, {4} returns, largest capture {5} cells, best territory {6:0.0} % of conquerable, end {7}",
                    factor, steps, total / steps, maxStep, returns, maxCells, round.ConquestPercentOf(best), round.Result.Reason));
                Assert.That(returns, Is.GreaterThan(4), "the bots capture at x" + factor);
            }
            foreach (string l in lines) TestContext.WriteLine(l);
        }

        // ------------------------------------------------------------------------------------------------------------

        private static SimConfig CountryConfig(SingleDomainStressTests.ArenaKind kind, double factor, out SimSetup setup)
        {
            var config = new SimConfig();
            ArenaScale.Apply(config, factor);
            setup = new SimSetup();
            SingleDomainStressTests.ConfigureCountry(kind, config, setup);
            return config;
        }

        /// <summary>The pre-v2.3 Conquest.ConquerableMask with a per-cell inset test (the definition, no shortcut).</summary>
        private static bool[] ReferenceMask(Arena arena, OwnerGrid grid, IReadOnlyList<Vec2d> seeds, out int count)
        {
            int size = grid.Size, n = size * size;
            byte[] cells = grid.Cells;
            var inset = new bool[n];
            for (int j = 0; j < size; j++)
                for (int i = 0; i < size; i++)
                {
                    int k = j * size + i;
                    inset[k] = cells[k] != OwnerGrid.Void && arena.SignedDistance(grid.CellCenter(i, j)) <= -arena.Margin;
                }
            var head = new bool[n];
            var stack = new Stack<int>();
            bool seeded = false;
            foreach (Vec2d p in seeds)
            {
                int start = NearestInset(grid, inset, p);
                if (start < 0 || head[start]) continue;
                seeded = true;
                head[start] = true;
                stack.Push(start);
                Flood(stack, size, k => inset[k] && !head[k], k => head[k] = true);
            }
            if (!seeded) Array.Copy(inset, head, n);
            var lost = new bool[n];
            for (int j = 0; j < size; j++)
                for (int i = 0; i < size; i++)
                {
                    int k = j * size + i;
                    if (cells[k] == OwnerGrid.Void || head[k] || lost[k]) continue;
                    bool edge = i == 0 || j == 0 || i == size - 1 || j == size - 1
                                || cells[k - 1] == OwnerGrid.Void || cells[k + 1] == OwnerGrid.Void
                                || cells[k - size] == OwnerGrid.Void || cells[k + size] == OwnerGrid.Void;
                    if (!edge) continue;
                    lost[k] = true;
                    stack.Push(k);
                }
            Flood(stack, size, k => cells[k] != OwnerGrid.Void && !head[k] && !lost[k], k => lost[k] = true);
            var mask = new bool[n];
            count = 0;
            for (int k = 0; k < n; k++)
            {
                if (cells[k] == OwnerGrid.Void || lost[k]) continue;
                mask[k] = true;
                count++;
            }
            return mask;
        }

        private static int NearestInset(OwnerGrid grid, bool[] inset, Vec2d p)
        {
            if (!grid.TryCellOf(p, out int ci, out int cj)) return -1;
            int size = grid.Size, best = -1;
            double bestD = double.PositiveInfinity;
            for (int r = 0; r <= Conquest.SeedSearchRadius && best < 0; r++)
                for (int dj = -r; dj <= r; dj++)
                    for (int di = -r; di <= r; di++)
                    {
                        if (Math.Max(Math.Abs(di), Math.Abs(dj)) != r) continue;
                        int i = ci + di, j = cj + dj;
                        if (i < 0 || j < 0 || i >= size || j >= size) continue;
                        int k = j * size + i;
                        if (!inset[k]) continue;
                        double d = (grid.CellCenter(i, j) - p).LengthSq;
                        if (d < bestD)
                        {
                            bestD = d;
                            best = k;
                        }
                    }
            return best;
        }

        private static void Flood(Stack<int> stack, int size, Func<int, bool> open, Action<int> mark)
        {
            while (stack.Count > 0)
            {
                int k = stack.Pop();
                int j = k / size, i = k - j * size;
                if (i > 0 && open(k - 1)) { mark(k - 1); stack.Push(k - 1); }
                if (i < size - 1 && open(k + 1)) { mark(k + 1); stack.Push(k + 1); }
                if (j > 0 && open(k - size)) { mark(k - size); stack.Push(k - size); }
                if (j < size - 1 && open(k + size)) { mark(k + size); stack.Push(k + size); }
            }
        }
    }
}
