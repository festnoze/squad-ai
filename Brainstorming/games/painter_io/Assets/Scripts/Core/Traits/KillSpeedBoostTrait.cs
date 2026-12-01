// Owned by kill-core (wave D-2). docs/BIOME_TRAITS.md section 7: KillSpeedBoost (behaviour, kill reward), P1 = PerKill
// (0.10), P2 = Cap (0.30).
using System;
using System.Collections.Generic;

namespace PainterIO.Core
{
    /// <summary>
    /// KillSpeedBoost (Paper.io 4): each kill adds PerKill to the killer's permanent PlayerState.SpeedMultiplier for the
    /// rest of the round, capped at 1 + Cap (applied by the Simulation at the end of step b, killer alive only). The tick
    /// speed (section 6 step 1) is PawnSpeed x SpeedMultiplier x the Conduction factor when home, read at tick start, so a
    /// boost gained during a tick applies from the next tick: like Conduction and turning, the trait is tick-rate dependent
    /// by design (no cross-rate test). Emits SpeedBoosted (Player = killer, Other = victim, Value = the new multiplier)
    /// only when the multiplier actually grows (nothing at the cap). Section 7.1: a spark spawned later on this player runs
    /// at SparkSpeedFactor x PawnSpeed x its multiplier (SimConfig.SparkFollowsVictimSpeed), so a boosted player stays
    /// catchable at the same ratio; a boost gained during a chase does not change the running spark. The HeadGrace check
    /// uses the maximum reachable speed (MaxSpeedFactor = 1 + Cap, multiplied with Conduction's maximum).
    /// Rule v2.1 (docs/skills/SKILLS_CONTRACT.md): the per kill value and the cap are the KILLER's own (SimConfig.Skills
    /// [killer].KillSpeedBoostPerKill and .KillSpeedBoostCap; 0 = no boost). With global rules every player has the
    /// trait's P1 and P2.
    /// </summary>
    public sealed class KillSpeedBoostTrait : ISimTrait, IKillTrait, ISpeedTrait
    {
        public TraitId Id => TraitId.KillSpeedBoost;

        /// <summary>
        /// Per kill value of the round's trait entry (P1): every player's with global rules, the largest of any player
        /// with per-player skills (TraitRegistry.ApplySkills).
        /// </summary>
        public double PerKill { get; private set; } = TraitDefaults.KillSpeedBoostPerKill;

        /// <summary>Cap of the round's trait entry (P2): every player's with global rules, the largest of any player with per-player skills.</summary>
        public double Cap { get; private set; } = TraitDefaults.KillSpeedBoostCap;

        /// <summary>The largest multiplier any player can reach: 1 + Cap.</summary>
        public double MaxSpeedFactor => 1.0 + Math.Max(0.0, Cap);

        public void Attach(Simulation sim, TraitSpec spec)
        {
            PerKill = spec.P1;
            Cap = spec.P2;
        }

        /// <summary>1.0: the boost lives in PlayerState.SpeedMultiplier, which the Simulation applies itself (7.1).</summary>
        public double SpeedFactor(Simulation sim, PlayerState p) => 1.0;

        public void AugmentCapture(Simulation sim, PlayerState p, List<int> cells)
        {
        }

        public void OnEliminated(Simulation sim, PlayerState p, int[] freedCells, double time)
        {
        }

        public void EndOfTick(Simulation sim, List<SimEvent> raised)
        {
        }

        public void OnKill(Simulation sim, KillInfo kill, List<SimEvent> raised)
        {
            PlayerSkills skills = sim.Config.Skills[kill.Killer];   // rule v2.1: the killer's own values
            double perKill = skills.KillSpeedBoostPerKill;
            if (!(perKill > 0.0)) return;
            PlayerState killer = sim.Players[kill.Killer];
            if (!killer.Alive) return;
            double next = Math.Min(1.0 + Math.Max(0.0, skills.KillSpeedBoostCap), killer.SpeedMultiplier + perKill);
            if (!(next > killer.SpeedMultiplier)) return;
            killer.SpeedMultiplier = next;
            raised.Add(new SimEvent
            {
                Type = SimEventType.SpeedBoosted, Time = kill.Time, Player = kill.Killer, Other = kill.Victim, Point = kill.Point, Value = next,
            });
        }
    }
}
