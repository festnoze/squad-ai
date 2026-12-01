// Bot AI v2: the one place that builds bot controllers for the runtime (GameSession), so the brain can be switched.
using System;

namespace PainterIO.Core
{
    public enum BotBrain { Legacy, V2 }

    public static class BotFactory
    {
        /// <summary>The brain real rounds and the attract match use unless the command line says otherwise.</summary>
        public static BotBrain DefaultBrain = BotBrain.V2;

        /// <summary>
        /// The default difficulty (rule v2.0, lowered: the bots were far too hard to eliminate). 0.3 is a little weaker than
        /// the old easiest level (0.25 on the old scale); the personality table as written is about 0.714.
        /// </summary>
        public const double DefaultDifficulty = 0.3;

        /// <summary>
        /// Builds the bot of a slot (the player index). Real rounds use slots 1 to 3 (Conqueror, Guardian, Hunter at the default
        /// difficulty); the attract match uses slots 0 to 3 (Opportunist, Conqueror, Guardian, Hunter). The legacy brain keeps
        /// its old line-ups. gentle (the first round of a new player) makes the bots rarely target the human. difficulty (0..1,
        /// see AiTraits.ApplyDifficulty) moves Skill, Aggression, HumanFocus and Sloppiness of the bot and changes the line-up of
        /// a real round (M3-6, remapped by rule v2.0);
        /// the V2 bot draws its knobs around its archetype from its own seed (M3-5).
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

        /// <summary>Rule v2.0: below this difficulty the line-up has no hunter (Auto stays under it for the first 18 won countries).</summary>
        public const double NoHunterBelow = 0.4;

        /// <summary>Rule v2.0: from this difficulty the line-up has two hunters (the manual 100 percent).</summary>
        public const double TwoHuntersFrom = 0.8;

        public static AiArchetype ArchetypeOfSlot(int slot, bool attract, double difficulty = DefaultDifficulty)
        {
            AiArchetype[] demo = { AiArchetype.Opportunist, AiArchetype.Conqueror, AiArchetype.Guardian, AiArchetype.Hunter };
            if (attract) return demo[slot % demo.Length];
            AiArchetype[] real;
            if (difficulty < NoHunterBelow) real = new[] { AiArchetype.Conqueror, AiArchetype.Guardian, AiArchetype.Opportunist };   // no hunter
            else if (difficulty >= TwoHuntersFrom) real = new[] { AiArchetype.Hunter, AiArchetype.Conqueror, AiArchetype.Hunter };    // two hunters
            else real = new[] { AiArchetype.Conqueror, AiArchetype.Guardian, AiArchetype.Hunter };
            return real[(slot - 1 + real.Length) % real.Length];
        }
    }
}
