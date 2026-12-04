// Rule v2.5 (docs/skills/SKILLS_CONTRACT.md section 9.4): the Bomb field bonus on the skills page (its row, its values),
// in the resolved powers and the config, in the texts of the skill tree and in GameSession.Describe.
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;

namespace PainterIO.Tests
{
    public class BombBonusRulesTests
    {
        // Rule v2.10: the bomb comes with the first node of the Bonus branch and has no spawn rate node of its own (the
        // rate is common to every bonus): its own nodes are the two radius upgrades.
        private static readonly string[] BombNodes = { "bomb-power" };   // rule v2.13: one evolving node (bomb-power-2 and -3 before)

        [Test]
        public void V25_BombRowIsAFieldBonusAfterTheShieldWithItsTwoValues()
        {
            PowerDef row = PowerSettings.Get(PowerIds.BombBonus);
            Assert.AreEqual("BombBonus", PowerIds.BombBonus);
            Assert.AreEqual(SkillIds.BombBonus, PowerIds.BombBonus, "the tree reuses the texts and the icon of the row");
            Assert.AreEqual(PowerGroup.FieldBonus, row.Group);
            Assert.AreEqual(PowerKind.SwitchWithValues, row.Kind);
            Assert.IsTrue(row.HasSwitch);
            Assert.IsTrue(row.DefaultOn, "on by default, like Boost and Shield");
            Assert.AreEqual(2, row.Values.Count);

            List<PowerDef> group = PowerSettings.InGroup(PowerGroup.FieldBonus);
            int shield = group.IndexOf(PowerSettings.Get(PowerIds.ShieldBonus));
            Assert.GreaterOrEqual(shield, 0);
            Assert.AreEqual(shield + 1, group.IndexOf(row), "the Bomb row follows the Shield row");

            PowerValue interval = row.Value(PowerIds.SpawnInterval);
            PowerValue boostInterval = PowerSettings.Get(PowerIds.BoostBonus).Value(PowerIds.SpawnInterval);
            Assert.IsNotNull(interval);
            Assert.AreEqual(boostInterval.Min, interval.Min, 1e-12);
            Assert.AreEqual(boostInterval.Max, interval.Max, 1e-12);
            Assert.AreEqual(boostInterval.Step, interval.Step, 1e-12);
            Assert.AreEqual(TraitDefaults.BonusSpawnInterval, interval.Default, 1e-12);
            Assert.AreEqual(PowerUnit.Seconds, interval.Unit);

            PowerValue radius = row.Value(PowerIds.Radius);
            Assert.IsNotNull(radius);
            Assert.AreEqual(2.0, radius.Min, 1e-12);
            Assert.AreEqual(8.0, radius.Max, 1e-12);
            Assert.AreEqual(0.5, radius.Step, 1e-12);
            Assert.AreEqual(TraitDefaults.BombRadius, radius.Default, 1e-12);
            Assert.AreEqual(PowerUnit.Distance, radius.Unit);

            Assert.IsTrue(PowerSettings.OverriddenByTree(row), "the tree overrides the row like its group");
            Assert.IsTrue(TraitIcons.PowerHasOwnShape(PowerIds.BombBonus), "the row has its own drawn icon");
            Assert.AreEqual("bomb", SkillTreeArt.IconFile(SkillIds.BombBonus));

            foreach (int lang in new[] { Strings.French, Strings.English })
            {
                Assert.IsTrue(Strings.Has(row.NameKey, lang), "name, language " + lang);
                Assert.IsTrue(Strings.Has(row.DescKey, lang), "desc, language " + lang);
                foreach (PowerValue v in row.Values) Assert.IsTrue(Strings.Has(v.LabelKey, lang), v.Id + " label, language " + lang);
                foreach (string key in new[] { "toast.bomb_kill", "results.bomb", "results.bomb_unknown" })
                    Assert.IsTrue(Strings.Has(key, lang), key + ", language " + lang);
            }
            Assert.AreEqual("Bonus bombe", Strings.Get(row.NameKey, Strings.French));
            Assert.AreEqual("Bonus bouclier", Strings.Get(PowerSettings.Get(PowerIds.ShieldBonus).NameKey, Strings.French));
            Assert.AreEqual("Bonus de vitesse", Strings.Get(PowerSettings.Get(PowerIds.BoostBonus).NameKey, Strings.French));
            Assert.AreEqual("Bomb bonus", Strings.Get(row.NameKey, Strings.English));
        }

        [Test]
        public void V25_TreeOffResolveCarriesTheBombIntoTheConfig()
        {
            bool memoryOnly = SaveData.MemoryOnly;
            SaveData.MemoryOnly = true;
            bool treeOn = SkillProgress.TreeOn;
            bool on = PowerSettings.IsOn(PowerIds.BombBonus);
            double interval = PowerSettings.GetValue(PowerIds.BombBonus, PowerIds.SpawnInterval);
            double radius = PowerSettings.GetValue(PowerIds.BombBonus, PowerIds.Radius);
            try
            {
                SkillProgress.TreeOn = false;
                PowerSettings.SetOn(PowerIds.BombBonus, true);
                PowerSettings.SetValue(PowerIds.BombBonus, PowerIds.SpawnInterval, 25.0);
                PowerSettings.SetValue(PowerIds.BombBonus, PowerIds.Radius, 5.5);

                ResolvedPowers page = PowerSettings.Resolve(false);
                Assert.IsFalse(page.TreeMode);
                Assert.IsTrue(page.Bomb.Enabled);
                Assert.AreEqual(25.0, page.Bomb.SpawnInterval, 1e-9);
                Assert.AreEqual(5.5, page.BombRadius, 1e-9);
                StringAssert.Contains(" bomb(", page.Key);

                var config = new SimConfig();
                page.ApplyTo(config);
                Assert.IsTrue(config.BombBonus.Enabled);
                Assert.AreEqual(25.0, config.BombBonus.SpawnInterval, 1e-9);
                Assert.AreEqual(5.5, config.BombRadius, 1e-9);
                Assert.IsTrue(page.Matches(config));
                config.BombRadius = 4.0;
                Assert.IsFalse(page.Matches(config), "another radius is another round");

                PowerSettings.SetOn(PowerIds.BombBonus, false);
                ResolvedPowers off = PowerSettings.Resolve(false);
                Assert.IsFalse(off.Bomb.Enabled);
                Assert.IsFalse(off.Key.Contains(" bomb("));
                var offConfig = new SimConfig { BombBonus = new BonusSpec(true, 20.0, 0.0) };
                off.ApplyTo(offConfig);
                Assert.IsFalse(offConfig.BombBonus.Enabled, "the switch off reaches the config");
            }
            finally
            {
                SkillProgress.TreeOn = treeOn;
                PowerSettings.SetOn(PowerIds.BombBonus, on);
                PowerSettings.SetValue(PowerIds.BombBonus, PowerIds.SpawnInterval, interval);
                PowerSettings.SetValue(PowerIds.BombBonus, PowerIds.Radius, radius);
                SaveData.MemoryOnly = memoryOnly;
            }
        }

        [Test]
        public void V25_TreeOnResolveSwitchesTheConfigBombOff()
        {
            bool memoryOnly = SaveData.MemoryOnly;
            SaveData.MemoryOnly = true;
            bool treeOn = SkillProgress.TreeOn;
            bool on = PowerSettings.IsOn(PowerIds.BombBonus);
            try
            {
                SkillProgress.TreeOn = true;
                PowerSettings.SetOn(PowerIds.BombBonus, true);
                ResolvedPowers tree = PowerSettings.Resolve(false);
                Assert.IsTrue(tree.TreeMode);
                Assert.IsFalse(tree.Bomb.Enabled, "each participant carries the human's bomb values instead");
                var config = new SimConfig { BombBonus = new BonusSpec(true, 20.0, 0.0) };
                tree.ApplyTo(config);
                Assert.IsFalse(config.BombBonus.Enabled);
            }
            finally
            {
                SkillProgress.TreeOn = treeOn;
                PowerSettings.SetOn(PowerIds.BombBonus, on);
                SaveData.MemoryOnly = memoryOnly;
            }
        }

        [Test]
        public void V25_EveryBombNodeHasRealTextsInBothLanguages()
        {
            int previous = Strings.Language;
            bool memoryOnly = SaveData.MemoryOnly;
            SaveData.MemoryOnly = true;
            try
            {
                var lines = new List<KeyValuePair<string, string>>();
                foreach (int lang in new[] { Strings.French, Strings.English })
                {
                    Strings.Language = lang;
                    foreach (string id in BombNodes)
                    {
                        SkillNode node = SkillTree.Find(id);
                        Assert.IsNotNull(node, id);
                        Assert.AreEqual(SkillIds.BombBonus, node.Skill, id);
                        Assert.IsTrue(SkillTreeFormat.HasText("power." + node.Skill + ".name"), id + " name, language " + lang);
                        Assert.IsTrue(SkillTreeFormat.HasText("power." + node.Skill + ".desc"), id + " desc, language " + lang);
                        string name = SkillTreeFormat.SkillName(node.Skill);
                        Assert.AreEqual(Strings.Get("power.BombBonus.name", lang), name, id);
                        Assert.IsFalse(string.IsNullOrWhiteSpace(SkillTreeFormat.SkillDescription(node.Skill)), id + " description");

                        SkillTreeFormat.EffectLines(node, 1, lines);
                        Assert.AreEqual(node.Laws.Count, lines.Count, id);
                        for (int e = 0; e < node.Laws.Count; e++)
                        {
                            Assert.IsTrue(Strings.Has("skilltree.param." + node.Laws[e].Param, lang), id + " " + node.Laws[e].Param + " label");
                            Assert.IsFalse(string.IsNullOrWhiteSpace(lines[e].Key), id + " label text");
                            Assert.IsFalse(lines[e].Key.StartsWith("skilltree."), id + " label is a raw key");
                            Assert.IsFalse(string.IsNullOrWhiteSpace(lines[e].Value), id + " value text");
                            Assert.IsFalse(lines[e].Value.Contains("skilltree.") || lines[e].Value.Contains("power."), id + " value is a raw key");
                        }
                    }

                    bool fr = lang == Strings.French;
                    SkillTreeFormat.EffectLines(SkillTree.Find("bomb-power"), 1, lines);
                    Assert.AreEqual(1, lines.Count);
                    Assert.AreEqual(fr ? "Rayon de l’explosion" : "Blast radius", lines[0].Key);
                    Assert.AreEqual(fr ? "4,5 u" : "4.5 u", lines[0].Value);
                    SkillTreeFormat.EffectLines(SkillTree.Find("bomb-power"), 2, lines);
                    Assert.AreEqual("6 u", lines[0].Value, "rule v2.13: level 2 of the bomb radius");
                    // Rule v2.10: level 1 of the Bonus node gives the three bonuses and their common rate (rule v2.13: the
                    // rate is its first law, then the speed bonus, the shield bonus and the bomb radius).
                    SkillTreeFormat.EffectLines(SkillTree.Find("bonus"), 1, lines);
                    Assert.AreEqual(4, lines.Count);
                    Assert.AreEqual(fr ? "Chaque bonus apparaît" : "Each bonus appears", lines[0].Key);
                    Assert.AreEqual(fr ? "toutes les 30 s" : "every 30 s", lines[0].Value);
                    Assert.AreEqual(fr ? "Rayon de l’explosion" : "Blast radius", lines[3].Key);
                    Assert.AreEqual("3 u", lines[3].Value);
                    SkillTreeFormat.EffectLines(SkillTree.Find("bonus"), 2, lines);
                    Assert.AreEqual(fr ? "toutes les 20 s" : "every 20 s", lines[0].Value, "level 2: the old bonus-rate-2");

                    string help = PowerHelpContent.Description(PowerIds.BombBonus);
                    Assert.IsFalse(string.IsNullOrWhiteSpace(help));
                    Assert.AreNotEqual(fr ? "Description indisponible." : "Description unavailable.", help);
                }
            }
            finally
            {
                Strings.Language = previous;
                SaveData.MemoryOnly = memoryOnly;
            }
        }

        [Test]
        public void V25_TheBombNodesResolveAndDescribeNamesThem()
        {
            PlayerSkills skills = SkillTree.Resolve(new Dictionary<string, int> { { "bomb-power", 2 }, { "bonus", 2 } });
            Assert.IsTrue(skills.HasBomb);
            Assert.AreEqual(6.0, skills.BombRadius, 1e-12);
            Assert.AreEqual(20.0, skills.BombSpawnInterval, 1e-12);
            StringAssert.Contains("bomb=6/20", GameSession.Describe(skills));

            PlayerSkills first = SkillTree.Resolve(new Dictionary<string, int> { { "bonus", 1 } });
            StringAssert.Contains("bomb=3/30", GameSession.Describe(first));
            Assert.IsFalse(GameSession.Describe(PlayerSkills.None).Contains("bomb"));
        }
    }
}
