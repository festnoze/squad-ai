// Bot AI v2: safety (when to go home) and encounters (whom to cut, how). Includes the counter attack and the blocking strike
// (M2-4), the intruder priority of guardians (M2-3), the biome value of a kill (M2-7), grudge and leader focus (M3-2, M3-7)
// and the rare mistakes of a low-skill bot (M3-4).
using System;

namespace PainterIO.Core
{
    public sealed partial class AiController
    {

        private enum SafetyReason { None, Length, Cut, EndOfRound, Threat }

        /// <summary>One candidate strike on one victim. Filled in place, never allocated.</summary>
        private struct Strike
        {
            public int Victim;
            public AiAttackKind Kind;
            public double S;               // arc of the cut point (Cut, Chase)
            public Vec2d Point;            // where the head goes (Block)
            public bool Lethal;
            public bool Intruder;          // the strike point is on the own domain
            public bool Intercept;         // Block kind aimed ahead of an intruder's head (iteration 3), not lethal
            public double TimeToCut;       // seconds before the head touches the point
            public double Desire;
        }

        private const double SampleFirstOffset = 0.3;    // attack samples start at L - HeadGrace - 0.3
        private const double SampleSpacing = 0.75;       // and step back by this much along the trail
        private const double LethalSafety = 0.2;
        private const double LeashSlack = 2.0;           // the bot turns back this far past AiTraits.HomeLeash
        private const double DenialMinTrail = 6.0;
        private const double FeasibleSlack = 1.0;        // M1: 1.2. The bot must be there before the victim gets home
        private const double ReactionLatency = 0.25;     // decision lag and turning in of the approach (s)
        private const double OutboundLife = 1.0;         // extra seconds a trail lives when its owner is not heading home
        private const double LeadMaxSeconds = 1.5;       // a chase aims this far ahead of a far victim at most
        private const double FarFromHome = 5.0;          // a victim this far from home is chased by its head, not its trail
        private const double BlockMinHome = 4.0;         // a victim this close to home cannot be blocked
        private const double BlockFirst = 3.0;           // the block point is at least this far ahead of the victim head
        private const double BlockStep = 1.5;
        private const double BlockOutboundReach = 7.5;   // an outbound victim is assumed to hold its heading this far
        private const double BlockCommitSeconds = 2.5;
        private const double BlockLate = 0.3;            // the bot may reach the block point this much after it is exposed
        private const double InstantKillValue = 1.2;     // rule v2.8: value of a lethal strike on a victim without spark

        // ------------------------------------------------------------------------------------------------------------
        // Safety

        /// <summary>
        /// The bot leaves a loop while it can still be home before anyone can touch its trail: a guardian keeps a wide margin, a
        /// conqueror a thin one (a big Fire bot a wider one). Also: a spark behind it, a trail that got too long, the end of the
        /// round. A mistake (M3-4) makes it stay out a beat too long or misjudge the race.
        /// </summary>
        private SafetyReason CheckSafety(PlayerState me, double t)
        {
            SimConfig c = view.Config;
            double maxTrail = eff.MaxTrailLength * eff.ExcursionDepthFactor;
            if (me.Shielded) maxTrail += Math.Max(0.0, me.ShieldEnd - t) * speed;
            if (me.Trail.Length > maxTrail) return SafetyReason.Length;
            if (distHome > traits.HomeLeash + LeashSlack) return SafetyReason.Length;   // difficulty (section 16): never out of sight of home
            if (me.Spark != null || me.ExitWasCut) return SafetyReason.Cut;   // a cut exit never captures: nothing left to gain out there
            if (t + timeHome + AiTraits.EndOfRoundSlack >= c.RoundDuration) return SafetyReason.EndOfRound;

            double margin = eff.SafetyMargin + marginExtra + ExtraMargin();
            double limit = timeHome + margin;
            if (!(threatTime < limit))
            {
                threatSince = double.NaN;
                threatDelay = 0.0;
                raceBias = 0.0;
                return SafetyReason.None;
            }
            if (double.IsNaN(threatSince))
            {
                threatSince = t;
                DrawMistake();
            }
            if (!(threatTime + raceBias < limit)) return SafetyReason.None;
            double reaction = ReactionFor(me) + threatDelay;
            return t - threatSince >= reaction - 1e-9 ? SafetyReason.Threat : SafetyReason.None;
        }

        /// <summary>
        /// Once per new threat: a low-skill bot may be slow to react, or believe the enemy is slower than it is. The chance is
        /// 0.25 x slip for the first and 0.2 x slip for the second, slip = (1 - Skill) x (1 + 0.8 Sloppiness): about 7 percent
        /// of the threats at difficulty 1, more than two in three at difficulty 0 (docs/BOT_AI_V2.md section 16).
        /// </summary>
        private void DrawMistake()
        {
            threatDelay = 0.0;
            raceBias = 0.0;
            double slip = (1.0 - traits.Skill) * (1.0 + 0.8 * traits.Sloppiness);
            double u = rng.NextDouble();
            if (u < 0.25 * slip)
            {
                threatDelay = rng.Range(0.4, 0.9);
                Mistakes++;
            }
            else if (u < 0.45 * slip)
            {
                raceBias = rng.Range(0.4, 0.8);
                Mistakes++;
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Encounters

        private double ThresholdOf(ref Strike s)
        {
            double th = AiTraits.AttackThreshold * (1.0 - 0.25 * eff.Aggression);   // a hunter takes a worse chance than a guardian
            if (boostChain) th *= 0.85;        // Electric: a second strike after a kill
            if (s.Intruder) th *= 0.75;        // a trail inside the own domain is cut with priority
            return th;
        }

        private void TryAttack(PlayerState me, double t)
        {
            if (!PickStrike(me, t, out Strike s) || !(s.Desire >= ThresholdOf(ref s)))
            {
                strikeSeenVictim = -1;
                return;
            }
            // Difficulty (section 16): a clumsy bot needs to see the opening for a while before it commits, so a short
            // excursion of its victim is over before it moves. The clock restarts when the best victim changes.
            if (traits.AttackDelay > 0.0)
            {
                if (s.Victim != strikeSeenVictim)
                {
                    strikeSeenVictim = s.Victim;
                    strikeSeenSince = t;
                }
                if (t - strikeSeenSince < traits.AttackDelay - 1e-9) return;
            }
            strikeSeenVictim = -1;
            StartAttack(ref s, t, false);
        }

        /// <summary>The strike of the visible enemies with the best desire relative to its own threshold.</summary>
        private bool PickStrike(PlayerState me, double t, out Strike best)
        {
            best = default(Strike);
            bool any = false;
            double bestRatio = double.NegativeInfinity;
            for (int k = 0; k < visibleCount; k++)
            {
                if (!EvalVictim(me, visible[k], t, false, out Strike s)) continue;
                double ratio = s.Desire / ThresholdOf(ref s);
                if (ratio > bestRatio)
                {
                    bestRatio = ratio;
                    best = s;
                    any = true;
                }
            }
            return any;
        }

        /// <summary>
        /// The best way to cut the exposed trail of enemy i, with its desire: a lethal cut of the trail as it is (the spark would
        /// catch the head before it gets home), else a blocking strike ahead of a victim that runs home, else a denial cut on a
        /// long trail, else a chase of a long line whose owner is still far from home.
        /// </summary>
        private bool EvalVictim(PlayerState me, int i, double t, bool counter, out Strike s)
        {
            s = default(Strike);
            PlayerState pv = view.Player(i);
            if (!pv.Alive || pv.Home || pv.Spark != null || pv.ExitWasCut || pv.Shielded) return false;
            SimConfig c = view.Config;
            OwnerGrid g = view.Grid;
            double vv = Math.Max(view.EffectiveSpeed(i), 1e-6);
            double closing = Closing(i, vv);   // rule v2.8: +inf on a victim without spark (any cut in time kills it)
            if (!(closing > 0.0)) return false;
            Trail trail = pv.Trail;
            double length = trail.Length;
            double sTop = length - c.HeadGrace - SampleFirstOffset;
            if (sTop < 0.0) return false;
            double range = eff.AttackRange;
            double distV = Vec2d.Distance(pv.Pos, me.Pos);
            if (distV > length + range) return false;

            double mySpeed = speed;
            double turnRate = c.TurnRateRad;
            double contact = myContact;   // rule v2.1: the bot's own reach (its ArcReach), not the victim's
            double myLength = trailing ? me.Trail.Length : 0.0;
            bool homeKnown = GridQueries.NearestOwned(g, pv.Id, pv.Pos, SearchRadius, out Vec2d homeV, out double dv);
            double tHomeV = homeKnown ? dv / vv : double.PositiveInfinity;
            // A victim that is not heading home keeps its trail longer than the direct way home says (it finishes its loop
            // first), but once cut it has to turn around.
            double tLife = tHomeV;
            if (homeKnown && dv > 1.0)
            {
                double cosHome = Vec2d.Dot(Vec2d.FromAngle(pv.Heading), (homeV - pv.Pos) / dv);
                if (cosHome < 0.3)
                {
                    tLife += OutboundLife;
                    tHomeV += AiSenses.TurnTime(pv.Heading, pv.Pos, homeV, c.TurnRateRad);
                }
            }

            // 1. A cut of the trail as it is.
            double cutS = -1.0, cutT = double.PositiveInfinity;
            bool cutLethal = false;
            for (int n = 0; ; n++)
            {
                double sArc = sTop - SampleSpacing * n;
                if (sArc < 0.0) break;
                Vec2d p = trail.PointAt(sArc);
                Vec2d rel = p - me.Pos;
                double dist = rel.Length;
                if (dist > range) continue;
                double turn = turnRate > 0.0 && dist > 0.0 ? Math.Abs(Geo.WrapAngle(rel.Angle() - me.Heading)) / turnRate : 0.0;
                double tMe = Math.Max(0.0, dist - contact) / mySpeed + turn + ReactionLatency;
                if (tMe >= tLife * FeasibleSlack) continue;   // the victim is home before I arrive
                double gap = length + vv * tMe - sArc;
                bool lethal = gap / closing < tHomeV - tMe - LethalSafety;
                if (!lethal && length < DenialMinTrail) continue;
                // Prefer a lethal sample, then the nearest one in time.
                if (cutS < 0.0 || (lethal && !cutLethal) || (lethal == cutLethal && tMe < cutT))
                {
                    cutS = sArc;
                    cutT = tMe;
                    cutLethal = lethal;
                }
            }

            // 2. A blocking strike (only when the cut is not already lethal).
            bool block = false;
            Vec2d blockP = default(Vec2d);
            double blockT = double.PositiveInfinity;
            if (traits.UseBlock && !(cutS >= 0.0 && cutLethal) && homeKnown && dv >= BlockMinHome)
            {
                block = FindBlock(me, pv, vv, closing, homeV, dv, out blockP, out blockT);
            }

            AiAttackKind kind;
            double foundS = 0.0, foundT;
            bool isLethal, intercept = false;
            Vec2d pt;
            if (cutS >= 0.0 && cutLethal)
            {
                kind = AiAttackKind.Cut;
                foundS = cutS;
                foundT = cutT;
                isLethal = true;
                pt = trail.PointAt(cutS);
            }
            else if (block)
            {
                kind = AiAttackKind.Block;
                foundT = blockT;
                isLethal = true;
                pt = blockP;
            }
            else if (cutS >= 0.0)
            {
                kind = AiAttackKind.Cut;
                foundS = cutS;
                foundT = cutT;
                isLethal = false;
                pt = trail.PointAt(cutS);
            }
            else if (traits.UseIntercept && !trailing && g.OwnerAt(pv.Pos) == myId && FindIntercept(me, pv, vv, out Vec2d ip, out double it))
            {
                // Iteration 3: an intruder on the own domain is met where its head is going, not where its trail was.
                kind = AiAttackKind.Block;
                foundT = it;
                isLethal = false;
                intercept = true;
                pt = ip;
            }
            else
            {
                // No cut is possible in time yet. A long line whose owner is still far from home is worth a chase: get close,
                // and the cut becomes possible.
                if (!traits.UseChase) return false;   // difficulty (section 16): a chase is on from AiDifficulty.ChaseFrom
                bool far = homeKnown && dv >= FarFromHome;
                if (!((length >= 8.0 || (far && length >= 6.0)) && tHomeV >= 0.8 && distV <= traits.SenseRadius)) return false;
                kind = AiAttackKind.Chase;
                pt = ChasePoint(me, pv, vv, homeKnown ? dv : 0.0, out foundS);
                foundT = Vec2d.Distance(pt, me.Pos) / mySpeed;
                isLethal = false;
            }
            if (Phase == AiPhase.Opening && !counter && !isLethal) return false;   // the opening: no attack below a lethal one
            // Rule v2.1: a bot without SelfCross never strikes across its own trail (crossing it would eliminate it, and the
            // steering guard would only make it walk around).
            if (trailing && !my.SelfCross && AiSenses.CrossesTrail(me.Trail, myLength - AvoidRecentArc, me.Pos, pt)) return false;

            double dMe = Vec2d.Distance(pt, me.Pos);
            bool onMyDomain = g.OwnerAt(pt) == myId || g.OwnerAt(pv.Pos) == myId;
            bool zeroExposure = !trailing && g.OwnerAt(pt) == myId && SegmentIsOwn(g, me.Pos, pt);
            double exposure = 0.0;
            if (!zeroExposure)
            {
                double dHomeP = GridQueries.NearestOwned(g, myId, pt, SearchRadius, out _, out double d2) ? d2 : double.PositiveInfinity;
                exposure = foundT + dHomeP / mySpeed;
                // Difficulty (section 16): a bot on a leash does not start a strike it would have to turn back from.
                if (dHomeP > traits.HomeLeash + LeashSlack) return false;
                // Self-preservation (iteration 3): a non-lethal strike may not take the bot's trail much past its own
                // budget (less for a cautious or frightened bot), and no strike may cost more exposure than ExposureCap.
                double trailCap = isLethal ? 1.3 : 1.1 - 0.3 * eff.Caution - 0.2 * fear;
                if (myLength + dMe + dHomeP > eff.MaxTrailLength * trailCap) return false;
                if (!counter && exposure > ExposureCap(isLethal)) return false;
            }

            double value;
            if (isLethal)
            {
                value = 1.0;
                if (inheritShare > 0.0)
                {
                    // KillInheritance (the bot's own): the lethal cut also brings the victim's domain; a big victim is worth more.
                    value = Math.Min(1.5, 1.0 + inheritShare * g.CountOf(pv.Id) / Math.Max(1.0, ownCells));
                }
                if (kind == AiAttackKind.Block) value *= 0.95;
                // Rule v2.8: a victim without spark dies at the cut, a sure kill instead of a spark race it may lose.
                if (view.DiesOnCut(i)) value *= InstantKillValue;
            }
            else if (kind == AiAttackKind.Chase) value = AiTraits.ChaseValue * AiTraits.Clamp(0.5 + length / 14.0, 0.5, 1.0);
            else value = AiTraits.DenialValue * AiTraits.Clamp(0.4 + length / 20.0, 0.4, 1.0);   // any cut costs the victim its whole loop

            double desire = value * eff.AttackDrive * exitBias[i]
                            * (pv.IsHuman ? eff.HumanFocus * eff.HumanAttackScale : 1.0)
                            * VictimBias(i, t)
                            * (zeroExposure ? 1.3 : 1.0)
                            * (onMyDomain ? 1.25 + 0.8 * Math.Min(0.6, traits.GuardWeight) : 1.0)
                            * (counter || IsFocused(i) ? 1.0 : UnfocusedDesire)
                            - (zeroExposure ? 0.0 : eff.Caution * (1.0 - 0.5 * eff.Aggression) * exposure / 4.0);

            s.Victim = i;
            s.Kind = kind;
            s.S = foundS;
            s.Point = pt;
            s.Lethal = isLethal;
            s.Intruder = onMyDomain;
            s.Intercept = intercept;
            s.TimeToCut = foundT;
            s.Desire = desire;
            return true;
        }

        /// <summary>
        /// The blocking strike (M2-4): a victim that runs home along a straight line will leave trail on the points of that line;
        /// a head waiting there cuts the new trail as soon as it is exposed, close behind the victim's head, which is lethal when
        /// the victim is still far from home. Looks for the nearest point of the line (3 u or more ahead of the head) that the
        /// bot reaches before it is exposed (a little after is fine) and where the cut is lethal.
        /// </summary>
        private bool FindBlock(PlayerState me, PlayerState pv, double vv, double closing, Vec2d homeV, double dv,
                               out Vec2d point, out double timeToCut)
        {
            point = default(Vec2d);
            timeToCut = double.PositiveInfinity;
            Vec2d dirHome = (homeV - pv.Pos) / dv;
            Vec2d dirHead = Vec2d.FromAngle(pv.Heading);
            // A victim that heads home keeps going straight to it; one that does not keeps its heading for a short while.
            bool toHome = Vec2d.Dot(dirHead, dirHome) >= 0.6;
            Vec2d dirPath = toHome ? dirHome : dirHead;
            double maxDs = toHome ? dv - 1.5 : BlockOutboundReach;
            SimConfig c = view.Config;
            Arena arena = view.Arena;
            double contact = myContact;
            double turnRate = c.TurnRateRad;
            double range = eff.AttackRange * 1.2;
            bool found = false;
            for (double ds = BlockFirst; ds <= maxDs; ds += BlockStep)
            {
                Vec2d p = pv.Pos + dirPath * ds;
                if (arena.SignedDistance(p) > -arena.Margin) break;
                double dist = Vec2d.Distance(p, me.Pos);
                if (dist > range) continue;
                double tv = ds / vv;
                double exposedAt = tv + (c.HeadGrace + 0.2) / vv;
                double tm = Math.Max(0.0, dist - contact) / speed + AiSenses.TurnTime(me.Heading, me.Pos, p, turnRate);
                if (tm > exposedAt + BlockLate) continue;
                double cutTime = Math.Max(tm, exposedAt);
                double gap = vv * (cutTime - tv);
                // The head flees from the cut instant: the spark catches it before it is home (a head that was not already
                // heading home first has to turn around).
                Vec2d head = pv.Pos + dirPath * (vv * cutTime);
                double homeAfter = Vec2d.Distance(head, homeV) / vv + (toHome ? 0.0 : AiSenses.TurnTime(pv.Heading, head, homeV, turnRate));
                if (!(gap / closing < homeAfter - LethalSafety)) continue;
                if (tm < timeToCut)
                {
                    timeToCut = tm;
                    point = p;
                    found = true;
                }
            }
            return found;
        }

        /// <summary>
        /// Where a chase aims. A victim far from home (dv &gt;= FarFromHome) is chased by its head: the point it will reach in
        /// the time the bot needs to get there (at most LeadMaxSeconds), so the bot ends up ahead of it and the cut becomes a
        /// close, lethal one. A victim close to home is chased by its trail: the nearest exposed sample (s is its arc).
        /// </summary>
        private Vec2d ChasePoint(PlayerState me, PlayerState pv, double vv, double dv, out double s)
        {
            if (dv >= FarFromHome)
            {
                double lead = Math.Min(LeadMaxSeconds, Vec2d.Distance(pv.Pos, me.Pos) / speed);
                s = Math.Max(0.0, pv.Trail.Length - view.Config.HeadGrace - SampleFirstOffset);
                return view.Arena.ClampInside(pv.Pos + Vec2d.FromAngle(pv.Heading) * (vv * lead));
            }
            s = NearestExposedSample(pv.Trail, me.Pos, out _);
            return pv.Trail.PointAt(s);
        }

        /// <summary>Arc of the exposed sample of the trail that is nearest to the point (the chase aims there).</summary>
        private double NearestExposedSample(Trail trail, Vec2d from, out double distance)
        {
            double sTop = trail.Length - view.Config.HeadGrace - SampleFirstOffset;
            double bestS = Math.Max(0.0, sTop);
            distance = double.PositiveInfinity;
            for (int n = 0; ; n++)
            {
                double s = sTop - SampleSpacing * n;
                if (s < 0.0) break;
                double d = Vec2d.Distance(trail.PointAt(s), from);
                if (d < distance)
                {
                    distance = d;
                    bestS = s;
                }
            }
            return bestS;
        }

        /// <summary>
        /// The speed at which the spark of a cut of player i's trail would close on its head running at vv: SimView
        /// .SparkSpeedFor(i) - vv. Rule v2.8 (per-player skills): the victim's own spark (a slow x1.5 spark gives it a
        /// chance to escape, so fewer cuts are lethal); +inf for a victim without spark (SimView.DiesOnCut), so any cut made
        /// before it is home is lethal. With global rules SparkSpeedFor is exactly the SparkSpeedOf(TotalSpeedMultiplier)
        /// of before.
        /// </summary>
        private double Closing(int i, double vv)
        {
            if (view.DiesOnCut(i)) return double.PositiveInfinity;
            return view.SparkSpeedFor(i) - vv;
        }

        /// <summary>
        /// Rule v2.8: how exposed the bot's own trail is to a cut, 0..1. 0 with global rules and with a spark of x2 or
        /// slower; 1 without spark (a cut kills it at once); in between for a fast spark (x3: 0.3, x4: 0.6), which leaves it
        /// almost no time to get home. UpdateEffective makes the bot draw shorter loops and keep a wider margin from rival
        /// heads in proportion.
        /// </summary>
        private double CutDanger()
        {
            if (!view.PerPlayerSkills) return 0.0;
            double f = view.SparkFactorOf(self);
            if (!(f > 0.0)) return 1.0;
            return 0.6 * AiTraits.Clamp((f - 2.0) / 2.0, 0.0, 1.0);
        }

        private static bool SegmentIsOwn(OwnerGrid g, Vec2d a, Vec2d b)
        {
            // The strike point itself is checked by the caller: look at three points in between.
            byte owner = g.OwnerAt(a);
            for (int k = 1; k <= 3; k++)
            {
                if (g.OwnerAt(Vec2d.Lerp(a, b, k / 4.0)) != owner) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Counter attack (M2-4)

        /// <summary>
        /// A threat from an enemy that is itself exposed: instead of running home, cut it first when the bot gets to its trail
        /// before the enemy gets to the bot's trail. The choice is made by Aggression: it adds to the desire of the strike.
        /// </summary>
        private bool TryCounter(PlayerState me, double t)
        {
            if (!traits.UseCounter || threatIndex < 0 || !isVisible[threatIndex]) return false;
            if (!EvalVictim(me, threatIndex, t, true, out Strike s)) return false;
            if (!(s.TimeToCut < threatTime)) return false;
            double desire = s.Desire + 0.7 * eff.Aggression - 0.2;
            if (desire < AiTraits.AttackThreshold) return false;
            StartAttack(ref s, t, true);
            return true;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Attack lifecycle

        private void StartAttack(ref Strike s, double t, bool counter)
        {
            Intent = AiIntent.Attack;
            victim = s.Victim;
            attackKind = s.Kind;
            attackCounter = counter;
            attackIntercept = s.Intercept;
            if (s.Intercept) Intercepts++;
            victimS = s.S;
            blockPoint = s.Point;
            attackStart = t;
            planCount = planIndex = 0;
            AttacksAgainst[victim]++;
            if (counter) CounterAttacks++;
            if (s.Kind == AiAttackKind.Block) BlockStrikes++;
            if (t < grudgeUntil[victim]) RevengeStrikes++;
            if (victim == leaderIndex) LeaderStrikes++;
        }

        private bool AttackStillValid(PlayerState me, double t)
        {
            if (victim < 0) return false;
            PlayerState pv = view.Player(victim);
            if (!pv.Alive || pv.Home || pv.Spark != null || pv.ExitWasCut || pv.Shielded) return false;
            if (attackKind == AiAttackKind.Block && attackIntercept)
            {
                // Intruder interception: follow the head while it stays on the own domain, else chase the fresh trail.
                double vvI = Math.Max(view.EffectiveSpeed(victim), 1e-6);
                if (!trailing && view.Grid.OwnerAt(pv.Pos) == myId && FindIntercept(me, pv, vvI, out Vec2d ip, out _)) blockPoint = ip;
                else
                {
                    if (!traits.UseChase) return false;
                    attackKind = AiAttackKind.Chase;
                    attackIntercept = false;
                }
                return t - attackStart <= BlockCommitSeconds;
            }
            if (trailing && !attackCounter && attackKind == AiAttackKind.Chase
                && me.Trail.Length + distHome > eff.MaxTrailLength * (0.85 - 0.2 * fear))
            {
                return false;   // self-preservation (iteration 3): a chase ends before the own loop gets too long
            }
            if (attackKind == AiAttackKind.Block)
            {
                // Re-aim at the line the victim still follows; when it is past the point, fall back to chasing the fresh trail.
                SimConfig c = view.Config;
                double vv = Math.Max(view.EffectiveSpeed(victim), 1e-6);
                double closing = Closing(victim, vv);
                Vec2d homeV = default(Vec2d), p = default(Vec2d);
                double dv = 0.0;
                bool ok = closing > 0.0
                          && GridQueries.NearestOwned(view.Grid, pv.Id, pv.Pos, SearchRadius, out homeV, out dv)
                          && dv >= BlockMinHome * 0.5
                          && FindBlock(me, pv, vv, closing, homeV, dv, out p, out _);
                if (ok) blockPoint = p;
                else if (!traits.UseChase) return false;
                else attackKind = AiAttackKind.Chase;
                return t - attackStart <= BlockCommitSeconds;
            }
            if (attackKind == AiAttackKind.Chase && EvalVictim(me, victim, t, true, out Strike up) && up.Kind != AiAttackKind.Chase)
            {
                // Close enough now: the chase turns into a real cut or a block.
                attackKind = up.Kind;
                attackIntercept = up.Intercept;
                victimS = up.S;
                blockPoint = up.Point;
                attackStart = t;
                if (up.Kind == AiAttackKind.Block) BlockStrikes++;
            }
            if (attackKind != AiAttackKind.Block && attackKind != AiAttackKind.Chase
                && victimS > pv.Trail.Length - view.Config.HeadGrace) return false;
            return t - attackStart <= (attackKind == AiAttackKind.Chase ? AiTraits.ChaseCommitSeconds
                                       : attackKind == AiAttackKind.Block ? BlockCommitSeconds : AiTraits.AttackCommitSeconds);
        }

        private void UpdateAttackTarget(PlayerState me)
        {
            PlayerState pv = view.Player(victim);
            switch (attackKind)
            {
                case AiAttackKind.Block:
                    target = blockPoint;
                    break;
                case AiAttackKind.Chase:
                {
                    double vv = Math.Max(view.EffectiveSpeed(victim), 1e-6);
                    double dv = GridQueries.NearestOwned(view.Grid, pv.Id, pv.Pos, SearchRadius, out _, out double d) ? d : 0.0;
                    target = ChasePoint(me, pv, vv, dv, out victimS);   // re-aim while closing in
                    break;
                }
                default:
                    target = pv.Trail.PointAt(victimS);
                    break;
            }
            hasTarget = true;
        }

        private void EndAttack(double t)
        {
            victim = -1;
            strikeAim = 0.0;
            attackCounter = false;
            attackIntercept = false;
            if (trailing)
            {
                EnterReturn();
            }
            else
            {
                Intent = AiIntent.Patrol;
                planCount = planIndex = 0;
            }
        }
    }
}
