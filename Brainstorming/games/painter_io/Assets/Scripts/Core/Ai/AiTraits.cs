// Bot AI v2 (docs/BOT_AI_V2.md, section 15). Personality data: five knobs, everything else is derived. Also the generated
// personalities (M3-5) and the difficulty levers (section 16: AiDifficulty holds the model, ApplyDifficulty copies it here).
using System;

namespace PainterIO.Core
{
    public enum AiArchetype { Conqueror, Guardian, Hunter, Opportunist }

    /// <summary>The loop shapes of the planner (M2-1).</summary>
    public enum AiShape
    {
        Bite,    // out by depth, sideways by width, back home
        Strip,   // shallow and long, hugging the border: the guardian's loop
        Lobe,    // deep and narrow: the conqueror's loop
        Arc,     // five waypoints sweeping a half disc around the exit
    }

    /// <summary>
    /// Personality of an AiController. Ambition, Caution, Aggression and Skill are in 0..1; the other values are derived
    /// (docs/BOT_AI_V2.md section 6.2). Instances are plain data: callers may change a knob before building the controller.
    /// The difficulty levers (section 16) all start NEUTRAL: a personality that never went through ApplyDifficulty (every
    /// Preset, the attract match, the tests) plays exactly as it did before the levers existed.
    /// </summary>
    public sealed class AiTraits
    {
        /// <summary>Perception radius (u): half the height of the portrait view at 9:16 (18 u wide, 32 u high).</summary>
        public const double DefaultSenseRadius = 16.0;

        public const double AttackThreshold = 0.6;
        public const double AttackCommitSeconds = 2.0;
        public const double ChaseCommitSeconds = 3.0;
        public const double DenialValue = 0.7;       // M1: 0.45. A cut of any trail costs its owner the whole loop (rule v1.4).
        public const double ChaseValue = 0.6;        // M1: 0.5
        public const double MinDepth = 1.5;
        public const double PatrolInset = 1.5;
        public const double EndOfRoundSlack = 2.0;

        /// <summary>M2-5: an enemy seen this recently is remembered at its last position (the neutral value of MemorySpan).</summary>
        public const double MemorySeconds = 1.5;

        /// <summary>M3-2: how long a grudge multiplies the attack desire (s), and by how much.</summary>
        public const double GrudgeSeconds = 20.0;
        public const double GrudgeFactor = 1.6;

        /// <summary>M3-1: time constant of the mood decay (s).</summary>
        public const double MoodDecaySeconds = 4.0;

        /// <summary>Iteration 3: extra reaction time to a threat outside the focus (the neutral value of AttentionLag).</summary>
        public const double DefaultAttentionLag = 0.12;

        public AiArchetype Archetype;
        public string Name = "";         // generated personalities (M3-5) carry a matching name
        public double Ambition;          // size and length of excursions
        public double Caution;           // safety margins, how early it falls back, how compact it keeps its domain
        public double Aggression;        // willingness to cut trails and to steal rival domain
        public double Skill;             // reaction time and aim precision
        public double HumanFocus = 1.0;  // multiplies the attack desire when the victim is the human
        public double HumanAttackScale = 1.0;   // tutorial gentleness, set by the runtime (0.3 on the first round)
        public double SenseRadius = DefaultSenseRadius;

        // ------------------------------------------------------------------------------------------------------------
        // Difficulty levers (docs/BOT_AI_V2.md section 16). Set by ApplyDifficulty from AiDifficulty.At; the values here
        // are the neutral ones. Aggression, Skill and HumanFocus above are moved by the difficulty too.

        /// <summary>The difficulty the levers were set for (1 for a personality that never went through ApplyDifficulty).</summary>
        public double Difficulty = 1.0;

        /// <summary>0..1: how often a new threat is mishandled (AiController.DrawMistake). 0 = only the mistakes of the Skill knob.</summary>
        public double Sloppiness;

        /// <summary>Seconds added to ReactionDelay.</summary>
        public double ReactionExtra;

        /// <summary>The reaction to a threat never goes under this (s), whatever the skill and the direction of the threat.</summary>
        public double MinReaction;

        /// <summary>Radians added to AimNoise.</summary>
        public double AimExtra;

        /// <summary>Largest heading error (rad) while striking; 0 = a strike steers exactly.</summary>
        public double StrikeAimError;

        /// <summary>An enemy farther than this from the head (u) is no threat to the trail yet (unless its trail is this close).</summary>
        public double DangerSenseRadius = double.PositiveInfinity;

        /// <summary>
        /// M2-2: a visible enemy farther than this (u) from the trail that is not moving toward it is no threat for now
        /// (3 u in the personality table; the difficulty widens it for the sharpest bots).
        /// </summary>
        public double WaryRange = 3.0;

        /// <summary>Seconds an enemy that left the disc is remembered.</summary>
        public double MemorySpan = MemorySeconds;

        /// <summary>Seconds added to the reaction to a threat from an enemy outside the focus.</summary>
        public double AttentionLag = DefaultAttentionLag;

        /// <summary>How many enemies the bot follows at a time (1 or 2).</summary>
        public int FocusCount = 2;

        /// <summary>Seconds added to SafetyMargin (negative: the bot turns back later).</summary>
        public double SafetyMarginOffset;

        /// <summary>Factor of the clearance a loop needs before the bot starts it (0 = it starts whatever the enemies do).</summary>
        public double DepartureSafetyFactor = 1.0;

        /// <summary>Seconds the bot keeps its heading after its trail was cut before it runs home.</summary>
        public double CutReactionDelay;

        /// <summary>Factor of the loop depth and of the trail budget.</summary>
        public double ExcursionDepthFactor = 1.0;

        /// <summary>
        /// The farthest from its domain (u) the bot lets itself go: loops are planned inside it (the deepest shape reaches
        /// 1.25 x the depth) and the bot turns back 2 u past it. Infinite = no leash.
        /// </summary>
        public double HomeLeash = double.PositiveInfinity;

        /// <summary>Seconds of rest added between two loops (part of DwellExtra).</summary>
        public double RestExtra;

        /// <summary>Added to the probability of hesitating at the border; the hesitation also lasts longer.</summary>
        public double HesitationBonus;

        /// <summary>
        /// 0..1: a shy bot keeps its loops away from the enemies (RiskWeight x up to AiDifficulty.ShyRiskFactor) and, from
        /// 0.5, a shy guardian does not drift toward the enemy it watches. 0 = the plain behaviour.
        /// </summary>
        public double Shyness;

        /// <summary>At home, the bot backs away from an enemy head closer than this (u) instead of patrolling. 0 = never.</summary>
        public double PersonalSpace;

        /// <summary>Seconds a strike must stay possible on the same victim before the bot commits (0 = at once).</summary>
        public double AttackDelay;

        /// <summary>Factor of AttackRange.</summary>
        public double AttackRangeFactor = 1.0;

        /// <summary>0..1: share of the leader bias (M3-7) that applies.</summary>
        public double LeaderFocus = 1.0;

        /// <summary>0..1: how much the model of the human (iteration 3) changes the bot's play.</summary>
        public double Learning = 1.0;

        /// <summary>Behaviours a threshold of the difficulty switches on (all on by default).</summary>
        public bool UseBonuses = true, UseLasso = true, UseChase = true, UseIntercept = true, UseBlock = true, UseStalk = true,
                    UseCounter = true;

        /// <summary>
        /// The bot also counts its straight way home as trail when it looks for threats (off by default: the personality
        /// table and the attract match never had it; the difficulty switches it on from AiDifficulty.WatchWayHomeFrom).
        /// </summary>
        public bool WatchWayHome;

        // ------------------------------------------------------------------------------------------------------------
        // Derived values.

        public double DepthMin => Lerp(2.5, 5.5, Ambition);
        public double DepthMax => Lerp(5.0, 14.0, Ambition);
        public double MaxTrailLength => Lerp(16.0, 48.0, Ambition);
        public double SafetyMargin => Math.Max(0.05, Lerp(0.3, 1.5, Caution) + SafetyMarginOffset);   // seconds
        public double StartSafety => Lerp(0.25, 1.0, Caution);
        public double RiskWeight => Shyness > 0.0 ? Lerp(0.5, 2.5, Caution) * (1.0 + (AiDifficulty.ShyRiskFactor - 1.0) * Shyness) : Lerp(0.5, 2.5, Caution);
        public double CompactWeight => 0.5 * Caution;
        public double DwellExtra => 2.0 * Caution * (1.0 - Ambition) + RestExtra;   // seconds
        public double RivalDomainValue => Lerp(0.2, 1.5, Aggression);
        public double AttackRange => Lerp(5.0, 14.0, Aggression) * AttackRangeFactor;
        public double AttackDrive => 0.4 + 1.2 * Aggression;
        public double ReactionDelay => Lerp(0.45, 0.15, Skill) + ReactionExtra;      // seconds (see also MinReaction)
        public double AimNoise => Lerp(0.14, 0.04, Skill) + AimExtra;                 // radians (gesture dead band, see AiController)

        /// <summary>How much the bot behaves as a guardian of its domain (0 conqueror .. about 0.6 guardian).</summary>
        public double GuardWeight => Caution * (1.0 - Ambition);

        /// <summary>M2-1: relative weight of a loop shape, from the knobs (the Bite is the neutral one).</summary>
        public double ShapeWeight(AiShape shape)
        {
            switch (shape)
            {
                case AiShape.Strip: return 0.3 + 1.7 * Caution * (1.0 - Ambition);
                case AiShape.Lobe: return 0.2 + 1.8 * Ambition * (1.0 - 0.5 * Caution);
                case AiShape.Arc: return 0.5;
                default: return 1.0;
            }
        }

        /// <summary>A new instance with the preset values of the archetype (docs/BOT_AI_V2.md table 6.1).</summary>
        public static AiTraits Preset(AiArchetype archetype)
        {
            switch (archetype)
            {
                case AiArchetype.Conqueror:
                    return Make(archetype, 0.85, 0.30, 0.35, 0.60, 1.2);
                case AiArchetype.Guardian:
                    return Make(archetype, 0.30, 0.85, 0.45, 0.60, 1.2);
                case AiArchetype.Hunter:
                    return Make(archetype, 0.45, 0.35, 0.90, 0.70, 1.6);
                case AiArchetype.Opportunist:
                    return Make(archetype, 0.60, 0.55, 0.55, 0.60, 1.3);
                default:
                    throw new ArgumentOutOfRangeException(nameof(archetype), archetype, "unknown archetype");
            }
        }

        private static readonly string[][] NamePools =
        {
            new[] { "Magellan", "Alexander", "Cortez", "Genghis", "Drake", "Pizarro", "Caesar", "Attila" },   // Conqueror
            new[] { "Bastion", "Warden", "Sentinel", "Keeper", "Rampart", "Aegis", "Citadel", "Bulwark" },    // Guardian
            new[] { "Viper", "Falcon", "Shark", "Reaper", "Lynx", "Raptor", "Wolf", "Cobra" },                // Hunter
            new[] { "Fox", "Magpie", "Jackal", "Coyote", "Raven", "Weasel", "Badger", "Gull" },               // Opportunist
        };

        /// <summary>
        /// M3-5: a personality drawn around its archetype from its own seed (same seed, same bot): each of the five knobs moves
        /// by up to +-0.10 (Skill +-0.08, HumanFocus +-10 %), with a name of the archetype's pool. Preset stays the exact table.
        /// </summary>
        public static AiTraits Generate(AiArchetype archetype, ulong seed)
        {
            AiTraits t = Preset(archetype);
            var rng = new Rng(seed ^ 0xA17A17A17A17A17UL);
            t.Ambition = Clamp(t.Ambition + rng.Range(-0.10, 0.10), 0.05, 0.97);
            t.Caution = Clamp(t.Caution + rng.Range(-0.10, 0.10), 0.05, 0.97);
            t.Aggression = Clamp(t.Aggression + rng.Range(-0.10, 0.10), 0.05, 0.97);
            t.Skill = Clamp(t.Skill + rng.Range(-0.08, 0.08), 0.05, 0.97);
            t.HumanFocus *= rng.Range(0.9, 1.1);
            string[] pool = NamePools[(int)archetype];
            t.Name = pool[rng.NextInt(pool.Length)];
            return t;
        }

        /// <summary>
        /// Sets every difficulty lever of this personality from ONE scalar in 0..1 (docs/BOT_AI_V2.md section 16; the model
        /// and its table are AiDifficulty). The knobs keep the bot's own character: Skill becomes the table's skill plus this
        /// bot's offset from the reference skill 0.6 (a hunter stays a little sharper, a generated bot keeps its +-0.08),
        /// Aggression gets the table's offset, HumanFocus the table's factor. Every other lever is the table's value.
        /// Call it ONCE on a fresh personality (Preset or Generate): it moves Skill, Aggression and HumanFocus relative to
        /// their current values. The pawn speed and the skill budget of the same difficulty are not in the personality:
        /// see AiDifficulty.SpeedFactor (SimConfig.PawnSpeedFactors) and BotSkillDraw.
        /// </summary>
        public void ApplyDifficulty(double difficulty)
        {
            AiDifficultyProfile p = AiDifficulty.At(difficulty);
            Difficulty = p.Difficulty;
            Skill = Clamp(p.Skill + (Skill - AiDifficulty.ReferenceSkill), 0.05, 0.97);
            Aggression = Clamp(Aggression + p.AggressionOffset, 0.05, 0.97);
            HumanFocus *= p.HumanFocusFactor;
            Sloppiness = p.Sloppiness;
            ReactionExtra = p.ReactionExtra;
            MinReaction = AiDifficulty.MinReactionFloor;
            AimExtra = p.AimExtra;
            StrikeAimError = p.StrikeAimError;
            DangerSenseRadius = p.DangerSenseRadius;
            WaryRange = p.WaryRange;
            MemorySpan = p.MemorySeconds;
            AttentionLag = p.UnfocusedReaction;
            FocusCount = p.FocusCount;
            SafetyMarginOffset = p.SafetyMarginOffset;
            DepartureSafetyFactor = p.DepartureSafety;
            CutReactionDelay = p.CutReactionDelay;
            ExcursionDepthFactor = p.DepthFactor;
            HomeLeash = p.HomeLeash;
            RestExtra = p.DwellExtra;
            HesitationBonus = p.HesitationBonus;
            Shyness = p.Shyness;
            PersonalSpace = p.PersonalSpace;
            AttackDelay = p.AttackDelay;
            AttackRangeFactor = p.AttackRangeFactor;
            LeaderFocus = p.LeaderFocus;
            Learning = p.Learning;
            UseBonuses = p.UseBonuses;
            UseLasso = p.UseLasso;
            UseChase = p.UseChase;
            UseIntercept = p.UseIntercept;
            UseBlock = p.UseBlock;
            UseStalk = p.UseStalk;
            UseCounter = p.UseCounter;
            WatchWayHome = p.WatchWayHome;
        }

        /// <summary>Copies every knob and lever (not the name) from another instance.</summary>
        public void CopyKnobsFrom(AiTraits o)
        {
            Archetype = o.Archetype;
            Ambition = o.Ambition;
            Caution = o.Caution;
            Aggression = o.Aggression;
            Skill = o.Skill;
            HumanFocus = o.HumanFocus;
            HumanAttackScale = o.HumanAttackScale;
            SenseRadius = o.SenseRadius;
            Difficulty = o.Difficulty;
            Sloppiness = o.Sloppiness;
            ReactionExtra = o.ReactionExtra;
            MinReaction = o.MinReaction;
            AimExtra = o.AimExtra;
            StrikeAimError = o.StrikeAimError;
            DangerSenseRadius = o.DangerSenseRadius;
            WaryRange = o.WaryRange;
            MemorySpan = o.MemorySpan;
            AttentionLag = o.AttentionLag;
            FocusCount = o.FocusCount;
            SafetyMarginOffset = o.SafetyMarginOffset;
            DepartureSafetyFactor = o.DepartureSafetyFactor;
            CutReactionDelay = o.CutReactionDelay;
            ExcursionDepthFactor = o.ExcursionDepthFactor;
            HomeLeash = o.HomeLeash;
            RestExtra = o.RestExtra;
            HesitationBonus = o.HesitationBonus;
            Shyness = o.Shyness;
            PersonalSpace = o.PersonalSpace;
            AttackDelay = o.AttackDelay;
            AttackRangeFactor = o.AttackRangeFactor;
            LeaderFocus = o.LeaderFocus;
            Learning = o.Learning;
            UseBonuses = o.UseBonuses;
            UseLasso = o.UseLasso;
            UseChase = o.UseChase;
            UseIntercept = o.UseIntercept;
            UseBlock = o.UseBlock;
            UseStalk = o.UseStalk;
            UseCounter = o.UseCounter;
            WatchWayHome = o.WatchWayHome;
        }

        private static AiTraits Make(AiArchetype a, double ambition, double caution, double aggression, double skill, double humanFocus)
        {
            return new AiTraits
            {
                Archetype = a,
                Name = a.ToString(),
                Ambition = ambition,
                Caution = caution,
                Aggression = aggression,
                Skill = skill,
                HumanFocus = humanFocus,
            };
        }

        internal static double Clamp(double v, double lo, double hi) => v < lo ? lo : (v > hi ? hi : v);

        private static double Lerp(double a, double b, double x)
        {
            if (x < 0.0) x = 0.0;
            if (x > 1.0) x = 1.0;
            return a + (b - a) * x;
        }
    }
}
