// Owned by traits-infra (wave D-2), reworked for rule v2.0 (contract 35: the biome holds no power, PowerSettings does).
// EditMode checks of:
// - BiomeTraitTable's default lines (kept for "-traits default") equal the keys the Core tests reason on
//   (TraitTestKit.LiquidV11Key / FireV11Key / ElectricV11Key), so the two copies cannot drift;
// - the scripted resolution (classic unless flags) of the probe and DevShot, the command-line flags and their composition;
// - GameSession.CreateRound / CreateAttract carry the saved powers whatever the biome, RefreshAttractTraits restarts the attract
//   match only when its powers change; the demo stays classic by default (hash 246577239DE179C4) and runs traited with
//   -traits default (deterministic, EvaluateTraited);
// - Sfx: the Grow clip and the kill reward cues play for the live human only, Grow at -18 dB and rate limited.
// No test writes PlayerPrefs (SaveData.MemoryOnly) and every LaunchArgs.Reload is undone.
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PainterIO.Tests
{
    public class WaveD_TraitsInfraTests
    {
        private const ulong ClassicDemoHash = 0x246577239DE179C4UL;
        /// <summary>The three biomes whose table line holds powers (the traited demo runs differ per biome).</summary>
        private static readonly BiomeId[] Biomes = { BiomeId.Liquid, BiomeId.Fire, BiomeId.Electric };

        /// <summary>Every biome (Air and Virus, docs/NEW_BIOMES_AIR_VIRUS.md, came after rule v2.0: empty table lines).</summary>
        private static readonly BiomeId[] AllBiomes = { BiomeId.Liquid, BiomeId.Fire, BiomeId.Electric, BiomeId.Air, BiomeId.Virus };

        [SetUp]
        public void SetUp()
        {
            SaveData.MemoryOnly = true;
            PowerSettings.ResetToDefaults();
            SkillProgress.TreeOn = false;   // rule v2.1: these tests exercise the page's own switches (the skill tree overrides them)
            PowerSettings.ApplyPreset("Classic");   // the defaults switch every power on: these tests start from the classic set
            SaveData.Biome = (int)BiomeId.Liquid;
            LaunchArgs.Reload(new[] { "PainterIO.exe" });
        }

        [TearDown]
        public void TearDown()
        {
            LaunchArgs.Reload();
            SaveData.MemoryOnly = false;
        }

        // ------------------------------------------------------------------------------------------------------------
        // The table.

        [Test]
        public void WaveD_DefaultLinesEqualTheCoreTestKeys()
        {
            Assert.AreEqual(TraitTestKit.LiquidV11Key, BiomeTraitTable.DefaultKey(BiomeId.Liquid));
            Assert.AreEqual(TraitTestKit.FireV11Key, BiomeTraitTable.DefaultKey(BiomeId.Fire));
            Assert.AreEqual(TraitTestKit.ElectricV11Key, BiomeTraitTable.DefaultKey(BiomeId.Electric));
            Assert.AreEqual(TraitTestKit.LiquidV11, BiomeTraitTable.Defaults(BiomeId.Liquid));
            Assert.AreEqual(TraitTestKit.FireV11, BiomeTraitTable.Defaults(BiomeId.Fire));
            Assert.AreEqual(TraitTestKit.ElectricV11, BiomeTraitTable.Defaults(BiomeId.Electric));
            // Section 7: each kill reward belongs to exactly one biome.
            Assert.AreEqual(1 << (int)BiomeId.Fire, BiomeTraitTable.DefaultMask(TraitId.KillInheritance));
            Assert.AreEqual(1 << (int)BiomeId.Electric, BiomeTraitTable.DefaultMask(TraitId.KillSpeedBoost));
            Assert.AreEqual(1 << (int)BiomeId.Liquid, BiomeTraitTable.DefaultMask(TraitId.KillShield));
            Assert.AreEqual((1 << (int)BiomeId.Fire) | (1 << (int)BiomeId.Electric), BiomeTraitTable.DefaultMask(TraitId.SparkSpeed));
            foreach (TraitId id in TraitDefaults.All)
            {
                Assert.AreNotEqual(0, BiomeTraitTable.DefaultMask(id), id + " belongs to at least one biome");
                // Five biomes: the Air and Virus lines are empty, so bits 3 and 4 are never set.
                Assert.AreEqual(0, BiomeTraitTable.DefaultMask(id) & ((1 << (int)BiomeId.Air) | (1 << (int)BiomeId.Virus)), id + ": no Air or Virus bit");
                Assert.IsFalse(BiomeTraitTable.IsDefault(id, BiomeId.Air), id + " is not on the Air line");
                Assert.IsFalse(BiomeTraitTable.IsDefault(id, BiomeId.Virus), id + " is not on the Virus line");
            }
        }

        [Test]
        public void Biomes5_AirAndVirusLinesAreEmpty_AndTheirLettersAreAAndV()
        {
            foreach (BiomeId b in new[] { BiomeId.Air, BiomeId.Virus })
            {
                Assert.IsTrue(BiomeTraitTable.Defaults(b).IsClassic, b + ": the biome holds no power");
                Assert.AreEqual(0, BiomeTraitTable.Defaults(b).Specs.Count, b + ": an empty line");
                Assert.AreEqual("", BiomeTraitTable.DefaultKey(b), b + ": empty key");
                Assert.IsTrue(BiomeTraitTable.FromMatrix(b, "").IsClassic, b + " under the table");
            }
            Assert.AreEqual('L', BiomeTraitTable.LetterOf(BiomeId.Liquid));
            Assert.AreEqual('F', BiomeTraitTable.LetterOf(BiomeId.Fire));
            Assert.AreEqual('E', BiomeTraitTable.LetterOf(BiomeId.Electric));
            Assert.AreEqual('A', BiomeTraitTable.LetterOf(BiomeId.Air));
            Assert.AreEqual('V', BiomeTraitTable.LetterOf(BiomeId.Virus));
            // The three old lines are unchanged (the keys the Core tests reason on).
            Assert.AreEqual(TraitTestKit.LiquidV11Key, BiomeTraitTable.DefaultKey(BiomeId.Liquid));
            Assert.AreEqual(TraitTestKit.FireV11Key, BiomeTraitTable.DefaultKey(BiomeId.Fire));
            Assert.AreEqual(TraitTestKit.ElectricV11Key, BiomeTraitTable.DefaultKey(BiomeId.Electric));
        }

        [Test]
        public void Biomes5_AnOldThreeLetterMatrixTextParsesUnchanged()
        {
            // A matrix text saved before Air and Virus (letters L, F, E only) keeps its masks and its canonical form.
            const string old = "SparkSpeed=LFE;KillShield=-";
            Assert.AreEqual(old, BiomeTraitTable.CanonicalMatrix(old), "an old canonical text stays canonical");
            Dictionary<TraitId, int> masks = BiomeTraitTable.ParseMatrix(old);
            Assert.AreEqual(2, masks.Count);
            Assert.AreEqual(0b00111, masks[TraitId.SparkSpeed], "L, F and E; Air and Virus unticked");
            Assert.AreEqual(0, masks[TraitId.KillShield]);
            Assert.AreEqual("", BiomeTraitTable.CanonicalMatrix(""), "the table");
            Assert.AreEqual("", BiomeTraitTable.CanonicalMatrix("SparkSpeed=FE"), "a row equal to the table is dropped");
            Assert.AreEqual("", BiomeTraitTable.CanonicalMatrix("KillShield=L"));
            // Under the old text the old biomes get what they always got, the new ones get only what is ticked for them.
            Assert.IsTrue(BiomeTraitTable.FromMatrix(BiomeId.Liquid, old).Has(TraitId.SparkSpeed));
            Assert.IsFalse(BiomeTraitTable.FromMatrix(BiomeId.Liquid, old).Has(TraitId.KillShield));
            Assert.IsTrue(BiomeTraitTable.FromMatrix(BiomeId.Air, old).IsClassic, "nothing ticked for Air");
            Assert.IsTrue(BiomeTraitTable.FromMatrix(BiomeId.Virus, old).IsClassic, "nothing ticked for Virus");

            // New texts can tick the new biomes (letters A and V, any case, canonical order L F E A V).
            Assert.AreEqual("KillShield=LAV", BiomeTraitTable.CanonicalMatrix("KillShield=lav"));
            Assert.AreEqual("KillShield=LAV", BiomeTraitTable.CanonicalMatrix("KillShield=VAL"));
            Assert.AreEqual((1 << (int)BiomeId.Air) | (1 << (int)BiomeId.Virus), BiomeTraitTable.ParseMatrix("Inertia=AV")[TraitId.Inertia]);
            Assert.IsTrue(BiomeTraitTable.FromMatrix(BiomeId.Air, "KillShield=LAV").Has(TraitId.KillShield));
            Assert.IsTrue(BiomeTraitTable.FromMatrix(BiomeId.Virus, "KillShield=LAV").Has(TraitId.KillShield));
            Assert.IsFalse(BiomeTraitTable.FromMatrix(BiomeId.Fire, "KillShield=LAV").Has(TraitId.KillShield));
        }

        [Test]
        public void WaveD_ScriptedSessionsAreClassicUnlessTheCommandLineSaysOtherwise()
        {
            PowerSettings.SetOn(PowerIds.Propagation, true);
            foreach (BiomeId b in AllBiomes) Assert.IsTrue(BiomeTraitTable.ResolveScripted(b).IsClassic, b + ": never the saved powers");
            LaunchArgs.Reload(new[] { "PainterIO.exe", "-traits", "default", "-trait", "KillInheritance=0" });
            Assert.AreEqual("SparkSpeed(2.1,0);Propagation(4,1);ScorchedEarth(15,0)", BiomeTraitTable.ResolveScripted(BiomeId.Fire).ToKey());
            Assert.IsTrue(BiomeTraitTable.ResolveScripted(BiomeId.Air).IsClassic, "-traits default on Air: its empty line");
            Assert.IsTrue(BiomeTraitTable.ResolveScripted(BiomeId.Virus).IsClassic, "-traits default on Virus: its empty line");
            LaunchArgs.Reload(new[] { "PainterIO.exe", "-trait", "ArcReach=1" });
            Assert.AreEqual("ArcReach(1.4,0)", BiomeTraitTable.ResolveScripted(BiomeId.Liquid).ToKey(), "-trait on top of classic");
        }

        [Test]
        public void WaveD_LaunchArgsParseTheTraitFlags()
        {
            LaunchArgs.Reload(new[] { "PainterIO.exe", "-CLASSIC", "-traits", "SparkSpeed(1.5);Conduction", "-trait", "killshield=off",
                                      "-trait", "7=1", "-trait", "Nope=1", "-trait", "Inertia=maybe" });
            Assert.IsTrue(LaunchArgs.Classic);
            Assert.AreEqual("SparkSpeed(1.5);Conduction", LaunchArgs.TraitsKey);
            Assert.AreEqual(2, LaunchArgs.TraitToggles.Count);
            Assert.AreEqual(TraitId.KillShield, LaunchArgs.TraitToggles[0].Key);
            Assert.IsFalse(LaunchArgs.TraitToggles[0].Value);
            Assert.AreEqual(TraitId.ArcReach, LaunchArgs.TraitToggles[1].Key);
            Assert.IsTrue(LaunchArgs.TraitToggles[1].Value);
            StringAssert.Contains("Nope=1", LaunchArgs.TraitArgsError, "the first bad -trait is reported");
            Assert.IsTrue(LaunchArgs.HasTraitArgs);
            Assert.IsTrue(LaunchArgs.HasTuningOverride, "an explicit trait set is a tuning override (stats not saved)");

            LaunchArgs.Reload(new[] { "PainterIO.exe", "-traits", "Bogus(1)" });
            Assert.IsNull(LaunchArgs.TraitsKey);
            StringAssert.Contains("Bogus", LaunchArgs.TraitArgsError);
            LaunchArgs.Reload(new[] { "PainterIO.exe", "-classic" });
            Assert.IsFalse(LaunchArgs.HasTuningOverride, "-classic is a normal option");
            LaunchArgs.Reload(new[] { "PainterIO.exe", "-traits", "default" });
            Assert.IsFalse(LaunchArgs.HasTuningOverride, "-traits default is the biome's own rules");
            LaunchArgs.Reload(new[] { "PainterIO.exe" });
            Assert.IsFalse(LaunchArgs.HasTraitArgs);
            Assert.IsNull(LaunchArgs.TraitArgsError);
        }

        [Test]
        public void WaveD_ComposeAppliesTheOverridesInOrder()
        {
            RuleTraits fire = BiomeTraitTable.Defaults(BiomeId.Fire);
            Assert.AreSame(RuleTraits.Classic, BiomeTraitTable.Compose(fire, BiomeId.Fire, true, "default", null));
            Assert.AreEqual(fire, BiomeTraitTable.Compose(fire, BiomeId.Fire, false, "not a key (", null), "a bad key keeps the set");
            var toggles = new List<KeyValuePair<TraitId, bool>>
            {
                new KeyValuePair<TraitId, bool>(TraitId.KillInheritance, false),
                new KeyValuePair<TraitId, bool>(TraitId.KillShield, true),
                new KeyValuePair<TraitId, bool>(TraitId.SparkSpeed, true),
            };
            RuleTraits r = BiomeTraitTable.Compose(fire, BiomeId.Fire, false, null, toggles);
            Assert.AreEqual("SparkSpeed(2.1,0);Propagation(4,1);ScorchedEarth(15,0);KillShield(3,0)", r.ToKey(), "an enabled trait keeps its parameters");
        }

        // ------------------------------------------------------------------------------------------------------------
        // Sessions.

        [Test]
        public void WaveD_RoundsAndTheAttractCarryTheSavedPowersWhateverTheBiome()
        {
            PowerSettings.SetOn(PowerIds.Inertia, true);
            PowerSettings.SetOn(PowerIds.ArcReach, true);
            foreach (BiomeId b in AllBiomes)
            {
                SaveData.Biome = (int)b;
                GameSession round = GameSession.CreateRound(7UL, false);
                GameSession attract = GameSession.CreateAttract(7UL);
                try
                {
                    Assert.IsTrue(round.Traits.Has(TraitId.Inertia) && round.Traits.Has(TraitId.ArcReach), b + " round");
                    Assert.IsTrue(attract.Traits.Has(TraitId.Inertia) && attract.Traits.Has(TraitId.ArcReach), b + " attract");
                    Assert.IsFalse(round.Traits.Has(TraitId.Propagation), b + ": only the powers that are on");
                }
                finally
                {
                    round.Close();
                    attract.Close();
                }
            }
            PowerSettings.ApplyPreset("Classic");
            GameSession classic = GameSession.CreateRound(7UL, false);
            Assert.IsTrue(classic.Traits.IsClassic, "no power on: classic rules");
            classic.Close();
        }

        [Test]
        public void WaveD_TheAttractRestartsOnlyWhenItsPowersChange()
        {
            GameSession attract = GameSession.CreateAttract(11UL);
            try
            {
                int restarts = 0;
                attract.Restarted += s => restarts++;
                Simulation first = attract.Sim;
                Assert.IsFalse(attract.RefreshAttractTraits(), "same powers: no restart");
                Assert.AreSame(first, attract.Sim);

                SaveData.Biome = (int)BiomeId.Electric;
                Assert.IsFalse(attract.RefreshAttractTraits(), "a biome pick is only a theme: no restart");

                PowerSettings.SetOn(PowerIds.Conduction, true);
                Assert.IsTrue(attract.RefreshAttractTraits());
                Assert.AreEqual(1, restarts);
                Assert.AreNotSame(first, attract.Sim);
                Assert.IsTrue(attract.Traits.Has(TraitId.Conduction));
                Assert.AreSame(attract.Sim, attract.Runner.Sim);

                PowerSettings.ApplyPreset("Classic");
                Assert.IsTrue(attract.RefreshAttractTraits());
                Assert.IsTrue(attract.Traits.IsClassic);
                Assert.IsFalse(attract.RefreshAttractTraits());
                Assert.AreEqual(2, restarts);

                GameSession round = GameSession.CreateRound(3UL, false);
                Assert.IsFalse(round.RefreshAttractTraits(), "real rounds keep their powers");
                round.Close();
            }
            finally
            {
                attract.Close();
            }
        }
        [Test]
        public void WaveD_TheDemoIsClassicByDefaultAndRunsTraitedWithTheFlags()
        {
            PowerSettings.SetOn(PowerIds.Propagation, true);
            GameSession demo = DemoScenario.CreateSession(out DemoScenario.Monitor monitor, BiomeId.Fire);
            Assert.IsTrue(demo.Traits.IsClassic, "the probe and DevShot run classic by default");
            Assert.AreEqual(ClassicDemoHash, RunToEnd(demo.Sim, monitor), "the classic probe hash");
            Assert.IsTrue(monitor.Evaluate(out List<string> failures), string.Join("; ", failures));
            demo.Close();

            LaunchArgs.Reload(new[] { "PainterIO.exe", "-traits", "default" });
            var hashes = new HashSet<ulong>();
            foreach (BiomeId b in Biomes)
            {
                ulong first = 0;
                for (int run = 0; run < 2; run++)
                {
                    GameSession s = DemoScenario.CreateSession(out DemoScenario.Monitor m, b);
                    var shots = new DemoScenario.TraitShots(s.Sim);
                    Assert.AreEqual(BiomeTraitTable.DefaultKey(b), s.Traits.ToKey());
                    ulong hash = RunToEnd(s.Sim, m);
                    Assert.IsTrue(m.EvaluateTraited(out List<string> traitedFailures), b + ": " + string.Join("; ", traitedFailures));
                    Assert.That(new List<string>(shots.Planned), Has.Member("reward"), b + ": the killer's reward is planned");
                    shots.Detach();
                    s.Close();
                    if (run == 0) first = hash;
                    else Assert.AreEqual(first, hash, b + " is deterministic");
                }
                Assert.AreNotEqual(ClassicDemoHash, first, b + ": the traits changed the round");
                hashes.Add(first);
            }
            Assert.AreEqual(3, hashes.Count, "one hash per biome");

            // Air and Virus hold no power: with -traits default their demo is the classic one, hash included.
            foreach (BiomeId b in new[] { BiomeId.Air, BiomeId.Virus })
            {
                GameSession s = DemoScenario.CreateSession(out DemoScenario.Monitor m, b);
                Assert.IsTrue(s.Traits.IsClassic, b + ": -traits default gives its empty line");
                Assert.AreEqual(ClassicDemoHash, RunToEnd(s.Sim, m), b + ": the classic probe hash");
                s.Close();
            }
        }

        [Test]
        public void WaveD_TraitShotsAreNeverPlannedInAClassicRound()
        {
            Simulation sim = DemoScenario.CreateSimulation(out DemoScenario.Monitor monitor);
            var shots = new DemoScenario.TraitShots(sim);
            RunToEnd(sim, monitor);
            Assert.AreEqual(0, shots.PendingCount);
            Assert.IsEmpty(new List<string>(shots.Planned));
        }

        // ------------------------------------------------------------------------------------------------------------
        // Sounds.

        [Test]
        public void WaveD_GrowAndKillRewardCuesPlayForTheLiveHumanOnly()
        {
            Sfx sfx = Sfx.Create(null);
            GameSession session = DemoScenario.CreateSession(out DemoScenario.Monitor _, null, RuleTraits.Classic);
            try
            {
                var cues = new List<SfxCue>();
                var pulses = new List<int>();
                sfx.CuePlayed += c => cues.Add(c);
                sfx.HapticPulsed += ms => pulses.Add(ms);
                sfx.Attach(session, GameState.Playing);

                sfx.HandleEventForTests(new SimEvent { Type = SimEventType.DomainGrew, Player = 1, Cells = new[] { 5 } });
                Assert.AreEqual(0, cues.Count, "a bot's growth is silent");
                sfx.HandleEventForTests(new SimEvent { Type = SimEventType.DomainGrew, Player = 0, Cells = new[] { 5, 6 } });
                Assert.AreEqual(1, cues.Count);
                Assert.AreEqual(SfxId.GrowCreep, cues[0].Id);
                Assert.AreEqual(Sfx.GrowGainDb, cues[0].GainDb);
                sfx.HandleEventForTests(new SimEvent { Type = SimEventType.DomainGrew, Player = 0, Cells = new[] { 7 } });
                Assert.AreEqual(1, cues.Count, "rate limited");
                for (int k = 0; k < 9; k++) sfx.Tick(0.25f);   // Tick clamps each step to 0.25 s: 2.25 s in all
                sfx.HandleEventForTests(new SimEvent { Type = SimEventType.DomainGrew, Player = 0, Cells = new[] { 8 } });
                Assert.AreEqual(1, cues.Count, "audio rework: still rate limited after 2.25 s (GrowRepeatSeconds is 5 s)");
                for (int k = 0; k < 12; k++) sfx.Tick(0.25f);  // 5.25 s in all
                sfx.HandleEventForTests(new SimEvent { Type = SimEventType.DomainGrew, Player = 0, Cells = new[] { 8 } });
                Assert.AreEqual(2, cues.Count, "again after the rate limit");

                cues.Clear();
                sfx.HandleEventForTests(new SimEvent { Type = SimEventType.DomainInherited, Player = 0, Other = 2, Cells = new[] { 9 } });
                sfx.HandleEventForTests(new SimEvent { Type = SimEventType.SpeedBoosted, Player = 0, Other = 2, Value = 1.2 });
                sfx.HandleEventForTests(new SimEvent { Type = SimEventType.ShieldStarted, Player = 0, Other = 2, Value = 9.0 });
                sfx.HandleEventForTests(new SimEvent { Type = SimEventType.ShieldEnded, Player = 0, Value = 9.0 });
                sfx.HandleEventForTests(new SimEvent { Type = SimEventType.DomainInherited, Player = 3, Other = 0, Cells = new[] { 9 } });
                sfx.HandleEventForTests(new SimEvent { Type = SimEventType.ShieldStarted, Player = 3, Other = 1, Value = 9.0 });
                Assert.AreEqual(4, cues.Count, "the human's four reward cues, none for a bot");
                Assert.AreEqual(SfxId.KillInherit, cues[0].Id);
                Assert.AreEqual(0f, cues[0].GainDb);
                Assert.AreEqual(SfxId.SpeedUp, cues[1].Id);
                Assert.AreEqual(1.1f, cues[1].Pitch, 1e-4f, "pitched up per speed level");
                Assert.AreEqual(SfxId.ShieldShimmer, cues[2].Id);
                Assert.AreEqual(SfxId.ShieldShimmer, cues[3].Id);
                Assert.AreEqual(Sfx.ShieldEndGainDb, cues[3].GainDb);
                Assert.AreEqual(Sfx.ShieldEndPitch, cues[3].Pitch, 1e-6f);
                CollectionAssert.AreEqual(new[] { Haptics.CaptureMs }, pulses, "the inherited domain pulses like a capture");
                foreach (SfxCue c in cues) Assert.AreEqual(0, c.Player);

                // In the menu (attract) nothing of this plays.
                cues.Clear();
                GameSession attract = GameSession.CreateAttract(5UL);
                sfx.Attach(attract, GameState.Menu);
                sfx.HandleEventForTests(new SimEvent { Type = SimEventType.ShieldStarted, Player = 0, Other = 1, Value = 9.0 });
                sfx.HandleEventForTests(new SimEvent { Type = SimEventType.DomainGrew, Player = 0, Cells = new[] { 5 } });
                Assert.AreEqual(0, cues.Count);
                attract.Close();
            }
            finally
            {
                session.Close();
                sfx.Teardown();
                Object.DestroyImmediate(sfx.gameObject);
            }
        }

        [Test]
        public void WaveD_EveryClipSetHasItsGrowClipAndTheWaveCHashesStay()
        {
            foreach (BiomeId b in AllBiomes)
            {
                ISfxClipSet set = Sfx.CreateClipSet(b);
                set.Build(SfxSynth.SampleRate);
                try
                {
                    Assert.IsNotNull(set.Grow, b + " Grow");
                    Assert.AreSame(set.Grow, Sfx.SlotClip(set, SfxId.GrowCreep));
                    Assert.That(set.Grow.length, Is.InRange(0.3f, 1.0f), b + " Grow length");
                    var split = (ISplitSfxClipSet)Sfx.CreateClipSet(b);
                    SfxClipSamples samples = split.Synthesize(SfxSynth.SampleRate);
                    Assert.IsNotNull(samples.Get(SfxSlot.Grow), b + " Grow samples");
                    Assert.IsNull(samples.ErrorOf(SfxSlot.Grow));
                    // Hash() covers the eight base slots only: a Grow change never moves the wave C hashes.
                    float[] keep = samples.Get(SfxSlot.Grow);
                    ulong before = samples.Hash();
                    samples.Set(SfxSlot.Grow, new float[] { 0f, 0.5f, 0f });
                    Assert.AreEqual(before, samples.Hash());
                    samples.Set(SfxSlot.Grow, keep);
                }
                finally
                {
                    foreach (AudioClip c in new[] { set.Exit, set.Return, set.Fill, set.Cut, set.TensionLoop, set.Caught, set.LoopLost, set.Ambient, set.Grow })
                    {
                        if (c != null) Object.DestroyImmediate(c);
                    }
                }
            }
            Assert.IsTrue(Sfx.IsBiomeSlot(SfxId.GrowCreep));
            foreach (SfxId id in new[] { SfxId.KillInherit, SfxId.SpeedUp, SfxId.ShieldShimmer }) Assert.IsFalse(Sfx.IsBiomeSlot(id), id + " is shared");
        }

        // ------------------------------------------------------------------------------------------------------------

        private static ulong RunToEnd(Simulation sim, DemoScenario.Monitor monitor)
        {
            ulong hash = 0;
            while (sim.Tick < DemoScenario.EndTick && !sim.Ended) sim.Step();
            if (sim.Tick == DemoScenario.EndTick) hash = sim.StateHash();
            monitor.Finish();
            return hash;
        }
    }
}
