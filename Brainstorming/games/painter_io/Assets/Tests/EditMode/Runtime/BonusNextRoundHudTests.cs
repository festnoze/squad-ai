// Next round presentation of the bonus level stock (docs/BONUS_LEVEL_PLAN.md task T10; rule v2.7, section 9: the stock is
// bought as packs of BonusLevelRules.SpeedPackSeconds / ShieldPackSeconds, up to BoostStockCap / ShieldStockCap): the
// shield chip's ring with a long start shield never goes above 1 (Hud.ShieldChipDuration / ShieldChipRatio), the start
// badge text, the recognition of the time-0 started events of a start effect (Hud.IsStartEffect), and the HUD reaction to
// them: one toast for the stock, no shield in the results tally, no kill reward toast.
using System.Linq;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;

namespace PainterIO.Tests
{
    public sealed class BonusNextRoundHudTests
    {
        private const int Fr = Strings.French;
        private const int En = Strings.English;

        private static PlayerSkills Skills(double shieldDuration, double killShieldDuration)
        {
            return new PlayerSkills { ShieldDuration = shieldDuration, KillShieldDuration = killShieldDuration };
        }

        [Test]
        public void ShieldChipRatio_FullShieldStock_NeverAboveOne()
        {
            foreach (double start in new double[] { BonusLevelRules.ShieldPackSeconds, BonusLevelRules.ShieldStockCap })
            {
                foreach (PlayerSkills skills in new[] { null, PlayerSkills.None, Skills(5.0, 0.0), Skills(7.0, 5.0) })
                {
                    string who = (skills == null ? "no skills" : GameSession.Describe(skills)) + ", start " + start;
                    Assert.That(Hud.ShieldChipDuration(skills, start, 0.0), Is.EqualTo(start), who + ": the start shield is the longest");
                    // The render clock starts a fraction of a tick before 0, so the seconds left can exceed the stock a little.
                    Assert.That(Hud.ShieldChipRatio(start + 0.016, skills, start, -0.016), Is.EqualTo(1f), who);
                    for (double t = -0.02; t <= start + 5.0; t += 0.05)
                    {
                        double left = System.Math.Max(0.0, start - t);
                        float ratio = Hud.ShieldChipRatio(left, skills, start, t);
                        Assert.That(ratio, Is.InRange(0f, 1f), who + " at t = " + t);
                    }
                    // The ring empties with the seconds (a denominator of max(kill, field) = 5 s would keep it full for long).
                    Assert.That(Hud.ShieldChipRatio(0.75 * start, skills, start, 0.25 * start), Is.EqualTo(0.75f).Within(1e-6), who);
                    Assert.That(Hud.ShieldChipRatio(0.25 * start, skills, start, 0.75 * start), Is.EqualTo(0.25f).Within(1e-6), who);
                    Assert.That(Hud.ShieldChipRatio(0.0, skills, start, start), Is.EqualTo(0f), who);
                }
            }
        }

        [Test]
        public void ShieldChipDuration_AfterTheStartShield_BackToTheRoundDurations()
        {
            double start = BonusLevelRules.ShieldPackSeconds;   // one immunity pack: 30 s
            PlayerSkills skills = Skills(5.0, 3.0);
            Assert.That(Hud.ShieldChipDuration(skills, 0.0, 10.0), Is.EqualTo(5.0), "no stock: max(kill, field) as before");
            Assert.That(Hud.ShieldChipDuration(null, 0.0, 10.0), Is.EqualTo(TraitDefaults.KillShieldDuration));
            Assert.That(Hud.ShieldChipDuration(skills, start, start - 0.1), Is.EqualTo(start));
            Assert.That(Hud.ShieldChipDuration(skills, start, start), Is.EqualTo(5.0), "the start shield is over");
            // A field Shield picked once the stock ran out fills the whole ring (not a sixth of it).
            Assert.That(Hud.ShieldChipRatio(5.0, skills, start, start + 2.0), Is.EqualTo(1f));
            // A field Shield picked at start - 2 s extends the stock to start + 3 s: never above 1 on either side of the stock end.
            double end = start + 3.0;
            Assert.That(Hud.ShieldChipRatio(end - (start - 1.0), skills, start, start - 1.0), Is.EqualTo((float)(4.0 / start)).Within(1e-6));
            Assert.That(Hud.ShieldChipRatio(end - (start + 1.0), skills, start, start + 1.0), Is.EqualTo(0.4f).Within(1e-6));
            Assert.That(Hud.ShieldChipRatio(1.0, PlayerSkills.None, 0.0, 3.0), Is.InRange(0f, 1f));
        }

        [Test]
        public void StartBadgeText_BothLanguages_OnlyThePartsAboveZero()
        {
            Assert.That(Hud.StartBadgeText(120, 60, Fr), Is.EqualTo("Départ : vitesse 120 s · bouclier 60 s"));
            Assert.That(Hud.StartBadgeText(120, 60, En), Is.EqualTo("Start: speed 120 s · shield 60 s"));
            Assert.That(Hud.StartBadgeText(60, 0, Fr), Is.EqualTo("Départ : vitesse 60 s"));
            Assert.That(Hud.StartBadgeText(0, 30, En), Is.EqualTo("Start: shield 30 s"));
            Assert.That(Hud.StartBadgeText(0, 0, Fr), Is.Null);
        }

        [Test]
        public void IsStartEffect_OnlyTheTimeZeroEventsWithoutAnotherPlayer()
        {
            Assert.That(Hud.IsStartEffect(new SimEvent { Type = SimEventType.BoostStarted, Player = 0, Time = 0.0, Value = 60.0 }), Is.True);
            Assert.That(Hud.IsStartEffect(new SimEvent { Type = SimEventType.ShieldStarted, Player = 0, Other = -1, Time = 0.0, Value = 30.0 }), Is.True);
            Assert.That(Hud.IsStartEffect(new SimEvent { Type = SimEventType.ShieldStarted, Player = 0, Other = -1, Time = 31.5, Value = 36.5 }), Is.False, "a field Shield");
            Assert.That(Hud.IsStartEffect(new SimEvent { Type = SimEventType.ShieldStarted, Player = 0, Other = 2, Time = 0.0, Value = 3.0 }), Is.False, "a kill shield");
            Assert.That(Hud.IsStartEffect(new SimEvent { Type = SimEventType.BoostStarted, Player = 0, Time = 12.0, Value = 17.0 }), Is.False, "a field Boost");
            Assert.That(Hud.IsStartEffect(new SimEvent { Type = SimEventType.CollectiblePicked, Player = 0, Time = 0.0 }), Is.False);
            Assert.That(Hud.IsStartEffect(null), Is.False);

            // The real events of a Simulation given start effects (a full stock).
            var setup = new SimSetup
            {
                HumanIndex = 0,
                StartBoostSeconds = new[] { (double)BonusLevelRules.BoostStockCap, 0.0 },
                StartShieldSeconds = new[] { (double)BonusLevelRules.ShieldStockCap, 0.0 },
            };
            var sim = new Simulation(new SimConfig(), new IController[] { new ExternalController(), new ExternalController() }, setup);
            sim.Step();
            SimEvent[] started = sim.LastEvents.Where(e => e.Type == SimEventType.BoostStarted || e.Type == SimEventType.ShieldStarted).ToArray();
            Assert.That(started.Length, Is.EqualTo(2));
            Assert.That(started.All(Hud.IsStartEffect), Is.True);
        }

        [Test]
        public void StartEffects_OneToast_NoShieldInTheTally_NoKillRewardToast()
        {
            double boostSeconds = BonusLevelRules.SpeedPackSeconds, shieldSeconds = BonusLevelRules.ShieldPackSeconds;
            bool memoryOnly = SaveData.MemoryOnly;
            SaveData.MemoryOnly = true;
            UiRoot ui = UiRoot.Create(null);
            GameSession s = GameSession.CreateRound(4242UL, false);
            try
            {
                Hud hud = ui.Hud;
                hud.Bind(s);
                int h = s.HumanIndex;
                Assert.That(h, Is.EqualTo(0));
                hud.OnSimEvent(s, new SimEvent { Type = SimEventType.BoostStarted, Player = h, Time = 0.0, Value = boostSeconds }, false);
                hud.OnSimEvent(s, new SimEvent { Type = SimEventType.ShieldStarted, Player = h, Other = -1, Time = 0.0, Point = Vec2d.Zero, Value = shieldSeconds }, false);
                Assert.That(hud.CurrentToast, Is.EqualTo(Strings.Format("toast.boost", TraitText.Seconds(boostSeconds, Strings.Language))));
                Assert.That(hud.CurrentToastSub, Is.EqualTo(Strings.Format("toast.shield", TraitText.Seconds(shieldSeconds, Strings.Language))),
                    "the start shield joins the start boost's toast");
                Assert.That(hud.QueuedToasts, Is.EqualTo(0), "one pill for the stock");
                Assert.That(hud.Rewards.Shields, Is.EqualTo(0), "the stock is not a shield of the results tally");
                Assert.That(hud.Rewards.Any, Is.False);

                // A shield-only stock gets its own plain toast, still out of the tally.
                hud.Bind(s);
                hud.OnSimEvent(s, new SimEvent { Type = SimEventType.ShieldStarted, Player = h, Other = -1, Time = 0.0, Value = (double)BonusLevelRules.ShieldStockCap }, false);
                Assert.That(hud.CurrentToast, Is.EqualTo(Strings.Format("toast.shield", TraitText.Seconds(BonusLevelRules.ShieldStockCap, Strings.Language))));
                Assert.That(hud.CurrentToastSub, Is.Null);
                Assert.That(hud.Rewards.Shields, Is.EqualTo(0));

                // A field Shield later in the round still counts, as before.
                hud.OnSimEvent(s, new SimEvent { Type = SimEventType.ShieldStarted, Player = h, Other = -1, Time = 70.0, Value = 75.0 }, false);
                Assert.That(hud.Rewards.Shields, Is.EqualTo(1));
            }
            finally
            {
                s.Close();
                Object.DestroyImmediate(ui.gameObject);
                SaveData.MemoryOnly = memoryOnly;
            }
        }
    }
}
