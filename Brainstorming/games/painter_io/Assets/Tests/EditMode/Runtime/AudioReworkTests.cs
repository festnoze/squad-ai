// Audio rework (phase 2, docs/CONTRACT.md 16): EditMode checks of what the rework added, without playing audio.
// - every extra version of every clip (SfxSynth, FireSfx, ElectricSfx, AirSfx, VirusSfx) and every ambience accent is a clean one-shot
//   (its length, no NaN, normalized peak at most 0.95, silent start, exact zero at the end), deterministic, different
//   from the reference clip, and keeps its loudness through a phone speaker (at most 4 dB lost, the wave C measure);
// - the fill size tiers grow with the capture, the chase loops last 2 s, the ambience beds carry no crackle any more;
// - the clip sets' SynthesizeVariants matches VersionCount and the accent counts, and SfxVariantLoader makes the clips;
// - the pure rules: version picking never repeats, the fill tier thresholds, the bot and spectator gates, the ambience
//   only during a real round, the accent delays.
// No test writes PlayerPrefs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using NUnit.Framework;
using PainterIO.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PainterIO.Tests
{
    public class AudioReworkTests
    {
        private const int Rate = SfxSynth.SampleRate;

        private struct Named
        {
            public string Name;
            public float[] Samples;
            public float[] Reference;
            public int ExpectedLength;
        }

        private static IEnumerable<Named> Versions()
        {
            foreach (SfxId id in Enum.GetValues(typeof(SfxId)))
            {
                float[] reference = SfxSynth.Generate(id);
                for (int v = 1; v < SfxSynth.VariantCount(id); v++)
                    yield return new Named { Name = "L." + id + " v" + v, Samples = SfxSynth.Generate(id, v), Reference = reference, ExpectedLength = SfxSynth.SampleCount(id, v) };
            }
            foreach (FireSfx.Clip c in Enum.GetValues(typeof(FireSfx.Clip)))
            {
                float[] reference = FireSfx.Generate(c, Rate);
                for (int v = 1; v < FireSfx.VariantCount(c); v++)
                    yield return new Named { Name = "F." + c + " v" + v, Samples = FireSfx.Generate(c, Rate, v), Reference = reference, ExpectedLength = FireSfx.SampleCount(c, Rate, v) };
            }
            foreach (ElectricSfx.Clip c in Enum.GetValues(typeof(ElectricSfx.Clip)))
            {
                float[] reference = ElectricSfx.Synthesize(c, Rate);
                for (int v = 1; v < ElectricSfx.VariantCount(c); v++)
                {
                    float[] x = ElectricSfx.Synthesize(c, Rate, v);
                    yield return new Named { Name = "E." + c + " v" + v, Samples = x, Reference = reference, ExpectedLength = x.Length };
                }
            }
            foreach (AirSfx.Clip c in Enum.GetValues(typeof(AirSfx.Clip)))
            {
                float[] reference = AirSfx.Generate(c, Rate);
                for (int v = 1; v < AirSfx.VariantCount(c); v++)
                    yield return new Named { Name = "A." + c + " v" + v, Samples = AirSfx.Generate(c, Rate, v), Reference = reference, ExpectedLength = AirSfx.SampleCount(c, Rate, v) };
            }
            foreach (VirusSfx.Clip c in Enum.GetValues(typeof(VirusSfx.Clip)))
            {
                float[] reference = VirusSfx.Generate(c, Rate);
                for (int v = 1; v < VirusSfx.VariantCount(c); v++)
                    yield return new Named { Name = "V." + c + " v" + v, Samples = VirusSfx.Generate(c, Rate, v), Reference = reference, ExpectedLength = VirusSfx.SampleCount(c, Rate, v) };
            }
        }

        private static IEnumerable<Named> Accents()
        {
            for (int a = 0; a < FireSfx.AccentCount; a++)
            {
                float[] x = FireSfx.GenerateAccent(a, Rate);
                yield return new Named { Name = "F.accent" + a, Samples = x, ExpectedLength = x.Length };
            }
            for (int a = 0; a < ElectricSfx.AccentCount; a++)
            {
                float[] x = ElectricSfx.SynthesizeAccent(a, Rate);
                yield return new Named { Name = "E.accent" + a, Samples = x, ExpectedLength = x.Length };
            }
            for (int a = 0; a < AirSfx.AccentCount; a++)
            {
                float[] x = AirSfx.GenerateAccent(a, Rate);
                yield return new Named { Name = "A.accent" + a, Samples = x, ExpectedLength = x.Length };
            }
            for (int a = 0; a < VirusSfx.AccentCount; a++)
            {
                float[] x = VirusSfx.GenerateAccent(a, Rate);
                yield return new Named { Name = "V.accent" + a, Samples = x, ExpectedLength = x.Length };
            }
        }

        [Test]
        public void Rework_EveryVersionAndAccentIsACleanNormalizedOneShot()
        {
            var all = new List<Named>(Versions());
            all.AddRange(Accents());
            Assert.That(all.Count, Is.GreaterThan(40), "the rework added versions and accents");
            foreach (Named c in all)
            {
                float[] x = c.Samples;
                Assert.AreEqual(c.ExpectedLength, x.Length, c.Name + " length");
                Assert.That(x.Length, Is.InRange(Rate / 20, Rate * 2), c.Name + " duration between 0.05 and 2 s");
                float peak = 0f;
                foreach (float s in x)
                {
                    Assert.IsFalse(float.IsNaN(s) || float.IsInfinity(s), c.Name + " has a NaN or infinite sample");
                    peak = Math.Max(peak, Math.Abs(s));
                }
                Assert.That(peak, Is.LessThanOrEqualTo(SfxSynth.PeakLimit), c.Name + " peak");
                Assert.That(peak, Is.GreaterThan(0.5f), c.Name + " is normalized");
                Assert.That(Math.Abs(x[0]), Is.LessThan(1e-4f), c.Name + " starts on silence");
                Assert.AreEqual(0f, x[x.Length - 1], c.Name + " ends on an exact zero");
                if (c.Reference != null)
                {
                    Assert.AreNotEqual(SfxClipSamples.HashOf(c.Reference), SfxClipSamples.HashOf(x), c.Name + " differs from the reference clip");
                }
            }
        }

        [Test]
        public void Rework_VersionsAreDeterministic()
        {
            foreach (SfxId id in Enum.GetValues(typeof(SfxId)))
            {
                for (int v = 1; v < SfxSynth.VariantCount(id); v++)
                    Assert.AreEqual(SfxClipSamples.HashOf(SfxSynth.Generate(id, v)), SfxClipSamples.HashOf(SfxSynth.Generate(id, v)), id + " v" + v);
            }
            for (int a = 0; a < FireSfx.AccentCount; a++)
                Assert.AreEqual(SfxClipSamples.HashOf(FireSfx.GenerateAccent(a, Rate)), SfxClipSamples.HashOf(FireSfx.GenerateAccent(a, Rate)), "fire accent " + a);
            for (int a = 0; a < ElectricSfx.AccentCount; a++)
                Assert.AreEqual(SfxClipSamples.HashOf(ElectricSfx.SynthesizeAccent(a, Rate)), SfxClipSamples.HashOf(ElectricSfx.SynthesizeAccent(a, Rate)), "electric accent " + a);
            for (int a = 0; a < AirSfx.AccentCount; a++)
                Assert.AreEqual(SfxClipSamples.HashOf(AirSfx.GenerateAccent(a, Rate)), SfxClipSamples.HashOf(AirSfx.GenerateAccent(a, Rate)), "air accent " + a);
            for (int a = 0; a < VirusSfx.AccentCount; a++)
                Assert.AreEqual(SfxClipSamples.HashOf(VirusSfx.GenerateAccent(a, Rate)), SfxClipSamples.HashOf(VirusSfx.GenerateAccent(a, Rate)), "virus accent " + a);
            foreach (AirSfx.Clip c in Enum.GetValues(typeof(AirSfx.Clip)))
            {
                for (int v = 1; v < AirSfx.VariantCount(c); v++)
                    Assert.AreEqual(SfxClipSamples.HashOf(AirSfx.Generate(c, Rate, v)), SfxClipSamples.HashOf(AirSfx.Generate(c, Rate, v)), "air " + c + " v" + v);
            }
            foreach (VirusSfx.Clip c in Enum.GetValues(typeof(VirusSfx.Clip)))
            {
                for (int v = 1; v < VirusSfx.VariantCount(c); v++)
                    Assert.AreEqual(SfxClipSamples.HashOf(VirusSfx.Generate(c, Rate, v)), SfxClipSamples.HashOf(VirusSfx.Generate(c, Rate, v)), "virus " + c + " v" + v);
            }
            Assert.AreEqual(SfxClipSamples.HashOf(SfxSynth.Generate(SfxId.ExitPlop)), SfxClipSamples.HashOf(SfxSynth.Generate(SfxId.ExitPlop, 0)), "version 0 is Generate(id)");
            Assert.Throws<ArgumentOutOfRangeException>(() => SfxSynth.Generate(SfxId.UiClick, 1), "a clip without versions refuses version 1");
        }

        [Test]
        public void Rework_EveryVersionAndAccentKeepsItsLoudnessThroughAPhoneSpeaker()
        {
            var failures = new List<string>();
            var all = new List<Named>(Versions());
            all.AddRange(Accents());
            foreach (Named c in all)
            {
                double loss = MaxWindowLoudness(KWeight(c.Samples)) - MaxWindowLoudness(KWeight(Phone(c.Samples)));
                if (loss > 4.0) failures.Add(c.Name + " loses " + loss.ToString("0.0") + " dB");
            }
            Assert.IsEmpty(failures, string.Join("; ", failures));
        }

        [Test]
        public void Rework_FillTiersGrowWithTheCaptureAndTheChaseLoopsLastTwoSeconds()
        {
            Assert.That(SfxSynth.SampleCount(SfxId.FillSwell, 1), Is.LessThan(SfxSynth.SampleCount(SfxId.FillSwell, 0)), "small < medium");
            Assert.That(SfxSynth.SampleCount(SfxId.FillSwell, 2), Is.GreaterThan(SfxSynth.SampleCount(SfxId.FillSwell, 0)), "large > medium");
            Assert.That(FireSfx.SampleCount(FireSfx.Clip.Whoosh, Rate, 1), Is.LessThan(FireSfx.SampleCount(FireSfx.Clip.Whoosh, Rate, 0)));
            Assert.That(FireSfx.SampleCount(FireSfx.Clip.Whoosh, Rate, 2), Is.GreaterThan(FireSfx.SampleCount(FireSfx.Clip.Whoosh, Rate, 0)));
            Assert.That(ElectricSfx.Synthesize(ElectricSfx.Clip.Fill, Rate, 1).Length, Is.LessThan(ElectricSfx.Synthesize(ElectricSfx.Clip.Fill, Rate).Length));
            Assert.That(ElectricSfx.Synthesize(ElectricSfx.Clip.Fill, Rate, 2).Length, Is.GreaterThan(ElectricSfx.Synthesize(ElectricSfx.Clip.Fill, Rate).Length));
            Assert.That(AirSfx.SampleCount(AirSfx.Clip.Gust, Rate, 1), Is.LessThan(AirSfx.SampleCount(AirSfx.Clip.Gust, Rate, 0)), "air gust small < medium");
            Assert.That(AirSfx.SampleCount(AirSfx.Clip.Gust, Rate, 2), Is.GreaterThan(AirSfx.SampleCount(AirSfx.Clip.Gust, Rate, 0)), "air gust large > medium");
            Assert.That(VirusSfx.SampleCount(VirusSfx.Clip.Bubbling, Rate, 1), Is.LessThan(VirusSfx.SampleCount(VirusSfx.Clip.Bubbling, Rate, 0)), "virus bubbling small < medium");
            Assert.That(VirusSfx.SampleCount(VirusSfx.Clip.Bubbling, Rate, 2), Is.GreaterThan(VirusSfx.SampleCount(VirusSfx.Clip.Bubbling, Rate, 0)), "virus bubbling large > medium");

            Assert.AreEqual(2.0, SfxSynth.SparkLoopSeconds, 1e-9);
            Assert.AreEqual(8, SfxSynth.SparkLoopPulses, "4 pulses per second at pitch 1");
            Assert.AreEqual(2.0, FireSfx.FuseLoopSeconds, 1e-9);
            Assert.AreEqual(2.0, ElectricSfx.TensionLoopSeconds, 1e-9);
            Assert.AreEqual((int)Math.Round(2.0 * Rate), SfxSynth.Generate(SfxId.SparkLoop).Length);
            Assert.AreEqual((int)Math.Round(2.0 * Rate), FireSfx.Generate(FireSfx.Clip.FuseHiss, Rate).Length);
            Assert.AreEqual((int)Math.Round(2.0 * Rate), ElectricSfx.Synthesize(ElectricSfx.Clip.TensionLoop, Rate).Length);
            Assert.AreEqual(1, SfxSynth.VariantCount(SfxId.SparkLoop), "a loop has one version");
            Assert.AreEqual(1, FireSfx.VariantCount(FireSfx.Clip.Crackle));
            Assert.AreEqual(1, ElectricSfx.VariantCount(ElectricSfx.Clip.Ambient));
            Assert.AreEqual(2.0, AirSfx.TensionLoopSeconds, 1e-9);
            Assert.AreEqual(2.0, VirusSfx.TensionLoopSeconds, 1e-9);
            Assert.AreEqual(8, AirSfx.TensionSurges, "4 surges per second at pitch 1");
            Assert.AreEqual(8, VirusSfx.TensionPulses, "4 pulses per second at pitch 1");
            Assert.AreEqual((int)Math.Round(2.0 * Rate), AirSfx.Generate(AirSfx.Clip.Whistle, Rate).Length);
            Assert.AreEqual((int)Math.Round(2.0 * Rate), VirusSfx.Generate(VirusSfx.Clip.Throb, Rate).Length);
            Assert.AreEqual(1, AirSfx.VariantCount(AirSfx.Clip.Whistle));
            Assert.AreEqual(1, AirSfx.VariantCount(AirSfx.Clip.Wind));
            Assert.AreEqual(1, VirusSfx.VariantCount(VirusSfx.Clip.Throb));
            Assert.AreEqual(1, VirusSfx.VariantCount(VirusSfx.Clip.Bed));
        }

        [Test]
        public void Rework_TheClipSetsSynthesizeTheirVersionsAndAccents()
        {
            foreach (BiomeId biome in new[] { BiomeId.Liquid, BiomeId.Fire, BiomeId.Electric, BiomeId.Air, BiomeId.Virus })
            {
                var set = Sfx.CreateClipSet(biome) as IVariantSfxClipSet;
                Assert.IsNotNull(set, biome + " implements IVariantSfxClipSet");
                SfxVariantSamples s = set.SynthesizeVariants(Rate);
                Assert.IsNull(s.Errors, biome + ": " + s.Errors);
                Assert.AreEqual(Rate, s.SampleRate);
                for (int k = 0; k < SfxClipSamples.AllSlotCount; k++)
                {
                    int count = set.VersionCount((SfxSlot)k);
                    float[][] extra = s.VersionsOf(k);
                    if (count <= 1)
                    {
                        Assert.IsNull(extra, biome + " " + (SfxSlot)k + " has no extra version");
                        continue;
                    }
                    Assert.IsNotNull(extra, biome + " " + (SfxSlot)k);
                    Assert.AreEqual(count - 1, extra.Length, biome + " " + (SfxSlot)k + " versions");
                    foreach (float[] x in extra) Assert.IsNotNull(x, biome + " " + (SfxSlot)k + " version samples");
                }
                Assert.That(set.VersionCount(SfxSlot.Exit), Is.GreaterThanOrEqualTo(3), biome + ": the exit, the most frequent sound, has several versions");
                Assert.AreEqual(1, set.VersionCount(SfxSlot.TensionLoop), biome + ": one chase loop");
                int accents = AccentCountOf(biome);
                Assert.AreEqual(accents, s.AccentCount, biome + " accents");
                if (accents > 0)
                {
                    Assert.That(set.AccentMinSeconds, Is.GreaterThanOrEqualTo(4f), biome + ": an accent only from time to time");
                    Assert.That(set.AccentMaxSeconds, Is.GreaterThanOrEqualTo(set.AccentMinSeconds));
                }
                else Assert.AreEqual(0f, set.AccentMaxSeconds, biome + " has no accent");
            }
        }

        private static int AccentCountOf(BiomeId biome)
        {
            switch (biome)
            {
                case BiomeId.Fire: return FireSfx.AccentCount;
                case BiomeId.Electric: return ElectricSfx.AccentCount;
                case BiomeId.Air: return AirSfx.AccentCount;
                case BiomeId.Virus: return VirusSfx.AccentCount;
                default: return 0;
            }
        }

        [Test]
        public void Rework_TheVariantLoaderMakesOneClipPerStep()
        {
            var loader = new SfxVariantLoader();
            var target = new SfxVersionClips();
            var owned = new List<AudioClip>();
            try
            {
                var fire = new FireSfx();
                Assert.IsTrue(loader.Start("test_fire", () => fire.SynthesizeVariants(Rate), target));
                Assert.IsTrue(loader.AnyPending);
                var watch = Stopwatch.StartNew();
                int steps = 0;
                while (loader.AnyPending)
                {
                    int before = loader.ClipsMade;
                    loader.Step();
                    steps++;
                    Assert.That(loader.ClipsMade - before, Is.InRange(0, 1), "at most one clip per Step");
                    if (loader.ClipsMade == before) Thread.Sleep(1);
                    Assert.Less(watch.ElapsedMilliseconds, 60000, "the versions never completed");
                }
                owned.AddRange(target.All());
                Assert.AreEqual(FireSfx.VariantCount(FireSfx.Clip.Pop), target.VersionCount((int)SfxSlot.Exit));
                Assert.IsNotNull(target.Version((int)SfxSlot.Exit, 1));
                Assert.IsNull(target.Version((int)SfxSlot.Exit, 0), "version 0 is the slot clip, not stored here");
                Assert.IsNull(target.Version((int)SfxSlot.Exit, FireSfx.VariantCount(FireSfx.Clip.Pop)));
                Assert.AreEqual(1, target.VersionCount((int)SfxSlot.TensionLoop));
                Assert.AreEqual(FireSfx.AccentCount, target.AccentCount);
                Assert.AreEqual(owned.Count, loader.ClipsMade);
                foreach (AudioClip c in owned)
                {
                    Assert.AreEqual(1, c.channels, c.name + " mono");
                    Assert.AreEqual(Rate, c.frequency, c.name + " rate");
                }
            }
            finally
            {
                loader.Abandon();
                foreach (AudioClip c in owned)
                {
                    if (c != null) Object.DestroyImmediate(c);
                }
            }
        }

        [Test]
        public void Rework_PickVersionNeverRepeatsAndStaysInRange()
        {
            Assert.AreEqual(0, SfxDsp.PickVersion(1, 0, 0.7));
            Assert.AreEqual(0, SfxDsp.PickVersion(0, -1, 0.7));
            var rnd = new System.Random(7);
            for (int count = 2; count <= 6; count++)
            {
                var seen = new HashSet<int>();
                int last = -1;
                for (int i = 0; i < 2000; i++)
                {
                    int k = SfxDsp.PickVersion(count, last, rnd.NextDouble());
                    Assert.That(k, Is.InRange(0, count - 1));
                    Assert.AreNotEqual(last, k, "never the same version twice in a row");
                    seen.Add(k);
                    last = k;
                }
                Assert.AreEqual(count, seen.Count, "every version is used");
            }
            Assert.That(SfxDsp.PickVersion(3, 1, double.NaN), Is.InRange(0, 2));
            Assert.That(SfxDsp.PickVersion(3, 1, 1.5), Is.InRange(0, 2));
        }

        [Test]
        public void Rework_FillTierFollowsTheCapturedArea()
        {
            Assert.AreEqual(1, SfxVariety.FillTier(0), "small");
            Assert.AreEqual(1, SfxVariety.FillTier(SfxVariety.SmallFillCells - 1));
            Assert.AreEqual(0, SfxVariety.FillTier(SfxVariety.SmallFillCells), "medium");
            Assert.AreEqual(0, SfxVariety.FillTier(SfxVariety.LargeFillCells - 1));
            Assert.AreEqual(2, SfxVariety.FillTier(SfxVariety.LargeFillCells), "large");
            Assert.AreEqual(2, SfxVariety.FillTier(100000));
            Assert.AreEqual(0f, SfxVariety.PitchSpread(SfxId.CountdownTick), "the countdown keeps its exact pitch");
            Assert.AreEqual(0f, SfxVariety.LevelSpreadDb(SfxId.WinJingle));
            Assert.That(SfxVariety.PitchSpread(SfxId.ExitPlop), Is.InRange(0.01f, 0.06f));
        }

        [Test]
        public void Rework_BotAndSpectatorEventsAreGatedAndTheAmbienceIsForRealRoundsOnly()
        {
            SfxScope.SpectatorGate(SfxId.ExitPlop, true, out float interval, out float chance);
            Assert.AreEqual(SfxScope.BotExitReturnSeconds, interval);
            Assert.AreEqual(SfxScope.BotExitReturnChance, chance);
            SfxScope.SpectatorGate(SfxId.ReturnGloop, false, out interval, out chance);
            Assert.AreEqual(SfxScope.SpectatorExitReturnSeconds, interval);
            Assert.AreEqual(SfxScope.SpectatorExitReturnChance, chance);
            Assert.That(SfxScope.SpectatorExitReturnChance, Is.LessThan(SfxScope.BotExitReturnChance), "rarer in the menu than in a round");
            SfxScope.SpectatorGate(SfxId.CutSnap, true, out interval, out chance);
            Assert.AreEqual(Sfx.CutRepeatSeconds, interval);
            Assert.AreEqual(1f, chance, "every live bot cut snaps, rate limited");
            SfxScope.SpectatorGate(SfxId.CaughtSplat, false, out interval, out chance);
            Assert.AreEqual(SfxScope.RateLimitSeconds, interval);
            Assert.AreEqual(1f, chance, "an elimination is always heard");
            SfxScope.SpectatorGate(SfxId.BombBoom, true, out interval, out chance);
            Assert.AreEqual(1f, chance, "a boom is always heard");

            Assert.IsTrue(SfxScope.AmbienceWanted(GameState.Playing, true, false));
            Assert.IsFalse(SfxScope.AmbienceWanted(GameState.Playing, false, false), "not behind the menu's attract match");
            Assert.IsFalse(SfxScope.AmbienceWanted(GameState.Menu, false, false));
            Assert.IsFalse(SfxScope.AmbienceWanted(GameState.Menu, true, false));
            Assert.IsFalse(SfxScope.AmbienceWanted(GameState.Results, true, false));
            Assert.IsFalse(SfxScope.AmbienceWanted(GameState.Playing, true, true), "not while paused");

            Assert.AreEqual(0f, SfxScope.BedVolume(BiomeId.Liquid));
            Assert.That(SfxScope.BedVolume(BiomeId.Fire), Is.InRange(0.01f, 0.2f), "a very soft bed");
            Assert.That(SfxScope.BedVolume(BiomeId.Electric), Is.InRange(0.01f, 0.2f));
            Assert.That(SfxScope.BedVolume(BiomeId.Air), Is.InRange(0.01f, 0.2f));
            Assert.That(SfxScope.BedVolume(BiomeId.Virus), Is.InRange(0.01f, 0.2f));

            Assert.AreEqual(5f, SfxScope.AccentDelay(5f, 11f, 0.0), 1e-5f);
            Assert.AreEqual(11f, SfxScope.AccentDelay(5f, 11f, 1.0), 1e-5f);
            Assert.AreEqual(8f, SfxScope.AccentDelay(5f, 11f, 0.5), 1e-5f);
            Assert.AreEqual(5f, SfxScope.AccentDelay(5f, 11f, double.NaN), 1e-5f);
            Assert.AreEqual(0f, SfxScope.AccentDelay(0f, 0f, 0.5), "no accent for a set without any");
            Assert.That(Sfx.GrowRepeatSeconds, Is.GreaterThanOrEqualTo(5f), "the growth sound only from time to time");
        }

        // ------------------------------------------------------------------------------------------------------------
        // The wave C phone measure (WaveC_AudioTests): BS.1770 K-weighting, loudest 100 ms window, a small phone speaker
        // modelled as two 400 Hz Butterworth high-pass biquads.

        private static double[] KWeight(float[] x)
        {
            double fs = Rate;
            double gain = 3.999843853973347, q = 0.7071752369554196, fc = 1681.974450955533;
            double a = Math.Pow(10, gain / 40.0), w0 = 2 * Math.PI * fc / fs, alpha = Math.Sin(w0) / (2 * q);
            double b0 = a * ((a + 1) + (a - 1) * Math.Cos(w0) + 2 * Math.Sqrt(a) * alpha);
            double b1 = -2 * a * ((a - 1) + (a + 1) * Math.Cos(w0));
            double b2 = a * ((a + 1) + (a - 1) * Math.Cos(w0) - 2 * Math.Sqrt(a) * alpha);
            double a0 = (a + 1) - (a - 1) * Math.Cos(w0) + 2 * Math.Sqrt(a) * alpha;
            double a1 = 2 * ((a - 1) - (a + 1) * Math.Cos(w0));
            double a2 = (a + 1) - (a - 1) * Math.Cos(w0) - 2 * Math.Sqrt(a) * alpha;
            double[] y = Biquad(ToDouble(x), b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0);
            double fc2 = 38.13547087602444, q2 = 0.5003270373238773;
            double w2 = 2 * Math.PI * fc2 / fs, al2 = Math.Sin(w2) / (2 * q2);
            double hb0 = (1 + Math.Cos(w2)) / 2, hb1 = -(1 + Math.Cos(w2)), hb2 = (1 + Math.Cos(w2)) / 2;
            double ha0 = 1 + al2, ha1 = -2 * Math.Cos(w2), ha2 = 1 - al2;
            return Biquad(y, hb0 / ha0, hb1 / ha0, hb2 / ha0, ha1 / ha0, ha2 / ha0);
        }

        private static float[] Phone(float[] x)
        {
            double fc = 400, fs = Rate, q = 0.7071;
            double w = 2 * Math.PI * fc / fs, al = Math.Sin(w) / (2 * q);
            double b0 = (1 + Math.Cos(w)) / 2, b1 = -(1 + Math.Cos(w)), b2 = b0, a0 = 1 + al, a1 = -2 * Math.Cos(w), a2 = 1 - al;
            double[] y = Biquad(ToDouble(x), b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0);
            y = Biquad(y, b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0);
            var r = new float[y.Length];
            for (int i = 0; i < y.Length; i++) r[i] = (float)y[i];
            return r;
        }

        private static double[] ToDouble(float[] x)
        {
            var d = new double[x.Length];
            for (int i = 0; i < x.Length; i++) d[i] = x[i];
            return d;
        }

        private static double[] Biquad(double[] x, double b0, double b1, double b2, double a1, double a2)
        {
            var y = new double[x.Length];
            double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
            for (int i = 0; i < x.Length; i++)
            {
                double v = b0 * x[i] + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1;
                x1 = x[i];
                y2 = y1;
                y1 = v;
                y[i] = v;
            }
            return y;
        }

        private static double MaxWindowLoudness(double[] k)
        {
            int w = Math.Max(1, (int)(0.1 * Rate));
            if (w > k.Length) w = k.Length;
            double s = 0;
            for (int i = 0; i < w; i++) s += k[i] * k[i];
            double best = s;
            for (int i = w; i < k.Length; i++)
            {
                s += k[i] * k[i] - k[i - w] * k[i - w];
                if (s > best) best = s;
            }
            return -0.691 + 10 * Math.Log10(best / w + 1e-20);
        }
    }
}
