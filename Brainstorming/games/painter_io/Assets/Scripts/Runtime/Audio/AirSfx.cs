// New biome Air (2026-12, brief U1, docs/NEW_BIOMES_AIR_VIRUS.md 6.2 and 6.5): the Air biome's sounds, synthesized at
// startup (no audio assets), behind ISfxClipSet, on the model of FireSfx and ElectricSfx (same slots, same number of
// versions per one-shot, comparable durations and levels). Airy and light: band-passed breath, soap bubble blips, wind.
//   Exit        pop       a soft bubble pop: a rising bubble blip, its bright partial and a breath of film (4 versions)
//   Return      whoosh    a breathy whoosh that lands with a small bubble (3 versions)
//   Fill        gust      the mist rolling in: a rolling gust of breath with a few bubbles; 3 size tiers (0 medium 0.65 s,
//                         1 small 0.48 s, 2 large 0.95 s with a fuller breath and more bubbles)
//   Cut         puff      a sharp puff of air, a bubble popping at the cut and a few ticks (3 versions)
//   TensionLoop whistle   seamless 2 s loop: a wind whistle and a resonant gust band, eight surges (4 per second at pitch
//                         1) each gliding up, so the loop climbs; Sfx raises its pitch as the spark closes in
//   Caught      burst     a bubble burst: a blast of air closing down, a soft bent thump and a spray of pops (3 versions)
//   LoopLost    leak      contract 24: the air leaks out (a falling fluttering breath, a sagging whistle) (2 versions)
//   Ambient     wind      seamless 4 s loop: a very soft breathing wind bed, no pop in it
//   Grow        drift     the optional Grow slot: a soft rising breath with two tiny bubbles (3 versions)
//   accents     6 rare one-shots over the bed (a bubble pop, two tiny pops, a short gust, a chain of rising pops, a gust
//               with a pop on top, a whistle swirl), which Sfx plays every 6 to 12 s at a random level during a real round.
// Every one-shot ends on an exact zero; every clip is normalized to SfxSynth.PeakTarget, except the dense return whoosh,
// the whistle loop and the accents, set a little lower (WhooshPeak, TensionPeak, AccentPeak) so their loudness matches the
// fire and electric sets. The loops join seamlessly (filters primed over one full pass, every periodic component a whole
// number of cycles per loop, the wrap moved by a few ms to the gentlest step). Most one-shots get a short room tail
// (SfxDsp.AddRoom). Phone speakers (feel-04): every layer sits above about 500 Hz except the caught thump, which is bent.
using System;
using UnityEngine;

namespace PainterIO.Runtime
{
    public class AirSfx : IVariantSfxClipSet
    {
        /// <summary>The air clips (index = slot of this set).</summary>
        public enum Clip
        {
            Pop = 0,
            Whoosh = 1,
            Gust = 2,
            Puff = 3,
            Whistle = 4,
            Burst = 5,
            Leak = 6,
            Wind = 7,
            Drift = 8,   // the optional Grow slot (SfxSlot.Grow)
        }

        /// <summary>Number of Clip values (slot k is Clip k, the extra Grow slot included).</summary>
        public const int ClipCount = 9;

        /// <summary>Length of the seamless whistle loop (eight surges per loop, like the liquid spark loop's pulses).</summary>
        public const double TensionLoopSeconds = 2.0;

        /// <summary>Number of surges of the whistle loop (4 per second at pitch 1).</summary>
        public const int TensionSurges = 8;

        /// <summary>Length of the seamless wind bed loop.</summary>
        public const double AmbientLoopSeconds = 4.0;

        /// <summary>Number of ambience accents (GenerateAccent).</summary>
        public const int AccentCount = 6;

        private static readonly double[] Durations =
        {
            0.18,                 // Pop
            0.40,                 // Whoosh
            0.65,                 // Gust (AirTheme fill about 0.45 s plus a tail; tier 0)
            0.24,                 // Puff
            TensionLoopSeconds,   // Whistle
            0.75,                 // Burst
            0.66,                 // Leak
            AmbientLoopSeconds,   // Wind (the bed)
            0.60,                 // Drift
        };

        private static readonly int[] Variants = { 4, 3, 3, 3, 1, 3, 2, 1, 3 };

        /// <summary>Peak of the return whoosh (a dense breath; at SfxSynth.PeakTarget it would be 3 dB louder than the other returns).</summary>
        private const float WhooshPeak = 0.6f;

        /// <summary>Peak of the whistle loop (a steady loop: 1.5 dB under the one-shots, as loud as the fire fuse hiss).</summary>
        private const float TensionPeak = 0.75f;

        /// <summary>Peak of the accents (clean bubble tones are louder than fire crackles at the same peak).</summary>
        public const float AccentPeak = 0.55f;

        /// <summary>Durations of the Gust size tiers (0 medium, 1 small, 2 large).</summary>
        private static readonly double[] GustTierSeconds = { 0.65, 0.48, 0.95 };

        private static readonly double[] AccentDurations = { 0.30, 0.35, 0.60, 0.45, 0.65, 0.55 };

        public BiomeId Biome => BiomeId.Air;

        public AudioClip Exit { get; private set; }
        public AudioClip Return { get; private set; }
        public AudioClip Fill { get; private set; }
        public AudioClip Cut { get; private set; }
        public AudioClip TensionLoop { get; private set; }
        public AudioClip Caught { get; private set; }
        public AudioClip LoopLost { get; private set; }
        public AudioClip Ambient { get; private set; }
        public AudioClip Grow { get; private set; }

        public float AccentMinSeconds => 6f;
        public float AccentMaxSeconds => 12f;

        /// <summary>
        /// Builds the nine clips now (the eight base slots and Grow): BuildSlot of each slot of Synthesize(sampleRate) (a
        /// clip that fails stays null and is logged; the others still play).
        /// </summary>
        public void Build(int sampleRate)
        {
            SfxClipSamples samples = Synthesize(sampleRate);
            for (int k = 0; k < SfxClipSamples.AllSlotCount; k++) BuildSlot(samples, (SfxSlot)k);
        }

        /// <summary>The samples of the nine clips (pure C#, thread-safe; slot k is Clip k).</summary>
        public SfxClipSamples Synthesize(int sampleRate)
        {
            int rate = sampleRate >= 8000 ? sampleRate : SfxSynth.SampleRate;
            var samples = new SfxClipSamples(BiomeId.Air, rate);
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            for (int k = 0; k < SfxClipSamples.AllSlotCount; k++)
            {
                try
                {
                    samples.Set((SfxSlot)k, Generate((Clip)k, rate));
                }
                catch (Exception e)
                {
                    samples.SetError((SfxSlot)k, e.ToString());
                }
            }
            samples.SynthMilliseconds = watch.ElapsedMilliseconds;
            return samples;
        }

        /// <summary>Main thread: the AudioClip "pio_air_&lt;Clip&gt;" of one slot.</summary>
        public void BuildSlot(SfxClipSamples samples, SfxSlot slot)
        {
            if (samples == null) return;
            AudioClip clip = samples.MakeClip(slot, "pio_air_" + (Clip)(int)slot);
            switch (slot)
            {
                case SfxSlot.Exit: Exit = clip; break;
                case SfxSlot.Return: Return = clip; break;
                case SfxSlot.Fill: Fill = clip; break;
                case SfxSlot.Cut: Cut = clip; break;
                case SfxSlot.TensionLoop: TensionLoop = clip; break;
                case SfxSlot.Caught: Caught = clip; break;
                case SfxSlot.LoopLost: LoopLost = clip; break;
                case SfxSlot.Grow: Grow = clip; break;
                default: Ambient = clip; break;
            }
        }

        /// <summary>Versions of a slot (slot k is Clip k).</summary>
        public int VersionCount(SfxSlot slot)
        {
            int k = (int)slot;
            return k >= 0 && k < ClipCount ? Variants[k] : 1;
        }

        /// <summary>The extra versions of every slot and the six accents (pure C#, thread-safe).</summary>
        public SfxVariantSamples SynthesizeVariants(int sampleRate)
        {
            int rate = sampleRate >= 8000 ? sampleRate : SfxSynth.SampleRate;
            var s = new SfxVariantSamples(rate);
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            s.Fill(ClipCount, k => Variants[k], (k, v) => Generate((Clip)k, rate, v), k => "air " + (Clip)k);
            for (int a = 0; a < AccentCount; a++)
            {
                try
                {
                    s.AddAccent(GenerateAccent(a, rate));
                }
                catch (Exception e)
                {
                    s.AddError("air accent " + a + ": " + e.Message);
                }
            }
            s.SynthMilliseconds = watch.ElapsedMilliseconds;
            return s;
        }

        /// <summary>Duration of a clip in seconds (version 0).</summary>
        public static double DurationOf(Clip c)
        {
            return Durations[(int)c];
        }

        /// <summary>Exact sample count of a clip at a sample rate (version 0).</summary>
        public static int SampleCount(Clip c, int sampleRate)
        {
            return (int)Math.Round(Durations[(int)c] * sampleRate);
        }

        /// <summary>Exact sample count of one version of a clip (only the Gust tiers differ).</summary>
        public static int SampleCount(Clip c, int sampleRate, int version)
        {
            double d = c == Clip.Gust && version > 0 && version < GustTierSeconds.Length ? GustTierSeconds[version] : Durations[(int)c];
            return (int)Math.Round(d * sampleRate);
        }

        /// <summary>Versions of a clip, version 0 included.</summary>
        public static int VariantCount(Clip c)
        {
            return Variants[(int)c];
        }

        /// <summary>True for the clips played with loop = true (the whistle and the wind bed).</summary>
        public static bool IsLoop(Clip c)
        {
            return c == Clip.Whistle || c == Clip.Wind;
        }

        /// <summary>Synthesizes one clip (deterministic).</summary>
        public static float[] Generate(Clip c, int sampleRate)
        {
            return Generate(c, sampleRate, 0);
        }

        /// <summary>Synthesizes one version of a clip (0 is the slot clip; deterministic; thread-safe).</summary>
        public static float[] Generate(Clip c, int sampleRate, int version)
        {
            if (sampleRate < 8000) throw new ArgumentOutOfRangeException(nameof(sampleRate), sampleRate, "sample rate too low");
            if (version < 0 || version >= VariantCount(c)) throw new ArgumentOutOfRangeException(nameof(version), version, c + " has " + VariantCount(c) + " versions");
            var s = new Synth(sampleRate, SampleCount(c, sampleRate, version), new SfxVar(version));
            switch (c)
            {
                case Clip.Pop: return s.Pop();
                case Clip.Whoosh: return s.Whoosh();
                case Clip.Gust: return s.Gust(version);
                case Clip.Puff: return s.Puff();
                case Clip.Whistle: return s.Whistle();
                case Clip.Burst: return s.Burst();
                case Clip.Leak: return s.Leak();
                case Clip.Wind: return s.Wind();
                case Clip.Drift: return s.Drift();
                default: throw new ArgumentOutOfRangeException(nameof(c), c, "unknown air clip");
            }
        }

        /// <summary>One of the AccentCount ambience accents (a one-shot; deterministic; thread-safe).</summary>
        public static float[] GenerateAccent(int index, int sampleRate)
        {
            if (sampleRate < 8000) throw new ArgumentOutOfRangeException(nameof(sampleRate), sampleRate, "sample rate too low");
            if (index < 0 || index >= AccentCount) throw new ArgumentOutOfRangeException(nameof(index), index, "unknown air accent");
            var s = new Synth(sampleRate, (int)Math.Round(AccentDurations[index] * sampleRate), new SfxVar(index));
            return s.Accent(index);
        }

        // ------------------------------------------------------------------------------------------------------------
        // The synthesizer of one clip (the shared layers are in SfxBiomeSynth).

        private sealed class Synth : SfxBiomeSynth
        {
            public Synth(int sampleRate, int samples, SfxVar variant) : base(sampleRate, samples, variant)
            {
            }

            // A soft bubble pop: the bubble rings up (a rising blip), its bright partial, the film tearing as a breath of
            // high noise, and two small ticks.
            public float[] Pop()
            {
                double p = v.Pitch;
                double f0 = v.Vary(1050.0, 0.12, 1) * p;
                Bubble(0.002, f0, 1.0, 0.022, 0.9);
                Bubble(0.004, f0 * 2.1, 0.25, 0.012, 0.6);
                SweptBand(0.0, 5200 * p, 3000 * p, 0.02, 1.2, 0.0008, 0.012, 0.6, v.Seed(0xA1E0UL));
                Ticks(0.0, 0.02, 2, v.Seed(0xA1E1UL), 0.3, 2600, 1.4);
                LowPass(9000, false);
                SfxDsp.AddRoom(b, rate, 0.16, 0.2, 6000);
                return Finish(0.04, 1.0, false);
            }

            // A breathy whoosh: band-passed breath opening from 700 Hz to 2.6 kHz and closing again, a thin high air layer,
            // and a small bubble as the pearl lands home.
            public float[] Whoosh()
            {
                double p = v.Pitch;
                double dur = Seconds;
                var noise = new SfxNoise(v.Seed(0xA1F0UL));
                var band = new SfxSvf();
                var air = new SfxSvf();
                double peakAt = v.Vary(0.16, 0.2, 1);
                for (int i = 0; i < N; i++)
                {
                    double t = T(i);
                    double x = noise.Next();
                    double open = Math.Sin(Math.PI * Math.Min(1.0, t / (dur * 0.8)));
                    band.Process(x, (700.0 + 1900.0 * open) * p, 0.8, rate, out _, out double bp, out _);
                    air.Process(x, 3600.0 * p, 1.2, rate, out _, out double bp2, out _);
                    double env = Swell(t, peakAt, dur * 0.85);
                    b[i] += env * (1.2 * bp + 0.35 * bp2);
                }
                Bubble(v.Vary(0.2, 0.15, 2), 700 * p, 0.35, 0.03, 0.5);
                LowPass(8000, false);
                SfxDsp.AddRoom(b, rate, 0.15, 0.25, 5000);
                // Dense breath is louder than a pop at the same peak: a lower peak keeps the return as loud as the fire
                // fwump and the electric thunk.
                return Finish(0.08, 1.1, false, WhooshPeak);
            }

            // The mist rolls in: a gust of breath whose band climbs and rolls (a slow flutter of its level and center), a
            // faint low breath, and a few bubbles riding it. Tier 1 (small capture) is short with 2 bubbles, tier 0 has 4,
            // tier 2 (large) is longer and fuller with 7.
            public float[] Gust(int tier)
            {
                double dur = Seconds;
                double rise = dur * 0.35;
                var noise = new SfxNoise(0xA16A5UL + (ulong)tier);
                var band = new SfxSvf();
                var air = new SfxSvf();
                var low = new SfxSvf();
                double top = tier == 2 ? 2400.0 : 2000.0;
                double rollHz = tier == 1 ? 6.0 : tier == 2 ? 4.0 : 5.0;
                double lowAmp = tier == 2 ? 0.5 : tier == 1 ? 0.3 : 0.4;
                for (int i = 0; i < N; i++)
                {
                    double t = T(i);
                    double x = noise.Next();
                    double roll = 0.5 + 0.5 * Math.Sin(TwoPi * rollHz * t - 1.2);
                    double fc = 520.0 * Math.Pow(top / 520.0, Math.Min(1.0, t / (dur * 0.6))) * (0.85 + 0.3 * roll);
                    band.Process(x, fc, 0.85, rate, out _, out double bp, out _);
                    air.Process(x, 3200.0, 1.4, rate, out _, out double bp2, out _);
                    low.Process(x, 420.0, 0.8, rate, out _, out double bp3, out _);
                    double env = Swell(t, rise, dur) * (0.72 + 0.28 * roll);
                    b[i] += env * (1.0 * bp + 0.3 * bp2 + lowAmp * bp3);
                }
                int bubbles = tier == 1 ? 2 : tier == 2 ? 7 : 4;
                var rnd = new SfxNoise(0xA1B0UL + (ulong)tier);
                for (int k = 0; k < bubbles; k++)
                {
                    double at = 0.05 + (dur - 0.2) * rnd.Unit();
                    double f = 900.0 + 1100.0 * rnd.Unit();
                    Bubble(at, f, (0.22 + 0.2 * rnd.Unit()) * Swell(at, rise, dur), 0.012 + 0.01 * rnd.Unit(), 0.7 + 0.4 * rnd.Unit());
                }
                LowPass(8500, false);
                SfxDsp.AddRoom(b, rate, 0.18, 0.4, 5000);
                return Finish(0.1, 1.1, false);
            }

            // A sharp puff: a very fast burst of high-passed air, a breath falling from 1.4 kHz to 650 Hz, a bubble that
            // pops at the cut, and a few ticks.
            public float[] Puff()
            {
                double p = v.Pitch;
                var noise = new SfxNoise(v.Seed(0xA1C0UL));
                var high = new SfxSvf();
                for (int i = 0; i < N; i++)
                {
                    double t = T(i);
                    high.Process(noise.Next(), 1800 * p, 0.7, rate, out _, out _, out double hp);
                    b[i] += 1.0 * hp * Env(t, 0.0006, 0.016);
                }
                SweptBand(0.0, 1400 * p, 650 * p, 0.06, 0.9, 0.002, 0.055, 1.3, v.Seed(0xA1C1UL));
                Bubble(v.Vary(0.008, 0.3, 1), 1500 * p, 0.45, 0.014, 1.2);
                Ticks(0.0, 0.03, 3, v.Seed(0xA1C2UL), 0.4, 3000, 1.3);
                LowPass(10000, false);
                SfxDsp.AddRoom(b, rate, 0.15, 0.22);
                return Finish(0.05, 2.2, false);
            }

            // Seamless whistle, 2 s: a resonant gust band and a whistle tone, both gliding up within each of the eight
            // surges (strong, weak), over a breathy hiss. The whistle's frequency path is scaled to a whole number of
            // cycles per loop, so its phase joins at the wrap.
            public float[] Whistle()
            {
                double[] white = White(0xA1557UL);
                int period = N / TensionSurges;
                var res = new double[N];
                var band = new SfxSvf();
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < N; i++)
                    {
                        double u = (double)(i % period) / period;
                        int k = (i / period) % TensionSurges;
                        double fc = 1000.0 * (1.0 + 0.25 * u) * (k % 2 == 0 ? 1.0 : 1.08);
                        band.Process(white[i], fc, 5.0, rate, out _, out double bp, out _);
                        if (pass == 1) res[i] = bp;
                    }
                }
                double rp = Peak(res);
                double[] hiss = LoopBand(white, 1900.0, 0.9, false);

                // The whistle: 1.25 kHz rising 18 % per surge (a whole number of cycles per loop).
                var freq = new double[N];
                double cycles = 0.0;
                for (int i = 0; i < N; i++)
                {
                    double u = (double)(i % period) / period;
                    int k = (i / period) % TensionSurges;
                    freq[i] = 1250.0 * (1.0 + 0.18 * u) * (k % 2 == 0 ? 1.0 : 1.06);
                    cycles += freq[i] / rate;
                }
                double fix = Math.Max(1.0, Math.Round(cycles)) / cycles;
                double phase = 0.0;
                for (int i = 0; i < N; i++)
                {
                    int k = (i / period) % TensionSurges;
                    double accent = k % 2 == 0 ? 1.0 : 0.65;
                    double since = (double)(i % period) / rate;
                    double level = 0.3 + 0.4 * accent * Env(since, 0.03, 0.09);
                    double whistle = Math.Sin(phase) + 0.12 * Math.Sin(2.0 * phase);
                    phase += TwoPi * freq[i] * fix / rate;
                    double resonant = rp > 1e-12 ? res[i] / rp : 0.0;
                    b[i] = level * (0.55 * resonant + 0.3 * whistle) + 0.35 * hiss[i] * (0.5 + 0.5 * level);
                }
                LowPass(9000, true);
                RotateToGentlestJoin(0.005);
                return Finish(0.0, 0.9, true, TensionPeak);
            }

            // Caught: a bubble burst. A blast of air closing down, a soft bent thump, a spray of popping bubbles falling
            // off, ticks and a room.
            public float[] Burst()
            {
                double p = v.Pitch;
                var noise = new SfxNoise(v.Seed(0xA1B5UL));
                var low = new SfxSvf();
                for (int i = 0; i < N; i++)
                {
                    double t = T(i);
                    double fc = (1200.0 + 6000.0 * Math.Exp(-t / 0.06)) * p;
                    low.Process(noise.Next(), fc, 0.85, rate, out double lp, out _, out _);
                    b[i] += 1.0 * lp * Env(t, 0.002, 0.1);
                }
                SweptBand(0.0, 1600 * p, 800 * p, 0.12, 0.8, 0.003, 0.18, 0.6, v.Seed(0xA1B6UL));
                DrivenVoice(0.0, 300 * p, 140 * p, 0.08, 0.003, 0.08, 0.32, 2.5, 0.2);
                var rnd = new SfxNoise(v.Seed(0xA1B7UL));
                for (int k = 0; k < 14; k++)
                {
                    double at = 0.01 + 0.45 * rnd.Unit() * rnd.Unit() + 0.015 * k / 14.0;
                    double f = (900.0 + 2100.0 * rnd.Unit()) * p;
                    Bubble(at, f, (0.2 + 0.35 * rnd.Unit()) * Math.Exp(-at / 0.3), 0.008 + 0.012 * rnd.Unit(), 0.6 + 0.6 * rnd.Unit());
                }
                Ticks(0.0, 0.08, 5, v.Seed(0xA1B8UL), 0.4, 3000, 1.2);
                LowPass(9500, false);
                SfxDsp.AddRoom(b, rate, 0.26, 0.6, 5000);
                return Finish(0.16, 1.5, false);
            }

            // Loop lost: the air leaks out. A fluttering breath falling from 2.8 kHz to 600 Hz over a sagging whistle,
            // and two small bubbles that sink.
            public float[] Leak()
            {
                double p = v.Pitch;
                var noise = new SfxNoise(v.Seed(0xA11EAUL));
                var band = new SfxSvf();
                for (int i = 0; i < N; i++)
                {
                    double t = T(i);
                    double fc = 2800.0 * p * Math.Pow(600.0 / 2800.0, Math.Min(1.0, t / 0.55));
                    band.Process(noise.Next(), fc, 1.4, rate, out _, out double bp, out _);
                    double env = t < 0.03 ? 0.5 - 0.5 * Math.Cos(Math.PI * t / 0.03) : Math.Exp(-(t - 0.03) / 0.22);
                    double flutter = 0.75 + 0.25 * Math.Sin(TwoPi * 9.0 * t);
                    b[i] += 0.9 * bp * env * flutter;
                }
                Voice(0.0, 1100 * p, 520 * p, 0.4, 0.02, 0.2, 0.3);
                Bubble(0.1, 900 * p, 0.25, 0.025, -0.3);
                Bubble(0.25, 720 * p, 0.2, 0.025, -0.3);
                LowPass(7000, false);
                SfxDsp.AddRoom(b, rate, 0.18, 0.35);
                return Finish(0.14, 0.8, false);
            }

            // The wind bed, seamless 4 s: a soft band of breath (650 Hz, where a phone plays it), a higher air band swirling
            // slowly and a faint whistle shimmer, breathing with periodic swells. No pop: the pops are the rare accents.
            public float[] Wind()
            {
                double[] white = White(0xA1517DUL);
                double[] body = LoopBand(white, 650.0, 0.7, true);
                double[] air = LoopBand(white, 1500.0, 1.0, false);
                double[] shimmer = LoopBand(white, 2800.0, 3.0, false);
                double len = AmbientLoopSeconds;
                for (int i = 0; i < N; i++)
                {
                    double t = T(i);
                    double gust = 0.65 + 0.2 * Math.Sin(TwoPi * t / len) + 0.15 * Math.Sin(TwoPi * 3.0 * t / len + 1.1);
                    double swirl = 0.7 + 0.3 * Math.Sin(TwoPi * 2.0 * t / len + 0.4);
                    b[i] = 0.8 * body[i] * gust + 0.45 * air[i] * gust * swirl + 0.12 * shimmer[i] * swirl;
                }
                LowPass(5000, true);
                RotateToGentlestJoin(0.005);
                return Finish(0.0, 0.0, true);
            }

            // Drift (the optional Grow slot): the mist drifts outward over new ground. A soft breath rising from 800 Hz
            // to 2 kHz, a thin air layer and two tiny bubbles, no thump (it plays at -18 dB under the game).
            public float[] Drift()
            {
                double p = v.Pitch;
                double dur = Seconds;
                var noise = new SfxNoise(v.Seed(0xA1D2UL));
                var band = new SfxSvf();
                var air = new SfxSvf();
                for (int i = 0; i < N; i++)
                {
                    double t = T(i);
                    double env = Swell(t, 0.25, dur);
                    double x = noise.Next();
                    band.Process(x, 800.0 * p * Math.Pow(2000.0 / 800.0, Math.Min(1.0, t / 0.45)), 0.9, rate, out _, out double bp, out _);
                    air.Process(x, 3500.0 * p, 1.5, rate, out _, out double bp2, out _);
                    b[i] += env * (0.9 * bp + 0.2 * bp2);
                }
                Bubble(v.Vary(0.18, 0.2, 1), 1300 * p, 0.25 * Swell(0.18, 0.25, dur), 0.012, 0.8);
                Bubble(v.Vary(0.33, 0.2, 2), 1600 * p, 0.2 * Swell(0.33, 0.25, dur), 0.01, 0.8);
                LowPass(7000, false);
                return Finish(0.08, 0.9, false);
            }

            // The rare ambience accents (Sfx plays one every 6 to 12 s over the bed, during a real round only).
            public float[] Accent(int index)
            {
                switch (index)
                {
                    case 0:
                        // A small bubble pop.
                        Bubble(0.005, 1300, 1.0, 0.02, 0.9);
                        Bubble(0.007, 2700, 0.2, 0.01, 0.6);
                        Ticks(0.004, 0.01, 1, 0xACA0UL, 0.3, 2800, 1.4);
                        break;
                    case 1:
                        // Two tiny pops.
                        Bubble(0.005, 1700, 0.9, 0.015, 0.9);
                        Bubble(0.09, 2100, 0.7, 0.013, 0.9);
                        break;
                    case 2:
                        // A short gust.
                        BandSwell(0.0, 0.55, 700, 1600, 0.8, 1.0, 0xACA1UL, 0.3, 5.0);
                        BandSwell(0.05, 0.45, 2600, 3200, 1.4, 0.25, 0xACA2UL);
                        break;
                    case 3:
                        // A chain of three rising pops.
                        Bubble(0.005, 1100, 0.8, 0.018, 0.8);
                        Bubble(0.075, 1400, 0.7, 0.016, 0.8);
                        Bubble(0.155, 1800, 0.6, 0.014, 0.9);
                        break;
                    case 4:
                        // A gust with a pop on top.
                        BandSwell(0.0, 0.5, 650, 1500, 0.8, 0.8, 0xACA3UL, 0.25, 4.0);
                        Bubble(0.32, 1500, 0.7, 0.018, 0.9);
                        break;
                    default:
                        // A whistle swirl: a soft whistle bending up and back over a little breath.
                        BandSwell(0.0, 0.55, 900, 1300, 0.9, 1.0, 0xACA4UL);
                        WhistleSwirl(0.0, 0.5, 1500, 300, 0.12);
                        break;
                }
                LowPass(9000, false);
                SfxDsp.AddRoom(b, rate, 0.25, 0.4, 5500);
                return Finish(0.08, 1.6, false, AccentPeak);
            }

            // A whistle that bends up by depth Hz and back between at and at + span, under a sin^2 swell.
            private void WhistleSwirl(double at, double span, double center, double depth, double amp)
            {
                int start = Math.Max(0, (int)Math.Round(at * rate));
                int len = Math.Min(N - start, (int)(span * rate));
                double phase = 0.0;
                for (int i = 0; i < len; i++)
                {
                    double u = (double)i / len;
                    double s = Math.Sin(Math.PI * u);
                    phase += TwoPi * (center + depth * s) / rate;
                    b[start + i] += amp * s * s * Math.Sin(phase);
                }
            }
        }
    }
}
