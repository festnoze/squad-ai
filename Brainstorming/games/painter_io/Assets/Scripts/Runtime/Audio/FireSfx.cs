// Owned by FIRE (wave B-2, phase 2), reworked in the audio rework (phase 2). Contract 25.2 / 25.3: the Feu biome's sounds,
// synthesized at startup (no audio assets), behind ISfxClipSet. Sfx plays them through the same cues as the liquid set
// (and raises the tension loop's pitch and volume as the spark closes in, so the fuse hiss rises in pitch by itself).
//   Exit        pop        a small ignition puff: band-passed noise burst over a low thump (4 versions)
//   Return      fwump      a soft low whoomp (the fireball rejoins its fire) (3 versions)
//   Fill        whoosh     the spreading fire: a roaring noise sweep with a few crackles; 3 size tiers (0 medium 0.85 s,
//                          1 small 0.62 s, 2 large 1.2 s with a deeper roar)
//   Cut         ignite     the fuse is lit: a match-strike scratch, then a flare of hiss (3 versions)
//   TensionLoop fuse hiss  seamless 2 s loop: a soft sizzle with eight surges (4 per second at pitch 1) and 8 crackles
//                          per second (it had 76 per second)
//   Caught      burst      an explosive burst: noise closing down, a low boom, falling debris crackles (3 versions)
//   LoopLost    fizzle     contract 24: the saved fuse fizzles out (falling hiss, sputters, a soft sagging tone) (2)
//   Ambient     bed        seamless 4 s loop: a quiet breathing roar of embers, with NO crackle in it any more
//   Grow        spread     wave D-2 (optional Grow slot): flames licking outward, a soft rising roar (3 versions)
//   accents     6 rare one-shots over the bed (a crackle cluster, a snap, ember sputters, a log shifting, a double pop, a
//               hiss flare), which Sfx plays every 5 to 11 s at a random level during a real round only.
// Pure C# DSP in doubles with deterministic noise (the same samples on every call and platform). Every one-shot ends on
// an exact zero; every clip is normalized to SfxSynth.PeakTarget; the loops join seamlessly (wrapped events, filters
// primed over one full pass). Most one-shots get a short room tail (SfxDsp.AddRoom).
// Wave C (audio package): ISplitSfxClipSet (Synthesize on a worker thread, BuildSlot on the main thread; robust-03), and
// feel-04: the pop, the fwump and the burst bend their low voices (asymmetric tanh, drive 2.5) and add a 1.5 to 3 kHz tick
// layer, so a phone speaker (nothing under about 400 Hz) still plays them (at most 4 dB lost, docs/waveC/feel).
using System;
using UnityEngine;

namespace PainterIO.Runtime
{
    public class FireSfx : IVariantSfxClipSet
    {
        /// <summary>The fire clips (index = slot of this set).</summary>
        public enum Clip
        {
            Pop = 0,
            Fwump = 1,
            Whoosh = 2,
            Ignite = 3,
            FuseHiss = 4,
            Burst = 5,
            Fizzle = 6,
            Crackle = 7,
            Spread = 8,   // wave D-2: the optional Grow slot (SfxSlot.Grow)
        }

        /// <summary>Number of Clip values (slot k is Clip k, the extra Grow slot included).</summary>
        public const int ClipCount = 9;

        /// <summary>Length of the seamless fuse hiss loop (eight surges per loop, like the liquid spark loop's pulses).</summary>
        public const double FuseLoopSeconds = 2.0;

        /// <summary>Length of the seamless ambience bed loop.</summary>
        public const double AmbientLoopSeconds = 4.0;

        /// <summary>Number of ambience accents (GenerateAccent).</summary>
        public const int AccentCount = 6;

        private const double TwoPi = 2.0 * Math.PI;

        private static readonly double[] Durations =
        {
            0.20,                 // Pop
            0.40,                 // Fwump
            0.85,                 // Whoosh (FireTheme.FillDuration 0.6 s plus a tail; tier 0)
            0.30,                 // Ignite
            FuseLoopSeconds,      // FuseHiss
            0.75,                 // Burst
            0.66,                 // Fizzle
            AmbientLoopSeconds,   // Crackle (the bed)
            0.62,                 // Spread
        };

        private static readonly int[] Variants = { 4, 3, 3, 3, 1, 3, 2, 1, 3 };

        /// <summary>Durations of the Whoosh size tiers (0 medium, 1 small, 2 large).</summary>
        private static readonly double[] WhooshTierSeconds = { 0.85, 0.62, 1.2 };

        private static readonly double[] AccentDurations = { 0.40, 0.45, 0.55, 0.60, 0.40, 0.50 };

        public BiomeId Biome => BiomeId.Fire;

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
        public float AccentMaxSeconds => 11f;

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
            var samples = new SfxClipSamples(BiomeId.Fire, rate);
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

        /// <summary>Main thread: the AudioClip "pio_fire_&lt;Clip&gt;" of one slot.</summary>
        public void BuildSlot(SfxClipSamples samples, SfxSlot slot)
        {
            if (samples == null) return;
            AudioClip clip = samples.MakeClip(slot, "pio_fire_" + (Clip)(int)slot);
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
            s.Fill(ClipCount, k => Variants[k], (k, v) => Generate((Clip)k, rate, v), k => "fire " + (Clip)k);
            for (int a = 0; a < AccentCount; a++)
            {
                try
                {
                    s.AddAccent(GenerateAccent(a, rate));
                }
                catch (Exception e)
                {
                    s.AddError("fire accent " + a + ": " + e.Message);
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

        /// <summary>Exact sample count of one version of a clip (only the Whoosh tiers differ).</summary>
        public static int SampleCount(Clip c, int sampleRate, int version)
        {
            double d = c == Clip.Whoosh && version > 0 && version < WhooshTierSeconds.Length ? WhooshTierSeconds[version] : Durations[(int)c];
            return (int)Math.Round(d * sampleRate);
        }

        /// <summary>Versions of a clip, version 0 included.</summary>
        public static int VariantCount(Clip c)
        {
            return Variants[(int)c];
        }

        /// <summary>True for the clips played with loop = true (the fuse hiss and the ambience bed).</summary>
        public static bool IsLoop(Clip c)
        {
            return c == Clip.FuseHiss || c == Clip.Crackle;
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
                case Clip.Fwump: return s.Fwump();
                case Clip.Whoosh: return s.Whoosh(version);
                case Clip.Ignite: return s.Ignite();
                case Clip.FuseHiss: return s.FuseHiss();
                case Clip.Burst: return s.Burst();
                case Clip.Fizzle: return s.Fizzle();
                case Clip.Crackle: return s.Bed();
                case Clip.Spread: return s.Spread();
                default: throw new ArgumentOutOfRangeException(nameof(c), c, "unknown fire clip");
            }
        }

        /// <summary>One of the AccentCount ambience accents (a one-shot; deterministic; thread-safe).</summary>
        public static float[] GenerateAccent(int index, int sampleRate)
        {
            if (sampleRate < 8000) throw new ArgumentOutOfRangeException(nameof(sampleRate), sampleRate, "sample rate too low");
            if (index < 0 || index >= AccentCount) throw new ArgumentOutOfRangeException(nameof(index), index, "unknown fire accent");
            var s = new Synth(sampleRate, (int)Math.Round(AccentDurations[index] * sampleRate), new SfxVar(index));
            return s.Accent(index);
        }

        // ------------------------------------------------------------------------------------------------------------
        // The synthesizer of one clip.

        private sealed class Synth
        {
            private readonly int rate;
            private readonly double[] b;
            private readonly SfxVar v;

            public Synth(int sampleRate, int samples, SfxVar variant)
            {
                rate = sampleRate;
                b = new double[samples];
                v = variant;
            }

            private int N => b.Length;

            private double T(int i) => (double)i / rate;

            // A small ignition puff: a band-passed burst, a low thump bent so a phone speaker hears it (feel-04), tiny
            // crackles and a 1.5 to 3 kHz tick layer.
            public float[] Pop()
            {
                double p = v.Pitch;
                var noise = new Noise(v.Seed(0xF1E0UL));
                var band = new Svf();
                for (int i = 0; i < N; i++)
                {
                    double t = T(i);
                    band.Process(noise.Next(), (1700.0 - 700.0 * Math.Min(1.0, t / 0.08)) * p, 0.9, rate, out _, out double bp, out _);
                    b[i] += 1.1 * bp * Env(t, 0.001, 0.03);
                }
                DrivenVoice(0.0, 190 * p, 95 * p, 0.05, 0.002, 0.035, 0.32, 2.5, 0.2);
                Click(v.Vary(0.012, 0.3, 1), 0.35, 0.0015, v.Seed(0xC1UL));
                Click(v.Vary(0.034, 0.3, 2), 0.2, 0.001, v.Seed(0xC2UL));
                Ticks(0.0, 0.05, 3, v.Seed(0xF1E1UL), 0.4, 2200, 1.3);
                LowPass(7000, false);
                SfxDsp.AddRoom(b, rate, 0.18, 0.22, 4500);
                return Finish(0.05, 1.2, false);
            }

            // A soft whoomp: band-passed noise opening then closing over a bent low tone (feel-04: the body sits between
            // 400 Hz and 1.5 kHz, where a phone plays it), a few soft ticks. Darker than the electric thunk: a 24 dB/oct
            // low-pass keeps it airy, without the electric sparks.
            public float[] Fwump()
            {
                double p = v.Pitch;
                var noise = new Noise(v.Seed(0xF00FUL));
                var band = new Svf();
                for (int i = 0; i < N; i++)
                {
                    double t = T(i);
                    double fc = (520.0 + 1000.0 * Math.Exp(-Math.Pow((t - 0.07) / 0.06, 2.0))) * p;
                    band.Process(noise.Next(), fc, 0.9, rate, out _, out double bp, out _);
                    b[i] += 1.6 * bp * Env(t, 0.02, 0.09);
                }
                DrivenVoice(0.0, 95 * p, 150 * p, 0.08, 0.012, 0.1, 0.3, 2.5, 0.2);
                Ticks(0.03, 0.08, 3, v.Seed(0xF010UL), 0.25, 1800, 1.2);
                LowPass(2600, false);
                LowPass(2600, false);
                SfxDsp.AddRoom(b, rate, 0.16, 0.25, 2600);
                return Finish(0.1, 1.0, false);
            }

            // The spreading fire: a roaring sweep that swells over the fill, a low rumble and a few crackles. Tier 1
            // (small capture) is short with 5 crackles, tier 0 has 10, tier 2 (large) is longer and deeper with 16.
            public float[] Whoosh(int tier)
            {
                double dur = (double)N / rate;
                double rise = dur * 0.4;
                var noise = new Noise(0xF111EUL + (ulong)tier);
                var band = new Svf();
                var low = new Svf();
                double top = tier == 2 ? 3000.0 : 2600.0;
                double lowAmp = tier == 2 ? 1.1 : tier == 1 ? 0.7 : 0.9;
                for (int i = 0; i < N; i++)
                {
                    double t = T(i);
                    double env = Swell(t, rise, dur);
                    double x = noise.Next();
                    double fc = 380.0 * Math.Pow(top / 380.0, Math.Min(1.0, t / (dur * 0.65)));
                    band.Process(x, fc, 0.75, rate, out _, out double bp, out _);
                    low.Process(x, 260.0, 0.7, rate, out double lp, out _, out _);
                    b[i] += env * (0.85 * bp + lowAmp * lp);
                }
                int crackles = tier == 1 ? 5 : tier == 2 ? 16 : 10;
                var rnd = new Noise(0xC4A5UL + (ulong)tier);
                for (int k = 0; k < crackles; k++)
                {
                    double at = 0.04 + (dur - 0.15) * Math.Sqrt(Unit(rnd));
                    Click(at, (0.2 + 0.3 * Unit(rnd)) * Swell(at, rise, dur), 0.001 + 0.002 * Unit(rnd), 0xA000UL + (ulong)k + 100UL * (ulong)tier);
                }
                LowPass(8000, false);
                SfxDsp.AddRoom(b, rate, 0.18, 0.4, 4000);
                return Finish(0.1, 1.1, false);
            }

            // The fuse is lit: a match-strike scratch (grainy high noise), then a flare of hiss.
            public float[] Ignite()
            {
                double p = v.Pitch;
                var noise = new Noise(v.Seed(0x1617EUL));
                var high = new Svf();
                var band = new Svf();
                var grain = new Noise(v.Seed(0x6A1EUL));
                double g = 0.0;
                double scratchLen = v.Vary(0.055, 0.25, 1);
                for (int i = 0; i < N; i++)
                {
                    double t = T(i);
                    double x = noise.Next();
                    if (i % Math.Max(1, rate / 900) == 0) g = 0.4 + 0.6 * Math.Abs(grain.Next());
                    high.Process(x, 3200 * p, 0.8, rate, out _, out _, out double hp);
                    band.Process(x, (1900 + 2200 * Math.Min(1.0, t / 0.1)) * p, 1.1, rate, out _, out double bp, out _);
                    double scratch = t < scratchLen ? hp * g * (0.5 - 0.5 * Math.Cos(Math.PI * t / scratchLen)) : hp * g * Math.Exp(-(t - scratchLen) / 0.012);
                    double flare = bp * Env(t - scratchLen + 0.015, 0.03, 0.09);
                    b[i] += 0.7 * scratch + 0.75 * flare;
                }
                Click(scratchLen - 0.005, 0.6, 0.002, v.Seed(0x5EUL));
                Voice(scratchLen - 0.01, 220 * p, 140 * p, 0.05, 0.003, 0.05, 0.35);
                LowPass(10000, false);
                SfxDsp.AddRoom(b, rate, 0.15, 0.25);
                return Finish(0.06, 1.4, false);
            }

            // Seamless fuse hiss, 2 s: a soft sizzle (high band) with eight surges per loop (strong, weak), 16 crackles
            // spread evenly with jitter (8 per second) and a faint sputter on each strong surge.
            public float[] FuseHiss()
            {
                var noise = new Noise(0xF05EUL);
                var white = new double[N];
                for (int i = 0; i < N; i++) white[i] = noise.Next();
                var hiss = new double[N];
                var band = new Svf();
                var band2 = new Svf();
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < N; i++)
                    {
                        band.Process(white[i], 5200, 1.1, rate, out _, out double bp, out _);
                        band2.Process(white[i], 2300, 1.6, rate, out _, out double bp2, out _);
                        if (pass == 1) hiss[i] = bp + 0.45 * bp2;
                    }
                }
                var crackle = new double[N];
                var rnd = new Noise(0xC7AC4UL);
                const int count = 16;
                for (int c = 0; c < count; c++)
                {
                    int at = (int)(((c + 0.2 + 0.6 * Unit(rnd)) / count) * N) % N;
                    double amp = (Unit(rnd) < 0.5 ? -1.0 : 1.0) * (0.5 + 0.5 * Unit(rnd));
                    double decay = 0.0008 + 0.002 * Unit(rnd);
                    int len = (int)(decay * 8.0 * rate);
                    for (int i = 0; i < len; i++) crackle[(at + i) % N] += amp * Math.Exp(-(double)i / rate / decay) * white[(at * 7 + i) % N];
                }
                const int surges = 8;
                int period = N / surges;
                for (int i = 0; i < N; i++)
                {
                    int k = i / period;
                    double accent = k % 2 == 0 ? 1.0 : 0.65;
                    double since = (double)(i % period) / rate;
                    double level = 0.3 + 0.38 * accent * Env(since, 0.012, 0.07);
                    b[i] = hiss[i] * level + 1.3 * crackle[i];
                }
                for (int k = 0; k < surges; k++)
                {
                    double at = k * FuseLoopSeconds / surges;
                    Voice(at, 150, 95, 0.03, 0.002, 0.03, k % 2 == 0 ? 0.35 : 0.22, wrap: true);
                }
                LowPass(11000, true);
                return Finish(0.0, 0.9, true);
            }

            // Caught: an explosive burst, a low boom, debris crackles falling off and a room.
            public float[] Burst()
            {
                double p = v.Pitch;
                var noise = new Noise(v.Seed(0xB0A5UL));
                var low = new Svf();
                for (int i = 0; i < N; i++)
                {
                    double t = T(i);
                    double fc = (900.0 + 5600.0 * Math.Exp(-t / 0.07)) * p;
                    low.Process(noise.Next(), fc, 0.85, rate, out double lp, out _, out _);
                    b[i] += 1.2 * lp * Env(t, 0.002, 0.12);
                }
                DrivenVoice(0.0, 78 * p, 38 * p, 0.18, 0.003, 0.2, 0.7, 2.5, 0.2);
                Ticks(0.0, 0.12, 6, v.Seed(0xB0A6UL), 0.4, 3000, 1.2);
                var rnd = new Noise(v.Seed(0xDEB5UL));
                for (int k = 0; k < 12; k++)
                {
                    double at = 0.04 + 0.5 * Unit(rnd) * Unit(rnd) + 0.02 * k / 12.0;
                    Click(at, (0.15 + 0.35 * Unit(rnd)) * Math.Exp(-at / 0.3), 0.001 + 0.003 * Unit(rnd), v.Seed(0xD000UL + (ulong)k));
                }
                LowPass(9000, false);
                SfxDsp.AddRoom(b, rate, 0.26, 0.6, 4000);
                return Finish(0.16, 1.5, false);
            }

            // Loop lost: the saved fuse fizzles out (a falling sputtering hiss) over a soft sagging tone.
            public float[] Fizzle()
            {
                double p = v.Pitch;
                var noise = new Noise(v.Seed(0xF122EUL));
                var band = new Svf();
                var gate = new Noise(v.Seed(0x6A7EUL));
                double g = 1.0;
                int gateStep = Math.Max(1, rate / 40);
                for (int i = 0; i < N; i++)
                {
                    double t = T(i);
                    if (i % gateStep == 0) g = Unit(gate) < 0.25 + 0.5 * Math.Min(1.0, t / 0.5) ? 0.3 : 1.0;
                    band.Process(noise.Next(), 3600.0 * p * Math.Pow(900.0 / 3600.0, Math.Min(1.0, t / 0.55)), 1.3, rate, out _, out double bp, out _);
                    double env = t < 0.03 ? 0.5 - 0.5 * Math.Cos(Math.PI * t / 0.03) : Math.Exp(-(t - 0.03) / 0.2);
                    b[i] += 0.9 * bp * env * g;
                }
                Voice(0.0, 430 * p, 255 * p, 0.3, 0.006, 0.14, 0.4, 2.0, 0.12, 0.5);
                Voice(0.14, 330 * p, 200 * p, 0.25, 0.006, 0.12, 0.3);
                LowPass(6500, false);
                SfxDsp.AddRoom(b, rate, 0.18, 0.35);
                return Finish(0.14, 0.7, false);
            }

            // The ambience bed, seamless 4 s: a quiet low roar and a breathy flame band (400 Hz to 1.2 kHz, where a phone
            // plays it) breathing slowly with two periodic swells. No crackle: the crackles are the rare accents now.
            public float[] Bed()
            {
                var noise = new Noise(0xA3B1EUL);
                var white = new double[N];
                for (int i = 0; i < N; i++) white[i] = noise.Next();
                var roar = new double[N];
                var flame = new double[N];
                var low = new Svf();
                var low2 = new Svf();
                var band = new Svf();
                var band2 = new Svf();
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < N; i++)
                    {
                        low.Process(white[i], 170, 0.7, rate, out double lp, out _, out _);
                        low2.Process(lp, 170, 0.7, rate, out double lp2, out _, out _);
                        band.Process(white[i], 720, 0.8, rate, out _, out double bp, out _);
                        band2.Process(bp, 720, 0.8, rate, out _, out double bp2, out _);
                        if (pass == 1)
                        {
                            roar[i] = lp2;
                            flame[i] = bp2;
                        }
                    }
                }
                double rp = Peak(roar), fp = Peak(flame);
                double rs = rp > 1e-12 ? 0.35 / rp : 0.0, fs = fp > 1e-12 ? 0.8 / fp : 0.0;
                for (int i = 0; i < N; i++)
                {
                    double t = T(i);
                    double breath = 0.7 + 0.2 * Math.Sin(TwoPi * t / AmbientLoopSeconds) + 0.1 * Math.Sin(TwoPi * 3.0 * t / AmbientLoopSeconds + 1.3);
                    double lick = 0.75 + 0.25 * Math.Sin(TwoPi * 2.0 * t / AmbientLoopSeconds + 0.4);
                    b[i] = roar[i] * rs * breath + flame[i] * fs * breath * lick;
                }
                LowPass(4000, true);
                return Finish(0.0, 0.0, true);
            }

            // Spread (wave D-2, the optional Grow slot): the fire licks outward over new ground. A soft roar of
            // band-passed noise rising and opening, a few thin crackles, no low thump (it plays at -18 dB under the
            // game, so it must not mask anything).
            public float[] Spread()
            {
                double dur = (double)N / rate;
                double p = v.Pitch;
                var noise = new Noise(v.Seed(0x5E2EADUL));
                var band = new Svf();
                var high = new Svf();
                for (int i = 0; i < N; i++)
                {
                    double t = T(i);
                    double env = Swell(t, 0.24, dur);
                    double x = noise.Next();
                    band.Process(x, 700.0 * p * Math.Pow(2400.0 / 700.0, Math.Min(1.0, t / 0.45)), 0.9, rate, out _, out double bp, out _);
                    high.Process(x, 3800.0 * p, 1.6, rate, out _, out double bp2, out _);
                    b[i] += env * (0.9 * bp + 0.25 * bp2);
                }
                var rnd = new Noise(v.Seed(0x5E2EAEUL));
                for (int k = 0; k < 7; k++)
                {
                    double at = 0.05 + 0.45 * Unit(rnd);
                    Click(at, (0.15 + 0.25 * Unit(rnd)) * Swell(at, 0.24, dur), 0.001 + 0.0015 * Unit(rnd), v.Seed(0xB100UL + (ulong)k));
                }
                LowPass(7000, false);
                return Finish(0.08, 0.9, false);
            }

            // The rare ambience accents (Sfx plays one every 5 to 11 s over the bed, during a real round only).
            public float[] Accent(int index)
            {
                switch (index)
                {
                    case 0:
                        // A crackle cluster: one bright pop and two small ones after it.
                        PopCrackle(0.0, 1.0, 0xACC0UL);
                        PopCrackle(0.06, 0.45, 0xACC1UL);
                        PopCrackle(0.13, 0.3, 0xACC2UL);
                        break;
                    case 1:
                        // A wood snap: a loud dry click over a short bent knock, then two tiny ticks.
                        Click(0.0, 1.0, 0.004, 0xACC3UL);
                        DrivenVoice(0.0, 420, 260, 0.03, 0.001, 0.025, 0.22, 2.5, 0.2);
                        Ticks(0.05, 0.12, 2, 0xACC4UL, 0.35, 2600, 1.4);
                        break;
                    case 2:
                        // Ember sputters: five tiny ticks over a faint hiss swell.
                        HissSwell(0.0, 0.45, 0.15, 3800, 0xACC5UL);
                        var rnd = new Noise(0xACC6UL);
                        for (int k = 0; k < 5; k++) PopCrackle(0.03 + 0.08 * k + 0.03 * Unit(rnd), 0.35 + 0.3 * Unit(rnd), 0xACD0UL + (ulong)k);
                        break;
                    case 3:
                        // A log shifting: a soft low whomp and three crackles.
                        WhompNoise(0.0, 0.7);
                        PopCrackle(0.09, 0.55, 0xACC7UL);
                        PopCrackle(0.18, 0.4, 0xACC8UL);
                        PopCrackle(0.27, 0.3, 0xACC9UL);
                        break;
                    case 4:
                        // A double pop.
                        PopCrackle(0.0, 0.9, 0xACCAUL);
                        PopCrackle(0.09, 0.75, 0xACCBUL);
                        break;
                    default:
                        // A hiss flare: a short rising hiss and one pop at its top.
                        HissSwell(0.0, 0.32, 0.3, 3000, 0xACCCUL);
                        PopCrackle(0.24, 0.6, 0xACCDUL);
                        break;
                }
                LowPass(9000, false);
                SfxDsp.AddRoom(b, rate, 0.25, 0.4, 4500);
                return Finish(0.08, 2.2, false);
            }

            // ---- DSP helpers ---------------------------------------------------------------------------------------

            // A crackle pop: a 2 to 5 ms burst of band-passed noise (1.8 to 3.2 kHz) and a tiny sub-tick after it.
            private void PopCrackle(double at, double amp, ulong seed)
            {
                var rnd = new Noise(seed);
                var src = new Noise(seed ^ 0x5DEECE66DUL);
                var band = new Svf();
                double fc = 1800.0 + 1400.0 * Unit(rnd);
                double decay = 0.002 + 0.003 * Unit(rnd);
                int start = (int)Math.Round(at * rate);
                int len = (int)(decay * 9.0 * rate);
                for (int i = 0; i < len && start + i < N; i++)
                {
                    band.Process(src.Next(), fc, 1.1, rate, out _, out double bp, out _);
                    b[start + i] += 2.2 * amp * bp * Math.Exp(-(double)i / rate / decay);
                }
                Click(at + 0.008 + 0.01 * Unit(rnd), 0.3 * amp, 0.001, seed ^ 0x77UL);
            }

            // A band of hiss swelling in and out between at and at + span.
            private void HissSwell(double at, double span, double amp, double center, ulong seed)
            {
                var noise = new Noise(seed);
                var band = new Svf();
                int start = (int)Math.Round(at * rate);
                int len = Math.Min(N - start, (int)(span * rate));
                for (int i = 0; i < len; i++)
                {
                    band.Process(noise.Next(), center, 1.2, rate, out _, out double bp, out _);
                    double s = Math.Sin(Math.PI * i / len);
                    b[start + i] += amp * bp * s * s;
                }
            }

            // A soft low whomp of band-passed noise (500 to 900 Hz) with a fast attack.
            private void WhompNoise(double at, double amp)
            {
                var noise = new Noise(0xACE0UL);
                var band = new Svf();
                int start = (int)Math.Round(at * rate);
                for (int i = start; i < N; i++)
                {
                    double t = T(i - start);
                    band.Process(noise.Next(), 500.0 + 400.0 * Math.Exp(-t / 0.05), 0.9, rate, out _, out double bp, out _);
                    b[i] += 1.6 * amp * bp * Env(t, 0.01, 0.08);
                }
            }

            private static double Env(double t, double attack, double decay)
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

            // A sine voice gliding exponentially from fStart to fEnd, raised-cosine attack and exponential decay, with an
            // optional partial; wrap writes it modulo the buffer (loops).
            private void Voice(double startSeconds, double fStart, double fEnd, double glideSeconds, double attack, double decay,
                               double amp, double partialRatio = 0.0, double partialAmp = 0.0, double partialDecayScale = 1.0,
                               bool wrap = false)
            {
                int start = (int)Math.Round(startSeconds * rate);
                int length = (int)Math.Ceiling((attack + decay * 9.0) * rate);
                length = wrap ? Math.Min(length, N) : Math.Min(length, N - start);
                double tau = Math.Max(glideSeconds / 3.0, 1e-5);
                double partialDecay = Math.Max(decay * partialDecayScale, 1e-5);
                double phase = 0.0;
                for (int i = 0; i < length; i++)
                {
                    double t = (double)i / rate;
                    double f = fEnd + (fStart - fEnd) * Math.Exp(-t / tau);
                    phase += TwoPi * f / rate;
                    double val = Env(t, attack, decay) * Math.Sin(phase);
                    if (partialAmp != 0.0) val += partialAmp * Env(t, attack, partialDecay) * Math.Sin(partialRatio * phase);
                    int k = start + i;
                    if (wrap) k %= N;
                    if (k < 0 || k >= N) continue;
                    b[k] += amp * val;
                }
            }

            // A sine voice (Voice without a partial) bent by an asymmetric tanh: a drive about 2.5 and a small bias add
            // 2nd to 4th harmonics, which a phone speaker plays when it cannot play the fundamental (feel-04).
            private void DrivenVoice(double startSeconds, double fStart, double fEnd, double glideSeconds, double attack,
                                     double decay, double amp, double drive, double bias)
            {
                double[] keep = (double[])b.Clone();
                Array.Clear(b, 0, N);
                Voice(startSeconds, fStart, fEnd, glideSeconds, attack, decay, 1.0);
                double off = Math.Tanh(drive * bias);
                double norm = Math.Max(Math.Tanh(drive * (1.0 + bias)) - off, off - Math.Tanh(drive * (bias - 1.0)));
                for (int i = 0; i < N; i++) b[i] = keep[i] + amp * (Math.Tanh(drive * (b[i] + bias)) - off) / norm;
            }

            // count short band-passed noise ticks (1 to 3 ms, center 0.75x to 1.25x) between from and from + span
            // seconds, denser at the start: the 1.5 to 3 kHz click layer a phone speaker plays (feel-04).
            private void Ticks(double from, double span, int count, ulong seed, double amp, double center, double q)
            {
                var rnd = new Noise(seed);
                var src = new Noise(seed ^ 0x5DEECE66DUL);
                for (int c = 0; c < count; c++)
                {
                    double u = Unit(rnd);
                    double at = from + span * u * u;
                    double a = amp * (0.5 + 0.5 * Unit(rnd)) * (1.0 - 0.5 * u);
                    double decay = 0.001 + 0.002 * Unit(rnd);
                    double fc = center * (0.75 + 0.5 * Unit(rnd));
                    int start = (int)Math.Round(at * rate);
                    int len = (int)(decay * 9.0 * rate);
                    var band = new Svf();
                    for (int i = 0; i < len && start + i < N; i++)
                    {
                        band.Process(src.Next(), fc, q, rate, out _, out double bp, out _);
                        b[start + i] += a * bp * Math.Exp(-(double)i / rate / decay);
                    }
                }
            }

            // A crackle: a few milliseconds of high-passed noise with a sharp decay.
            private void Click(double atSeconds, double amp, double decay, ulong seed)
            {
                var noise = new Noise(seed);
                var high = new Svf();
                int start = (int)Math.Round(atSeconds * rate);
                int length = (int)Math.Ceiling(decay * 9.0 * rate);
                for (int i = 0; i < length; i++)
                {
                    int k = start + i;
                    if (k < 0 || k >= N) break;
                    high.Process(noise.Next(), 1800, 0.7, rate, out _, out _, out double hp);
                    b[k] += amp * hp * Math.Exp(-(double)i / rate / decay);
                }
            }

            private void LowPass(double cutoff, bool circular)
            {
                var svf = new Svf();
                if (circular)
                {
                    for (int i = 0; i < N; i++) svf.Process(b[i], cutoff, 0.7071, rate, out _, out _, out _);
                }
                for (int i = 0; i < N; i++)
                {
                    svf.Process(b[i], cutoff, 0.7071, rate, out double lp, out _, out _);
                    b[i] = lp;
                }
            }

            // One-shots: 0.8 ms fade in and a raised-cosine fade out ending on an exact zero; optional tanh drive; then
            // normalization to SfxSynth.PeakTarget.
            private float[] Finish(double fadeOutSeconds, double drive, bool loop)
            {
                int n = N;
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
                double scale = peak > 1e-12 ? SfxSynth.PeakTarget / peak : 0.0;
                var output = new float[n];
                for (int i = 0; i < n; i++) output[i] = (float)(b[i] * scale);
                if (!loop && n > 0) output[n - 1] = 0f;
                return output;
            }

            private static double Peak(double[] x)
            {
                double peak = 0.0;
                for (int i = 0; i < x.Length; i++)
                {
                    double a = Math.Abs(x[i]);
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

        /// <summary>Topology-preserving state-variable filter (Zavalishin), stable under per-sample cutoff changes.</summary>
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
