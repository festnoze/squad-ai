// Bonus level, rule v2.11 (docs/BONUS_LEVEL_PLAN.md section 10): the track of the runner level. Pure and deterministic.
using System;
using System.Collections.Generic;

namespace PainterIO.Core
{
    /// <summary>
    /// The runner level: a straight track of half width HalfWidth running up (+y), on which the pawn speeds up from
    /// StartFactor to EndFactor times its speed over the level (SimConfig speed ramp) and only steers left and right (the
    /// heading stays within ConeHalfAngleDeg of straight ahead, ExternalController.ConeAxis). The track is cut in segments
    /// of SegmentSeconds of straight run, so a segment grows with the speed and always lasts the same time: each segment
    /// starts with CoinsPerSegment coins on its first CoinShare (a run in one of the three lanes, a diagonal to the next
    /// lane, or a bump toward it) and ends with a coinless gap, where a block may stick out of a side wall across the lane
    /// the coins just ended in (BlockChance): the player has to leave that lane, and the next coins start in a lane the
    /// block leaves free. A block never kills: a head that runs into it is held until it steers around. The track is longer
    /// than a pawn that never steers can run in the level, so its end is never reached. Same seed, same track, bit for bit.
    /// </summary>
    public sealed class BonusTrack
    {
        /// <summary>Half width of the track (u): the side walls are at x = -HalfWidth and x = +HalfWidth.</summary>
        public const double HalfWidth = 6.0;

        /// <summary>Distance between two lanes (u): the lanes are at x = -LaneOffset, 0 and +LaneOffset.</summary>
        public const double LaneOffset = 3.6;

        /// <summary>Speed factor at the start and at the end of the level (SimConfig.SpeedRampStart / SpeedRampEnd).</summary>
        public const double StartFactor = 1.15, EndFactor = 2.4;

        /// <summary>Largest angle (degrees) between the pawn's heading and straight ahead.</summary>
        public const double ConeHalfAngleDeg = 55.0;

        /// <summary>Seconds of straight run a segment lasts, and the time of the first segment's start.</summary>
        public const double SegmentSeconds = 1.5, FirstSegmentTime = 1.2;

        /// <summary>Share of a segment covered by its coins; the rest is the gap.</summary>
        public const double CoinShare = 0.55;

        /// <summary>Coins of a segment.</summary>
        public const int CoinsPerSegment = 4;

        /// <summary>Thickness of a block along the track (u), the chance of a gap to hold one, and where it sits in the gap (share).</summary>
        public const double BlockDepth = 1.2, BlockChance = 0.6, BlockAt = 0.7;

        /// <summary>Amplitude of a bump as a share of LaneOffset, and the shortest coin span (u) that may hold one.</summary>
        public const double BumpShare = 0.6, BumpMinSpan = 7.5;

        /// <summary>Track behind the start and beyond the farthest point a straight run reaches (u).</summary>
        public const double Behind = 5.0, Beyond = 30.0;

        private const ulong SeedSalt = 0x52554E4E45525452UL;   // "RUNNERTR"

        private BonusTrack()
        {
        }

        /// <summary>The outline of the track (a simple polygon, counter-clockwise), blocks included.</summary>
        public Vec2d[] Outline { get; private set; }

        /// <summary>Where the pawn starts (centre lane, Behind above the bottom wall), heading StartHeading.</summary>
        public Vec2d Start { get; private set; }

        /// <summary>Straight ahead: +y.</summary>
        public double StartHeading => 0.5 * Math.PI;

        /// <summary>The coins, from the start to the end of the track.</summary>
        public CollectibleSpec[] Coins { get; private set; }

        /// <summary>y of the bottom and top walls (the track is centred on the origin).</summary>
        public double Bottom { get; private set; }
        public double Top { get; private set; }

        /// <summary>Half size of a square arena that holds the track.</summary>
        public double ArenaHalfSize { get; private set; }

        /// <summary>Blocks of the track.</summary>
        public int Blocks { get; private set; }

        /// <summary>x of a lane (0 left, 1 centre, 2 right).</summary>
        public static double LaneX(int lane) => (lane - 1) * LaneOffset;

        /// <summary>
        /// Distance (u) a pawn that never steers covers in t seconds of a level of that length:
        /// v (s0 t + (s1 - s0) t^2 / (2 T)) up to T, then at the end speed.
        /// </summary>
        public static double NominalDistance(double pawnSpeed, double duration, double t)
        {
            if (!(t > 0.0) || !(duration > 0.0)) return 0.0;
            double u = Math.Min(t, duration);
            double d = pawnSpeed * (StartFactor * u + (EndFactor - StartFactor) * u * u / (2.0 * duration));
            if (t > duration) d += pawnSpeed * EndFactor * (t - duration);
            return d;
        }

        /// <summary>The track of that seed for a pawn of that base speed and a level of that length (both finite and &gt; 0).</summary>
        public static BonusTrack Generate(ulong seed, double pawnSpeed, double duration)
        {
            if (!(pawnSpeed > 0.0) || double.IsInfinity(pawnSpeed)) throw new ArgumentOutOfRangeException(nameof(pawnSpeed));
            if (!(duration > 0.0) || double.IsInfinity(duration)) throw new ArgumentOutOfRangeException(nameof(duration));
            var rng = new Rng(seed ^ SeedSalt);
            double length = Behind + NominalDistance(pawnSpeed, duration, duration) + Beyond;
            double bottom = -0.5 * length, top = 0.5 * length;
            double startY = bottom + Behind;

            var coins = new List<CollectibleSpec>();
            var leftBlocks = new List<Vec2d>();    // (inner edge x, bottom y) of the blocks on the left wall, ascending y
            var rightBlocks = new List<Vec2d>();
            int lane = 1;
            int segments = (int)Math.Floor((duration - FirstSegmentTime) / SegmentSeconds);
            for (int k = 0; k < segments; k++)
            {
                double t0 = FirstSegmentTime + k * SegmentSeconds;
                double y0 = startY + NominalDistance(pawnSpeed, duration, t0);
                double y1 = startY + NominalDistance(pawnSpeed, duration, t0 + SegmentSeconds);
                double span = (y1 - y0) * CoinShare;
                double gap = (y1 - y0) - span;

                // The coins: a run in the lane, a diagonal to a neighbouring lane, or a bump toward it and back.
                int roll = rng.NextInt(10);
                int toward = lane == 0 ? 1 : lane == 2 ? 1 : (rng.NextInt(2) == 0 ? 0 : 2);
                bool diagonal = roll >= 5 && roll < 8;
                bool bump = roll >= 8 && span >= BumpMinSpan;
                for (int i = 0; i < CoinsPerSegment; i++)
                {
                    double u = i / (double)(CoinsPerSegment - 1);
                    double x = LaneX(lane);
                    if (diagonal) x += (LaneX(toward) - LaneX(lane)) * u;
                    else if (bump) x += (LaneX(toward) - LaneX(lane)) * BumpShare * Math.Sin(Math.PI * u);
                    coins.Add(new CollectibleSpec(CollectibleKind.Credit, new Vec2d(x, y0 + span * u)));
                }
                if (diagonal) lane = toward;

                // The gap: maybe a block across the lane the coins ended in; the next coins start in a free lane.
                bool block = k < segments - 1 && rng.NextDouble() < BlockChance;
                if (block)
                {
                    double y = y0 + span + gap * BlockAt;
                    bool fromLeft = lane == 0 || (lane == 1 && rng.NextInt(2) == 0);
                    if (fromLeft)
                    {
                        // Covers the left lane, and the centre lane too when the coins ended there.
                        leftBlocks.Add(new Vec2d(lane == 0 ? -0.5 * LaneOffset : 0.5 * LaneOffset, y));
                        lane = lane == 0 ? 1 : 2;
                    }
                    else
                    {
                        rightBlocks.Add(new Vec2d(lane == 2 ? 0.5 * LaneOffset : -0.5 * LaneOffset, y));
                        lane = lane == 2 ? 1 : 0;
                    }
                }
                else
                {
                    int step = rng.NextInt(4);   // 0: stay, 1 to 3: move to a neighbouring lane
                    if (step != 0) lane = lane == 0 ? 1 : lane == 2 ? 1 : (rng.NextInt(2) == 0 ? 0 : 2);
                }
            }

            // The outline, counter-clockwise: up the right wall around its blocks, down the left wall around its blocks.
            var outline = new List<Vec2d> { new Vec2d(-HalfWidth, bottom), new Vec2d(HalfWidth, bottom) };
            for (int b = 0; b < rightBlocks.Count; b++)
            {
                double x = rightBlocks[b].X, y = rightBlocks[b].Y;
                outline.Add(new Vec2d(HalfWidth, y));
                outline.Add(new Vec2d(x, y));
                outline.Add(new Vec2d(x, y + BlockDepth));
                outline.Add(new Vec2d(HalfWidth, y + BlockDepth));
            }
            outline.Add(new Vec2d(HalfWidth, top));
            outline.Add(new Vec2d(-HalfWidth, top));
            for (int b = leftBlocks.Count - 1; b >= 0; b--)
            {
                double x = leftBlocks[b].X, y = leftBlocks[b].Y;
                outline.Add(new Vec2d(-HalfWidth, y + BlockDepth));
                outline.Add(new Vec2d(x, y + BlockDepth));
                outline.Add(new Vec2d(x, y));
                outline.Add(new Vec2d(-HalfWidth, y));
            }

            return new BonusTrack
            {
                Outline = outline.ToArray(),
                Start = new Vec2d(0.0, startY),
                Coins = coins.ToArray(),
                Bottom = bottom,
                Top = top,
                ArenaHalfSize = Math.Ceiling(0.5 * length + 2.0),
                Blocks = leftBlocks.Count + rightBlocks.Count,
            };
        }
    }
}
