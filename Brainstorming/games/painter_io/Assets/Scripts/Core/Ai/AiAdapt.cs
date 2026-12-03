// Bot AI v2, iteration 3 (docs/BOT_AI_V2.md section 15.5): naturalness and adaptability.
// - Attention: each bot follows one or two enemies at a time and reacts later to the others.
// - Variable reaction time: faster to a close threat in front, slower to one from behind or when busy.
// - Stalking: a hunter or opportunist at home walks to the point of its own domain nearest to the likely way home of a
//   visible enemy out on a loop, before any cut is feasible, so it is in position when the victim turns back.
// - Intruder interception: aim where the intruder's head is going on the own domain, not at its old trail.
// - Model of the human: running stats of its loops and cuts, and a soft rubber band on HumanFocus.
// - Border hesitation and patrol variety (less robotic patterns).
// All of it reads SimView only, draws from the bot's own Rng and allocates nothing per decision.
using System;

namespace PainterIO.Core
{
    public sealed partial class AiController
    {
        // Attention.
        private const double UnfocusedDesire = 0.8;      // attack desire on an enemy outside the focus
        // The extra reaction time to a threat outside the focus is AiTraits.AttentionLag (0.12 s unless the difficulty moved it).
        private const double FocusStickiness = 1.2;      // the current focus keeps a little bonus at a refresh

        // Reaction time.
        private const double FrontReactionScale = 0.7;   // a close threat in front of the head is seen at once
        private const double BehindReactionScale = 1.3;  // a threat from behind is seen late
        private const double FrontReactionRange = 6.0;
        private const double BusyReaction = 0.05;        // extra reaction time per extra visible enemy (s)

        // Stalking.
        private const double StalkMinAggression = 0.5;
        private const double StalkMinTrail = 4.0;        // the victim's trail must be at least this long
        private const double StalkMinHome = 3.0;         // and its head at least this far from its domain
        private const double StalkInset = AiTraits.PatrolInset;   // the stalk point is pulled this far inside the own domain

        // Intruder interception.
        private const double InterceptStep = 1.0;
        private const double InterceptReach = 8.0;
        private const double InterceptLate = 0.6;        // the bot may reach the point this long after the trail is there

        // Self-preservation while hunting.
        private const double HuntMargin = 0.4;           // extra safety margin (s) during an attack, x (0.5 + Caution + fear)

        // Model of the human.
        private const double HumanWaryMargin = 0.5;      // extra safety margin (s) against an aggressive human
        private const double HumanBandSlope = 0.35;
        private const double HumanBandMin = 0.75;
        private const double HumanBandMax = 1.35;

        // Hesitation and patrol.
        private const double HesitateRadiusFactor = 0.6; // an enemy head within this share of the sense radius
        private static readonly double PatrolAngleMin = 25.0 * Math.PI / 180.0;
        private static readonly double PatrolAngleMax = 50.0 * Math.PI / 180.0;

        private int focusA = -1, focusB = -1;
        private long focusRefresh;

        private int stalkVictim = -1;
        private double stalkUntil;
        private bool[] stalkSpent = new bool[0];

        private bool attackIntercept;

        private int human = -1;
        private bool humanWasOut;
        private double humanTrailMax, humanLoopMean;
        private int humanLoops;
        private double humanStalk;           // 0..1: the human makes long loops
        private double humanAggro;           // 0..1: the human cuts often
        private double humanBand = 1.0;      // rubber band on HumanFocus

        private bool hesitated;
        private double patrolAngle = 35.0 * Math.PI / 180.0;
        private double patrolFlipAt;

        /// <summary>Counters of iteration 3: stalks started, intruder interceptions started, hesitations at the border.</summary>
        public int Stalks { get; private set; }
        public int Intercepts { get; private set; }
        public int Hesitations { get; private set; }

        /// <summary>The enemies the bot is focused on (-1 when none).</summary>
        public int FocusA => focusA;
        public int FocusB => focusB;

        private void BindAdapt(SimView v)
        {
            int n = v.PlayerCount;
            focusA = focusB = -1;
            focusRefresh = 0;
            stalkVictim = -1;
            stalkUntil = 0.0;
            stalkSpent = new bool[n];
            attackIntercept = false;
            human = -1;
            for (int i = 0; i < n; i++)
            {
                if (i != self && v.Player(i).IsHuman)
                {
                    human = i;
                    break;
                }
            }
            humanWasOut = false;
            humanTrailMax = humanLoopMean = 0.0;
            humanLoops = 0;
            humanStalk = humanAggro = 0.0;
            humanBand = 1.0;
            hesitated = false;
            patrolAngle = 35.0 * Math.PI / 180.0;
            patrolFlipAt = 0.0;
            Stalks = Intercepts = Hesitations = 0;
        }

        private bool IsFocused(int i) => i >= 0 && (i == focusA || i == focusB);

        // ------------------------------------------------------------------------------------------------------------
        // Model of the human

        /// <summary>
        /// Running stats of the human: mean length of its loops (an EMA of the longest trail of each exit), cuts per minute,
        /// and its domain against the mean domain of the bots. They feed the stalk time, the safety margin against the human and
        /// a soft rubber band on HumanFocus (more focus when the human leads by a lot, less when it is far behind).
        /// </summary>
        private void TrackHuman(double t)
        {
            if (human < 0) return;
            PlayerState ph = view.Player(human);
            if (!ph.Alive)
            {
                humanBand = 1.0;
                return;
            }
            bool isOut = !ph.Home;
            if (isOut) humanTrailMax = Math.Max(humanTrailMax, ph.Trail.Length);
            if (humanWasOut && !isOut)
            {
                humanLoops++;
                humanLoopMean = humanLoops == 1 ? humanTrailMax : humanLoopMean + 0.3 * (humanTrailMax - humanLoopMean);
                humanTrailMax = 0.0;
            }
            humanWasOut = isOut;
            humanStalk = humanLoops == 0 ? 0.0 : AiTraits.Clamp((humanLoopMean - 10.0) / 14.0, 0.0, 1.0);
            humanAggro = AiTraits.Clamp(ph.CutsMade * 60.0 / Math.Max(45.0, t) / 2.0, 0.0, 1.0);   // 2 cuts a minute: 1
            // Difficulty (section 16): how much of what it observes the bot uses (Learning 1 = all of it, the neutral value).
            double learning = traits.Learning;
            if (learning < 1.0)
            {
                humanStalk *= learning;
                humanAggro *= learning;
            }

            OwnerGrid g = view.Grid;
            int bots = 0;
            double botCells = 0.0;
            for (int i = 0; i < view.PlayerCount; i++)
            {
                if (i == human) continue;
                PlayerState p = view.Player(i);
                if (!p.Alive) continue;
                bots++;
                botCells += g.CountOf(p.Id);
            }
            double ratio = bots > 0 && botCells > 0.0 ? g.CountOf(ph.Id) / (botCells / bots) : 1.0;
            humanBand = AiTraits.Clamp(1.0 + HumanBandSlope * (ratio - 1.0), HumanBandMin, HumanBandMax);
            // A bot that learns little does not gang up on a leading human; the relief for a human far behind always applies.
            if (learning < 1.0 && humanBand > 1.0) humanBand = 1.0 + (humanBand - 1.0) * learning;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Attention

        /// <summary>
        /// Every 4 to 7 decisions (or at once when there is no focus, or the focus left the disc), picks the one or two visible
        /// enemies that matter most: danger (a head close to the bot, more when the bot is out) plus temptation (a long trail,
        /// the human, a grudge, the leader, an intruder on the own domain), scaled by Aggression.
        /// </summary>
        private void UpdateAttention(PlayerState me, double t)
        {
            bool lost = (focusA >= 0 && !isVisible[focusA]) || (focusB >= 0 && !isVisible[focusB]);
            bool none = focusA < 0 && visibleCount > 0;
            if (Decisions < focusRefresh && !lost && !none) return;
            focusRefresh = Decisions + 4 + rng.NextInt(4);

            OwnerGrid g = view.Grid;
            double radius = traits.SenseRadius;
            int bestA = -1, bestB = -1;
            double scoreA = double.NegativeInfinity, scoreB = double.NegativeInfinity;
            for (int k = 0; k < visibleCount; k++)
            {
                int i = visible[k];
                PlayerState pv = view.Player(i);
                double near = Math.Max(0.0, 1.0 - Vec2d.Distance(pv.Pos, me.Pos) / radius);
                double danger = near * (trailing ? 2.0 : 0.5);
                double tempt = 0.0;
                if (!pv.Home)
                {
                    tempt = Math.Min(1.5, pv.Trail.Length / 12.0) * VictimBias(i, t)
                            * (pv.IsHuman ? eff.HumanFocus * eff.HumanAttackScale * (1.0 + 0.5 * humanStalk) : 1.0);
                    if (g.OwnerAt(pv.Pos) == myId) tempt += 0.8;
                }
                double score = danger + tempt * (0.5 + eff.Aggression);
                if (i == focusA || i == focusB) score *= FocusStickiness;
                if (score > scoreA)
                {
                    bestB = bestA;
                    scoreB = scoreA;
                    bestA = i;
                    scoreA = score;
                }
                else if (score > scoreB)
                {
                    bestB = i;
                    scoreB = score;
                }
            }
            focusA = bestA;
            focusB = traits.FocusCount >= 2 ? bestB : -1;   // difficulty (section 16): the weaker bots follow one enemy only
        }

        // ------------------------------------------------------------------------------------------------------------
        // Reaction time

        /// <summary>
        /// The reaction delay to the current threat: shorter when it is close and in front of the head, longer from behind,
        /// a little longer for each extra enemy in view and when the threat is outside the focus.
        /// </summary>
        private double ReactionFor(PlayerState me)
        {
            double d = eff.ReactionDelay;
            if (threatIndex < 0) return d < traits.MinReaction ? traits.MinReaction : d;
            Vec2d p = isVisible[threatIndex] ? view.Player(threatIndex).Pos : seenPos[threatIndex];
            Vec2d rel = p - me.Pos;
            double dist = rel.Length;
            double cos = dist > 1e-6 ? Vec2d.Dot(Vec2d.FromAngle(me.Heading), rel / dist) : 1.0;
            if (cos > 0.5 && dist < FrontReactionRange) d *= FrontReactionScale;
            else if (cos < -0.5) d *= BehindReactionScale;
            if (visibleCount > 1) d += BusyReaction * (visibleCount - 1);
            if (!IsFocused(threatIndex)) d += traits.AttentionLag;
            // Difficulty (section 16): no bot is superhuman, whatever its skill and wherever the threat comes from.
            return d < traits.MinReaction ? traits.MinReaction : d;
        }

        /// <summary>Extra safety margin (s): while hunting (not a counter attack), and against an aggressive human.</summary>
        private double ExtraMargin()
        {
            double m = 0.0;
            if (Intent == AiIntent.Attack && !attackCounter) m += HuntMargin * (0.5 + eff.Caution + fear);
            if (threatIndex >= 0 && threatIndex == human) m += HumanWaryMargin * humanAggro;
            return m;
        }

        /// <summary>
        /// Self-preservation: the longest exposure (seconds to the strike point plus the way home from it) a strike may cost.
        /// A cautious or frightened bot accepts less; a lethal strike is allowed 40 % more.
        /// </summary>
        private double ExposureCap(bool lethal)
        {
            double cap = (5.0 - 2.5 * eff.Caution) * (1.0 - 0.3 * fear);
            return lethal ? cap * 1.4 : cap;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Stalking (positioning before the opportunity)

        /// <summary>
        /// At home, a hunter or opportunist picks a focused enemy out on a loop and walks to the point of its own domain nearest
        /// to the likely way home of that enemy (half way between a point a little ahead of its head and its nearest domain),
        /// for a limited time per excursion (longer against a human who makes long loops). It holds the next loop meanwhile.
        /// TryAttack still runs at every decision, so the strike starts as soon as one is feasible.
        /// </summary>
        private bool TryStalk(PlayerState me, double t)
        {
            if (!traits.UseStalk || eff.Aggression < StalkMinAggression || Phase == AiPhase.Opening || trailing)
            {
                stalkVictim = -1;
                return false;
            }
            int v = -1;
            double best = 0.0;
            for (int f = 0; f < 2; f++)
            {
                int i = f == 0 ? focusA : focusB;
                if (i < 0 || !isVisible[i] || stalkSpent[i]) continue;
                PlayerState p = view.Player(i);
                if (p.Home || p.Spark != null || p.ExitWasCut || p.Shielded || p.Trail.Length < StalkMinTrail) continue;
                if (p.IsHuman && eff.HumanAttackScale < 0.5) continue;   // the gentle first round: nobody stalks the human
                double score = p.Trail.Length * VictimBias(i, t)
                               * (p.IsHuman ? eff.HumanFocus * eff.HumanAttackScale * (1.0 + humanStalk) : 1.0);
                if (score > best)
                {
                    best = score;
                    v = i;
                }
            }
            if (v < 0)
            {
                stalkVictim = -1;
                return false;
            }
            if (v != stalkVictim)
            {
                stalkVictim = v;
                double hold = 1.5 + 2.5 * eff.Aggression;
                if (view.Player(v).IsHuman) hold *= 1.0 + 0.6 * humanStalk;
                stalkUntil = t + hold;
                Stalks++;
            }
            if (t >= stalkUntil)
            {
                stalkSpent[v] = true;
                stalkVictim = -1;
                return false;
            }

            OwnerGrid g = view.Grid;
            PlayerState pv = view.Player(v);
            if (!GridQueries.NearestOwned(g, pv.Id, pv.Pos, SearchRadius, out Vec2d homeV, out double dv) || dv < StalkMinHome) return false;
            Vec2d dirHome = (homeV - pv.Pos) / dv;
            Vec2d dirHead = Vec2d.FromAngle(pv.Heading);
            Vec2d ahead = Vec2d.Dot(dirHead, dirHome) >= 0.3 ? pv.Pos : pv.Pos + dirHead * Math.Min(3.0, 0.5 * dv);
            Vec2d aim = view.Arena.ClampInside((ahead + homeV) * 0.5);
            Vec2d spot;
            if (g.OwnerAt(aim) == myId) spot = aim;
            else
            {
                if (!GridQueries.NearestOwned(g, myId, aim, traits.SenseRadius, out Vec2d q, out _)) return false;
                spot = q;
                Vec2d back = me.Pos - q;
                double bl = back.Length;
                if (bl > StalkInset)
                {
                    Vec2d inner = q + back * (StalkInset / bl);
                    if (g.OwnerAt(inner) == myId) spot = inner;
                }
            }
            if (Vec2d.Distance(spot, me.Pos) > traits.SenseRadius) return false;
            patrolTarget = spot;
            target = spot;
            hasTarget = true;
            return true;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Intruder interception

        /// <summary>
        /// An intruder on the own domain leaves trail where its head goes: the nearest point ahead of its head (still on the own
        /// domain) that the bot reaches at most InterceptLate after the trail is drawn there. The earliest such cut wins.
        /// </summary>
        private bool FindIntercept(PlayerState me, PlayerState pv, double vv, out Vec2d point, out double timeToCut)
        {
            point = default(Vec2d);
            timeToCut = double.PositiveInfinity;
            OwnerGrid g = view.Grid;
            SimConfig c = view.Config;
            Vec2d dir = Vec2d.FromAngle(pv.Heading);
            double bestCut = double.PositiveInfinity;
            bool found = false;
            for (double ds = InterceptStep; ds <= InterceptReach; ds += InterceptStep)
            {
                Vec2d p = pv.Pos + dir * ds;
                if (g.OwnerAt(p) != myId) break;   // the intruder leaves the domain here
                double dist = Vec2d.Distance(p, me.Pos);
                double tm = Math.Max(0.0, dist - myContact) / speed
                            + AiSenses.TurnTime(me.Heading, me.Pos, p, c.TurnRateRad) + ReactionLatency;
                double exposedAt = (ds + c.HeadGrace + 0.2) / vv;
                if (tm > exposedAt + InterceptLate) continue;
                double cut = Math.Max(tm, exposedAt);
                if (cut < bestCut)
                {
                    bestCut = cut;
                    point = p;
                    timeToCut = tm;
                    found = true;
                }
            }
            return found;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Hesitation and patrol variety

        /// <summary>
        /// Once per stay at home, when the bot is ready to leave and an enemy head is in view and close, it may hesitate a
        /// moment at the border (it keeps patrolling) before planning its loop. More likely for a cautious bot.
        /// </summary>
        private bool TryHesitate(PlayerState me, double t)
        {
            if (hesitated || visibleCount == 0) return false;
            int near = NearestVisibleEnemy(me.Pos);
            if (near < 0 || Vec2d.Distance(view.Player(near).Pos, me.Pos) > HesitateRadiusFactor * traits.SenseRadius) return false;
            hesitated = true;
            // Difficulty (section 16): a timid bot hesitates more often (HesitationBonus) and for longer (up to x 2.5).
            double bonus = traits.HesitationBonus;
            if (rng.NextDouble() >= 0.3 + 0.5 * eff.Caution + bonus) return false;
            double pause = rng.Range(0.25, 0.8);
            planRetryAt = t + (bonus > 0.0 ? pause * (1.0 + 3.0 * bonus) : pause);
            Hesitations++;
            return true;
        }

        /// <summary>A fresh patrol angle at each stay at home, and an occasional change of walking direction.</summary>
        private void StartRest(double t)
        {
            hesitated = false;
            patrolAngle = rng.Range(PatrolAngleMin, PatrolAngleMax);
            if (rng.NextDouble() < 0.3) patrolSign = -patrolSign;
            patrolFlipAt = t + rng.Range(2.0, 5.0);
        }

        private void MaybeFlipPatrol(double t)
        {
            if (t < patrolFlipAt) return;
            if (rng.NextDouble() < 0.35) patrolSign = -patrolSign;
            patrolFlipAt = t + rng.Range(2.0, 5.0);
        }
    }
}
