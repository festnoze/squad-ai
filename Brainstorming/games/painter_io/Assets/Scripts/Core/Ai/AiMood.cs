// Bot AI v2: what changes the knobs from one decision to the next. Mood (M3-1) and grudges (M3-2) come from events found by
// watching the own state between decisions (no event subscription); round phases (M2-6) and biome play (M2-7) come from the
// view. All of it ends in the effective knobs `eff` that the other modules read.
using System;

namespace PainterIO.Core
{
    public sealed partial class AiController
    {
        private const double NearMissDistance = 1.5;     // an enemy head this close to the own exposed trail is a near miss
        private const double NearMissCooldown = 3.0;
        private const double RaceProgress = 0.75;        // the leader owns this share of the goal: the end game starts
        private const double BoostChainSeconds = 10.0;   // KillSpeedBoost: how long a kill keeps the bot in the chain

        // Mood and grudge state.
        private double confidence, fear;
        private double lastMoodTime;
        private double nearMissUntil, boostUntil;
        private int prevCells, prevKills, prevCuts;
        private bool prevExitWasCut, prevCharged;
        private int[] prevCellsOf = new int[0];
        private double[] grudgeUntil = new double[0];

        // Modifiers of the current decision, read by the planner and by the combat code.
        private double depthScale = 1.0;       // opening and biome play make the loops bigger
        private double rivalBoost = 1.0;       // Liquid, shielded: enemy domain is worth more
        private double marginExtra;            // Fire, big: a wider safety margin (s)
        private bool boostChain;               // Electric: a kill chain is on

        private void ResetMood(PlayerState me)
        {
            confidence = 0.0;
            fear = 0.0;
            lastMoodTime = view.Time;
            prevCharged = me.Charged;
            nearMissUntil = double.NegativeInfinity;
            boostUntil = double.NegativeInfinity;
            prevCells = view.Grid.CountOf(myId);
            prevKills = me.Kills;
            prevCuts = me.CutsMade;
            prevExitWasCut = me.ExitWasCut;
            int n = view.PlayerCount;
            prevCellsOf = new int[n];
            grudgeUntil = new double[n];
            for (int i = 0; i < n; i++)
            {
                prevCellsOf[i] = view.Grid.CountOf(view.Player(i).Id);
                grudgeUntil[i] = double.NegativeInfinity;
            }
            depthScale = 1.0;
            rivalBoost = 1.0;
            marginExtra = 0.0;
            boostChain = false;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Mood and grudge

        /// <summary>
        /// Looks at what happened since the last decision: a kill, a cut made, the own exit cut, domain taken, a big capture, a
        /// near miss. Each one moves confidence and fear; both decay with a time constant of MoodDecaySeconds. A loss also starts
        /// a grudge against the player who caused it.
        /// </summary>
        private void TrackEvents(PlayerState me, double t)
        {
            double dt = Math.Max(0.0, t - lastMoodTime);
            lastMoodTime = t;
            double decay = Math.Exp(-dt / AiTraits.MoodDecaySeconds);
            confidence *= decay;
            fear *= decay;

            if (me.Kills > prevKills)
            {
                confidence += 0.5;
                fear -= 0.3;
                if (killSpeedBoost) boostUntil = t + BoostChainSeconds;
            }
            if (me.CutsMade > prevCuts) confidence += 0.25;

            if (me.ExitWasCut && !prevExitWasCut)
            {
                LoopsLost++;
                fear += 0.5;
                confidence -= 0.3;
                int culprit = me.Spark != null ? me.Spark.Attacker : NearestVisibleEnemy(me.Pos);
                Grudge(culprit, t);
            }

            int drop = prevCells - ownCells;
            if (drop >= Math.Max(60, (int)(0.04 * prevCells)))
            {
                // Domain taken: the culprit is the player whose domain grew the most since the last decision.
                DomainThefts++;
                fear += 0.25;
                confidence -= 0.15;
                int culprit = -1, best = 0;
                for (int i = 0; i < view.PlayerCount; i++)
                {
                    if (i == self) continue;
                    int growth = view.Grid.CountOf(view.Player(i).Id) - prevCellsOf[i];
                    if (growth > best)
                    {
                        best = growth;
                        culprit = i;
                    }
                }
                Grudge(culprit, t);
            }
            else if (ownCells - prevCells >= 100) confidence += 0.1;

            if (trailing && !me.ExitWasCut && nearMissDist < NearMissDistance && t >= nearMissUntil)
            {
                NearMisses++;
                fear += 0.35;
                confidence -= 0.1;
                nearMissUntil = t + NearMissCooldown;
            }

            prevCells = ownCells;
            prevKills = me.Kills;
            prevCuts = me.CutsMade;
            prevExitWasCut = me.ExitWasCut;
            if (me.Charged && !prevCharged && view.Config.LassoMode == LassoMode.Rings) RingsTaken++;
            prevCharged = me.Charged;
            for (int i = 0; i < view.PlayerCount; i++) prevCellsOf[i] = view.Grid.CountOf(view.Player(i).Id);

            confidence = AiTraits.Clamp(confidence, 0.0, 1.0);
            fear = AiTraits.Clamp(fear, 0.0, 1.0);
        }

        private void Grudge(int culprit, double t)
        {
            if (culprit < 0 || culprit >= grudgeUntil.Length || culprit == self) return;
            grudgeUntil[culprit] = t + AiTraits.GrudgeSeconds;
        }

        private int NearestVisibleEnemy(Vec2d from, bool trailingOnly = false)
        {
            int best = -1;
            double bestD = double.PositiveInfinity;
            for (int k = 0; k < visibleCount; k++)
            {
                if (trailingOnly && view.Player(visible[k]).Home) continue;
                double d = Vec2d.Distance(view.Player(visible[k]).Pos, from);
                if (d < bestD)
                {
                    bestD = d;
                    best = visible[k];
                }
            }
            return best;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Effective knobs: mood, round phase, biome

        private void UpdateEffective(PlayerState me, double t)
        {
            eff.CopyKnobsFrom(traits);
            double amb = traits.Ambition + 0.25 * (confidence - fear);
            double cau = traits.Caution + 0.35 * fear - 0.15 * confidence;
            double agg = traits.Aggression + 0.25 * confidence - 0.10 * fear;

            // Round phases, as fractions of the round (a round lasts up to 900 s) and of the race to the conquest goal.
            double round = view.Config.RoundDuration;
            double openEnd = Math.Min(Math.Max(10.0, 0.04 * round), 0.5 * round);
            double endSpan = Math.Max(20.0, 0.10 * round);
            bool race = leaderProgress >= RaceProgress;
            if (t < openEnd) Phase = AiPhase.Opening;
            else if (round - t <= endSpan || race) Phase = AiPhase.End;
            else Phase = AiPhase.Middle;

            depthScale = 1.0;
            rivalBoost = 1.0;
            if (Phase == AiPhase.Opening)
            {
                amb += 0.10;
                depthScale = 1.25;
            }
            else if (Phase == AiPhase.End)
            {
                if (iAmLeader)
                {
                    cau += 0.25;
                    amb -= 0.20;
                    agg -= 0.15;
                }
                else
                {
                    amb += 0.20;
                    agg += 0.20 + (race ? 0.10 : 0.0);
                }
            }

            // Biome play (M2-7).
            marginExtra = 0.0;
            if (threatIndex >= 0 && view.Config.Skills[threatIndex].HasInheritance)
            {
                // KillInheritance of the enemy that threatens the trail (rule v2.1: its own skill): a big bot has more to
                // lose (and its death feeds the killer), so it keeps a wider margin. The margin is read only under a threat.
                double share = ownCells / (double)Math.Max(1, view.Grid.ArenaCellCount);
                marginExtra = 0.7 * AiTraits.Clamp((share - 0.12) / 0.25, 0.0, 1.0);
            }
            // Rule v2.8 (per-player skills only, CutDanger 0 otherwise): a bot that dies at the cut (no spark) or whose spark
            // is fast draws shorter loops (less ambition), weighs exposure more (caution) and leaves earlier when a rival head
            // closes in on its trail (a wider safety margin).
            double danger = CutDanger();
            if (danger > 0.0)
            {
                amb -= 0.30 * danger;
                cau += 0.25 * danger;
                marginExtra += 0.5 * danger;
            }
            boostChain = (killSpeedBoost && (me.SpeedMultiplier > 1.0 + 1e-9 || t < boostUntil)) || me.Boosted;   // a Boost bonus plays like the chain
            if (boostChain) depthScale *= 1.25;      // Electric: a deeper loop while the chain lasts
            if (me.Shielded && me.ShieldEnd - t > 1.0)
            {
                depthScale *= 1.4;                    // Liquid: nobody can cut the trail, go deep into enemy domain
                rivalBoost = 1.6;
            }

            eff.Ambition = AiTraits.Clamp(amb, 0.0, 1.0);
            eff.Caution = AiTraits.Clamp(cau, 0.0, 1.0);
            eff.Aggression = AiTraits.Clamp(agg, 0.0, 1.0);
            eff.HumanFocus = traits.HumanFocus * humanBand;   // iteration 3: soft rubber band from the model of the human
        }

        /// <summary>Attack desire multiplier of a victim from grudge (M3-2) and leader focus (M3-7).</summary>
        private double VictimBias(int i, double t)
        {
            double m = 1.0;
            if (t < grudgeUntil[i]) m *= AiTraits.GrudgeFactor;
            if (i == leaderIndex && i != self)
            {
                double lead = 1.0 + 0.25 + 0.2 * eff.Aggression;
                // Difficulty (section 16): the weaker bots do not gang up on the leader (LeaderFocus 1 = the full bias).
                m *= traits.LeaderFocus >= 1.0 ? lead : 1.0 + (lead - 1.0) * Math.Max(0.0, traits.LeaderFocus);
            }
            return m;
        }
    }
}
