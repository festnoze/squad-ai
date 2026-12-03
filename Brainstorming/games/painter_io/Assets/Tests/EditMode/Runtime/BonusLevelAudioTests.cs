// Bonus level audio, EditMode checks without playing audio. 2026-12-03: the level holds only coins (thousands of them,
// picked several times per second; CollectiblePicked with Other = CollectibleKind.Credit). The coin chime is synthesized,
// normalized, clean at both ends, deterministic, shorter and higher than the ring chime and within the length budget (the
// every-clip loops of SfxTests, WaveC_AudioTests and AudioReworkTests cover it too); it stays pleasant as a stream of 5 per
// second for 30 s (soft attack, short tail, no build-up of the tails); its streak pitch climbs the major scale with
// ComboPitch to the fifth and waves back down; the live human's coins play it at the streak pitch, at most one chime and
// one haptic pulse per 60 ms, the streak falling back after 1.2 s without a pickup and restarting with each session; any
// other pickup, every bot's pickup and the menu stay silent, and no fanfare exists any more. No test writes PlayerPrefs.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PainterIO.Tests
{
    public class BonusLevelAudioTests
    {
        private const int Rate = SfxSynth.SampleRate;

        [Test]
        public void BonusAudio_TheCoinChimeIsSynthesizedNotSilentAndWithinTheLengthBudget()
        {
            Assert.AreEqual(21, SfxSynth.ClipCount, "the coin chime, then the defeat clip appended after it");
            Assert.AreEqual(19, (int)SfxId.CoinChime, "the existing ids keep their values");
            Assert.AreEqual(20, (int)SfxId.Defeat, "the defeat clip is appended last");
            float[] x = SfxSynth.Generate(SfxId.CoinChime);
            Assert.AreEqual(SfxSynth.SampleCount(SfxId.CoinChime), x.Length);
            Assert.That(SfxSynth.DurationOf(SfxId.CoinChime), Is.InRange(0.05, 2.0), "the clip length budget");
            Assert.That(SfxSynth.DurationOf(SfxId.CoinChime), Is.LessThan(SfxSynth.DurationOf(SfxId.RingChime)), "shorter than the ring chime");
            float peak = 0f;
            double sumSq = 0.0;
            foreach (float s in x)
            {
                Assert.IsFalse(float.IsNaN(s) || float.IsInfinity(s), "a NaN or infinite sample");
                peak = Math.Max(peak, Math.Abs(s));
                sumSq += (double)s * s;
            }
            Assert.That(peak, Is.LessThanOrEqualTo(SfxSynth.PeakLimit), "peak");
            Assert.That(peak, Is.GreaterThan(0.5f), "not silent (normalized)");
            Assert.That(Math.Sqrt(sumSq / x.Length), Is.GreaterThan(0.05), "rms");
            Assert.That(Math.Abs(x[0]), Is.LessThan(1e-4f), "starts on silence");
            Assert.AreEqual(0f, x[x.Length - 1], "ends on an exact zero");
            Assert.AreEqual(SfxClipSamples.HashOf(x), SfxClipSamples.HashOf(SfxSynth.Generate(SfxId.CoinChime)), "deterministic");
            Assert.IsFalse(SfxSynth.IsLoop(SfxId.CoinChime));
            Assert.AreEqual(1, SfxSynth.VariantCount(SfxId.CoinChime), "a musical cue: one version");
            Assert.IsFalse(Sfx.IsBiomeSlot(SfxId.CoinChime), "shared by every biome");
            Assert.That(Sfx.BaseVolume(SfxId.CoinChime), Is.InRange(0.1f, 1f), "base volume");
        }

        [Test]
        public void BonusAudio_TheCoinChimeIsHigherThanTheRingChime()
        {
            // Zero-crossing rate over the first 0.3 s: a proxy of the dominant pitch (both are tonal bells).
            double coin = ZeroCrossingsPerSecond(SfxSynth.Generate(SfxId.CoinChime), 0.3);
            double ring = ZeroCrossingsPerSecond(SfxSynth.Generate(SfxId.RingChime), 0.3);
            Assert.That(coin, Is.GreaterThan(ring), "coin " + coin.ToString("0") + " vs ring " + ring.ToString("0") + " crossings per second");
        }

        [Test]
        public void BonusAudio_TheCoinChimeStaysPleasantFiveTimesPerSecondForThirtySeconds()
        {
            float[] x = SfxSynth.Generate(SfxId.CoinChime);
            float peak = 0f;
            foreach (float s in x) peak = Math.Max(peak, Math.Abs(s));

            // Soft attack: no click at the onset (the first millisecond stays well under the peak).
            float onset = 0f;
            for (int i = 0; i < Rate / 1000; i++) onset = Math.Max(onset, Math.Abs(x[i]));
            Assert.That(onset, Is.LessThan(0.5f * peak), "the first millisecond reaches " + (onset / peak).ToString("0.00") + " of the peak");

            // Short tail: at 5 per second at most two chimes overlap, and most of the energy is in the first 150 ms.
            Assert.That(x.Length, Is.LessThanOrEqualTo((int)(0.4 * Rate)), "at most 0.4 s");
            double total = 0.0, late = 0.0;
            for (int i = 0; i < x.Length; i++)
            {
                double e = (double)x[i] * x[i];
                total += e;
                if (i >= (int)(0.15 * Rate)) late += e;
            }
            double lateDb = 10.0 * Math.Log10(late / total + 1e-12);
            Assert.That(lateDb, Is.LessThan(-6.0), "energy after 150 ms: " + lateDb.ToString("0.0") + " dB of the total");

            // 150 chimes 0.2 s apart at the streak pitch: the stream is no louder than one chime (the tails do not pile up).
            var train = new float[30 * Rate + x.Length * 2];
            for (int k = 0; k < 150; k++)
            {
                float[] pitched = Resample(x, SfxSynth.CoinStreakPitch(k));
                int start = (int)Math.Round(k * 0.2 * Rate);
                for (int i = 0; i < pitched.Length && start + i < train.Length; i++) train[start + i] += pitched[i];
            }
            double single = MaxWindowRmsDb(x), stream = MaxWindowRmsDb(train);
            Assert.That(stream, Is.LessThanOrEqualTo(single + 1.5), "stream " + stream.ToString("0.0") + " dB vs one chime " + single.ToString("0.0") + " dB");
        }

        [Test]
        public void BonusAudio_ComboPitchClimbsAMajorScaleToTheOctave()
        {
            Assert.AreEqual(1f, SfxSynth.ComboPitch(0), 1e-6f, "the first step at the chime's own pitch");
            Assert.AreEqual(1f, SfxSynth.ComboPitch(-3), 1e-6f, "a negative count is the first step");
            Assert.AreEqual(Mathf.Pow(2f, 2f / 12f), SfxSynth.ComboPitch(1), 1e-5f, "a whole tone up");
            Assert.AreEqual(2f, SfxSynth.ComboPitch(7), 1e-5f, "the octave from the 8th step");
            Assert.AreEqual(2f, SfxSynth.ComboPitch(14), 1e-5f, "held at the octave");
            Assert.AreEqual(2f, SfxSynth.ComboPitch(int.MaxValue), 1e-5f);
            float prev = 0f;
            for (int k = 0; k < 20; k++)
            {
                float p = SfxSynth.ComboPitch(k);
                Assert.That(p, Is.GreaterThanOrEqualTo(prev), "non-decreasing at " + k);
                Assert.That(p, Is.InRange(1f, 2f));
                prev = p;
            }
        }

        [Test]
        public void BonusAudio_TheCoinStreakPitchClimbsToTheFifthThenWavesInsteadOfStickingAtTheTop()
        {
            Assert.AreEqual(1f, SfxSynth.CoinStreakPitch(0), 1e-6f, "the first coin at the chime's own pitch");
            Assert.AreEqual(1f, SfxSynth.CoinStreakPitch(-2), 1e-6f, "a negative streak is the first coin");
            for (int k = 0; k <= SfxSynth.CoinStreakTopStep; k++)
                Assert.AreEqual(SfxSynth.ComboPitch(k), SfxSynth.CoinStreakPitch(k), 1e-6f, "climbs with ComboPitch at " + k);
            Assert.AreEqual(Mathf.Pow(2f, 7f / 12f), SfxSynth.CoinStreakPitch(SfxSynth.CoinStreakTopStep), 1e-5f, "the top is the fifth");
            Assert.AreEqual(SfxSynth.ComboPitch(SfxSynth.CoinStreakTopStep - 1), SfxSynth.CoinStreakPitch(SfxSynth.CoinStreakTopStep + 1), 1e-6f,
                "after the top it comes back down");
            float top = SfxSynth.CoinStreakPitch(SfxSynth.CoinStreakTopStep);
            int atTop = 0;
            for (int k = 0; k < 400; k++)
            {
                float p = SfxSynth.CoinStreakPitch(k);
                Assert.That(p, Is.InRange(1f, top + 1e-6f), "between the root and the fifth at " + k);
                Assert.AreEqual(SfxSynth.CoinStreakPitch(k + SfxSynth.CoinStreakPeriod), p, 1e-6f, "periodic at " + k);
                double semitones = 12.0 * Math.Log(SfxSynth.CoinStreakPitch(k + 1) / p, 2.0);
                Assert.That(Math.Abs(semitones), Is.InRange(0.5, 2.01), "a scale step (no jump, never the same note twice) at " + k);
                if (Math.Abs(p - top) < 1e-6f) atTop++;
            }
            Assert.That(atTop, Is.EqualTo(400 / SfxSynth.CoinStreakPeriod), "the top is reached once per cycle, not held");
        }

        [Test]
        public void BonusAudio_HapticsUseThePlanDurations()
        {
            Assert.AreEqual(15, Haptics.CoinMs);
            Assert.DoesNotThrow(() => Haptics.Pulse(Haptics.CoinMs));
        }

        [Test]
        public void BonusAudio_TheLiveHumansCoinsPlayTheChimeAtTheStreakPitchThrottledAndNothingElse()
        {
            Sfx sfx = Sfx.Create(null);
            GameSession session = CreateSession();
            GameSession attract = null;
            try
            {
                var cues = new List<SfxCue>();
                var pulses = new List<int>();
                sfx.CuePlayed += c => cues.Add(c);
                sfx.HapticPulsed += ms => pulses.Add(ms);
                sfx.Attach(session, GameState.Playing);

                // A bot's coin is silent, and so is any other kind of pickup (no Boost or Shield cue any more).
                sfx.HandleEventForTests(Picked(1, (int)CollectibleKind.Credit, 0));
                sfx.HandleEventForTests(Picked(0, (int)CollectibleKind.Credit + 1, 1));
                sfx.HandleEventForTests(Picked(0, (int)CollectibleKind.Credit + 2, 2));
                Assert.AreEqual(0, cues.Count, "a bot's coin and the other kinds are silent");
                Assert.IsEmpty(pulses);

                // Five coins 0.2 s apart: the chime climbs the streak, one 15 ms pulse each.
                for (int k = 0; k < 5; k++)
                {
                    sfx.HandleEventForTests(Picked(0, (int)CollectibleKind.Credit, 10 + k));
                    sfx.Tick(0.2f);
                }
                Assert.AreEqual(5, cues.Count);
                for (int k = 0; k < 5; k++)
                {
                    Assert.AreEqual(SfxId.CoinChime, cues[k].Id);
                    Assert.AreEqual(SfxScope.HumanGainDb, cues[k].GainDb);
                    Assert.AreEqual(0, cues[k].Player);
                    Assert.AreEqual(SfxSynth.CoinStreakPitch(k), cues[k].Pitch, 1e-6f, "the streak pitch of coin " + k);
                }
                CollectionAssert.AreEqual(new[] { Haptics.CoinMs, Haptics.CoinMs, Haptics.CoinMs, Haptics.CoinMs, Haptics.CoinMs }, pulses);

                // Three coins in the same frame, then one 30 ms later: merged into the first chime (one cue, one pulse).
                cues.Clear();
                pulses.Clear();
                sfx.HandleEventForTests(Picked(0, (int)CollectibleKind.Credit, 20));
                sfx.HandleEventForTests(Picked(0, (int)CollectibleKind.Credit, 21));
                sfx.HandleEventForTests(Picked(0, (int)CollectibleKind.Credit, 22));
                sfx.Tick(0.03f);
                sfx.HandleEventForTests(Picked(0, (int)CollectibleKind.Credit, 23));
                Assert.AreEqual(1, cues.Count, "at most one chime per " + Sfx.CoinMinIntervalSeconds + " s");
                Assert.AreEqual(SfxSynth.CoinStreakPitch(5), cues[0].Pitch, 1e-6f, "the streak goes on (merged coins do not step it)");
                Assert.AreEqual(1, pulses.Count, "the haptic is throttled the same way");
                sfx.Tick(0.04f);
                sfx.HandleEventForTests(Picked(0, (int)CollectibleKind.Credit, 24));
                Assert.AreEqual(2, cues.Count, "70 ms after the chime the next coin chimes");
                Assert.AreEqual(SfxSynth.CoinStreakPitch(6), cues[1].Pitch, 1e-6f);
                Assert.AreEqual(2, pulses.Count);

                // A long streak never sticks at the top: over 3 s at 10 coins per second the pitch comes back down.
                cues.Clear();
                for (int k = 0; k < 30; k++)
                {
                    sfx.Tick(0.1f);
                    sfx.HandleEventForTests(Picked(0, (int)CollectibleKind.Credit, 30 + k));
                }
                Assert.AreEqual(30, cues.Count, "nothing is dropped at 10 per second");
                float top = SfxSynth.CoinStreakPitch(SfxSynth.CoinStreakTopStep);
                int atTop = cues.FindAll(c => Math.Abs(c.Pitch - top) < 1e-6f).Count;
                Assert.That(atTop, Is.InRange(1, 30 / SfxSynth.CoinStreakPeriod + 1), "the top note comes once per cycle, not every time");

                // 1.3 s without a coin: the streak falls back to its first note.
                cues.Clear();
                for (int k = 0; k < 13; k++) sfx.Tick(0.1f);
                sfx.HandleEventForTests(Picked(0, (int)CollectibleKind.Credit, 70));
                Assert.AreEqual(1, cues.Count);
                Assert.AreEqual(SfxSynth.CoinStreakPitch(0), cues[0].Pitch, 1e-6f, "the streak restarts after " + Sfx.CoinStreakResetSeconds + " s");
                // ... but 1.0 s without a coin keeps it.
                for (int k = 0; k < 10; k++) sfx.Tick(0.1f);
                sfx.HandleEventForTests(Picked(0, (int)CollectibleKind.Credit, 71));
                Assert.AreEqual(SfxSynth.CoinStreakPitch(1), cues[1].Pitch, 1e-6f, "1 s is still the same streak");

                // No fanfare and no other cue, whatever the number of coins.
                foreach (SfxCue c in cues) Assert.AreEqual(SfxId.CoinChime, c.Id);

                // A new session restarts the streak.
                cues.Clear();
                pulses.Clear();
                sfx.Attach(session, GameState.Playing);
                sfx.HandleEventForTests(Picked(0, (int)CollectibleKind.Credit, 80));
                Assert.AreEqual(1, cues.Count);
                Assert.AreEqual(1f, cues[0].Pitch, 1e-6f, "the streak restarts with the session");
                CollectionAssert.AreEqual(new[] { Haptics.CoinMs }, pulses);

                // Outside a live round (results, menu) nothing plays.
                sfx.Tick(0.2f);
                sfx.SetAttachedState(GameState.Results);
                cues.Clear();
                sfx.HandleEventForTests(Picked(0, (int)CollectibleKind.Credit, 81));
                Assert.AreEqual(0, cues.Count, "no pickup cue outside Playing");
                attract = GameSession.CreateAttract(5UL);
                sfx.Attach(attract, GameState.Menu);
                sfx.HandleEventForTests(Picked(0, (int)CollectibleKind.Credit, 82));
                Assert.AreEqual(0, cues.Count, "no pickup cue in the menu");
            }
            finally
            {
                attract?.Close();
                session.Close();
                sfx.Teardown();
                Object.DestroyImmediate(sfx.gameObject);
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Helpers.

        /// <summary>A live two-player round (human 0); nothing moves (no Advance): the pickups are fed as events.</summary>
        private static GameSession CreateSession()
        {
            const double h = SimTestKit.H;
            var setup = new SimSetup
            {
                PlayerCount = 2,
                StartPositions = new[] { SimTestKit.V(-4, h), SimTestKit.V(7 + h, -2.4375) },
                StartHeadings = new[] { SimTestKit.West, SimTestKit.North },
                Domain = g =>
                {
                    SimTestKit.FillRect(g, 1, -8, -8, 0, 8);
                    SimTestKit.FillRect(g, 2, 6, -3, 9, 3);
                },
                HumanIndex = 0,
            };
            var controllers = new IController[] { new ConstantHeadingController(SimTestKit.West), new ConstantHeadingController(SimTestKit.North) };
            return new GameSession(SimTestKit.Config(60), setup, controllers, false);
        }

        private static SimEvent Picked(int player, int kind, int index)
        {
            return new SimEvent { Type = SimEventType.CollectiblePicked, Player = player, Other = kind, Value = index };
        }

        private static double ZeroCrossingsPerSecond(float[] x, double seconds)
        {
            int n = Math.Min(x.Length, (int)(seconds * Rate));
            int crossings = 0;
            for (int i = 1; i < n; i++)
            {
                if ((x[i - 1] < 0f && x[i] >= 0f) || (x[i - 1] >= 0f && x[i] < 0f)) crossings++;
            }
            return crossings / ((double)n / Rate);
        }

        /// <summary>Unity-style pitch: the clip played faster (pitch &gt; 1) by linear-interpolated resampling.</summary>
        private static float[] Resample(float[] x, float pitch)
        {
            if (Math.Abs(pitch - 1f) < 1e-6f) return x;
            int n = (int)Math.Floor((x.Length - 1) / pitch) + 1;
            var y = new float[n];
            for (int i = 0; i < n; i++)
            {
                double p = i * (double)pitch;
                int k = (int)p;
                double f = p - k;
                y[i] = (float)(k + 1 < x.Length ? x[k] * (1 - f) + x[k + 1] * f : x[x.Length - 1]);
            }
            return y;
        }

        /// <summary>RMS (dB) of the loudest 100 ms window.</summary>
        private static double MaxWindowRmsDb(float[] x)
        {
            int w = Math.Min(x.Length, Rate / 10);
            double s = 0.0;
            for (int i = 0; i < w; i++) s += (double)x[i] * x[i];
            double best = s;
            for (int i = w; i < x.Length; i++)
            {
                s += (double)x[i] * x[i] - (double)x[i - w] * x[i - w];
                if (s > best) best = s;
            }
            return 10.0 * Math.Log10(best / w + 1e-20);
        }
    }
}
