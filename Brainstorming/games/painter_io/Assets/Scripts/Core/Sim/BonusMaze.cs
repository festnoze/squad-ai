// Bonus level, rule v2.15 (docs/BONUS_LEVELS_V3.md section 5): the TREASURE MAZE. Pure and deterministic.
using System;
using System.Collections.Generic;

namespace PainterIO.Core
{
    /// <summary>
    /// The treasure maze: Cols x Rows cells of pitch Pitch separated by walls Wall thick, with a treasure room of
    /// RoomSize x RoomSize open cells in the middle that holds the chest (TreasureChestPayout). The corridors around the
    /// room form a perfect maze (a spanning tree of the cells outside the room, grown from the start with a bias for long
    /// winding corridors, Winding) and the room has exactly ONE door, so there is exactly one way between two places, no
    /// wall stands alone and the open space is one simple polygon (Outline), the arena of the level (ArenaPolygon): the
    /// pawn slides along the walls. The pawn starts on the rim (the bottom middle cell), heading up into the maze.
    /// The door is the one of the room's RoomSize x 4 possible doors whose way from the start is MinPathCells to
    /// MaxPathCells cells long (picked at random among those); among the mazes of the seeds seed, seed + 1... the first one
    /// that has such a door is kept (the closest one after SeedTries).
    /// Coins: VERY FEW, one single coin in each of the deepest dead ends (at most MaxCoins, two of them never closer than
    /// CoinMinCells cells apart in the maze): a consolation for a wrong turn, never on the way to the room. Same seed, same
    /// maze, bit for bit.
    /// </summary>
    public sealed class BonusMaze
    {
        public const int Cols = 13, Rows = 15, RoomSize = 3;

        /// <summary>Distance between two cell centres and thickness of a wall (u); a corridor is Pitch - Wall wide.</summary>
        public const double Pitch = 5.0, Wall = 1.0;

        /// <summary>Accepted length of the way from the start to the room (cells, the first room cell included), and the seeds tried for it.</summary>
        public const int MinPathCells = 28, MaxPathCells = 42, SeedTries = 64;

        /// <summary>Chance of the carving to go on from the newest cell (long winding corridors) instead of a random one (branches).</summary>
        public const double Winding = 0.72;

        /// <summary>Most coins in the maze (one per chosen dead end), and the least distance between two of them along the corridors (cells).</summary>
        public const int MaxCoins = 8, CoinMinCells = 4;

        /// <summary>A dead end holds a coin only when it lies at least this many cells off the way to the room (a real wrong turn).</summary>
        public const int CoinMinDepth = 2;

        private const ulong SeedSalt = 0x5452454153555245UL;   // "TREASURE"
        private const int LatticeCols = 2 * Cols + 1, LatticeRows = 2 * Rows + 1;
        public const int RoomCol = (Cols - RoomSize) / 2, RoomRow = (Rows - RoomSize) / 2;
        public const int StartCol = Cols / 2, StartRow = 0;
        private static readonly int[] Dx = { 1, 0, -1, 0 };
        private static readonly int[] Dy = { 0, 1, 0, -1 };

        private bool[] open;   // lattice cells: (2c + 1, 2r + 1) is the cell (c, r), the even ones are wall slots and posts
        private int[] distFromStart;   // corridor steps from the start cell (room cells: through the door)
        private int doorCell = -1, doorDir = -1;   // the outside cell of the door and the direction from it into the room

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

        /// <summary>Where the pawn starts (centre of the bottom middle cell, on the rim), heading up.</summary>
        public Vec2d Start { get; private set; }
        public double StartHeading => 0.5 * Math.PI;

        /// <summary>Centre of the treasure room: where the chest stands.</summary>
        public Vec2d Treasure { get; private set; }

        /// <summary>The coins (single coins in dead ends), in the order of the cells row by row.</summary>
        public CollectibleSpec[] Coins { get; private set; }

        /// <summary>The cells (index r x Cols + c) that hold a coin, in the order of Coins.</summary>
        public int[] CoinCells { get; private set; }

        /// <summary>Cells from the start to the room (the first room cell included).</summary>
        public int PathCells { get; private set; }

        /// <summary>The way from the start to the treasure: the centres of its cells (the first room cell included), then the room centre.</summary>
        public Vec2d[] PathToTreasure { get; private set; }

        /// <summary>The cells of the way (index r x Cols + c), from the start cell to the first room cell.</summary>
        public int[] PathCellIndices { get; private set; }

        /// <summary>Dead ends of the maze (cells with one link, the start excluded).</summary>
        public int DeadEnds { get; private set; }

        /// <summary>The outside cell of the room's only door (index r x Cols + c) and the direction from it into the room (0 +x, 1 +y, 2 -x, 3 -y).</summary>
        public int DoorCell => doorCell;
        public int DoorDirection => doorDir;

        /// <summary>Centre of the cell (c, r).</summary>
        public static Vec2d CellCentre(int c, int r)
        {
            return new Vec2d(-0.5 * Width + c * Pitch + 0.5 * (Pitch + Wall), -0.5 * Height + r * Pitch + 0.5 * (Pitch + Wall));
        }

        /// <summary>The cell (index r x Cols + c) under a point, -1 outside the grid of cells.</summary>
        public static int CellAt(Vec2d p)
        {
            int c = (int)Math.Floor((p.X + 0.5 * Width - 0.5 * Wall) / Pitch);
            int r = (int)Math.Floor((p.Y + 0.5 * Height - 0.5 * Wall) / Pitch);
            if (c < 0 || r < 0 || c >= Cols || r >= Rows) return -1;
            return r * Cols + c;
        }

        /// <summary>True when the cells (c, r) and its neighbour in direction dir (0 +x, 1 +y, 2 -x, 3 -y) are linked.</summary>
        public bool Linked(int c, int r, int dir)
        {
            int nc = c + Dx[dir], nr = r + Dy[dir];
            if (c < 0 || r < 0 || c >= Cols || r >= Rows || nc < 0 || nr < 0 || nc >= Cols || nr >= Rows) return false;
            return open[(2 * r + 1 + Dy[dir]) * LatticeCols + 2 * c + 1 + Dx[dir]];
        }

        /// <summary>Links of the cell (c, r) (room cells count their links inside the room).</summary>
        public int LinkCount(int c, int r)
        {
            int links = 0;
            for (int dir = 0; dir < 4; dir++)
            {
                if (Linked(c, r, dir)) links++;
            }
            return links;
        }

        /// <summary>Corridor steps from the start cell to the cell (index r x Cols + c); -1 for a cell the start cannot reach (never in a valid maze).</summary>
        public int StepsFromStart(int cell) => cell >= 0 && cell < distFromStart.Length ? distFromStart[cell] : -1;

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
                var rng = new Rng(s);
                BonusMaze maze = Carve(rng);
                int miss = maze.PickDoor(rng);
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

        private static int Index(int c, int r) => r * Cols + c;

        /// <summary>A perfect maze over the cells outside the room, grown from the start (growing tree); the room stays shut.</summary>
        private static BonusMaze Carve(Rng rng)
        {
            var maze = new BonusMaze { open = new bool[LatticeCols * LatticeRows] };
            bool[] open = maze.open;
            for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++) open[(2 * r + 1) * LatticeCols + 2 * c + 1] = true;
            // The room: one open block, its inner wall slots and posts included.
            for (int j = 2 * RoomRow + 1; j <= 2 * (RoomRow + RoomSize - 1) + 1; j++)
            for (int i = 2 * RoomCol + 1; i <= 2 * (RoomCol + RoomSize - 1) + 1; i++) open[j * LatticeCols + i] = true;

            var visited = new bool[Cols * Rows];
            for (int r = RoomRow; r < RoomRow + RoomSize; r++)
            for (int c = RoomCol; c < RoomCol + RoomSize; c++) visited[Index(c, r)] = true;   // the room is not carved into
            var active = new List<int>();
            int startCell = Index(StartCol, StartRow);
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
                    int node = Index(nc, nr);
                    if (visited[node]) continue;
                    open[(2 * r + 1 + Dy[dir]) * LatticeCols + 2 * c + 1 + Dx[dir]] = true;
                    visited[node] = true;
                    active.Add(node);
                    carved = true;
                }
                if (!carved) active.RemoveAt(pick);
            }
            maze.Start = CellCentre(StartCol, StartRow);
            maze.Treasure = CellCentre(RoomCol + RoomSize / 2, RoomRow + RoomSize / 2);
            return maze;
        }

        /// <summary>
        /// Opens the room's only door: among the doors whose way from the start falls in [MinPathCells, MaxPathCells], one at
        /// random; else the closest one. Returns how far the way misses the range (0 when it is in it).
        /// </summary>
        private int PickDoor(Rng rng)
        {
            int[] dist = Distances(Index(StartCol, StartRow), false);
            var fits = new List<int>();
            int bestMiss = int.MaxValue, bestDoor = -1;
            for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
            {
                if (InRoom(c, r)) continue;
                for (int dir = 0; dir < 4; dir++)
                {
                    int nc = c + Dx[dir], nr = r + Dy[dir];
                    if (nc < 0 || nr < 0 || nc >= Cols || nr >= Rows || !InRoom(nc, nr)) continue;
                    int cells = dist[Index(c, r)] + 1;
                    int miss = cells < MinPathCells ? MinPathCells - cells : cells > MaxPathCells ? cells - MaxPathCells : 0;
                    int door = Index(c, r) * 4 + dir;
                    if (miss == 0) fits.Add(door);
                    if (miss < bestMiss)
                    {
                        bestMiss = miss;
                        bestDoor = door;
                    }
                }
            }
            int chosen = fits.Count > 0 ? fits[rng.NextInt(fits.Count)] : bestDoor;
            doorCell = chosen / 4;
            doorDir = chosen % 4;
            int dc = doorCell % Cols, dr = doorCell / Cols;
            open[(2 * dr + 1 + Dy[doorDir]) * LatticeCols + 2 * dc + 1 + Dx[doorDir]] = true;
            PathCells = dist[doorCell] + 1;
            return fits.Count > 0 ? 0 : bestMiss;
        }

        /// <summary>Breadth first steps from a cell over the links (the room as open cells when withRoom, else shut).</summary>
        private int[] Distances(int from, bool withRoom)
        {
            var dist = new int[Cols * Rows];
            for (int k = 0; k < dist.Length; k++) dist[k] = -1;
            var queue = new List<int> { from };
            dist[from] = 0;
            for (int q = 0; q < queue.Count; q++)
            {
                int cell = queue[q];
                int c = cell % Cols, r = cell / Cols;
                for (int dir = 0; dir < 4; dir++)
                {
                    if (!Linked(c, r, dir)) continue;
                    int nc = c + Dx[dir], nr = r + Dy[dir];
                    if (!withRoom && InRoom(nc, nr)) continue;
                    int next = Index(nc, nr);
                    if (dist[next] >= 0) continue;
                    dist[next] = dist[cell] + 1;
                    queue.Add(next);
                }
            }
            return dist;
        }

        /// <summary>The way, the coins and the outline of the kept maze.</summary>
        private void Finish()
        {
            int startCell = Index(StartCol, StartRow);
            distFromStart = Distances(startCell, true);

            // The way: back from the door cell to the start along decreasing steps, then the room cell and its centre.
            var cells = new List<int>();
            int cur = doorCell;
            while (true)
            {
                cells.Add(cur);
                if (cur == startCell) break;
                int c = cur % Cols, r = cur / Cols, back = -1;
                for (int dir = 0; dir < 4 && back < 0; dir++)
                {
                    if (!Linked(c, r, dir)) continue;
                    int n = Index(c + Dx[dir], r + Dy[dir]);
                    if (distFromStart[n] == distFromStart[cur] - 1 && !InRoom(n % Cols, n / Cols)) back = n;
                }
                if (back < 0) throw new InvalidOperationException("BonusMaze: the way to the room is broken");
                cur = back;
            }
            cells.Reverse();
            int roomCell = Index(doorCell % Cols + Dx[doorDir], doorCell / Cols + Dy[doorDir]);
            cells.Add(roomCell);
            PathCellIndices = cells.ToArray();
            PathCells = cells.Count - 1;
            var way = new Vec2d[cells.Count + 1];
            for (int k = 0; k < cells.Count; k++) way[k] = CellCentre(cells[k] % Cols, cells[k] / Cols);
            way[cells.Count] = Treasure;
            PathToTreasure = way;

            // How far every cell lies off the way (steps to the nearest cell of the way).
            var onWay = new bool[Cols * Rows];
            foreach (int cell in cells) onWay[cell] = true;
            var depth = new int[Cols * Rows];
            for (int k = 0; k < depth.Length; k++) depth[k] = -1;
            var queue = new List<int>();
            foreach (int cell in cells)
            {
                depth[cell] = 0;
                queue.Add(cell);
            }
            for (int q = 0; q < queue.Count; q++)
            {
                int cell = queue[q];
                int c = cell % Cols, r = cell / Cols;
                for (int dir = 0; dir < 4; dir++)
                {
                    if (!Linked(c, r, dir)) continue;
                    int n = Index(c + Dx[dir], r + Dy[dir]);
                    if (depth[n] >= 0) continue;
                    depth[n] = depth[cell] + 1;
                    queue.Add(n);
                }
            }

            // Dead ends, the deepest first (ties: the farther from the start first, then the lower index).
            var ends = new List<int>();
            for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
            {
                int cell = Index(c, r);
                if (InRoom(c, r) || cell == startCell || LinkCount(c, r) != 1) continue;
                ends.Add(cell);
            }
            DeadEnds = ends.Count;
            ends.Sort((a, b) =>
            {
                if (depth[a] != depth[b]) return depth[b].CompareTo(depth[a]);
                if (distFromStart[a] != distFromStart[b]) return distFromStart[b].CompareTo(distFromStart[a]);
                return a.CompareTo(b);
            });
            var chosen = new List<int>();
            foreach (int cell in ends)
            {
                if (chosen.Count >= MaxCoins) break;
                if (onWay[cell] || depth[cell] < CoinMinDepth) continue;
                bool apart = true;
                int[] from = Distances(cell, true);
                foreach (int other in chosen)
                {
                    if (from[other] < CoinMinCells) apart = false;
                }
                if (apart) chosen.Add(cell);
            }
            chosen.Sort();
            CoinCells = chosen.ToArray();
            var coins = new CollectibleSpec[chosen.Count];
            for (int k = 0; k < chosen.Count; k++) coins[k] = new CollectibleSpec(CollectibleKind.Credit, CellCentre(chosen[k] % Cols, chosen[k] / Cols));
            Coins = coins;
            Outline = Trace();
        }

        /// <summary>|WallDistance| when no wall (or no open space) lies within two lattice squares on each axis: the true distance is then at least that.</summary>
        public const double WallDistanceFar = 5.0;

        /// <summary>
        /// The signed distance to the outline (negative in the open space), from the lattice instead of the polygon's ~280
        /// edges: the open space is the union of the open lattice squares, so a point inside lies at the distance of the
        /// nearest closed square (anything off the lattice is closed) and a point in a wall at the distance of the nearest
        /// open square. Only the 5 x 5 lattice squares around the point are read: a square two or more steps away along an
        /// axis lies at least Pitch (5 u) away on that axis, so the value is exact whenever |distance| &lt; WallDistanceFar,
        /// and is +-WallDistanceFar otherwise. Equal to ArenaPolygon.Distance of Outline in that range (TreasureMazeTests);
        /// about 100 times cheaper, for the ground's wall map (BonusLevelView.WallDistance).
        /// </summary>
        public double WallDistance(Vec2d p)
        {
            int ci = LatticeIndex(p.X + 0.5 * Width), cj = LatticeIndex(p.Y + 0.5 * Height);
            bool inside = IsOpen(ci, cj);
            // The 3 x 3 squares around first: a square outside them lies beyond one of that block's edges, so the nearest
            // one found is exact when it is closer than every edge of the block (the usual case); else the 5 x 5 squares.
            double best = Nearest(p, ci, cj, 1, inside);
            double reach = Math.Min(Math.Min(p.X - Line(ci - 1, Width), Line(ci + 2, Width) - p.X),
                                    Math.Min(p.Y - Line(cj - 1, Height), Line(cj + 2, Height) - p.Y));
            if (best > reach * reach) best = Math.Min(best, Nearest(p, ci, cj, 2, inside));
            double d = double.IsPositiveInfinity(best) ? WallDistanceFar : Math.Min(WallDistanceFar, Math.Sqrt(best));
            return inside ? -d : d;
        }

        /// <summary>Squared distance from p to the nearest lattice square within k squares of (ci, cj) whose openness differs from inside's.</summary>
        private double Nearest(Vec2d p, int ci, int cj, int k, bool inside)
        {
            double best = double.PositiveInfinity;
            for (int j = cj - k; j <= cj + k; j++)
            {
                double dy = Math.Max(Math.Max(Line(j, Height) - p.Y, p.Y - Line(j + 1, Height)), 0.0);
                double dy2 = dy * dy;
                if (dy2 >= best) continue;
                for (int i = ci - k; i <= ci + k; i++)
                {
                    if (IsOpen(i, j) == inside) continue;
                    double dx = Math.Max(Math.Max(Line(i, Width) - p.X, p.X - Line(i + 1, Width)), 0.0);
                    double d2 = dx * dx + dy2;
                    if (d2 < best) best = d2;
                }
            }
            return best;
        }

        /// <summary>The lattice square index along an axis of a coordinate measured from the maze's low edge (any integer off the lattice).</summary>
        private static int LatticeIndex(double u)
        {
            double block = Math.Floor(u / Pitch);
            double within = u - block * Pitch;
            return 2 * (int)block + (within >= Wall ? 1 : 0);
        }

        /// <summary>World coordinate of the lattice line i along an axis of that size (any integer i, the lattice continued outside).</summary>
        private static double Line(int i, double size)
        {
            // The lines near the maze come from a table (the wall map reads them millions of times at level start).
            double[] table = size == Width ? LinesX : size == Height ? LinesY : null;
            int k = i + LinePad;
            if (table != null && k >= 0 && k < table.Length) return table[k];
            return LineAt(i, size);
        }

        private static double LineAt(int i, double size)
        {
            int block = i >= 0 ? i / 2 : -((1 - i) / 2);
            return -0.5 * size + block * Pitch + (i - 2 * block == 1 ? Wall : 0.0);
        }

        private const int LinePad = 8;
        private static readonly double[] LinesX = LineTable(LatticeCols, Width);
        private static readonly double[] LinesY = LineTable(LatticeRows, Height);

        private static double[] LineTable(int squares, double size)
        {
            var t = new double[squares + 1 + 2 * LinePad];
            for (int k = 0; k < t.Length; k++) t[k] = LineAt(k - LinePad, size);
            return t;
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
