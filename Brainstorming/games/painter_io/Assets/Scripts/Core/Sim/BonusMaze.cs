// Bonus level, rule v2.11 (docs/BONUS_LEVEL_PLAN.md section 10): the maze level. Pure and deterministic.
using System;
using System.Collections.Generic;

namespace PainterIO.Core
{
    /// <summary>
    /// The maze level: Cols x Rows cells of pitch Pitch separated by walls Wall thick, with an open treasure room of
    /// RoomSize x RoomSize cells in the middle. The corridors form a tree (the room counts as one node, so it may have
    /// several doors): there is exactly one way between two places, no wall stands alone, and the open space is one simple
    /// polygon (Outline), which is the arena of the level (ArenaPolygon): the pawn slides along the walls. The pawn starts
    /// in the bottom middle cell. Coins: the treasure in the room (a coin at its centre and two rings), a cache of four
    /// coins in every dead end, and a coin in one corridor cell out of three. Among the mazes of the seeds seed, seed + 1...
    /// the first one whose way from the start to the room is MinPathCells to MaxPathCells cells long is kept (the closest
    /// one after SeedTries). Same seed, same maze, bit for bit.
    /// </summary>
    public sealed class BonusMaze
    {
        public const int Cols = 7, Rows = 11, RoomSize = 3;

        /// <summary>Distance between two cell centres and thickness of a wall (u); a corridor is Pitch - Wall wide.</summary>
        public const double Pitch = 5.0, Wall = 1.0;

        /// <summary>Accepted length of the way from the start to the room (cells), and the seeds tried for it.</summary>
        public const int MinPathCells = 9, MaxPathCells = 20, SeedTries = 48;

        /// <summary>Chance of the carving to go on from the newest cell (long winding corridors) instead of a random one (branches).</summary>
        public const double Winding = 0.65;

        /// <summary>Radius and coins of the two treasure rings (u).</summary>
        public const double RingA = 1.9, RingB = 3.8;
        public const int RingACoins = 7, RingBCoins = 14;

        /// <summary>Distance of the four coins of a dead end cache from the cell centre (u).</summary>
        public const double CacheOffset = 1.15;

        private const ulong SeedSalt = 0x4D415A454C564C31UL;   // "MAZELVL1"
        private const int LatticeCols = 2 * Cols + 1, LatticeRows = 2 * Rows + 1;
        private const int RoomCol = (Cols - RoomSize) / 2, RoomRow = (Rows - RoomSize) / 2;
        private static readonly int[] Dx = { 1, 0, -1, 0 };
        private static readonly int[] Dy = { 0, 1, 0, -1 };

        private bool[] open;   // lattice cells: (2c + 1, 2r + 1) is the cell (c, r), the even ones are wall slots and posts

        private BonusMaze()
        {
        }

        /// <summary>Width and height of the maze, outer walls included (u); it is centred on the origin.</summary>
        public static double Width => Cols * Pitch + Wall;
        public static double Height => Rows * Pitch + Wall;

        /// <summary>Half size of a square arena that holds the maze.</summary>
        public static double ArenaHalfSize => Math.Ceiling(0.5 * Math.Max(Width, Height) + 1.0);

        /// <summary>The outline of the open space (a simple rectilinear polygon).</summary>
        public Vec2d[] Outline { get; private set; }

        /// <summary>Where the pawn starts (centre of the bottom middle cell), heading up.</summary>
        public Vec2d Start { get; private set; }
        public double StartHeading => 0.5 * Math.PI;

        /// <summary>Centre of the treasure room.</summary>
        public Vec2d Treasure { get; private set; }

        /// <summary>The coins: the treasure first (TreasureCoins of them), then the cells row by row.</summary>
        public CollectibleSpec[] Coins { get; private set; }
        public int TreasureCoins { get; private set; }

        /// <summary>Cells from the start to the room (the first room cell included).</summary>
        public int PathCells { get; private set; }

        /// <summary>The way from the start to the treasure: the centres of its cells, then the room centre.</summary>
        public Vec2d[] PathToTreasure { get; private set; }

        /// <summary>Dead ends of the maze (each holds a cache).</summary>
        public int DeadEnds { get; private set; }

        /// <summary>Centre of the cell (c, r).</summary>
        public static Vec2d CellCentre(int c, int r)
        {
            return new Vec2d(-0.5 * Width + c * Pitch + 0.5 * (Pitch + Wall), -0.5 * Height + r * Pitch + 0.5 * (Pitch + Wall));
        }

        /// <summary>True when the cells (c, r) and its neighbour in direction dir (0 +x, 1 +y, 2 -x, 3 -y) are linked.</summary>
        public bool Linked(int c, int r, int dir)
        {
            int nc = c + Dx[dir], nr = r + Dy[dir];
            if (c < 0 || r < 0 || c >= Cols || r >= Rows || nc < 0 || nr < 0 || nc >= Cols || nr >= Rows) return false;
            return open[(2 * r + 1 + Dy[dir]) * LatticeCols + 2 * c + 1 + Dx[dir]];
        }

        /// <summary>True for a cell of the treasure room.</summary>
        public static bool InRoom(int c, int r)
        {
            return c >= RoomCol && c < RoomCol + RoomSize && r >= RoomRow && r < RoomRow + RoomSize;
        }

        /// <summary>The maze of that seed (see the class summary).</summary>
        public static BonusMaze Generate(ulong seed)
        {
            BonusMaze best = null;
            int bestMiss = int.MaxValue;
            for (int k = 0; k < SeedTries; k++)
            {
                ulong s;
                unchecked { s = (seed ^ SeedSalt) + (ulong)k * 0x9E3779B97F4A7C15UL; }
                BonusMaze maze = Carve(new Rng(s));
                int miss = maze.PathCells < MinPathCells ? MinPathCells - maze.PathCells
                    : maze.PathCells > MaxPathCells ? maze.PathCells - MaxPathCells : 0;
                if (miss < bestMiss)
                {
                    best = maze;
                    bestMiss = miss;
                }
                if (miss == 0) break;
            }
            best.Finish();
            return best;
        }

        // ------------------------------------------------------------------------------------------------------------

        private static BonusMaze Carve(Rng rng)
        {
            var maze = new BonusMaze { open = new bool[LatticeCols * LatticeRows] };
            bool[] open = maze.open;
            for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++) open[(2 * r + 1) * LatticeCols + 2 * c + 1] = true;
            // The room: one open block, its inner wall slots and posts included.
            for (int j = 2 * RoomRow + 1; j <= 2 * (RoomRow + RoomSize - 1) + 1; j++)
            for (int i = 2 * RoomCol + 1; i <= 2 * (RoomCol + RoomSize - 1) + 1; i++) open[j * LatticeCols + i] = true;

            // Growing tree over the cells, the room being one node (visited at once, every room cell then grows).
            const int roomNode = Cols * Rows;
            var visited = new bool[Cols * Rows + 1];
            var active = new List<int>();
            int startCell = Cols / 2;
            visited[startCell] = true;
            active.Add(startCell);
            while (active.Count > 0)
            {
                int pick = rng.NextDouble() < Winding ? active.Count - 1 : rng.NextInt(active.Count);
                int cell = active[pick];
                int c = cell % Cols, r = cell / Cols;
                int first = rng.NextInt(4);
                bool carved = false;
                for (int d = 0; d < 4 && !carved; d++)
                {
                    int dir = (first + d) & 3;
                    int nc = c + Dx[dir], nr = r + Dy[dir];
                    if (nc < 0 || nr < 0 || nc >= Cols || nr >= Rows) continue;
                    int node = InRoom(nc, nr) ? roomNode : nr * Cols + nc;
                    if (visited[node]) continue;
                    open[(2 * r + 1 + Dy[dir]) * LatticeCols + 2 * c + 1 + Dx[dir]] = true;
                    visited[node] = true;
                    if (node == roomNode)
                    {
                        for (int rr = RoomRow; rr < RoomRow + RoomSize; rr++)
                        for (int rc = RoomCol; rc < RoomCol + RoomSize; rc++) active.Add(rr * Cols + rc);
                    }
                    else active.Add(node);
                    carved = true;
                }
                if (!carved) active.RemoveAt(pick);
            }

            // The way to the room: breadth first from the start, up to the first room cell.
            var from = new int[Cols * Rows];
            for (int k = 0; k < from.Length; k++) from[k] = -1;
            var queue = new List<int> { startCell };
            from[startCell] = startCell;
            int reached = -1;
            for (int q = 0; q < queue.Count && reached < 0; q++)
            {
                int cell = queue[q];
                int c = cell % Cols, r = cell / Cols;
                for (int dir = 0; dir < 4; dir++)
                {
                    if (!maze.Linked(c, r, dir)) continue;
                    int next = (r + Dy[dir]) * Cols + c + Dx[dir];
                    if (from[next] >= 0) continue;
                    from[next] = cell;
                    if (InRoom(next % Cols, next / Cols))
                    {
                        reached = next;
                        break;
                    }
                    queue.Add(next);
                }
            }
            var path = new List<Vec2d>();
            for (int cell = reached; cell >= 0; cell = from[cell] == cell ? -1 : from[cell]) path.Add(CellCentre(cell % Cols, cell / Cols));
            path.Reverse();
            maze.PathCells = path.Count - 1;
            maze.Treasure = CellCentre(RoomCol + RoomSize / 2, RoomRow + RoomSize / 2);
            path.Add(maze.Treasure);
            maze.PathToTreasure = path.ToArray();
            maze.Start = CellCentre(startCell, 0);
            return maze;
        }

        /// <summary>The coins and the outline of the kept maze.</summary>
        private void Finish()
        {
            var coins = new List<CollectibleSpec>();
            coins.Add(new CollectibleSpec(CollectibleKind.Credit, Treasure));
            AddRing(coins, Treasure, RingA, RingACoins, 0.5 * Math.PI);
            AddRing(coins, Treasure, RingB, RingBCoins, 0.0);
            TreasureCoins = coins.Count;

            int startCol = Cols / 2;
            int deadEnds = 0;
            for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
            {
                if (InRoom(c, r) || (r == 0 && c == startCol)) continue;
                int links = 0;
                for (int dir = 0; dir < 4; dir++)
                {
                    if (Linked(c, r, dir)) links++;
                }
                Vec2d centre = CellCentre(c, r);
                if (links == 1)
                {
                    deadEnds++;
                    for (int dir = 0; dir < 4; dir++)
                        coins.Add(new CollectibleSpec(CollectibleKind.Credit, new Vec2d(centre.X + Dx[dir] * CacheOffset, centre.Y + Dy[dir] * CacheOffset)));
                }
                else if ((c + 2 * r) % 3 == 0)
                {
                    coins.Add(new CollectibleSpec(CollectibleKind.Credit, centre));
                }
            }
            DeadEnds = deadEnds;
            Coins = coins.ToArray();
            Outline = Trace();
        }

        private static void AddRing(List<CollectibleSpec> coins, Vec2d centre, double radius, int count, double phase)
        {
            for (int k = 0; k < count; k++)
            {
                double a = phase + 2.0 * Math.PI * k / count;
                coins.Add(new CollectibleSpec(CollectibleKind.Credit, new Vec2d(centre.X + radius * Math.Cos(a), centre.Y + radius * Math.Sin(a))));
            }
        }

        /// <summary>World x of the lattice line i (0 to LatticeCols): walls are Wall wide, cells Pitch - Wall.</summary>
        private static double LineX(int i) => -0.5 * Width + (i / 2) * Pitch + ((i & 1) == 1 ? Wall : 0.0);

        private static double LineY(int j) => -0.5 * Height + (j / 2) * Pitch + ((j & 1) == 1 ? Wall : 0.0);

        /// <summary>
        /// The boundary of the open lattice cells as one polygon (the open space on the left of every edge), collinear
        /// points dropped. The open space of a tree maze is simply connected and never touches itself at a corner, so every
        /// lattice vertex starts at most one boundary edge and the edges form a single loop (checked).
        /// </summary>
        private Vec2d[] Trace()
        {
            int stride = LatticeCols + 1;
            var next = new int[stride * (LatticeRows + 1)];
            for (int k = 0; k < next.Length; k++) next[k] = -1;
            int edges = 0, first = -1;
            for (int j = 0; j < LatticeRows; j++)
            for (int i = 0; i < LatticeCols; i++)
            {
                if (!open[j * LatticeCols + i]) continue;
                if (!IsOpen(i, j - 1)) Link(next, j * stride + i, j * stride + i + 1, ref edges, ref first);
                if (!IsOpen(i + 1, j)) Link(next, j * stride + i + 1, (j + 1) * stride + i + 1, ref edges, ref first);
                if (!IsOpen(i, j + 1)) Link(next, (j + 1) * stride + i + 1, (j + 1) * stride + i, ref edges, ref first);
                if (!IsOpen(i - 1, j)) Link(next, (j + 1) * stride + i, j * stride + i, ref edges, ref first);
            }
            var loop = new List<int>();
            int v = first;
            do
            {
                loop.Add(v);
                v = next[v];
            }
            while (v != first && v >= 0 && loop.Count <= edges);
            if (v != first || loop.Count != edges) throw new InvalidOperationException("BonusMaze: the open space is not one simple polygon");

            var points = new List<Vec2d>();
            for (int k = 0; k < loop.Count; k++)
            {
                int a = loop[(k + loop.Count - 1) % loop.Count], b = loop[k], c = loop[(k + 1) % loop.Count];
                bool straight = (a / stride == b / stride && b / stride == c / stride) || (a % stride == b % stride && b % stride == c % stride);
                if (!straight) points.Add(new Vec2d(LineX(b % stride), LineY(b / stride)));
            }
            return points.ToArray();
        }

        private bool IsOpen(int i, int j)
        {
            return i >= 0 && j >= 0 && i < LatticeCols && j < LatticeRows && open[j * LatticeCols + i];
        }

        private static void Link(int[] next, int a, int b, ref int edges, ref int first)
        {
            if (next[a] >= 0) throw new InvalidOperationException("BonusMaze: the open space touches itself at a corner");
            next[a] = b;
            edges++;
            if (first < 0) first = a;
        }
    }
}
