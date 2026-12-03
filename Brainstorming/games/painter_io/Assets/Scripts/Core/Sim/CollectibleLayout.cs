// Bonus level (rule v2.7, docs/BONUS_LEVEL_PLAN.md section 9, designer revision of 2026-12-03): the deterministic coin field
// of a bonus level, built on gameplay structures (BonusLevelKind: Race, Hunt, Mixed).
using System;
using System.Collections.Generic;

namespace PainterIO.Core
{
    /// <summary>
    /// Lays the coins of a bonus level, deterministically from a seed (own Rng, doubles only, a fixed sequence of decisions:
    /// the same seed and kind give the same field bit for bit). Every item is of kind CollectibleKind.Credit (a coin); no
    /// coin lies within BonusLevelRules.StartClear of the start or beyond 'reach'; no two coins are closer than
    /// MinCoinSpacing (a coin that would be is simply not laid, which also handles lines that cross). The field covers what
    /// a 30 s run can reach in every direction, and it is mostly empty: the coins belong to structures.
    /// RACE: RaceLines long continuous lines leave the start area in evenly spread directions (every heading finds one within
    /// a few units), each a chain of sections (straights, sweeping curves, S-bends, zigzags, slaloms and loops) with coins
    /// LineSpacing apart along the path, separated by short coinless gaps that keep the direction (dashes the eye follows).
    /// Each gap is sized so the line keeps LineDensity coins per unit of path (GapMin to GapMax), so every line pays about
    /// the same to a player who follows it. Some sections are hard (curve radius down to HardCurveRadius, about twice the
    /// pawn's turning radius of 0.64 u at 540 deg/s and 6 u/s; zigzag corners up to 109 degrees) and reward a precise steer;
    /// a line may fork into a branch that also runs to the edge. Nothing lies between the lines.
    /// HUNT: an empty field with treasure caches (filled discs, double rings, spirals and grids of 12 to 30 coins) on rings
    /// around the start, richer the farther they are, linked by breadcrumb trails (one coin every CrumbSpacingMin to
    /// CrumbSpacingMax units) from the start area to the first caches and from cache to cache, plus a few poor spots of 2 to
    /// 4 coins.
    /// MIXED: MixedLines race lines that lead to caches: each leg is two short sections, the second one hard, and a cache
    /// (10 coins and more, growing leg after leg) waits at its end as the reward; the line goes on from the far side of the
    /// cache, after a breather gap, toward the next one (MixedLineDensity, a cache counting CacheEatLength per coin).
    /// Tuned with test pilots (CollectibleLayoutTests): a pilot that plays the structure collects 50 to 65 coins in 30 s at
    /// 6 u/s, a straight run in a random direction about a third or less.
    /// </summary>
    public static class CollectibleLayout
    {
        /// <summary>Least distance between two coins of a field (u).</summary>
        public const double MinCoinSpacing = 1.6;

        /// <summary>Distance between consecutive coins along a race line (arc length, u).</summary>
        public const double LineSpacing = 2.2;

        /// <summary>Lattice step of the coins of a cache (u).</summary>
        public const double CacheStep = 1.75;

        /// <summary>Easy curves of a race line never turn tighter than this radius (u).</summary>
        public const double CurveRadius = 2.5;

        /// <summary>Hard (optional, skill) sections turn down to this radius (u): about twice the pawn's turning radius.</summary>
        public const double HardCurveRadius = 1.4;

        /// <summary>
        /// Race and Mixed: coins per unit of path a line keeps on average (the gaps absorb the difference): what a player
        /// who follows a line collects per unit travelled.
        /// </summary>
        public const double LineDensity = 0.295;

        /// <summary>Mixed: the line density of LineDensity's rule, caches included at CacheEatLength per coin.</summary>
        public const double MixedLineDensity = 0.27;

        /// <summary>Mixed: path (u) a player needs per coin of a cache, for the line density.</summary>
        public const double CacheEatLength = 2.6;

        /// <summary>Race: lines leaving the start area.</summary>
        public const int RaceLines = 7;

        /// <summary>Race and Mixed: length of a coin section of a line (u).</summary>
        public const double SectionMin = 14.0, SectionMax = 26.0;

        /// <summary>Race and Mixed: length of the coinless gap between two sections (u).</summary>
        public const double GapMin = 5.0, GapMax = 13.0;

        /// <summary>Mixed: length of a coin section of a line (u), shorter than a race section: a leg is two of them, then a cache.</summary>
        public const double MixedSectionMin = 10.0, MixedSectionMax = 18.0;

        /// <summary>Mixed: longest gap after a cache (u): the breather after the reward.</summary>
        public const double CacheGapMax = 20.0;

        /// <summary>Race: chance that a section end forks a branch (main lines only).</summary>
        public const double ForkChance = 0.12;

        /// <summary>Hunt: distance between two coins of a breadcrumb trail (u).</summary>
        public const double CrumbSpacingMin = 6.5, CrumbSpacingMax = 9.0;

        /// <summary>Hunt: radius of the first ring of caches and the distance between rings (u).</summary>
        public const double HuntFirstRing = 22.0, HuntRingStep = 30.0;

        /// <summary>Mixed: lines leaving the start area.</summary>
        public const int MixedLines = 5;

        private const ulong SeedSalt = 0x434F494E4649454CUL;   // "COINFIEL"

        private enum Section { Straight, Sweep, SBend, Zigzag, Slalom, Loop }

        private enum CacheShape { Disc, DoubleRing, Spiral, Grid }

        /// <summary>
        /// The coins of a field of that kind around 'start' out to 'reach' (see the class summary). Empty when reach is
        /// below BonusLevelRules.StartClear. ArgumentOutOfRangeException for a reach that is not finite or negative or an
        /// unknown kind, ArgumentException for a start that is not finite.
        /// </summary>
        public static CollectibleSpec[] CoinField(ulong seed, Vec2d start, double reach, BonusLevelKind kind)
        {
            if (double.IsNaN(reach) || double.IsInfinity(reach) || reach < 0.0)
                throw new ArgumentOutOfRangeException(nameof(reach), "must be finite and >= 0");
            if (double.IsNaN(start.X) || double.IsNaN(start.Y) || double.IsInfinity(start.X) || double.IsInfinity(start.Y))
                throw new ArgumentException("start must be finite", nameof(start));
            if (kind < BonusLevelKind.Race || kind > BonusLevelKind.Mixed)
                throw new ArgumentOutOfRangeException(nameof(kind), "unknown kind " + (int)kind);
            if (reach < BonusLevelRules.StartClear) return new CollectibleSpec[0];

            var field = new Field(seed ^ SeedSalt ^ ((ulong)(int)kind * 0x9E3779B97F4A7C15UL), start, reach);
            switch (kind)
            {
                case BonusLevelKind.Race: field.Race(); break;
                case BonusLevelKind.Hunt: field.Hunt(); break;
                default: field.Mixed(); break;
            }
            List<Vec2d> coins = field.Coins;
            var result = new CollectibleSpec[coins.Count];
            for (int k = 0; k < coins.Count; k++) result[k] = new CollectibleSpec(CollectibleKind.Credit, coins[k]);
            return result;
        }

        /// <summary>
        /// The field of a bonus level: CoinField(BonusLevelRules.LevelSeed(levelIndex), (0, 0), reach,
        /// BonusLevelRules.KindOf(levelIndex)). Same index, same field (a negative index is a valid, distinct seed).
        /// </summary>
        public static CollectibleSpec[] CoinFieldForLevel(int levelIndex, double reach)
        {
            return CoinField(BonusLevelRules.LevelSeed(levelIndex), Vec2d.Zero, reach, BonusLevelRules.KindOf(levelIndex));
        }

        /// <summary>The state of one CoinField call: the coins laid so far (and a hash grid over them) and the generators.</summary>
        private sealed class Field
        {
            private readonly Rng rng;
            private readonly Vec2d start;
            private readonly double reach;
            private readonly double cell;
            private readonly int side;
            private readonly List<int>[] hash;
            private double density = LineDensity;        // coins per unit of path of the current kind's lines

            public readonly List<Vec2d> Coins = new List<Vec2d>();

            public Field(ulong seed, Vec2d start, double reach)
            {
                rng = new Rng(seed);
                this.start = start;
                this.reach = reach;
                cell = Math.Max(2.0, 2.0 * reach / 512.0);
                side = Math.Max(1, (int)Math.Ceiling(2.0 * reach / cell) + 1);
                hash = new List<int>[side * side];
            }

            // ----------------------------------------------------------------------------------------------------------
            // Race.

            /// <summary>A pen walking a line: position, heading, arc length since the last coin.</summary>
            private struct Pen
            {
                public Vec2d Pos;
                public double Heading;
                public double Phase;
                public double Base;          // the general direction the line keeps
                public bool Out;             // left the field: the line is over
                public double Path;          // path walked by this line so far (sections, gaps, caches at their eating length)
                public int Laid;             // coins laid by this line so far
            }

            public void Race()
            {
                var branches = new List<Pen>();
                double offset = rng.Range(0.0, 2.0 * Math.PI);
                for (int i = 0; i < RaceLines; i++)
                {
                    double a = offset + 2.0 * Math.PI * i / RaceLines + rng.Range(-0.05, 0.05);
                    Pen pen = PenAt(a, BonusLevelRules.StartClear + 0.6);
                    RunLine(ref pen, double.PositiveInfinity, true, branches);
                }
                for (int b = 0; b < branches.Count; b++)
                {
                    Pen pen = branches[b];
                    RunLine(ref pen, double.PositiveInfinity, false, null);
                }
            }

            private Pen PenAt(double angle, double radius)
            {
                var dir = new Vec2d(Math.Cos(angle), Math.Sin(angle));
                return new Pen { Pos = start + dir * radius, Heading = angle, Base = angle, Phase = LineSpacing };
            }

            /// <summary>Sections and gaps until the pen leaves the field or has laid maxLength of sections.</summary>
            private void RunLine(ref Pen pen, double maxLength, bool canFork, List<Pen> branches)
            {
                double laid = 0.0;
                bool first = true;
                while (!pen.Out && laid < maxLength)
                {
                    double length = rng.Range(SectionMin, SectionMax);
                    Section kind = first ? Section.Straight : PickSection();
                    bool hard = !first && rng.NextInt(4) == 0;
                    LaySection(ref pen, kind, length, hard);
                    laid += length;
                    first = false;
                    if (pen.Out) break;
                    if (canFork && branches != null && rng.NextDouble() < ForkChance)
                    {
                        double side = rng.NextInt(2) == 0 ? 1.0 : -1.0;
                        Pen branch = pen;
                        branch.Heading += side * rng.Range(0.6, 0.9);
                        branch.Base += side * rng.Range(0.5, 0.8);
                        branches.Add(branch);
                    }
                    Gap(ref pen);
                }
            }

            private Section PickSection()
            {
                int roll = rng.NextInt(100);
                if (roll < 14) return Section.Straight;
                if (roll < 34) return Section.Sweep;
                if (roll < 52) return Section.SBend;
                if (roll < 70) return Section.Zigzag;
                if (roll < 90) return Section.Slalom;
                return Section.Loop;
            }

            /// <summary>
            /// The coinless gap: straight on, so the next section starts where the eye expects it. Its length brings the
            /// line's coins per unit of path back to LineDensity (clamped to [GapMin, GapMax]), whatever the sections were,
            /// so every line pays about the same to a player who follows it.
            /// </summary>
            private void Gap(ref Pen pen, double max = GapMax)
            {
                double length = pen.Laid / density - pen.Path + rng.Range(-1.0, 1.0);
                if (length < GapMin) length = GapMin;
                if (length > max) length = max;
                // Steer the general direction back outward while nobody sees it.
                pen.Base += rng.Range(-0.15, 0.15);
                Walk(ref pen, length, 0.0, false);
                pen.Phase = LineSpacing;          // the next section starts with a coin
            }

            /// <summary>One section of about 'length' units of path with coins every LineSpacing.</summary>
            private void LaySection(ref Pen pen, Section kind, double length, bool hard)
            {
                double rMin = hard ? HardCurveRadius : CurveRadius;
                double err = Wrap(pen.Heading - pen.Base);
                switch (kind)
                {
                    case Section.Straight:
                        Walk(ref pen, length, 0.0, true);
                        break;
                    case Section.Sweep:
                    {
                        // A long curve that brings the heading back toward the line's direction, overshooting at random.
                        double turn = -err + rng.Range(-1.0, 1.0);
                        if (Math.Abs(turn) < 0.6) turn = turn < 0.0 ? -0.6 : 0.6;
                        if (Math.Abs(turn) > 1.9) turn = Math.Sign(turn) * 1.9;
                        double radius = Math.Max(rMin, Math.Min(9.0, length / Math.Abs(turn)));
                        Walk(ref pen, radius * Math.Abs(turn), Math.Sign(turn) / radius, true);
                        break;
                    }
                    case Section.SBend:
                    {
                        double radius = rng.Range(rMin, rMin + 2.5);
                        double turn = rng.Range(0.7, 1.3);
                        double s = err > 0.0 ? -1.0 : 1.0;
                        Walk(ref pen, radius * turn, s / radius, true);
                        Walk(ref pen, radius * turn, -s / radius, true);
                        break;
                    }
                    case Section.Zigzag:
                    {
                        // Legs of two coins' spacing at alternate turns; a corner turns by 'turn' (harder: sharper).
                        double turn = hard ? rng.Range(1.6, 1.9) : rng.Range(1.0, 1.4);
                        double leg = 2.0 * LineSpacing;
                        int legs = Math.Max(3, (int)Math.Round(length / leg));
                        double s = err > 0.0 ? -1.0 : 1.0;
                        pen.Heading += s * 0.5 * turn;
                        for (int k = 0; k < legs && !pen.Out; k++)
                        {
                            Walk(ref pen, leg, 0.0, true);
                            if (k < legs - 1)
                            {
                                s = -s;
                                pen.Heading += s * turn;
                            }
                        }
                        pen.Heading += -s * 0.5 * turn;
                        break;
                    }
                    case Section.Slalom:
                    {
                        // Alternate arcs: half, full, full, ..., half (the heading ends where it began).
                        double radius = rng.Range(rMin, rMin + 1.5);
                        double turn = hard ? rng.Range(1.1, 1.5) : rng.Range(0.7, 1.1);
                        int arcs = Math.Max(2, (int)Math.Round(length / (radius * turn)));
                        double s = err > 0.0 ? -1.0 : 1.0;
                        Walk(ref pen, radius * turn * 0.5, s / radius, true);
                        for (int k = 0; k < arcs - 1 && !pen.Out; k++)
                        {
                            s = -s;
                            Walk(ref pen, radius * turn, s / radius, true);
                        }
                        Walk(ref pen, radius * turn * 0.5, -s / radius, true);
                        break;
                    }
                    default:
                    {
                        // A full loop (coins where it crosses itself are skipped by the spacing rule), then straight on.
                        double radius = hard ? rng.Range(HardCurveRadius + 0.6, CurveRadius + 0.5) : rng.Range(CurveRadius + 0.5, 4.0);
                        double s = rng.NextInt(2) == 0 ? 1.0 : -1.0;
                        Walk(ref pen, 3.0, 0.0, true);
                        Walk(ref pen, 2.0 * Math.PI * radius, s / radius, true);
                        Walk(ref pen, 3.0, 0.0, true);
                        break;
                    }
                }
            }

            /// <summary>
            /// Moves the pen 'length' units on an arc of signed curvature k (0 = straight), laying a coin each time the
            /// arc length since the last coin reaches LineSpacing when 'lay'. The pen is Out once it is beyond reach.
            /// </summary>
            private void Walk(ref Pen pen, double length, double k, bool lay)
            {
                double remaining = length;
                while (remaining > 1e-9 && !pen.Out)
                {
                    double ds = lay ? Math.Min(remaining, Math.Max(0.0, LineSpacing - pen.Phase)) : Math.Min(remaining, 4.0);
                    if (ds <= 0.0)
                    {
                        if (TryAdd(pen.Pos)) pen.Laid++;
                        pen.Phase = 0.0;
                        continue;
                    }
                    double h0 = pen.Heading;
                    if (Math.Abs(k) < 1e-12)
                    {
                        pen.Pos += new Vec2d(Math.Cos(h0), Math.Sin(h0)) * ds;
                    }
                    else
                    {
                        double h1 = h0 + k * ds;
                        pen.Pos += new Vec2d(Math.Sin(h1) - Math.Sin(h0), Math.Cos(h0) - Math.Cos(h1)) * (1.0 / k);
                        pen.Heading = h1;
                    }
                    remaining -= ds;
                    pen.Path += ds;
                    if (Vec2d.Distance(pen.Pos, start) > reach) pen.Out = true;
                    if (!lay) continue;
                    pen.Phase += ds;
                    if (pen.Phase >= LineSpacing - 1e-9)
                    {
                        if (TryAdd(pen.Pos)) pen.Laid++;
                        pen.Phase = 0.0;
                    }
                }
            }

            // ----------------------------------------------------------------------------------------------------------
            // Hunt.

            private struct Cache
            {
                public Vec2d Centre;
                public double Radius;
                public int Ring;
            }

            public void Hunt()
            {
                var caches = new List<Cache>();
                var parents = new List<int>();     // index of the cache a cache's trail comes from, -1 = the start
                int ring = 0;
                for (double r = HuntFirstRing + rng.Range(-3.0, 3.0); r < reach - 4.0; r += HuntRingStep + rng.Range(-2.0, 2.0), ring++)
                {
                    int count = 3 + ring;
                    double offset = rng.Range(0.0, 2.0 * Math.PI);
                    for (int c = 0; c < count; c++)
                    {
                        double a = offset + 2.0 * Math.PI * (c + rng.Range(-0.25, 0.25)) / count;
                        double rr = r + rng.Range(-3.0, 3.0);
                        int coins = Math.Min(30, 11 + 3 * ring + rng.NextInt(3));
                        var centre = start + new Vec2d(Math.Cos(a), Math.Sin(a)) * rr;
                        double radius = CacheRadius(coins);
                        if (Vec2d.Distance(centre, start) + radius > reach || !FarFromCaches(caches, centre, radius, 8.0)) continue;
                        caches.Add(new Cache { Centre = centre, Radius = radius, Ring = ring });
                        parents.Add(ParentOf(caches, caches.Count - 1));
                        LayCache(centre, coins, PickShape(), rng.Range(0.0, 2.0 * Math.PI));
                    }
                }
                // The trails, after the caches so their crumbs keep clear of the caches' coins.
                for (int c = 0; c < caches.Count; c++)
                {
                    Cache to = caches[c];
                    if (parents[c] < 0)
                    {
                        Vec2d dir = (to.Centre - start).Normalized();
                        Trail(start + dir * (BonusLevelRules.StartClear + 1.5), to.Centre, to.Radius);
                    }
                    else
                    {
                        Cache from = caches[parents[c]];
                        Vec2d dir = (to.Centre - from.Centre).Normalized();
                        Trail(from.Centre + dir * (from.Radius + 3.0), to.Centre, to.Radius);
                    }
                }
                // Poor spots: 2 to 4 coins in the empty space, away from everything.
                int spots = (int)Math.Round(Math.PI * reach * reach / 2500.0);
                for (int s = 0; s < spots; s++)
                {
                    double rr = (BonusLevelRules.StartClear + 6.0) + (reach - BonusLevelRules.StartClear - 8.0) * Math.Sqrt(rng.NextDouble());
                    double a = rng.Range(0.0, 2.0 * Math.PI);
                    Vec2d p = start + new Vec2d(Math.Cos(a), Math.Sin(a)) * rr;
                    int n = 2 + rng.NextInt(3);
                    double turn = rng.Range(0.0, 2.0 * Math.PI);
                    if (!FarFromCaches(caches, p, 3.0, 6.0) || AnyWithin(p, 8.0)) continue;
                    for (int k = 0; k < n; k++)
                    {
                        double ang = turn + k * 2.0 * Math.PI / 3.0;
                        Vec2d q = k == 3 ? p : p + new Vec2d(Math.Cos(ang), Math.Sin(ang)) * CacheStep;
                        TryAdd(q);
                    }
                }
            }

            /// <summary>The cache of the previous ring nearest to cache c (-1, the start, for the first ring).</summary>
            private static int ParentOf(List<Cache> caches, int c)
            {
                int best = -1;
                double bestD = double.PositiveInfinity;
                for (int k = 0; k < c; k++)
                {
                    if (caches[k].Ring != caches[c].Ring - 1) continue;
                    double d = Vec2d.Distance(caches[k].Centre, caches[c].Centre);
                    if (d < bestD)
                    {
                        bestD = d;
                        best = k;
                    }
                }
                return best;
            }

            private static bool FarFromCaches(List<Cache> caches, Vec2d p, double radius, double gap)
            {
                for (int k = 0; k < caches.Count; k++)
                {
                    if (Vec2d.Distance(caches[k].Centre, p) < caches[k].Radius + radius + gap) return false;
                }
                return true;
            }

            /// <summary>Breadcrumbs from 'from' toward a cache, one every CrumbSpacingMin..Max, stopping short of its coins.</summary>
            private void Trail(Vec2d from, Vec2d cacheCentre, double cacheRadius)
            {
                Vec2d d = cacheCentre - from;
                double length = d.Length - cacheRadius - 2.0;
                if (!(length > 0.0)) return;
                Vec2d dir = d * (1.0 / d.Length);
                Vec2d normal = dir.Perp();
                double bend = rng.Range(-0.12, 0.12) * length;       // a slight bow, so a trail is not a ruler line
                double at = 0.0;
                while (at <= length)
                {
                    double t = at / length;
                    Vec2d p = from + dir * at + normal * (bend * 4.0 * t * (1.0 - t));
                    TryAdd(p);
                    at += rng.Range(CrumbSpacingMin, CrumbSpacingMax);
                }
            }

            private CacheShape PickShape()
            {
                int roll = rng.NextInt(4);
                return (CacheShape)roll;
            }

            /// <summary>Radius of a cache of that many coins (the disc of a hexagonal packing at CacheStep, plus a margin).</summary>
            private static double CacheRadius(int coins)
            {
                return CacheStep * Math.Sqrt(coins * 0.866 / Math.PI) + 1.5;
            }

            /// <summary>About 'coins' coins in a dense group of that shape at 'centre'.</summary>
            private int LayCache(Vec2d centre, int coins, CacheShape shape, double turn)
            {
                double c = Math.Cos(turn), s = Math.Sin(turn);
                var local = new List<Vec2d>(coins + 8);
                switch (shape)
                {
                    case CacheShape.Disc:
                    {
                        // The 'coins' hexagonal lattice points nearest the centre (ties: lattice order).
                        var pts = new List<Vec2d>();
                        int span = 5;
                        double h = CacheStep * Math.Sqrt(3.0) * 0.5;
                        for (int j = -span; j <= span; j++)
                            for (int i = -span; i <= span; i++)
                                pts.Add(new Vec2d((i + 0.5 * (j & 1)) * CacheStep, j * h));
                        var centreOf = new Vec2d(0.25 * CacheStep, 0.0);
                        // A total order (distance, then y, then x), so the unstable sort gives one result everywhere.
                        pts.Sort((a, b) =>
                        {
                            int byDistance = (a - centreOf).LengthSq.CompareTo((b - centreOf).LengthSq);
                            if (byDistance != 0) return byDistance;
                            int byY = a.Y.CompareTo(b.Y);
                            return byY != 0 ? byY : a.X.CompareTo(b.X);
                        });
                        for (int k = 0; k < coins && k < pts.Count; k++) local.Add(pts[k]);
                        break;
                    }
                    case CacheShape.DoubleRing:
                    {
                        // Two rings 1.9 u apart, the inner radius chosen so the total is nearest 'coins'.
                        double bestR = 1.5;
                        int bestErr = int.MaxValue;
                        for (double r1 = 1.5; r1 <= 5.0; r1 += 0.1)
                        {
                            int n = RingCount(r1) + RingCount(r1 + 1.9);
                            int e = Math.Abs(n - coins);
                            if (e < bestErr)
                            {
                                bestErr = e;
                                bestR = r1;
                            }
                        }
                        AddRing(local, bestR, 0.0);
                        AddRing(local, bestR + 1.9, 0.5);
                        break;
                    }
                    case CacheShape.Spiral:
                    {
                        // An Archimedean spiral, turns 1.9 u apart, coins 1.8 u apart along it from radius 1.3.
                        double b = 1.9 / (2.0 * Math.PI);
                        double theta = 1.3 / b;
                        for (int k = 0; k < coins; k++)
                        {
                            double r = b * theta;
                            local.Add(new Vec2d(r * Math.Cos(theta), r * Math.Sin(theta)));
                            theta += 1.8 / r;
                        }
                        break;
                    }
                    default:
                    {
                        int cols = (int)Math.Ceiling(Math.Sqrt(coins));
                        int rows = (int)Math.Ceiling(coins / (double)cols);
                        int laid = 0;
                        for (int j = 0; j < rows; j++)
                            for (int i = 0; i < cols && laid < coins; i++, laid++)
                                local.Add(new Vec2d((i - 0.5 * (cols - 1)) * CacheStep, (j - 0.5 * (rows - 1)) * CacheStep));
                        break;
                    }
                }
                int added = 0;
                for (int k = 0; k < local.Count; k++)
                {
                    Vec2d q = local[k];
                    if (TryAdd(new Vec2d(centre.X + q.X * c - q.Y * s, centre.Y + q.X * s + q.Y * c))) added++;
                }
                return added;
            }

            private static int RingCount(double radius) => Math.Max(3, (int)Math.Floor(2.0 * Math.PI * radius / 1.8));

            private static void AddRing(List<Vec2d> into, double radius, double phase)
            {
                int n = RingCount(radius);
                for (int k = 0; k < n; k++)
                {
                    double a = (k + phase) * 2.0 * Math.PI / n;
                    into.Add(new Vec2d(radius * Math.Cos(a), radius * Math.Sin(a)));
                }
            }

            // ----------------------------------------------------------------------------------------------------------
            // Mixed.

            public void Mixed()
            {
                density = MixedLineDensity;
                double offset = rng.Range(0.0, 2.0 * Math.PI);
                var caches = new List<Cache>();
                for (int i = 0; i < MixedLines; i++)
                {
                    double a = offset + 2.0 * Math.PI * i / MixedLines + rng.Range(-0.15, 0.15);
                    Pen pen = PenAt(a, BonusLevelRules.StartClear + 0.6);
                    int leg = 0;
                    while (!pen.Out)
                    {
                        // Two short sections, the second one hard, then the cache as the reward.
                        const int sections = 2;
                        for (int k = 0; k < sections && !pen.Out; k++)
                        {
                            bool last = k == sections - 1;
                            Section kind = leg == 0 && k == 0 ? Section.Straight : (last ? HardSection() : PickSection());
                            LaySection(ref pen, kind, rng.Range(MixedSectionMin, MixedSectionMax), last);
                            if (!pen.Out && !last) Gap(ref pen);
                        }
                        if (pen.Out) break;
                        int coins = Math.Min(30, 10 + 2 * leg + rng.NextInt(3));
                        double radius = CacheRadius(coins);
                        Vec2d dir = new Vec2d(Math.Cos(pen.Heading), Math.Sin(pen.Heading));
                        Vec2d centre = pen.Pos + dir * (radius + 0.5);
                        if (Vec2d.Distance(centre, start) + radius > reach) break;
                        int added = 0;
                        if (FarFromCaches(caches, centre, radius, 4.0))
                        {
                            caches.Add(new Cache { Centre = centre, Radius = radius, Ring = leg });
                            added = LayCache(centre, coins, PickShape(), rng.Range(0.0, 2.0 * Math.PI));
                        }
                        // The line goes on from the far side of the cache, toward its general direction; the cache counts
                        // in the line's density at the path a player needs to eat it.
                        pen.Laid += added;
                        pen.Path += Math.Max(2.0 * radius + 2.5, added * CacheEatLength);
                        pen.Pos = centre + dir * (radius + 2.0);
                        pen.Base += rng.Range(-0.35, 0.35);
                        pen.Heading = pen.Base + rng.Range(-0.3, 0.3);
                        pen.Phase = LineSpacing;
                        if (Vec2d.Distance(pen.Pos, start) > reach) pen.Out = true;
                        else Gap(ref pen, CacheGapMax);
                        leg++;
                    }
                }
            }

            private Section HardSection()
            {
                int roll = rng.NextInt(3);
                return roll == 0 ? Section.Zigzag : (roll == 1 ? Section.Slalom : Section.SBend);
            }

            // ----------------------------------------------------------------------------------------------------------
            // The coins and their hash grid.

            /// <summary>Lays a coin at p unless it is within StartClear of the start, beyond reach, or within MinCoinSpacing of a coin.</summary>
            private bool TryAdd(Vec2d p)
            {
                double d = Vec2d.Distance(p, start);
                if (!(d >= BonusLevelRules.StartClear && d <= reach)) return false;
                if (AnyWithin(p, MinCoinSpacing)) return false;
                int ci = Clamp((int)Math.Floor((p.X - start.X + reach) / cell));
                int cj = Clamp((int)Math.Floor((p.Y - start.Y + reach) / cell));
                int key = cj * side + ci;
                if (hash[key] == null) hash[key] = new List<int>(4);
                hash[key].Add(Coins.Count);
                Coins.Add(p);
                return true;
            }

            /// <summary>True when a coin lies closer than 'distance' to p.</summary>
            private bool AnyWithin(Vec2d p, double distance)
            {
                int reachCells = (int)Math.Ceiling(distance / cell);
                int ci = Clamp((int)Math.Floor((p.X - start.X + reach) / cell));
                int cj = Clamp((int)Math.Floor((p.Y - start.Y + reach) / cell));
                double d2 = distance * distance;
                for (int j = Math.Max(0, cj - reachCells); j <= Math.Min(side - 1, cj + reachCells); j++)
                {
                    for (int i = Math.Max(0, ci - reachCells); i <= Math.Min(side - 1, ci + reachCells); i++)
                    {
                        List<int> bucket = hash[j * side + i];
                        if (bucket == null) continue;
                        for (int e = 0; e < bucket.Count; e++)
                        {
                            if ((Coins[bucket[e]] - p).LengthSq < d2) return true;
                        }
                    }
                }
                return false;
            }

            private int Clamp(int v) => v < 0 ? 0 : (v >= side ? side - 1 : v);

            private static double Wrap(double a)
            {
                while (a > Math.PI) a -= 2.0 * Math.PI;
                while (a < -Math.PI) a += 2.0 * Math.PI;
                return a;
            }
        }
    }
}
