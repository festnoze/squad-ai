// Bot AI v2: perception. 360 degrees, SenseRadius around the head, refilled at every decision; a short memory of enemies that
// just left the disc (M2-5); the threat to the own trail with its direction filter and turn time (M2-2).
using System;

namespace PainterIO.Core
{
    public sealed partial class AiController
    {
        private void Sense(PlayerState me, double t)
        {
            OwnerGrid g = view.Grid;
            SimConfig cfg = view.Config;
            speed = Math.Max(view.EffectiveSpeed(self), 1e-6);
            if (trailing)
            {
                if (!GridQueries.NearestOwned(g, myId, me.Pos, SearchRadius, out homePoint, out distHome)) distHome = double.PositiveInfinity;
                timeHome = distHome / speed + AiSenses.TurnTime(me.Heading, me.Pos, homePoint, cfg.TurnRateRad);
            }
            else
            {
                homePoint = me.Pos;
                distHome = 0.0;
                timeHome = 0.0;
            }
            ownCells = g.CountOf(myId);

            // Leader and the race to the conquest goal.
            leaderIndex = -1;
            int leaderCells = 0;
            for (int i = 0; i < view.PlayerCount; i++)
            {
                PlayerState p = view.Player(i);
                if (!p.Alive) continue;
                int cells = g.CountOf(p.Id);
                if (cells > leaderCells)
                {
                    leaderCells = cells;
                    leaderIndex = i;
                }
            }
            iAmLeader = leaderIndex == self;
            double share = cfg.ConquestShare;
            if (share > 0.0)
            {
                double goal = (Math.Min(1.0, share) - Conquest.DisplaySlack) * 0.97 * g.ArenaCellCount;
                leaderProgress = goal > 0.0 ? leaderCells / goal : 0.0;
            }
            else leaderProgress = 0.0;

            // Enemies inside the disc, and the memory of those that just left it.
            visibleCount = 0;
            srcCount = 0;
            double radius = traits.SenseRadius;
            for (int i = 0; i < view.PlayerCount; i++)
            {
                isVisible[i] = false;
                if (i == self) continue;
                PlayerState pv = view.Player(i);
                if (!pv.Alive) continue;
                double headDist = Vec2d.Distance(pv.Pos, me.Pos);
                bool seen = headDist <= radius;
                if (!seen && !pv.Home)
                {
                    // A trail inside the disc is visible even when its owner's head is outside.
                    double length = pv.Trail.Length;
                    seen = headDist <= length + radius && AiSenses.DistanceToTrailPrefix(pv.Trail, length, me.Pos, radius) <= radius;
                }
                if (seen)
                {
                    isVisible[i] = true;
                    visible[visibleCount++] = i;
                    double vs = Math.Max(view.EffectiveSpeed(i), 1e-6);
                    seenAt[i] = t;
                    seenPos[i] = pv.Pos;
                    seenSpeed[i] = vs;
                    seenHeading[i] = pv.Heading;
                    srcIndex[srcCount] = i;
                    srcPos[srcCount] = pv.Pos;
                    srcSpeed[srcCount] = vs;
                    srcHeading[srcCount] = pv.Heading;
                    srcSlack[srcCount] = 0.0;
                    srcCount++;
                }
            }
            for (int i = 0; i < view.PlayerCount; i++)
            {
                if (i == self || isVisible[i] || !view.Player(i).Alive) continue;
                double age = t - seenAt[i];
                if (!(age > 0.0) || age > AiTraits.MemorySeconds) continue;
                srcIndex[srcCount] = i;
                srcPos[srcCount] = seenPos[i];
                srcSpeed[srcCount] = seenSpeed[i];
                srcHeading[srcCount] = seenHeading[i];
                srcSlack[srcCount] = 0.5 * seenSpeed[i] * age;   // it could be anywhere inside this circle by now
                srcCount++;
            }

            ComputeThreat(me, t);
        }

        /// <summary>
        /// Time before the first source can touch the exposed part of the own trail, +inf when nobody can. A visible enemy that
        /// moves away from the trail (closing speed not above 0, more than 3 u off) is no threat now, and one that approaches
        /// first needs the time to turn its head toward the trail (M2-2). A remembered enemy counts from its last position with
        /// its uncertainty radius taken off the distance (M2-5).
        /// </summary>
        private void ComputeThreat(PlayerState me, double t)
        {
            threatTime = double.PositiveInfinity;
            threatIndex = -1;
            nearMissDist = double.PositiveInfinity;
            double exposed = me.Trail.Length - view.Config.HeadGrace;
            if (!trailing || !(exposed > 0.0)) return;
            if (me.Shielded && me.ShieldEnd - t > timeHome + 0.5) return;   // KillShield: enemy heads cannot cut a shielded trail
            double contact = view.Config.ContactRadius;
            double turnRate = view.Config.TurnRateRad;
            for (int k = 0; k < srcCount; k++)
            {
                if (Vec2d.Distance(me.Pos, srcPos[k]) > traits.DangerSenseRadius)
                {
                    int enemy = srcIndex[k];
                    PlayerState enemyState = view.Player(enemy);
                    if (!isVisible[enemy] || enemyState.Home ||
                        AiSenses.DistanceToTrailPrefix(enemyState.Trail, enemyState.Trail.Length, me.Pos, traits.DangerSenseRadius) > traits.DangerSenseRadius)
                        continue;
                }
                double v = srcSpeed[k];
                double d = AiSenses.NearestOnTrailPrefix(me.Trail, exposed, srcPos[k], double.NegativeInfinity, out Vec2d q);
                double tt;
                if (srcSlack[k] <= 0.0)
                {
                    if (d < nearMissDist) nearMissDist = d;
                    Vec2d rel = q - srcPos[k];
                    double len = rel.Length;
                    if (len > 3.0)
                    {
                        double closing = v * Vec2d.Dot(Vec2d.FromAngle(srcHeading[k]), rel / len);
                        if (!(closing > 0.0)) continue;
                    }
                    tt = AiSenses.TurnTime(srcHeading[k], srcPos[k], q, turnRate) + Math.Max(0.0, d - contact) / v;
                }
                else
                {
                    tt = Math.Max(0.0, d - srcSlack[k] - contact) / v;
                }
                if (tt < threatTime)
                {
                    threatTime = tt;
                    threatIndex = srcIndex[k];
                }
            }
        }
    }
}
