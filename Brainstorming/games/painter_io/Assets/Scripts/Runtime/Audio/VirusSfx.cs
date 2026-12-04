// New biome Virus (2026-12, brief U1, docs/NEW_BIOMES_AIR_VIRUS.md 6.2 and 6.5): the Virus biome's sounds, synthesized at
// startup (no audio assets), behind ISfxClipSet, on the model of FireSfx and ElectricSfx (same slots, same number of
// versions per one-shot, comparable durations and levels). Wet and organic: resonant bands sweeping down (squelches),
// gurgles (a resonant band chopped by a pulsing gate), bubble blips, bent low voices (throbs) a phone speaker still plays.
//   Exit        squelch   a small squelch: a wet resonant tear, a collapsing blip and a short bent knock (4 versions)
//   Return      gulp      a gulp: a buzzy voice falling through a closing formant, then a bloop (3 versions)
//   Fill        bubbling  the cells multiply: bubbles that divide into pairs, ever denser and higher, over a wet swell;
//                         3 size tiers (0 medium 0.70 s, 1 small 0.50 s, 2 large 1.0 s, denser and deeper)
//   Cut         snap      a wet snap: a sharp click, a fast wet tear, a bent knock and droplets (3 versions)
//   TensionLoop throb     seamless 2 s loop: a heartbeat throb (eight pulses, lub dub: 4 per second at pitch 1) of a bent
//                         low voice with a wet band and spread blips; Sfx raises its pitch as the spark closes in
//   Caught      splat     a splat burst: a wet blast closing down, a heavy bent drop and a spray of droplets (3 versions)
//   LoopLost    wither    contract 24: the cell deflates (a slowing, falling gurgle, a sagging tone, sinking bubbles) (2)
//   Ambient     bed       seamless 4 s loop: a low bubbling murk with a slow heartbeat throb (two beats per loop)
//   Grow        bud       the optional Grow slot: a soft wet swell with a few small rising blips (3 versions)
//   accents     6 rare one-shots over the bed (a blip, a gurgle, a double blip, a deep slow gurgle, a wet pop, a rising
//               burble), which Sfx plays every 5 to 10 s at a random level during a real round only.
// Every one-shot ends on an exact zero; every clip is normalized to SfxSynth.PeakTarget, except the throb loop and the
// accents, set a little lower (TensionPeak, AccentPeak) so their loudness matches the fire and electric sets. The loops
// join seamlessly (wrapped events, filters primed over one full pass, every tone a whole number of cycles per loop, the
// wrap moved by a few ms to the gentlest step). Most one-shots get a short room tail
// (SfxDsp.AddRoom). Phone speakers (feel-04): the low voices are bent by an asymmetric tanh and the loops are high-passed
// so their harmonics, the wet bands and the blips carry them above 400 Hz.
using System;
using UnityEngine;

namespace PainterIO.Runtime
{
    public class VirusSfx : IVariantSfxClipSet
    {
        /// <summary>The virus clips (index = slot of this set).</summary>
        public enum Clip
        {
            Squelch = 0,
            Gulp = 1,
            Bubbling = 2,
            Snap = 3,
            Throb = 4,
            Splat = 5,
            Wither = 6,
            Bed = 7,
            Bud = 8,   // the optional Grow slot (SfxSlot.Grow)
        }

        /// <summary>Number of Clip values (slot k is Clip k, the extra Grow slot included).</summary>
        public const int ClipCount = 9;

        /// <summary>Length of the seamless throb loop (eight pulses per loop, like the liquid spark loop's pulses).</summary>
        public const double TensionLoopSeconds = 2.0;

        /// <summary>Number of pulses of the throb loop (4 per second at pitch 1, strong and weak like a heartbeat).</summary>
        public const int TensionPulses = 8;

        /// <summary>Length of the seamless bed loop (every tone a multiple of 0.25 Hz).</summary>
        public const double AmbientLoopSeconds = 4.0;

        /// <summary>Number of ambience accents (GenerateAccent).</summary>
        public const int AccentCount = 6;

        private static readonly double[] Durations =
        {
            0.18,                 // Squelch
            0.40,                 // Gulp
            0.70,                 // Bubbling (VirusTheme fill about 0.50 s plus a tail; tier 0)
            0.26,                 // Snap
            TensionLoopSeconds,   // Throb
            0.75,                 // Splat
            0.66,                 // Wither
            AmbientLoopSeconds,   // Bed
            0.58,                 // Bud
        };

        private static readonly int[] Variants = { 4, 3, 3, 3, 1, 3, 2, 1, 3 };

        /// <summary>Peak of the throb loop (a steady loop: 1.5 dB under the one-shots, as loud as the fire fuse hiss).</summary>
        private const float TensionPeak = 0.75f;

        /// <summary>Peak of the accents (clean blips are louder than fire crackles at the same peak).</summary>
        public const float AccentPeak = 0.65f;

        /// <summary>Durations of the Bubbling size tiers (0 medium, 1 small, 2 large).</summary>
        private static readonly double[] BubblingTierSeconds = { 0.70, 0.50, 1.0 };

        private static readonly double[] AccentDurations = { 0.30, 0.55, 0.35, 0.65, 0.30, 0.50 };

        public BiomeId Biome => BiomeId.Virus;

        public AudioClip Exit { get; private set; }
        public AudioClip Return { get; private set; }
        public AudioClip Fill { get; private set; }
        public AudioClip Cut { get; private set; }
        public AudioClip TensionLoop { get; private set; }
        public AudioClip Caught { get; private set; }
        public AudioClip LoopLost { get; private set; }
        public AudioClip Ambient { get; private set; }
        public AudioClip Grow { get; private set; }

        public float AccentMinSeconds => 5f;
        public float AccentMaxSeconds => 10f;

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
            var samples = new SfxClipSamples(BiomeId.Virus, rate);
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

        /// <summary>Main thread: the AudioClip "pio_virus_&lt;Clip&gt;" of one slot.</summary>
        public void BuildSlot(SfxClipSamples samples, SfxSlot slot)
        {
            if (samples == null) return;
            AudioClip clip = samples.MakeClip(slot, "pio_virus_" + (Clip)(int)slot);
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
            s.Fill(ClipCount, k => Variants[k], (k, v) => Generate((Clip)k, rate, v), k => "virus " + (Clip)k);
            for (int a = 0; a < AccentCount; a++)
            {
                try
                {
                    s.AddAccent(GenerateAccent(a, rate));
                }
                catch (Exception e)
                {
                    s.AddError("virus accent " + a + ": " + e.Message);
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

        /// <summary>Exact sample count of one version of a clip (only the Bubbling tiers differ).</summary>
        public static int SampleCount(Clip c, int sampleRate, int version)
        {
            double d = c == Clip.Bubbling && version > 0 && version < BubblingTierSeconds.Length ? BubblingTierSeconds[version] : Durations[(int)c];
            return (int)Math.Round(d * sampleRate);
        }

        /// <summary>Versions of a clip, version 0 included.</summary>
        public static int VariantCount(Clip c)
        {
            return Variants[(int)c];
        }

        /// <summary>True for the clips played with loop = true (the throb and the bed).</summary>
        public static bool IsLoop(Clip c)
        {
            return c == Clip.Throb || c == Clip.Bed;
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
                case Clip.Squelch: return s.Squelch();
                case Clip.Gulp: return s.Gulp();
                case Clip.Bubbling: return s.Bubbling(version);
                case Clip.Snap: return s.Snap();
                case Clip.Throb: return s.Throb();
                case Clip.Splat: return s.Splat();
                case Clip.Wither: return s.Wither();
                case Clip.Bed: return s.Bed();
                case Clip.Bud: return s.Bud();
                default: throw new ArgumentOutOfRangeException(nameof(c), c, "unknown virus clip");
            }
        }

        /// <summary>One of the AccentCount ambience accents (a one-shot; deterministic; thread-safe).</summary>
        public static float[] GenerateAccent(int index, int sampleRate)
        {
            if (sampleRate < 8000) throw new ArgumentOutOfRangeException(nameof(sampleRate), sampleRate, "sample rate too low");
            if (index < 0 || index >= AccentCount) throw new ArgumentOutOfRangeException(nameof(index), index, "unknown virus accent");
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

            // A small squelch: a wet tear (a resonant band falling fast from 2.2 kHz to 700 Hz), a blip that collapses
            // downward, a short bent knock and two ticks.
            public float[] Squelch()
            {
                double p = v.Pitch;
                SweptBand(0.0, 2200 * p, 700 * p, v.Vary(0.05, 0.25, 1), 3.5, 0.002, 0.03, 1.3, v.Seed(0x51E1UL));
                Bubble(0.004, v.Vary(900.0, 0.1, 2) * p, 0.6, 0.02, -0.35);
                DrivenVoice(0.0, 220 * p, 130 * p, 0.04, 0.002, 0.03, 0.3, 2.5, 0.2);
                Ticks(0.0, 0.03, 2, v.Seed(0x51E2UL), 0.3, 1800, 1.3);
                LowPass(6500, false);
                SfxDsp.AddRoom(b, rate, 0.14, 0.2, 4000);
                return Finish(0.04, 1.8, false);
            }

            // A gulp: a buzzy voice falling from 210 to 120 Hz through a formant closing from 1.3 kHz to 450 Hz (the
            // throat), wet noise in the same formant, then the bloop of the swallow and a smaller one after it.
            public float[] Gulp()
            {
                double p = v.Pitch;
                var noise = new SfxNoise(v.Seed(0x6A1BUL));
                var formant = new SfxSvf();
                var wet = new SfxSvf();
                double phase = 0.0;
                double close = v.Vary(0.07, 0.2, 1);
                for (int i = 0; i < N; i++)
                {
                    double t = T(i);
                    double f0 = (120.0 + 90.0 * Math.Exp(-t / 0.04)) * p;
                    phase += TwoPi * f0 / rate;
                    double buzz = Math.Tanh(3.0 * Math.Sin(phase));
                    double fc = (450.0 + 850.0 * Math.Exp(-t / close)) * p;
                    formant.Process(buzz, fc, 2.5, rate, out _, out double bp, out _);
                    wet.Process(noise.Next(), fc * 1.3, 3.0, rate, out _, out double bp2, out _);
                    double env = Env(t, 0.01, 0.09);
                    b[i] += env * (1.2 * bp + 0.5 * bp2);
                }
                Bubble(v.Vary(0.13, 0.15, 2), 520 * p, 0.55, 0.035, 0.8);
                Bubble(v.Vary(0.2, 0.15, 3), 780 * p, 0.3, 0.025, 0.7);
                Ticks(0.0, 0.04, 2, v.Seed(0x6A1CUL), 0.25, 1600, 1.2);
                LowPass(5000, false);
                SfxDsp.AddRoom(b, rate, 0.15, 0.25, 3500);
                return Finish(0.1, 1.1, false);
            }

            // The cells multiply: bubbles that each divide into a pair (a twin a few ms later, a little higher), ever
            // denser and higher as the fill spreads, over a wet gurgling swell. Tier 1 (small capture) is short with 8
            // cells, tier 0 has 14, tier 2 (large) is longer and deeper with 24.
            public float[] Bubbling(int tier)
            {
                double dur = Seconds;
                double rise = dur * 0.45;
                var noise = new SfxNoise(0xB0BB1UL + (ulong)tier);
                var murk = new SfxSvf();
                var wet = new SfxSvf();
                var deep = new SfxSvf();
                double deepAmp = tier == 2 ? 0.35 : 0.0;
                for (int i = 0; i < N; i++)
                {
                    double t = T(i);
                    double x = noise.Next();
                    double gurgle = 0.7 + 0.3 * Math.Sin(TwoPi * 7.0 * t);
                    murk.Process(x, 560.0, 1.2, rate, out _, out double bp, out _);
                    wet.Process(x, 1150.0, 2.0, rate, out _, out double bp2, out _);
                    deep.Process(x, 330.0, 1.0, rate, out _, out double bp3, out _);
                    double env = Swell(t, rise, dur);
                    b[i] += env * gurgle * (0.5 * bp + 0.35 * bp2 + deepAmp * bp3);
                }
                int cells = tier == 1 ? 8 : tier == 2 ? 24 : 14;
                var rnd = new SfxNoise(0xCE11UL + (ulong)tier);
                double span = dur * 0.78;
                for (int k = 0; k < cells; k++)
                {
                    double at = 0.02 + span * Math.Sqrt(rnd.Unit());
                    double grow = 1.0 + 0.4 * at / dur;
                    double f = (380.0 + 900.0 * rnd.Unit()) * grow;
                    double amp = (0.3 + 0.25 * rnd.Unit()) * (0.4 + 0.6 * Swell(at, rise, dur));
                    double decay = 0.012 + 0.022 * rnd.Unit();
                    double glide = 0.5 + 0.7 * rnd.Unit();
                    Bubble(at, f, amp, decay, glide);
                    Bubble(at + 0.012 + 0.02 * rnd.Unit(), f * 1.19, amp * 0.6, decay * 0.8, glide);
                }
                LowPass(7000, false);
                SfxDsp.AddRoom(b, rate, 0.18, 0.35, 4000);
                return Finish(0.1, 1.2, false);
            }

            // A wet snap: a sharp click, a wet tear falling fast from 3 kHz to 900 Hz, a short bent knock and three
            // droplets.
            public float[] Snap()
            {
                double p = v.Pitch;
                Click(0.0, 1.0, 0.003, v.Seed(0x5A40UL), 2000);
                SweptBand(0.0, 3000 * p, 900 * p, 0.03, 4.0, 0.001, 0.03, 1.4, v.Seed(0x5A41UL));
                DrivenVoice(0.0, 300 * p, 160 * p, 0.03, 0.001, 0.025, 0.3, 2.5, 0.2);
                Bubble(v.Vary(0.03, 0.3, 1), 1400 * p, 0.45, 0.012, 0.9);
                Bubble(v.Vary(0.06, 0.3, 2), 1900 * p, 0.35, 0.01, 0.9);
                Bubble(v.Vary(0.1, 0.3, 3), 1150 * p, 0.3, 0.012, 0.8);
                LowPass(9000, false);
                SfxDsp.AddRoom(b, rate, 0.15, 0.25);
                return Finish(0.06, 2.2, false);
            }

            // Seamless throb, 2 s: a heartbeat of eight pulses (lub strong, dub weak), each a low voice falling from 140 to
            // 95 Hz, bent by an asymmetric tanh (its harmonics carry it on a phone), a wet band swelling with each pulse
            // and ten blips spread evenly with jitter (5 per second). The voices and blips are written modulo the buffer.
            public float[] Throb()
            {
                int period = N / TensionPulses;
                double periodSeconds = (double)period / rate;
                var throb = new double[N];
                for (int k = 0; k < TensionPulses; k++) WrapVoice(throb, k * periodSeconds, 140, 95, 0.06, 0.006, 0.07, k % 2 == 0 ? 1.0 : 0.7);
                Bend(throb, 2.5, 0.2);
                double[] white = White(0x7480BUL);
                double[] wet = LoopBand(white, 650.0, 2.0, false);
                double[] slime = LoopBand(white, 1300.0, 3.0, false);
                for (int i = 0; i < N; i++)
                {
                    int k = (i / period) % TensionPulses;
                    double accent = k % 2 == 0 ? 1.0 : 0.7;
                    double since = (double)(i % period) / rate;
                    double level = 0.2 + 0.8 * accent * Env(since, 0.008, 0.09);
                    b[i] = 0.8 * throb[i] + level * (0.45 * wet[i] + 0.25 * slime[i]);
                }
                var rnd = new SfxNoise(0xB11BUL);
                const int blips = 10;
                double loop = Seconds;
                for (int c = 0; c < blips; c++)
                {
                    double at = (c + 0.2 + 0.6 * rnd.Unit()) / blips * loop;
                    Bubble(at, 600.0 + 800.0 * rnd.Unit(), 0.3 + 0.2 * rnd.Unit(), 0.012 + 0.013 * rnd.Unit(), 0.6 + 0.4 * rnd.Unit(), wrap: true);
                }
                HighPass(240, true);
                LowPass(6000, true);
                RotateToGentlestJoin(0.005);
                return Finish(0.0, 1.6, true, TensionPeak);
            }

            // Caught: a splat burst. A wet blast closing down, a resonant wet band falling, a heavy bent drop, a spray of
            // droplets (some rising, some collapsing) falling off, ticks and a room.
            public float[] Splat()
            {
                double p = v.Pitch;
                var noise = new SfxNoise(v.Seed(0x5B1A7UL));
                var low = new SfxSvf();
                for (int i = 0; i < N; i++)
                {
                    double t = T(i);
                    double fc = (700.0 + 5000.0 * Math.Exp(-t / 0.05)) * p;
                    low.Process(noise.Next(), fc, 0.85, rate, out double lp, out _, out _);
                    b[i] += 1.1 * lp * Env(t, 0.002, 0.1);
                }
                SweptBand(0.0, 1800 * p, 500 * p, 0.15, 3.0, 0.003, 0.12, 0.9, v.Seed(0x5B1A8UL));
                DrivenVoice(0.0, 160 * p, 60 * p, 0.15, 0.003, 0.16, 0.6, 2.5, 0.2);
                var rnd = new SfxNoise(v.Seed(0x5B1A9UL));
                for (int k = 0; k < 16; k++)
                {
                    double at = 0.03 + 0.5 * rnd.Unit() * rnd.Unit() + 0.02 * k / 16.0;
                    double f = (500.0 + 1300.0 * rnd.Unit()) * p;
                    double glide = rnd.Unit() < 0.35 ? -0.3 : 0.4 + 0.6 * rnd.Unit();
                    Bubble(at, f, (0.15 + 0.35 * rnd.Unit()) * Math.Exp(-at / 0.3), 0.01 + 0.02 * rnd.Unit(), glide);
                }
                Ticks(0.0, 0.1, 5, v.Seed(0x5B1AAUL), 0.4, 2400, 1.2);
                LowPass(8000, false);
                SfxDsp.AddRoom(b, rate, 0.24, 0.55, 4000);
                return Finish(0.16, 1.5, false);
            }

            // Loop lost: the cell deflates. A gurgle falling from 1.4 kHz to 380 Hz whose bubbling slows down, a sagging
            // tone with its octave, and three bubbles sinking lower and softer.
            public float[] Wither()
            {
                double p = v.Pitch;
                Gurgle(0.0, Seconds * 0.95, 1400 * p, 380 * p, 18.0, 5.0, 3.0, 1.2, v.Seed(0x3171EUL));
                Voice(0.0, 320 * p, 170 * p, 0.35, 0.01, 0.15, 0.35, 2.0, 0.3, 0.5);
                Bubble(0.05, 700 * p, 0.4, 0.03, 0.5);
                Bubble(0.17, 560 * p, 0.3, 0.03, 0.4);
                Bubble(0.33, 430 * p, 0.22, 0.035, 0.3);
                LowPass(6000, false);
                SfxDsp.AddRoom(b, rate, 0.18, 0.35);
                return Finish(0.14, 0.8, false);
            }

            // The bed, seamless 4 s: a murky wet band (600 Hz and a wetter 950 Hz band, where a phone plays them) gently
            // gurgling, a slow heartbeat throb (two lub dub beats per loop) of a soft 110 Hz tone carried by its 220 to
            // 550 Hz partials, and twelve soft, dull bubbles spread over the loop. Every tone is periodic over the loop.
            public float[] Bed()
            {
                double len = AmbientLoopSeconds;
                double[] white = White(0xBEDB0UL);
                double[] murk = LoopBand(white, 600.0, 0.9, true);
                double[] wet = LoopBand(white, 950.0, 1.5, false);
                double[] harm = { 110.0, 220.0, 330.0, 440.0, 550.0 };
                double[] amp = { 0.2, 0.5, 0.45, 0.3, 0.18 };
                double[] ph = { 0.0, 1.7, 3.9, 0.8, 2.6 };
                double[] beats = { 0.0, 0.3, len * 0.5, len * 0.5 + 0.3 };
                double[] beatAmp = { 1.0, 0.6, 1.0, 0.6 };
                for (int i = 0; i < N; i++)
                {
                    double t = T(i);
                    double gurgle = 0.8 + 0.2 * Math.Sin(TwoPi * 5.0 * t / len + 0.7);
                    double beat = 0.0;
                    for (int j = 0; j < beats.Length; j++)
                    {
                        double dt = t - beats[j];
                        if (dt < 0.0) dt += len;
                        beat += beatAmp[j] * Env(dt, 0.04, 0.13);
                    }
                    double tone = 0.0;
                    for (int k = 0; k < harm.Length; k++) tone += amp[k] * Math.Sin(TwoPi * harm[k] * t + ph[k]);
                    b[i] = 0.55 * murk[i] * gurgle + 0.4 * wet[i] * gurgle + 0.45 * tone * beat;
                }
                var rnd = new SfxNoise(0xBEDB1UL);
                const int bubbles = 12;
                for (int c = 0; c < bubbles; c++)
                {
                    double at = (c + 0.2 + 0.6 * rnd.Unit()) / bubbles * len;
                    Bubble(at, 380.0 + 450.0 * rnd.Unit(), 0.14 + 0.1 * rnd.Unit(), 0.02 + 0.02 * rnd.Unit(), 0.6, wrap: true);
                }
                LowPass(2800, true);
                RotateToGentlestJoin(0.005);
                return Finish(0.0, 0.0, true);
            }

            // Bud (the optional Grow slot): the tissue buds outward over new ground. A soft wet swell rising from 600 Hz
            // to 1.2 kHz and five small blips climbing, no knock (it plays at -18 dB under the game).
            public float[] Bud()
            {
                double p = v.Pitch;
                double dur = Seconds;
                var noise = new SfxNoise(v.Seed(0xB0D0UL));
                var band = new SfxSvf();
                for (int i = 0; i < N; i++)
                {
                    double t = T(i);
                    band.Process(noise.Next(), 600.0 * p * Math.Pow(2.0, Math.Min(1.0, t / 0.45)), 1.5, rate, out _, out double bp, out _);
                    b[i] += 0.7 * bp * Swell(t, 0.22, dur);
                }
                for (int k = 0; k < 5; k++)
                {
                    double at = v.Vary(0.06 + 0.085 * k, 0.15, k + 1);
                    Bubble(at, (600.0 + 160.0 * k) * p, (0.3 + 0.03 * k) * (0.4 + 0.6 * Swell(at, 0.22, dur)), 0.018, 0.7);
                }
                LowPass(6500, false);
                return Finish(0.08, 0.9, false);
            }

            // The rare ambience accents (Sfx plays one every 5 to 10 s over the bed, during a real round only).
            public float[] Accent(int index)
            {
                switch (index)
                {
                    case 0:
                        // A blip.
                        Bubble(0.005, 760, 1.0, 0.03, 0.8);
                        Bubble(0.006, 1670, 0.2, 0.015, 0.6);
                        break;
                    case 1:
                        // A gurgle: a chopped wet band and four blips in it.
                        Gurgle(0.0, 0.45, 950, 800, 14.0, 12.0, 3.0, 1.0, 0xACB0UL);
                        Bubble(0.06, 560, 0.45, 0.02, 0.7);
                        Bubble(0.14, 720, 0.4, 0.02, 0.7);
                        Bubble(0.22, 640, 0.35, 0.02, 0.7);
                        Bubble(0.31, 860, 0.3, 0.018, 0.7);
                        break;
                    case 2:
                        // A double blip.
                        Bubble(0.005, 650, 0.9, 0.025, 0.8);
                        Bubble(0.105, 880, 0.75, 0.022, 0.8);
                        break;
                    case 3:
                        // A deep slow gurgle: a falling, slowing gurgle over a soft bent knock, three bubbles.
                        Gurgle(0.0, 0.6, 1100, 420, 12.0, 6.0, 3.0, 1.1, 0xACB1UL);
                        DrivenVoice(0.0, 150, 90, 0.1, 0.01, 0.08, 0.25, 2.5, 0.2);
                        Bubble(0.12, 600, 0.35, 0.03, 0.5);
                        Bubble(0.27, 500, 0.3, 0.03, 0.5);
                        Bubble(0.42, 420, 0.25, 0.035, 0.4);
                        break;
                    case 4:
                        // A wet pop: a short squelch.
                        SweptBand(0.0, 2000, 700, 0.05, 3.5, 0.002, 0.03, 1.2, 0xACB2UL);
                        Bubble(0.004, 820, 0.6, 0.02, -0.3);
                        break;
                    default:
                        // A rising burble: six blips quickening and climbing.
                        double at = 0.005;
                        for (int k = 0; k < 6; k++)
                        {
                            Bubble(at, 500.0 * Math.Pow(1.17, k), 0.75 - 0.06 * k, 0.018, 0.7);
                            at += 0.085 - 0.01 * k;
                        }
                        break;
                }
                LowPass(7500, false);
                SfxDsp.AddRoom(b, rate, 0.24, 0.4, 4000);
                return Finish(0.08, 1.6, false, AccentPeak);
            }

            // A plain sine voice gliding from fStart to fEnd written modulo the buffer (loops), into target.
            private void WrapVoice(double[] target, double startSeconds, double fStart, double fEnd, double glideSeconds,
                                   double attack, double decay, double amp)
            {
                int n = target.Length;
                int start = (int)Math.Round(startSeconds * rate);
                int length = Math.Min(n, (int)Math.Ceiling((attack + decay * 9.0) * rate));
                double tau = Math.Max(glideSeconds / 3.0, 1e-5);
                double phase = 0.0;
                for (int i = 0; i < length; i++)
                {
                    double t = (double)i / rate;
                    double f = fEnd + (fStart - fEnd) * Math.Exp(-t / tau);
                    phase += TwoPi * f / rate;
                    target[(start + i) % n] += amp * Env(t, attack, decay) * Math.Sin(phase);
                }
            }
        }
    }
}
