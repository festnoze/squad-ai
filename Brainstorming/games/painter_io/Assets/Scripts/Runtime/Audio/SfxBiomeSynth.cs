// New biomes Air and Virus (2026-12, brief U1): the DSP building blocks of the AirSfx and VirusSfx clip sets. They are the
// same blocks as the private helpers of FireSfx and ElectricSfx (xorshift noise, Zavalishin state-variable filter, raised
// cosine envelopes, gliding sine voices, tanh-bent voices for phone speakers, band-passed ticks, the Finish that fades a
// one-shot to an exact zero and normalizes to SfxSynth.PeakTarget), gathered once so the two new sets share them, plus
// a bubble blip (a sine whose pitch rises or falls as it rings, the core of both new palettes).
// Pure C# in doubles, no UnityEngine API and no shared mutable state: a worker thread may run it, and the same call gives
// the same samples on every platform.
using System;

namespace PainterIO.Runtime
{
    /// <summary>xorshift64 white noise in [-1, 1), deterministic per seed.</summary>
    internal sealed class SfxNoise
    {
        private ulong state;

        public SfxNoise(ulong seed)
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

        /// <summary>A number in [0, 1).</summary>
        public double Unit()
        {
            return Next() * 0.5 + 0.5;
        }
    }

    /// <summary>Topology-preserving state-variable filter (Zavalishin), stable under per-sample cutoff changes.</summary>
    internal struct SfxSvf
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

    /// <summary>
    /// The synthesizer of one clip of a biome set: a mono buffer of doubles at one sample rate, one version (SfxVar) and the
    /// shared layers. A subclass writes the layers of each clip, then calls Finish.
    /// </summary>
    internal abstract class SfxBiomeSynth
    {
        protected const double TwoPi = 2.0 * Math.PI;

        protected readonly int rate;
        protected readonly double[] b;
        protected readonly SfxVar v;

        protected SfxBiomeSynth(int sampleRate, int samples, SfxVar variant)
        {
            rate = sampleRate;
            b = new double[samples];
            v = variant;
        }

        protected int N => b.Length;

        /// <summary>Seconds of the buffer length.</summary>
        protected double Seconds => (double)b.Length / rate;

        protected double T(int i) => (double)i / rate;

        // ---- envelopes ---------------------------------------------------------------------------------------------

        /// <summary>Raised-cosine attack, then exponential decay; 0 before t = 0.</summary>
        protected static double Env(double t, double attack, double decay)
        {
            if (t < 0.0) return 0.0;
            if (t < attack) return 0.5 - 0.5 * Math.Cos(Math.PI * t / attack);
            return Math.Exp(-(t - attack) / decay);
        }

        /// <summary>A sin^2 rise over rise seconds, then a cos^2 fall that reaches 0 at duration.</summary>
        protected static double Swell(double t, double rise, double duration)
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

        // ---- voices ------------------------------------------------------------------------------------------------

        /// <summary>
        /// A sine voice gliding exponentially from fStart to fEnd (95 % after glideSeconds), raised-cosine attack and
        /// exponential decay, with an optional partial; wrap writes it modulo the buffer (loops).
        /// </summary>
        protected void Voice(double startSeconds, double fStart, double fEnd, double glideSeconds, double attack, double decay,
                             double amp, double partialRatio = 0.0, double partialAmp = 0.0, double partialDecayScale = 1.0,
                             bool wrap = false)
        {
            VoiceInto(b, startSeconds, fStart, fEnd, glideSeconds, attack, decay, amp, partialRatio, partialAmp, partialDecayScale, wrap);
        }

        private void VoiceInto(double[] target, double startSeconds, double fStart, double fEnd, double glideSeconds, double attack,
                               double decay, double amp, double partialRatio, double partialAmp, double partialDecayScale, bool wrap)
        {
            int n = target.Length;
            int start = (int)Math.Round(startSeconds * rate);
            int length = (int)Math.Ceiling((attack + decay * 9.0) * rate);
            length = wrap ? Math.Min(length, n) : Math.Min(length, n - start);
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
                if (wrap) k = ((k % n) + n) % n;
                if (k < 0 || k >= n) continue;
                target[k] += amp * val;
            }
        }

        /// <summary>
        /// A sine voice bent by an asymmetric tanh (drive about 2.5, a small bias): 2nd to 4th harmonics a phone speaker
        /// plays when it cannot play the fundamental (wave C feel-04). wrap writes it modulo the buffer (loops).
        /// </summary>
        protected void DrivenVoice(double startSeconds, double fStart, double fEnd, double glideSeconds, double attack,
                                   double decay, double amp, double drive, double bias, bool wrap = false)
        {
            var tmp = new double[N];
            VoiceInto(tmp, startSeconds, fStart, fEnd, glideSeconds, attack, decay, 1.0, 0.0, 0.0, 1.0, wrap);
            Bend(tmp, drive, bias);
            for (int i = 0; i < N; i++) b[i] += amp * tmp[i];
        }

        /// <summary>
        /// In place: x mapped through an asymmetric tanh, 0 kept at 0 and the peak of a unit sine kept at about 1 (the
        /// curve of DrivenVoice, usable on a sum of voices).
        /// </summary>
        protected static void Bend(double[] x, double drive, double bias)
        {
            double off = Math.Tanh(drive * bias);
            double norm = Math.Max(Math.Tanh(drive * (1.0 + bias)) - off, off - Math.Tanh(drive * (bias - 1.0)));
            for (int i = 0; i < x.Length; i++) x[i] = (Math.Tanh(drive * (x[i] + bias)) - off) / norm;
        }

        /// <summary>
        /// A bubble blip at at seconds: a sine of freq Hz whose pitch moves by glide (0.8 = up 80 %, -0.3 = down 30 %) as it
        /// rings, 1.2 ms raised-cosine attack and an exponential decay. A rising glide is the bubble that pops free (Minnaert
        /// resonance), a falling one the wet collapse of a squelch. wrap writes it modulo the buffer (loops).
        /// </summary>
        protected void Bubble(double at, double freq, double amp, double decay, double glide, bool wrap = false)
        {
            int start = (int)Math.Round(at * rate);
            const double attack = 0.0012;
            int length = (int)Math.Ceiling((attack + decay * 8.0) * rate);
            length = wrap ? Math.Min(length, N) : Math.Min(length, N - start);
            double tau = Math.Max(decay * 1.5, 1e-4);
            double phase = 0.0;
            for (int i = 0; i < length; i++)
            {
                double t = (double)i / rate;
                double f = freq * (1.0 + glide * (1.0 - Math.Exp(-t / tau)));
                phase += TwoPi * f / rate;
                int k = start + i;
                if (wrap) k = ((k % N) + N) % N;
                if (k < 0 || k >= N) continue;
                b[k] += amp * Env(t, attack, decay) * Math.Sin(phase);
            }
        }

        // ---- noise layers ------------------------------------------------------------------------------------------

        /// <summary>
        /// count short band-passed noise ticks (1 to 3 ms, center 0.75x to 1.25x) between from and from + span seconds,
        /// denser at the start: the 1.5 to 3 kHz click layer a phone speaker plays (feel-04).
        /// </summary>
        protected void Ticks(double from, double span, int count, ulong seed, double amp, double center, double q)
        {
            var rnd = new SfxNoise(seed);
            var src = new SfxNoise(seed ^ 0x5DEECE66DUL);
            for (int c = 0; c < count; c++)
            {
                double u = rnd.Unit();
                double at = from + span * u * u;
                double a = amp * (0.5 + 0.5 * rnd.Unit()) * (1.0 - 0.5 * u);
                double decay = 0.001 + 0.002 * rnd.Unit();
                double fc = center * (0.75 + 0.5 * rnd.Unit());
                int start = (int)Math.Round(at * rate);
                int len = (int)(decay * 9.0 * rate);
                var band = new SfxSvf();
                for (int i = 0; i < len && start + i < N; i++)
                {
                    if (start + i < 0) continue;
                    band.Process(src.Next(), fc, q, rate, out _, out double bp, out _);
                    b[start + i] += a * bp * Math.Exp(-(double)i / rate / decay);
                }
            }
        }

        /// <summary>A click: a few milliseconds of high-passed noise (above hpHz) with a sharp decay.</summary>
        protected void Click(double atSeconds, double amp, double decay, ulong seed, double hpHz = 1800.0)
        {
            var noise = new SfxNoise(seed);
            var high = new SfxSvf();
            int start = (int)Math.Round(atSeconds * rate);
            int length = (int)Math.Ceiling(decay * 9.0 * rate);
            for (int i = 0; i < length; i++)
            {
                int k = start + i;
                if (k < 0) continue;
                if (k >= N) break;
                high.Process(noise.Next(), hpHz, 0.7, rate, out _, out _, out double hp);
                b[k] += amp * hp * Math.Exp(-(double)i / rate / decay);
            }
        }

        /// <summary>
        /// A noise burst through a band-pass whose center glides exponentially from fStart to fEnd (95 % after glide
        /// seconds), shaped by Env(attack, decay), from at seconds to the end of the buffer.
        /// </summary>
        protected void SweptBand(double at, double fStart, double fEnd, double glide, double q, double attack, double decay,
                                 double amp, ulong seed)
        {
            var noise = new SfxNoise(seed);
            var band = new SfxSvf();
            int start = Math.Max(0, (int)Math.Round(at * rate));
            double tau = Math.Max(glide / 3.0, 1e-5);
            int end = Math.Min(N, start + (int)Math.Ceiling((attack + decay * 9.0) * rate));
            for (int i = start; i < end; i++)
            {
                double t = T(i - start);
                double fc = fEnd + (fStart - fEnd) * Math.Exp(-t / tau);
                band.Process(noise.Next(), fc, q, rate, out _, out double bp, out _);
                b[i] += amp * bp * Env(t, attack, decay);
            }
        }

        /// <summary>
        /// A band of noise between at and at + span seconds whose center moves from fStart to fEnd (exponential path),
        /// under a sin^2 swell; flutter (0..1) adds a rolling modulation of flutterHz to its level.
        /// </summary>
        protected void BandSwell(double at, double span, double fStart, double fEnd, double q, double amp, ulong seed,
                                 double flutter = 0.0, double flutterHz = 0.0)
        {
            var noise = new SfxNoise(seed);
            var band = new SfxSvf();
            int start = Math.Max(0, (int)Math.Round(at * rate));
            int len = Math.Min(N - start, (int)(span * rate));
            for (int i = 0; i < len; i++)
            {
                double u = (double)i / len;
                double fc = fStart * Math.Pow(fEnd / fStart, u);
                band.Process(noise.Next(), fc, q, rate, out _, out double bp, out _);
                double s = Math.Sin(Math.PI * u);
                double roll = flutter > 0.0 ? 1.0 - flutter + flutter * (0.5 + 0.5 * Math.Sin(TwoPi * flutterHz * i / rate)) : 1.0;
                b[start + i] += amp * bp * s * s * roll;
            }
        }

        /// <summary>
        /// A gurgle between at and at + span seconds: noise through a resonant band (q about 3) whose center glides from
        /// fStart to fEnd, chopped by a pulsing gate whose rate glides from gateStartHz to gateEndHz, under a sin^2 swell.
        /// </summary>
        protected void Gurgle(double at, double span, double fStart, double fEnd, double gateStartHz, double gateEndHz, double q,
                              double amp, ulong seed)
        {
            var noise = new SfxNoise(seed);
            var band = new SfxSvf();
            int start = Math.Max(0, (int)Math.Round(at * rate));
            int len = Math.Min(N - start, (int)(span * rate));
            double gatePhase = 0.0;
            for (int i = 0; i < len; i++)
            {
                double u = (double)i / len;
                double fc = fStart * Math.Pow(fEnd / fStart, u);
                band.Process(noise.Next(), fc, q, rate, out _, out double bp, out _);
                gatePhase += TwoPi * (gateStartHz + (gateEndHz - gateStartHz) * u) / rate;
                double g = Math.Sin(gatePhase);
                double gate = 0.25 + 0.75 * g * g;
                double s = Math.Sin(Math.PI * u);
                b[start + i] += amp * bp * gate * s * s;
            }
        }

        /// <summary>White noise of the whole buffer length, the same per seed (loops filter it circularly).</summary>
        protected double[] White(ulong seed)
        {
            var noise = new SfxNoise(seed);
            var w = new double[N];
            for (int i = 0; i < N; i++) w[i] = noise.Next();
            return w;
        }

        /// <summary>
        /// x through one or two band-pass stages (center, q) as a loop: the filters run one full pass first, so the
        /// output joins seamlessly with its own start. The result is normalized to a peak of 1.
        /// </summary>
        protected double[] LoopBand(double[] x, double center, double q, bool twoStages)
        {
            int n = x.Length;
            var y = new double[n];
            var s1 = new SfxSvf();
            var s2 = new SfxSvf();
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < n; i++)
                {
                    s1.Process(x[i], center, q, rate, out _, out double bp, out _);
                    double o = bp;
                    if (twoStages) s2.Process(bp, center, q, rate, out _, out o, out _);
                    if (pass == 1) y[i] = o;
                }
            }
            double p = Peak(y);
            if (p > 1e-12)
            {
                for (int i = 0; i < n; i++) y[i] /= p;
            }
            return y;
        }

        // ---- filters and finish ------------------------------------------------------------------------------------

        /// <summary>
        /// Loops: rotates the buffer by at most maxShiftSeconds so it wraps where the waveform moves least (the smallest
        /// step between the last and the first sample). A seamless loop stays seamless under any rotation; this only keeps
        /// the wrap off a steep slope of a bright layer, so the join is never harder than the loop's own steps.
        /// </summary>
        protected void RotateToGentlestJoin(double maxShiftSeconds)
        {
            int n = N;
            int max = Math.Min(n - 1, (int)Math.Round(maxShiftSeconds * rate));
            if (max <= 0) return;
            int best = 0;
            double bestStep = double.MaxValue;
            for (int s = 0; s <= max; s++)
            {
                double step = Math.Abs(b[s] - b[(s - 1 + n) % n]);
                if (step < bestStep)
                {
                    bestStep = step;
                    best = s;
                }
            }
            if (best == 0) return;
            var copy = (double[])b.Clone();
            for (int i = 0; i < n; i++) b[i] = copy[(i + best) % n];
        }

        /// <summary>12 dB/octave low-pass in place; circular primes it over one pass (loops).</summary>
        protected void LowPass(double cutoff, bool circular)
        {
            var svf = new SfxSvf();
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

        /// <summary>12 dB/octave high-pass in place; circular primes it over one pass (loops).</summary>
        protected void HighPass(double cutoff, bool circular)
        {
            var svf = new SfxSvf();
            if (circular)
            {
                for (int i = 0; i < N; i++) svf.Process(b[i], cutoff, 0.7071, rate, out _, out _, out _);
            }
            for (int i = 0; i < N; i++)
            {
                svf.Process(b[i], cutoff, 0.7071, rate, out _, out _, out double hp);
                b[i] = hp;
            }
        }

        /// <summary>
        /// One-shots: 0.8 ms raised-cosine fade in and a raised-cosine fade out ending on an exact zero; loops are left
        /// whole. Then optional tanh drive (drive &gt; 0) and normalization to peakTarget (SfxSynth.PeakTarget when 0).
        /// </summary>
        protected float[] Finish(double fadeOutSeconds, double drive, bool loop, float peakTarget = 0f)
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
            float target = peakTarget > 0f ? peakTarget : SfxSynth.PeakTarget;
            double scale = peak > 1e-12 ? target / peak : 0.0;
            var output = new float[n];
            for (int i = 0; i < n; i++) output[i] = (float)(b[i] * scale);
            if (!loop && n > 0) output[n - 1] = 0f;
            return output;
        }

        protected static double Peak(double[] x)
        {
            double peak = 0.0;
            for (int i = 0; i < x.Length; i++)
            {
                double a = Math.Abs(x[i]);
                if (a > peak) peak = a;
            }
            return peak;
        }
    }
}
