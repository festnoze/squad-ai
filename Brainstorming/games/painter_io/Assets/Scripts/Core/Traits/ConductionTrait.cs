// Owned by traits-core (wave D-1). docs/BIOME_TRAITS.md section 2: Conduction (behaviour), P1 = HomeSpeedFactor (1.30).
using System.Collections.Generic;

namespace PainterIO.Core
{
    /// <summary>
    /// Conduction: a player whose current cell is its own at tick start moves at PawnSpeed x HomeSpeedFactor for that
    /// whole tick (section 6 step 1), even if it exits during the tick. The spark speed stays SparkSpeedFactor x the BASE
    /// PawnSpeed. Tick-rate dependent by design, like turning (the factor applies per whole tick): no cross-rate test.
    /// Rule v2.1 (docs/skills/SKILLS_CONTRACT.md): the factor is the PLAYER's own (SimConfig.Skills[player]
    /// .HomeSpeedFactor, 1 for a player without the skill). With global rules every player has the trait's P1.
    /// </summary>
    public sealed class ConductionTrait : ISimTrait, ISpeedTrait
    {
        public TraitId Id => TraitId.Conduction;

        /// <summary>
        /// The speed factor on own territory of the round's trait entry (P1): every player's factor with global rules, the
        /// largest factor of any player with per-player skills (TraitRegistry.ApplySkills).
        /// </summary>
        public double HomeSpeedFactor { get; private set; } = TraitDefaults.ConductionHomeSpeedFactor;

        /// <summary>The largest factor SpeedFactor can return for any player: max(1, HomeSpeedFactor).</summary>
        public double MaxSpeedFactor => HomeSpeedFactor > 1.0 ? HomeSpeedFactor : 1.0;

        public void Attach(Simulation sim, TraitSpec spec)
        {
            HomeSpeedFactor = spec.P1;
        }

        public double SpeedFactor(Simulation sim, PlayerState p)
        {
            return sim.Grid.Cells[p.Cell] == p.Id ? sim.Config.Skills[p.Index].HomeSpeedFactor : 1.0;
        }

        public void AugmentCapture(Simulation sim, PlayerState p, List<int> cells)
        {
        }

        public void OnEliminated(Simulation sim, PlayerState p, int[] freedCells, double time)
        {
        }

        public void EndOfTick(Simulation sim, List<SimEvent> raised)
        {
        }

        /// <summary>
        /// The factor a player gets on its own territory under these traits (1.0 without Conduction). Rule v2.1: on a
        /// Simulation's config with per-player skills this is the LARGEST factor of any player; the factor of one player
        /// is SimConfig.HomeSpeedFactorOf(playerIndex).
        /// </summary>
        public static double HomeSpeedFactorOf(RuleTraits traits)
        {
            TraitSpec spec = traits?.Get(TraitId.Conduction);
            return spec != null ? spec.P1 : 1.0;
        }
    }
}
