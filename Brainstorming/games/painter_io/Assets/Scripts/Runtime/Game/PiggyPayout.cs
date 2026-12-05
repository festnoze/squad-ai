// Rule v2.15 (docs/BONUS_LEVELS_V3.md section 6): what the bursts of the piggy bank level pay. Pure logic (no Unity
// object), driven by PiggyLevelDriver with the simulation's events and tested in EditMode.
using System;

namespace PainterIO.Runtime
{
    /// <summary>
    /// The payout of the piggy bank level. Each piggy bank pays once, at its burst: CoinsPerBurst coins, plus a combo extra
    /// when it bursts within ComboWindow seconds (simulation time) of the previous burst: the streak counts the bursts of
    /// the chain (2 for the second one) and the extra is ComboExtraPerStep x (streak - 1), at most ComboExtraCap. The burst
    /// of the last piggy bank also pays the Jackpot and asks for the early end (Burst.Jackpot). The most the level can pay
    /// (MaxCoins: every piggy bank in one chain, and the jackpot) is GameSession.BonusExtraCoinsPossible.
    /// </summary>
    public sealed class PiggyPayout
    {
        public const int CoinsPerBurst = 8;
        public const int Jackpot = 16;
        public const int ComboExtraPerStep = 1, ComboExtraCap = 7;

        /// <summary>Seconds (simulation time) between two bursts that keep a streak going.</summary>
        public const double ComboWindow = 3.0;

        /// <summary>What one burst pays.</summary>
        public struct Burst
        {
            /// <summary>The player index of the piggy bank.</summary>
            public int Piggy;
            /// <summary>Bursts in the current chain, this one included (1 = no combo).</summary>
            public int Streak;
            public int Coins;
            public int ComboExtra;
            /// <summary>True for the last piggy bank: JackpotCoins are paid and the level ends.</summary>
            public bool Jackpot;
            public int JackpotCoins;
            /// <summary>Everything this burst pays.</summary>
            public int Total => Coins + ComboExtra + JackpotCoins;
        }

        private readonly bool[] burst;
        private double lastBurstTime = double.NegativeInfinity;

        /// <param name="playerCount">Players of the round (the piggy banks are 1 to piggyCount).</param>
        /// <param name="piggyCount">Piggy banks of the round.</param>
        public PiggyPayout(int playerCount, int piggyCount)
        {
            burst = new bool[Math.Max(0, playerCount)];
            PiggyCount = Math.Max(0, Math.Min(piggyCount, playerCount - 1));
        }

        public int PiggyCount { get; }

        /// <summary>Piggy banks burst so far.</summary>
        public int BurstCount { get; private set; }

        /// <summary>Coins paid so far.</summary>
        public int Paid { get; private set; }

        /// <summary>The streak of the last burst (0 before the first).</summary>
        public int Streak { get; private set; }

        /// <summary>True once every piggy bank burst.</summary>
        public bool AllBurst => PiggyCount > 0 && BurstCount >= PiggyCount;

        /// <summary>Piggy banks still whole.</summary>
        public int Left => Math.Max(0, PiggyCount - BurstCount);

        /// <summary>True when that player index is a piggy bank already burst.</summary>
        public bool IsBurst(int piggy) => piggy >= 0 && piggy < burst.Length && burst[piggy];

        /// <summary>The combo extra of a burst with that streak.</summary>
        public static int ComboExtraOf(int streak) => streak <= 1 ? 0 : Math.Min(ComboExtraCap, ComboExtraPerStep * (streak - 1));

        /// <summary>The most a level with that many piggy banks pays: every one in a single chain, and the jackpot.</summary>
        public static int MaxCoins(int piggyCount)
        {
            if (piggyCount <= 0) return 0;
            int total = Jackpot;
            for (int k = 1; k <= piggyCount; k++) total += CoinsPerBurst + ComboExtraOf(k);
            return total;
        }

        /// <summary>
        /// The burst of that piggy bank at that simulation time. False (and nothing paid) for an index that is not a piggy
        /// bank (0 is the human) or one already burst: a piggy bank pays once.
        /// </summary>
        public bool TryBurst(int piggy, double time, out Burst result)
        {
            result = default;
            if (piggy < 1 || piggy > PiggyCount || piggy >= burst.Length || burst[piggy]) return false;
            burst[piggy] = true;
            BurstCount++;
            Streak = time - lastBurstTime <= ComboWindow ? Streak + 1 : 1;
            lastBurstTime = time;
            result.Piggy = piggy;
            result.Streak = Streak;
            result.Coins = CoinsPerBurst;
            result.ComboExtra = ComboExtraOf(Streak);
            if (AllBurst)
            {
                result.Jackpot = true;
                result.JackpotCoins = Jackpot;
            }
            Paid += result.Total;
            return true;
        }
    }
}
