// Audio rework (phase 2): DSP shared by the synthesizers (SfxSynth, FireSfx, ElectricSfx, AirSfx, VirusSfx; the two
// new sets also share the building blocks of SfxBiomeSynth). Pure C# in doubles, no
// UnityEngine API and no shared mutable state, so the worker threads of Sfx may call it.
// - SfxVar: the parameters of one version of a sound. Version 0 is the reference clip (the one the clip sets store in their
//   slots and the tests measure); versions 1..n-1 get other noise seeds and small deterministic pitch and timing offsets,
//   so the same event never sounds exactly the same twice in a row.
// - AddRoom: a small, bright room (four damped combs and two all-passes, Schroeder style) added under a one-shot, the short
//   reverberant tail that glues the synthesized layers together. It adds no low end (a phone speaker keeps it).
// - AddEcho (2026-12-03): a soft, damped feedback echo, the tail of the defeat phrase (SfxSynth LoseJingle and Defeat).
using System;

namespace PainterIO.Runtime
{
    /// <summary>One version of a synthesized sound (deterministic: the same index gives the same samples).</summary>
    public readonly struct SfxVar
    {
        private static readonly double[] PitchTable = { 1.0, 1.06, 0.945, 1.12, 0.9, 1.03 };

        public SfxVar(int index)
        {
            Index = index < 0 ? 0 : index;
        }

        /// <summary>Version index, 0 for the reference clip.</summary>
        public int Index { get; }

        /// <summary>The reference version (index 0).</summary>
        public static SfxVar Reference => new SfxVar(0);

        /// <summary>Pitch factor of this version (1 for the reference).</summary>
        public double Pitch => PitchTable[Index % PitchTable.Length];

        /// <summary>A noise seed for this version: the seed itself for the reference, a mixed one otherwise (never 0).</summary>
        public ulong Seed(ulong seed)
        {
            if (Index == 0) return seed;
            ulong s = seed ^ (0x9E3779B97F4A7C15UL * (ulong)(Index + 1));
            s ^= s >> 29;
            s *= 0xBF58476D1CE4E5B9UL;
            s ^= s >> 32;
            return s != 0UL ? s : 0x2545F4914F6CDD1DUL;
        }

        /// <summary>value times (1 +- amount): a deterministic offset in [-amount, amount] per (version, salt); value for the reference.</summary>
        public double Vary(double value, double amount, int salt)
        {
            if (Index == 0) return value;
            return value * (1.0 + amount * Signed(salt));
        }

        /// <summary>A deterministic number in [-1, 1) per (version, salt); 0 for the reference.</summary>
        public double Signed(int salt)
        {
            if (Index == 0) return 0.0;
            ulong h = Seed(0xA5A5A5A5UL + (ulong)(uint)salt * 0x100000001B3UL);
            return (h >> 11) * (2.0 / 9007199254740992.0) - 1.0;
        }
    }

    /// <summary>Shared DSP helpers of the synthesizers.</summary>
    public static class SfxDsp
    {
        private static readonly double[] CombMs = { 29.7, 37.1, 41.1, 43.7 };
        private static readonly double[] AllPassMs = { 5.0, 1.7 };

        /// <summary>
        /// Adds a small room under b in place: wet times the reverb of b (pre-delay 6 ms, decay time rt60 seconds, combs
        /// damped above dampHz). The dry signal is kept; the buffer is not renormalized here.
        /// </summary>
        public static void AddRoom(double[] b, int rate, double wet, double rt60, double dampHz = 5200.0)
        {
            if (b == null || b.Length == 0 || wet <= 0.0 || rt60 <= 0.0) return;
            int n = b.Length;
            int pre = (int)(0.006 * rate);
            var input = new double[n];
            for (int i = pre; i < n; i++) input[i] = b[i - pre];
            var sum = new double[n];
            double damp = Math.Exp(-2.0 * Math.PI * dampHz / rate);
            for (int c = 0; c < CombMs.Length; c++)
            {
                int d = Math.Max(1, (int)(CombMs[c] * 0.001 * rate));
                double g = Math.Pow(10.0, -3.0 * (CombMs[c] * 0.001) / rt60);
                var line = new double[d];
                int p = 0;
                double lp = 0.0;
                for (int i = 0; i < n; i++)
                {
                    double y = line[p];
                    lp = y * (1.0 - damp) + lp * damp;
                    line[p] = input[i] + g * lp;
                    p = p + 1 == d ? 0 : p + 1;
                    sum[i] += y;
                }
            }
            for (int a = 0; a < AllPassMs.Length; a++)
            {
                int d = Math.Max(1, (int)(AllPassMs[a] * 0.001 * rate));
                const double g = 0.7;
                var line = new double[d];
                int p = 0;
                for (int i = 0; i < n; i++)
                {
                    double buf = line[p];
                    double x = sum[i];
                    double y = -g * x + buf;
                    line[p] = x + g * y;
                    p = p + 1 == d ? 0 : p + 1;
                    sum[i] = y;
                }
            }
            double scale = wet / CombMs.Length;
            for (int i = 0; i < n; i++) b[i] += scale * sum[i];
        }

        /// <summary>
        /// Adds a soft echo under b in place (2026-12-03, the defeat phrase): a feedback delay of delaySeconds, feedback
        /// 0..0.9, its repeats low-passed (one pole at dampHz) so each one is darker than the last, mixed in at wet. The dry
        /// signal is kept; the buffer is not renormalized here. Repeats that would fall past the end are dropped.
        /// </summary>
        public static void AddEcho(double[] b, int rate, double delaySeconds, double feedback, double wet, double dampHz)
        {
            if (b == null || b.Length == 0 || wet <= 0.0 || delaySeconds <= 0.0) return;
            int n = b.Length;
            int d = Math.Max(1, (int)Math.Round(delaySeconds * rate));
            if (d >= n) return;
            double fb = Math.Max(0.0, Math.Min(0.9, feedback));
            double damp = Math.Exp(-2.0 * Math.PI * dampHz / rate);
            var line = new double[n];
            double lp = 0.0;
            for (int i = d; i < n; i++)
            {
                double x = b[i - d] + fb * line[i - d];
                lp = x * (1.0 - damp) + lp * damp;
                line[i] = lp;
            }
            for (int i = 0; i < n; i++) b[i] += wet * line[i];
        }

        /// <summary>
        /// Index of the next version to play among count versions, never last again when count is at least 2 (u in [0, 1)).
        /// </summary>
        public static int PickVersion(int count, int last, double u)
        {
            if (count <= 1) return 0;
            if (double.IsNaN(u) || u < 0.0) u = 0.0;
            if (u >= 1.0) u = 0.999999;
            if (last < 0 || last >= count) return Math.Min(count - 1, (int)(u * count));
            int k = Math.Min(count - 2, (int)(u * (count - 1)));
            return k >= last ? k + 1 : k;
        }
    }
}
