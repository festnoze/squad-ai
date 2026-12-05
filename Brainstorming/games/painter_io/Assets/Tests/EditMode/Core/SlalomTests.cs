// Rule v2.15 (docs/BONUS_LEVELS_V3.md section 4): the SLALOM bonus level in the Core. The track (many seeds: a simple
// polygon, every wall face within the angle limit, coins, gates and turbos inside), the control rule (SimConfig.Slalom:
// the pawn reaches its target x then runs straight, the same at 30, 60 and 144 Hz, off by default), the turbo, the walls
// that never hold, the score of the gates and the finish, and pilots that run the whole track. Pure NUnit +
// PainterIO.Core, NUnit 3.5 features only.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;

namespace PainterIO.Tests
{
    public sealed class SlalomTests
    {
        private const int Seeds = 40;
        private const double Duration = BonusLevelRules.Duration;

        // ------------------------------------------------------------------------------------------------------------
        // Helpers.

        private static BonusTrack Track(int level) => BonusTrack.Generate(BonusLevelRules.LevelSeed(level), Tuning.PawnSpeed);

        private static Simulation SlalomRound(BonusTrack track, IController controller, int rate = 60)
        {
            var config = new SimConfig { RoundDuration = Duration, ConquestShare = 0.0, LassoEnabled = false, TickRate = rate };
            track.ApplyTo(config);
            var setup = new SimSetup
            {
                PlayerCount = 1, StartPositions = new[] { track.Start }, StartHeadings = new[] { track.StartHeading }, HumanIndex = 0,
                Domain = g => g.FillArena(1), Collectibles = track.Coins,
            };
            return new Simulation(config, new[] { controller }, setup);
        }

        /// <summary>An open square arena (no wall in reach), no ramp, the slalom control without turbo unless given.</summary>
        private static Simulation OpenRound(IController controller, int rate, SlalomSteer steer, bool ramp = false)
        {
            var config = new SimConfig
            {
                ArenaHalfSize = 200.0, CellSize = 400.0 / 512.0, RoundDuration = 12.0, ConquestShare = 0.0, LassoEnabled = false,
                TickRate = rate, Slalom = steer, HeadGrace = BonusTrack.HeadGrace, BoostSpeedFactor = BonusTrack.TurboFactor,
            };
            if (ramp)
            {
                config.SpeedRampStart = BonusTrack.StartFactor;
                config.SpeedRampEnd = BonusTrack.EndFactor;
                config.SpeedRampSeconds = 10.0;
            }
            var setup = new SimSetup
            {
                PlayerCount = 1, StartPositions = new[] { new Vec2d(0.0, -150.0) }, StartHeadings = new[] { 0.5 * Math.PI }, HumanIndex = 0,
                Domain = g => g.FillArena(1),
            };
            return new Simulation(config, new[] { controller }, setup);
        }

        /// <summary>Hands the simulation a target x that changes on a schedule (time, target), like a thumb that drags then lifts.</summary>
        private sealed class SchedulePilot : IController, ISlalomPilot
        {
            private readonly (double time, double x)[] schedule;

            public SchedulePilot(params (double time, double x)[] schedule)
            {
                this.schedule = schedule;
            }

            public double? DesiredHeading(SimView view, int playerIndex) => null;

            public double? SlalomTargetX(SimView view, int playerIndex)
            {
                double? x = null;
                foreach ((double time, double target) in schedule)
                {
                    if (view.Time >= time - 1e-9) x = target;
                }
                return x;
            }
        }

        /// <summary>
        /// A good player: aims at the next gate when it is near, else at the next coin ahead, else the corridor centre,
        /// through an ExternalController that clamps the target into the corridor (as the runtime does).
        /// </summary>
        private sealed class TrackPilot : IController, ISlalomPilot
        {
            private readonly BonusTrack track;
            private readonly ExternalController inner;
            private readonly bool brave;

            public TrackPilot(BonusTrack track, bool brave)
            {
                this.track = track;
                this.brave = brave;
                inner = new ExternalController { Corridor = track };
            }

            public double? DesiredHeading(SimView view, int playerIndex) => null;

            public double? SlalomTargetX(SimView view, int playerIndex)
            {
                Vec2d pos = view.Player(playerIndex).Pos;
                double aim = track.CenterAt(pos.Y + 4.0);
                double bestY = double.PositiveInfinity;
                foreach (SlalomGate g in track.Gates)
                {
                    if (g.Y > pos.Y + 0.3 && g.Y < bestY)
                    {
                        bestY = g.Y;
                        aim = g.X;
                    }
                }
                double coinY = double.PositiveInfinity;
                IReadOnlyList<Collectible> items = view.Collectibles;
                for (int k = 0; k < items.Count; k++)
                {
                    Collectible c = items[k];
                    if (c.Taken || c.Pos.Y < pos.Y + 0.5 || c.Pos.Y >= coinY) continue;
                    // A timid pilot skips the brave line of a bowl (coins far from the centre line).
                    if (!brave && Math.Abs(c.Pos.X - track.CenterAt(c.Pos.Y)) > 3.0 && !(bestY - c.Pos.Y < 6.0)) continue;
                    coinY = c.Pos.Y;
                    if (coinY < bestY) aim = c.Pos.X;
                }
                inner.TargetX = aim;
                return inner.ClampTarget(view, playerIndex);
            }
        }

        private struct RunResult
        {
            public double FinishTime;
            public int Coins, CoinsOnField, ScoreCoins, Gates;
            public double WorstProgress;
        }

        /// <summary>
        /// Runs a track to its finish line (or time up) with invariants every tick: the head stays inside, never trails,
        /// stays alive, and each tick moves it up by at least half of its forward step (nothing holds it).
        /// </summary>
        private static RunResult RunTrack(BonusTrack track, IController controller, string ctx, int rate = 60)
        {
            Simulation sim = SlalomRound(track, controller, rate);
            var polygon = new ArenaPolygon(track.Outline, track.Start);
            var score = new SlalomScore(track);
            var events = new List<SlalomEvent>();
            var result = new RunResult { FinishTime = double.NaN, WorstProgress = double.PositiveInfinity };
            while (!sim.Ended && !score.Finished)
            {
                double t0 = sim.Time;
                PlayerState p = sim.Players[0];
                Vec2d before = p.Pos;
                double factor = sim.Config.SpeedRampAt(t0) * (p.BoostEnd > t0 ? sim.Config.BoostSpeedFactor : 1.0);
                double step = sim.Config.PawnSpeed * factor * sim.Config.Dt;
                sim.Step();
                Vec2d after = sim.Players[0].Pos;
                Assert.IsTrue(sim.Players[0].Alive, ctx);
                Assert.IsTrue(sim.Players[0].Trail.IsEmpty, ctx + ": the pawn never trails on its own track (t " + sim.Time + ")");
                Assert.LessOrEqual(polygon.Distance(after, out _), -Tuning.ArenaMargin + 1e-6, ctx + ": the head stays on the track");
                double progress = (after.Y - before.Y) / step;
                if (progress < result.WorstProgress) result.WorstProgress = progress;
                Assert.Greater(progress, 0.5, ctx + ": held at " + before + " (t " + t0.ToString("0.000") + ", progress " + progress.ToString("0.00") + ")");
                events.Clear();
                score.Advance(before, after, events);
                if (score.Finished) result.FinishTime = sim.Time;
            }
            foreach (Collectible c in sim.Collectibles)
            {
                result.CoinsOnField++;
                if (c.Taken) result.Coins++;
            }
            result.ScoreCoins = score.TotalCoins;
            result.Gates = score.GatesPassed;
            return result;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Track.

        [Test]
        public void Track_ManySeeds_IsASimplePolygonWithShallowWallsAndEverythingInside()
        {
            double tanLimit = Math.Tan(BonusTrack.MaxWallAngleDeg * Math.PI / 180.0);
            for (int level = 0; level < Seeds; level++)
            {
                BonusTrack track = Track(level);
                BonusTrack again = Track(level);
                string ctx = "level " + level + " (" + track.Layout + ")";
                Assert.AreEqual(track.Outline.Length, again.Outline.Length, ctx);
                for (int k = 0; k < track.Outline.Length; k++) Assert.AreEqual(track.Outline[k], again.Outline[k], ctx + " vertex " + k);
                Assert.AreEqual(track.Coins.Length, again.Coins.Length, ctx);
                for (int k = 0; k < track.Coins.Length; k++) Assert.AreEqual(track.Coins[k].Pos, again.Coins[k].Pos, ctx + " coin " + k);

                // A simple polygon, counter-clockwise, that ArenaPolygon accepts.
                Vec2d[] o = track.Outline;
                int n = o.Length;
                double area2 = 0.0;
                for (int k = 0; k < n; k++) area2 += Vec2d.Cross(o[k], o[(k + 1) % n]);
                Assert.Greater(area2, 0.0, ctx + ": counter-clockwise");
                for (int a = 0; a < n; a++)
                {
                    Vec2d a0 = o[a], a1 = o[(a + 1) % n];
                    for (int b = a + 2; b < n; b++)
                    {
                        if (a == 0 && b == n - 1) continue;   // neighbours through the closing edge
                        Assert.IsFalse(SegmentsCross(a0, a1, o[b], o[(b + 1) % n]), ctx + ": edges " + a + " and " + b + " cross");
                    }
                }
                var polygon = new ArenaPolygon(track.Outline, track.Start);

                // Every wall face the pawn can meet within the angle limit of +y; only the bottom and top walls are flat.
                int flat = 0;
                double steepest = 0.0;
                for (int k = 0; k < n; k++)
                {
                    Vec2d e = o[(k + 1) % n] - o[k];
                    if (e.Y == 0.0)
                    {
                        flat++;
                        double y = o[k].Y;
                        Assert.IsTrue(Math.Abs(y - track.Bottom) < 1e-9 || Math.Abs(y - track.Top) < 1e-9, ctx + ": a flat wall at y " + y);
                        continue;
                    }
                    double slope = Math.Abs(e.X / e.Y);
                    if (slope > steepest) steepest = slope;
                    Assert.LessOrEqual(slope, tanLimit, ctx + ": wall face " + k + " at " + o[k] + " is too steep");
                }
                Assert.AreEqual(2, flat, ctx + ": the bottom and the top walls only");
                Assert.LessOrEqual(steepest, BonusTrack.MaxWallSlope + 1e-9, ctx);

                // Lengths and times.
                Assert.That(track.FinishTime, Is.InRange(21.0, 27.5), ctx + ": nominal time to the finish");
                Assert.Greater(track.FinishY, track.Start.Y + 300.0, ctx);
                Assert.AreEqual(BonusTrack.RunOut, track.Top - track.FinishY, 1e-9, ctx + ": the run-out after the finish");
                Assert.LessOrEqual(track.Top, track.ArenaHalfSize, ctx);
                Assert.GreaterOrEqual(track.Bottom, -track.ArenaHalfSize, ctx);
                Assert.LessOrEqual(track.MaxX, track.ArenaHalfSize, ctx);
                Assert.GreaterOrEqual(track.MinX, -track.ArenaHalfSize, ctx);
                Assert.IsTrue(track.Layout.StartsWith("SG"), ctx + ": gates first");
                Assert.IsTrue(track.Layout.EndsWith("T"), ctx + ": a turbo straight before the finish");

                // Coins on the track, reachable, never on the start, never two on top of each other.
                Assert.That(track.Coins.Length, Is.InRange(70, 100), ctx + ": coins on the track");
                for (int k = 0; k < track.Coins.Length; k++)
                {
                    CollectibleSpec coin = track.Coins[k];
                    Assert.AreEqual(CollectibleKind.Credit, coin.Kind);
                    Assert.LessOrEqual(polygon.Distance(coin.Pos, out _), -(Tuning.ArenaMargin + 0.5), ctx + ": coin " + coin.Pos + " is reachable");
                    Assert.Greater(coin.Pos.Y, track.Start.Y + BonusLevelRules.StartClear, ctx);
                    Assert.Less(coin.Pos.Y, track.FinishY, ctx);
                    for (int j = 0; j < k; j++) Assert.Greater(Vec2d.Distance(coin.Pos, track.Coins[j].Pos), 1.0, ctx + ": coins " + j + " and " + k);
                }

                // Gates: on alternating sides, in order, their poles inside the corridor.
                Assert.AreEqual(BonusTrack.GateCount, track.Gates.Length, ctx);
                for (int k = 0; k < track.Gates.Length; k++)
                {
                    SlalomGate g = track.Gates[k];
                    if (k > 0) Assert.Greater(g.Y, track.Gates[k - 1].Y + 5.0, ctx + ": gates in order");
                    if (k > 0) Assert.AreEqual(-track.Gates[k - 1].Side, g.Side, ctx + ": gates alternate sides");
                    Assert.Less(polygon.Distance(new Vec2d(g.X - BonusTrack.PoleOffset, g.Y), out _), -0.3, ctx + ": left pole of gate " + k);
                    Assert.Less(polygon.Distance(new Vec2d(g.X + BonusTrack.PoleOffset, g.Y), out _), -0.3, ctx + ": right pole of gate " + k);
                    Assert.AreEqual(g.Side > 0, g.X > track.CenterAt(g.Y), ctx + ": gate " + k + " stands on its side");
                }

                // Turbo strips inside the corridor.
                Assert.That(track.Turbos.Length, Is.InRange(2, 3), ctx);
                foreach (SlalomTurbo z in track.Turbos)
                {
                    Assert.Less(polygon.Distance(new Vec2d(z.X0, z.Y0), out _), 0.0, ctx);
                    Assert.Less(polygon.Distance(new Vec2d(z.X1, z.Y1), out _), 0.0, ctx);
                    Assert.Less(z.Y1, track.FinishY, ctx);
                }
            }
        }

        private static bool SegmentsCross(Vec2d a0, Vec2d a1, Vec2d b0, Vec2d b1)
        {
            double d1 = Vec2d.Cross(a1 - a0, b0 - a0), d2 = Vec2d.Cross(a1 - a0, b1 - a0);
            double d3 = Vec2d.Cross(b1 - b0, a0 - b0), d4 = Vec2d.Cross(b1 - b0, a1 - b0);
            return ((d1 > 0) != (d2 > 0)) && ((d3 > 0) != (d4 > 0)) && d1 != 0 && d2 != 0 && d3 != 0 && d4 != 0;
        }

        [Test]
        public void Track_SignedDistanceAndSpan_MatchTheArena()
        {
            var rng = new Rng(77);
            for (int level = 0; level < 6; level++)
            {
                BonusTrack track = Track(level);
                var arena = new Arena(track.ArenaHalfSize, 0.0, Tuning.ArenaMargin, new ArenaPolygon(track.Outline, track.Start));
                for (int k = 0; k < 3000; k++)
                {
                    double y = track.Bottom - 3.0 + (track.Top - track.Bottom + 6.0) * rng.NextDouble();
                    track.WallsAt(y, out double left, out double right);
                    double x = left - 4.0 + (right - left + 8.0) * rng.NextDouble();
                    var p = new Vec2d(x, y);
                    double exact = arena.SignedDistance(p);
                    double fast = track.SignedDistance(p, 3.0);
                    if (Math.Abs(exact) <= 3.0) Assert.AreEqual(exact, fast, 1e-9, "level " + level + " at " + p);
                    else
                    {
                        Assert.AreEqual(Math.Sign(exact), Math.Sign(fast), "level " + level + " at " + p);
                        Assert.GreaterOrEqual(Math.Abs(fast), 3.0 - 1e-9, "level " + level + " at " + p);
                    }
                }
                for (double y = track.Start.Y; y < track.Top - 2.0; y += 0.7)
                {
                    Assert.IsTrue(track.SpanAt(y, y + 1.5, out double l, out double r), "level " + level + " y " + y);
                    Assert.Less(l, r, "level " + level + ": a span at y " + y);
                    Assert.LessOrEqual(arena.SignedDistance(new Vec2d(l, y)), -Tuning.ArenaMargin - 0.2, "level " + level + ": left of the span at y " + y);
                    Assert.LessOrEqual(arena.SignedDistance(new Vec2d(r, y)), -Tuning.ArenaMargin - 0.2, "level " + level + ": right of the span at y " + y);
                }
                Assert.IsFalse(track.SpanAt(track.Bottom - 1.0, track.Bottom, out _, out _));
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Control rule.

        [Test]
        public void Slalom_IsOffByDefault_AndANormalRoundIgnoresTheTarget()
        {
            Assert.IsNull(new SimConfig().Slalom);
            Assert.IsNull(new SimConfig().Clone().Slalom);
            ulong Run(bool withTarget)
            {
                var c = new ExternalController { Desired = 0.3 };
                if (withTarget) c.TargetX = 40.0;
                var sim = new Simulation(new SimConfig { RoundDuration = 3.0 }, new IController[] { c, new ConstantHeadingController(Math.PI) });
                while (!sim.Ended) sim.Step();
                return sim.StateHash();
            }
            Assert.AreEqual(Run(false), Run(true), "the target x is never read without SimConfig.Slalom");
        }

        [Test]
        public void Slalom_ThePawnReachesItsTargetFastThenRunsStraight()
        {
            var steer = new SlalomSteer();
            var pilot = new SchedulePilot((0.0, 6.0), (1.0, -8.0), (2.0, -8.0));
            Simulation sim = OpenRound(pilot, 60, steer);
            double reached = double.NaN;
            double v = Tuning.PawnSpeed;
            while (sim.Time < 3.0 - 1e-9)
            {
                double y0 = sim.Players[0].Pos.Y;
                sim.Step();
                PlayerState p = sim.Players[0];
                // Steering never costs forward speed.
                Assert.AreEqual(v * sim.Config.Dt, p.Pos.Y - y0, 1e-9, "forward step at t " + sim.Time);
                Assert.LessOrEqual(Math.Abs(Geo.WrapAngle(p.Heading - 0.5 * Math.PI)), steer.ConeHalfAngleDeg * Math.PI / 180.0 + 1e-9, "inside the cone");
                if (double.IsNaN(reached) && Math.Abs(p.Pos.X - 6.0) < 1e-9) reached = sim.Time;
                if (sim.Time > 0.4 && sim.Time < 1.0 - 1e-9)
                {
                    Assert.AreEqual(6.0, p.Pos.X, 1e-9, "on its target the pawn runs straight");
                    Assert.AreEqual(0.5 * Math.PI, p.Heading, 1e-9, "straight ahead");
                }
                if (sim.Time > 1.7) Assert.AreEqual(-8.0, p.Pos.X, 1e-9, "and again after the next drag");
            }
            // The cone (75 degrees) bites below LateralSpeed at x1: lateral speed = min(40, 6 tan 75) = 22.4 u/s here.
            double lateral = Math.Min(steer.LateralSpeed, v * steer.TanCone);
            Assert.AreEqual(6.0 / lateral, reached, 2.0 / 60.0, "reached at the lateral speed");

            // At the level's speed (x2 and more) the full 16 u of a bowl takes 0.4 s, a usual 11 u corridor about 0.28 s.
            Assert.AreEqual(40.0, Math.Min(steer.LateralSpeed, Tuning.PawnSpeed * BonusTrack.StartFactor * steer.TanCone), 1e-9);
        }

        [Test]
        public void Slalom_SameRunAt30_60And144Hz()
        {
            // Targets change on multiples of 1/6 s (contract 10.0): without the ramp the positions at every common time are
            // the same at the three rates; with the ramp and a turbo they stay within a fraction of a unit.
            var schedule = new (double, double)[] { (0.0, 5.0), (0.5, -3.0), (1.0, 9.0), (2.0 / 3.0 * 2.0, 0.0), (2.5, -12.0), (3.5, 4.0) };
            var steer = new SlalomSteer();
            var withTurbo = new SlalomSteer { Turbos = new[] { new SlalomTurbo(-20.0, 20.0, -120.0, -115.0) } };
            foreach (bool ramp in new[] { false, true })
            {
                Dictionary<int, Vec2d>[] samples = new Dictionary<int, Vec2d>[SimTestKit.CrossRates.Length];
                for (int r = 0; r < SimTestKit.CrossRates.Length; r++)
                {
                    int rate = SimTestKit.CrossRates[r];
                    Simulation sim = OpenRound(new SchedulePilot(schedule), rate, ramp ? withTurbo : steer, ramp);
                    samples[r] = new Dictionary<int, Vec2d>();
                    int boosts = 0;
                    while (sim.Time < 6.0 - 1e-9)
                    {
                        sim.Step();
                        foreach (SimEvent e in sim.LastEvents) boosts += e.Type == SimEventType.BoostStarted ? 1 : 0;
                        double sixth = sim.Time * 6.0;
                        int k = (int)Math.Round(sixth);
                        if (Math.Abs(sixth - k) < 1e-7) samples[r][k] = sim.Players[0].Pos;
                    }
                    if (ramp) Assert.AreEqual(1, boosts, "one turbo at " + rate + " Hz");
                }
                double tolerance = ramp ? 0.4 : 1e-6;
                foreach (KeyValuePair<int, Vec2d> kv in samples[1])
                {
                    for (int r = 0; r < samples.Length; r++)
                    {
                        Assert.IsTrue(samples[r].ContainsKey(kv.Key), "sample " + kv.Key + " at " + SimTestKit.CrossRates[r] + " Hz");
                        Vec2d p = samples[r][kv.Key];
                        Assert.AreEqual(kv.Value.X, p.X, tolerance, "x at t " + kv.Key / 6.0 + " (" + SimTestKit.CrossRates[r] + " Hz, ramp " + ramp + ")");
                        Assert.AreEqual(kv.Value.Y, p.Y, tolerance, "y at t " + kv.Key / 6.0 + " (" + SimTestKit.CrossRates[r] + " Hz, ramp " + ramp + ")");
                    }
                }
            }
        }

        [Test]
        public void Slalom_ATurboStripGivesTheBoostOnce()
        {
            var steer = new SlalomSteer { Turbos = new[] { new SlalomTurbo(-3.0, 3.0, -140.0, -135.0) } };
            Simulation sim = OpenRound(new SchedulePilot((0.0, 0.0)), 60, steer);
            int started = 0, ended = 0;
            double startedAt = double.NaN;
            while (sim.Time < 6.0 - 1e-9)
            {
                double y0 = sim.Players[0].Pos.Y;
                double t0 = sim.Time;
                bool boosted = sim.Players[0].BoostEnd > t0;
                sim.Step();
                foreach (SimEvent e in sim.LastEvents)
                {
                    if (e.Type == SimEventType.BoostStarted)
                    {
                        started++;
                        startedAt = e.Time;
                        Assert.AreEqual(e.Time + BonusTrack.TurboSeconds, e.Value, 1e-9);
                    }
                    if (e.Type == SimEventType.BoostEnded) ended++;
                }
                double step = sim.Players[0].Pos.Y - y0;
                Assert.AreEqual(Tuning.PawnSpeed * sim.Config.Dt * (boosted ? BonusTrack.TurboFactor : 1.0), step, 1e-9, "step at t " + t0);
            }
            Assert.AreEqual(1, started, "one BoostStarted for the strip");
            Assert.AreEqual(1, ended, "and its end");
            Assert.AreEqual((-140.0 + 150.0) / Tuning.PawnSpeed, startedAt, 1.0 / 60.0 + 1e-9, "on the strip");

            // A pawn beside the strip gets nothing.
            Simulation beside = OpenRound(new SchedulePilot((0.0, 10.0)), 60, steer);
            while (beside.Time < 6.0 - 1e-9)
            {
                beside.Step();
                foreach (SimEvent e in beside.LastEvents) Assert.AreNotEqual(SimEventType.BoostStarted, e.Type);
            }
        }

        [Test]
        public void Slalom_AShallowWallNeverHoldsThePawn_EvenPushedAcrossIt()
        {
            // A corridor whose left wall leans in at 35 degrees, then out: the pawn pushes into it with its target far left.
            double t = Math.Tan(35.0 * Math.PI / 180.0);
            var outline = new[]
            {
                new Vec2d(-10.0, -60.0), new Vec2d(10.0, -60.0), new Vec2d(10.0 + 40.0 * t, 60.0), new Vec2d(-10.0 + 40.0 * t, 60.0),
                new Vec2d(-10.0 + 40.0 * t, 20.0), new Vec2d(-10.0, -20.0),
            };
            foreach (double target in new[] { -100.0, (double?)null ?? double.NaN })
            {
                foreach (int rate in SimTestKit.CrossRates)
                {
                    var config = new SimConfig
                    {
                        ArenaHalfSize = 70.0, CellSize = 140.0 / 512.0, ArenaCornerRadius = 0.0, ArenaBoundary = new ArenaPolygon(outline, new Vec2d(0.0, -50.0)),
                        RoundDuration = 8.0, ConquestShare = 0.0, LassoEnabled = false, TickRate = rate, HeadGrace = BonusTrack.HeadGrace,
                        Slalom = new SlalomSteer(), SpeedRampStart = 3.4, SpeedRampEnd = 3.4, SpeedRampSeconds = 1.0,
                    };
                    var setup = new SimSetup
                    {
                        PlayerCount = 1, StartPositions = new[] { new Vec2d(-8.0, -50.0) }, StartHeadings = new[] { 0.5 * Math.PI }, HumanIndex = 0,
                        Domain = g => g.FillArena(1),
                    };
                    IController pilot = double.IsNaN(target) ? (IController)new SchedulePilot() : new SchedulePilot((0.0, target));
                    var sim = new Simulation(config, new[] { pilot }, setup);
                    double step = Tuning.PawnSpeed * 3.4 / rate;
                    while (!sim.Ended && sim.Players[0].Pos.Y < 55.0)
                    {
                        double y0 = sim.Players[0].Pos.Y;
                        sim.Step();
                        double progress = (sim.Players[0].Pos.Y - y0) / step;
                        Assert.Greater(progress, 0.75, "rate " + rate + ", target " + target + ": held at y " + y0);
                    }
                    Assert.GreaterOrEqual(sim.Players[0].Pos.Y, 55.0, "rate " + rate + ": the pawn got past the wall");
                }
            }
        }

        [Test]
        public void Slalom_ConfigChecks()
        {
            var setup = new SimSetup { PlayerCount = 1, StartPositions = new[] { Vec2d.Zero }, HumanIndex = 0 };
            Assert.Throws<ArgumentException>(() => new Simulation(new SimConfig { Slalom = new SlalomSteer { LateralSpeed = 0.0 } },
                                                                  new IController[] { new ExternalController() }, setup));
            Assert.Throws<ArgumentException>(() => new Simulation(new SimConfig { Slalom = new SlalomSteer { ConeHalfAngleDeg = 90.0 } },
                                                                  new IController[] { new ExternalController() }, setup));
            // The sideways move counts in the HeadGrace check: the default HeadGrace (1 u) is too short at 30 Hz.
            Assert.Throws<ArgumentException>(() => new Simulation(new SimConfig { Slalom = new SlalomSteer(), TickRate = 30, SpeedRampStart = 3.4, SpeedRampEnd = 3.4, SpeedRampSeconds = 1.0 },
                                                                  new IController[] { new ExternalController() }, setup));
            Assert.DoesNotThrow(() => new Simulation(new SimConfig { Slalom = new SlalomSteer(), TickRate = 30, SpeedRampStart = 3.4, SpeedRampEnd = 3.4, SpeedRampSeconds = 1.0, HeadGrace = BonusTrack.HeadGrace },
                                                     new IController[] { new ExternalController() }, setup));
        }

        [Test]
        public void ExternalController_ClampsItsTargetIntoTheCorridor()
        {
            BonusTrack track = Track(3);
            Simulation sim = SlalomRound(track, new ExternalController());
            var c = new ExternalController { TargetX = 500.0, Corridor = track };
            double y = track.Start.Y;
            Assert.IsTrue(track.SpanAt(y, y + c.CorridorLookAhead, out double left, out double right));
            Assert.AreEqual(right, c.SlalomTargetX(sim.View, 0).Value, 1e-12, "a drag past the right wall stops at the span");
            Assert.AreEqual(right, c.TargetX.Value, 1e-12, "and is stored, so the next drag back moves the pawn at once");
            c.TargetX = -500.0;
            Assert.AreEqual(left, c.ClampTarget(sim.View, 0).Value, 1e-12);
            c.TargetX = null;
            Assert.IsNull(c.SlalomTargetX(sim.View, 0), "no target: run straight");
            var free = new ExternalController { TargetX = 500.0 };
            Assert.AreEqual(500.0, free.SlalomTargetX(sim.View, 0).Value, "no corridor, no clamp");
        }

        // ------------------------------------------------------------------------------------------------------------
        // Score.

        [Test]
        public void Score_GatesBuildAStreakAndTheFinishPays()
        {
            var gates = new[] { new SlalomGate(-2.0, 10.0, -1), new SlalomGate(2.0, 20.0, 1), new SlalomGate(-2.0, 30.0, -1), new SlalomGate(2.0, 40.0, 1), new SlalomGate(-2.0, 50.0, -1) };
            var score = new SlalomScore(gates, 60.0);
            var events = new List<SlalomEvent>();
            score.Advance(new Vec2d(0.0, 0.0), new Vec2d(-2.5, 12.0), events);   // crosses gate 0 at x -2.08: passed
            score.Advance(new Vec2d(-2.5, 12.0), new Vec2d(2.0, 25.0), events);  // gate 1 at x 0.96: passed (within 2.0)
            score.Advance(new Vec2d(2.0, 25.0), new Vec2d(2.0, 35.0), events);   // gate 2 at x 2.0, 4 u off: missed
            score.Advance(new Vec2d(2.0, 35.0), new Vec2d(2.0, 34.0), events);   // going down: nothing
            score.Advance(new Vec2d(2.0, 35.0), new Vec2d(-4.0, 70.0), events);  // gates 3, 4 and the finish in one segment
            Assert.AreEqual(6, events.Count);
            Assert.AreEqual(SlalomEventKind.GatePassed, events[0].Kind);
            Assert.AreEqual(1, events[0].Coins);
            Assert.AreEqual(2, events[1].Coins, "x2");
            Assert.AreEqual(2, events[1].Streak);
            Assert.AreEqual(SlalomEventKind.GateMissed, events[2].Kind);
            Assert.AreEqual(0, events[2].Coins);
            Assert.AreEqual(0, events[2].Streak, "a missed gate resets the streak");
            Assert.AreEqual(SlalomEventKind.GatePassed, events[3].Kind);
            Assert.AreEqual(1, events[3].Coins, "the streak starts over");
            Assert.AreEqual(SlalomEventKind.GatePassed, events[4].Kind);
            Assert.AreEqual(2, events[4].Coins);
            Assert.AreEqual(SlalomEventKind.Finished, events[5].Kind);
            Assert.AreEqual(SlalomScore.FinishPay(4), events[5].Coins);
            Assert.AreEqual(60.0, events[5].Point.Y, 1e-12);
            Assert.IsTrue(score.Finished);
            Assert.AreEqual(4, score.GatesPassed);
            Assert.AreEqual(1, score.GatesMissed);
            Assert.AreEqual(2, score.BestStreak);
            Assert.AreEqual(1 + 2 + 1 + 2, score.GateCoins);
            Assert.AreEqual(score.GateCoins + SlalomScore.FinishPay(4), score.TotalCoins);
            events.Clear();
            score.Advance(new Vec2d(0.0, 70.0), new Vec2d(0.0, 90.0), events);
            Assert.AreEqual(0, events.Count, "nothing after the finish");

            Assert.AreEqual(1, SlalomScore.GatePay(1));
            Assert.AreEqual(3, SlalomScore.GatePay(3));
            Assert.AreEqual(SlalomScore.MaxMultiplier, SlalomScore.GatePay(9), "the multiplier is capped");
            Assert.AreEqual(1 + 2 + 3 * 6 + SlalomScore.FinishBase + 8, SlalomScore.MaxCoins(8));
        }

        // ------------------------------------------------------------------------------------------------------------
        // Pilots on the whole track.

        [Test]
        public void Track_ATargetPilotFinishesEveryTrackAndIsNeverHeld()
        {
            int levels = 12;
            double sumBest = 0.0, sumTimid = 0.0;
            for (int level = 0; level < levels; level++)
            {
                BonusTrack track = Track(level);
                string ctx = "level " + level + " (" + track.Layout + ")";
                RunResult best = RunTrack(track, new TrackPilot(track, true), ctx + " brave");
                RunResult timid = RunTrack(track, new TrackPilot(track, false), ctx + " timid");
                TestContext.Progress.WriteLine("slalom " + ctx + ": brave " + best.Coins + " / " + best.CoinsOnField + " coins + " + best.ScoreCoins
                                               + " (gates " + best.Gates + ") at " + best.FinishTime.ToString("0.0") + " s; timid " + timid.Coins
                                               + " + " + timid.ScoreCoins + " at " + timid.FinishTime.ToString("0.0") + " s; nominal "
                                               + track.FinishTime.ToString("0.0") + " s; worst progress " + Math.Min(best.WorstProgress, timid.WorstProgress).ToString("0.00"));
                Assert.IsFalse(double.IsNaN(best.FinishTime), ctx + ": the pilot reaches the finish line");
                Assert.Less(best.FinishTime, Duration - 2.0, ctx + ": with time to spare");
                Assert.GreaterOrEqual(best.Gates, BonusTrack.GateCount - 1, ctx + ": the pilot passes the gates");
                Assert.Greater(best.Coins, 0.7 * best.CoinsOnField, ctx + ": the pilot takes most of the coins");
                Assert.IsFalse(double.IsNaN(timid.FinishTime), ctx + ": the timid pilot finishes too");
                sumBest += best.Coins + best.ScoreCoins;
                sumTimid += timid.Coins + timid.ScoreCoins;
            }
            double meanBest = sumBest / levels, meanTimid = sumTimid / levels;
            TestContext.Progress.WriteLine("slalom economy: brave pilot " + meanBest.ToString("0.0") + " coins, timid pilot " + meanTimid.ToString("0.0"));
            Assert.That(meanBest, Is.InRange(85.0, 130.0), "a perfect run pays about 110 (docs/BONUS_LEVELS_V3.md 3.1)");
        }

        [Test]
        public void Track_APawnThatNeverSteersStillReachesTheEnd()
        {
            double sum = 0.0;
            int levels = 12;
            for (int level = 0; level < levels; level++)
            {
                BonusTrack track = Track(level);
                string ctx = "level " + level + " (" + track.Layout + ")";
                // No target at all: straight ahead, sliding along the walls.
                RunResult straight = RunTrack(track, new ExternalController(), ctx + " no target");
                // A target set once at the start and never moved (the corridor clamp pushes it along the walls).
                RunResult still = RunTrack(track, new ExternalController { TargetX = track.Start.X, Corridor = track }, ctx + " still thumb");
                TestContext.Progress.WriteLine("slalom " + ctx + ": no target " + straight.Coins + " + " + straight.ScoreCoins + " at "
                                               + straight.FinishTime.ToString("0.0") + " s (worst progress " + straight.WorstProgress.ToString("0.00")
                                               + "); still thumb " + still.Coins + " + " + still.ScoreCoins + " at " + still.FinishTime.ToString("0.0") + " s");
                Assert.IsFalse(double.IsNaN(straight.FinishTime), ctx + ": a pawn that never steers reaches the finish");
                Assert.IsFalse(double.IsNaN(still.FinishTime), ctx + ": a still thumb reaches the finish");
                sum += straight.Coins + straight.ScoreCoins;
            }
            TestContext.Progress.WriteLine("slalom economy: a pawn that never steers " + (sum / levels).ToString("0.0") + " coins");
            Assert.Greater(sum / levels, 8.0, "even a careless run is paid something");
        }

        [Test]
        public void Track_APilotFinishesAtEveryTickRate()
        {
            BonusTrack track = Track(5);
            foreach (int rate in SimTestKit.CrossRates)
            {
                RunResult r = RunTrack(track, new TrackPilot(track, true), "rate " + rate, rate);
                Assert.IsFalse(double.IsNaN(r.FinishTime), "rate " + rate);
                Assert.GreaterOrEqual(r.Gates, BonusTrack.GateCount - 1, "rate " + rate);
            }
        }
    }
}
