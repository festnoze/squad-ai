// Bonus level (rule v2.6, docs/BONUS_LEVEL_PLAN.md section 3b; spatial index of rule v2.7, section 9.2): the collectible
// items of a round and their pickup sweep, run by Simulation.Step at the end of a tick (section 6 step 3, after the bonus
// spawner). Exists only in a round with SimSetup.Collectibles, so every other round runs none of this code.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PainterIO.Core
{
    /// <summary>
    /// The items of the round and the end of tick sweep. Each living head moved on the straight segment PrevPos -&gt; Pos
    /// during the tick (EventResolver.PosAt is a lerp), covering the tick parameter [0, uStop]. An item is touched when that
    /// segment comes within SimConfig.CollectiblePickupRadius of its centre; the contact instant is the entry root of
    /// |a + s (b - a) - c| = r (s = 0 when the head is already inside at the tick start), at Time = t0 + s uStop dt, so a
    /// straight path gives the same instant at every tick rate. When several heads touch one item in the tick, the earliest
    /// contact wins (ties: the lowest player index). Eliminated players pick nothing. The pickups of a tick are raised as
    /// CollectiblePicked in order of contact instant, then item index. An item is picked once and stays in the list
    /// (Collectible.Taken). The sweep never runs in the tick that ended the round (like the ring and bonus spawners).
    /// Rule v2.7: the items are bucketed once on a uniform grid (BucketSize), so a tick tests only the items whose bucket
    /// meets a head segment's box grown by the pickup radius (plus QueryPad): the candidates are then resolved exactly like
    /// the linear sweep (every living head, ascending player index, then (Time, item index) order), so the picks, the
    /// instants, the order and the hash are those of the linear sweep, which is kept as the reference (LinearSweep).
    /// </summary>
    internal sealed class CollectibleField
    {
        /// <summary>Side of an index bucket (u) when the field is small enough for at most MaxBucketsPerSide buckets per side.</summary>
        public const double BucketSize = 4.0;

        /// <summary>Most buckets per side; a wider field gets wider buckets.</summary>
        public const int MaxBucketsPerSide = 1024;

        /// <summary>
        /// Extra margin (u) of the bucket query beyond the pickup radius: covers the rounding of Contact (a contact found by
        /// its formulas lies within r of the segment up to a few ulps, far below this), so no touched item is ever skipped.
        /// </summary>
        public const double QueryPad = 1e-6;

        private readonly Collectible[] items;
        private readonly List<Pick> picks = new List<Pick>();

        // The index: buckets of side cell over [minX, minX + cols cell) x [minY, minY + rows cell), CSR layout
        // (bucketStart[b] .. bucketStart[b + 1] in bucketItems), the items of a bucket in ascending index.
        private readonly double minX, minY, cell;
        private readonly int cols, rows;
        private readonly int[] bucketStart;
        private readonly int[] bucketItems;
        private readonly int[] seenStamp;          // per item: the sweep stamp it was last gathered in
        private readonly List<int> candidates = new List<int>();
        private int stamp;

        private struct Pick
        {
            public int Item;
            public int Player;
            public double Time;
        }

        /// <summary>Builds the items of SimSetup.Collectibles. Throws ArgumentException on an unknown kind or a non-finite position.</summary>
        public CollectibleField(CollectibleSpec[] specs)
        {
            items = new Collectible[specs.Length];
            double x0 = double.PositiveInfinity, y0 = double.PositiveInfinity;
            double x1 = double.NegativeInfinity, y1 = double.NegativeInfinity;
            for (int k = 0; k < specs.Length; k++)
            {
                CollectibleSpec s = specs[k];
                if (s.Kind < CollectibleKind.Credit || s.Kind > CollectibleKind.Shield)
                    throw new ArgumentException("SimSetup.Collectibles[" + k + "]: unknown kind " + (int)s.Kind, nameof(specs));
                if (double.IsNaN(s.Pos.X) || double.IsNaN(s.Pos.Y) || double.IsInfinity(s.Pos.X) || double.IsInfinity(s.Pos.Y))
                    throw new ArgumentException("SimSetup.Collectibles[" + k + "]: position must be finite", nameof(specs));
                items[k] = new Collectible(k, s);
                if (s.Pos.X < x0) x0 = s.Pos.X;
                if (s.Pos.Y < y0) y0 = s.Pos.Y;
                if (s.Pos.X > x1) x1 = s.Pos.X;
                if (s.Pos.Y > y1) y1 = s.Pos.Y;
            }
            Items = new ReadOnlyCollection<Collectible>(items);
            Left = items.Length;

            if (items.Length == 0)
            {
                x0 = y0 = 0.0;
                x1 = y1 = 0.0;
            }
            // Buckets: side BucketSize, widened so neither side exceeds MaxBucketsPerSide (the extent is finite: every
            // position is). The range covers [x0, x1] with a margin of one bucket on the high side.
            double extent = Math.Max(x1 - x0, y1 - y0);
            cell = Math.Max(BucketSize, extent / (MaxBucketsPerSide - 1));
            minX = x0;
            minY = y0;
            cols = Math.Min(MaxBucketsPerSide, (int)Math.Floor((x1 - x0) / cell) + 1);
            rows = Math.Min(MaxBucketsPerSide, (int)Math.Floor((y1 - y0) / cell) + 1);
            int buckets = cols * rows;
            bucketStart = new int[buckets + 1];
            bucketItems = new int[items.Length];
            var bucketOf = new int[items.Length];
            for (int k = 0; k < items.Length; k++)
            {
                int b = BucketIndex(ColOf(items[k].Pos.X), RowOf(items[k].Pos.Y));
                bucketOf[k] = b;
                bucketStart[b + 1]++;
            }
            for (int b = 0; b < buckets; b++) bucketStart[b + 1] += bucketStart[b];
            var fill = new int[buckets];
            for (int k = 0; k < items.Length; k++)
            {
                int b = bucketOf[k];
                bucketItems[bucketStart[b] + fill[b]++] = k;   // ascending k within a bucket
            }
            seenStamp = new int[items.Length];
        }

        /// <summary>Every item, in SimSetup.Collectibles order (taken ones included).</summary>
        public IReadOnlyList<Collectible> Items { get; }

        /// <summary>Items still on the field.</summary>
        public int Left { get; private set; }

        /// <summary>Number of items (taken ones included).</summary>
        public int Count => items.Length;

        /// <summary>The item of that index (hash).</summary>
        public Collectible this[int index] => items[index];

        /// <summary>
        /// Test hook: true runs the reference linear sweep (every item against every head) instead of the bucket index.
        /// Both give the same result; the tests compare them (through reflection, Core has no InternalsVisibleTo).
        /// </summary>
        internal bool LinearSweep { get; set; }

        /// <summary>
        /// The end of tick sweep: t0 = the tick start time, uStop = the tick parameter the state was frozen at (the head
        /// segments PrevPos -&gt; Pos cover [0, uStop]).
        /// </summary>
        public void Run(Simulation sim, double t0, double uStop)
        {
            if (Left == 0) return;
            IReadOnlyList<PlayerState> players = sim.Players;
            double r = sim.Config.CollectiblePickupRadius;
            double span = uStop * sim.Config.Dt;
            picks.Clear();
            if (LinearSweep)
            {
                for (int k = 0; k < items.Length; k++) Resolve(k, players, r, t0, span);
            }
            else
            {
                Gather(players, r);
                for (int q = 0; q < candidates.Count; q++) Resolve(candidates[q], players, r, t0, span);
                candidates.Clear();
            }
            for (int q = 0; q < picks.Count; q++)
            {
                Pick pick = picks[q];
                Collectible item = items[pick.Item];
                item.Take(pick.Time, pick.Player);
                Left--;
                sim.Emit(new SimEvent
                {
                    Type = SimEventType.CollectiblePicked, Time = pick.Time, Player = pick.Player, Point = item.Pos,
                    Other = (int)item.Kind, Value = item.Index,
                });
            }
            picks.Clear();
        }

        private int domainVersion = -1;   // OwnerGrid.Version at the last RunDomain sweep

        /// <summary>
        /// Rule v2.11 (SimConfig.CollectByDomain, bonus loop level): every item still on the field whose cell belongs to a
        /// living player is picked up by that player, at the current sim time, in ascending item index (CollectiblePicked,
        /// as a head pickup). Runs after Run, and only when the ownership grid changed since the last sweep (a capture, a
        /// trait that grows a domain), so a tick without a capture costs one comparison.
        /// </summary>
        public void RunDomain(Simulation sim)
        {
            if (Left == 0) return;
            OwnerGrid grid = sim.Grid;
            if (grid.Version == domainVersion) return;
            domainVersion = grid.Version;
            IReadOnlyList<PlayerState> players = sim.Players;
            for (int k = 0; k < items.Length; k++)
            {
                Collectible item = items[k];
                if (item.Taken) continue;
                byte owner = grid.OwnerAt(item.Pos);
                if (owner == OwnerGrid.Neutral || owner == OwnerGrid.Void) continue;
                int who = owner - 1;
                if (who < 0 || who >= players.Count || !players[who].Alive) continue;
                item.Take(sim.Time, who);
                Left--;
                sim.Emit(new SimEvent
                {
                    Type = SimEventType.CollectiblePicked, Time = sim.Time, Player = who, Point = item.Pos,
                    Other = (int)item.Kind, Value = item.Index,
                });
            }
        }

        /// <summary>
        /// The candidates of the tick, in ascending item index: every item still on the field whose bucket meets the box of
        /// a living head's segment grown by r + QueryPad. Any item a head touches is among them.
        /// </summary>
        private void Gather(IReadOnlyList<PlayerState> players, double r)
        {
            candidates.Clear();
            unchecked { stamp++; }
            if (stamp == 0)
            {
                Array.Clear(seenStamp, 0, seenStamp.Length);
                stamp = 1;
            }
            double pad = r + QueryPad;
            for (int i = 0; i < players.Count; i++)
            {
                PlayerState p = players[i];
                if (!p.Alive) continue;
                Vec2d a = p.PrevPos, b = p.Pos;
                double lx = Math.Min(a.X, b.X) - pad, hx = Math.Max(a.X, b.X) + pad;
                double ly = Math.Min(a.Y, b.Y) - pad, hy = Math.Max(a.Y, b.Y) + pad;
                if (!(hx >= minX && hy >= minY)) continue;                         // also skips NaN boxes
                if (!(lx <= minX + cols * cell && ly <= minY + rows * cell)) continue;
                int c0 = ColOf(lx), c1 = ColOf(hx), r0 = RowOf(ly), r1 = RowOf(hy);
                for (int row = r0; row <= r1; row++)
                {
                    for (int col = c0; col <= c1; col++)
                    {
                        int bucket = BucketIndex(col, row);
                        for (int e = bucketStart[bucket]; e < bucketStart[bucket + 1]; e++)
                        {
                            int k = bucketItems[e];
                            if (seenStamp[k] == stamp || items[k].Taken) continue;
                            seenStamp[k] = stamp;
                            candidates.Add(k);
                        }
                    }
                }
            }
            if (candidates.Count > 1) candidates.Sort();
        }

        /// <summary>The linear sweep's work for one item: the earliest contact of any living head (ties: the lowest index), queued in (Time, item index) order.</summary>
        private void Resolve(int k, IReadOnlyList<PlayerState> players, double r, double t0, double span)
        {
            Collectible item = items[k];
            if (item.Taken) return;
            double best = double.PositiveInfinity;
            int who = -1;
            for (int i = 0; i < players.Count; i++)
            {
                PlayerState p = players[i];
                if (!p.Alive) continue;
                if (!Contact(p.PrevPos, p.Pos, item.Pos, r, out double s)) continue;
                if (s < best)
                {
                    best = s;
                    who = i;
                }
            }
            if (who < 0) return;
            // Insertion in (Time, item index) order; items are visited in ascending index, so equal times keep it.
            var pick = new Pick { Item = k, Player = who, Time = t0 + best * span };
            int at = picks.Count;
            while (at > 0 && picks[at - 1].Time > pick.Time) at--;
            picks.Insert(at, pick);
        }

        /// <summary>Bucket column of x, clamped to [0, cols - 1].</summary>
        private int ColOf(double x)
        {
            double f = Math.Floor((x - minX) / cell);
            if (!(f > 0.0)) return 0;
            return f >= cols - 1 ? cols - 1 : (int)f;
        }

        /// <summary>Bucket row of y, clamped to [0, rows - 1].</summary>
        private int RowOf(double y)
        {
            double f = Math.Floor((y - minY) / cell);
            if (!(f > 0.0)) return 0;
            return f >= rows - 1 ? rows - 1 : (int)f;
        }

        private int BucketIndex(int col, int row) => row * cols + col;

        /// <summary>
        /// First parameter s in [0, 1] where the segment a -&gt; b is within r of c: 0 when a is already within r, else the
        /// entry root of |a + s (b - a) - c| = r. False when the segment never comes that close.
        /// </summary>
        internal static bool Contact(Vec2d a, Vec2d b, Vec2d c, double r, out double s)
        {
            s = 0.0;
            Vec2d f = a - c;
            double cc = f.LengthSq - r * r;
            if (cc <= 0.0) return true;
            Vec2d d = b - a;
            double aa = d.LengthSq;
            if (!(aa > 0.0)) return false;
            double bb = Vec2d.Dot(f, d);
            if (bb >= 0.0) return false;                     // moving away from (or tangent past) the centre
            double disc = bb * bb - aa * cc;
            if (disc < 0.0) return false;
            double root = (-bb - Math.Sqrt(disc)) / aa;      // entry root (cc > 0 and bb < 0 give root > 0)
            if (root > 1.0) return false;
            s = root < 0.0 ? 0.0 : root;
            return true;
        }
    }
}
