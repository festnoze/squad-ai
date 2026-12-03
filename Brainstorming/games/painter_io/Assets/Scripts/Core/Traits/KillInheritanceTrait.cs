// Owned by kill-core (wave D-2). docs/BIOME_TRAITS.md section 7: KillInheritance (behaviour, kill reward), P1 = Share (1.0).
using System;
using System.Collections.Generic;

namespace PainterIO.Core
{
    /// <summary>
    /// KillInheritance (Paper.io 2): when the killer of a Spark elimination is alive after the eliminating group, the
    /// victim's freed cells go to the killer instead of staying neutral. Applied by the Simulation at the end of step b
    /// (IKillTrait), so before the round end check; a dead killer (or one eliminated in the same group) gets nothing and the
    /// cells stay neutral as without the trait (ScorchedEarth then scorches them as usual). Emits DomainInherited
    /// (Player = killer, Other = victim, Point = the victim's head at the kill, Cells ascending, Time = the group time)
    /// right after the victim's SparkCaught and Eliminated events (Eliminated still lists every freed cell).
    /// Share &lt; 1 (tuning): the killer inherits round(Share x n) of the n freed cells, those nearest the centroid of the
    /// victim's domain (squared distance in cell units, ties by ascending index), so the core of the domain changes hands and
    /// the rim stays neutral; the choice depends only on the cells, so it is identical at every tick rate.
    /// Consequences (section 7.2): an inherited cell under the killer's trailing head returns it at that instant through
    /// the normal section 6 state check (an unchased return captures with its trail, a chased one captures nothing);
    /// Propagation grows the inherited domain too; ScorchedEarth marks only cells that stay neutral (IsScorched needs a
    /// neutral cell).
    /// Rule v1.6 (single domain, contract 30, SimConfig.InheritanceBridge): right after this trait (and the other kill
    /// traits of the same kill), the event engine joins the inherited domain to the killer's domain with the bridge band of
    /// the kill line (InheritanceBridged) and severs whatever stays apart (DomainSevered); see InheritanceBridge and
    /// EventResolver.StepKillRewards. This class only moves the freed cells and reports them in LastInherited.
    /// Rule v2.1 (docs/skills/SKILLS_CONTRACT.md): the share is the KILLER's own (SimConfig.Skills[killer]
    /// .InheritanceShare; 0 = the victim's domain stays neutral). With global rules every player has the trait's P1.
    /// </summary>
    public sealed class KillInheritanceTrait : ISimTrait, IKillTrait
    {
        private readonly List<int> cells = new List<int>();
        private readonly List<double> keys = new List<double>();

        public TraitId Id => TraitId.KillInheritance;

        /// <summary>
        /// The share of the round's trait entry (P1, in [0, 1]): every player's with global rules, the largest share of
        /// any player with per-player skills (TraitRegistry.ApplySkills). The single-domain trigger reads it (&gt; 0 = a
        /// player of this round can inherit).
        /// </summary>
        public double Share { get; private set; } = TraitDefaults.KillInheritanceShare;

        /// <summary>
        /// Rule v1.6: the cells the last OnKill gave to the killer (ascending, the DomainInherited cells), empty when it
        /// gave nothing. Read by the event engine right after the kill traits of that kill.
        /// </summary>
        internal int[] LastInherited { get; private set; } = Array.Empty<int>();

        public void Attach(Simulation sim, TraitSpec spec)
        {
            Share = spec.P1;
        }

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
            LastInherited = Array.Empty<int>();
            int[] freed = kill.FreedCells;
            double share = sim.Config.Skills[kill.Killer].InheritanceShare;   // rule v2.1: the killer's own share
            if (!(share > 0.0) || freed == null || freed.Length == 0) return;
            OwnerGrid g = sim.Grid;
            PlayerState killer = sim.Players[kill.Killer];
            if (!killer.Alive) return;

            // The freed cells that are still neutral (all of them: nothing between the elimination and this call changes
            // them; kept as a guard).
            cells.Clear();
            for (int k = 0; k < freed.Length; k++)
            {
                if (g.Cells[freed[k]] == OwnerGrid.Neutral) cells.Add(freed[k]);
            }
            if (cells.Count == 0) return;
            if (share < 1.0) KeepNearestToCentroid(g.Size, freed, share);
            if (cells.Count == 0) return;

            byte id = killer.Id;
            for (int k = 0; k < cells.Count; k++) g.Set(cells[k], id);
            int[] given = cells.ToArray();
            LastInherited = given;
            raised.Add(new SimEvent
            {
                Type = SimEventType.DomainInherited, Time = kill.Time, Player = kill.Killer, Other = kill.Victim, Point = kill.Point,
                Cells = given,
            });
        }

        /// <summary>Keeps round(share x n) cells of 'cells' (ascending result): the nearest to the centroid of 'domain'.</summary>
        private void KeepNearestToCentroid(int size, int[] domain, double share)
        {
            int keep = (int)Math.Floor(share * cells.Count + 0.5);
            if (keep >= cells.Count) return;
            if (keep <= 0)
            {
                cells.Clear();
                return;
            }
            double si = 0.0, sj = 0.0;
            for (int k = 0; k < domain.Length; k++)
            {
                si += domain[k] % size;
                sj += domain[k] / size;
            }
            double ci = si / domain.Length, cj = sj / domain.Length;
            keys.Clear();
            var order = new int[cells.Count];
            for (int k = 0; k < cells.Count; k++)
            {
                double di = cells[k] % size - ci, dj = cells[k] / size - cj;
                keys.Add(di * di + dj * dj);
                order[k] = k;
            }
            // A total order (distance, then cell index), so the unstable sort is deterministic.
            Array.Sort(order, (a, b) =>
            {
                int c = keys[a].CompareTo(keys[b]);
                return c != 0 ? c : cells[a].CompareTo(cells[b]);
            });
            var chosen = new int[keep];
            for (int k = 0; k < keep; k++) chosen[k] = cells[order[k]];
            Array.Sort(chosen);
            cells.Clear();
            cells.AddRange(chosen);
        }
    }
}
