// Written by A1 as a complete data type (contract 5.5), owned by A4.
using System;

namespace PainterIO.Core
{
    /// <summary>Optional overrides of a round's start (tests, probe, attract mode).</summary>
    public sealed class SimSetup
    {
        public int PlayerCount = Tuning.PlayerCount;
        public Vec2d[] StartPositions;                // null => R2 defaults
        public double[] StartHeadings;                // null => toward center
        public Action<OwnerGrid> Domain;           // null => R2 discs; otherwise fills the grid itself
        public string[] Names;
        public int HumanIndex = 0;                    // -1 => all bots (attract mode)
        public Vec2d? ForcedRingPos;                  // when set, RingSpawner uses it instead of a random cell (probe, tests)
        public Vec2d? ForcedBonusPos;                 // when set, BonusSpawner uses it for every spawn (tests)

        /// <summary>
        /// Rule v2.6 (bonus level): the items laid on the field at the start (Simulation.Collectibles, in this order). Null
        /// or empty = none: the round is bit-identical to one without the feature (no event, nothing hashed).
        /// </summary>
        public CollectibleSpec[] Collectibles;

        /// <summary>
        /// Rule v2.6 (start effects): per player index, seconds of Boost active from t = 0 (PlayerState.BoostEnd = the value).
        /// Null = none; an entry of 0 (or a missing entry of a shorter array) gives that player nothing. Entries must be
        /// finite and &gt;= 0 (the Simulation throws otherwise).
        /// </summary>
        public double[] StartBoostSeconds;

        /// <summary>Rule v2.6 (start effects): per player index, seconds of Shield active from t = 0 (PlayerState.ShieldEnd = the value). Same rules as StartBoostSeconds.</summary>
        public double[] StartShieldSeconds;
    }
}
