// Bot AI v2: conquest (the loop shapes of M2-1), the way home, the patrol and guard behaviour at home (M2-3), and the ring and
// lasso (M2-8).
using System;

namespace PainterIO.Core
{
    public sealed partial class AiController
    {
        private const double RingRange = 8.0;            // the ring is considered only when this close to the head
        private const double BonusRangeMin = 6.0;        // field bonuses (rule v2.0): the range runs from here to BonusRangeMax by personality
        private const double BonusRangeMax = 12.0;
        private const double BonusRefreshLeft = 1.0;     // seconds of the same effect left below which a bonus is wanted again
        private const double BombRangeMax = 24.0;        // rule v2.5: the farthest a bot walks for a bomb, however rich the blast
        private const double BombHeadValue = 0.6;        // range factor added per rival head inside the blast (at most 3 counted)
        private const double BombDomainValue = 0.8;        // range factor added when the whole blast disc is rival domain
        private const double BombTrailFactor = 1.5;      // trail budget per u of the way to a bomb (it closes the excursion: < 2)
        private const double BombRaceSlack = 0.3;        // s: a rival that can pick the bomb up this much later still wins the race
        private const double BombDangerSeconds = 2.0;    // a rival's blast is feared when it reaches the bomb within the way out + this
        private const double BombDangerMargin = 1.5;     // u beyond a feared blast radius the bot aims at when it leaves the disc
        private const double BombEscapeInset = 1.2;     // u inside the own border an escape point stays (the head circles it)
        private const double BombEnterSlack = 0.25;      // u beyond the radius at which a feared blast starts to count,
        private const double BombHoldSlack = 3.0;        // and while the bot is already leaving (hysteresis: it holds outside)
        private static readonly double[] BombEscapeAngles =
            { 0.0, Math.PI / 6.0, -Math.PI / 6.0, Math.PI / 3.0, -Math.PI / 3.0, Math.PI / 2.0, -Math.PI / 2.0 };
        private static readonly double[] BombSampleCos = SampleRing(true);
        private static readonly double[] BombSampleSin = SampleRing(false);
        private const double RingThreatRadius = 6.0;     // no visible enemy head this close to the bot or the ring
        private const double LassoMinBack = 3.0;         // a lasso curl crosses the trail at least this far back along its arc
        private const double CurlOvershoot = 1.2;
        private const double CurlMinWidth = 2.5;
        private const double CurlMaxWidth = 6.0;
        private const double LassoChance = 0.75;
        private const double AvoidRecentArc = 1.0;       // the last 1 u of trail never counts as a crossing
        private const int HomeFanRays = 24;             // no SelfCross: rays tried for a way home that does not cross the own trail
        private const double HomeDetourFactor = 4.0;     // such a way may be this many times the direct distance long,
        private const double HomeDetourMinReach = 12.0;  // and is always searched at least this far (u)
        private const double MinSegment = 0.6;           // two waypoints closer than this make a degenerate loop
        private const double ReturnProgress = 0.25;      // coming this much closer to home (u) counts as progress
        private const double ReturnStuckSeconds = 1.5;   // riding the boundary without progress for this long: stuck in a pocket
        private const double WallFollowSeconds = 1.0;    // then the bot follows the boundary one way for this long
        private const double ArcRadiusFactor = 0.75;
        private static readonly double[] ArcAngles = { -70.0 * Math.PI / 180.0, -35.0 * Math.PI / 180.0, 0.0, 35.0 * Math.PI / 180.0, 70.0 * Math.PI / 180.0 };

        // ------------------------------------------------------------------------------------------------------------
        // Conquest

        private bool TryStartPlan(PlayerState me, double t)
        {
            return PlanLoop(me, t, 1.0) || PlanLoop(me, t, 0.6);
        }

        private AiShape DrawShape()
        {
            double wb = eff.ShapeWeight(AiShape.Bite), ws = eff.ShapeWeight(AiShape.Strip);
            double wl = eff.ShapeWeight(AiShape.Lobe), wa = eff.ShapeWeight(AiShape.Arc);
            double x = rng.NextDouble() * (wb + ws + wl + wa);
            if ((x -= wb) < 0.0) return AiShape.Bite;
            if ((x -= ws) < 0.0) return AiShape.Strip;
            if ((x -= wl) < 0.0) return AiShape.Lobe;
            return AiShape.Arc;
        }

        /// <summary>
        /// Writes the waypoints of a loop shape into plan[0 ..] (the closing point R is added by the caller) and returns how
        /// many. 0 means the shape does not fit (first point on own domain, or two points almost on top of each other).
        /// </summary>
        private int BuildShape(AiShape shape, Vec2d e, Vec2d dir, Vec2d side, double depth, double widthFactor, out double width)
        {
            int n = 0;
            width = 0.0;
            switch (shape)
            {
                case AiShape.Strip:
                {
                    double dd = Math.Max(AiTraits.MinDepth, 0.4 * depth);
                    double ww = Math.Max(3.0, 1.9 * depth * widthFactor);
                    Vec2d a = e + dir * dd;
                    plan[n++] = planArena.ClampInside(a);
                    plan[n++] = planArena.ClampInside(a + side * (0.5 * ww));
                    plan[n++] = planArena.ClampInside(a + side * ww);
                    width = ww;
                    break;
                }
                case AiShape.Lobe:
                {
                    double dd = 1.25 * depth;
                    double ww = Math.Max(2.0, 0.35 * depth * widthFactor);
                    Vec2d a = e + dir * dd;
                    plan[n++] = planArena.ClampInside(a);
                    plan[n++] = planArena.ClampInside(a + side * ww);
                    width = ww;
                    break;
                }
                case AiShape.Arc:
                {
                    double r = ArcRadiusFactor * depth;
                    double sign = Vec2d.Dot(side, dir.Perp()) >= 0.0 ? 1.0 : -1.0;
                    double baseAngle = dir.Angle();
                    for (int k = 0; k < ArcAngles.Length; k++)
                        plan[n++] = planArena.ClampInside(e + Vec2d.FromAngle(baseAngle + sign * ArcAngles[k]) * r);
                    width = 2.0 * r * Math.Sin(70.0 * Math.PI / 180.0);
                    break;
                }
                default:
                {
                    double ww = depth * widthFactor;
                    Vec2d a = e + dir * depth;
                    plan[n++] = planArena.ClampInside(a);
                    plan[n++] = planArena.ClampInside(plan[0] + side * ww);
                    width = ww;
                    break;
                }
            }
            if (view.Grid.OwnerAt(plan[0]) == myId) return 0;   // the sector beyond E is own domain after all (hole, clamp)
            Vec2d prev = e;
            for (int k = 0; k < n; k++)
            {
                if (Vec2d.Distance(prev, plan[k]) < MinSegment) return 0;
                prev = plan[k];
            }
            return n;
        }

        /// <summary>At least a third of a sample of the loop's area is not own domain (neutral or rival).</summary>
        private bool LoopHasGain(Vec2d e, int n)
        {
            OwnerGrid g = view.Grid;
            Vec2d c = e;
            for (int k = 0; k < n; k++) c = c + plan[k];
            c = c / (n + 1);
            int total = 0, gain = 0;
            for (int k = 0; k < n; k++)
            {
                for (int s = 0; s < 2; s++)
                {
                    byte o = g.OwnerAt(Vec2d.Lerp(c, plan[k], s == 0 ? 0.5 : 0.85));
                    total++;
                    if (o != myId && o != OwnerGrid.Void) gain++;
                }
            }
            return gain * 3 >= total;
        }

        private bool PlanLoop(PlayerState me, double t, double scale)
        {
            SimConfig c = view.Config;
            OwnerGrid g = view.Grid;
            Vec2d head = me.Pos;
            double reach = 3.0 * c.ArenaHalfSize;
            double depthMin = eff.DepthMin * scale * depthScale * eff.ExcursionDepthFactor;
            double depthMax = eff.DepthMax * scale * depthScale * eff.ExcursionDepthFactor;
            // Difficulty (section 16): a sharp bot plans inside its leash (the deepest shape, the lobe, reaches 1.25 x the depth).
            if (depthMax * 1.25 > traits.HomeLeash)
            {
                depthMax = traits.HomeLeash / 1.25;
                if (depthMin > depthMax) depthMin = depthMax;
            }
            double maxOut = Math.Max(depthMax * 1.25, 1.0);
            double rival = eff.RivalDomainValue * rivalBoost;
            double radius = traits.SenseRadius;
            double midDepth = 0.5 * maxOut;

            double step = 2.0 * Math.PI / RayCount;
            double phase = rng.NextDouble() * step;
            for (int d = 0; d < RayCount; d++)
            {
                scoreScratch[d] = double.NegativeInfinity;
                double theta = phase + d * step;
                thetaScratch[d] = theta;
                Vec2d dir = Vec2d.FromAngle(theta);
                if (!AiSenses.EdgePoint(g, notMine, isMine, head, dir, reach, out Vec2d e)) continue;
                // An edge inside the rim band leaves no room for an excursion in that direction.
                if (planArena.SignedDistance(e) > -planArena.Margin) continue;
                AiSenses.ScoreSector(g, myId, e, theta, maxOut, rival, out double tot, out double l, out double r);
                if (!(tot > 0.0)) continue;
                Vec2d mid = e + dir * midDepth;
                double risk = 0.0;
                for (int k = 0; k < srcCount; k++)
                    risk += Math.Max(0.0, 1.0 - Vec2d.Distance(srcPos[k], mid) / radius);
                double compact = Math.Min(3.0, Vec2d.Distance(e, anchor) / 10.0);
                scoreScratch[d] = tot * rng.Range(0.85, 1.15) - eff.RiskWeight * risk - eff.CompactWeight * compact
                                  - 0.02 * Vec2d.Distance(head, e);
                edgeScratch[d] = e;
                leftScratch[d] = l;
                rightScratch[d] = r;
            }

            double depth = rng.Range(depthMin, depthMax);
            double widthFactor = rng.Range(0.7, 1.3);
            bool tieLeft = rng.NextDouble() < 0.5;
            double mySpeed = view.AwaySpeedOf(self);   // KillSpeedBoost, the Boost bonus, the difficulty handicap and (rule v2.8) the away speed

            for (int attempt = 0; attempt < PlanAttempts; attempt++)
            {
                int best = -1;
                for (int d = 0; d < RayCount; d++)
                {
                    if (scoreScratch[d] > double.NegativeInfinity && (best < 0 || scoreScratch[d] > scoreScratch[best])) best = d;
                }
                if (best < 0) return false;
                scoreScratch[best] = double.NegativeInfinity;

                Vec2d dir = Vec2d.FromAngle(thetaScratch[best]);
                Vec2d e = edgeScratch[best];
                bool toLeft = leftScratch[best] > rightScratch[best] || (leftScratch[best] == rightScratch[best] && tieLeft);
                Vec2d side = toLeft ? dir.Perp() : -dir.Perp();

                Vec2d r = e - dir * 1.0;
                if (g.OwnerAt(r) != myId && !GridQueries.NearestOwned(g, myId, e, SearchRadius, out r, out _)) continue;

                AiShape shape = DrawShape();
                double dep = depth;
                int n = BuildShape(shape, e, dir, side, dep, widthFactor, out double width);
                if (n == 0) continue;
                double outLength = LoopLength(e, n, r);

                // End of round: the loop must end a little before the round does.
                double transit = Vec2d.Distance(head, e);
                double budget = (c.RoundDuration - AiTraits.EndOfRoundSlack - t) * mySpeed - transit;
                if (outLength > budget)
                {
                    dep = depth * budget / outLength;
                    if (dep < AiTraits.MinDepth) continue;
                    n = BuildShape(shape, e, dir, side, dep, widthFactor, out width);
                    if (n == 0) continue;
                    outLength = LoopLength(e, n, r);
                }
                if (!LoopHasGain(e, n)) continue;

                plan[n] = r;
                if (!SafeToStart(e, n + 1, outLength, mySpeed)) continue;

                planCount = n + 1;
                planIndex = 0;
                planExit = e;
                planOutLength = outLength;
                planSide = side;
                planWidth = width;
                LastShape = shape;
                ShapeUses[(int)shape]++;
                double maxDepth = 0.0;
                for (int k = 0; k < n; k++) maxDepth = Math.Max(maxDepth, Vec2d.Dot(plan[k] - e, dir));
                DepthSum += maxDepth;
                PlansMade++;
                return true;
            }
            return false;
        }

        /// <summary>Length of the trail of a loop: exit, the n waypoints, then the straight way back to R.</summary>
        private double LoopLength(Vec2d e, int n, Vec2d r)
        {
            double len = 0.0;
            Vec2d prev = e;
            for (int k = 0; k < n; k++)
            {
                len += Vec2d.Distance(prev, plan[k]);
                prev = plan[k];
            }
            return len + Vec2d.Distance(prev, r);
        }

        /// <summary>
        /// A loop may start only when the nearest enemy (or remembered enemy) needs longer to reach it than the bot needs to
        /// draw it. plan[0 .. count - 1] is the loop with R last.
        /// </summary>
        private bool SafeToStart(Vec2d e, int count, double outLength, double mySpeed)
        {
            if (srcCount == 0) return true;
            SimConfig c = view.Config;
            double needed = eff.StartSafety * traits.DepartureSafetyFactor * outLength / mySpeed;
            // Difficulty (section 16): a short-sighted bot does not look past its danger radius before it leaves.
            double sight = traits.DangerSenseRadius;
            Vec2d head = view.Player(self).Pos;
            for (int k = 0; k < srcCount; k++)
            {
                Vec2d pos = srcPos[k];
                if (Vec2d.Distance(pos, head) > sight) continue;
                double d = Geo.DistancePointSegment(pos, e, plan[0]);
                for (int j = 1; j < count; j++) d = Math.Min(d, Geo.DistancePointSegment(pos, plan[j - 1], plan[j]));
                double contact = c.ContactRadiusOf(srcIndex[k]);   // rule v2.1: the reach of THAT enemy (its ArcReach)
                double tReach = Math.Max(0.0, d - srcSlack[k] - contact) / srcSpeed[k];
                if (tReach < needed) return false;
            }
            return true;
        }

        private void UpdateOut(PlayerState me, double t)
        {
            OwnerGrid g = view.Grid;
            // Skip every excursion point (not R) that has become own domain.
            while (planIndex < planCount - 1 && g.OwnerAt(plan[planIndex]) == myId) planIndex++;
            // R is no longer own: head for the nearest own domain instead.
            if (planCount > 0 && g.OwnerAt(plan[planCount - 1]) != myId
                && GridQueries.NearestOwned(g, myId, trailing ? me.Pos : planExit, SearchRadius, out Vec2d fresh, out _))
                plan[planCount - 1] = fresh;

            if (Intent == AiIntent.Roam && !SafeToStart(planExit, planCount, planOutLength, speed))
            {
                // An enemy came close to the planned loop while the bot was still walking to its start: hesitate.
                planCount = planIndex = 0;
                Intent = AiIntent.Patrol;
                planRetryAt = t + PlanRetrySeconds;
                UpdatePatrolTarget(me);
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Return and patrol

        private void UpdateReturnTarget(PlayerState me, double t)
        {
            OwnerGrid g = view.Grid;
            bool refresh = !returnHasTarget || g.OwnerAt(returnTarget) != myId || t - returnTime >= ReturnRetargetSeconds - 1e-9;
            if (refresh)
            {
                returnHasTarget = GridQueries.NearestOwned(g, myId, me.Pos, SearchRadius, out returnTarget, out _);
                if (returnHasTarget && !my.SelfCross) HomeAroundTrail(me, ref returnTarget, out _);
                returnTime = t;
            }
            target = returnTarget;
            hasTarget = returnHasTarget;

            // A bot that rides the boundary and has not come closer to home for ReturnStuckSeconds is caught in a pocket of a
            // concave boundary: every heading at home pushes into the rim and reverses the ride, so it would shuttle there
            // for ever with a trail that never stops growing. It then follows the boundary one way for a while (Steer holds
            // the tangent) before it aims at home again. Never triggered while the way home gets shorter.
            if (distHome < returnBest - ReturnProgress)
            {
                returnBest = distHome;
                returnBestAt = t;
            }
            else if (me.BorderRiding && t >= wallFollowUntil && t - returnBestAt > ReturnStuckSeconds)
            {
                wallFollowUntil = t + WallFollowSeconds;
                returnBest = double.PositiveInfinity;   // measure the progress afresh from where the hold ends
                returnBestAt = wallFollowUntil;
            }
        }

        /// <summary>
        /// Rule v2.1, only for a bot without the SelfCross skill (crossing its own exposed trail eliminates it): when the
        /// straight way from the head to the own-domain point 'home' crosses the own trail, replaces it by the nearest own-domain
        /// entry found along HomeFanRays rays around the head (GridRaster.FirstEntry; a ray that leaves the arena first is
        /// dropped) whose straight way crosses nothing, and returns true with its distance. False (home unchanged) when the
        /// straight way is free, or when no ray is: the steering guard (SelfCrossGuard) then walks the bot around its trail.
        /// </summary>
        private bool HomeAroundTrail(PlayerState me, ref Vec2d home, out double distance)
        {
            distance = 0.0;
            Trail trail = me.Trail;
            double maxArc = trail.Length - AvoidRecentArc;
            Vec2d head = me.Pos;
            if (!(maxArc > 0.0) || !AiSenses.CrossesTrail(trail, maxArc, head, home)) return false;
            OwnerGrid g = view.Grid;
            double direct = Vec2d.Distance(head, home);
            double reach = Math.Min(SearchRadius, Math.Max(HomeDetourMinReach, HomeDetourFactor * direct));
            double baseAngle = (home - head).Angle();
            double best = double.PositiveInfinity;
            Vec2d bestPoint = home;
            for (int k = 1; k < HomeFanRays; k++)
            {
                Vec2d dir = Vec2d.FromAngle(baseAngle + k * (2.0 * Math.PI / HomeFanRays));
                Vec2d far = head + dir * reach;
                if (!GridRaster.FirstEntry(g, head, far, mineOrVoid, out double u)) continue;
                double d = u * reach;
                if (d >= best) continue;
                Vec2d entry = Vec2d.Lerp(head, far, u);
                Vec2d candidate = entry + dir * 0.5;
                if (g.OwnerAt(candidate) != myId)
                {
                    candidate = entry + dir * (0.5 * g.CellSize);
                    if (g.OwnerAt(candidate) != myId) continue;   // the ray reached the arena rim first
                }
                if (AiSenses.CrossesTrail(trail, maxArc, head, candidate)) continue;
                best = d;
                bestPoint = candidate;
            }
            if (double.IsPositiveInfinity(best)) return false;
            home = bestPoint;
            distance = best;
            return true;
        }

        /// <summary>
        /// Walks along the own border from the inside: aims at the border point 35 degrees off the heading, pulled back by
        /// PatrolInset. In a dead end (no border within 2.5 u) it flips side and makes a small orbit. A guardian that sees an
        /// enemy drifts toward the border on that side instead (M2-3), ready to cut what crosses its domain. Hunters stalk through
        /// TryStalk (iteration 3). The walking side and the angle vary from one stay at home to the next.
        /// </summary>
        private void UpdatePatrolTarget(PlayerState me)
        {
            OwnerGrid g = view.Grid;
            // Difficulty (section 16): the bot backs away from an enemy head inside its personal space, as far as its domain
            // goes, instead of walking its border, so it rarely steps on the trail of an intruder and is not standing on
            // the domain an intruder is about to take. Cornered (no domain behind it), it patrols.
            if (traits.PersonalSpace > 0.0 && visibleCount > 0)
            {
                int close = NearestVisibleEnemy(me.Pos);
                if (close >= 0)
                {
                    Vec2d away = me.Pos - view.Player(close).Pos;
                    double dist = away.Length;
                    if (dist < traits.PersonalSpace && dist > 1e-6)
                    {
                        Vec2d dirA = away / dist;
                        if (AiSenses.EdgePoint(g, notMine, isMine, me.Pos, dirA, traits.SenseRadius, out Vec2d far)
                            && Vec2d.Distance(far, me.Pos) > 2.5)
                        {
                            patrolTarget = far - dirA * AiTraits.PatrolInset;
                            target = patrolTarget;
                            hasTarget = true;
                            return;
                        }
                    }
                }
            }
            bool guard = traits.GuardWeight >= 0.3 && traits.Shyness < 0.5;   // a shy guardian does not walk at the enemy it watches
            if (guard && visibleCount > 0)
            {
                // A guardian watches the nearest enemy.
                int near = NearestVisibleEnemy(me.Pos);
                if (near >= 0)
                {
                    Vec2d toward = view.Player(near).Pos - me.Pos;
                    double dist = toward.Length;
                    if (dist > 3.0)
                    {
                        Vec2d dirE = toward / dist;
                        if (AiSenses.EdgePoint(g, notMine, isMine, me.Pos, dirE, traits.SenseRadius, out Vec2d edge)
                            && Vec2d.Distance(edge, me.Pos) > 2.5)
                        {
                            patrolTarget = edge - dirE * AiTraits.PatrolInset;
                            target = patrolTarget;
                            hasTarget = true;
                            return;
                        }
                    }
                }
            }
            MaybeFlipPatrol(lastTime);
            Vec2d dir = Vec2d.FromAngle(me.Heading + patrolSign * patrolAngle);
            if (AiSenses.EdgePoint(g, notMine, isMine, me.Pos, dir, traits.SenseRadius, out Vec2d e)
                && Vec2d.Distance(e, me.Pos) > 2.5)
            {
                patrolTarget = e - dir * AiTraits.PatrolInset;
            }
            else
            {
                patrolSign = -patrolSign;
                patrolTarget = me.Pos + Vec2d.FromAngle(me.Heading + patrolSign * (60.0 * Math.PI / 180.0)) * 1.0;
            }
            target = patrolTarget;
            hasTarget = true;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Ring, field bonuses and lasso

        /// <summary>
        /// Rule v2.0: how far a bot walks for a field bonus, from its personality (6 to 12 u): a Boost suits ambitious and
        /// aggressive bots, a Shield suits cautious ones (and aggressive ones, which use it to go deep). A boosted or
        /// shielded bot ignores the bonus of its own kind while more than BonusRefreshLeft seconds of it remain.
        /// </summary>
        private double BonusRange(BonusType type)
        {
            double w = type == BonusType.Boost ? 0.5 * eff.Ambition + 0.5 * eff.Aggression : 0.6 * eff.Caution + 0.4 * eff.Aggression;
            return BonusRangeMin + (BonusRangeMax - BonusRangeMin) * AiTraits.Clamp(w, 0.0, 1.0);
        }

        private bool BonusWanted(PlayerState me, BonusType type)
        {
            if (type == BonusType.Bomb) return true;   // rule v2.5: no lasting effect to refresh
            double left = type == BonusType.Boost ? me.BoostEnd - view.Time : me.ShieldEnd - view.Time;
            return !(left > BonusRefreshLeft);
        }

        /// <summary>A field bonus is a target: in range for the personality and safe (a bomb also needs the race won).</summary>
        private bool BonusSafe(PlayerState me, BonusType type, Vec2d pos)
        {
            if (type != BonusType.Bomb) return RingSafe(me, pos, BonusRange(type), false);
            return RingSafe(me, pos, BombRange(pos), true) && BombRaceWon(me, pos);
        }

        /// <summary>
        /// Rule v2.5: how far a bot walks for a bomb at 'pos'. The base runs from BonusRangeMin to BonusRangeMax with
        /// ambition and aggression (as a Boost), then grows with what the blast (the bot's own radius) would give: each
        /// unshielded visible rival head inside it (aggression weighs it) and the share of rival domain in it (ambition
        /// weighs it), up to BombRangeMax. Allocation free: a 13 point sample of the disc.
        /// </summary>
        private double BombRange(Vec2d pos)
        {
            double r = view.BombRadiusOf(self);
            double w = AiTraits.Clamp(0.5 * eff.Ambition + 0.5 * eff.Aggression, 0.0, 1.0);
            double range = BonusRangeMin + (BonusRangeMax - BonusRangeMin) * w;
            int heads = 0;
            for (int k = 0; k < visibleCount; k++)
            {
                PlayerState p = view.Player(visible[k]);
                if (p.Alive && !p.Shielded && Vec2d.Distance(p.Pos, pos) <= r) heads++;
            }
            double value = BombHeadValue * (0.5 + AiTraits.Clamp(eff.Aggression, 0.0, 1.0)) * Math.Min(heads, 3)
                           + BombDomainValue * (0.5 + AiTraits.Clamp(eff.Ambition, 0.0, 1.0)) * BombRivalDomainShare(pos, r);
            return Math.Min(BombRangeMax, range * (1.0 + value));
        }

        /// <summary>Share (0..1) of rival domain in the disc of radius r around pos: its centre and two rings of 6 points.</summary>
        private double BombRivalDomainShare(Vec2d pos, double r)
        {
            OwnerGrid g = view.Grid;
            int total = 0, rival = 0;
            for (int k = -1; k < 2 * BombSampleCos.Length; k++)
            {
                Vec2d p = pos;
                if (k >= 0)
                {
                    int j = k % BombSampleCos.Length;
                    double s = k < BombSampleCos.Length ? 0.5 * r : 0.9 * r;
                    p = new Vec2d(pos.X + BombSampleCos[j] * s, pos.Y + BombSampleSin[j] * s);
                }
                byte o = g.OwnerAt(p);
                if (o == OwnerGrid.Void) continue;
                total++;
                if (o != myId && o != OwnerGrid.Neutral) rival++;
            }
            return total > 0 ? (double)rival / total : 0.0;
        }

        /// <summary>
        /// Rule v2.5: no visible rival that can pick the bomb up reaches it before the bot does (BombRaceSlack included):
        /// a lost race means a blast centred on the bot's way.
        /// </summary>
        private bool BombRaceWon(PlayerState me, Vec2d pos)
        {
            double pick = view.Config.BonusPickupRadius;
            double mySpeed = view.EffectiveSpeed(self);
            if (!(mySpeed > 0.0)) return false;
            double myT = Math.Max(0.0, Vec2d.Distance(me.Pos, pos) - pick) / mySpeed;
            for (int k = 0; k < visibleCount; k++)
            {
                int i = visible[k];
                if (!view.CanPickBonus(i, BonusType.Bomb)) continue;
                double s = view.EffectiveSpeed(i);
                if (!(s > 0.0)) continue;
                double t = Math.Max(0.0, Vec2d.Distance(view.Player(i).Pos, pos) - pick) / s;
                if (t <= myT + BombRaceSlack) return false;
            }
            return true;
        }

        /// <summary>
        /// Rule v2.5, self-preservation: when the head stands inside the blast a visible rival would set off (that rival's
        /// BombRadiusOf plus BombEnterSlack; only a rival that can pick the bomb up) and that rival reaches the bomb before
        /// the bot is out of the disc plus BombDangerSeconds, it is in danger (radius = the largest such blast). Once the bot
        /// is leaving (bombFleeing) the distance gate widens to BombHoldSlack: it holds outside the disc, without new loops,
        /// instead of walking straight back in. Used only by a bot at home with
        /// no committed excursion (Patrol, Roam); a shield that outlasts the rival's way is enough. Returns false at once
        /// when no bomb lies on the field, so a round without bombs never runs any of it.
        /// </summary>
        private bool BombDanger(PlayerState me, out Vec2d bombPos, out double radius)
        {
            bombPos = default(Vec2d);
            radius = 0.0;
            if (!view.Config.BombBonus.Enabled || !traits.UseBonuses) return false;
            Bonus b = view.BonusOnField(BonusType.Bomb);
            if (b == null) return false;
            bombPos = b.Pos;
            double dMe = Vec2d.Distance(me.Pos, b.Pos);
            double mySpeed = view.EffectiveSpeed(self);
            double pick = view.Config.BonusPickupRadius;
            double worst = -1.0;
            for (int k = 0; k < visibleCount; k++)
            {
                int i = visible[k];
                if (!view.CanPickBonus(i, BonusType.Bomb)) continue;
                double r = view.BombRadiusOf(i);
                if (dMe > r + (bombFleeing ? BombHoldSlack : BombEnterSlack)) continue;
                double s = view.EffectiveSpeed(i);
                if (!(s > 0.0)) continue;
                double rivalT = Math.Max(0.0, Vec2d.Distance(view.Player(i).Pos, b.Pos) - pick) / s;
                double leaveT = mySpeed > 0.0 ? (r + BombDangerMargin - dMe) / mySpeed : double.PositiveInfinity;
                if (rivalT > leaveT + BombDangerSeconds) continue;
                if (me.Shielded && me.ShieldEnd - view.Time > rivalT + 0.5) continue;
                if (r > worst) worst = r;
            }
            if (worst < 0.0) return false;
            radius = worst;
            return true;
        }

        /// <summary>
        /// Rule v2.5: where a bot at home walks to leave a blast of radius 'radius' around bombPos. Along each ray of a fan
        /// around the way straight away from the bomb (BombEscapeAngles), the candidate is the point BombDangerMargin outside
        /// the disc (at least 1 u ahead), pulled back to BombEscapeInset inside the own border when the domain ends first (the head
        /// never stops, it circles its target), and moved toward the head while it lacks own domain BombEscapeInset around it.
        /// The nearest candidate outside the blast wins (clear ones first); when none is outside, the one farthest from the
        /// bomb, and false when even that is not farther than the head (cornered).
        /// </summary>
        private bool BombEscapePoint(PlayerState me, Vec2d bombPos, double radius, out Vec2d point)
        {
            OwnerGrid g = view.Grid;
            Vec2d m = me.Pos - bombPos;
            double dMe = m.Length;
            double baseAngle = dMe > 1e-6 ? m.Angle() : me.Heading;
            double want = radius + BombDangerMargin;
            double inset = BombEscapeInset;
            bool found = false;
            int bestRank = 3;
            double bestKey = double.PositiveInfinity;
            point = me.Pos;
            for (int k = 0; k < BombEscapeAngles.Length; k++)
            {
                Vec2d u = Vec2d.FromAngle(baseAngle + BombEscapeAngles[k]);
                double b = Vec2d.Dot(m, u);
                double disc = b * b - (m.LengthSq - want * want);
                double s = disc > 0.0 ? Math.Max(1.0, -b + Math.Sqrt(disc)) : 1.0;
                if (AiSenses.EdgePoint(g, notMine, isMine, me.Pos, u, s + inset, out Vec2d edge))
                {
                    double room = Vec2d.Distance(edge, me.Pos) - inset;
                    if (room < 0.3) continue;   // the border is right there
                    if (room < s) s = room;
                }
                Vec2d cand = planArena.ClampInside(me.Pos + u * s);
                // The ray may run along the border: the candidate wants own domain BombEscapeInset around it too (shrunk
                // toward the head up to three times; a candidate that still lacks it only ranks after the clear ones).
                Vec2d full = cand;
                int shrink = 0;
                bool clear = OwnAround(g, cand, inset);
                while (!clear && shrink++ < 3 && s * 0.5 >= 0.3)
                {
                    s *= 0.5;
                    cand = planArena.ClampInside(me.Pos + u * s);
                    clear = OwnAround(g, cand, inset);
                }
                if (!clear) cand = full;
                double dc = Vec2d.Distance(cand, bombPos);
                bool outside = dc > radius + BombEnterSlack;
                int rank = outside ? (clear ? 0 : 1) : 2;
                double key = outside ? Vec2d.Distance(cand, me.Pos) : -dc;
                if (!found || rank < bestRank || (rank == bestRank && key < bestKey))
                {
                    found = true;
                    bestRank = rank;
                    bestKey = key;
                    point = cand;
                }
            }
            if (!found) return false;
            return bestRank < 2 || Vec2d.Distance(point, bombPos) >= dMe + 0.5;
        }

        /// <summary>
        /// Rule v2.5, self-preservation of a bot at home (Patrol or Roam, nothing committed): inside a feared blast
        /// (BombDanger) it walks out of the disc on its own domain (BombEscapePoint). Cornered, it does nothing and the usual
        /// behaviour goes on. A walk to a loop start (Roam) is dropped and retried later.
        /// </summary>
        private bool TryLeaveBomb(PlayerState me, double t)
        {
            if (!BombDanger(me, out Vec2d bombPos, out double radius)) return false;
            Vec2d point;
            double outside = radius + BombEnterSlack;
            if (Intent == AiIntent.Patrol && Vec2d.Distance(me.Pos, bombPos) > outside)
            {
                // Already out (holding): the usual border walk keeps the head on its domain, as long as it does not lead back in.
                UpdatePatrolTarget(me);
                point = target;
                if (!hasTarget || Vec2d.Distance(point, bombPos) <= outside)
                {
                    if (!BombEscapePoint(me, bombPos, radius, out point)) return false;
                }
            }
            else if (!BombEscapePoint(me, bombPos, radius, out point)) return false;
            if (Intent == AiIntent.Roam)
            {
                planCount = planIndex = 0;
                planRetryAt = t + PlanRetrySeconds;
            }
            Intent = AiIntent.Patrol;
            patrolTarget = point;
            target = point;
            hasTarget = true;
            BombEscapes++;
            return true;
        }

        /// <summary>The point and the four points d away from it (axis aligned) are own domain.</summary>
        private bool OwnAround(OwnerGrid g, Vec2d p, double d)
        {
            return g.OwnerAt(p) == myId && g.OwnerAt(new Vec2d(p.X + d, p.Y)) == myId && g.OwnerAt(new Vec2d(p.X - d, p.Y)) == myId
                   && g.OwnerAt(new Vec2d(p.X, p.Y + d)) == myId && g.OwnerAt(new Vec2d(p.X, p.Y - d)) == myId;
        }

        private static double[] SampleRing(bool cos)
        {
            var a = new double[6];
            for (int k = 0; k < a.Length; k++)
            {
                double angle = k * (Math.PI / 3.0) + Math.PI / 6.0;
                a[k] = cos ? Math.Cos(angle) : Math.Sin(angle);
            }
            return a;
        }

        /// <summary>
        /// The ring (lasso rings only) or a field bonus is taken when it is close enough for the personality, the trail budget
        /// allows it and no visible enemy is near. The nearest acceptable one wins. Rule v2.1: only what the bot can pick up
        /// (SimView.CanPickRing / CanPickBonus: with per-player skills, the ring with the Lasso, a Boost with BoostBonus, a
        /// Shield with ShieldBonus): another player's pickup lying on the field is never a target.
        /// </summary>
        private void TryRing(PlayerState me)
        {
            int bestKind = -2;
            Vec2d bestPos = default(Vec2d);
            double bestD = double.PositiveInfinity;
            Ring ring = view.Ring;
            if (ring != null && !me.Charged && view.CanPickRing(self) && RingSafe(me, ring.Pos, RingRange, false))
            {
                bestKind = -1;
                bestPos = ring.Pos;
                bestD = Vec2d.Distance(me.Pos, ring.Pos);
            }
            if (bonusesOn)
            {
                for (int k = 0; k < BonusTypes.Count; k++)
                {
                    var type = (BonusType)k;
                    // Rule v2.5: a bomb only when the round has bombs on (a round without them never reaches the bomb code).
                    if (type == BonusType.Bomb && !bombOn) continue;
                    Bonus b = view.BonusOnField(type);
                    if (b == null || !view.CanPickBonus(self, type) || !BonusWanted(me, type)) continue;
                    double d = Vec2d.Distance(me.Pos, b.Pos);
                    if (d >= bestD || !BonusSafe(me, type, b.Pos)) continue;
                    bestKind = k;
                    bestPos = b.Pos;
                    bestD = d;
                }
            }
            if (bestKind == -2) return;
            ringKind = bestKind;
            ringPos = bestPos;
            Intent = AiIntent.Ring;
        }

        /// <summary>
        /// bomb (rule v2.5): picking the bomb up closes an excursion whose exit was not cut, so the way back weighs less on the
        /// trail budget (BombTrailFactor), and an unshielded rival head inside the blast (the bot's own radius) is a victim,
        /// not a threat (BombRaceWon handles a rival that would take the bomb first).
        /// </summary>
        private bool RingSafe(PlayerState me, Vec2d pos, double range, bool bomb)
        {
            double d = Vec2d.Distance(me.Pos, pos);
            if (d > range) return false;
            double length = trailing ? me.Trail.Length : 0.0;
            double wayFactor = bomb && !me.ExitWasCut ? BombTrailFactor : 2.0;
            if (length + wayFactor * d > eff.MaxTrailLength) return false;
            // Difficulty (section 16): a bot on a leash does not start for a pickup it would have to turn back from.
            if (!double.IsPositiveInfinity(traits.HomeLeash)
                && GridQueries.NearestOwned(view.Grid, myId, pos, SearchRadius, out _, out double fromHome) && fromHome > traits.HomeLeash)
                return false;
            // An uncharged crossing of the own trail erases the capture: the way to the ring must not cross it.
            if (trailing && AiSenses.CrossesTrail(me.Trail, length - AvoidRecentArc, me.Pos, pos)) return false;
            double blast = bomb ? view.BombRadiusOf(self) : 0.0;
            for (int k = 0; k < visibleCount; k++)
            {
                PlayerState ep = view.Player(visible[k]);
                Vec2d e = ep.Pos;
                if (bomb && ep.Alive && !ep.Shielded && Vec2d.Distance(e, pos) <= blast) continue;
                if (Vec2d.Distance(e, me.Pos) <= RingThreatRadius || Vec2d.Distance(e, pos) <= RingThreatRadius) return false;
            }
            return true;
        }

        private bool RingStillValid(PlayerState me)
        {
            if (ringKind < 0)
            {
                Ring ring = view.Ring;
                return ring != null && ring.Pos == ringPos && !me.Charged && RingSafe(me, ring.Pos, RingRange, false);
            }
            var type = (BonusType)ringKind;
            Bonus b = view.BonusOnField(type);
            return b != null && b.Pos == ringPos && BonusWanted(me, type) && BonusSafe(me, type, b.Pos);
        }

        private void EndRing(double t)
        {
            if (!trailing)
            {
                Intent = AiIntent.Patrol;
                planCount = planIndex = 0;
            }
            else if (PlanRemaining) Intent = AiIntent.Expand;
            else EnterReturn();
        }

        /// <summary>
        /// Lasso: once per exit while charged, a draw below LassoChance makes the bot curl a loop once it has passed the first
        /// point of its plan: sideways by w, back parallel to the trail, then across the trail at X = the point b (3 u or more)
        /// back along the arc, ending CurlOvershoot beyond it, then R. The loop X..head..Q1..Q2..X is a b x w pocket. Skipped
        /// when the trail budget or the arena cannot hold it.
        /// </summary>
        private void TryCurl(PlayerState me)
        {
            if (!lassoDrawn)
            {
                lassoDrawn = true;
                lassoWanted = rng.NextDouble() < LassoChance;
            }
            if (!lassoWanted || curlDone || planIndex < 1 || !PlanRemaining) return;

            Trail trail = me.Trail;
            double length = trail.Length;
            double back = Math.Min(Math.Max(LassoMinBack, 0.7 * length), Math.Min(8.0, length - 0.5));
            if (back < LassoMinBack) return;   // not enough trail yet: retry at the next decision
            curlDone = true;                   // one attempt per exit from here on

            Vec2d head = me.Pos;
            Vec2d x = trail.PointAt(length - back);
            Vec2d axis = head - x;
            double axisLength = axis.Length;
            if (axisLength < 0.5 * back) return;   // the recent trail is too curved for a clean rectangle
            axis = axis / axisLength;
            Vec2d n = axis.Perp();
            if (Vec2d.Dot(n, planSide) < 0.0) n = -n;

            double width = Math.Min(Math.Max(planWidth, CurlMinWidth), CurlMaxWidth);
            double widthBudget = (eff.MaxTrailLength - length - axisLength - CurlOvershoot - 1.0) / 2.0;
            width = Math.Min(width, widthBudget);
            if (width < CurlMinWidth) return;

            Vec2d q1 = head + n * width;
            Vec2d q2 = x + n * width;
            Vec2d q3 = x - n * CurlOvershoot;
            if (!InsidePlanArena(q1) || !InsidePlanArena(q2) || !InsidePlanArena(q3)) return;

            Vec2d r = plan[planCount - 1];
            plan[0] = q1;
            plan[1] = q2;
            plan[2] = q3;
            plan[3] = r;
            planCount = 4;
            planIndex = 0;
            CurlsMade++;
        }

        private bool InsidePlanArena(Vec2d p) => Vec2d.Distance(planArena.ClampInside(p), p) <= 0.5;
    }
}
