// Bot difficulty (docs/BOT_AI_V2.md section 16, designer request 2026-12-01): ONE input in 0..1 drives every lever. This
// file is the whole model: the table of the levers at 0, 25, 50, 75 and 100 percent (linear in between), the thresholds
// that switch a behaviour on, the line-up of archetypes and the share of the skill budget. AiTraits.ApplyDifficulty copies
// a profile into a personality; BotFactory builds the bots of a real round from it; BotSkillDraw reads the budget share;
// the game puts SpeedFactor into SimConfig.PawnSpeedFactors.
//
// The contract of the model is MONOTONICITY: for d1 <= d2 every lever of At(d2) is at least as hard as in At(d1), every
// switch that is on at d1 is on at d2, and the line-up never gets weaker (AiDifficultyTests checks all of it). At 0 the
// bots are slow, clumsy and timid; at 1 they are sharp but stay beatable: the same top speed as the human, a reaction
// time that never goes under MinReactionFloor, some aim error left, never more skills than the human could own.
using System;

namespace PainterIO.Core
{
    /// <summary>The value of every difficulty lever at one difficulty (AiDifficulty.At). Plain data.</summary>
    public sealed class AiDifficultyProfile
    {
        /// <summary>The difficulty this profile was built for, clamped to 0..1.</summary>
        public double Difficulty;

        // Body (the simulation, not the brain).

        /// <summary>Pawn speed factor of the bot (SimConfig.PawnSpeedFactors): below 1 at low difficulty, never above 1.</summary>
        public double SpeedFactor;

        // Perception and reaction.

        /// <summary>The Skill knob of a bot whose archetype has the reference skill 0.6 (personal offsets are added).</summary>
        public double Skill;

        /// <summary>Seconds added to the reaction delay to a threat (the delay of the Skill knob comes first).</summary>
        public double ReactionExtra;

        /// <summary>Radians added to the steering dead band (AimNoise).</summary>
        public double AimExtra;

        /// <summary>Largest heading error (rad) of a strike: redrawn every half second or so while the bot attacks.</summary>
        public double StrikeAimError;

        /// <summary>0..1: how often the bot mishandles a new threat (late or misjudged, see AiController.DrawMistake).</summary>
        public double Sloppiness;

        /// <summary>The bot notices a threat to its trail only from an enemy within this distance (u) of its head.</summary>
        public double DangerSenseRadius;

        /// <summary>
        /// An enemy that is not moving toward the trail is ignored as a threat only when it is farther than this (u) from
        /// the trail: a sharp bot does not trust an enemy that runs alongside it.
        /// </summary>
        public double WaryRange;

        /// <summary>Seconds an enemy that left the perception disc is remembered.</summary>
        public double MemorySeconds;

        /// <summary>Seconds added to the reaction to a threat from an enemy the bot is not focused on.</summary>
        public double UnfocusedReaction;

        /// <summary>How many enemies the bot follows at a time (1 or 2).</summary>
        public int FocusCount;

        // Safety.

        /// <summary>Seconds added to the safety margin of the personality (negative: it turns back later).</summary>
        public double SafetyMarginOffset;

        /// <summary>Factor of the clearance a loop needs from the enemies before the bot starts it (0 = it starts anyway).</summary>
        public double DepartureSafety;

        /// <summary>Seconds the bot keeps going straight after its trail was cut before it runs home.</summary>
        public double CutReactionDelay;

        // Conquest.

        /// <summary>Factor of the depth of the loops and of the trail budget.</summary>
        public double DepthFactor;

        /// <summary>
        /// The farthest from its domain (u) the bot lets itself go: its loops are planned inside it and it turns back past
        /// it. Out of reach at low difficulty (a careless bot wanders where it cannot see who waits on its way home, the
        /// view is 16 u); the sharp bots keep home in sight.
        /// </summary>
        public double HomeLeash;

        /// <summary>Seconds of rest added between two loops.</summary>
        public double DwellExtra;

        /// <summary>Added to the probability of hesitating at the border when an enemy is in view.</summary>
        public double HesitationBonus;

        /// <summary>
        /// 0..1: how much the bot keeps away from the others: it multiplies the weight of the enemies when the bot picks
        /// where to expand (up to AiDifficulty.ShyRiskFactor), and from 0.5 a guardian no longer drifts toward the enemy it
        /// watches.
        /// </summary>
        public double Shyness;

        /// <summary>
        /// At home with no strike to make, the bot backs away from an enemy head closer than this (u) instead of walking
        /// its border. Wide at low difficulty (a timid bot that rarely steps on the trail of an intruder); the sharp bots
        /// keep a short one, which is only good sense (domain taken under a head leaves it outside next to the taker).
        /// </summary>
        public double PersonalSpace;

        // Encounters.

        /// <summary>Added to the Aggression knob.</summary>
        public double AggressionOffset;

        /// <summary>Factor of the HumanFocus knob (the attack desire when the victim is the human).</summary>
        public double HumanFocusFactor;

        /// <summary>Seconds a strike must stay possible on the same victim before the bot commits to it.</summary>
        public double AttackDelay;

        /// <summary>Factor of the attack range.</summary>
        public double AttackRangeFactor;

        /// <summary>0..1: how much of the leader bias (more attack desire against the player with the largest domain) applies.</summary>
        public double LeaderFocus;

        /// <summary>0..1: how much the bot adapts to the human it observes (longer stalks, wider margins, more focus on a leading human).</summary>
        public double Learning;

        // Behaviours switched on by a threshold.

        public bool UseBonuses, UseLasso, UseChase, UseIntercept, UseBlock, UseStalk, UseCounter, WatchWayHome;

        // Skill tree.

        /// <summary>A bot's skill budget is the budget base times a share drawn in [SkillShareMin, SkillShareMax).</summary>
        public double SkillShareMin, SkillShareMax;
    }

    public static class AiDifficulty
    {
        /// <summary>The difficulties of the table columns. Between two columns every lever is linear.</summary>
        public static readonly double[] Knots = { 0.0, 0.25, 0.5, 0.75, 1.0 };

        // --------------------------------------------------------------------------------------------------------------------
        // THE TABLE. One row per lever, one value per knot. Keep every row monotonic in the direction of its comment.

        private static readonly double[] SpeedRow = { 0.80, 0.88, 0.95, 1.00, 1.00 };            // up, never above 1
        private static readonly double[] SkillRow = { 0.15, 0.35, 0.55, 0.72, 0.85 };            // up
        private static readonly double[] ReactionExtraRow = { 0.75, 0.40, 0.11, 0.04, 0.00 };    // down (s)
        private static readonly double[] AimExtraRow = { 0.10, 0.06, 0.03, 0.01, 0.00 };         // down (rad)
        private static readonly double[] StrikeAimRow = { 0.30, 0.20, 0.12, 0.07, 0.04 };        // down (rad), never 0
        private static readonly double[] SloppinessRow = { 1.00, 0.60, 0.22, 0.10, 0.00 };       // down
        private static readonly double[] DangerRadiusRow = { 7.0, 10.0, 14.0, 16.0, 16.0 };      // up (u)
        private static readonly double[] WaryRow = { 3.0, 3.0, 3.5, 5.0, 8.0 };                  // up (u)
        private static readonly double[] MemoryRow = { 0.3, 0.7, 1.1, 1.5, 1.5 };                // up (s)
        private static readonly double[] UnfocusedRow = { 0.45, 0.32, 0.20, 0.12, 0.10 };        // down (s)
        private static readonly double[] MarginRow = { -0.55, -0.35, 0.05, 0.30, 0.60 };        // up (s)
        private static readonly double[] DepartureRow = { 0.50, 0.70, 1.00, 1.10, 1.50 };        // up
        private static readonly double[] CutReactionRow = { 1.00, 0.60, 0.22, 0.10, 0.00 };      // down (s)
        private static readonly double[] DepthRow = { 0.75, 0.82, 0.90, 1.00, 1.00 };            // up
        private static readonly double[] LeashRow = { 60.0, 40.0, 19.0, 16.0, 11.0 };            // down (u)
        private static readonly double[] DwellRow = { 2.5, 1.5, 0.7, 0.2, 0.0 };                 // down (s)
        private static readonly double[] HesitationRow = { 0.50, 0.30, 0.10, 0.00, 0.00 };       // down
        private static readonly double[] ShynessRow = { 1.00, 0.60, 0.25, 0.00, 0.00 };          // down
        private static readonly double[] PersonalSpaceRow = { 12.0, 8.0, 5.0, 4.0, 4.0 };        // down (u), then flat
        private static readonly double[] AggressionRow = { -0.30, -0.18, -0.04, 0.06, 0.12 };    // up
        private static readonly double[] HumanFocusRow = { 0.20, 0.60, 1.00, 1.30, 1.50 };       // up
        private static readonly double[] AttackDelayRow = { 1.50, 0.80, 0.25, 0.10, 0.00 };      // down (s)
        private static readonly double[] AttackRangeRow = { 0.50, 0.70, 0.90, 1.00, 1.00 };      // up
        private static readonly double[] LeaderFocusRow = { 0.00, 0.30, 0.70, 1.00, 1.00 };      // up
        private static readonly double[] LearningRow = { 0.00, 0.25, 0.50, 0.80, 1.00 };         // up
        private static readonly double[] ShareMinRow = { 0.25, 0.40, 0.55, 0.70, 0.80 };         // up
        private static readonly double[] ShareMaxRow = { 0.45, 0.60, 0.80, 0.95, 1.00 };         // up, never above 1

        // --------------------------------------------------------------------------------------------------------------------
        // THE THRESHOLDS: the behaviour is on from this difficulty upward.

        /// <summary>The bot walks to the field bonuses (Boost, Shield, Bomb) and fears a rival's bomb.</summary>
        public const double BonusesFrom = 0.10;

        /// <summary>The bot uses the lasso (takes the ring, curls a pocket).</summary>
        public const double LassoFrom = 0.20;

        /// <summary>The bot chases a long trail it cannot cut yet.</summary>
        public const double ChaseFrom = 0.25;

        /// <summary>The bot meets an intruder where its head is going instead of running after its trail.</summary>
        public const double InterceptFrom = 0.35;

        /// <summary>The bot follows two enemies at a time instead of one.</summary>
        public const double TwoFocusFrom = 0.50;

        /// <summary>The bot blocks the way home of a victim (the lethal strike ahead of its head).</summary>
        public const double BlockFrom = 0.50;

        /// <summary>The bot stalks: it gets in position before a strike is possible.</summary>
        public const double StalkFrom = 0.60;

        /// <summary>The bot counter attacks an exposed enemy instead of running home.</summary>
        public const double CounterFrom = 0.70;

        /// <summary>The bot also watches its way home: it turns back when an enemy can get onto it before it is home.</summary>
        public const double WatchWayHomeFrom = 0.80;

        /// <summary>Line-up thresholds (see Lineup).</summary>
        public const double OpportunistFrom = 0.15, HunterFrom = 0.40, NoGuardianFrom = 0.65, TwoHuntersFrom = 0.85;

        /// <summary>No bot reacts to a threat faster than this (s), whatever its skill: the bots stay beatable.</summary>
        public const double MinReactionFloor = 0.22;

        /// <summary>A fully shy bot weighs the enemies this many times more when it picks the direction of a loop.</summary>
        public const double ShyRiskFactor = 3.0;

        /// <summary>The Skill knob of the archetype table that the Skill row stands for (a hunter is 0.1 above it).</summary>
        public const double ReferenceSkill = 0.6;

        // --------------------------------------------------------------------------------------------------------------------

        /// <summary>The value of every lever at that difficulty (clamped to 0..1; NaN counts as 0). A new instance per call.</summary>
        public static AiDifficultyProfile At(double difficulty)
        {
            double d = Clamp01(difficulty);
            return new AiDifficultyProfile
            {
                Difficulty = d,
                SpeedFactor = Row(SpeedRow, d),
                Skill = Row(SkillRow, d),
                ReactionExtra = Row(ReactionExtraRow, d),
                AimExtra = Row(AimExtraRow, d),
                StrikeAimError = Row(StrikeAimRow, d),
                Sloppiness = Row(SloppinessRow, d),
                DangerSenseRadius = Row(DangerRadiusRow, d),
                WaryRange = Row(WaryRow, d),
                MemorySeconds = Row(MemoryRow, d),
                UnfocusedReaction = Row(UnfocusedRow, d),
                FocusCount = d >= TwoFocusFrom ? 2 : 1,
                SafetyMarginOffset = Row(MarginRow, d),
                DepartureSafety = Row(DepartureRow, d),
                CutReactionDelay = Row(CutReactionRow, d),
                DepthFactor = Row(DepthRow, d),
                HomeLeash = Row(LeashRow, d),
                DwellExtra = Row(DwellRow, d),
                HesitationBonus = Row(HesitationRow, d),
                Shyness = Row(ShynessRow, d),
                PersonalSpace = Row(PersonalSpaceRow, d),
                AggressionOffset = Row(AggressionRow, d),
                HumanFocusFactor = Row(HumanFocusRow, d),
                AttackDelay = Row(AttackDelayRow, d),
                AttackRangeFactor = Row(AttackRangeRow, d),
                LeaderFocus = Row(LeaderFocusRow, d),
                Learning = Row(LearningRow, d),
                UseBonuses = d >= BonusesFrom,
                UseLasso = d >= LassoFrom,
                UseChase = d >= ChaseFrom,
                UseIntercept = d >= InterceptFrom,
                UseBlock = d >= BlockFrom,
                UseStalk = d >= StalkFrom,
                UseCounter = d >= CounterFrom,
                WatchWayHome = d >= WatchWayHomeFrom,
                SkillShareMin = Row(ShareMinRow, d),
                SkillShareMax = Row(ShareMaxRow, d),
            };
        }

        /// <summary>The pawn speed factor of a bot at that difficulty (At(d).SpeedFactor): 0.80 at 0, 1 from 0.75 on.</summary>
        public static double SpeedFactor(double difficulty) => Row(SpeedRow, Clamp01(difficulty));

        /// <summary>Lower bound of the share of the skill budget base a bot gets at that difficulty.</summary>
        public static double SkillShareMin(double difficulty) => Row(ShareMinRow, Clamp01(difficulty));

        /// <summary>Upper bound of that share (never above 1: a bot never owns more than the human could).</summary>
        public static double SkillShareMax(double difficulty) => Row(ShareMaxRow, Clamp01(difficulty));

        /// <summary>
        /// The three opponents of a real round, by slot 1, 2, 3 (index 0, 1, 2 here). Timid archetypes first, hunters last:
        /// below OpportunistFrom two guardians and a conqueror; then conqueror, guardian, opportunist; from HunterFrom
        /// the opportunist becomes a hunter; from NoGuardianFrom the guardian becomes an opportunist; from TwoHuntersFrom
        /// hunter, conqueror, hunter. A new array per call.
        /// </summary>
        public static AiArchetype[] Lineup(double difficulty)
        {
            double d = Clamp01(difficulty);
            if (d >= TwoHuntersFrom) return new[] { AiArchetype.Hunter, AiArchetype.Conqueror, AiArchetype.Hunter };
            if (d >= NoGuardianFrom) return new[] { AiArchetype.Conqueror, AiArchetype.Opportunist, AiArchetype.Hunter };
            if (d >= HunterFrom) return new[] { AiArchetype.Conqueror, AiArchetype.Guardian, AiArchetype.Hunter };
            if (d >= OpportunistFrom) return new[] { AiArchetype.Conqueror, AiArchetype.Guardian, AiArchetype.Opportunist };
            return new[] { AiArchetype.Guardian, AiArchetype.Conqueror, AiArchetype.Guardian };
        }

        /// <summary>How threatening an archetype is to the human, for the monotonicity of the line-up (guardian 0 .. hunter 3).</summary>
        public static int ThreatRank(AiArchetype archetype)
        {
            switch (archetype)
            {
                case AiArchetype.Guardian: return 0;
                case AiArchetype.Conqueror: return 1;
                case AiArchetype.Opportunist: return 2;
                default: return 3;
            }
        }

        /// <summary>Linear interpolation of a table row at d in 0..1.</summary>
        private static double Row(double[] row, double d)
        {
            double x = d * (Knots.Length - 1);
            int k = (int)x;
            if (k >= Knots.Length - 1) return row[Knots.Length - 1];
            return row[k] + (row[k + 1] - row[k]) * (x - k);
        }

        private static double Clamp01(double v) => v > 0.0 ? (v < 1.0 ? v : 1.0) : 0.0;   // NaN gives 0
    }
}
