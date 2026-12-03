// Owned by BI since wave B-2 (written by B5), reworked in the audio rework (phase 2). Contract 16: the shared sounds and
// the liquid biome's slots are synthesized here at startup (no audio assets). The biome slots (exit, return, fill, cut,
// tension loop, caught, loop lost, grow) are wrapped by LiquidSfx (ISfxClipSet, contract 25.2); LoopLost is the contract
// 24 sound of a saved chased return (no capture).
// Pure C# DSP in doubles with deterministic noise, plus one Unity entry point (CreateClip). The sound design brief is
// "liquid and glossy, soft and pleasant": sine voices with pitch glides (bubbles and drops), band-passed noise, short
// envelopes, gentle low-pass filtering and, since the rework, a small bright room (SfxDsp.AddRoom) under most one-shots
// so the layers sound like one object in a space instead of dry beeps. Every one-shot is normalized to PeakTarget and ends
// on an exact zero; the spark tension loop is normalized too and joins seamlessly instead (it is played with loop = true
// and its pitch, hence its pulse rate, follows TensionPitch).
// Versions (audio rework): Generate(id, version) gives version 0 (the reference, Generate(id)) or one of the extra
// versions of VariantCount(id): other noise seeds and small pitch and timing offsets (SfxVar), so a repeated event never
// sounds twice the same; the FillSwell versions are size tiers instead (0 medium, 1 small, 2 large, SfxVariety.FillTier).
// The spark loop lasts 2 s with 8 soft pulses (4 per second at pitch 1, as before) and 8 crackles per second instead of 60.
// Wave C (audio package), feel-04: phone speakers play nothing under about 400 Hz, so low voices are bent (AddDrivenVoice:
// asymmetric tanh, drive 2.5) and every clip loses at most 4 dB through a 400 Hz 24 dB/oct high-pass (WaveC_AudioTests).
// Wave D-2 (traits-infra, docs/BIOME_TRAITS.md sections 5 and 7): GrowCreep is the liquid set's optional Grow clip; KillInherit,
// SpeedUp and ShieldShimmer are the shared cues of the human's kill rewards. Rule v2.5: BombBoom is the shared explosion of
// a field bomb (BombExploded).
// Bonus level: CoinChime is the shared cue of a coin picked up (a bright two-note chime, higher and shorter than
// RingChime; 2026-12-03: softened for a stream of 5 per second); CoinStreakPitch (from ComboPitch) is its pitch along a
// streak of pickups.
// 2026-12-03 (designer feedback): LoseJingle is the defeat phrase and Defeat (the human's own elimination) the same phrase
// after a short impact; see "The defeat moment" below.
using System;
using UnityEngine;

namespace PainterIO.Runtime
{
    /// <summary>The procedural clips of contract 16 (index = clip slot).</summary>
    public enum SfxId
    {
        ExitPlop = 0,
        ReturnGloop = 1,
        FillSwell = 2,
        CutSnap = 3,
        SparkLoop = 4,
        CaughtSplat = 5,
        RingChime = 6,
        LassoZip = 7,
        ToastTick = 8,
        UiClick = 9,
        CountdownTick = 10,
        WinJingle = 11,
        LoseJingle = 12,
        LoopLost = 13,
        GrowCreep = 14,       // wave D-2: liquid ISfxClipSet.Grow (a biome slot)
        KillInherit = 15,     // wave D-2: KillInheritance reward of the human (shared)
        SpeedUp = 16,         // wave D-2: KillSpeedBoost reward of the human (shared)
        ShieldShimmer = 17,   // wave D-2: KillShield reward of the human (shared; also its soft end, pitched down)
        BombBoom = 18,        // rule v2.5: the explosion of a field bomb (shared)
        CoinChime = 19,       // bonus level: a credit coin picked up (shared)
        Defeat = 20,          // 2026-12-03: the human's own elimination, impact and defeat phrase in one clip (shared)
    }

    public static class SfxSynth
    {
        /// <summary>Sample rate of every clip (mono).</summary>
        public const int SampleRate = 44100;

        /// <summary>Number of SfxId values.</summary>
        public const int ClipCount = 21;

        /// <summary>Every clip is normalized to this absolute peak.</summary>
        public const float PeakTarget = 0.89f;

        /// <summary>Hard ceiling asserted by the tests.</summary>
        public const float PeakLimit = 0.95f;

        /// <summary>Length of the seamless spark tension loop (every tonal component is a multiple of 1 / 2 s = 0.5 Hz).</summary>
        public const double SparkLoopSeconds = 2.0;

        /// <summary>Pulses per loop at pitch 1 (4 pulses per second).</summary>
        public const int SparkLoopPulses = 8;

        /// <summary>At or beyond this SparkCatchEta (seconds) the tension loop sits at its base pitch and volume.</summary>
        public const double TensionFarEta = 4.0;

        public const float TensionBasePitch = 1f;
        public const float TensionTopPitch = 1.9f;
        public const float TensionBaseVolume = 0.55f;
        public const float TensionTopVolume = 1f;

        private const double TwoPi = 2.0 * Math.PI;

        private static readonly double[] Durations =
        {
            0.20,               // ExitPlop
            0.42,               // ReturnGloop
            0.62,               // FillSwell (FillDuration 0.35 s plus a tail; tier 0, medium)
            0.24,               // CutSnap
            SparkLoopSeconds,   // SparkLoop
            0.62,               // CaughtSplat
            1.10,               // RingChime
            0.50,               // LassoZip
            0.09,               // ToastTick
            0.08,               // UiClick
            0.20,               // CountdownTick
            1.80,               // WinJingle
            1.55,               // LoseJingle (the defeat phrase alone: a defeat at time up)
            0.70,               // LoopLost
            0.60,               // GrowCreep
            0.90,               // KillInherit
            0.42,               // SpeedUp
            0.95,               // ShieldShimmer
            0.95,               // BombBoom (BombBlast.BlastSeconds 0.5 s plus the rumble tail)
            0.36,               // CoinChime (shorter than RingChime's 1.1 s; 2026-12-03: 0.5 s before, see CoinChime)
            1.95,               // Defeat (impact, then the defeat phrase from DefeatPhraseStart, then its tail)
        };

        /// <summary>Versions of each clip (reference included): the frequent one-shots get several.</summary>
        private static readonly int[] Variants =
        {
            4,   // ExitPlop
            3,   // ReturnGloop
            3,   // FillSwell (size tiers)
            3,   // CutSnap
            1,   // SparkLoop
            3,   // CaughtSplat
            1,   // RingChime
            2,   // LassoZip
            1,   // ToastTick
            1,   // UiClick
            1,   // CountdownTick
            1,   // WinJingle
            1,   // LoseJingle
            2,   // LoopLost
            3,   // GrowCreep
            1,   // KillInherit
            2,   // SpeedUp
            1,   // ShieldShimmer
            3,   // BombBoom
            1,   // CoinChime (musical: one version, like RingChime)
            1,   // Defeat (musical: one version)
        };

        /// <summary>Durations of the FillSwell size tiers (0 medium, 1 small, 2 large).</summary>
        private static readonly double[] FillTierSeconds = { 0.62, 0.42, 0.95 };

        /// <summary>Duration of a clip in seconds (version 0).</summary>
        public static double DurationOf(SfxId id)
        {
            return Durations[(int)id];
        }

        /// <summary>Duration of one version of a clip (only the FillSwell tiers differ from version 0).</summary>
        public static double DurationOf(SfxId id, int version)
        {
            if (id == SfxId.FillSwell && version > 0 && version < FillTierSeconds.Length) return FillTierSeconds[version];
            return Durations[(int)id];
        }

        /// <summary>Exact sample count of a clip: round(DurationOf(id) * SampleRate).</summary>
        public static int SampleCount(SfxId id)
        {
            return (int)Math.Round(Durations[(int)id] * SampleRate);
        }

        /// <summary>Exact sample count of one version of a clip.</summary>
        public static int SampleCount(SfxId id, int version)
        {
            return (int)Math.Round(DurationOf(id, version) * SampleRate);
        }

        /// <summary>Number of versions of a clip, version 0 (Generate(id)) included.</summary>
        public static int VariantCount(SfxId id)
        {
            int k = (int)id;
            return k >= 0 && k < Variants.Length ? Variants[k] : 1;
        }

        /// <summary>True for the clip played with loop = true (the spark tension loop).</summary>
        public static bool IsLoop(SfxId id)
        {
            return id == SfxId.SparkLoop;
        }

        /// <summary>Synthesizes one clip (deterministic: the same samples on every call and platform).</summary>
        public static float[] Generate(SfxId id)
        {
            return Generate(id, 0);
        }

        /// <summary>Synthesizes one version of a clip (0 is the reference; deterministic; thread-safe).</summary>
        public static float[] Generate(SfxId id, int version)
        {
            if (version < 0 || version >= VariantCount(id)) throw new ArgumentOutOfRangeException(nameof(version), version, id + " has " + VariantCount(id) + " versions");
            var v = new SfxVar(version);
            var b = new double[SampleCount(id, version)];
            switch (id)
            {
                case SfxId.ExitPlop: return ExitPlop(b, v);
                case SfxId.ReturnGloop: return ReturnGloop(b, v);
                case SfxId.FillSwell: return FillSwell(b, version);
                case SfxId.CutSnap: return CutSnap(b, v);
                case SfxId.SparkLoop: return SparkLoop(b);
                case SfxId.CaughtSplat: return CaughtSplat(b, v);
                case SfxId.RingChime: return RingChime(b);
                case SfxId.LassoZip: return LassoZip(b, v);
                case SfxId.ToastTick: return ToastTick(b);
                case SfxId.UiClick: return UiClick(b);
                case SfxId.CountdownTick: return CountdownTick(b);
                case SfxId.WinJingle: return WinJingle(b);
                case SfxId.LoseJingle: return LoseJingle(b);
                case SfxId.LoopLost: return LoopLost(b, v);
                case SfxId.GrowCreep: return GrowCreep(b, v);
                case SfxId.KillInherit: return KillInherit(b);
                case SfxId.SpeedUp: return SpeedUp(b, v);
                case SfxId.ShieldShimmer: return ShieldShimmer(b);
                case SfxId.BombBoom: return BombBoom(b, v);
                case SfxId.CoinChime: return CoinChime(b);
                case SfxId.Defeat: return Defeat(b);
                default: throw new ArgumentOutOfRangeException(nameof(id), id, "unknown clip");
            }
        }

        /// <summary>Generate(id) as a mono AudioClip named "pio_&lt;id&gt;" (non-streamed).</summary>
        public static AudioClip CreateClip(SfxId id)
        {
            return SfxClipSamples.CreateClip("pio_" + id, Generate(id), SampleRate);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Spark tension loop parameters (contract 16: pitch and rate rise as SimView.SparkCatchEta drops).

        /// <summary>0 when the catch is far (eta &gt;= TensionFarEta, +inf or NaN), 1 when imminent (eta &lt;= 0), linear between.</summary>
        public static float TensionCloseness(double eta)
        {
            if (double.IsNaN(eta) || eta >= TensionFarEta) return 0f;
            if (eta <= 0.0) return 1f;
            return (float)(1.0 - eta / TensionFarEta);
        }

        /// <summary>Playback pitch of the loop: 1 when far, up to 1.9 when imminent (non-increasing in eta).</summary>
        public static float TensionPitch(double eta)
        {
            double k = TensionCloseness(eta);
            return (float)(TensionBasePitch + (TensionTopPitch - TensionBasePitch) * Math.Pow(k, 1.6));
        }

        /// <summary>Pulses per second heard at TensionPitch(eta): 4 when far, 7.6 when imminent (non-increasing in eta).</summary>
        public static float TensionRate(double eta)
        {
            return (float)(SparkLoopPulses / SparkLoopSeconds) * TensionPitch(eta);
        }

        /// <summary>Loop volume factor: 0.55 when far, 1 when imminent (non-increasing in eta).</summary>
        public static float TensionVolume(double eta)
        {
            return TensionBaseVolume + (TensionTopVolume - TensionBaseVolume) * TensionCloseness(eta);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Bonus level pickups (docs/BONUS_LEVEL_PLAN.md 3h).

        /// <summary>Semitones of the combo pitch: up a major scale to the octave, then held there.</summary>
        private static readonly int[] ComboSemitones = { 0, 2, 4, 5, 7, 9, 11, 12 };

        /// <summary>
        /// A combo pitch: 1 for the first step (collectedBefore = 0), then up a major scale (2, 4, 5, 7, 9, 11 semitones)
        /// to 2 (the octave) from the 8th step on. Non-decreasing; a negative count is the first step.
        /// </summary>
        public static float ComboPitch(int collectedBefore)
        {
            int k = collectedBefore <= 0 ? 0 : Math.Min(collectedBefore, ComboSemitones.Length - 1);
            return (float)Math.Pow(2.0, ComboSemitones[k] / 12.0);
        }

        /// <summary>Highest ComboPitch step the coin streak reaches (4: the fifth, 7 semitones up).</summary>
        public const int CoinStreakTopStep = 4;

        /// <summary>Chimes in one up-and-down cycle of the coin streak (do re mi fa sol fa mi re).</summary>
        public const int CoinStreakPeriod = 2 * CoinStreakTopStep;

        /// <summary>
        /// Bonus level: playback pitch of the coin chime for the n-th chime of a streak (0 = the first). It climbs the major
        /// scale with ComboPitch up to the fifth (steps 0 to CoinStreakTopStep), then comes back down and climbs again
        /// (period CoinStreakPeriod), so a long streak waves between 1 and 1.5 instead of sticking at the top, and the
        /// chime never goes shrill. A negative streak is the first chime.
        /// </summary>
        public static float CoinStreakPitch(int streak)
        {
            if (streak <= 0) return ComboPitch(0);
            int k = streak % CoinStreakPeriod;
            return ComboPitch(k <= CoinStreakTopStep ? k : CoinStreakPeriod - k);
        }

        // ------------------------------------------------------------------------------------------------------------
        // The clips.

        // A water drop leaving the puddle: a small bubble whose pitch jumps up while it rings out, a tiny second droplet,
        // a wet tick on top and a short room.
        private static float[] ExitPlop(double[] b, SfxVar v)
        {
            double p = v.Pitch;
            AddVoice(b, 0.0, 520 * p, 1350 * v.Vary(p, 0.04, 1), 0.03, 0.0015, 0.032, 1.0, 2.0, 0.10, 0.6);
            AddVoice(b, 0.0, 170 * p, 250 * p, 0.02, 0.001, 0.02, 0.35);
            AddVoice(b, v.Vary(0.048, 0.3, 2), 950 * p, 1750 * p, 0.02, 0.001, 0.013, 0.26);
            AddNoiseBurst(b, 0.0, 3400 * p, 1.6, 0.0005, 0.004, 0.22, v.Seed(0xE1171UL));
            LowPass(b, 6000, false);
            SfxDsp.AddRoom(b, SampleRate, 0.22, 0.22);
            return Finish(b, 0.04, 0.0, false);
        }

        // The pearl merging back: a big low bubble, a smaller one right after, a soft body and a small room.
        private static float[] ReturnGloop(double[] b, SfxVar v)
        {
            double p = v.Pitch;
            AddVoice(b, 0.0, 240 * p, 540 * p, 0.07, 0.003, 0.075, 1.0, 2.0, 0.32, 0.5);
            AddVoice(b, v.Vary(0.055, 0.25, 1), 420 * p, 800 * p, 0.04, 0.002, 0.05, 0.7, 2.0, 0.15, 0.5);
            AddVoice(b, v.Vary(0.11, 0.2, 2), 700 * p, 1250 * p, 0.03, 0.0015, 0.025, 0.22);
            AddDrivenVoice(b, 0.0, 105 * p, 150 * p, 0.05, 0.004, 0.09, 0.26, 2.5, 0.2);
            LowPass(b, 3800, false);
            SfxDsp.AddRoom(b, SampleRate, 0.2, 0.3, 4200);
            return Finish(b, 0.08, 1.3, false);
        }

        // The fill wave: a whoosh of band-passed noise sweeping up under a soft major chord that glides up a little. Tier 1
        // (small capture) is short and light, tier 2 (large capture) is longer, adds the octave and two glossy bells.
        private static float[] FillSwell(double[] b, int tier)
        {
            int n = b.Length;
            double dur = (double)n / SampleRate;
            double rise = tier == 1 ? 0.16 : tier == 2 ? 0.40 : 0.26;
            var noise = new NoiseSource(0xF111UL + (ulong)tier);
            var band = new Svf();
            double[] freqs = { 523.25, 659.25, 783.99, 1046.5, 1567.98 };
            double[] amps = tier == 1 ? new[] { 0.20, 0.17, 0.14, 0.0, 0.04 }
                          : tier == 2 ? new[] { 0.20, 0.17, 0.15, 0.10, 0.06 }
                          : new[] { 0.20, 0.17, 0.15, 0.04, 0.05 };
            var phases = new double[freqs.Length];
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / SampleRate;
                double env = SwellEnvelope(t, rise, dur);
                double fc = 500.0 * Math.Pow((tier == 2 ? 3200.0 : 2600.0) / 500.0, t / dur);
                band.Process(noise.Next(), fc, 1.2, out _, out double bp, out _);
                double glide = 1.0 + 0.03 * t / dur;
                double shimmer = 1.0 + 0.06 * Math.Sin(TwoPi * 6.0 * t);
                double pad = 0.0;
                for (int k = 0; k < freqs.Length; k++)
                {
                    phases[k] += TwoPi * freqs[k] * glide / SampleRate;
                    pad += amps[k] * Math.Sin(phases[k]);
                }
                b[i] = env * (0.5 * bp + pad * shimmer);
            }
            if (tier == 2)
            {
                AddBell(b, 0.42, 2093.0, 0.16, 0.16);
                AddBell(b, 0.50, 2637.0, 0.13, 0.14);
            }
            LowPass(b, 7000, false);
            SfxDsp.AddRoom(b, SampleRate, 0.22, 0.45);
            return Finish(b, 0.08, 0.0, false);
        }

        // The pinch of a thread: a bright, fast-falling pluck over a tiny high click and a short "tsk" of noise.
        private static float[] CutSnap(double[] b, SfxVar v)
        {
            int n = b.Length;
            double p = v.Pitch;
            var noise = new NoiseSource(v.Seed(0xC07UL));
            var high = new Svf();
            var band = new Svf();
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / SampleRate;
                double x = noise.Next();
                high.Process(x, 2500, 0.7, out _, out _, out double hp);
                band.Process(x, 5200 * p, 2.0, out _, out double bp, out _);
                b[i] += 0.6 * hp * Math.Exp(-t / 0.003) + 0.35 * bp * Envelope(t, 0.0005, 0.015);
            }
            AddVoice(b, 0.0, 3400 * p, 1500 * p, 0.025, 0.0008, 0.03, 0.9, 1.48, 0.30, 0.6);
            AddVoice(b, 0.002, 900 * p, 600 * p, 0.03, 0.001, 0.045, 0.35);
            LowPass(b, 9000, false);
            SfxDsp.AddRoom(b, SampleRate, 0.16, 0.25);
            return Finish(b, 0.05, 1.6, false);
        }

        // The retraction front racing up the thread, 2 s: a soft fizzing band of noise, eight heartbeat thumps (strong,
        // weak, strong, weak: 4 per second at pitch 1) each with a glassy tick, 16 sparse crackles (8 per second instead of
        // 60) and a quiet beating drone (330 / 334 Hz, a 4 Hz beat). Every component is periodic over the loop (wrapped
        // events, filters primed over one full pass), so it joins seamlessly.
        private static float[] SparkLoop(double[] b)
        {
            int n = b.Length;
            var noise = new NoiseSource(0x5BA4CUL);
            var white = new double[n];
            for (int i = 0; i < n; i++) white[i] = noise.Next();
            var fizz = new double[n];
            var band = new Svf();
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < n; i++)
                {
                    band.Process(white[i], 3600, 1.4, out _, out double bp, out _);
                    if (pass == 1) fizz[i] = bp;
                }
            }

            var crackle = new double[n];
            var rnd = new NoiseSource(0xC4AC1EUL);
            const int crackles = 16;
            for (int c = 0; c < crackles; c++)
            {
                // Spread evenly with jitter: no clumps, no long holes.
                int at = (int)(((c + 0.2 + 0.6 * Unit(rnd)) / crackles) * n) % n;
                double amp = 0.45 + 0.55 * Unit(rnd);
                double decay = 0.0015 + 0.0025 * Unit(rnd);
                int len = (int)(decay * 8.0 * SampleRate);
                for (int i = 0; i < len; i++) crackle[(at + i) % n] += amp * Math.Exp(-(double)i / SampleRate / decay);
            }

            int period = n / SparkLoopPulses;
            for (int i = 0; i < n; i++)
            {
                double sincePulse = (double)(i % period) / SampleRate;
                double level = 0.10 + 0.11 * Envelope(sincePulse, 0.002, 0.06) + 0.6 * crackle[i];
                double t = (double)i / SampleRate;
                b[i] = fizz[i] * level
                       + 0.07 * (Math.Sin(TwoPi * 330.0 * t) + Math.Sin(TwoPi * 334.0 * t))
                       + 0.035 * Math.Sin(TwoPi * 662.0 * t);
            }
            for (int k = 0; k < SparkLoopPulses; k++)
            {
                double at = k * SparkLoopSeconds / SparkLoopPulses;
                double accent = k % 2 == 0 ? 1.0 : 0.7;
                AddVoice(b, at, 190, 115, 0.04, 0.002, 0.045, 0.34 * accent, wrap: true);
                AddVoice(b, at, 1320, 1320, 0.001, 0.001, 0.012, 0.22 * accent, 2.0, 0.10, 0.5, wrap: true);
            }
            LowPass(b, 8000, true);
            return Finish(b, 0.0, 0.8, true);
        }

        // Caught: a wet burst of low-passed noise closing down, a sinking blob, a few droplets falling back and a room.
        private static float[] CaughtSplat(double[] b, SfxVar v)
        {
            int n = b.Length;
            double p = v.Pitch;
            var noise = new NoiseSource(v.Seed(0x5B1A7UL));
            var low = new Svf();
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / SampleRate;
                double fc = 650.0 + 2400.0 * Math.Exp(-t / 0.06);
                low.Process(noise.Next(), fc, 0.9, out double lp, out _, out _);
                b[i] += lp * Envelope(t, 0.002, 0.09);
            }
            // The sinking blob keeps its pitch in every version (a lower one would fall under a phone speaker's range).
            AddDrivenVoice(b, 0.0, 240, 70, 0.12, 0.003, 0.12, 0.45, 2.5, 0.2);
            AddNoiseBurst(b, 0.0, 1300 * Math.Max(1.0, p), 1.0, 0.001, 0.05, 1.0, v.Seed(0x5B1A8UL));
            AddNoiseBurst(b, 0.004, 2300, 1.3, 0.001, 0.03, 0.55, v.Seed(0x5B1A9UL));
            var rnd = new NoiseSource(v.Seed(0xD80F5UL));
            for (int d = 0; d < 7; d++)
            {
                double at = 0.05 + 0.28 * Unit(rnd);
                double f0 = (600.0 + 400.0 * Unit(rnd)) * p;
                double ratio = 1.8 + 0.6 * Unit(rnd);
                double decay = 0.02 + 0.015 * Unit(rnd);
                AddVoice(b, at, f0, f0 * ratio, 0.02, 0.0015, decay, 0.45 * (1.0 - at / 0.4));
            }
            LowPass(b, 4200, false);
            SfxDsp.AddRoom(b, SampleRate, 0.24, 0.45, 4000);
            return Finish(b, 0.1, 1.4, false);
        }

        // A glossy two-note bell (C6 then G6), slightly inharmonic partials, a hint of vibrato, ringing in a small room.
        private static float[] RingChime(double[] b)
        {
            AddBell(b, 0.0, 1046.5, 0.7, 0.32);
            AddBell(b, 0.075, 1567.98, 0.5, 0.36);
            LowPass(b, 9000, false);
            SfxDsp.AddRoom(b, SampleRate, 0.3, 0.7, 6000);
            return Finish(b, 0.2, 0.0, false);
        }

        // The lasso closing: an accelerating train of tiny clicks over a rising swoop, ended by a bright bubble.
        private static float[] LassoZip(double[] b, SfxVar v)
        {
            int n = b.Length;
            double p = v.Pitch;
            const double sweep = 0.30;
            var clicks = new double[n];
            double tc = 0.0, interval = 0.028;
            while (tc < sweep)
            {
                int at = (int)(tc * SampleRate);
                int len = (int)(0.0025 * 8.0 * SampleRate);
                for (int i = 0; i < len && at + i < n; i++) clicks[at + i] += Math.Exp(-(double)i / SampleRate / 0.0025);
                tc += interval;
                interval = Math.Max(0.007, interval * 0.86);
            }
            var noise = new NoiseSource(v.Seed(0x21FUL));
            var band = new Svf();
            double phase = 0.0;
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / SampleRate;
                double u = Math.Min(1.0, t / sweep);
                double f = 380.0 * p * Math.Pow(1900.0 / 380.0, u);
                phase += TwoPi * f / SampleRate;
                double env;
                if (t < 0.02) env = 0.5 - 0.5 * Math.Cos(Math.PI * t / 0.02);
                else if (t < sweep) env = 1.0;
                else env = Math.Max(0.0, 1.0 - (t - sweep) / 0.06);
                band.Process(noise.Next(), 2500.0 + 3500.0 * u, 1.5, out _, out double bp, out _);
                b[i] += env * (0.35 * Math.Sin(phase) + 0.12 * Math.Sin(2.0 * phase)) + 0.5 * bp * clicks[i];
            }
            AddVoice(b, 0.31, 800 * p, 1900 * p, 0.02, 0.0015, 0.03, 0.6, 2.0, 0.10, 0.5);
            LowPass(b, 8000, false);
            SfxDsp.AddRoom(b, SampleRate, 0.2, 0.35);
            return Finish(b, 0.08, 0.6, false);
        }

        // A light wooden tick for toasts.
        private static float[] ToastTick(double[] b)
        {
            AddVoice(b, 0.0, 1900, 1760, 0.004, 0.001, 0.016, 0.8, 2.4, 0.20, 0.5);
            AddNoiseBurst(b, 0.0, 4200, 2.0, 0.0004, 0.003, 0.12, 0x70A57UL);
            LowPass(b, 6500, false);
            return Finish(b, 0.02, 0.0, false);
        }

        // A soft, rounded bubble pop for buttons and toggles: the rising bubble, a short body under it and a tiny tick.
        private static float[] UiClick(double[] b)
        {
            AddVoice(b, 0.0, 650, 1250, 0.012, 0.0012, 0.014, 1.0, 2.0, 0.10, 0.5);
            AddVoice(b, 0.0, 420, 520, 0.01, 0.001, 0.01, 0.35);
            AddNoiseBurst(b, 0.0, 3800, 1.8, 0.0004, 0.0025, 0.12, 0xC11CUL);
            LowPass(b, 5500, false);
            return Finish(b, 0.02, 0.0, false);
        }

        // A clean marimba tick (E6 with its marimba 4th partial and a soft octave below), a woody attack and a short room,
        // for the last 10 s.
        private static float[] CountdownTick(double[] b)
        {
            AddVoice(b, 0.0, 1318.5, 1318.5, 0.001, 0.0015, 0.05, 0.8, 3.93, 0.16, 0.3);
            AddVoice(b, 0.0, 659.25, 659.25, 0.001, 0.002, 0.035, 0.22);
            AddNoiseBurst(b, 0.0, 2600, 1.4, 0.0004, 0.003, 0.18, 0xC0DEUL);
            LowPass(b, 7000, false);
            SfxDsp.AddRoom(b, SampleRate, 0.2, 0.35);
            return Finish(b, 0.05, 0.0, false);
        }

        // Win: a rising C major arpeggio of liquid notes (each slides up into pitch), the last one held with a fifth under
        // it, two sparkles on top, ringing in a small room.
        private static float[] WinJingle(double[] b)
        {
            double[] at = { 0.0, 0.10, 0.20 };
            double[] f = { 523.25, 659.25, 783.99 };
            for (int k = 0; k < at.Length; k++) AddVoice(b, at[k], f[k] * 0.88, f[k], 0.03, 0.004, 0.22, 0.55, 2.0, 0.25, 0.5);
            AddVoice(b, 0.32, 1046.5 * 0.88, 1046.5, 0.03, 0.004, 0.55, 0.7, 2.0, 0.25, 0.5, 0.004, 5.5);
            AddVoice(b, 0.32, 783.99 * 0.9, 783.99, 0.03, 0.006, 0.5, 0.3, 2.0, 0.15, 0.5);
            AddVoice(b, 0.40, 2093.0, 2093.0, 0.001, 0.003, 0.25, 0.12, 1.5, 0.30, 0.5);
            AddVoice(b, 0.52, 2637.0, 2637.0, 0.001, 0.003, 0.22, 0.09, 1.5, 0.30, 0.5);
            LowPass(b, 7000, false);
            SfxDsp.AddRoom(b, SampleRate, 0.28, 0.8);
            return Finish(b, 0.35, 0.5, false);
        }

        // ------------------------------------------------------------------------------------------------------------
        // The defeat moment (2026-12-03, designer feedback "the sound when you lose is really lame"). One phrase for every
        // biome: four soft FM mallet notes (a vibraphone-like bar: a 1:1 FM pair whose index falls fast, so the attack is
        // bright and the ring mellow, a twin detuned by 3 cents for a slow shimmer, a faint 4x partial for the "ding"),
        // falling Eb5, D5, Bb4 then resolving up to C5 over a soft C minor bed (G4, Eb4), the last bar with a gentle 5 Hz
        // tremolo. A low-pass sweeps from 6 kHz down to 1.8 kHz along the phrase (the light dims), a soft echo (210 ms,
        // damped) and the small room give it a tail. No pitch sag, no buzzer: disappointed, but resolved and pleasant.
        // LoseJingle is this phrase alone (a defeat at time up); Defeat (the human's own elimination) puts a short impact
        // with body in front of it: a bent low thump (140 to 58 Hz, its harmonics carry it on a phone), a woody knock and
        // a soft, closing burst of low-passed noise. Sfx plays the biome's caught clip under it, lower and softer, as the
        // biome's colour, and no second jingle when the results appear.

        /// <summary>Seconds from the start of the Defeat clip to the first note of the phrase (after the impact).</summary>
        public const double DefeatPhraseStart = 0.24;

        // Notes of the phrase: onset (s, from the phrase start), frequency (Hz), level and decay time constant (s).
        private static readonly double[] PhraseAt = { 0.0, 0.17, 0.34, 0.56 };
        private static readonly double[] PhraseHz = { 622.25, 587.33, 466.16, 523.25 };
        private static readonly double[] PhraseAmp = { 0.40, 0.36, 0.36, 0.46 };
        private static readonly double[] PhraseDecay = { 0.26, 0.26, 0.30, 0.50 };

        // Lose (a defeat at time up): the defeat phrase alone.
        private static float[] LoseJingle(double[] b)
        {
            const double start = 0.02;
            AddDefeatPhrase(b, start, 1.0);
            DefeatTail(b, start);
            return Finish(b, 0.3, 1.2, false);
        }

        // Defeat (the human's own elimination): the impact, then the defeat phrase.
        private static float[] Defeat(double[] b)
        {
            AddDefeatImpact(b);
            AddDefeatPhrase(b, DefeatPhraseStart, DefeatPhraseGain);
            DefeatTail(b, DefeatPhraseStart);
            return Finish(b, 0.3, 1.2, false);
        }

        /// <summary>The impact of the defeat: a bent low thump, a woody knock and a soft closing burst of noise.</summary>
        private static void AddDefeatImpact(double[] b)
        {
            int n = Math.Min(b.Length, (int)(0.4 * SampleRate));
            var noise = new NoiseSource(0xDEFE47UL);
            var low = new Svf();
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / SampleRate;
                double fc = 900.0 + 2600.0 * Math.Exp(-t / 0.05);
                low.Process(noise.Next(), fc, 0.8, out double lp, out _, out _);
                b[i] += 1.1 * lp * Envelope(t, 0.004, 0.07);
            }
            AddDrivenVoice(b, 0.0, 170, 70, 0.08, 0.004, 0.10, 0.40, 3.2, 0.25);
            AddVoice(b, 0.0, 540, 300, 0.05, 0.002, 0.07, 0.58, 2.0, 0.45, 0.5);
            AddNoiseBurst(b, 0.0, 1800, 1.0, 0.0015, 0.014, 0.42, 0xDEFE48UL);
        }

        /// <summary>Level of the phrase against the impact in the Defeat clip (the phrase alone in LoseJingle is at 1).</summary>
        private const double DefeatPhraseGain = 1.35;

        /// <summary>The four mallet notes and the soft C minor bed under the last one, from start seconds, at gain.</summary>
        private static void AddDefeatPhrase(double[] b, double start, double gain)
        {
            for (int k = 0; k < PhraseAt.Length; k++)
            {
                bool last = k == PhraseAt.Length - 1;
                AddMallet(b, start + PhraseAt[k], PhraseHz[k], gain * PhraseAmp[k], PhraseDecay[k], last ? 0.12 : 0.0);
            }
            double end = start + PhraseAt[PhraseAt.Length - 1];
            AddMallet(b, end + 0.012, 392.0, gain * 0.20, 0.46, 0.12);
            AddMallet(b, end + 0.024, 311.13, gain * 0.15, 0.42, 0.12);
        }

        /// <summary>The low-pass sweep along the phrase (from start), the soft echo and the room.</summary>
        private static void DefeatTail(double[] b, double start)
        {
            int n = b.Length;
            double dur = (double)n / SampleRate;
            var svf = new Svf();
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / SampleRate;
                double u = t <= start ? 0.0 : Math.Min(1.0, (t - start) / Math.Max(dur - start, 1e-3));
                double fc = 6000.0 * Math.Pow(1800.0 / 6000.0, u);
                svf.Process(b[i], fc, 0.7071, out double lp, out _, out _);
                b[i] = lp;
            }
            SfxDsp.AddEcho(b, SampleRate, 0.21, 0.28, 0.24, 2600.0);
            SfxDsp.AddRoom(b, SampleRate, 0.3, 0.9, 4200);
        }

        /// <summary>
        /// A soft FM mallet bar at f: a 1:1 FM pair whose index falls from 1.6 to 0.25 (bright strike, mellow ring), a twin
        /// 3 cents up at 45 %, a faint 4x partial that dies fast; 5 ms raised-cosine attack, exponential decay, optional
        /// tremolo depth at 5 Hz. Written from at seconds until it is 70 dB down or the buffer ends.
        /// </summary>
        private static void AddMallet(double[] b, double at, double f, double amp, double decay, double tremolo)
        {
            int start = (int)Math.Round(at * SampleRate);
            int length = Math.Min((int)Math.Ceiling((0.005 + decay * 8.0) * SampleRate), b.Length - start);
            double twin = f * Math.Pow(2.0, 3.0 / 1200.0);
            double pc = 0.0, pm = 0.0, pt = 0.0, ptm = 0.0, p4 = 0.0;
            for (int i = 0; i < length; i++)
            {
                double t = (double)i / SampleRate;
                double env = Envelope(t, 0.005, decay);
                if (tremolo > 0.0) env *= 1.0 - tremolo * (0.5 - 0.5 * Math.Cos(TwoPi * 5.0 * t));
                double index = 0.25 + 1.35 * Math.Exp(-t / 0.06);
                pc += TwoPi * f / SampleRate;
                pm += TwoPi * f / SampleRate;
                pt += TwoPi * twin / SampleRate;
                ptm += TwoPi * twin / SampleRate;
                p4 += TwoPi * f * 4.0 / SampleRate;
                double v = Math.Sin(pc + index * Math.Sin(pm)) + 0.45 * Math.Sin(pt + index * Math.Sin(ptm))
                           + 0.08 * Math.Exp(-t / 0.05) * Math.Sin(p4);
                b[start + i] += amp * env * v / 1.45;
            }
        }

        // Loop lost (contract 24): the saved pearl merges home but the loop is gone. A soft descending double bloop (the
        // merge, sagging) over a faint evaporating fizz with a few tiny rising bubbles that fade out: gentle, not a failure
        // sting.
        private static float[] LoopLost(double[] b, SfxVar v)
        {
            int n = b.Length;
            double p = v.Pitch;
            AddVoice(b, 0.0, 620 * p, 330 * p, 0.20, 0.004, 0.10, 0.75, 2.0, 0.12, 0.5);
            AddVoice(b, 0.13, 430 * p, 235 * p, 0.18, 0.004, 0.09, 0.5, 2.0, 0.08, 0.5);
            var noise = new NoiseSource(v.Seed(0x10057UL));
            var band = new Svf();
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / SampleRate;
                band.Process(noise.Next(), 4200.0 - 1600.0 * Math.Min(1.0, t / 0.5), 1.6, out _, out double bp, out _);
                double env = t < 0.08 ? 0.5 - 0.5 * Math.Cos(Math.PI * t / 0.08) : Math.Exp(-(t - 0.08) / 0.16);
                b[i] += 0.16 * bp * env;
            }
            var rnd = new NoiseSource(v.Seed(0xE7A9UL));
            for (int d = 0; d < 6; d++)
            {
                double at = 0.14 + 0.32 * Unit(rnd);
                double f0 = 1300.0 + 900.0 * Unit(rnd);
                AddVoice(b, at, f0, f0 * 1.7, 0.015, 0.001, 0.012 + 0.01 * Unit(rnd), 0.16 * (1.0 - (at - 0.14) / 0.4));
            }
            LowPass(b, 6000, false);
            SfxDsp.AddRoom(b, SampleRate, 0.2, 0.4);
            return Finish(b, 0.14, 0.6, false);
        }

        // Grow (wave D-2, the liquid set's optional Grow clip): the puddle creeps outward. A slow, soft swell of
        // band-passed noise drifting up (a wet surface spreading) with a few tiny bubbles rising through it. Played at
        // -18 dB, so it stays a texture under the game.
        private static float[] GrowCreep(double[] b, SfxVar v)
        {
            int n = b.Length;
            double dur = (double)n / SampleRate;
            double p = v.Pitch;
            var noise = new NoiseSource(v.Seed(0x6A0C3UL));
            var band = new Svf();
            var band2 = new Svf();
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / SampleRate;
                double env = SwellEnvelope(t, 0.22, dur);
                double x = noise.Next();
                band.Process(x, 1100.0 * p * Math.Pow(2.0, t / dur), 2.2, out _, out double bp, out _);
                band2.Process(x, (2600.0 + 600.0 * t / dur) * p, 3.0, out _, out double bp2, out _);
                b[i] += env * (0.9 * bp + 0.35 * bp2);
            }
            var rnd = new NoiseSource(v.Seed(0x6A0C4UL));
            for (int d = 0; d < 7; d++)
            {
                double at = 0.04 + 0.42 * Unit(rnd);
                double f0 = (800.0 + 700.0 * Unit(rnd)) * p;
                AddVoice(b, at, f0, f0 * 1.6, 0.02, 0.0015, 0.018 + 0.012 * Unit(rnd), 0.18 * SwellEnvelope(at, 0.22, dur));
            }
            LowPass(b, 5200, false);
            return Finish(b, 0.08, 0.4, false);
        }

        // Inherit swell (wave D-2, KillInheritance): the rival's domain pours into yours. A broad noise whoosh sweeping up
        // under a bright major chord that glides up a fourth while it swells, crowned by a glossy two-note sparkle.
        private static float[] KillInherit(double[] b)
        {
            int n = b.Length;
            double dur = 0.72;
            var noise = new NoiseSource(0x14E21UL);
            var band = new Svf();
            double[] freqs = { 523.25, 659.25, 783.99, 1046.5 };
            double[] amps = { 0.20, 0.18, 0.16, 0.10 };
            var phases = new double[freqs.Length];
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / SampleRate;
                double env = t < dur ? SwellEnvelope(t, 0.30, dur) : 0.0;
                double fc = 600.0 * Math.Pow(3400.0 / 600.0, Math.Min(1.0, t / 0.5));
                band.Process(noise.Next(), fc, 1.1, out _, out double bp, out _);
                double glide = 1.0 + 0.335 * (1.0 - Math.Exp(-t / 0.18));
                double pad = 0.0;
                for (int k = 0; k < freqs.Length; k++)
                {
                    phases[k] += TwoPi * freqs[k] * glide / SampleRate;
                    pad += amps[k] * Math.Sin(phases[k]);
                }
                b[i] = env * (0.5 * bp + pad);
            }
            AddBell(b, 0.30, 2093.0, 0.22, 0.18);
            AddBell(b, 0.38, 2793.8, 0.18, 0.16);
            LowPass(b, 8000, false);
            SfxDsp.AddRoom(b, SampleRate, 0.26, 0.6);
            return Finish(b, 0.14, 0.5, false);
        }

        // Speed-up zip (wave D-2, KillSpeedBoost): a quick upward zip (a gliding tone with its octave, over band noise
        // sweeping up) ending in a short bright tick.
        private static float[] SpeedUp(double[] b, SfxVar v)
        {
            int n = b.Length;
            double p = v.Pitch;
            const double sweep = 0.22;
            var noise = new NoiseSource(v.Seed(0x5BEEDUL));
            var band = new Svf();
            double phase = 0.0;
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / SampleRate;
                double u = Math.Min(1.0, t / sweep);
                double f = 560.0 * p * Math.Pow(2600.0 / 560.0, u * u);
                phase += TwoPi * f / SampleRate;
                double env;
                if (t < 0.015) env = 0.5 - 0.5 * Math.Cos(Math.PI * t / 0.015);
                else if (t < sweep) env = 0.7 + 0.3 * u;
                else env = Math.Exp(-(t - sweep) / 0.035);
                band.Process(noise.Next(), 1800.0 + 4200.0 * u, 1.6, out _, out double bp, out _);
                b[i] += env * (0.42 * Math.Sin(phase) + 0.16 * Math.Sin(2.0 * phase) + 0.35 * bp);
            }
            AddVoice(b, sweep - 0.005, 2400 * p, 3100 * p, 0.01, 0.0008, 0.02, 0.5, 2.0, 0.15, 0.5);
            LowPass(b, 9000, false);
            SfxDsp.AddRoom(b, SampleRate, 0.18, 0.3);
            return Finish(b, 0.06, 0.8, false);
        }

        // Shield shimmer (wave D-2, KillShield): a glossy glass film closing around the pearl. Three detuned high partials
        // (G6, C7, E7) with a slow vibrato and a 14 Hz amplitude shimmer, a soft breathy band of noise, a gentle swell
        // in and a long fade in a small room. Sfx plays it pitched down and softer when the shield ends.
        private static float[] ShieldShimmer(double[] b)
        {
            int n = b.Length;
            double dur = (double)n / SampleRate;
            double[] freqs = { 1567.98, 2093.0, 2637.0, 1571.5 };
            double[] amps = { 0.30, 0.24, 0.16, 0.20 };
            double[] rates = { 5.1, 6.3, 7.4, 5.7 };
            var phases = new double[freqs.Length];
            var noise = new NoiseSource(0x541E1DUL);
            var band = new Svf();
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / SampleRate;
                double env = t < 0.07 ? Math.Pow(Math.Sin(0.5 * Math.PI * t / 0.07), 2.0) : Math.Exp(-(t - 0.07) / 0.28);
                double shimmer = 0.72 + 0.28 * Math.Sin(TwoPi * 14.0 * t);
                double tone = 0.0;
                for (int k = 0; k < freqs.Length; k++)
                {
                    phases[k] += TwoPi * freqs[k] * (1.0 + 0.004 * Math.Sin(TwoPi * rates[k] * t)) / SampleRate;
                    tone += amps[k] * Math.Sin(phases[k]);
                }
                band.Process(noise.Next(), 5200.0 - 1400.0 * t / dur, 2.4, out _, out double bp, out _);
                b[i] += env * (shimmer * tone + 0.22 * bp);
            }
            AddVoice(b, 0.0, 900, 1800, 0.05, 0.002, 0.04, 0.35, 2.0, 0.12, 0.5);
            LowPass(b, 9000, false);
            SfxDsp.AddRoom(b, SampleRate, 0.24, 0.6, 6500);
            return Finish(b, 0.18, 0.3, false);
        }

        // Bomb boom (rule v2.5, BombExploded), layered: a bright crack at the onset, the blast (low-passed noise whose
        // cutoff closes fast), a low thump falling from 150 to 42 Hz (bent so a phone speaker plays its harmonics,
        // feel-04), a fluttering mid rumble that rolls off over half a second, a few debris ticks falling off, all in a
        // room. The blast carries the loudest 100 ms, so the phone high-pass costs little.
        private static float[] BombBoom(double[] b, SfxVar v)
        {
            int n = b.Length;
            double p = v.Pitch;
            var noise = new NoiseSource(v.Seed(0xB0B1UL));
            var low = new Svf();
            var rumble = new Svf();
            var rumbleNoise = new NoiseSource(v.Seed(0xB0B5UL));
            double flutterRate = v.Vary(11.0, 0.2, 1);
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / SampleRate;
                double fc = (900.0 + 5600.0 * Math.Exp(-t / 0.07)) * p;
                low.Process(noise.Next(), fc, 0.85, out double lp, out _, out _);
                b[i] += 1.2 * lp * Envelope(t, 0.002, 0.12);
                rumble.Process(rumbleNoise.Next(), 620.0 * p, 0.9, out _, out double rb, out _);
                double flutter = 0.75 + 0.25 * Math.Sin(TwoPi * flutterRate * t);
                b[i] += 0.9 * rb * Envelope(t - 0.02, 0.03, 0.22) * flutter;
            }
            AddDrivenVoice(b, 0.0, 150 * p, 42 * p, 0.12, 0.003, 0.16, 0.7, 2.5, 0.2);
            AddNoiseBurst(b, 0.0, 2400 * p, 1.1, 0.0005, 0.012, 0.7, v.Seed(0xB0B2UL));
            AddTicks(b, 0.0, 0.12, 6, v.Seed(0xB0B3UL), 0.4, 3000, 1.2);
            AddTicks(b, 0.10, 0.45, 8, v.Seed(0xB0B4UL), 0.16, 2200, 1.0);
            LowPass(b, 9000, false);
            SfxDsp.AddRoom(b, SampleRate, 0.3, 0.8, 4500);
            return Finish(b, 0.25, 1.5, false);
        }

        // Coin chime (bonus level, a coin picked up): a bright, quick two-note "ti-ding", E6 then B6 (a fifth up, both above
        // RingChime's C6 and G6). The first note is a short pluck with an odd partial (a little square-wave bite), the second
        // a glossy bell; a tiny metallic tick at the onset and a short bright room. 2026-12-03: the level now streams
        // thousands of coins (up to 5 chimes per second for 30 s, Sfx.CoinMinIntervalSeconds apart at most), so the chime is
        // softened for repetition: a 3 ms attack instead of 1 ms, a quieter and rounder tick, a shorter bell (0.11 s time
        // constant instead of 0.16) and a drier, shorter room, in 0.36 s instead of 0.5 s, so two chimes overlap at most.
        private static float[] CoinChime(double[] b)
        {
            AddVoice(b, 0.0, 1318.51, 1318.51, 0.001, 0.003, 0.045, 0.55, 3.0, 0.2, 0.5);
            AddBell(b, 0.065, 1975.53, 0.7, 0.11);
            AddNoiseBurst(b, 0.0, 5200, 1.6, 0.001, 0.002, 0.06, 0xC01AUL);
            LowPass(b, 8000, false);
            SfxDsp.AddRoom(b, SampleRate, 0.16, 0.3, 6000);
            return Finish(b, 0.06, 0.0, false);
        }

        // ------------------------------------------------------------------------------------------------------------
        // DSP helpers.

        /// <summary>Raised-cosine attack then exponential decay (time constant decay).</summary>
        private static double Envelope(double t, double attack, double decay)
        {
            if (t < 0.0) return 0.0;
            if (t < attack) return 0.5 - 0.5 * Math.Cos(Math.PI * t / attack);
            return Math.Exp(-(t - attack) / decay);
        }

        private static double SwellEnvelope(double t, double rise, double duration)
        {
            if (t < rise)
            {
                double s = Math.Sin(0.5 * Math.PI * t / rise);
                return s * s;
            }
            double c = Math.Cos(0.5 * Math.PI * Math.Min(1.0, (t - rise) / (duration - rise)));
            return c * c;
        }

        /// <summary>
        /// Adds a sine voice from startSeconds: pitch glides exponentially from fStart to fEnd (95 % there after
        /// glideSeconds), raised-cosine attack then exponential decay, an optional partial (ratio x the fundamental's
        /// phase, so it follows the glide) with its own decay, optional vibrato. With wrap the voice is written modulo
        /// the buffer (loops).
        /// </summary>
        private static void AddVoice(double[] b, double startSeconds, double fStart, double fEnd, double glideSeconds,
                                     double attack, double decay, double amp, double partialRatio = 0.0,
                                     double partialAmp = 0.0, double partialDecayScale = 1.0, double vibratoDepth = 0.0,
                                     double vibratoHz = 0.0, bool wrap = false)
        {
            int start = (int)Math.Round(startSeconds * SampleRate);
            int length = (int)Math.Ceiling((attack + decay * 9.0) * SampleRate);
            length = wrap ? Math.Min(length, b.Length) : Math.Min(length, b.Length - start);
            double tau = Math.Max(glideSeconds / 3.0, 1e-5);
            double partialDecay = Math.Max(decay * partialDecayScale, 1e-5);
            double phase = 0.0;
            for (int i = 0; i < length; i++)
            {
                double t = (double)i / SampleRate;
                double f = fEnd + (fStart - fEnd) * Math.Exp(-t / tau);
                if (vibratoDepth > 0.0) f *= 1.0 + vibratoDepth * Math.Sin(TwoPi * vibratoHz * t);
                phase += TwoPi * f / SampleRate;
                double v = Envelope(t, attack, decay) * Math.Sin(phase);
                if (partialAmp != 0.0) v += partialAmp * Envelope(t, attack, partialDecay) * Math.Sin(partialRatio * phase);
                int k = start + i;
                if (wrap) k %= b.Length;
                if (k < 0 || k >= b.Length) continue;
                b[k] += amp * v;
            }
        }

        /// <summary>
        /// Adds a sine voice (AddVoice without a partial) bent by an asymmetric tanh: a drive about 2.5 and a small bias
        /// give the voice 2nd to 4th harmonics, which a phone speaker plays when it cannot play the fundamental (feel-04).
        /// The bent voice peaks at amp and still starts and ends on zero.
        /// </summary>
        private static void AddDrivenVoice(double[] b, double startSeconds, double fStart, double fEnd, double glideSeconds,
                                           double attack, double decay, double amp, double drive, double bias)
        {
            var v = new double[b.Length];
            AddVoice(v, startSeconds, fStart, fEnd, glideSeconds, attack, decay, 1.0);
            Bend(v, drive, bias);
            for (int i = 0; i < b.Length; i++) b[i] += amp * v[i];
        }

        /// <summary>Asymmetric tanh in place (0 stays 0, |x| &lt;= 1 maps into [-1, 1]).</summary>
        private static void Bend(double[] v, double drive, double bias)
        {
            double off = Math.Tanh(drive * bias);
            double norm = Math.Max(Math.Tanh(drive * (1.0 + bias)) - off, off - Math.Tanh(drive * (bias - 1.0)));
            for (int i = 0; i < v.Length; i++) v[i] = (Math.Tanh(drive * (v[i] + bias)) - off) / norm;
        }

        /// <summary>
        /// count short band-passed noise ticks (1 to 3 ms each, center 0.75x to 1.25x) between from and from + span
        /// seconds, denser at the start: the 1.5 to 3 kHz click layer a phone speaker plays (feel-04).
        /// </summary>
        private static void AddTicks(double[] b, double from, double span, int count, ulong seed, double amp, double center, double q)
        {
            var rnd = new NoiseSource(seed);
            var src = new NoiseSource(seed ^ 0x5DEECE66DUL);
            for (int c = 0; c < count; c++)
            {
                double u = Unit(rnd);
                double at = from + span * u * u;
                double a = amp * (0.5 + 0.5 * Unit(rnd)) * (1.0 - 0.5 * u);
                double decay = 0.001 + 0.002 * Unit(rnd);
                double fc = center * (0.75 + 0.5 * Unit(rnd));
                int start = (int)Math.Round(at * SampleRate);
                int len = (int)(decay * 9.0 * SampleRate);
                var band = new Svf();
                for (int i = 0; i < len && start + i < b.Length; i++)
                {
                    band.Process(src.Next(), fc, q, out _, out double bp, out _);
                    b[start + i] += a * bp * Math.Exp(-(double)i / SampleRate / decay);
                }
            }
        }

        /// <summary>A burst of band-passed noise (center Hz, Q) from startSeconds with an attack / decay envelope.</summary>
        private static void AddNoiseBurst(double[] b, double startSeconds, double center, double q, double attack, double decay,
                                          double amp, ulong seed)
        {
            var noise = new NoiseSource(seed);
            var band = new Svf();
            int start = (int)Math.Round(startSeconds * SampleRate);
            int length = Math.Min((int)Math.Ceiling((attack + decay * 9.0) * SampleRate), b.Length - start);
            for (int i = 0; i < length; i++)
            {
                double t = (double)i / SampleRate;
                band.Process(noise.Next(), center, q, out _, out double bp, out _);
                b[start + i] += amp * bp * Envelope(t, attack, decay);
            }
        }

        private static void AddBell(double[] b, double at, double f, double amp, double decay)
        {
            AddVoice(b, at, f, f, 0.001, 0.003, decay, amp, 2.0, 0.35, 0.55, 0.002, 6.0);
            AddVoice(b, at, f * 2.76, f * 2.76, 0.001, 0.002, decay * 0.35, amp * 0.22);
            AddVoice(b, at, f * 5.4, f * 5.4, 0.001, 0.001, decay * 0.15, amp * 0.08);
        }

        /// <summary>12 dB/octave low-pass (state-variable filter, Q 0.707) in place; circular primes it over one pass (loops).</summary>
        private static void LowPass(double[] b, double cutoff, bool circular)
        {
            var svf = new Svf();
            if (circular)
            {
                for (int i = 0; i < b.Length; i++) svf.Process(b[i], cutoff, 0.7071, out _, out _, out _);
            }
            for (int i = 0; i < b.Length; i++)
            {
                svf.Process(b[i], cutoff, 0.7071, out double lp, out _, out _);
                b[i] = lp;
            }
        }

        /// <summary>
        /// Fades (one-shots: 0.8 ms raised-cosine fade in, raised-cosine fade out ending on an exact zero), optional
        /// tanh saturation (drive &gt; 0, a soft glossy squeeze of the transients), then normalization to PeakTarget.
        /// </summary>
        private static float[] Finish(double[] b, double fadeOutSeconds, double drive, bool loop)
        {
            int n = b.Length;
            if (!loop && n >= 4)
            {
                int fadeIn = Math.Max(1, Math.Min(n / 4, (int)(0.0008 * SampleRate)));
                for (int i = 0; i < fadeIn; i++) b[i] *= 0.5 - 0.5 * Math.Cos(Math.PI * i / fadeIn);
                int fadeOut = Math.Max(2, Math.Min(n / 2, (int)Math.Round(fadeOutSeconds * SampleRate)));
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
            double scale = peak > 1e-12 ? PeakTarget / peak : 0.0;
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

        private static double Unit(NoiseSource rnd)
        {
            return rnd.Next() * 0.5 + 0.5;
        }

        /// <summary>xorshift64 white noise in [-1, 1), deterministic per seed.</summary>
        private sealed class NoiseSource
        {
            private ulong state;

            public NoiseSource(ulong seed)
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

            public void Process(double x, double cutoff, double q, out double lp, out double bp, out double hp)
            {
                double fc = Math.Min(Math.Max(cutoff, 10.0), SampleRate * 0.45);
                double g = Math.Tan(Math.PI * fc / SampleRate);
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
