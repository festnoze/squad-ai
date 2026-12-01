// Bot AI v2: the one place that builds bot controllers for the runtime (GameSession), so the brain can be switched.
using System;

namespace PainterIO.Core
{
    public enum BotBrain { Legacy, V2 }

    public static class BotFactory
    {
        /// <summary>The brain real rounds and the attract match use unless the command line says otherwise.</summary>
        public static BotBrain DefaultBrain = BotBrain.V2;

        /// <summary>The difficulty of Create when the caller gives none (the game always passes its own, 0..1).</summary>
        public const double DefaultDifficulty = 0.3;

        /// <summary>
        /// Builds the bot of a slot (the player index). Real rounds use slots 1 to 3, with the line-up of the difficulty
        /// (AiDifficulty.Lineup); the attract match uses slots 0 to 3 (Opportunist, Conqueror, Guardian, Hunter) and ignores
        /// the difficulty. The legacy brain keeps its old line-ups. gentle (the first round of a new player) makes the bots
        /// rarely target the human. difficulty (0..1, docs/BOT_AI_V2.md section 16) sets every lever of the V2 bot
        /// (AiTraits.ApplyDifficulty) and its archetype; the V2 bot draws its knobs around its archetype from its own
        /// seed (M3-5). Two parts of the same difficulty are NOT in the controller and are the caller's to apply: the pawn
        /// speed (SpeedFactors, into SimConfig.PawnSpeedFactors) and, in a skill tree round, the skill budget
        /// (BotSkillDraw.Skills with the difficulty).
        /// </summary>
        public static IController Create(BotBrain brain, int slot, ulong seed, bool gentle, bool attract = false,
                                         double difficulty = DefaultDifficulty)
        {
            if (slot < 0) throw new ArgumentOutOfRangeException(nameof(slot));
            if (brain == BotBrain.V2)
            {
                AiTraits traits = AiTraits.Generate(ArchetypeOfSlot(slot, attract, difficulty), seed);
                if (!attract) traits.ApplyDifficulty(difficulty);
                if (gentle) traits.HumanAttackScale = 0.3;
                return new AiController(traits, seed);
            }
            BotStyle[] real = { BotStyle.Balanced, BotStyle.Greedy, BotStyle.Aggressive };
            BotStyle[] demo = { BotStyle.Balanced, BotStyle.Balanced, BotStyle.Greedy, BotStyle.Aggressive };
            BotStyle style = attract ? demo[slot % demo.Length] : real[(slot - 1 + real.Length) % real.Length];
            BotPersonality personality = BotPersonality.Preset(style);
            if (gentle) personality.HumanAttackScale = 0.3;
            return new BotController(personality, seed, difficulty);
        }

        /// <summary>Below this difficulty the line-up of a real round has no hunter (AiDifficulty.HunterFrom).</summary>
        public const double NoHunterBelow = AiDifficulty.HunterFrom;

        /// <summary>From this difficulty the line-up has two hunters (AiDifficulty.TwoHuntersFrom).</summary>
        public const double TwoHuntersFrom = AiDifficulty.TwoHuntersFrom;

        /// <summary>The archetype of a slot: the attract line-up, or the line-up of the difficulty (AiDifficulty.Lineup, slots 1 to 3).</summary>
        public static AiArchetype ArchetypeOfSlot(int slot, bool attract, double difficulty = DefaultDifficulty)
        {
            AiArchetype[] demo = { AiArchetype.Opportunist, AiArchetype.Conqueror, AiArchetype.Guardian, AiArchetype.Hunter };
            if (attract) return demo[slot % demo.Length];
            AiArchetype[] real = AiDifficulty.Lineup(difficulty);
            return real[(slot - 1 + real.Length) % real.Length];
        }

        /// <summary>
        /// The pawn speed factors of a real round at that difficulty, for SimConfig.PawnSpeedFactors: 1 for the human
        /// (humanIndex; -1 = nobody), AiDifficulty.SpeedFactor(difficulty) for every other player. Null when that factor is
        /// 1 (from difficulty 0.75 on), so the simulation takes its untouched path. Whatever the brain: the handicap is the
        /// pawn's. Never used for the attract match.
        /// </summary>
        public static double[] SpeedFactors(int playerCount, int humanIndex, double difficulty)
        {
            double factor = AiDifficulty.SpeedFactor(difficulty);
            if (!(factor < 1.0) || playerCount <= 0) return null;
            var factors = new double[playerCount];
            for (int i = 0; i < playerCount; i++) factors[i] = i == humanIndex ? 1.0 : factor;
            return factors;
        }
    }
}
