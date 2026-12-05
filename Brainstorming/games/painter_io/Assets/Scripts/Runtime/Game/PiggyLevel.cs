// Rule v2.15 (docs/BONUS_LEVELS_V3.md section 6): the session of the bonus level CASSE-TIRELIRES / PIGGY SMASH. The round
// itself is the Core's BonusPiggyField (the same config, setup and controllers as the Core tests); this file adds what the
// runtime needs: the names, the human's skills of the bonus level config, the view plan (camera, ground, walls, gold
// players, the level driver) and the most the level can pay. BonusLevelSession.Create calls CreateSession for
// BonusLevelMode.Piggy.
using System;
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    public static class PiggyLevel
    {
        /// <summary>Visible width (u) of the level in portrait: close enough to feel the speed, the edge arrows find the rest.</summary>
        public const float ViewWidth = 21f;

        /// <summary>The gold of the piggy banks (sRGB), and the pale gold used when the human's own colour is too close to it.</summary>
        public static readonly Color Gold = new Color(1.0f, 0.80f, 0.18f, 1f);
        public static readonly Color PaleGold = new Color(1.0f, 0.93f, 0.62f, 1f);

        /// <summary>
        /// A piggy bank level session for that level index (a negative index counts as 0): BonusLevelSession.Config (the
        /// human's purchases without speed skill or field bonus), made the round of BonusPiggyField.Generate(config.Seed)
        /// (BonusPiggyField.ApplyTo / Setup / Controllers: the human shielded, HumanSpeedFactor, the piggy banks slow,
        /// without spark and capturing nothing), PiggyDuration long. The human is "Toi" / "You", the piggy banks "Tirelire
        /// 1" to "Tirelire 8". View: the camera follows the pawn at ViewWidth, the bonus ground with the arena walls and
        /// the paint layer over it (PiggyPaint; the biome's composite when its shader is missing), the piggy banks in gold
        /// with their own pawn (PiggyMarkers), PiggyLevelDriver attached. BonusExtraCoinsPossible = PiggyPayout.MaxCoins.
        /// CountsForStats false, IsBonusLevel true, waits at the ready gate.
        /// </summary>
        public static GameSession CreateSession(int levelIndex)
        {
            int index = Math.Max(0, levelIndex);
            SimConfig config = BonusLevelSession.Config(index);
            double duration = BonusLevelRules.DurationOf(BonusLevelMode.Piggy);
            BonusPiggyField field = BonusPiggyField.Generate(config.Seed);
            PlayerSkills human = config.Skills != null && config.Skills.Length > 0 ? config.Skills[0] : null;
            field.ApplyTo(config, human, duration);

            int n = field.PlayerCount;
            var names = new string[n];
            names[0] = Strings.Get(Palette.HumanNameKey);
            for (int i = 1; i < n; i++) names[i] = NameOf(i);
            SimSetup setup = field.Setup(names, duration);
            var controller = new ExternalController();

            Color gold = PiggyColor();
            Color goldLinear = gold.linear;
            float half = (float)BonusPiggyField.ArenaHalfSize;
            var view = new BonusLevelView
            {
                Camera = BonusCamera.Wide,
                ViewWidth = ViewWidth,
                Ground = PiggyPaint.ShaderFound,
                Walls = true,
                Area = new Rect(-half, -half, 2f * half, 2f * half),
                Attach = PiggyLevelDriver.Attach,
                PlayerColor = player => BonusPiggyField.IsPiggy(player) ? goldLinear : (Color?)null,
                OwnPawn = BonusPiggyField.IsPiggy,
            };
            var session = new GameSession(config, setup, field.Controllers(controller), false)
            {
                CountsForStats = false,
                IsBonusLevel = true,
                BonusLevelIndex = index,
                BonusMode = BonusLevelMode.Piggy,
                LevelView = view,
                BonusExtraCoinsPossible = PiggyPayout.MaxCoins(BonusPiggyField.PiggyCount),
            };
            session.AwaitStart();
            return session;
        }

        /// <summary>The name of a piggy bank ("Tirelire 3" / "Piggy 3" for player index 3).</summary>
        public static string NameOf(int player) => Strings.Format("bonus.piggy.name", player);

        /// <summary>The colour of the piggy banks (sRGB): Gold, or PaleGold when the human's own colour is close to gold.</summary>
        public static Color PiggyColor()
        {
            Color human = Palette.ColorOf(0);
            float dr = human.r - Gold.r, dg = human.g - Gold.g, db = human.b - Gold.b;
            return dr * dr + dg * dg + db * db < 0.09f ? PaleGold : Gold;
        }
    }
}
