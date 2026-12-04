// Bonus level (rule v2.7, docs/BONUS_LEVEL_PLAN.md section 9): the constants of the feature and its pure helpers.
// The runtime reads the trigger through BonusLevelProgress (one place for a future option or remote config).
using System;

namespace PainterIO.Core
{
    /// <summary>
    /// The gameplay structure of a bonus level's coin field (CollectibleLayout.CoinField). Values are stable (seeds, HUD).
    /// </summary>
    public enum BonusLevelKind
    {
        /// <summary>Long coin lines to follow precisely (straights, curves, zigzags, slaloms, loops), nothing between them.</summary>
        Race = 0,
        /// <summary>An empty field with treasure caches, poor spots and breadcrumb trails between them.</summary>
        Hunt = 1,
        /// <summary>Race lines that lead to caches, a cache as the reward at the end of a demanding section.</summary>
        Mixed = 2,
    }

    /// <summary>
    /// The game a bonus level plays (rule v2.11, docs/BONUS_LEVEL_PLAN.md section 10). Values are stable (launch flag, HUD).
    /// </summary>
    public enum BonusLevelMode
    {
        /// <summary>The open field of rule v2.7 (its coin structure is BonusLevelKind). Out of the rotation since v2.11.</summary>
        Field = 0,
        /// <summary>A straight track that speeds up: the pawn only steers left and right (BonusTrack).</summary>
        Runner = 1,
        /// <summary>A maze seen from far above with a treasure room in its middle (BonusMaze).</summary>
        Maze = 2,
        /// <summary>A small arena where the coins are taken by enclosing them in a loop (BonusLoopField).</summary>
        Loop = 3,
    }

    /// <summary>
    /// Rules of the bonus level (v2.7): a level is played right after the victory that makes the won count a multiple of
    /// WinsPerBonusLevel, and only then. A 30 s free run on a field too big to reach its edge (ArenaHalfSizeFor), with coins
    /// laid out to ReachFor around the start in the structure of the level's kind (KindOf: Race, Hunt, Mixed in turn;
    /// CollectibleLayout.CoinFieldForLevel). Coins fill a wallet that buys skill credits
    /// (CoinsPerCredit), speed packs (SpeedPackSeconds of Boost for SpeedPackCoins) and immunity packs (ShieldPackSeconds of
    /// Shield for ShieldPackCoins), each stock clamped to its cap (AddToStock).
    /// </summary>
    public static class BonusLevelRules
    {
        /// <summary>First wins (conquests) per bonus level.</summary>
        public const int WinsPerBonusLevel = 2;

        /// <summary>Length of the level (s, the round's RoundDuration).</summary>
        public const double Duration = 30.0;

        /// <summary>Seconds the ready gate waits for a first input before the level starts on its own.</summary>
        public const double GateSeconds = 3.0;

        /// <summary>Least distance between a coin of the field and the start point (u).</summary>
        public const double StartClear = 3.0;

        /// <summary>Coins one skill credit costs.</summary>
        public const int CoinsPerCredit = 20;

        /// <summary>Coins a speed pack costs.</summary>
        public const int SpeedPackCoins = 20;

        /// <summary>Boost seconds a speed pack adds to the stock (given at the start of the next country round).</summary>
        public const int SpeedPackSeconds = 60;

        /// <summary>Coins an immunity pack costs.</summary>
        public const int ShieldPackCoins = 20;

        /// <summary>Shield seconds an immunity pack adds to the stock (given at the start of the next country round).</summary>
        public const int ShieldPackSeconds = 30;

        /// <summary>Most Boost seconds the stock holds (two speed packs).</summary>
        public const int BoostStockCap = 120;

        /// <summary>Most Shield seconds the stock holds (two immunity packs).</summary>
        public const int ShieldStockCap = 60;

        /// <summary>
        /// Distance (u) the field extends beyond the farthest point the pawn can reach (ArenaHalfSizeFor). Larger than
        /// Tuning.ArenaMargin, so the head never touches the inset border; the view around the pawn is the runtime's business
        /// (its ground covers everything).
        /// </summary>
        public const double EdgeSlack = 10.0;

        private const ulong SeedSalt = 0x424F4E55534C564CUL;   // "BONUSLVL"

        /// <summary>
        /// True when the victory that brought the won count to wonCountAfterTheWin earns a bonus level: wonCount &gt; 0 and
        /// wonCount % winsPerLevel == 0. False for a winsPerLevel below 1.
        /// </summary>
        public static bool IsDueAfterWin(int wonCountAfterTheWin, int winsPerLevel = WinsPerBonusLevel)
        {
            if (winsPerLevel < 1 || wonCountAfterTheWin <= 0) return false;
            return wonCountAfterTheWin % winsPerLevel == 0;
        }

        /// <summary>
        /// The level index of the bonus level earned by that victory: wonCount / winsPerLevel - 1 (0 for the first level).
        /// -1 when no level was earned yet (wonCount below winsPerLevel) or for a winsPerLevel below 1.
        /// </summary>
        public static int LevelIndexFor(int wonCountAfterTheWin, int winsPerLevel = WinsPerBonusLevel)
        {
            if (winsPerLevel < 1 || wonCountAfterTheWin < winsPerLevel) return -1;
            return wonCountAfterTheWin / winsPerLevel - 1;
        }

        /// <summary>
        /// The structure of a level index: the kinds in turn, Race, Hunt, Mixed, Race... (index mod 3; a negative index
        /// counts from the end of the cycle), so two consecutive levels are never of the same kind.
        /// </summary>
        public static BonusLevelKind KindOf(int levelIndex)
        {
            int m = levelIndex % 3;
            if (m < 0) m += 3;
            return (BonusLevelKind)m;
        }

        /// <summary>Length of a maze level (s): the way to the treasure takes a third of it.</summary>
        public const double MazeDuration = 40.0;

        /// <summary>
        /// Rule v2.11: the game of a level index, in turn Runner, Maze, Loop, Runner... (index mod 3; a negative index counts
        /// from the end of the cycle), so two consecutive levels never play the same game. Field is never drawn.
        /// </summary>
        public static BonusLevelMode ModeOf(int levelIndex)
        {
            int m = levelIndex % 3;
            if (m < 0) m += 3;
            return m == 0 ? BonusLevelMode.Runner : m == 1 ? BonusLevelMode.Maze : BonusLevelMode.Loop;
        }

        /// <summary>Length of a level of that mode (s): MazeDuration for a maze, Duration otherwise.</summary>
        public static double DurationOf(BonusLevelMode mode)
        {
            return mode == BonusLevelMode.Maze ? MazeDuration : Duration;
        }

        /// <summary>
        /// Bonus levels earned by wonCount first wins: wonCount / winsPerLevel (integer division). 0 for a negative count
        /// or a winsPerLevel below 1. Kept from v2.6 (no v2.7 rule needs it).
        /// </summary>
        public static int EarnedLevels(int wonCount, int winsPerLevel = WinsPerBonusLevel)
        {
            if (wonCount <= 0 || winsPerLevel < 1) return 0;
            return wonCount / winsPerLevel;
        }

        /// <summary>
        /// Arena half size (u) of a bonus level whose pawn never moves faster than topSpeed (u/s):
        /// ceil(topSpeed x Duration + EdgeSlack), a whole number of units, so 2 x HalfSize / CellSize is an exact even integer
        /// for the default cell (0.125 u) and every cell size dividing 1 u (cell edges on the origin, symmetric grid). The
        /// inscribed circle of a rounded square of that half size has radius HalfSize, so a head that starts at the centre
        /// and travels topSpeed x Duration is still EdgeSlack - ArenaMargin (9.55 u) inside the inset border when the level
        /// ends. 190 u at Tuning.PawnSpeed (a 3040 x 3040 grid). A topSpeed that is not finite or not &gt; 0 counts as
        /// Tuning.PawnSpeed.
        /// </summary>
        public static double ArenaHalfSizeFor(double topSpeed)
        {
            return Math.Ceiling(SaneSpeed(topSpeed) * Duration + EdgeSlack);
        }

        /// <summary>
        /// Radius (u) around the start where the coins are laid (CollectibleLayout.CoinField): topSpeed x Duration, the
        /// farthest a straight run can go. 180 u at Tuning.PawnSpeed. A topSpeed that is not finite or not &gt; 0 counts as
        /// Tuning.PawnSpeed.
        /// </summary>
        public static double ReachFor(double topSpeed)
        {
            return SaneSpeed(topSpeed) * Duration;
        }

        /// <summary>
        /// The stock after adding seconds: currentSeconds + addedSeconds clamped to [0, cap]. Negative inputs count as 0 (a
        /// negative cap gives 0); no overflow.
        /// </summary>
        public static int AddToStock(int currentSeconds, int addedSeconds, int cap)
        {
            if (cap <= 0) return 0;
            long total = (long)Math.Max(0, currentSeconds) + Math.Max(0, addedSeconds);
            return total > cap ? cap : (int)total;
        }

        /// <summary>The stock cap of that kind (s): BoostStockCap, ShieldStockCap, 0 for Credit (no stock).</summary>
        public static int StockCapOf(CollectibleKind kind)
        {
            switch (kind)
            {
                case CollectibleKind.Boost: return BoostStockCap;
                case CollectibleKind.Shield: return ShieldStockCap;
                default: return 0;
            }
        }

        /// <summary>
        /// The layout seed of a bonus level index (CollectibleLayout.CoinFieldForLevel): deterministic, so a retry of the
        /// same level shows the same field, and different for every index (SplitMix64 finalizer of a salted index).
        /// </summary>
        public static ulong LevelSeed(int levelIndex)
        {
            unchecked
            {
                ulong z = SeedSalt + (ulong)(long)levelIndex * 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                z ^= z >> 31;
                return z == 0UL ? SeedSalt : z;
            }
        }

        private static double SaneSpeed(double topSpeed)
        {
            return topSpeed > 0.0 && !double.IsInfinity(topSpeed) ? topSpeed : Tuning.PawnSpeed;
        }
    }
}
