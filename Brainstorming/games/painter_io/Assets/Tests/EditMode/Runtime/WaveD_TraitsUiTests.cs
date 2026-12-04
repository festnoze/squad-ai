// Owned by traits-ui (wave D-2), reworked for rule v2.0 (contract 35: the biome holds no power, the menu has a Powers page).
// EditMode checks of the trait texts (names and one-line descriptions of all 11 traits in FR and EN, with their parameters),
// the exact reward toasts, the procedural icons, the Powers page (PowersPanel: texts of every PowerSettings row in both languages,
// one row per power, preset and reset buttons, steppers and switches writing through PowerSettings, dimming), the reward chips,
// the kill toast merge and the results stats items. Every test runs with SaveData.MemoryOnly (no PlayerPrefs written).
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Tests
{
    public class WaveD_TraitsUiTests
    {
        private const int Fr = Strings.French;
        private const int En = Strings.English;

        private bool savedMemoryOnly;

        [SetUp]
        public void SetUp()
        {
            savedMemoryOnly = SaveData.MemoryOnly;
            SaveData.MemoryOnly = true;
            PowerSettings.ResetToDefaults();
            SkillProgress.TreeOn = false;   // rule v2.1: these tests exercise the page's own switches (the skill tree overrides them)
        }

        [TearDown]
        public void TearDown()
        {
            SaveData.MemoryOnly = savedMemoryOnly;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Strings.

        [Test]
        public void Options_DifficultyAndCameraZoom()
        {
            // The country size option is gone since 2026-12-04 (docs/COUNTRY_SIZE.md): each country has its own play area.
            Assert.IsTrue(SaveData.DefaultAutoZoomOn);
            SaveData.AutoZoomOn = true;
            Assert.IsTrue(SaveData.AutoZoomOn);
            SaveData.AutoZoomOn = false;
            Assert.IsFalse(SaveData.AutoZoomOn);
            Assert.AreEqual(2f, SaveData.DefaultCameraZoom);
            Assert.AreEqual(20.0, PowerSettings.GetValue(PowerIds.BotDifficulty, PowerIds.Percent), 1e-9);
            SaveData.CameraZoom = 1;
            Assert.AreEqual(1, SaveData.CameraZoom);
            SaveData.CameraZoom = 2;
            Assert.AreEqual(2, SaveData.CameraZoom);
            SaveData.CameraZoom = 1.56f;
            Assert.AreEqual(1.56f, SaveData.CameraZoom, 0.0001f);
            SaveData.CameraZoom = 0.1f;
            Assert.AreEqual(1f, SaveData.CameraZoom, 0.0001f);
            SaveData.CameraZoom = 4;
            Assert.AreEqual(3, SaveData.CameraZoom);
        }

        [Test]
        public void Powers_SelfCrossControlsLassoAndRoundConfiguration()
        {
            Assert.IsTrue(PowerSettings.IsOn(PowerIds.SelfCross));
            Assert.IsTrue(PowerSettings.IsOn(PowerIds.Lasso));
            const string testKey = "pio.europe.progress.lasso-ui-test";
            string previousKey = EuropeProgress.StorageKey;
            EuropeProgress.StorageKey = testKey;
            EuropeProgress.ResetProgress();
            UiRoot ui = UiRoot.Create(null);
            try
            {
                PowerRowView self = ui.Powers.Rows[IndexOf(ui.Powers, PowerIds.SelfCross)];
                PowerRowView lasso = ui.Powers.Rows[IndexOf(ui.Powers, PowerIds.Lasso)];
                ui.Powers.Relabel();
                Assert.IsTrue(lasso.Switch.Rect.GetComponent<Button>().interactable, "the lasso is available without any conquest");
                self.Switch.Rect.GetComponent<Button>().onClick.Invoke();
                ui.Powers.Relabel();
                Assert.IsFalse(PowerSettings.IsOn(PowerIds.SelfCross));
                Assert.IsFalse(PowerSettings.IsOn(PowerIds.Lasso));
                Assert.IsFalse(lasso.Switch.Rect.GetComponent<Button>().interactable);
                PowerSettings.SetOn(PowerIds.Lasso, true);
                Assert.IsFalse(PowerSettings.IsOn(PowerIds.Lasso));
                SimConfig config = GameSession.RoundConfig(1, true);
                Assert.IsFalse(config.SelfCrossAllowed);
                Assert.IsFalse(config.LassoEnabled, "a forced lasso cannot override the dependency");
                PowerSettings.ApplyPreset("Classic");
                Assert.IsFalse(PowerSettings.IsOn(PowerIds.SelfCross), "presets do not change the base rule");
                self.Switch.Rect.GetComponent<Button>().onClick.Invoke();
                ui.Powers.Relabel();
                Assert.IsTrue(PowerSettings.IsOn(PowerIds.SelfCross));
                Assert.IsTrue(lasso.Switch.Rect.GetComponent<Button>().interactable);
                Assert.IsFalse(PowerSettings.IsOn(PowerIds.Lasso));
                lasso.Switch.Rect.GetComponent<Button>().onClick.Invoke();
                Assert.IsTrue(PowerSettings.IsOn(PowerIds.Lasso));
                PowerSettings.ResetToDefaults();
                Assert.IsTrue(PowerSettings.IsOn(PowerIds.SelfCross));
                Assert.IsTrue(PowerSettings.IsOn(PowerIds.Lasso));
            }
            finally
            {
                Object.DestroyImmediate(ui.gameObject);
                PlayerPrefs.DeleteKey(testKey);
                EuropeProgress.StorageKey = previousKey;
            }
        }

        [Test]
        public void TraitsUi_EveryTraitHasANameAndADescriptionInBothLanguages()
        {
            Assert.AreEqual(11, TraitDefaults.All.Count, "BIOME_TRAITS 2 + 7: eleven traits");
            foreach (TraitId id in TraitDefaults.All)
            {
                foreach (int lang in new[] { Fr, En })
                {
                    Assert.IsTrue(Strings.Has(TraitText.NameKey(id), lang), id + " name, language " + lang);
                    Assert.IsTrue(Strings.Has(TraitText.DescKey(id), lang), id + " desc, language " + lang);
                    string d = TraitText.Describe(TraitDefaults.Spec(id), lang);
                    Assert.IsFalse(string.IsNullOrWhiteSpace(d), id + " description");
                    Assert.IsFalse(d.Contains("{") || d.Contains("}"), id + " description keeps a placeholder: " + d);
                    Assert.IsFalse(d.IndexOf((char)0x2014) >= 0, id + " em dash");
                    Assert.That(d.Length, Is.LessThanOrEqualTo(52), id + " one short line: " + d);
                }
            }
            foreach (string k in TraitText.VariantKeys)
            {
                Assert.IsTrue(Strings.Has(k, Fr), k);
                Assert.IsTrue(Strings.Has(k, En), k);
            }
        }

        [Test]
        public void TraitsUi_DescriptionsTakeTheTraitParameters()
        {
            Assert.AreEqual("Étincelle plus rapide : × 2,1", TraitText.Describe(new TraitSpec(TraitId.SparkSpeed, 2.1), Fr), "Feu");
            Assert.AreEqual("Étincelle plus lente : × 1,5", TraitText.Describe(new TraitSpec(TraitId.SparkSpeed, 1.5), Fr), "Électricité");
            Assert.AreEqual("Faster spark: × 2.1", TraitText.Describe(new TraitSpec(TraitId.SparkSpeed, 2.1), En));
            Assert.AreEqual("+30 % de vitesse sur ton terrain", TraitText.Describe(new TraitSpec(TraitId.Conduction, 1.3), Fr));
            Assert.AreEqual("Tu coupes de plus loin : +40 %", TraitText.Describe(new TraitSpec(TraitId.ArcReach, 1.4), Fr));
            Assert.AreEqual("Ton terrain s’étend toutes les 4 s", TraitText.Describe(new TraitSpec(TraitId.Propagation, 4.0, 1.0), Fr));
            Assert.AreEqual("Un anneau lasso toutes les 10 s", TraitText.Describe(new TraitSpec(TraitId.RingInterval, 10.0), Fr));
            Assert.AreEqual("+10 % de vitesse par élimination (max +30 %)", TraitText.Describe(new TraitSpec(TraitId.KillSpeedBoost, 0.1, 0.3), Fr));
            Assert.AreEqual("+10% speed per elimination (max +30%)", TraitText.Describe(new TraitSpec(TraitId.KillSpeedBoost, 0.1, 0.3), En));
            Assert.AreEqual("Invincible 3 s après une élimination", TraitText.Describe(new TraitSpec(TraitId.KillShield, 3.0), Fr));
            Assert.AreEqual("Invincible 2,5 s après une élimination", TraitText.Describe(new TraitSpec(TraitId.KillShield, 2.5), Fr));
            Assert.AreEqual("Élimine un rival : son terrain est à toi", TraitText.Describe(new TraitSpec(TraitId.KillInheritance, 1.0), Fr));
            Assert.AreEqual("Élimine un rival : 50 % de son terrain", TraitText.Describe(new TraitSpec(TraitId.KillInheritance, 0.5), Fr));
            Assert.AreEqual("Inertie", TraitText.Name(TraitId.Inertia, Fr));
            Assert.AreEqual("Bouclier", TraitText.Name(TraitId.KillShield, Fr));
            Assert.AreEqual("Shield", TraitText.Name(TraitId.KillShield, En));
        }

        [Test]
        public void TraitsUi_RewardToastsAreTheSpecTexts()
        {
            // BIOME_TRAITS 7.2: "Tu as pris le terrain de Safran !", "Vitesse +10 %", "Invincible 3 s".
            Assert.AreEqual("Tu as pris le terrain de Safran !", Strings.FormatIn(Fr, "toast.inherit", "Safran"));
            Assert.AreEqual("Vitesse +10 %", Strings.FormatIn(Fr, "toast.speed", TraitText.Percent(0.1, Fr)));
            Assert.AreEqual("Invincible 3 s", Strings.FormatIn(Fr, "toast.shield", TraitText.Seconds(3.0, Fr)));
            Assert.AreEqual("You took Saffron's land!", Strings.FormatIn(En, "toast.inherit", "Saffron"));
            Assert.AreEqual("Speed +10%", Strings.FormatIn(En, "toast.speed", TraitText.Percent(0.1, En)));
            Assert.AreEqual("Vitesse max : +30 %", Strings.FormatIn(Fr, "toast.speed_max", TraitText.Percent(0.3, Fr)));
            int lang = Strings.Language;
            Assert.AreEqual(Strings.FormatIn(lang, "toast.speed", TraitText.Percent(0.1, lang)), Hud.SpeedToast(0.1, 1.2, 0.3), "the gain of this kill");
            Assert.AreEqual(Strings.FormatIn(lang, "toast.speed_max", TraitText.Percent(0.3, lang)), Hud.SpeedToast(0.1, 1.3, 0.3), "at the cap: the total");
            Assert.AreEqual(Strings.FormatIn(lang, "toast.speed", TraitText.Percent(0.1, lang)), Hud.SpeedToast(0.1, 1.3, double.NaN), "unknown cap");
        }

        // ------------------------------------------------------------------------------------------------------------
        // Icons.

        [Test]
        public void TraitsUi_EveryTraitHasItsOwnVisibleIcon()
        {
            var seen = new HashSet<Sprite>();
            foreach (TraitId id in TraitDefaults.All)
            {
                Assert.IsTrue(TraitIcons.HasOwnShape(id), id + " has its own drawing");
                float c = TraitIcons.Coverage(id);
                Assert.That(c, Is.InRange(0.06f, 0.6f), id + " covers a readable share of the icon");
                Sprite s = TraitIcons.Get(id);
                Assert.IsNotNull(s, id.ToString());
                Assert.AreEqual(TraitIcons.Size, (int)s.rect.width);
                Assert.AreSame(s, TraitIcons.Get(id), "cached");
                Assert.IsTrue(seen.Add(s), id + " distinct sprite");
            }
            Assert.IsNotNull(TraitIcons.Check);
            // A sheet for the visual check (TestResults is outside Assets).
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "TestResults");
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "traits-ui_icons.png"), TraitIcons.RenderSheetPng(96));
        }

        // ------------------------------------------------------------------------------------------------------------
        // Powers page.

        [Test]
        public void TraitsUi_EveryPowerRowHasItsTextsAndIconInBothLanguages()
        {
            foreach (int lang in new[] { Fr, En })
            {
                foreach (PowerDef d in PowerSettings.All)
                {
                    Assert.IsTrue(Strings.Has(d.NameKey, lang), d.Id + " name, language " + lang);
                    Assert.IsTrue(Strings.Has(d.DescKey, lang), d.Id + " desc, language " + lang);
                    Assert.IsFalse(string.IsNullOrWhiteSpace(Strings.Get(d.NameKey, lang)), d.Id + " name text");
                    Assert.IsFalse(string.IsNullOrWhiteSpace(Strings.Get(d.DescKey, lang)), d.Id + " desc text");
                    Assert.IsTrue(Strings.Has(PowersPanel.GroupKey(d.Group), lang), d.Id + " group title");
                    foreach (PowerValue v in d.Values)
                    {
                        Assert.IsTrue(Strings.Has(v.LabelKey, lang), d.Id + "/" + v.Id + " label");
                        Assert.IsFalse(string.IsNullOrEmpty(PowerSettings.FormatValue(v, v.Default, lang)), d.Id + "/" + v.Id + " number text");
                    }
                    foreach (string key in d.ChoiceKeys) Assert.IsTrue(Strings.Has(key, lang), d.Id + " option " + key);
                }
                foreach (PowerPreset p in PowerSettings.Presets) Assert.IsTrue(Strings.Has(p.NameKey, lang), p.Id + " preset name");
                foreach (string key in new[] { "menu.powers", "powers.title", "power.presets", "power.reset", "options.back" })
                {
                    Assert.IsTrue(Strings.Has(key, lang), key + ", language " + lang);
                }
            }
            foreach (PowerDef d in PowerSettings.All) Assert.IsTrue(TraitIcons.PowerHasOwnShape(d.Id), d.Id + " has its own icon");
            Assert.AreEqual("Admin", Strings.Get("menu.powers", Fr));   // the menu button of the skills page reads "Admin" since 2026-12-02
            Assert.AreEqual("Admin", Strings.Get("menu.powers", En));
        }

        [Test]
        public void TraitsUi_TheMenuHasPowersAndOptionsButtonsAndNoTraitChips()
        {
            UiRoot ui = UiRoot.Create(null);
            try
            {
                Button[] buttons = ui.Menu.Canvas.GetComponentsInChildren<Button>(true);
                Assert.IsNotNull(System.Array.Find(buttons, b => b.name == "Options"));
                Assert.IsNotNull(System.Array.Find(buttons, b => b.name == "Powers"));
                foreach (Transform t in ui.Menu.Canvas.GetComponentsInChildren<Transform>(true))
                {
                    Assert.AreNotEqual("Traits", t.name, "a biome card holds no power: no trait chips");
                    Assert.AreNotEqual("BiomeRules", t.name, "no rules list under the cards");
                }
                foreach (Button b in ui.Settings.Canvas.GetComponentsInChildren<Button>(true))
                {
                    Assert.AreNotEqual("TraitMatrix", b.name);
                    Assert.AreNotEqual("Reset", b.name);
                }
            }
            finally
            {
                Object.DestroyImmediate(ui.gameObject);
            }
        }

        [Test]
        public void Options_ResetRequiresConfirmationAndRestoresSettingsPowersAndCountries()
        {
            const string testKey = "pio.europe.progress.options-reset-test";
            string previousKey = EuropeProgress.StorageKey;
            EuropeProgress.StorageKey = testKey;
            EuropeProgress.ResetProgress();
            UiRoot ui = UiRoot.Create(null);
            try
            {
                EuropeProgress.RecordWin("FR");
                Strings.Language = Strings.French;
                SaveData.MusicVolume = 0.3f;
                SaveData.SfxVolume = 0f;
                SaveData.Wins = 7;
                SaveData.TutExitDone = true;
                SaveData.AutoZoomOn = false;
                SaveData.CameraZoom = 3f;
                SaveData.RoundSeconds = 300;
                PowerSettings.SetValue(PowerIds.BotDifficulty, PowerIds.Percent, 75);
                PowerSettings.SetValue(PowerIds.SparkSpeed, PowerIds.Factor, 2.4);
                ui.OpenOptions();
                Button[] buttons = ui.Settings.Canvas.GetComponentsInChildren<Button>(true);
                Button reset = System.Array.Find(buttons, b => b.name == "Reset all");
                Button cancel = System.Array.Find(buttons, b => b.name == "Cancel" && b.transform.parent.name == "Reset confirmation");
                Button confirm = System.Array.Find(buttons, b => b.name == "Confirm" && b.transform.parent.name == "Reset confirmation");
                Assert.IsNotNull(reset);
                Assert.IsNotNull(cancel);
                Assert.IsNotNull(confirm);

                reset.onClick.Invoke();
                Assert.IsTrue(ui.Settings.ResetConfirmationOpen);
                Text warning = confirm.transform.parent.Find("Warning").GetComponent<Text>();
                Assert.That(warning.text, Does.Contain("pays conquis"));
                Assert.That(warning.preferredHeight, Is.LessThanOrEqualTo(warning.rectTransform.rect.height));
                cancel.onClick.Invoke();
                Assert.IsFalse(ui.Settings.ResetConfirmationOpen);
                Assert.AreEqual(1, EuropeProgress.Current.WonCount);
                Assert.AreEqual(75, PowerSettings.GetValue(PowerIds.BotDifficulty, PowerIds.Percent));
                Assert.AreEqual(0.3f, SaveData.MusicVolume, 1e-5f);
                Assert.AreEqual(0f, SaveData.SfxVolume, 1e-5f);

                reset.onClick.Invoke();
                confirm.onClick.Invoke();
                Assert.IsFalse(ui.Settings.ResetConfirmationOpen);
                Assert.AreEqual(0, EuropeProgress.Current.WonCount);
                Assert.AreEqual(SaveData.DefaultMusicVolume, SaveData.MusicVolume, 1e-5f);
                Assert.AreEqual(SaveData.DefaultSfxVolume, SaveData.SfxVolume, 1e-5f);
                Assert.IsTrue(SaveData.SoundOn);
                Assert.AreEqual(7, SaveData.Wins);
                Assert.IsTrue(SaveData.TutExitDone);
                Assert.IsTrue(SaveData.AutoZoomOn);
                Assert.AreEqual(SaveData.DefaultCameraZoom, SaveData.CameraZoom);
                Assert.AreEqual(SaveData.DefaultRoundSeconds, SaveData.RoundSeconds);
                Assert.AreEqual(20, PowerSettings.GetValue(PowerIds.BotDifficulty, PowerIds.Percent));
                Assert.AreEqual(Tuning.SparkSpeedFactor, PowerSettings.GetValue(PowerIds.SparkSpeed, PowerIds.Factor), 1e-5);
            }
            finally
            {
                Object.DestroyImmediate(ui.gameObject);
                EuropeProgress.StorageKey = previousKey;
                PlayerPrefs.DeleteKey(testKey);
            }
        }

        [Test]
        public void TraitsUi_PowersPageHasOneRowPerPowerAndItsButtonsWriteThroughPowerSettings()
        {
            UiRoot ui = UiRoot.Create(null);
            try
            {
                PowersPanel page = ui.Powers;
                Assert.IsNotNull(page);
                // Every power is listed, but the round time: it is in the Options panel. The country size row no longer
                // exists (2026-12-04, docs/COUNTRY_SIZE.md).
                var listed = new System.Collections.Generic.List<PowerDef>();
                foreach (PowerDef def in PowerSettings.All) if (PowerSettings.OnPage(def)) listed.Add(def);
                Assert.AreEqual(PowerSettings.All.Count - 1, listed.Count);
                Assert.IsFalse(PowerSettings.OnPage(PowerSettings.Get(PowerIds.RoundDuration)));
                Assert.IsNull(PowerSettings.Find("CountryScale"), "the country size row was removed");
                Assert.AreEqual(1, PowerSettings.InGroup(PowerGroup.Round).Count, "the round group holds only the round time");
                Assert.AreEqual(listed.Count, page.Rows.Count, "every power of the page is listed");
                for (int i = 0; i < page.Rows.Count; i++) Assert.AreSame(listed[i], page.Rows[i].Def);
                Assert.IsNotNull(page.Scroll);
                Assert.IsTrue(page.Scroll.vertical);
                Assert.IsFalse(page.Scroll.horizontal);

                // The preset buttons set the expected state and the matching one is highlighted.
                foreach (PowerPreset p in PowerSettings.Presets)
                {
                    page.PresetButton(p.Id).onClick.Invoke();
                    Assert.AreEqual(p.Id, PowerSettings.MatchingPreset(), p.Id);
                    foreach (string id in p.On) Assert.IsTrue(PowerSettings.IsOn(id), p.Id + " switches " + id + " on");
                    page.Relabel();   // SaveData.Changed only marks the screens for a relabel (UiRoot.LateUpdate); do it by hand
                    Assert.AreEqual(p.Id, page.HighlightedPreset, p.Id + " highlighted");
                }
                PowerSettings.SetOn(PowerIds.Lasso, true);
                page.Relabel();
                Assert.IsNull(page.HighlightedPreset, "a tweak that matches no preset highlights none");

                // Reset.
                page.ResetButton.onClick.Invoke();
                Assert.IsTrue(PowerSettings.IsOn(PowerIds.Lasso), "every power is on by default");
                Assert.IsTrue(PowerSettings.IsOn(PowerIds.BorderRide));
                page.Relabel();
                Assert.IsNull(page.HighlightedPreset, "the all-on defaults match no preset");
                Assert.IsTrue(SkillProgress.TreeOn, "rule v2.1: the reset turns the skill tree back on");
                SkillProgress.TreeOn = false;   // the rows below are locked while the tree overrides them
                page.Relabel();

                // A switch and a stepper of a biome power.
                PowerRowView inertia = page.Rows[IndexOf(page, PowerIds.Inertia)];
                Assert.IsNotNull(inertia.Switch);
                Assert.AreEqual(1, inertia.StepperCount);
                Assert.IsTrue(PowerSettings.IsOn(PowerIds.Inertia), "on by default");
                inertia.Switch.Rect.GetComponent<Button>().onClick.Invoke();
                Assert.IsFalse(PowerSettings.IsOn(PowerIds.Inertia));
                page.Relabel();
                Assert.AreEqual(PowerRowView.DimmedAlpha, inertia.ValuesAlpha, 1e-6f, "off: values dimmed but present");
                inertia.Switch.Rect.GetComponent<Button>().onClick.Invoke();
                Assert.IsTrue(PowerSettings.IsOn(PowerIds.Inertia));
                page.Relabel();
                Assert.AreEqual(1f, inertia.ValuesAlpha, 1e-6f, "on: values fully visible");
                PowerValue turn = PowerSettings.Get(PowerIds.Inertia).Value(PowerIds.TurnRateDeg);
                double before = PowerSettings.GetValue(PowerIds.Inertia, PowerIds.TurnRateDeg);
                inertia.StepButton(0, true).onClick.Invoke();
                Assert.AreEqual(System.Math.Min(turn.Max, before + turn.Step), PowerSettings.GetValue(PowerIds.Inertia, PowerIds.TurnRateDeg), 1e-6);
                page.Relabel();
                Assert.AreEqual(PowerSettings.FormatValue(turn, PowerSettings.GetValue(PowerIds.Inertia, PowerIds.TurnRateDeg)), inertia.NumberText(0));

                // A choice row (severed domain) uses its segments.
                PowerRowView severed = page.Rows[IndexOf(page, PowerIds.SeveredDomain)];
                Assert.IsNotNull(severed.Segments);
                Assert.IsNull(severed.Switch, "a choice has no switch");
                PowerSettings.SetChoice(PowerIds.SeveredDomain, 2);
                page.Relabel();
                Assert.AreEqual(2, severed.Segments.Selected);


                // Spark speed and bot difficulty have a value and no switch (no Auto mode).
                PowerRowView spark = page.Rows[IndexOf(page, PowerIds.SparkSpeed)];
                Assert.IsNull(spark.Switch);
                Assert.AreEqual(1, spark.StepperCount);
                PowerRowView bots = page.Rows[IndexOf(page, PowerIds.BotDifficulty)];
                Assert.IsNull(bots.Switch, "no Auto mode: the difficulty is always a value");
                Assert.AreEqual(1, bots.StepperCount);
                Assert.IsTrue(bots.ValuesInteractable);
                Assert.AreEqual(20.0, PowerSettings.GetValue(PowerIds.BotDifficulty, PowerIds.Percent), 1e-9);
            }
            finally
            {
                Object.DestroyImmediate(ui.gameObject);
            }
        }

        private static int IndexOf(PowersPanel page, string powerId)
        {
            for (int i = 0; i < page.Rows.Count; i++)
            {
                if (page.Rows[i].Def.Id == powerId) return i;
            }
            Assert.Fail("no row for " + powerId);
            return -1;
        }
        // ------------------------------------------------------------------------------------------------------------
        // HUD and results.

        [Test]
        public void TraitsUi_KillRewardsMergeIntoTheKillToastAndFeedTheTally()
        {
            UiRoot ui = UiRoot.Create(null);
            GameSession s = GameSession.CreateRound(12345UL, false);
            try
            {
                Hud hud = ui.Hud;
                hud.Bind(s);
                int h = s.HumanIndex;
                Assert.AreEqual(0, h);
                int victim = 2;
                string name = Strings.PlayerName(victim, h);
                hud.OnSimEvent(s, new SimEvent { Type = SimEventType.Eliminated, Player = victim, Other = h, Cause = EliminationCause.Spark, Time = 10.0 }, false);
                Assert.AreEqual(Strings.Format("toast.spark_kill", name), hud.CurrentToast);
                hud.OnSimEvent(s, new SimEvent { Type = SimEventType.DomainInherited, Player = h, Other = victim, Time = 10.0, Cells = new[] { 1, 2, 3 } }, false);
                Assert.AreEqual(Strings.Format("toast.inherit", name), hud.CurrentToast, "the domain reward replaces the kill toast");
                Assert.IsNull(hud.CurrentToastSub);
                hud.OnSimEvent(s, new SimEvent { Type = SimEventType.SpeedBoosted, Player = h, Other = victim, Time = 10.0, Value = 1.1 }, false);
                hud.OnSimEvent(s, new SimEvent { Type = SimEventType.ShieldStarted, Player = h, Other = victim, Time = 10.0, Value = 13.0 }, false);
                string speed = Strings.Format("toast.speed", TraitText.Percent(0.1, Strings.Language));
                string shield = Strings.Format("toast.shield", TraitText.Seconds(3.0, Strings.Language));
                Assert.AreEqual(speed + " · " + shield, hud.CurrentToastSub, "speed and shield join the second line");
                Assert.AreEqual(0, hud.QueuedToasts, "one kill, one pill");

                RewardTally t = hud.Rewards;
                Assert.AreEqual(1, t.Inherited);
                Assert.AreEqual(3, t.InheritedCells);
                Assert.AreEqual(1.1, t.SpeedMultiplier, 1e-9);
                Assert.AreEqual(1, t.Shields);

                // A shield that puts out the human's spark: the next chased return is not "saved by a hair".
                hud.OnSimEvent(s, new SimEvent { Type = SimEventType.ShieldStarted, Player = h, Other = 3, Time = 20.0, Value = 23.0, Chased = true }, false);
                hud.OnSimEvent(s, new SimEvent { Type = SimEventType.Return, Player = h, Time = 21.0, Chased = true, Margin = 0.0, Cells = new int[0] }, false);
                Assert.IsTrue(t.LastChasedReturnQuenched);
                Assert.AreEqual(2, t.Shields);

                // Rewards of bots are not the human's.
                hud.OnSimEvent(s, new SimEvent { Type = SimEventType.SpeedBoosted, Player = 1, Other = 3, Time = 30.0, Value = 1.3 }, false);
                Assert.AreEqual(1.1, t.SpeedMultiplier, 1e-9);

                hud.Bind(s);
                Assert.IsFalse(hud.Rewards.Any, "a new session starts from zero");
            }
            finally
            {
                s.Close();
                Object.DestroyImmediate(ui.gameObject);
            }
        }

        [Test]
        public void TraitsUi_ResultsStatsLineGainsTheRewardsOnlyWhenEarned()
        {
            var o = new HumanOutcome { Captures = 7, CutsMade = 2, Kills = 1, PocketsMade = 1, SurvivedSeconds = 72.4 };
            const string basic = "7 captures · 2 coupes · 1 élimination · 1 poche · 1:12";
            Assert.AreEqual(basic, ResultsScreen.StatsLine(o, null, Fr), "15.5 unchanged");
            Assert.AreEqual(basic, ResultsScreen.StatsLine(o, new RewardTally(), Fr), "no reward, no change");
            var t = new RewardTally { Inherited = 1, SpeedMultiplier = 1.2, Shields = 2 };
            Assert.AreEqual(basic + "\n1 terrain pris · vitesse +20 % · 2 boucliers", ResultsScreen.StatsLine(o, t, Fr), "rewards on their own line");
            Assert.AreEqual("1 land taken · speed +20% · 2 shields", t.StatsItems(En));
        }

        [Test]
        public void TraitsUi_RewardChipsShowTheSpeedLevelAndTheShieldTime()
        {
            var go = new GameObject("ChipsCanvas", typeof(RectTransform));
            try
            {
                go.AddComponent<Canvas>();
                var chips = new RewardChips((RectTransform)go.transform, new Vector2(170f, -213f));
                Color human = Palette.ColorOf(0);
                Assert.IsFalse(chips.SpeedVisible);
                Assert.IsFalse(chips.ShieldVisible);
                for (int k = 0; k < 20; k++) chips.Tick(1f / 60f, 1.2, 0.1, 0.3, 2.1, 3.0, human);
                Assert.IsTrue(chips.SpeedVisible);
                Assert.IsTrue(chips.ShieldVisible);
                Assert.AreEqual(2, chips.PipsLit);
                Assert.AreEqual(3, chips.PipsDrawn, "one pip per level up to the cap");
                Assert.AreEqual(Strings.Format("hud.speed", TraitText.Percent(0.2, Strings.Language)), chips.SpeedText);
                Assert.AreEqual(0.7f, chips.ShieldFill, 1e-4f);
                Assert.AreEqual(Strings.Format("hud.seconds", Strings.Decimal(2.1, 1)), chips.ShieldText);
                for (int k = 0; k < 20; k++) chips.Tick(1f / 60f, 1.0, 0.1, 0.3, 0.0, 3.0, human);
                Assert.IsFalse(chips.SpeedVisible, "no bonus: hidden");
                Assert.IsFalse(chips.ShieldVisible, "no shield: hidden");
                // Raycasts: none of the chips' graphics blocks steering.
                foreach (Graphic g in go.GetComponentsInChildren<Graphic>(true)) Assert.IsFalse(g.raycastTarget, g.name);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void TraitsUi_TallToastWithARewardLineStillAvoidsTheBoard()
        {
            foreach (float sw in new[] { 600f, 966f, 1080f, 1440f, 3413f })
            {
                Rect board = Hud.BoardRect(sw);
                for (float tw = 300f; tw <= 2400f; tw += 100f)
                {
                    Hud.ToastPlacement p = Hud.ToastLayout(sw, tw, true, float.NaN, float.NaN, Hud.ToastSubHeight);
                    Assert.IsFalse(p.Bounds.Overlaps(board), "safe " + sw + " toast " + tw);
                    float baseHeight = p.Wrap ? Hud.ToastWrapHeight : Hud.ToastHeight;
                    Assert.AreEqual(baseHeight + Hud.ToastSubHeight, p.Size.y, 1e-3f);
                    Hud.ToastPlacement q = Hud.ToastLayout(sw, tw, true, float.NaN, float.NaN);
                    Assert.AreEqual(baseHeight, q.Size.y, 1e-3f, "without a reward line: unchanged");
                }
            }
        }

    }
}
