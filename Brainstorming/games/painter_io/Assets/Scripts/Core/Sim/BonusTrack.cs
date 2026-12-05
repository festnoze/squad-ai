// Bonus level, rule v2.15 (docs/BONUS_LEVELS_V3.md section 4): the track of the SLALOM (the rework of the runner of rule
// v2.11). Pure and deterministic: same seed, same track, bit for bit.
using System;
using System.Collections.Generic;

namespace PainterIO.Core
{
    /// <summary>Rule v2.15: a slalom gate, a pair of poles at X - PoleOffset and X + PoleOffset across the line y = Y.</summary>
    public readonly struct SlalomGate
    {
        /// <summary>Centre of the gate.</summary>
        public readonly double X, Y;

        /// <summary>-1: the gate stands in the left half of the corridor, +1: in the right half.</summary>
        public readonly int Side;

        public SlalomGate(double x, double y, int side)
        {
            X = x;
            Y = y;
            Side = side < 0 ? -1 : 1;
        }

        public Vec2d Center => new Vec2d(X, Y);
    }

    /// <summary>
    /// The SLALOM: a winding downhill corridor running up the screen (+y) from a start to a finish line, then a short
    /// run-out closed by the top wall. The corridor is a chain of pieces whose centre x and width blend with a half cosine
    /// from one value to the next; the length of a piece is chosen so that every wall face stays within MaxWallSlope of
    /// +y (about 30 degrees, below the 35 degrees of the spec): a head that meets a wall slides along it and keeps most of
    /// its forward speed, nothing can hold it. Piece kinds, after a straight start: gate pieces (an S bend with two slalom
    /// gates on alternating sides, a coin ribbon weaving through them), chicanes (narrow, three quick bends, a dense
    /// ribbon on the centre line), bowls (wide, one long bend, a safe sparse line in the middle and a dense brave line
    /// from apex to apex close to the walls), a wave (a bend with a ribbon across it) and turbo straights (a turbo strip
    /// with a short ribbon leading onto it); the last piece before the finish is always a turbo straight.
    /// The pawn runs it under SimConfig.Slalom (SlalomSteer, made by CreateSteer / ApplyTo): forward by itself with a
    /// speed ramp from StartFactor to EndFactor reached at the finish (FinishTime, nominal), its x following the player.
    /// </summary>
    public sealed class BonusTrack : ISlalomCorridor
    {
        // ------------------------------------------------------------------------------------------------------------
        // Speed and control.

        /// <summary>Speed factor at the start and at the finish line (SimConfig.SpeedRampStart / SpeedRampEnd).</summary>
        public const double StartFactor = 2.0, EndFactor = 3.4;

        /// <summary>Speed factor of a turbo (SimConfig.BoostSpeedFactor of the level), its seconds, and the length of a strip (u).</summary>
        public const double TurboFactor = 1.4, TurboSeconds = 1.3, TurboLength = 5.0;

        /// <summary>Largest sideways speed of the pawn (u/s) and the cone around +y (SlalomSteer).</summary>
        public const double LateralSpeed = 40.0, ConeHalfAngleDeg = 75.0;

        /// <summary>HeadGrace of the level (u): the pawn never trails there, but a fast tick must stay under it.</summary>
        public const double HeadGrace = 3.0;

        // ------------------------------------------------------------------------------------------------------------
        // Geometry.

        /// <summary>Steepest wall face by construction: |dx/dy| (tan 30.1 degrees).</summary>
        public const double MaxWallSlope = 0.58;

        /// <summary>The limit of the spec: every wall face the pawn can meet is within this angle (degrees) of +y.</summary>
        public const double MaxWallAngleDeg = 35.0;

        /// <summary>Longest wall segment along y (u).</summary>
        public const double SampleStep = 2.5;

        /// <summary>Widths (u): start and run-out, the usual corridor, a chicane, a bowl.</summary>
        public const double StartWidth = 12.0, Width = 11.0, NarrowWidth = 7.0, WideWidth = 16.0;

        /// <summary>The start above the bottom wall, the straight after the start, the run-out after the finish line (u).</summary>
        public const double Behind = 6.0, StartRun = 22.0, RunOut = 60.0;

        /// <summary>Largest |x| of the centre line (u).</summary>
        public const double MaxDrift = 15.0;

        /// <summary>Horizontal distance (u) between a wall and the span a target may take (ISlalomCorridor.SpanAt).</summary>
        public const double SpanInset = 0.9;

        /// <summary>Horizontal distance (u) a coin ribbon keeps from the walls.</summary>
        public const double RibbonInset = 1.4;

        // ------------------------------------------------------------------------------------------------------------
        // Gates and coins.

        /// <summary>Gate pieces (two gates each).</summary>
        public const int GatePieces = 4;

        /// <summary>Gates of a track.</summary>
        public const int GateCount = 2 * GatePieces;

        /// <summary>Poles at X - PoleOffset and X + PoleOffset; a head whose centre crosses y = Y between them passes.</summary>
        public const double PoleOffset = 2.0;

        /// <summary>Gate centre off the corridor centre, as a share of the free half width (half width - RibbonInset).</summary>
        public const double GateShare = 0.55;

        /// <summary>Coins leading into a gate and their spacing (u).</summary>
        public const int GateCoins = 3;
        public const double GateCoinSpacing = 1.8;

        /// <summary>Coins of a chicane and of a bowl's brave and safe lines, of a turbo straight, of the wave, of the start.</summary>
        public const int ChicaneCoins = 7, BraveCoins = 9, SafeCoins = 4, TurboCoins = 4, WaveCoins = 5, StartCoins = 4;

        /// <summary>Brave line of a bowl: share of the free half width at its apexes.</summary>
        public const double BraveShare = 0.9;

        private const ulong SeedSalt = 0x534C414C4F4D5452UL;   // "SLALOMTR"

        private enum Kind { Straight, Gates, Chicane, Bowl, Wave, Turbo }

        private struct Piece
        {
            public Kind Kind;
            public double S0, L, X0, X1, W0, W1;

            public void Eval(double s, out double x, out double w)
            {
                double u = L > 0.0 ? (s - S0) / L : 0.0;
                if (u < 0.0) u = 0.0;
                else if (u > 1.0) u = 1.0;
                double b = 0.5 * (1.0 - Math.Cos(Math.PI * u));
                x = X0 + (X1 - X0) * b;
                w = W0 + (W1 - W0) * b;
            }
        }

        private Piece[] pieces;
        private double[] sampleY, sampleLeft, sampleRight;

        private BonusTrack()
        {
        }

        /// <summary>The outline (a simple polygon, counter-clockwise): bottom wall, right wall up, top wall, left wall down.</summary>
        public Vec2d[] Outline { get; private set; }

        /// <summary>Where the pawn starts (on the centre line, Behind above the bottom wall), heading StartHeading.</summary>
        public Vec2d Start { get; private set; }

        /// <summary>Straight ahead: +y.</summary>
        public double StartHeading => 0.5 * Math.PI;

        /// <summary>The coins (items of kind Credit).</summary>
        public CollectibleSpec[] Coins { get; private set; }

        /// <summary>The slalom gates, from the start to the finish.</summary>
        public SlalomGate[] Gates { get; private set; }

        /// <summary>The turbo strips (SlalomSteer.Turbos).</summary>
        public SlalomTurbo[] Turbos { get; private set; }

        /// <summary>y of the bottom wall, of the finish line and of the top wall (the track is centred on the origin).</summary>
        public double Bottom { get; private set; }
        public double FinishY { get; private set; }
        public double Top { get; private set; }

        /// <summary>Smallest and largest x of the outline.</summary>
        public double MinX { get; private set; }
        public double MaxX { get; private set; }

        /// <summary>Half size of a square arena that holds the track.</summary>
        public double ArenaHalfSize { get; private set; }

        /// <summary>The pawn base speed the track was made for (u/s).</summary>
        public double PawnSpeed { get; private set; }

        /// <summary>Seconds a pawn that only runs forward on the ramp needs from the start to the finish line (SpeedRampSeconds).</summary>
        public double FinishTime { get; private set; }

        /// <summary>Kinds of the pieces in order, as text (logs and tests): S start, G gates, C chicane, B bowl, W wave, T turbo.</summary>
        public string Layout { get; private set; }

        // ------------------------------------------------------------------------------------------------------------
        // Queries.

        /// <summary>
        /// Distance (u) a pawn that only runs forward covers in t seconds from the start: PawnSpeed x (StartFactor t +
        /// (EndFactor - StartFactor) t^2 / (2 FinishTime)) up to FinishTime, then at the end speed.
        /// </summary>
        public double NominalDistance(double t)
        {
            if (!(t > 0.0)) return 0.0;
            double T = FinishTime;
            double u = Math.Min(t, T);
            double d = PawnSpeed * (StartFactor * u + (EndFactor - StartFactor) * u * u / (2.0 * T));
            if (t > T) d += PawnSpeed * EndFactor * (t - T);
            return d;
        }

        /// <summary>Centre x and width of the corridor at y (the analytic curves; the outline samples them).</summary>
        public void CorridorAt(double y, out double centerX, out double width)
        {
            pieces[PieceAt(y)].Eval(y, out centerX, out width);
        }

        /// <summary>Centre x of the corridor at y.</summary>
        public double CenterAt(double y)
        {
            CorridorAt(y, out double x, out _);
            return x;
        }

        /// <summary>x of the left and right walls at y (the outline itself, linear between its vertices; clamped in y).</summary>
        public void WallsAt(double y, out double left, out double right)
        {
            int n = sampleY.Length;
            if (y <= sampleY[0])
            {
                left = sampleLeft[0];
                right = sampleRight[0];
                return;
            }
            if (y >= sampleY[n - 1])
            {
                left = sampleLeft[n - 1];
                right = sampleRight[n - 1];
                return;
            }
            int k = SampleBelow(y);
            double t = (y - sampleY[k]) / (sampleY[k + 1] - sampleY[k]);
            left = sampleLeft[k] + (sampleLeft[k + 1] - sampleLeft[k]) * t;
            right = sampleRight[k] + (sampleRight[k + 1] - sampleRight[k]) * t;
        }

        /// <summary>
        /// ISlalomCorridor: the narrowest span between the walls over [y0, y1] (exact on the outline), each side moved in
        /// by SpanInset. False outside [Bottom, Top].
        /// </summary>
        public bool SpanAt(double y0, double y1, out double left, out double right)
        {
            left = right = 0.0;
            if (double.IsNaN(y0) || double.IsNaN(y1)) return false;
            if (y1 < y0)
            {
                double swap = y0;
                y0 = y1;
                y1 = swap;
            }
            if (y0 < Bottom || y0 > Top) return false;
            if (y1 > Top) y1 = Top;
            WallsAt(y0, out double l0, out double r0);
            WallsAt(y1, out double l1, out double r1);
            left = Math.Max(l0, l1);
            right = Math.Min(r0, r1);
            for (int k = SampleBelow(y0) + 1; k < sampleY.Length && sampleY[k] < y1; k++)
            {
                if (sampleLeft[k] > left) left = sampleLeft[k];
                if (sampleRight[k] < right) right = sampleRight[k];
            }
            left += SpanInset;
            right -= SpanInset;
            return true;
        }

        /// <summary>
        /// Signed distance (u) from p to the outline, negative inside, like Arena.SignedDistance, exact whenever its
        /// magnitude is at most range; beyond, a value of magnitude at least range with the right sign. Cheap: only the
        /// wall segments near p's y are looked at (the wall map of BonusGround reads it for every texel).
        /// </summary>
        public double SignedDistance(Vec2d p, double range)
        {
            if (!(range > 0.0)) range = 1.0;
            double best = double.PositiveInfinity;
            int n = sampleY.Length;
            // Bottom and top walls.
            best = Math.Min(best, SegmentDistance(p, new Vec2d(sampleLeft[0], sampleY[0]), new Vec2d(sampleRight[0], sampleY[0])));
            best = Math.Min(best, SegmentDistance(p, new Vec2d(sampleLeft[n - 1], sampleY[n - 1]), new Vec2d(sampleRight[n - 1], sampleY[n - 1])));
            int k = SampleBelow(p.Y - range);
            for (; k < n - 1 && sampleY[k] <= p.Y + range; k++)
            {
                if (sampleY[k + 1] < p.Y - range) continue;
                best = Math.Min(best, SegmentDistance(p, new Vec2d(sampleLeft[k], sampleY[k]), new Vec2d(sampleLeft[k + 1], sampleY[k + 1])));
                best = Math.Min(best, SegmentDistance(p, new Vec2d(sampleRight[k], sampleY[k]), new Vec2d(sampleRight[k + 1], sampleY[k + 1])));
            }
            bool inside = false;
            if (p.Y > sampleY[0] && p.Y < sampleY[n - 1])
            {
                WallsAt(p.Y, out double left, out double right);
                inside = p.X > left && p.X < right;
            }
            if (double.IsInfinity(best)) best = range;
            return inside ? -best : best;
        }

        /// <summary>The slalom control of this track (SimConfig.Slalom): its lateral speed, cone and turbo strips.</summary>
        public SlalomSteer CreateSteer()
        {
            return new SlalomSteer
            {
                LateralSpeed = LateralSpeed,
                ConeHalfAngleDeg = ConeHalfAngleDeg,
                Turbos = (SlalomTurbo[])Turbos.Clone(),
                TurboSeconds = TurboSeconds,
            };
        }

        /// <summary>
        /// Sets up a config for this track: the arena (half size, no corner, the outline, a cell size giving at most
        /// gridCells cells per side), the speed ramp (StartFactor to EndFactor over FinishTime), the slalom control, the
        /// turbo factor (BoostSpeedFactor) and HeadGrace. The round length and the rest are the caller's.
        /// </summary>
        public void ApplyTo(SimConfig config, int gridCells = 1536)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            config.ArenaHalfSize = ArenaHalfSize;
            config.ArenaCornerRadius = 0.0;
            config.ArenaBoundary = new ArenaPolygon(Outline, Start);
            config.CellSize = Math.Max(Tuning.CellSize, 2.0 * ArenaHalfSize / Math.Max(16, gridCells));
            config.SpeedRampStart = StartFactor;
            config.SpeedRampEnd = EndFactor;
            config.SpeedRampSeconds = FinishTime;
            config.Slalom = CreateSteer();
            config.BoostSpeedFactor = TurboFactor;
            if (config.HeadGrace < HeadGrace) config.HeadGrace = HeadGrace;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Generation.

        /// <summary>The shortest piece (u) that blends the centre by dx and the width by dw within MaxWallSlope.</summary>
        public static double MinPieceLength(double dx, double dw)
        {
            return Math.PI * (Math.Abs(dx) + 0.5 * Math.Abs(dw)) / (2.0 * MaxWallSlope);
        }

        /// <summary>The track of that seed for a pawn of that base speed (finite and &gt; 0).</summary>
        public static BonusTrack Generate(ulong seed, double pawnSpeed = Tuning.PawnSpeed)
        {
            if (!(pawnSpeed > 0.0) || double.IsInfinity(pawnSpeed)) throw new ArgumentOutOfRangeException(nameof(pawnSpeed));
            var rng = new Rng(seed ^ SeedSalt);
            var list = new List<Piece>();
            var coins = new List<Vec2d>();
            var gates = new List<SlalomGate>();
            var turbos = new List<SlalomTurbo>();
            var layout = new System.Text.StringBuilder("S");

            // Local frame: s = distance above the bottom wall; shifted at the end so the track is centred on y = 0.
            double s = 0.0, x = 0.0, w = StartWidth;
            Add(list, Kind.Straight, ref s, Behind + StartRun, x, x, w, w);
            double startS = Behind;

            // The order: a gate piece first, a turbo straight last, the others shuffled with no kind twice in a row.
            Kind[] middle = { Kind.Gates, Kind.Gates, Kind.Gates, Kind.Chicane, Kind.Chicane, Kind.Bowl, Kind.Bowl, Kind.Turbo, Kind.Wave };
            Kind[] order = null;
            for (int attempt = 0; attempt < 200 && order == null; attempt++)
            {
                var shuffled = (Kind[])middle.Clone();
                for (int k = shuffled.Length - 1; k > 0; k--)
                {
                    int j = rng.NextInt(k + 1);
                    Kind t = shuffled[k];
                    shuffled[k] = shuffled[j];
                    shuffled[j] = t;
                }
                var full = new Kind[shuffled.Length + 2];
                full[0] = Kind.Gates;
                Array.Copy(shuffled, 0, full, 1, shuffled.Length);
                full[full.Length - 1] = Kind.Turbo;
                bool ok = true;
                for (int k = 1; k < full.Length && ok; k++) ok = full[k] != full[k - 1];
                if (ok) order = full;
            }
            if (order == null) order = new[] { Kind.Gates, Kind.Chicane, Kind.Gates, Kind.Bowl, Kind.Turbo, Kind.Gates, Kind.Wave, Kind.Chicane, Kind.Gates, Kind.Bowl, Kind.Turbo };

            // Start: a short line straight ahead.
            for (int k = 0; k < StartCoins; k++) coins.Add(new Vec2d(0.0, startS + 6.0 + 2.0 * k));

            int gateSide = rng.NextInt(2) == 0 ? -1 : 1;
            foreach (Kind kind in order)
            {
                switch (kind)
                {
                    case Kind.Gates:
                    {
                        layout.Append('G');
                        double dx = Sweep(rng, x, 4.0, 7.0);
                        double wTo = Width + (rng.NextDouble() - 0.5);
                        double len = Math.Max(MinPieceLength(dx, wTo - w), 34.0 + 4.0 * rng.NextDouble());
                        Piece p = Add(list, Kind.Gates, ref s, len, x, x + dx, w, wTo);
                        // Two gates on alternating sides; the ribbon f(u) = -side x GateShare x sin(2 pi u) goes through both.
                        int side = gateSide;   // the same for every piece: the gates alternate across pieces too
                        for (int g = 0; g < 2; g++)
                        {
                            double ug = g == 0 ? 0.25 : 0.75;
                            int gs = g == 0 ? -side : side;
                            double gy = p.S0 + ug * p.L;
                            gates.Add(new SlalomGate(RibbonX(p, gy, gs * GateShare), gy, gs));
                            for (int c = 0; c < GateCoins; c++)
                            {
                                double cy = gy - (GateCoins - 1 - c) * GateCoinSpacing;
                                double u = (cy - p.S0) / p.L;
                                coins.Add(new Vec2d(RibbonX(p, cy, -side * GateShare * Math.Sin(2.0 * Math.PI * u)), cy));
                            }
                        }
                        x += dx;
                        w = wTo;
                        break;
                    }
                    case Kind.Chicane:
                    {
                        layout.Append('C');
                        Add(list, Kind.Straight, ref s, Math.Max(MinPieceLength(0.0, NarrowWidth - w), 8.0), x, x, w, NarrowWidth);
                        w = NarrowWidth;
                        int sign = Toward(rng, x);
                        double first = s;
                        for (int b = 0; b < 3; b++)
                        {
                            double dx = sign * (3.0 + rng.NextDouble());
                            Add(list, Kind.Chicane, ref s, Math.Max(MinPieceLength(dx, 0.0), 10.0), x, x + dx, w, w);
                            x += dx;
                            sign = -sign;
                        }
                        // A dense ribbon on the centre line, around the middle of the three bends.
                        double mid = 0.5 * (first + s);
                        for (int c = 0; c < ChicaneCoins; c++)
                        {
                            double cy = mid + (c - 0.5 * (ChicaneCoins - 1)) * 1.8;
                            coins.Add(new Vec2d(Center(list, cy), cy));
                        }
                        Add(list, Kind.Straight, ref s, Math.Max(MinPieceLength(0.0, Width - w), 8.0), x, x, w, Width);
                        w = Width;
                        break;
                    }
                    case Kind.Bowl:
                    {
                        layout.Append('B');
                        Add(list, Kind.Straight, ref s, Math.Max(MinPieceLength(0.0, WideWidth - w), 9.0), x, x, w, WideWidth);
                        w = WideWidth;
                        double dx = Sweep(rng, x, 6.0, 9.0);
                        Piece p = Add(list, Kind.Bowl, ref s, Math.Max(MinPieceLength(dx, 0.0), 28.0), x, x + dx, w, w);
                        int sigma = dx > 0.0 ? 1 : -1;
                        // Brave line, apex to apex: f = sigma x BraveShare x cos(pi u), dense.
                        for (int c = 0; c < BraveCoins; c++)
                        {
                            double u = 0.1 + 0.8 * c / (BraveCoins - 1);
                            double cy = p.S0 + u * p.L;
                            coins.Add(new Vec2d(RibbonX(p, cy, sigma * BraveShare * Math.Cos(Math.PI * u)), cy));
                        }
                        // Safe line in the middle, sparse (never at the crossing of the brave line, u = 0.5).
                        double[] safeU = { 0.2, 0.35, 0.65, 0.8 };
                        for (int c = 0; c < SafeCoins && c < safeU.Length; c++)
                        {
                            double cy = p.S0 + safeU[c] * p.L;
                            coins.Add(new Vec2d(RibbonX(p, cy, 0.0), cy));
                        }
                        x += dx;
                        Add(list, Kind.Straight, ref s, Math.Max(MinPieceLength(0.0, Width - w), 9.0), x, x, w, Width);
                        w = Width;
                        break;
                    }
                    case Kind.Wave:
                    {
                        layout.Append('W');
                        double dx = Sweep(rng, x, 5.0, 8.0);
                        Piece p = Add(list, Kind.Wave, ref s, Math.Max(MinPieceLength(dx, Width - w), 26.0), x, x + dx, w, Width);
                        int sigma = dx > 0.0 ? 1 : -1;
                        // Across the bend, from its outside to its inside.
                        for (int c = 0; c < WaveCoins; c++)
                        {
                            double u = 0.3 + 0.4 * c / (WaveCoins - 1);
                            double cy = p.S0 + u * p.L;
                            coins.Add(new Vec2d(RibbonX(p, cy, -sigma * 0.6 + sigma * 1.2 * (u - 0.3) / 0.4), cy));
                        }
                        x += dx;
                        w = Width;
                        break;
                    }
                    default:
                    {
                        layout.Append('T');
                        Piece p = Add(list, Kind.Turbo, ref s, Math.Max(MinPieceLength(0.0, Width - w), 18.0 + 4.0 * rng.NextDouble()), x, x, w, Width);
                        w = Width;
                        double y0 = p.S0 + 0.45 * p.L;
                        turbos.Add(new SlalomTurbo(x - 0.3 * w, x + 0.3 * w, y0, y0 + TurboLength));
                        for (int c = 0; c < TurboCoins; c++) coins.Add(new Vec2d(x, y0 - (TurboCoins - c) * 2.0));
                        break;
                    }
                }
            }
            double finishS = s;
            Add(list, Kind.Straight, ref s, RunOut, x, x, w, StartWidth);
            double topS = s;

            // Shift to centre the track on y = 0.
            double shift = -0.5 * topS;
            var track = new BonusTrack
            {
                PawnSpeed = pawnSpeed,
                Bottom = shift,
                FinishY = finishS + shift,
                Top = topS + shift,
                Start = new Vec2d(0.0, startS + shift),
                Layout = layout.ToString(),
            };
            Piece[] arr = list.ToArray();
            for (int k = 0; k < arr.Length; k++) arr[k].S0 += shift;
            track.pieces = arr;

            // Wall samples: every piece cut in segments of at most SampleStep along y.
            var ys = new List<double>();
            var ls = new List<double>();
            var rs = new List<double>();
            for (int k = 0; k < arr.Length; k++)
            {
                int segs = Math.Max(1, (int)Math.Ceiling(arr[k].L / SampleStep));
                for (int j = (k == 0 ? 0 : 1); j <= segs; j++)
                {
                    double y = arr[k].S0 + arr[k].L * j / segs;
                    arr[k].Eval(y, out double cx, out double cw);
                    ys.Add(y);
                    ls.Add(cx - 0.5 * cw);
                    rs.Add(cx + 0.5 * cw);
                }
            }
            track.sampleY = ys.ToArray();
            track.sampleLeft = ls.ToArray();
            track.sampleRight = rs.ToArray();

            // Outline, counter-clockwise: bottom-left, up the right wall, down the left wall.
            int n = ys.Count;
            var outline = new List<Vec2d>(2 * n + 1) { new Vec2d(ls[0], ys[0]) };
            double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
            for (int k = 0; k < n; k++)
            {
                outline.Add(new Vec2d(rs[k], ys[k]));
                if (rs[k] > maxX) maxX = rs[k];
                if (ls[k] < minX) minX = ls[k];
            }
            for (int k = n - 1; k >= 1; k--) outline.Add(new Vec2d(ls[k], ys[k]));
            track.Outline = outline.ToArray();
            track.MinX = minX;
            track.MaxX = maxX;
            track.ArenaHalfSize = Math.Ceiling(Math.Max(Math.Max(-track.Bottom, track.Top), Math.Max(-minX, maxX)) + 2.0);

            var specs = new CollectibleSpec[coins.Count];
            for (int k = 0; k < coins.Count; k++) specs[k] = new CollectibleSpec(CollectibleKind.Credit, new Vec2d(coins[k].X, coins[k].Y + shift));
            track.Coins = specs;
            var gateArr = new SlalomGate[gates.Count];
            for (int k = 0; k < gates.Count; k++) gateArr[k] = new SlalomGate(gates[k].X, gates[k].Y + shift, gates[k].Side);
            track.Gates = gateArr;
            var turboArr = new SlalomTurbo[turbos.Count];
            for (int k = 0; k < turbos.Count; k++) turboArr[k] = new SlalomTurbo(turbos[k].X0, turbos[k].X1, turbos[k].Y0 + shift, turbos[k].Y1 + shift);
            track.Turbos = turboArr;

            // Nominal time to the finish on the ramp that ends there: d = v T (s0 + s1) / 2.
            double d = finishS - startS;
            track.FinishTime = 2.0 * d / (pawnSpeed * (StartFactor + EndFactor));
            return track;
        }

        private static Piece Add(List<Piece> list, Kind kind, ref double s, double length, double x0, double x1, double w0, double w1)
        {
            var p = new Piece { Kind = kind, S0 = s, L = length, X0 = x0, X1 = x1, W0 = w0, W1 = w1 };
            list.Add(p);
            s += length;
            return p;
        }

        /// <summary>A bend of amplitude in [min, max], toward the middle when the centre line drifted far.</summary>
        private static double Sweep(Rng rng, double x, double min, double max)
        {
            double a = min + (max - min) * rng.NextDouble();
            int sign = Toward(rng, x);
            if (Math.Abs(x + sign * a) > MaxDrift) sign = -sign;
            return sign * a;
        }

        /// <summary>A side for the next bend: toward the middle with odds growing with the drift, else at random.</summary>
        private static int Toward(Rng rng, double x)
        {
            double pull = Math.Min(0.9, Math.Abs(x) / MaxDrift);
            if (rng.NextDouble() < pull) return x > 0.0 ? -1 : 1;
            return rng.NextInt(2) == 0 ? -1 : 1;
        }

        /// <summary>x at local s of a piece for a lateral share f of its free half width (half width - RibbonInset).</summary>
        private static double RibbonX(Piece p, double s, double f)
        {
            p.Eval(s, out double cx, out double cw);
            return cx + f * Math.Max(0.0, 0.5 * cw - RibbonInset);
        }

        /// <summary>Centre x at local s, looked up in the piece list.</summary>
        private static double Center(List<Piece> list, double s)
        {
            for (int k = list.Count - 1; k >= 0; k--)
            {
                if (s >= list[k].S0)
                {
                    list[k].Eval(s, out double cx, out _);
                    return cx;
                }
            }
            list[0].Eval(s, out double c0, out _);
            return c0;
        }

        /// <summary>The index of the piece that holds y (the first below the track, the last above it).</summary>
        private int PieceAt(double y)
        {
            int lo = 0, hi = pieces.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (pieces[mid].S0 <= y) lo = mid;
                else hi = mid - 1;
            }
            return lo;
        }

        /// <summary>The index k of the last sample with sampleY[k] &lt;= y (0 below the first, n - 2 at the top).</summary>
        private int SampleBelow(double y)
        {
            int lo = 0, hi = sampleY.Length - 2;
            if (y <= sampleY[0]) return 0;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (sampleY[mid] <= y) lo = mid;
                else hi = mid - 1;
            }
            return lo;
        }

        private static double SegmentDistance(Vec2d p, Vec2d a, Vec2d b)
        {
            Vec2d e = b - a;
            double l2 = e.LengthSq;
            double t = l2 > 0.0 ? Vec2d.Dot(p - a, e) / l2 : 0.0;
            if (t < 0.0) t = 0.0;
            else if (t > 1.0) t = 1.0;
            return Vec2d.Distance(p, a + e * t);
        }
    }
}
