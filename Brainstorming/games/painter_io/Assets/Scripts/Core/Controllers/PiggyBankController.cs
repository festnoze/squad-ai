// Rule v2.15 (docs/BONUS_LEVELS_V3.md section 6, bonus level CASSE-TIRELIRES): the scripted piggy bank. Pure and
// deterministic: its only state is its plan, rebuilt from its own Rng at each petal, so the same seed draws the same petals
// whatever the tick rate.
using System;

namespace PainterIO.Core
{
    /// <summary>
    /// A piggy bank of the bonus level: it endlessly draws petals out of its small nest (a disc of radius nestRadius
    /// around nest), never aggressive. A petal leaves the nest, runs along an arc of ArcPoints waypoints at a reach drawn in
    /// [MinReach, MaxReach] from the nest centre (radius 0.72 x reach at both ends, the full reach at the apex) over a span
    /// drawn in [MinSpanDeg, MaxSpanDeg], and comes back to the nest; the next petal starts a gap drawn in [MinGapDeg,
    /// MaxGapDeg] further around the nest, always turning the same way (the sign of the piggy bank). With the round's
    /// SimConfig.NonCapturingPlayers flag its returns capture nothing, so the nest never grows and every petal is an exposed
    /// trail from the nest edge on: the piggy bank spends most of its time outside, with a long trail. The farthest a petal
    /// goes from the nest centre is MaxReach plus the turn of the pawn (MaxExtent bounds it for the layout).
    /// When the cell it aims at in the nest is no longer its own (the human captured part of the nest), it heads for the
    /// nearest cell it still owns. One instance per piggy bank (its plan is its own state).
    /// </summary>
    public sealed class PiggyBankController : IController
    {
        public const int ArcPoints = 5;
        public const double MinReach = 3.7, MaxReach = 4.4;
        public const double MinSpanDeg = 95.0, MaxSpanDeg = 150.0;
        public const double MinGapDeg = 10.0, MaxGapDeg = 40.0;

        /// <summary>Share of the reach at both ends of the arc (the apex is at the full reach).</summary>
        public const double EndShare = 0.72;

        /// <summary>A waypoint is reached within this distance (u), or when it is close and behind the head.</summary>
        public const double ReachRadius = 0.35;

        /// <summary>The return aims at this share of the nest radius from the nest centre.</summary>
        public const double HomeShare = 0.35;

        /// <summary>Farthest a head following this controller goes from its nest centre (u): MaxReach plus a turn margin.</summary>
        public const double MaxExtent = MaxReach + 0.6;

        private readonly Vec2d nest;
        private readonly double nestRadius;
        private readonly int sign;
        private readonly Rng rng;
        private readonly Vec2d[] arc = new Vec2d[ArcPoints];
        private Vec2d home;
        private double petalStart, nextStart;
        private int next;
        private bool planned, wentOut, homeChecked;

        /// <param name="nest">Centre of the nest (the piggy bank's start disc).</param>
        /// <param name="nestRadius">Radius of the nest (u).</param>
        /// <param name="seed">Seed of its petals.</param>
        /// <param name="firstAngle">Direction (radians, from the nest centre) where the first petal starts.</param>
        /// <param name="clockwise">The way its petals turn around the nest.</param>
        public PiggyBankController(Vec2d nest, double nestRadius, ulong seed, double firstAngle, bool clockwise)
        {
            this.nest = nest;
            this.nestRadius = nestRadius > 0.0 ? nestRadius : 1.0;
            sign = clockwise ? -1 : 1;
            rng = new Rng(seed);
            petalStart = firstAngle;
        }

        /// <summary>Centre of the nest.</summary>
        public Vec2d Nest => nest;

        /// <summary>Petals planned so far (tests).</summary>
        public int Petals { get; private set; }

        /// <summary>The waypoint the head steers to now (tests, probes).</summary>
        public Vec2d Target => next < ArcPoints ? arc[next] : home;

        public double? DesiredHeading(SimView view, int playerIndex)
        {
            PlayerState me = view.Player(playerIndex);
            if (!planned) Plan();
            if (!me.Home) wentOut = true;
            Vec2d pos = me.Pos;

            // The arc: skip every waypoint reached (bounded).
            double speed = view.Config.PawnSpeed * view.Config.PawnSpeedFactorOf(playerIndex);
            double turnRate = view.Config.TurnRateRad;
            double passRadius = turnRate > 0.0 ? 2.0 * speed / turnRate : 0.0;
            Vec2d forward = Vec2d.FromAngle(me.Heading);
            while (next < ArcPoints)
            {
                Vec2d rel = arc[next] - pos;
                double dist = rel.Length;
                bool reached = dist <= ReachRadius || (dist < passRadius && Vec2d.Dot(forward, rel) < 0.0);
                if (!reached) break;
                next++;
            }

            if (next >= ArcPoints)
            {
                // Back home after a trip out: the next petal starts at once (the head only dips into the nest).
                if (me.Home && wentOut)
                {
                    petalStart = nextStart;
                    Plan();
                    return Aim(pos, arc[0], me.Heading);
                }
                if (!homeChecked)
                {
                    homeChecked = true;
                    home = HomeTarget(view, me, home);
                }
                else if (!me.Home && Vec2d.Distance(pos, home) <= ReachRadius)
                {
                    // At the home point without being home: its cell was taken; aim at what is left of the nest.
                    home = HomeTarget(view, me, pos);
                }
                return Aim(pos, home, me.Heading);
            }
            return Aim(pos, arc[next], me.Heading);
        }

        private static double? Aim(Vec2d pos, Vec2d target, double heading)
        {
            Vec2d to = target - pos;
            return to.LengthSq > 1e-12 ? to.Angle() : heading;
        }

        /// <summary>Draws the next petal from petalStart: its reach, span, arc waypoints, home point and the next start.</summary>
        private void Plan()
        {
            planned = true;
            Petals++;
            double reach = rng.Range(MinReach, MaxReach);
            double span = rng.Range(MinSpanDeg, MaxSpanDeg) * Math.PI / 180.0;
            double gap = rng.Range(MinGapDeg, MaxGapDeg) * Math.PI / 180.0;
            for (int k = 0; k < ArcPoints; k++)
            {
                double t = k / (double)(ArcPoints - 1);
                double a = petalStart + sign * span * t;
                double r = reach * (EndShare + (1.0 - EndShare) * Math.Sin(Math.PI * t));
                arc[k] = nest + Vec2d.FromAngle(a) * r;
            }
            double end = petalStart + sign * span;
            home = nest + Vec2d.FromAngle(end) * (nestRadius * HomeShare);
            nextStart = Geo.WrapAngle(end + sign * gap);
            next = 0;
            wentOut = false;
            homeChecked = false;
        }

        /// <summary>
        /// The point the return aims at: the planned home point when its cell is still the player's own, else the centre of
        /// the own cell nearest to 'from' within the nest (searched in the square around the nest), else the nest centre.
        /// </summary>
        private Vec2d HomeTarget(SimView view, PlayerState me, Vec2d from)
        {
            OwnerGrid grid = view.Grid;
            if (grid.OwnerAt(home) == me.Id) return home;
            double reach = nestRadius + 1.0;
            if (!grid.TryCellOf(nest - new Vec2d(reach, reach), out int i0, out int j0)) { i0 = 0; j0 = 0; }
            if (!grid.TryCellOf(nest + new Vec2d(reach, reach), out int i1, out int j1)) { i1 = grid.Size - 1; j1 = grid.Size - 1; }
            byte[] cells = grid.Cells;
            double best = double.PositiveInfinity;
            Vec2d target = nest;
            for (int j = j0; j <= j1; j++)
            {
                for (int i = i0; i <= i1; i++)
                {
                    if (cells[grid.Index(i, j)] != me.Id) continue;
                    Vec2d c = grid.CellCenter(i, j);
                    double d = (c - from).LengthSq;
                    if (d < best)
                    {
                        best = d;
                        target = c;
                    }
                }
            }
            return target;
        }
    }
}
