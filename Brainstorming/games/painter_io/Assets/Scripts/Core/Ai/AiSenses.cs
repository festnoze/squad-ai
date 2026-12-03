// Bot AI v2: read-only geometric queries of the controller (copied from the legacy BotSenses so the legacy folder can be deleted
// later). Nothing here mutates the grid, a trail or any other object reachable from SimView; no allocation.
using System;
using System.Collections.Generic;

namespace PainterIO.Core
{
    internal static class AiSenses
    {
        /// <summary>Angular step between the rays that sample a 60 degree sector (9 rays: -30 .. +30 degrees).</summary>
        internal const double SectorStepRad = 7.5 * Math.PI / 180.0;
        internal const int SectorHalfRays = 4;
        internal const double SectorRadialStep = 1.0;

        /// <summary>Holes in the own domain shorter than this along the ray (rim notches, one-cell gaps) are not an edge.</summary>
        internal const double MinEdgeRun = 1.0;

        /// <summary>
        /// Distance from p to the trail restricted to the arcs [0, maxArc] (the exposed prefix when maxArc = L - HeadGrace).
        /// Stops early and returns the first distance found that is &lt;= stopAtOrBelow. +inf when the prefix is empty.
        /// </summary>
        internal static double DistanceToTrailPrefix(Trail trail, double maxArc, Vec2d p, double stopAtOrBelow)
        {
            return NearestOnTrailPrefix(trail, maxArc, p, stopAtOrBelow, out _);
        }

        /// <summary>Like DistanceToTrailPrefix, and also the nearest point q of the prefix (the first found when it stops early).</summary>
        internal static double NearestOnTrailPrefix(Trail trail, double maxArc, Vec2d p, double stopAtOrBelow, out Vec2d q)
        {
            q = p;
            int n = trail.Count;
            if (n == 0 || !(maxArc >= 0.0)) return double.PositiveInfinity;
            IReadOnlyList<Vec2d> pts = trail.Points;
            if (n == 1)
            {
                q = pts[0];
                return Vec2d.Distance(p, q);
            }
            IReadOnlyList<double> arc = trail.Arc;
            double best = double.PositiveInfinity;
            Vec2d a = pts[0];
            double s0 = 0.0;
            for (int k = 0; k < n - 1; k++)
            {
                if (s0 > maxArc) break;
                Vec2d b = pts[k + 1];
                double s1 = arc[k + 1];
                Vec2d end = b;
                if (s1 > maxArc)
                {
                    double len = s1 - s0;
                    end = len > 0.0 ? Vec2d.Lerp(a, b, (maxArc - s0) / len) : a;
                }
                double u = Geo.ClosestParamOnSegment(p, a, end);
                Vec2d c = Vec2d.Lerp(a, end, u);
                double d = Vec2d.Distance(p, c);
                if (d < best)
                {
                    best = d;
                    q = c;
                    if (best <= stopAtOrBelow) return best;
                }
                a = b;
                s0 = s1;
            }
            return best;
        }

        /// <summary>
        /// Samples the cells of the 60 degree sector with apex E, axis theta, radii 1 .. maxOut. Cell values: neutral 1, rival
        /// rivalValue, own and Void 0. total is normalized to the weight sum; left and right are the unnormalized halves.
        /// </summary>
        internal static void ScoreSector(OwnerGrid g, byte me, Vec2d apex, double theta, double maxOut, double rivalValue,
                                         out double total, out double left, out double right)
        {
            double sum = 0.0, weights = 0.0;
            left = 0.0;
            right = 0.0;
            for (int a = -SectorHalfRays; a <= SectorHalfRays; a++)
            {
                Vec2d dir = Vec2d.FromAngle(theta + a * SectorStepRad);
                for (double r = 1.0; r <= maxOut + 1e-9; r += SectorRadialStep)
                {
                    byte o = g.OwnerAt(apex + dir * r);
                    double v;
                    if (o == me || o == OwnerGrid.Void) v = 0.0;
                    else if (o == OwnerGrid.Neutral) v = 1.0;
                    else v = rivalValue;
                    double wv = r * v;
                    weights += r;
                    sum += wv;
                    if (a > 0) left += wv;
                    else if (a < 0) right += wv;
                    else
                    {
                        left += 0.5 * wv;
                        right += 0.5 * wv;
                    }
                }
            }
            total = weights > 0.0 ? sum / weights : 0.0;
        }

        /// <summary>
        /// The first point along dir from the head that enters a cell not owned by me, skipping holes shorter than MinEdgeRun.
        /// False when the whole ray stays on own cells inside the grid.
        /// </summary>
        internal static bool EdgePoint(OwnerGrid g, Func<byte, bool> notMine, Func<byte, bool> mine, Vec2d head, Vec2d dir,
                                       double reach, out Vec2d edge)
        {
            Vec2d from = head;
            Vec2d far = head + dir * reach;
            for (int hole = 0; hole < 8; hole++)
            {
                if (!GridRaster.FirstEntry(g, from, far, notMine, out double u)) break;
                Vec2d e = Vec2d.Lerp(from, far, u);
                Vec2d probe = e + dir * MinEdgeRun;
                if (!GridRaster.FirstEntry(g, e, probe, mine, out double back))
                {
                    edge = e;
                    return true;
                }
                from = Vec2d.Lerp(e, probe, back);
            }
            edge = head;
            return false;
        }

        /// <summary>
        /// True when the segment a-b properly crosses a stored trail segment whose end arc is &lt;= maxArc (the older part of
        /// the trail).
        /// </summary>
        internal static bool CrossesTrail(Trail trail, double maxArc, Vec2d a, Vec2d b)
        {
            int n = trail.Count;
            if (n < 2) return false;
            IReadOnlyList<Vec2d> pts = trail.Points;
            IReadOnlyList<double> arc = trail.Arc;
            double minX = Math.Min(a.X, b.X), maxX = Math.Max(a.X, b.X);
            double minY = Math.Min(a.Y, b.Y), maxY = Math.Max(a.Y, b.Y);
            Vec2d p = pts[0];
            for (int k = 0; k < n - 1; k++)
            {
                Vec2d q = pts[k + 1];
                if (arc[k + 1] > maxArc) break;
                if (Math.Max(p.X, q.X) >= minX && Math.Min(p.X, q.X) <= maxX && Math.Max(p.Y, q.Y) >= minY && Math.Min(p.Y, q.Y) <= maxY
                    && Geo.ProperIntersect(a, b, p, q, out _, out _)) return true;
                p = q;
            }
            return false;
        }

        /// <summary>Seconds a head needs to turn from its heading to face the point (0 when turns are instant).</summary>
        internal static double TurnTime(double heading, Vec2d from, Vec2d to, double turnRateRad)
        {
            if (!(turnRateRad > 0.0)) return 0.0;
            Vec2d rel = to - from;
            if (rel.LengthSq < 1e-12) return 0.0;
            return Math.Abs(Geo.WrapAngle(rel.Angle() - heading)) / turnRateRad;
        }
    }

    /// <summary>
    /// Last line of defence of a bot for which crossing its own exposed trail is lethal (rule v2.1: a player without the
    /// SelfCross skill; before v2.1 the round's SelfCrossAllowed, which every player's skills repeat). Every tick it plays
    /// the heading the brain wants HorizonSeconds ahead with the simulation's own movement; when that path crosses the
    /// trail before it gets home, it steers at the nearest heading (15 degree steps, both sides) whose path does not. It
    /// reads THAT player's skill, so in one round a bot with SelfCross steers freely and one without never crosses.
    /// No randomness: the rare "easy mistake" that used to switch the guard off for a whole exit is gone (contract
    /// section 5: a bot without SelfCross must never cross its own exposed trail).
    /// </summary>
    internal sealed class SelfCrossGuard
    {
        private const double HorizonSeconds = 1.5;
        private readonly List<SelfCrossing> crossings = new List<SelfCrossing>();
        private readonly PlayerState projected = new PlayerState();

        /// <summary>True when crossing its own exposed trail eliminates that player.</summary>
        internal static bool Lethal(SimView view, int playerIndex)
        {
            PlayerSkills skills = view.Config.SkillsOf(playerIndex);
            return skills != null ? !skills.SelfCross : !view.Config.SelfCrossAllowed;
        }

        public double? Steer(SimView view, int playerIndex, double? desired)
        {
            PlayerState player = view.Player(playerIndex);
            if (player.Home || player.Trail.Count < 2 || !Lethal(view, playerIndex)) return desired;

            double target = desired ?? player.DesiredHeading;
            double bestTime = SafeTime(view, playerIndex, target);
            if (bestTime >= HorizonSeconds) return desired;
            double bestHeading = target;
            for (int angle = 15; angle <= 180; angle += 15)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    double candidate = Geo.WrapAngle(target + side * angle * Math.PI / 180.0);
                    double safeTime = SafeTime(view, playerIndex, candidate);
                    if (safeTime >= HorizonSeconds) return candidate;
                    if (safeTime > bestTime)
                    {
                        bestTime = safeTime;
                        bestHeading = candidate;
                    }
                }
            }
            return bestTime > 0.0 ? bestHeading : desired;
        }

        private double SafeTime(SimView view, int index, double desired)
        {
            PlayerState player = view.Player(index);
            SimConfig config = view.Config;
            double dt = config.Dt;
            double speed = view.AwaySpeedOf(index);   // the bot's real trailing speed (its difficulty handicap and, rule v2.8, its away speed included)
            Vec2d position = player.Pos;
            projected.Heading = player.Heading;
            projected.DesiredHeading = desired;
            projected.Spark = player.Spark;
            projected.BorderRiding = player.BorderRiding;
            projected.BorderRideSign = player.BorderRideSign;
            projected.BorderRideInput = player.BorderRideInput;
            projected.BorderRideStart = player.BorderRideStart;
            projected.BorderContactStart = player.BorderContactStart;
            int steps = Math.Max(1, (int)Math.Ceiling(HorizonSeconds / dt));
            for (int i = 0; i < steps; i++)
            {
                projected.Heading = Geo.MoveTowardsAngle(projected.Heading, desired, config.TurnRateRad * dt);
                Vec2d next = view.CanBorderRide(index)
                    ? BorderRide.Move(config, view.Arena, projected, position, speed * dt, config.BorderHoldAngleRad, view.Time + i * dt, dt,
                                      view.BorderRideFactorOf(index))
                    : view.Arena.Step(position, Vec2d.FromAngle(projected.Heading) * (speed * dt), config.BorderHoldAngleRad);
                if (player.Trail.SelfCrossings(position, next, 0.0, player.Trail.Length, crossings) > 0)
                {
                    if (!GridRaster.FirstEntry(view.Grid, position, next, owner => owner == player.Id, out double homeAt) ||
                        crossings[0].U < homeAt)
                        return i * dt + crossings[0].U * dt;
                }
                if (view.Grid.OwnerAt(next) == player.Id) return HorizonSeconds;
                position = next;
            }
            return HorizonSeconds;
        }
    }
}
