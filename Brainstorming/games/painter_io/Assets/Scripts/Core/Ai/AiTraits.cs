// Bot AI v2 (docs/BOT_AI_V2.md, section 15). Personality data: five knobs, everything else is derived. Also the generated
// personalities (M3-5) and the difficulty mapping (M3-6).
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

        /// <summary>M2-5: an enemy seen this recently is remembered at its last position.</summary>
        public const double MemorySeconds = 1.5;

        /// <summary>M3-2: how long a grudge multiplies the attack desire (s), and by how much.</summary>
        public const double GrudgeSeconds = 20.0;
        public const double GrudgeFactor = 1.6;

        /// <summary>M3-1: time constant of the mood decay (s).</summary>
        public const double MoodDecaySeconds = 4.0;

        public AiArchetype Archetype;
        public string Name = "";         // generated personalities (M3-5) carry a matching name
        public double Ambition;          // size and length of excursions
        public double Caution;           // safety margins, how early it falls back, how compact it keeps its land
        public double Aggression;        // willingness to cut trails and to steal land
        public double Skill;             // reaction time and aim precision
        public double HumanFocus = 1.0;  // multiplies the attack desire when the victim is the human
        public double HumanAttackScale = 1.0;   // tutorial gentleness, set by the runtime (0.3 on the first round)
        public double SenseRadius = DefaultSenseRadius;

        /// <summary>
        /// Rule v2.0 (bot difficulty below the old easiest level): 0 (the default, every preset) changes nothing; 1 adds up to
        /// SlowReaction seconds of reaction delay and ExtraAimNoise radians of aim noise, takes SafetyMarginLoss and StartSafetyLoss
        /// seconds off the safety margins (the bot returns later and starts loops near enemies, so it is cut more often) and makes
        /// mistakes more likely (AiController.DrawMistake). Set by ApplyDifficulty.
        /// </summary>
        public double Sloppiness;
        public double DepartureSafetyFactor = 1.0;
        public double CutReactionDelay;
        public double? DangerReactionDelay;
        public double? DangerSafetyMargin;
        public double DangerSenseRadius = double.PositiveInfinity;
        public double ExcursionDepthFactor = 1.0;
        public double Difficulty = 1.0;

        public const double SlowReaction = 0.35;
        public const double ExtraAimNoise = 0.10;
        public const double SafetyMarginLoss = 0.25;
        public const double StartSafetyLoss = 0.20;

        public double DepthMin => Lerp(2.5, 5.5, Ambition);
        public double DepthMax => Lerp(5.0, 14.0, Ambition);
        public double MaxTrailLength => Lerp(16.0, 48.0, Ambition);
        public double SafetyMargin => Math.Max(0.05, Lerp(0.3, 1.5, Caution) - SafetyMarginLoss * Sloppiness);   // seconds
        public double StartSafety => Math.Max(0.05, Lerp(0.25, 1.0, Caution) - StartSafetyLoss * Sloppiness);
        public double RiskWeight => Lerp(0.5, 2.5, Caution);
        public double CompactWeight => 0.5 * Caution;
        public double DwellExtra => 2.0 * Caution * (1.0 - Ambition);   // seconds
        public double RivalLandValue => Lerp(0.2, 1.5, Aggression);
        public double AttackRange => Lerp(5.0, 14.0, Aggression);
        public double AttackDrive => 0.4 + 1.2 * Aggression;
        public double ReactionDelay => Lerp(0.45, 0.15, Skill) + SlowReaction * Sloppiness;      // seconds (up to 0.8 s)
        public double AimNoise => Lerp(0.14, 0.04, Skill) + ExtraAimNoise * Sloppiness;           // radians (gesture dead band, see AiController)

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
        /// M3-6, remapped by rule v2.0: one scalar in 0..1 is mapped to the old scale E = -0.5 + 1.4 d (0 is much weaker than the
        /// old easiest level 0.25, 1 is the old 0.9, the old 0.5 table is d about 0.714). E moves Skill, Aggression and HumanFocus
        /// as the old mapping did, extended below 0.25; below E = 0.25 the bot also gets Sloppiness (up to 1 at d = 0: slower
        /// reaction, more aim noise, more mistakes, thinner safety margins). The line-up of BotFactory follows d.
        /// </summary>
        public void ApplyDifficulty(double difficulty)
        {
            double d = Clamp(difficulty, 0.0, 1.0);
            Difficulty = d;
            DepartureSafetyFactor = d;
            CutReactionDelay = 1.2 * (1.0 - d) * (1.0 - d);
            DangerSenseRadius = Lerp(6.0, 16.0, d);
            DangerReactionDelay = DifficultyReactionDelay(d);
            DangerSafetyMargin = Lerp(0.1, 1.2, d);
            ExcursionDepthFactor = Lerp(1.5, 1.0, d);
            double e = OldScale(d);
            Sloppiness = Clamp((0.25 - e) / 0.75, 0.0, 1.0);
            Skill = Clamp(Skill + (e - 0.5) * 0.5, 0.05, 0.97);
            Aggression = Clamp(Aggression + (e - 0.5) * 0.2 - 0.10 * Sloppiness, 0.05, 0.97);
            HumanFocus *= 0.75 + 0.5 * e;
        }

        /// <summary>The difficulty scale of the old mapping (M3-6) that a 0..1 difficulty stands for: -0.5 at 0, 0.9 at 1.</summary>
        public static double OldScale(double difficulty) => -0.5 + 1.4 * Clamp(difficulty, 0.0, 1.0);

        /// <summary>Copies every knob (not the name) from another instance.</summary>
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
            Sloppiness = o.Sloppiness;
            DepartureSafetyFactor = o.DepartureSafetyFactor;
            CutReactionDelay = o.CutReactionDelay;
            DangerReactionDelay = o.DangerReactionDelay;
            DangerSafetyMargin = o.DangerSafetyMargin;
            DangerSenseRadius = o.DangerSenseRadius;
            ExcursionDepthFactor = o.ExcursionDepthFactor;
            Difficulty = o.Difficulty;
        }

        private static double DifficultyReactionDelay(double difficulty)
        {
            double[] delays = { 2.0, 1.4, 0.8, 0.4, 0.15 };
            double position = difficulty * 4.0;
            int lower = Math.Min((int)position, 3);
            return Lerp(delays[lower], delays[lower + 1], position - lower);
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


