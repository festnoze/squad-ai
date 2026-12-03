// Owned by ELEC (wave B-2, phase 2), reworked in the audio rework (phase 2). Contract 25.4 sounds of the Électricité biome,
// synthesized at startup (no audio assets, deterministic, pure C# DSP in doubles like SfxSynth):
//   Exit        a short spark tick and a buzzy blip (4 versions)
//   Return      a power "thunk" with a contact click and bright sparks (3 versions)
//   Fill        a crackle burst over a rising zap and a 120 Hz buzz swell; 3 size tiers (0 medium 0.55 s with 22
//               crackles, 1 small 0.4 s with 11, 2 large 0.8 s with 36 and a power-up tone); it had 95 crackles
//   Cut         a zap: a fast buzzy sweep down with a white snap at the impact (3 versions)
//   TensionLoop a seamless 2 s rising buzz: a mellow 110 Hz tone, eight pulses (4 per second at pitch 1, Sfx raises the
//               pitch as SparkCatchEta drops) and 7 crackles per second (it had 52 per second over a harsh saw)
//   Caught      the discharge: a noise burst closing down, a heavy buzzy drop and a crackle tail (3 versions)
//   LoopLost    contract 24: the dead wire fizzles out (2 versions)
//   Ambient     a seamless 4 s bed: a soft, breathing transformer hum (its 240 to 960 Hz partials, which a phone plays),
//               with NO crackle in it any more
//   Grow        wave D-2 (Clip.Creep): a soft crawl of a few crackles over a faint buzz (3 versions)
//   accents     6 rare one-shots over the bed (a short arc, relay ticks, a transformer surge, a spark fizz, a falling zap,
//               a double zap), which Sfx plays every 6 to 13 s at a random level during a real round only.
// Buzzy tones are soft-clipped sines and band-limited harmonic stacks (no aliasing), crackles are short band-passed
// noise impulses. Every one-shot fades in and out to an exact zero and is normalized to SfxSynth.PeakTarget; the loops
// (tension, ambience) only contain components periodic over their length, so they join seamlessly. Most one-shots get a
// short room tail (SfxDsp.AddRoom).
// Wave C (audio package): Synthesize / BuildSlot of ISplitSfxClipSet (worker-thread synthesis, robust-03), and feel-04: the
// return thunk is driven hard with a 2 kHz contact click, and the ambience is a 120 Hz buzz with 240 to 960 Hz partials,
// so a phone speaker plays them (at most 4 dB lost for a one-shot, 6 dB for a loop).
using System;
using UnityEngine;

namespace PainterIO.Runtime
{
    public class ElectricSfx : LiquidSfx
    {
        /// <summary>The clips of the electric set (ElectricSfx.Synthesize).</summary>
        public enum Clip { Exit = 0, Return = 1, Fill = 2, Cut = 3, TensionLoop = 4, Caught = 5, LoopLost = 6, Ambient = 7, Creep = 8 }

        /// <summary>Length of the seamless tension loop (every tonal component is a multiple of 0.5 Hz).</summary>
        public const double TensionLoopSeconds = 2.0;

        /// <summary>Length of the seamless ambience loop (every component is a multiple of 0.25 Hz).</summary>
        public const double AmbientLoopSeconds = 4.0;

        /// <summary>Peak of the ambience loop (softer than the one-shots; Sfx also plays it at a low bed volume).</summary>
        public const float AmbientPeak = 0.6f;

        /// <summary>Number of ambience accents (SynthesizeAccent).</summary>
        public const int AccentCount = 6;

        private static readonly double[] Durations = { 0.16, 0.36, 0.55, 0.26, TensionLoopSeconds, 0.75, 0.66, AmbientLoopSeconds, 0.56 };

        private static readonly int[] Variants = { 4, 3, 3, 3, 1, 3, 2, 1, 3 };

        /// <summary>Durations of the Fill size tiers (0 medium, 1 small, 2 large).</summary>
        private static readonly double[] FillTierSeconds = { 0.55, 0.40, 0.80 };

        private static readonly double[] AccentDurations = { 0.30, 0.30, 0.70, 0.45, 0.35, 0.45 };

        private const double TwoPi = 2.0 * Math.PI;

        public override BiomeId Biome => BiomeId.Electric;

        public override float AccentMinSeconds => 6f;
        public override float AccentMaxSeconds => 13f;

        /// <summary>
        /// The samples of the nine electric clips (the eight base slots and Grow; pure C#, thread-safe; slot k is Clip
        /// k). LiquidSfx.Build makes the clips from them (a clip that fails stays null and is logged; the others still play).
        /// </summary>
        public override SfxClipSamples Synthesize(int sampleRate)
        {
            int rate = sampleRate > 8000 ? sampleRate : SfxSynth.SampleRate;
            var samples = new SfxClipSamples(BiomeId.Electric, rate);
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            for (int k = 0; k < SfxClipSamples.AllSlotCount; k++)
            {
                try
                {
                    samples.Set((SfxSlot)k, Synthesize((Clip)k, rate));
                }
                catch (Exception e)
                {
                    samples.SetError((SfxSlot)k, e.ToString());
                }
            }
            samples.SynthMilliseconds = watch.ElapsedMilliseconds;
            return samples;
        }

        /// <summary>Main thread: the AudioClip "pio_electric_&lt;Clip&gt;" of one slot.</summary>
        public override void BuildSlot(SfxClipSamples samples, SfxSlot slot)
        {
            if (samples == null) return;
            Assign(slot, samples.MakeClip(slot, "pio_electric_" + (Clip)(int)slot));
        }

        /// <summary>Versions of a slot (slot k is Clip k).</summary>
        public override int VersionCount(SfxSlot slot)
        {
            int k = (int)slot;
            return k >= 0 && k < Variants.Length ? Variants[k] : 1;
        }

        /// <summary>The extra versions of every slot and the six accents (pure C#, thread-safe).</summary>
        public override SfxVariantSamples SynthesizeVariants(int sampleRate)
        {
            int rate = sampleRate > 8000 ? sampleRate : SfxSynth.SampleRate;
            var s = new SfxVariantSamples(rate);
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            s.Fill(Variants.Length, k => Variants[k], (k, v) => Synthesize((Clip)k, rate, v), k => "electric " + (Clip)k);
            for (int a = 0; a < AccentCount; a++)
            {
                try
                {
                    s.AddAccent(SynthesizeAccent(a, rate));
                }
                catch (Exception e)
                {
                    s.AddError("electric accent " + a + ": " + e.Message);
                }
            }
            s.SynthMilliseconds = watch.ElapsedMilliseconds;
            return s;
        }

        /// <summary>Duration of a clip in seconds (version 0).</summary>
        public static double DurationOf(Clip clip)
        {
            return Durations[(int)clip];
        }

        /// <summary>Versions of a clip, version 0 included.</summary>
        public static int VariantCount(Clip clip)
        {
            return Variants[(int)clip];
        }

        /// <summary>True for the clips played with loop = true.</summary>
        public static bool IsLoop(Clip clip)
        {
            return clip == Clip.TensionLoop || clip == Clip.Ambient;
        }

        /// <summary>Synthesizes one clip (deterministic: the same samples on every call and platform).</summary>
        public static float[] Synthesize(Clip clip, int sampleRate)
        {
            return Synthesize(clip, sampleRate, 0);
        }

        /// <summary>Synthesizes one version of a clip (0 is the slot clip; deterministic; thread-safe).</summary>
        public static float[] Synthesize(Clip clip, int sampleRate, int version)
        {
            if (version < 0 || version >= VariantCount(clip)) throw new ArgumentOutOfRangeException(nameof(version), version, clip + " has " + VariantCount(clip) + " versions");
            int rate = sampleRate > 8000 ? sampleRate : SfxSynth.SampleRate;
            double seconds = clip == Clip.Fill && version > 0 && version < FillTierSeconds.Length ? FillTierSeconds[version] : Durations[(int)clip];
            var b = new double[(int)Math.Round(seconds * rate)];
            var s = new Synth(rate, new SfxVar(version));
            switch (clip)
            {
                case Clip.Exit: return s.ExitTick(b);
                case Clip.Return: return s.ReturnThunk(b);
                case Clip.Fill: return s.FillCrackle(b, version);
                case Clip.Cut: return s.CutZap(b);
                case Clip.TensionLoop: return s.TensionBuzz(b);
                case Clip.Caught: return s.CaughtDischarge(b);
                case Clip.LoopLost: return s.LoopLostFizzle(b);
                case Clip.Ambient: return s.AmbientBed(b);
                case Clip.Creep: return s.GrowCreep(b);
                default: throw new ArgumentOutOfRangeException(nameof(clip), clip, "unknown clip");
            }
        }

        /// <summary>One of the AccentCount ambience accents (a one-shot; deterministic; thread-safe).</summary>
        public static float[] SynthesizeAccent(int index, int sampleRate)
        {
            if (index < 0 || index >= AccentCount) throw new ArgumentOutOfRangeException(nameof(index), index, "unknown electric accent");
            int rate = sampleRate > 8000 ? sampleRate : SfxSynth.SampleRate;
            var b = new double[(int)Math.Round(AccentDurations[index] * rate)];
            return new Synth(rate, new SfxVar(index)).Accent(b, index);
        }

        // ------------------------------------------------------------------------------------------------------------

        /// <summary>The DSP of the electric clips at one sample rate.</summary>
        private sealed class Synth
        {
            private readonly int rate;
            private readonly SfxVar v;

            public Synth(int sampleRate, SfxVar variant)
            {
                rate = sampleRate;
                v = variant;
            }

            // Exit: a short spark tick and a buzzy blip that jumps up (the orb leaves the field).
            public float[] ExitTick(double[] b)
            {
                double p = v.Pitch;
                AddBuzz(b, 0.0, 520 * p, 1500 * p, 0.04, 0.0008, 0.03, 0.8, 2.5);
                AddBuzz(b, 0.0, 180 * p, 240 * p, 0.02, 0.001, 0.02, 0.3, 1.2);
                AddCrackle(b, 0.0, 0.004, 1, v.Seed(0xE7171UL), 0.5, 5200, 2.0);
                LowPass(b, 7500, false);
                SfxDsp.AddRoom(b, rate, 0.16, 0.2, 5000);
                return Finish(b, 0.04, 0.8, false, SfxSynth.PeakTarget);
            }

            // Return: a power connect, a low thunk with a short buzzy rise and bright sparks. Feel-04: the thunk is driven
            // hard (odd harmonics up to about 1 kHz) and a 2 kHz click marks the contact, so a phone speaker plays it;
            // the 4 to 6 kHz sparks keep it distinct from the fire fwump.
            public float[] ReturnThunk(double[] b)
            {
                double p = v.Pitch;
                AddBuzz(b, 0.0, 150 * p, 85 * p, 0.06, 0.002, 0.075, 0.55, 3.0);
                AddBuzz(b, 0.01, 380 * p, 820 * p, 0.05, 0.002, 0.05, 0.7, 3.0);
                AddCrackle(b, 0.0, 0.08, 9, v.Seed(0x2E7UL), 0.6, 4800, 1.6);
                AddCrackle(b, 0.0, 0.03, 3, v.Seed(0x2E8UL), 0.45, 2200, 1.4);
                LowPass(b, 8000, false);
                SfxDsp.AddRoom(b, rate, 0.14, 0.22, 6000);
                return Finish(b, 0.08, 1.2, false, SfxSynth.PeakTarget);
            }

            // Fill: a crackle burst thinning out over a bright zap rising with the discharge and a short 120 Hz buzz swell.
            // Tier 1 (small capture) is short and sparse, tier 2 (large) is longer, denser and adds a power-up tone.
            public float[] FillCrackle(double[] b, int tier)
            {
                int n = b.Length;
                double dur = (double)n / rate;
                double span = dur * 0.6;
                int many = tier == 1 ? 8 : tier == 2 ? 26 : 16;
                int bright = tier == 1 ? 3 : tier == 2 ? 10 : 6;
                AddCrackle(b, 0.0, span, many, 0xF111EUL + (ulong)tier, 1.0, 3800, 1.4);
                AddCrackle(b, 0.02, span * 0.75, bright, 0xF1A2EUL + (ulong)tier, 0.6, 7200, 2.2);
                double phase = 0.0, phaseB = 0.0, phaseC = 0.0;
                double swellEnd = Math.Min(dur, dur * 0.75);
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / rate;
                    double env = Swell(t, 0.06, swellEnd);
                    double f = 300.0 * Math.Pow(1300.0 / 300.0, Math.Min(1.0, t / (dur * 0.5)));
                    phase += TwoPi * f / rate;
                    phaseB += TwoPi * 120.0 / rate;
                    double zap = Math.Tanh(3.0 * Math.Sin(phase)) * 0.18;
                    double buzz = Harmonics(phaseB, 8) * 0.22;
                    double power = 0.0;
                    if (tier == 2)
                    {
                        phaseC += TwoPi * (440.0 + 440.0 * Math.Min(1.0, t / (dur * 0.7))) / rate;
                        power = 0.16 * Math.Sin(phaseC) * Swell(t, dur * 0.5, dur);
                    }
                    b[i] += env * (zap + buzz) + power;
                }
                LowPass(b, 8000, false);
                SfxDsp.AddRoom(b, rate, 0.16, 0.3, 5000);
                return Finish(b, 0.1, 2.0, false, SfxSynth.PeakTarget);
            }

            // Cut: a zap, a fast buzzy sweep down with a white snap at the impact.
            public float[] CutZap(double[] b)
            {
                int n = b.Length;
                double p = v.Pitch;
                var noise = new Noise(v.Seed(0xC0751UL));
                var high = new Svf();
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / rate;
                    high.Process(noise.Next(), 3000, 0.7, rate, out _, out _, out double hp);
                    b[i] += 0.8 * hp * Math.Exp(-t / 0.006);
                }
                AddBuzz(b, 0.0, 3200 * p, 240 * p, 0.07, 0.0005, 0.055, 1.0, 3.5);
                AddBuzz(b, 0.0, 1600 * p, 160 * p, 0.09, 0.0008, 0.07, 0.4, 2.0);
                AddCrackle(b, 0.01, 0.12, 6, v.Seed(0xC07AUL), 0.4, 5000, 2.0);
                LowPass(b, 10000, false);
                SfxDsp.AddRoom(b, rate, 0.15, 0.25);
                return Finish(b, 0.06, 1.6, false, SfxSynth.PeakTarget);
            }

            // Tension loop, 2 s: a mellow 110 Hz tone (harmonics falling as 1/k^1.5, softer than a saw), a quiet 880 Hz
            // whine, eight pulses (strong, weak: 4 per second at pitch 1, like the liquid loop) and 14 crackles spread
            // evenly with jitter (7 per second). Seamless.
            public float[] TensionBuzz(double[] b)
            {
                int n = b.Length;
                const int pulses = 8;
                int period = n / pulses;
                var crackle = new double[n];
                AddCrackleSpread(crackle, 14, 0x7E45UL, 4200, 1.5);
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / rate;
                    int k = i / period;
                    double accent = k % 2 == 0 ? 1.0 : 0.7;
                    double since = (double)(i % period) / rate;
                    double pulse = 0.45 + 0.55 * accent * Envelope(since, 0.004, 0.07);
                    double tone = Mellow(TwoPi * 110.0 * t, 10);
                    double whine = Math.Sin(TwoPi * 880.0 * t) * 0.045 + Math.Sin(TwoPi * 1762.0 * t) * 0.018;
                    double hum = Math.Sin(TwoPi * 220.0 * t) * 0.14 + Math.Sin(TwoPi * 330.0 * t) * 0.06;
                    b[i] = pulse * (0.34 * tone + hum) + whine + 0.6 * crackle[i];
                }
                // The 110 Hz fundamental only muddies a phone speaker: thin it so the loop keeps its loudness there.
                HighPass(b, 260, true);
                LowPass(b, 5000, true);
                return Finish(b, 0.0, 1.8, true, SfxSynth.PeakTarget);
            }

            // Caught: the discharge. A burst of noise closing down, a heavy buzzy drop and a crackle tail, in a room.
            public float[] CaughtDischarge(double[] b)
            {
                int n = b.Length;
                double p = v.Pitch;
                var noise = new Noise(v.Seed(0xD15CUL));
                var low = new Svf();
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / rate;
                    double fc = (400.0 + 6000.0 * Math.Exp(-t / 0.05)) * p;
                    low.Process(noise.Next(), fc, 0.9, rate, out double lp, out _, out _);
                    b[i] += 0.9 * lp * Envelope(t, 0.001, 0.08);
                }
                AddBuzz(b, 0.0, 900 * p, 55 * p, 0.18, 0.001, 0.13, 1.0, 2.8);
                AddBuzz(b, 0.0, 120 * p, 45 * p, 0.2, 0.002, 0.16, 0.6, 1.3);
                AddCrackle(b, 0.05, 0.45, 14, v.Seed(0xCA7CUL), 0.7, 4500, 1.8);
                LowPass(b, 7000, false);
                SfxDsp.AddRoom(b, rate, 0.24, 0.55, 4500);
                return Finish(b, 0.16, 1.5, false, SfxSynth.PeakTarget);
            }

            // Loop lost (contract 24): the dead wire fizzles out. Thinning, fading crackles over a soft power-down whine.
            public float[] LoopLostFizzle(double[] b)
            {
                int n = b.Length;
                double p = v.Pitch;
                double phase = 0.0;
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / rate;
                    double f = (120.0 + 620.0 * Math.Exp(-t / 0.18)) * p;
                    phase += TwoPi * f / rate;
                    double env = t < 0.03 ? 0.5 - 0.5 * Math.Cos(Math.PI * t / 0.03) : Math.Exp(-(t - 0.03) / 0.22);
                    b[i] += env * (Math.Tanh(1.8 * Math.Sin(phase)) * 0.35 + Math.Sin(2.0 * phase) * 0.08);
                }
                var thin = new double[n];
                AddCrackle(thin, 0.0, 0.5, 16, v.Seed(0xF122UL), 0.8, 5000, 2.0);
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / rate;
                    b[i] += thin[i] * Math.Exp(-t / 0.2);
                }
                LowPass(b, 6500, false);
                SfxDsp.AddRoom(b, rate, 0.18, 0.35);
                return Finish(b, 0.14, 1.8, false, SfxSynth.PeakTarget);
            }

            // The ambience bed: a soft transformer hum (120 Hz with its 240 to 960 Hz partials, feel-04: a phone speaker
            // cannot play 120 Hz but plays the partials) breathing slowly, with a faint airy hiss and no crackle. Every
            // component is periodic over the 4 s loop (120 Hz is 480 cycles), so it joins seamlessly.
            public float[] AmbientBed(double[] b)
            {
                int n = b.Length;
                double len = (double)n / rate;
                var white = new Noise(0xA3B1EUL);
                var raw = new double[n];
                for (int i = 0; i < n; i++) raw[i] = white.Next();
                var air = new double[n];
                var band = new Svf();
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < n; i++)
                    {
                        band.Process(raw[i], 2400, 1.2, rate, out _, out double bp, out _);
                        if (pass == 1) air[i] = bp;
                    }
                }
                double[] harm = { 120.0, 240.0, 360.0, 480.0, 600.0, 720.0, 840.0, 960.0 };
                double[] amp = { 0.12, 0.40, 0.45, 0.42, 0.30, 0.18, 0.11, 0.07 };
                double[] phase = { 0.0, 1.9, 4.1, 0.7, 2.8, 5.3, 1.2, 3.6 };   // spread: t = 0 is not a common zero crossing
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / rate;
                    double breathe = 0.8 + 0.15 * Math.Sin(TwoPi * t / len) + 0.05 * Math.Sin(TwoPi * 3.0 * t / len);
                    double hum = 0.0;
                    for (int k = 0; k < harm.Length; k++) hum += amp[k] * Math.Sin(TwoPi * harm[k] * t + phase[k]);
                    double hiss = air[i] * (0.03 + 0.02 * Math.Sin(TwoPi * 2.0 * t / len + 1.0));
                    b[i] = breathe * hum * 0.5 + hiss;
                }
                LowPass(b, 3000, true);
                return Finish(b, 0.0, 0.0, true, AmbientPeak);
            }

            // Grow (wave D-2, the optional Grow slot): the charge crawls outward over new ground. A swelling crawl of a few
            // small crackles over a faint 240 Hz buzz whose partials a phone plays, and a thin rising whine. Played at
            // -18 dB under the game.
            public float[] GrowCreep(double[] b)
            {
                int n = b.Length;
                double dur = (double)n / rate;
                double p = v.Pitch;
                var crackle = new double[n];
                AddCrackle(crackle, 0.03, 0.46, 14, v.Seed(0x6C3E9UL), 0.9, 3600, 1.5);
                double phase = 0.0, whine = 0.0;
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / rate;
                    double env = Swell(t, 0.22, dur);
                    phase += TwoPi * 240.0 * p / rate;
                    whine += TwoPi * (1400.0 + 500.0 * t / dur) * p / rate;
                    double buzz = Harmonics(phase, 9) * 0.22;
                    b[i] += env * (buzz + 0.07 * Math.Sin(whine)) + crackle[i] * (0.35 + 0.65 * env);
                }
                LowPass(b, 7000, false);
                return Finish(b, 0.08, 1.2, false, SfxSynth.PeakTarget);
            }

            // The rare ambience accents (Sfx plays one every 6 to 13 s over the bed, during a real round only).
            public float[] Accent(double[] b, int index)
            {
                switch (index)
                {
                    case 0:
                        // A short arc: a buzzy 2 kHz crackle burst.
                        AddBuzz(b, 0.0, 2100, 1700, 0.05, 0.001, 0.03, 0.5, 3.0);
                        AddCrackle(b, 0.0, 0.08, 8, 0xACE1UL, 0.8, 4200, 1.6);
                        break;
                    case 1:
                        // Relay ticks: two dry clicks 70 ms apart with a tiny buzz.
                        AddCrackle(b, 0.0, 0.002, 1, 0xACE2UL, 1.0, 2600, 1.2);
                        AddCrackle(b, 0.07, 0.002, 1, 0xACE3UL, 0.8, 3000, 1.2);
                        AddBuzz(b, 0.0, 480, 480, 0.001, 0.002, 0.03, 0.25, 2.0);
                        break;
                    case 2:
                        // A transformer surge: the hum swells and fades.
                        double ph = 0.0;
                        int n = b.Length;
                        for (int i = 0; i < n; i++)
                        {
                            double t = (double)i / rate;
                            ph += TwoPi * 240.0 / rate;
                            double s = Math.Sin(Math.PI * Math.Min(1.0, t / (n / (double)rate)));
                            double partials = 0.25 * Math.Sin(ph);
                            for (int k = 2; k <= 6; k++) partials += Math.Sin(k * ph) / k;
                            b[i] += s * s * partials * 0.6;
                        }
                        AddCrackle(b, 0.25, 0.1, 3, 0xACE4UL, 0.4, 3800, 1.5);
                        break;
                    case 3:
                        // A spark fizz: crackles thinning out.
                        AddCrackle(b, 0.0, 0.3, 10, 0xACE5UL, 0.9, 5000, 2.0);
                        break;
                    case 4:
                        // A falling zap.
                        AddBuzz(b, 0.0, 2400, 300, 0.12, 0.0008, 0.05, 0.8, 3.0);
                        AddCrackle(b, 0.0, 0.02, 2, 0xACE6UL, 0.6, 5200, 2.0);
                        break;
                    default:
                        // A double zap.
                        AddBuzz(b, 0.0, 1800, 600, 0.05, 0.0008, 0.025, 0.7, 3.0);
                        AddBuzz(b, 0.11, 2200, 700, 0.05, 0.0008, 0.025, 0.6, 3.0);
                        AddCrackle(b, 0.0, 0.15, 4, 0xACE7UL, 0.5, 4800, 1.8);
                        break;
                }
                LowPass(b, 8500, false);
                SfxDsp.AddRoom(b, rate, 0.24, 0.35, 5000);
                return Finish(b, 0.08, 1.4, false, SfxSynth.PeakTarget);
            }

            // ---------------------------------------------------------------------------------------------------------
            // DSP helpers.

            /// <summary>Band-limited saw of the given phase: sum of sin(k phase) / k, k = 1..count.</summary>
            private static double Harmonics(double phase, int count)
            {
                double s = 0.0;
                for (int k = 1; k <= count; k++) s += Math.Sin(k * phase) / k;
                return s * 0.6;
            }

            /// <summary>A mellower band-limited tone: sum of sin(k phase) / k^1.5, k = 1..count.</summary>
            private static double Mellow(double phase, int count)
            {
                double s = 0.0;
                for (int k = 1; k <= count; k++) s += Math.Sin(k * phase) / (k * Math.Sqrt(k));
                return s * 0.7;
            }

            private static double Envelope(double t, double attack, double decay)
            {
                if (t < 0.0) return 0.0;
                if (t < attack) return 0.5 - 0.5 * Math.Cos(Math.PI * t / attack);
                return Math.Exp(-(t - attack) / decay);
            }

            private static double Swell(double t, double rise, double duration)
            {
                if (t < 0.0) return 0.0;
                if (t < rise)
                {
                    double s = Math.Sin(0.5 * Math.PI * t / rise);
                    return s * s;
                }
                double c = Math.Cos(0.5 * Math.PI * Math.Min(1.0, (t - rise) / Math.Max(1e-6, duration - rise)));
                return c * c;
            }

            /// <summary>
            /// A buzzy voice from startSeconds: pitch glides exponentially from fStart to fEnd (95 % after glideSeconds),
            /// raised-cosine attack then exponential decay, soft-clipped sine (drive 1 = almost pure, 4 = square-ish).
            /// </summary>
            private void AddBuzz(double[] b, double startSeconds, double fStart, double fEnd, double glideSeconds,
                                 double attack, double decay, double amp, double drive)
            {
                int start = (int)Math.Round(startSeconds * rate);
                int length = Math.Min((int)Math.Ceiling((attack + decay * 9.0) * rate), b.Length - start);
                double tau = Math.Max(glideSeconds / 3.0, 1e-5);
                double norm = Math.Tanh(drive);
                double phase = 0.0;
                for (int i = 0; i < length; i++)
                {
                    double t = (double)i / rate;
                    double f = fEnd + (fStart - fEnd) * Math.Exp(-t / tau);
                    phase += TwoPi * f / rate;
                    b[start + i] += amp * Envelope(t, attack, decay) * Math.Tanh(drive * Math.Sin(phase)) / norm;
                }
            }

            /// <summary>
            /// count short band-passed noise impulses (crackles) between from and from + span seconds, denser at the
            /// start, each one a few milliseconds long, deterministic per seed.
            /// </summary>
            private void AddCrackle(double[] b, double from, double span, int count, ulong seed, double amp, double center, double q)
            {
                var rnd = new Noise(seed);
                var src = new Noise(seed ^ 0x5DEECE66DUL);
                for (int c = 0; c < count; c++)
                {
                    double u = Unit(rnd);
                    double at = from + span * u * u;
                    double a = amp * (0.4 + 0.6 * Unit(rnd)) * (1.0 - 0.6 * u);
                    double decay = 0.0006 + 0.0018 * Unit(rnd);
                    double fc = center * (0.6 + 0.8 * Unit(rnd));
                    int start = (int)(at * rate);
                    int len = (int)(decay * 9.0 * rate);
                    var band = new Svf();
                    for (int i = 0; i < len && start + i < b.Length; i++)
                    {
                        band.Process(src.Next(), fc, q, rate, out _, out double bp, out _);
                        b[start + i] += a * bp * Math.Exp(-(double)i / rate / decay) * 2.5;
                    }
                }
            }

            /// <summary>Crackles written modulo the buffer (loops), spread evenly with jitter (no clumps, no long holes).</summary>
            private void AddCrackleSpread(double[] b, int count, ulong seed, double center, double q)
            {
                int n = b.Length;
                var rnd = new Noise(seed);
                var src = new Noise(seed ^ 0x9E3779B97F4A7C15UL);
                for (int c = 0; c < count; c++)
                {
                    int start = (int)(((c + 0.2 + 0.6 * Unit(rnd)) / count) * n) % n;
                    double a = 0.45 + 0.55 * Unit(rnd);
                    double decay = 0.0008 + 0.002 * Unit(rnd);
                    double fc = center * (0.6 + 0.8 * Unit(rnd));
                    int len = Math.Min(n, (int)(decay * 9.0 * rate));
                    var band = new Svf();
                    for (int i = 0; i < len; i++)
                    {
                        band.Process(src.Next(), fc, q, rate, out _, out double bp, out _);
                        b[(start + i) % n] += a * bp * Math.Exp(-(double)i / rate / decay) * 2.5;
                    }
                }
            }

            /// <summary>12 dB/octave high-pass in place; circular primes it over one pass (loops).</summary>
            private void HighPass(double[] b, double cutoff, bool circular)
            {
                var svf = new Svf();
                if (circular)
                {
                    for (int i = 0; i < b.Length; i++) svf.Process(b[i], cutoff, 0.7071, rate, out _, out _, out _);
                }
                for (int i = 0; i < b.Length; i++)
                {
                    svf.Process(b[i], cutoff, 0.7071, rate, out _, out _, out double hp);
                    b[i] = hp;
                }
            }

            /// <summary>12 dB/octave low-pass in place; circular primes it over one pass (loops).</summary>
            private void LowPass(double[] b, double cutoff, bool circular)
            {
                var svf = new Svf();
                if (circular)
                {
                    for (int i = 0; i < b.Length; i++) svf.Process(b[i], cutoff, 0.7071, rate, out _, out _, out _);
                }
                for (int i = 0; i < b.Length; i++)
                {
                    svf.Process(b[i], cutoff, 0.7071, rate, out double lp, out _, out _);
                    b[i] = lp;
                }
            }

            /// <summary>
            /// One-shots: 0.8 ms raised-cosine fade in and a raised-cosine fade out ending on an exact zero. Then optional
            /// tanh saturation (drive &gt; 0) and normalization to peak.
            /// </summary>
            private float[] Finish(double[] b, double fadeOutSeconds, double drive, bool loop, float peakTarget)
            {
                int n = b.Length;
                if (!loop && n >= 4)
                {
                    int fadeIn = Math.Max(1, Math.Min(n / 4, (int)(0.0008 * rate)));
                    for (int i = 0; i < fadeIn; i++) b[i] *= 0.5 - 0.5 * Math.Cos(Math.PI * i / fadeIn);
                    int fadeOut = Math.Max(2, Math.Min(n / 2, (int)Math.Round(fadeOutSeconds * rate)));
                    int from = n - fadeOut;
                    for (int i = 0; i < fadeOut; i++) b[from + i] *= 0.5 + 0.5 * Math.Cos(Math.PI * i / (fadeOut - 1));
                }
                double peak = Peak(b);
                if (peak > 1e-12 && drive > 0.0)
                {
                    double norm = Math.Tanh(drive);
                    for (int i = 0; i < n; i++) b[i] = Math.Tanh(drive * b[i] / peak) / norm;
                    peak = Peak(b);
                }
                double scale = peak > 1e-12 ? peakTarget / peak : 0.0;
                var output = new float[n];
                for (int i = 0; i < n; i++) output[i] = (float)(b[i] * scale);
                if (!loop && n > 0) output[n - 1] = 0f;
                return output;
            }

            private static double Peak(double[] b)
            {
                double peak = 0.0;
                for (int i = 0; i < b.Length; i++)
                {
                    double a = Math.Abs(b[i]);
                    if (a > peak) peak = a;
                }
                return peak;
            }

            private static double Unit(Noise rnd)
            {
                return rnd.Next() * 0.5 + 0.5;
            }
        }

        /// <summary>xorshift64 white noise in [-1, 1), deterministic per seed.</summary>
        private sealed class Noise
        {
            private ulong state;

            public Noise(ulong seed)
            {
                state = seed != 0UL ? seed : 0x9E3779B97F4A7C15UL;
            }

            public double Next()
            {
                state ^= state << 13;
                state ^= state >> 7;
                state ^= state << 17;
                return (state >> 11) * (2.0 / 9007199254740992.0) - 1.0;
            }
        }

        /// <summary>Topology-preserving state-variable filter (Zavalishin): stable under per-sample cutoff changes.</summary>
        private struct Svf
        {
            private double ic1, ic2;

            public void Process(double x, double cutoff, double q, int rate, out double lp, out double bp, out double hp)
            {
                double fc = Math.Min(Math.Max(cutoff, 10.0), rate * 0.45);
                double g = Math.Tan(Math.PI * fc / rate);
                double k = 1.0 / q;
                double a1 = 1.0 / (1.0 + g * (g + k));
                double a2 = g * a1;
                double a3 = g * a2;
                double v3 = x - ic2;
                double v1 = a1 * ic1 + a2 * v3;
                double v2 = ic2 + a2 * ic1 + a3 * v3;
                ic1 = 2.0 * v1 - ic1;
                ic2 = 2.0 * v2 - ic2;
                lp = v2;
                bp = v1;
                hp = x - k * v1 - v2;
            }
        }
    }
}
