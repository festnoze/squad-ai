// 2026-12-03 (designer feedback "the sound when you lose is really lame"): EditMode checks of the defeat moment, without
// playing audio. The Defeat clip (the human's own elimination: an impact, then the defeat phrase) and the LoseJingle (the
// same phrase alone, a defeat at time up) are short, clean at both ends, as loud as the win jingle (within 1.5 dB, the
// measure of WaveC_AudioTests: K-weighting, loudest 100 ms, with the in-game base volumes) and readable on a phone speaker
// (the impact too); the impact and the phrase are both heard. The live human's elimination (spark, domain lost, bomb)
// plays the Defeat clip at full volume with the biome's caught clip under it as its colour and one haptic pulse, once;
// the results that follow play no lose jingle over it; a defeat at time up plays the LoseJingle; a bot's death never plays
// the Defeat clip. No test writes PlayerPrefs.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PainterIO.Tests
{
    public class DefeatAudioTests
    {
        private const int Rate = SfxSynth.SampleRate;

        [Test]
        public void Defeat_TheClipsAreShortCleanSharedAndMusical()
        {
            foreach (SfxId id in new[] { SfxId.Defeat, SfxId.LoseJingle })
            {
                float[] x = SfxSynth.Generate(id);
                Assert.AreEqual(SfxSynth.SampleCount(id), x.Length, id + " length");
                Assert.That(SfxSynth.DurationOf(id), Is.InRange(1.0, 2.0), id + ": the whole moment stays under 2 s");
                float peak = 0f;
                foreach (float s in x)
                {
                    Assert.IsFalse(float.IsNaN(s) || float.IsInfinity(s), id + " has a NaN or infinite sample");
                    peak = Math.Max(peak, Math.Abs(s));
                }
                Assert.That(peak, Is.InRange(0.5f, SfxSynth.PeakLimit), id + " peak");
                Assert.That(Math.Abs(x[0]), Is.LessThan(1e-4f), id + " starts on silence");
                Assert.AreEqual(0f, x[x.Length - 1], id + " ends on an exact zero");
                Assert.That(RmsDb(x, x.Length - Rate / 100, x.Length), Is.LessThan(-50.0), id + ": the last 10 ms have faded out (no cut tail)");
                Assert.IsFalse(Sfx.IsBiomeSlot(id), id + " is shared by every biome");
                Assert.AreEqual(1, SfxSynth.VariantCount(id), id + ": a musical cue, one version");
                Assert.AreEqual(0f, SfxVariety.PitchSpread(id), id + ": no random pitch");
                Assert.AreEqual(0f, SfxVariety.LevelSpreadDb(id), id + ": no random level");
                Assert.AreEqual(SfxClipSamples.HashOf(x), SfxClipSamples.HashOf(SfxSynth.Generate(id)), id + " is deterministic");
            }
            Assert.That(SfxSynth.DefeatPhraseStart, Is.InRange(0.15, 0.4), "the phrase follows the impact closely");
        }

        [Test]
        public void Defeat_AsLoudAsTheWinJingleAndReadableOnAPhone()
        {
            float[] win = SfxSynth.Generate(SfxId.WinJingle);
            float[] defeat = SfxSynth.Generate(SfxId.Defeat);
            float[] lose = SfxSynth.Generate(SfxId.LoseJingle);
            double lWin = Loudness(win) + GainDb(SfxId.WinJingle);
            double lDefeat = Loudness(defeat) + GainDb(SfxId.Defeat);
            double lLose = Loudness(lose) + GainDb(SfxId.LoseJingle);
            Assert.That(Math.Abs(lDefeat - lWin), Is.LessThanOrEqualTo(1.5), "defeat " + lDefeat.ToString("0.0") + " vs win " + lWin.ToString("0.0"));
            Assert.That(Math.Abs(lLose - lWin), Is.LessThanOrEqualTo(1.5), "lose " + lLose.ToString("0.0") + " vs win " + lWin.ToString("0.0"));

            int cut = (int)(0.3 * Rate);
            float[] impact = Slice(defeat, 0, cut), phrase = Slice(defeat, cut, defeat.Length);
            Assert.That(Math.Abs(Loudness(impact) - Loudness(phrase)), Is.LessThanOrEqualTo(3.0), "the impact and the phrase are both heard");
            foreach (var (name, x) in new[] { ("Defeat", defeat), ("its impact", impact), ("LoseJingle", lose) })
            {
                double loss = Loudness(x) - Loudness(Phone(x));
                Assert.That(loss, Is.LessThanOrEqualTo(4.0), name + " loses " + loss.ToString("0.0") + " dB through a phone speaker");
            }
        }

        [Test]
        public void Defeat_TheHumansEliminationPlaysTheDefeatMomentOnceAndTheResultsNoSecondJingle()
        {
            // Rule v2.8: TrailCut (no spark skill, killed at the cut) plays the same defeat moment.
            foreach (EliminationCause cause in new[] { EliminationCause.Spark, EliminationCause.DomainLost, EliminationCause.Bomb, EliminationCause.TrailCut })
            {
                Sfx sfx = Sfx.Create(null);
                GameSession session = CreateSession();
                try
                {
                    var cues = new List<SfxCue>();
                    var pulses = new List<int>();
                    sfx.CuePlayed += c => cues.Add(c);
                    sfx.HapticPulsed += ms => pulses.Add(ms);
                    sfx.Attach(session, GameState.Playing);
                    const int human = 1;
                    Assert.AreEqual(human, session.HumanIndex);
                    if (cause == EliminationCause.Spark) sfx.HandleEventForTests(new SimEvent { Type = SimEventType.SparkCaught, Player = human });
                    sfx.HandleEventForTests(new SimEvent { Type = SimEventType.Eliminated, Player = human, Cause = cause, Other = 0 });

                    string at = cause + ": ";
                    Assert.AreEqual(2, cues.Count, at + string.Join(",", cues.ConvertAll(c => c.Id.ToString())));
                    Assert.AreEqual(SfxId.Defeat, cues[0].Id, at + "the defeat clip");
                    Assert.AreEqual(SfxScope.HumanGainDb, cues[0].GainDb, at + "at full volume");
                    Assert.AreEqual(1f, cues[0].Pitch, 1e-6f);
                    Assert.AreEqual(human, cues[0].Player);
                    Assert.AreEqual(SfxId.CaughtSplat, cues[1].Id, at + "the biome's colour");
                    Assert.AreEqual(Sfx.DefeatColourGainDb, cues[1].GainDb, 1e-6f);
                    Assert.AreEqual(Sfx.DefeatColourPitch, cues[1].Pitch, 1e-6f);
                    Assert.That(Sfx.DefeatColourGainDb, Is.InRange(-14f, -6f), "a light colour under the defeat");
                    CollectionAssert.AreEqual(new[] { cause == EliminationCause.Bomb ? Haptics.BombVictimMs : Haptics.CaughtMs }, pulses, at + "one pulse");

                    // The results (the human is not first): the defeat phrase is still ringing, no lose jingle on top.
                    Assert.AreNotEqual(1, session.Sim.RankOf(human), "the human is not first in this round");
                    sfx.SetAttachedState(GameState.Results);
                    Assert.AreEqual(2, cues.Count, at + "no second jingle with the results");
                }
                finally
                {
                    session.Close();
                    sfx.Teardown();
                    Object.DestroyImmediate(sfx.gameObject);
                }
            }
        }

        [Test]
        public void Defeat_V28_AnInstantKillByTheHumansCutPlaysTheKillCue()
        {
            Sfx sfx = Sfx.Create(null);
            GameSession session = CreateSession();
            try
            {
                var cues = new List<SfxCue>();
                sfx.CuePlayed += c => cues.Add(c);
                sfx.Attach(session, GameState.Playing);
                Assert.AreEqual(1, session.HumanIndex);
                sfx.HandleEventForTests(new SimEvent { Type = SimEventType.Eliminated, Player = 0, Cause = EliminationCause.TrailCut, Other = 1 });
                Assert.AreEqual(1, cues.Count, string.Join(",", cues.ConvertAll(c => c.Id.ToString())));
                Assert.AreEqual(SfxId.CaughtSplat, cues[0].Id, "the killer's kill cue");
                Assert.AreEqual(SfxScope.HumanGainDb, cues[0].GainDb, "at the human's volume");
            }
            finally
            {
                session.Close();
                sfx.Teardown();
                Object.DestroyImmediate(sfx.gameObject);
            }
        }

        [Test]
        public void Defeat_ATimeUpDefeatPlaysTheLoseJingleAndABotsDeathNeverTheDefeat()
        {
            Sfx sfx = Sfx.Create(null);
            GameSession session = CreateSession();
            try
            {
                var cues = new List<SfxCue>();
                sfx.CuePlayed += c => cues.Add(c);
                sfx.Attach(session, GameState.Playing);
                sfx.HandleEventForTests(new SimEvent { Type = SimEventType.Eliminated, Player = 0, Cause = EliminationCause.Spark, Other = -1 });
                Assert.IsFalse(cues.Exists(c => c.Id == SfxId.Defeat), "a bot's death never plays the defeat");
                cues.Clear();
                sfx.SetAttachedState(GameState.Results);
                Assert.AreEqual(1, cues.Count, "one jingle with the results");
                Assert.AreEqual(SfxId.LoseJingle, cues[0].Id, "alive but not first: the defeat phrase alone");
                Assert.AreEqual(0f, cues[0].GainDb);
            }
            finally
            {
                session.Close();
                sfx.Teardown();
                Object.DestroyImmediate(sfx.gameObject);
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Helpers.

        /// <summary>A live two-player round whose human (player 1) holds the smaller domain (so it is not first); nothing moves.</summary>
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
                HumanIndex = 1,
            };
            var controllers = new IController[] { new ConstantHeadingController(SimTestKit.West), new ConstantHeadingController(SimTestKit.North) };
            return new GameSession(SimTestKit.Config(60), setup, controllers, false);
        }

        private static double GainDb(SfxId id)
        {
            return 20.0 * Math.Log10(Sfx.BaseVolume(id));
        }

        private static float[] Slice(float[] x, int from, int to)
        {
            var y = new float[to - from];
            Array.Copy(x, from, y, 0, y.Length);
            return y;
        }

        private static double RmsDb(float[] x, int from, int to)
        {
            double s = 0.0;
            for (int i = from; i < to; i++) s += (double)x[i] * x[i];
            return 10.0 * Math.Log10(s / Math.Max(1, to - from) + 1e-20);
        }

        // The measure of WaveC_AudioTests (docs/waveC/feel/tools/audio_analyze): BS.1770 K-weighting, loudest 100 ms
        // window; the phone speaker is two 400 Hz Butterworth high-pass biquads.

        private static double Loudness(float[] x)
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
            double[] k = Biquad(y, hb0 / ha0, hb1 / ha0, hb2 / ha0, ha1 / ha0, ha2 / ha0);
            int w = Math.Max(1, Math.Min(k.Length, (int)(0.1 * Rate)));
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
    }
}
