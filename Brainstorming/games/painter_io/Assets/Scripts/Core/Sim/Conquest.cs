// Rule v1.7 (contract 31): the conquest goal. A round is won at once by the player who owns the goal: ConquestShare of
// the CONQUERABLE cells (minus the HUD rounding slack). This file holds the pure geometry and threshold logic; Simulation
// caches the mask and the round end check calls Simulation.ConquestReached.
//
// Reachability finding (why the denominator is not ArenaCellCount): a head center never leaves the inset shape
// {SignedDistance <= -ArenaMargin} (R1, R4), so trail cells are cells crossed by a path inside that shape, and the capture
// flood (CaptureSolver) seeds every Void cell and the border of its box: any cell that a 4-connected path of cells whose
// center lies outside the reachable inset shape joins to the Void (or to the grid border) is "outside" for every capture
// and can never be owned. On the default square arena that rim band is about 3 cells deep (ArenaMargin 0.45 u = 3.6
// cells), roughly 2.4 % of the arena, so a strict 100 % of ArenaCellCount is out of reach. Thin necks of a country
// polygon (narrower than 2 ArenaMargin) also cut the inset shape into pieces a head cannot reach; those pieces are left
// out the same way (only the pieces that hold a player position count).
using System;
using System.Collections.Generic;

namespace PainterIO.Core
{
    public static class Conquest
    {
        /// <summary>Default SimConfig.ConquestShare: the goal as a share of the conquerable cells (1.0 = the HUD reads 100 %).</summary>
        public const double DefaultShare = 1.0;

        /// <summary>
        /// The goal is met from (share - DisplaySlack) of the conquerable cells: the HUD shows whole percents from 10 %, so
        /// 99.5 % already reads "100 %". It absorbs stair notches, cut corners and specks a real path leaves.
        /// </summary>
        public const double DisplaySlack = 0.005;

        /// <summary>
        /// The conquerable mask is built once a living player owns LazyFloor x (share - DisplaySlack) of the arena cells
        /// (every Europe level keeps more than half of its arena cells conquerable, EuropeLevelsTests), so rounds far from
        /// the goal never pay for it.
        /// </summary>
        public const double LazyFloor = 0.5;

        /// <summary>Neighbours searched (in cells) around a seed point whose own cell center lies outside the inset shape.</summary>
        public const int SeedSearchRadius = 4;

        /// <summary>
        /// The conquerable cells of a round (rule v1.7): every arena cell except the ones joined to the Void or to the grid
        /// border by a 4-connected path of arena cells that are not "head cells". Head cells are the arena cells whose
        /// center lies in the inset shape (SignedDistance &lt;= -Margin) and in a 4-connected piece of such cells holding
        /// one of the seed points (the players' positions). Returns the mask (index = j * Size + i) and its count.
        /// Pure and deterministic; O(cells) plus SignedDistance calls thinned by the 1-Lipschitz bound of the distance.
        /// </summary>
        public static bool[] ConquerableMask(Arena arena, OwnerGrid grid, IReadOnlyList<Vec2d> seeds, out int count)
        {
            if (arena == null) throw new ArgumentNullException(nameof(arena));
            if (grid == null) throw new ArgumentNullException(nameof(grid));
            int size = grid.Size;
            int n = size * size;
            byte[] cells = grid.Cells;
            bool[] inset = InsetCells(arena, grid);

            // One state byte per cell (Head or Lost) and an int stack instead of bool arrays, a Stack<int> and delegate
            // floods (contract 34: a x 5 country has 5 times the cells; the result is the same set, any flood order).
            var state = new byte[n];
            var stack = new IntStack(Math.Max(1024, 4 * size));

            // Head cells: the pieces of the inset cells that hold a seed (every inset cell when no seed is usable).
            bool seeded = false;
            if (seeds != null)
            {
                for (int s = 0; s < seeds.Count; s++)
                {
                    int start = NearestInset(grid, inset, seeds[s]);
                    if (start < 0 || state[start] == Head) continue;
                    seeded = true;
                    state[start] = Head;
                    stack.Push(start);
                    FloodHead(stack, size, inset, state);
                }
            }
            if (!seeded)
            {
                for (int k = 0; k < n; k++) if (inset[k]) state[k] = Head;
            }

            // Lost cells: non-head arena cells joined to the Void or to the grid border through non-head arena cells.
            for (int j = 0; j < size; j++)
            {
                for (int i = 0; i < size; i++)
                {
                    int k = j * size + i;
                    if (cells[k] == OwnerGrid.Void || state[k] != 0) continue;
                    bool edge = i == 0 || j == 0 || i == size - 1 || j == size - 1
                                || cells[k - 1] == OwnerGrid.Void || cells[k + 1] == OwnerGrid.Void
                                || cells[k - size] == OwnerGrid.Void || cells[k + size] == OwnerGrid.Void;
                    if (!edge) continue;
                    state[k] = Lost;
                    stack.Push(k);
                }
            }
            FloodLost(stack, size, cells, state);

            var mask = new bool[n];
            count = 0;
            for (int k = 0; k < n; k++)
            {
                if (cells[k] == OwnerGrid.Void || state[k] == Lost) continue;
                mask[k] = true;
                count++;
            }
            return mask;
        }

        private const byte Head = 1;
        private const byte Lost = 2;

        /// <summary>4-connected flood of head cells from the stack: marks every inset cell not yet marked.</summary>
        private static void FloodHead(IntStack stack, int size, bool[] inset, byte[] state)
        {
            while (stack.Count > 0)
            {
                int k = stack.Pop();
                int j = k / size, i = k - j * size;
                if (i > 0) { int q = k - 1; if (inset[q] && state[q] == 0) { state[q] = Head; stack.Push(q); } }
                if (i < size - 1) { int q = k + 1; if (inset[q] && state[q] == 0) { state[q] = Head; stack.Push(q); } }
                if (j > 0) { int q = k - size; if (inset[q] && state[q] == 0) { state[q] = Head; stack.Push(q); } }
                if (j < size - 1) { int q = k + size; if (inset[q] && state[q] == 0) { state[q] = Head; stack.Push(q); } }
            }
        }

        /// <summary>4-connected flood of lost cells from the stack: marks every arena cell that is neither head nor lost.</summary>
        private static void FloodLost(IntStack stack, int size, byte[] cells, byte[] state)
        {
            while (stack.Count > 0)
            {
                int k = stack.Pop();
                int j = k / size, i = k - j * size;
                if (i > 0) { int q = k - 1; if (state[q] == 0 && cells[q] != OwnerGrid.Void) { state[q] = Lost; stack.Push(q); } }
                if (i < size - 1) { int q = k + 1; if (state[q] == 0 && cells[q] != OwnerGrid.Void) { state[q] = Lost; stack.Push(q); } }
                if (j > 0) { int q = k - size; if (state[q] == 0 && cells[q] != OwnerGrid.Void) { state[q] = Lost; stack.Push(q); } }
                if (j < size - 1) { int q = k + size; if (state[q] == 0 && cells[q] != OwnerGrid.Void) { state[q] = Lost; stack.Push(q); } }
            }
        }

        /// <summary>A growable int stack without bounds checks beyond the array's own.</summary>
        private sealed class IntStack
        {
            private int[] items;

            public IntStack(int capacity)
            {
                items = new int[capacity];
            }

            public int Count { get; private set; }

            public void Push(int value)
            {
                if (Count == items.Length) Array.Resize(ref items, items.Length * 2);
                items[Count++] = value;
            }

            public int Pop() => items[--Count];
        }

        /// <summary>
        /// Cells needed to meet the goal: ceil(conquerable x (min(share, 1) - ConquestDisplaySlack)), at least 1 and at most
        /// conquerable. int.MaxValue (never met) when share is not &gt; 0 (goal off) or there is no conquerable cell.
        /// </summary>
        public static int TargetCells(int conquerable, double share)
        {
            if (conquerable <= 0 || !(share > 0.0)) return int.MaxValue;
            double s = Math.Min(1.0, share) - Conquest.DisplaySlack;
            int target = (int)Math.Ceiling(conquerable * s - 1e-9);
            if (target < 1) target = 1;
            return target > conquerable ? conquerable : target;
        }

        /// <summary>The conquest percentage shown to the player: 100 x min(owned, conquerable) / conquerable (0 when none).</summary>
        public static double Percent(int ownedCells, int conquerable)
        {
            if (conquerable <= 0 || ownedCells <= 0) return 0.0;
            return 100.0 * Math.Min(ownedCells, conquerable) / conquerable;
        }

        /// <summary>Side (cells) of the top-level tiles of InsetCells.</summary>
        private const int InsetTile = 32;

        /// <summary>
        /// Arena cells whose center lies in the inset shape (SignedDistance &lt;= -Margin). The distance is 1-Lipschitz, so
        /// one evaluation at the center of a block of cells classifies the whole block when it is farther than the block's
        /// half diagonal from the threshold (a small safety margin keeps it conservative); other blocks split in four down
        /// to single cells, which are evaluated exactly. The cost follows the length of the inset contour, not the cell
        /// count (contract 34: about 10 times fewer distance evaluations than the former per-row runs on a x 5 country).
        /// </summary>
        private static bool[] InsetCells(Arena arena, OwnerGrid grid)
        {
            int size = grid.Size;
            var inset = new bool[size * size];
            for (int j0 = 0; j0 < size; j0 += InsetTile)
            {
                for (int i0 = 0; i0 < size; i0 += InsetTile)
                {
                    ClassifyInset(arena, grid, inset, i0, j0, Math.Min(InsetTile, size - i0), Math.Min(InsetTile, size - j0));
                }
            }
            return inset;
        }

        private static void ClassifyInset(Arena arena, OwnerGrid grid, bool[] inset, int i0, int j0, int w, int h)
        {
            const double guard = 1e-9;
            int size = grid.Size;
            double cs = grid.CellSize, margin = arena.Margin, origin = grid.Origin;
            byte[] cells = grid.Cells;
            if (w * h <= 4)
            {
                for (int j = j0; j < j0 + h; j++)
                {
                    for (int i = i0; i < i0 + w; i++)
                    {
                        int k = j * size + i;
                        inset[k] = cells[k] != OwnerGrid.Void && arena.SignedDistance(grid.CellCenter(i, j)) <= -margin;
                    }
                }
                return;
            }
            // Center of the block's cell centers and the largest distance from it to one of them.
            var c = new Vec2d(origin + (i0 + 0.5 * w) * cs, origin + (j0 + 0.5 * h) * cs);
            double hx = 0.5 * (w - 1) * cs, hy = 0.5 * (h - 1) * cs;
            double reach = Math.Sqrt(hx * hx + hy * hy);
            double d = arena.SignedDistance(c);
            if (!double.IsNaN(d))
            {
                if (d + reach <= -margin - guard)
                {
                    // Every center is at least guard inside the threshold.
                    for (int j = j0; j < j0 + h; j++)
                    {
                        int row = j * size;
                        for (int i = i0; i < i0 + w; i++) inset[row + i] = cells[row + i] != OwnerGrid.Void;
                    }
                    return;
                }
                if (d - reach > -margin + guard) return;   // every center is outside the inset shape
            }
            int w1 = (w + 1) / 2, h1 = (h + 1) / 2;
            ClassifyInset(arena, grid, inset, i0, j0, w1, h1);
            if (w > w1) ClassifyInset(arena, grid, inset, i0 + w1, j0, w - w1, h1);
            if (h > h1) ClassifyInset(arena, grid, inset, i0, j0 + h1, w1, h - h1);
            if (w > w1 && h > h1) ClassifyInset(arena, grid, inset, i0 + w1, j0 + h1, w - w1, h - h1);
        }

        /// <summary>The cell of p when it is an inset cell, else the nearest inset cell within SeedSearchRadius, else -1.</summary>
        private static int NearestInset(OwnerGrid grid, bool[] inset, Vec2d p)
        {
            if (!grid.TryCellOf(p, out int ci, out int cj)) return -1;
            int size = grid.Size;
            int best = -1;
            double bestD = double.PositiveInfinity;
            for (int r = 0; r <= SeedSearchRadius && best < 0; r++)
            {
                for (int dj = -r; dj <= r; dj++)
                {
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
                }
            }
            return best;
        }
    }
}
