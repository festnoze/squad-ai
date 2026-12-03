// Rule v2.8 (docs/BOT_AI_V2.md section 22): what the bots know about the spark skill and the away speed. Deterministic
// scenarios read through reflection (the decision helpers are private), NUnit 3.5 features only.
using System;
using System.Reflection;
using NUnit.Framework;
using PainterIO.Core;
using static PainterIO.Tests.SimTestKit;

namespace PainterIO.Tests
{
    public class AiSparkSkillV28Tests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        /// <summary>
        /// The bot (player 0, a hunter) stands at home at (5.25, -0.75) on [1, 5.5] x [-4, -0.5]; the victim (player 1) owns
        /// [12, 16] x [-4, 4] and is out on the trail (12, 3) - (6, 3) - (6, 0) - (7, 0) (10 u), heading home (East), about
        /// 5 u (0.83 s) from it. The bot's best exposed sample is (6, 0.3) (arc 8.7), which it reaches in about 0.36 s: the
        /// gap is then about 3.5 u, which a x4 spark (closing at 18 u/s) covers in time and a x1.5 spark (3 u/s) does not.
        /// </summary>
        private static Simulation Duel(AiController bot, PlayerSkills botSkills, PlayerSkills victimSkills)
        {
            var b = new SimBuilder(60);
            b.AddRect(1, -4, 5.5, -0.5, V(5.25, -0.75), North, bot);
            b.AddRect(12, -4, 16, 4, V(14, 0), East, new ConstantHeadingController(East));
            b.AddIdle(IdleCorners[0]);
            if (botSkills != null) b.Config.Skills = new[] { botSkills, victimSkills, new PlayerSkills() };
            Simulation sim = b.Build();
            sim.DebugSetTrail(1, new[] { V(12, 3), V(6, 3), V(6, 0), V(7, 0) });
            return sim;
        }

        private static bool Eval(AiController bot, Simulation sim, int victim, out bool lethal, out double desire)
        {
            MethodInfo eval = typeof(AiController).GetMethod("EvalVictim", Private);
            var args = new object[] { sim.Players[0], victim, sim.Time, false, null };
            bool found = (bool)eval.Invoke(bot, args);
            object strike = args[4];
            lethal = found && (bool)strike.GetType().GetField("Lethal").GetValue(strike);
            desire = found ? (double)strike.GetType().GetField("Desire").GetValue(strike) : double.NaN;
            return found;
        }

        [Test]
        public void V28_Bot_ARivalWithoutSparkIsALethalStrikeWhereASlowSparkLetsItEscape()
        {
            var noSparkBot = new AiController(AiTraits.Preset(AiArchetype.Hunter), 5);
            Simulation a = Duel(noSparkBot, new PlayerSkills { SparkSpeedFactor = 2.0 }, new PlayerSkills());
            Assert.IsTrue(a.View.DiesOnCut(1));
            noSparkBot.DesiredHeading(a.View, 0);   // binds and takes the first decision
            Assert.IsTrue(Eval(noSparkBot, a, 1, out bool lethal, out double desire), "a strike exists");
            Assert.IsTrue(lethal, "any cut before the victim is home kills a rival without spark");

            var slowSparkBot = new AiController(AiTraits.Preset(AiArchetype.Hunter), 5);
            Simulation b = Duel(slowSparkBot, new PlayerSkills { SparkSpeedFactor = 2.0 }, new PlayerSkills { SparkSpeedFactor = 1.5 });
            slowSparkBot.DesiredHeading(b.View, 0);
            bool found = Eval(slowSparkBot, b, 1, out bool lethal2, out double desire2);
            Assert.IsFalse(found && lethal2, "a x1.5 spark (closing at 3 u/s) cannot catch the victim before it is home");

            var fastSparkBot = new AiController(AiTraits.Preset(AiArchetype.Hunter), 5);
            Simulation c = Duel(fastSparkBot, new PlayerSkills { SparkSpeedFactor = 2.0 }, new PlayerSkills { SparkSpeedFactor = 4.0 });
            fastSparkBot.DesiredHeading(c.View, 0);
            Assert.IsTrue(Eval(fastSparkBot, c, 1, out bool lethal3, out double desire3));
            Assert.IsTrue(lethal3, "a x4 spark (closing at 18 u/s) catches it");
            Assert.That(desire, Is.GreaterThan(desire3), "a sure kill is worth more than a spark race");
        }

        [Test]
        public void V28_Bot_PageModeClosingIsTheRoundsSpark()
        {
            var bot = new AiController(AiTraits.Preset(AiArchetype.Hunter), 5);
            Simulation sim = Duel(bot, null, null);
            bot.DesiredHeading(sim.View, 0);
            MethodInfo closing = typeof(AiController).GetMethod("Closing", Private);
            double vv = sim.View.EffectiveSpeed(1);
            Assert.AreEqual(sim.Config.SparkSpeedOf(sim.View.TotalSpeedMultiplier(1)) - vv, (double)closing.Invoke(bot, new object[] { 1, vv }),
                            "exactly the expression of before rule v2.8");
            Assert.AreEqual(0.0, (double)typeof(AiController).GetMethod("CutDanger", Private).Invoke(bot, null));
        }

        [TestCase(0.0, 1.0)]
        [TestCase(4.0, 0.6)]
        [TestCase(3.0, 0.3)]
        [TestCase(2.0, 0.0)]
        [TestCase(1.5, 0.0)]
        public void V28_Bot_CutDangerFollowsItsOwnSpark(double spark, double danger)
        {
            var bot = new AiController(AiTraits.Preset(AiArchetype.Conqueror), 9);
            Simulation sim = Duel(bot, new PlayerSkills { SparkSpeedFactor = spark }, new PlayerSkills());
            bot.DesiredHeading(sim.View, 0);
            Assert.AreEqual(danger, (double)typeof(AiController).GetMethod("CutDanger", Private).Invoke(bot, null), 1e-12);
        }

        [Test]
        public void V28_Bot_WithoutSparkItDrawsShorterLoopsAndKeepsAWiderMargin()
        {
            var safe = new AiController(AiTraits.Preset(AiArchetype.Conqueror), 9);
            Simulation a = Duel(safe, new PlayerSkills { SparkSpeedFactor = 1.5 }, new PlayerSkills());
            safe.DesiredHeading(a.View, 0);
            var bare = new AiController(AiTraits.Preset(AiArchetype.Conqueror), 9);
            Simulation b = Duel(bare, new PlayerSkills(), new PlayerSkills());
            bare.DesiredHeading(b.View, 0);
            var fast = new AiController(AiTraits.Preset(AiArchetype.Conqueror), 9);
            Simulation c = Duel(fast, new PlayerSkills { SparkSpeedFactor = 4.0 }, new PlayerSkills());
            fast.DesiredHeading(c.View, 0);

            Assert.That(bare.Effective.MaxTrailLength, Is.LessThan(fast.Effective.MaxTrailLength));
            Assert.That(fast.Effective.MaxTrailLength, Is.LessThan(safe.Effective.MaxTrailLength));
            Assert.That(bare.Effective.SafetyMargin, Is.GreaterThan(safe.Effective.SafetyMargin));
            FieldInfo extra = typeof(AiController).GetField("marginExtra", Private);
            Assert.AreEqual(0.0, (double)extra.GetValue(safe), 1e-12);
            Assert.AreEqual(0.5, (double)extra.GetValue(bare), 1e-12, "a wider margin before a rival head reaches its trail");
            Assert.AreEqual(0.3, (double)extra.GetValue(fast), 1e-12);
        }

        [Test]
        public void V28_Bot_ItsTimingUsesItsOwnAwaySpeed()
        {
            var bot = new AiController(AiTraits.Preset(AiArchetype.Conqueror), 9);
            Simulation sim = Duel(bot, new PlayerSkills { SparkSpeedFactor = 2.0, AwaySpeedFactor = 1.5 }, new PlayerSkills { AwaySpeedFactor = 1.2 });
            sim.DebugSetTrail(0, new[] { V(5.25, -0.5), V(5.25, 1.5), V(3, 1.5) });
            bot.DesiredHeading(sim.View, 0);
            Assert.AreEqual(9.0, (double)typeof(AiController).GetField("speed", Private).GetValue(bot), 1e-12, "trailing at 6 x 1.5");
            double timeHome = (double)typeof(AiController).GetField("timeHome", Private).GetValue(bot);
            double distHome = (double)typeof(AiController).GetField("distHome", Private).GetValue(bot);
            Assert.AreEqual(distHome / 9.0, timeHome, 1e-9, "the way home at its away speed (instant turns)");
            Assert.AreEqual(7.2, sim.View.EffectiveSpeed(1), 1e-12, "a trailing rival at its own away speed");
            Assert.AreEqual(2.0 * 9.0, sim.View.SparkSpeedFor(0), 1e-12);
        }
    }
}
