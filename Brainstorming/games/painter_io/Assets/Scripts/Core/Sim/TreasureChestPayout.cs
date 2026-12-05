// Bonus level, rule v2.15 (docs/BONUS_LEVELS_V3.md section 5): the chest of the treasure maze, its payout and the timing
// of its opening sequence. Pure and deterministic; no simulation rule changes (the runtime pays the coins through
// GameSession.AddBonusExtraCoins, they are not items of the field).
using System;

namespace PainterIO.Core
{
    /// <summary>
    /// The treasure chest of the maze. The pawn opens it by touching it (the head within Reach of its centre) while the
    /// level runs; it opens once. It then pays ChestCoins at once plus a time bonus of TimeBonusPerSecond coin per second
    /// left on the clock (TimeBonusFor: the seconds the countdown shows, rounded up like the HUD's m:ss), never twice.
    /// The opening sequence (sequence time t, unscaled seconds since the touch) pays them progressively so the counter rolls
    /// up with the show: the chest coins as the BurstCoins flying coins land on the counter (LandingTime), then the time
    /// bonus counted up one coin at a time from CountStart over CountSeconds; everything is paid at PaidBy, and the level
    /// shows its results at SequenceSeconds. DueAt(t) is what must have been paid by t (never more than Total, Total at
    /// t &gt;= PaidBy).
    /// </summary>
    public sealed class TreasureChestPayout
    {
        /// <summary>Coins the chest pays.</summary>
        public const int ChestCoins = 50;

        /// <summary>Coins of the time bonus per second left.</summary>
        public const int TimeBonusPerSecond = 1;

        /// <summary>The head opens the chest within this distance of its centre (u): the chest's half width plus the head.</summary>
        public const double Reach = 2.6;

        /// <summary>Sequence: the freeze before the lid moves, the lid opening, the burst of the flying coins (s).</summary>
        public const double FreezeSeconds = 0.22, LidSeconds = 0.42, BurstStart = 0.55;

        /// <summary>Flying coins of the burst, launched BurstSpacing apart, each flying FlightSeconds to the counter.</summary>
        public const int BurstCoins = 24;
        public const double BurstSpacing = 0.03, FlightSeconds = 0.78;

        /// <summary>The "+50" pops at PopAt; the time bonus count starts at CountStart, one coin every CountStep, at most CountMaxSeconds.</summary>
        public const double PopAt = 0.72, CountStart = 2.15, CountStep = 0.04, CountMaxSeconds = 1.3, CountMinSeconds = 0.35;

        /// <summary>The results come this long after the last coin was paid.</summary>
        public const double HoldSeconds = 0.85;

        private readonly double duration;

        /// <summary>A chest at centre, in a level of that duration (s).</summary>
        public TreasureChestPayout(Vec2d centre, double duration)
        {
            Centre = centre;
            this.duration = duration > 0.0 && !double.IsInfinity(duration) ? duration : 0.0;
        }

        public Vec2d Centre { get; }

        /// <summary>True once the chest was opened.</summary>
        public bool Opened { get; private set; }

        /// <summary>Simulation time of the opening (NaN before).</summary>
        public double OpenedAt { get; private set; } = double.NaN;

        /// <summary>The time bonus of the opening (0 before).</summary>
        public int TimeBonus { get; private set; }

        /// <summary>Everything the opening pays: ChestCoins + TimeBonus (0 before the opening).</summary>
        public int Total => Opened ? ChestCoins + TimeBonus : 0;

        /// <summary>The most a chest can pay in a level of that duration (the GameSession.BonusExtraCoinsPossible of the maze).</summary>
        public static int MostCoins(double duration)
        {
            return ChestCoins + TimeBonusFor(0.0, duration);
        }

        /// <summary>The time bonus when the chest opens at simTime in a level of that duration: the seconds left, rounded up.</summary>
        public static int TimeBonusFor(double simTime, double duration)
        {
            if (!(duration > 0.0) || double.IsInfinity(duration) || double.IsNaN(simTime)) return 0;
            double left = duration - Math.Max(0.0, simTime);
            if (left <= 0.0) return 0;
            return TimeBonusPerSecond * (int)Math.Ceiling(left - 1e-6);
        }

        /// <summary>True when a head at that position touches the chest.</summary>
        public bool Touches(Vec2d head) => Vec2d.Distance(head, Centre) <= Reach;

        /// <summary>
        /// One check of the running level: opens the chest when the head touches it, the level has not ended and the chest
        /// is still closed. True only for the call that opens it.
        /// </summary>
        public bool TryOpen(Vec2d head, double simTime, bool levelEnded)
        {
            if (Opened || levelEnded || !Touches(head)) return false;
            Opened = true;
            OpenedAt = simTime;
            TimeBonus = TimeBonusFor(simTime, duration);
            return true;
        }

        // ------------------------------------------------------------------------------------------------------------
        // The opening sequence.

        /// <summary>When the flying coin k (0 to BurstCoins - 1) leaves the chest and when it lands on the counter.</summary>
        public static double LaunchTime(int k) => BurstStart + Math.Max(0, Math.Min(BurstCoins - 1, k)) * BurstSpacing;

        public static double LandingTime(int k) => LaunchTime(k) + FlightSeconds;

        /// <summary>Length of the count of a time bonus of n coins (s): CountStep per coin, within [CountMinSeconds, CountMaxSeconds]; 0 for none.</summary>
        public static double CountSeconds(int n)
        {
            if (n <= 0) return 0.0;
            return Math.Max(CountMinSeconds, Math.Min(CountMaxSeconds, n * CountStep));
        }

        /// <summary>Sequence time by which every coin is paid.</summary>
        public double PaidBy => CountStart + CountSeconds(TimeBonus);

        /// <summary>Sequence time at which the level shows its results (the beat of GameDirector.EndBonusLevel).</summary>
        public double SequenceSeconds => PaidBy + HoldSeconds;

        /// <summary>Chest coins due at sequence time t: ChestCoins x the share of the flying coins landed.</summary>
        public static int ChestCoinsDueAt(double t)
        {
            if (double.IsNaN(t) || t < LandingTime(0)) return 0;
            if (t >= LandingTime(BurstCoins - 1)) return ChestCoins;
            int landed = (int)Math.Floor((t - LandingTime(0)) / BurstSpacing) + 1;
            landed = Math.Max(0, Math.Min(BurstCoins, landed));
            return ChestCoins * landed / BurstCoins;
        }

        /// <summary>Time bonus coins counted by sequence time t (from CountStart, evenly over CountSeconds).</summary>
        public int BonusDueAt(double t)
        {
            int n = TimeBonus;
            if (!Opened || n <= 0 || double.IsNaN(t) || t < CountStart) return 0;
            double span = CountSeconds(n);
            if (t >= CountStart + span) return n;
            int counted = (int)Math.Floor((t - CountStart) / span * n) + 1;
            return Math.Max(0, Math.Min(n, counted));
        }

        /// <summary>Everything due at sequence time t (0 before the opening, Total from PaidBy on).</summary>
        public int DueAt(double t)
        {
            if (!Opened) return 0;
            if (t >= PaidBy) return Total;
            return Math.Min(Total, ChestCoinsDueAt(t) + BonusDueAt(t));
        }
    }
}
