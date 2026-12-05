// Bonus level, rule v2.15 (docs/BONUS_LEVELS_V3.md section 4): the score of the SLALOM that is not coins of the field,
// the slalom gates with their streak and the finish line with its payout. Pure and deterministic: it reads the head's
// path segment by segment (the runtime feeds it every frame, the tests every tick) and says what happened.
using System;
using System.Collections.Generic;

namespace PainterIO.Core
{
    /// <summary>What happened on a path segment of the slalom.</summary>
    public enum SlalomEventKind
    {
        /// <summary>The head crossed a gate line between its poles: Coins paid, Streak after it.</summary>
        GatePassed = 0,
        /// <summary>The head crossed a gate line outside its poles: the streak is lost (Streak 0, no coin).</summary>
        GateMissed = 1,
        /// <summary>The head crossed the finish line: Coins = the finish payout.</summary>
        Finished = 2,
    }

    /// <summary>One event of SlalomScore.Advance.</summary>
    public struct SlalomEvent
    {
        public SlalomEventKind Kind;
        /// <summary>The gate index (GatePassed, GateMissed); -1 for Finished.</summary>
        public int Gate;
        /// <summary>Coins this event pays (GameSession.AddBonusExtraCoins).</summary>
        public int Coins;
        /// <summary>The streak after the event (gates passed in a row).</summary>
        public int Streak;
        /// <summary>Where the head crossed the line.</summary>
        public Vec2d Point;
    }

    /// <summary>
    /// The gates and the finish of one slalom run. A gate pays GatePay(streak) coins: 1 coin times the streak multiplier
    /// (the streak after this gate, capped at MaxMultiplier: x1, x2, x3, x3...); a missed gate resets the streak to 0. The
    /// finish line pays FinishPay(gates passed) = FinishBase + the gates passed. The streak multiplies the gate coins only.
    /// </summary>
    public sealed class SlalomScore
    {
        /// <summary>The highest streak multiplier of a gate's coins.</summary>
        public const int MaxMultiplier = 3;

        /// <summary>Coins of the finish line before the gates passed are added.</summary>
        public const int FinishBase = 2;

        private readonly SlalomGate[] gates;
        private readonly double finishY;

        public SlalomScore(BonusTrack track) : this(track != null ? track.Gates : null, track != null ? track.FinishY : double.PositiveInfinity)
        {
        }

        public SlalomScore(SlalomGate[] gates, double finishY)
        {
            this.gates = gates != null ? (SlalomGate[])gates.Clone() : new SlalomGate[0];
            this.finishY = finishY;
        }

        /// <summary>The next gate to cross (== GateCount once every gate is behind).</summary>
        public int NextGate { get; private set; }
        public int GateCount => gates.Length;
        public int Streak { get; private set; }
        public int BestStreak { get; private set; }
        public int GatesPassed { get; private set; }
        public int GatesMissed { get; private set; }
        /// <summary>Coins paid by the gates so far.</summary>
        public int GateCoins { get; private set; }
        public bool Finished { get; private set; }
        /// <summary>Coins paid by the finish line (0 before it).</summary>
        public int FinishCoins { get; private set; }
        /// <summary>Every coin this score paid (gates and finish).</summary>
        public int TotalCoins => GateCoins + FinishCoins;

        /// <summary>Coins a gate passed with that streak (after it) pays: min(streak, MaxMultiplier), 0 for a streak below 1.</summary>
        public static int GatePay(int streak) => streak < 1 ? 0 : Math.Min(streak, MaxMultiplier);

        /// <summary>Coins of the finish line after that many gates passed.</summary>
        public static int FinishPay(int gatesPassed) => FinishBase + Math.Max(0, gatesPassed);

        /// <summary>The most a run can be paid by gates and finish: every gate in one streak, then the finish.</summary>
        public static int MaxCoins(int gateCount)
        {
            int total = 0;
            for (int k = 1; k <= gateCount; k++) total += GatePay(k);
            return total + FinishPay(gateCount);
        }

        /// <summary>
        /// The head moved from 'from' to 'to': every gate line and the finish line crossed upward on that segment, in
        /// order, are judged (the crossing x interpolated on the segment) and appended to events (may be null). Nothing
        /// happens once Finished. A segment that does not go up crosses nothing.
        /// </summary>
        public void Advance(Vec2d from, Vec2d to, List<SlalomEvent> events)
        {
            if (Finished || !(to.Y > from.Y)) return;
            while (NextGate < gates.Length && gates[NextGate].Y <= to.Y)
            {
                SlalomGate g = gates[NextGate];
                if (g.Y < from.Y)
                {
                    // Already behind at the start of the segment (a run that began past it): a miss.
                    Judge(NextGate, false, new Vec2d(from.X, g.Y), events);
                    continue;
                }
                double x = Lerp(from, to, g.Y);
                Judge(NextGate, Math.Abs(x - g.X) <= BonusTrack.PoleOffset, new Vec2d(x, g.Y), events);
            }
            if (finishY <= to.Y)
            {
                Finished = true;
                FinishCoins = FinishPay(GatesPassed);
                events?.Add(new SlalomEvent
                {
                    Kind = SlalomEventKind.Finished, Gate = -1, Coins = FinishCoins, Streak = Streak,
                    Point = new Vec2d(finishY >= from.Y ? Lerp(from, to, finishY) : to.X, finishY),
                });
            }
        }

        private void Judge(int index, bool passed, Vec2d point, List<SlalomEvent> events)
        {
            NextGate = index + 1;
            int coins = 0;
            if (passed)
            {
                Streak++;
                GatesPassed++;
                if (Streak > BestStreak) BestStreak = Streak;
                coins = GatePay(Streak);
                GateCoins += coins;
            }
            else
            {
                Streak = 0;
                GatesMissed++;
            }
            events?.Add(new SlalomEvent
            {
                Kind = passed ? SlalomEventKind.GatePassed : SlalomEventKind.GateMissed, Gate = index, Coins = coins, Streak = Streak, Point = point,
            });
        }

        private static double Lerp(Vec2d a, Vec2d b, double y)
        {
            double dy = b.Y - a.Y;
            if (!(Math.Abs(dy) > 1e-12)) return b.X;
            double t = (y - a.Y) / dy;
            if (t < 0.0) t = 0.0;
            else if (t > 1.0) t = 1.0;
            return a.X + (b.X - a.X) * t;
        }
    }
}
