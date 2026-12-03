// Written by A1 as complete data types (contract 5.5), owned by A4.
namespace PainterIO.Core
{
    /// <summary>La Revanche chase state of one exit (R11, R12). S is always the closed form, never accumulated.</summary>
    public sealed class Spark
    {
        public double SCut;
        public double TimeCut;
        public int Attacker;
        public double S;          // closed form SCut + Speed (Time - TimeCut) at the end of the last tick
        public double PrevS;      // S at the start of the last tick (SCut when spawned during it); render interpolation

        /// <summary>
        /// Spark speed in u/s, fixed at spawn (docs/BIOME_TRAITS.md 7.1, api addition): SimConfig.SparkSpeedOf(the victim's
        /// SpeedMultiplier at the cut) = SparkSpeedFactor x PawnSpeed x victim.SpeedMultiplier when SparkFollowsVictimSpeed
        /// (the default), else SparkSpeedFactor x PawnSpeed. Conduction never counts (a chased player is off its domain).
        /// Every closed form (R12, R13, section 6) uses it; a boost gained during the chase leaves it unchanged. Classic:
        /// exactly SimConfig.SparkSpeed. 0 (a Spark built outside the Core) means SimConfig.SparkSpeed. Rule v2.8: in a round
        /// with per-player skills, SimConfig.PlayerSparkSpeedOf (the victim's own factor x its trailing speed, away speed
        /// included).
        /// </summary>
        public double Speed;

        /// <summary>
        /// PlayerState.ExitWasCut just before this spark spawned (kill-verify fix, docs/BIOME_TRAITS.md 7.1): true only for
        /// a re-cut of an exit whose earlier spark KillShield extinguished. The R14 cross-tick cancellation of this spark
        /// restores the flag to this value, so cancelling a re-cut never un-cuts the exit (its loop stays lost, 7.2).
        /// Always false in classic rounds, where the cancellation clears the flag exactly as before.
        /// </summary>
        internal bool ExitWasCutBefore;

        // Rule v1.6 (KillInheritance bridge, contract 30): the geometry of the cut, recorded by section 6 step c so that a
        // kill by this spark can turn "the line the killer made" into domain. Never read without KillInheritance.

        /// <summary>True for a real cut (step c: the attacker's head touched the trail); false for DebugForceCut.</summary>
        internal bool Linked;

        /// <summary>The attacker's head at the cut instant (Q, within ContactRadius of PointAt(SCut)).</summary>
        internal Vec2d AttackerHead;

        /// <summary>The attacker's Trail.Epoch at the cut when it was trailing then, else -1 (home at the cut).</summary>
        internal int AttackerEpoch = -1;

        /// <summary>The attacker's trail length at the cut instant (its head Q lies at that arc), when trailing.</summary>
        internal double AttackerArc;

        /// <summary>The attacker's Trail.Dropped at the cut (maps AttackerArc after a later DropPrefix of that exit).</summary>
        internal double AttackerDropped;
    }

    public sealed class PlayerState
    {
        public int Index;
        public byte Id;                               // Id = Index + 1 (grid owner value)
        public string Name;
        public bool IsHuman;
        public Vec2d Pos;
        public Vec2d PrevPos;                         // position at the start of the last tick (render interpolation)
        public int Cell;                              // grid index of the head's current cell (R5); changed only by section 6
        public double Heading;
        public double DesiredHeading;
        public bool Alive = true;
        public bool Home = true;
        public Trail Trail = new Trail();             // empty when home
        public Spark Spark;                           // null when no chase
        public bool Charged;
        public CellMask Pocket;                       // pending pocket cells (Count 0 when none); only an unchased
                                                      // return validates it (contract 24), any other end erases it
        public double EliminatedAt = double.NaN;
        public EliminationCause Cause;
        public int FinalCells;                        // eliminated: owned cells at the start of the eliminating group (R19);
                                                      // alive: at round end
        public int Captures, CutsMade, Kills, PocketsMade;   // Kills: victims eliminated by this player's sparks
                                                             // (credited even if dead). Captures: Returns whose
                                                             // Cells.Length > 0 only (contract 23.2 D2)

        // Core rules made explicit by the kill rewards (docs/BIOME_TRAITS.md 7.1, api additions, kill-core wave D-2).
        // All three keep their neutral value in classic rounds (bit-identical simulation and StateHash).

        /// <summary>
        /// Permanent speed multiplier, 1.0 at spawn, changed only by traits (KillSpeedBoost). The tick speed of section 6
        /// step 1 is PawnSpeed x SpeedMultiplier x (the behaviours' SpeedFactor, i.e. Conduction when home), read at tick
        /// start: a change during a tick applies from the next tick.
        /// </summary>
        public double SpeedMultiplier = 1.0;

        /// <summary>
        /// v1.4 restated as a flag: set when a spark spawns on the current exit, cleared at the next Exit, at the return
        /// and at elimination (and with the spark by the R14 cross-tick cancellation). A return with ExitWasCut captures
        /// nothing (Return.Chased = true), even when the spark was removed in the meantime (KillShield). Classic: always
        /// equal to "Spark != null".
        /// </summary>
        public bool ExitWasCut;

        /// <summary>
        /// Shield end time while shielded (KillShield), double.NegativeInfinity when not. While shielded, enemy heads cannot
        /// cut the trail (no Cut candidate, no spark); the shield ends exactly at that time through the ShieldEnd candidate
        /// of section 6 (ShieldEnded event), and silently at elimination. Domain loss to 0 cells still eliminates.
        /// </summary>
        public double ShieldEnd = double.NegativeInfinity;

        /// <summary>True while shielded (ShieldEnd set). Alive players only carry a shield.</summary>
        public bool Shielded => ShieldEnd > double.NegativeInfinity;

        /// <summary>
        /// Rule v2.0 (contract 35): time the Boost field bonus ends, double.NegativeInfinity when not boosted. The tick speed of
        /// section 6 step 1 is multiplied by SimConfig.BoostSpeedFactor for every tick that starts before this time; the
        /// BonusSpawner clears it (BoostEnded) at the end of the tick that reaches it, and an elimination clears it silently.
        /// </summary>
        public double BoostEnd = double.NegativeInfinity;

        /// <summary>True while boosted (BoostEnd set). Alive players only carry a boost.</summary>
        public bool Boosted => BoostEnd > double.NegativeInfinity;

        /// <summary>
        /// Rule v1.6 (contract 30, api addition): number of kill inheritance bridges this player made (InheritanceBridged
        /// events). Bots read it to re-pick their closure target after their domain was joined; 0 in classic rounds.
        /// </summary>
        public int InheritanceBridges;

        /// <summary>
        /// Rule v1.8 (contract 32, api addition): number of returns whose trail became a band of domain because the
        /// capture alone would have left this player's domain in several pieces (a detached gain, or a trail joining two
        /// separate pieces). Counted per Return; not hashed. 0 with SimConfig.SingleDomain = Off.
        /// </summary>
        public int DomainLinks;

        // Rule v1.9 (contract 33, border ride, BorderRide.cs). Neutral values unless SimConfig.BorderRide is On.

        /// <summary>Sim time at which the current continuous contact with the boundary began; NaN when not in contact.</summary>
        public double BorderContactStart = double.NaN;

        /// <summary>True while the head rides the boundary (speed x BorderRideFactor, heading = the boundary tangent).</summary>
        public bool BorderRiding;

        /// <summary>Riding direction: +1 along OutwardNormal.Perp(), -1 against it (0 when not riding).</summary>
        public int BorderRideSign;

        /// <summary>The DesiredHeading the ride last accepted; a desired heading farther than BorderRide.InputTolerance from it is a new input.</summary>
        public double BorderRideInput;

        /// <summary>Sim time at which the current (or last) ride started; NaN before the first ride.</summary>
        public double BorderRideStart = double.NaN;

        public int OwnedCells(OwnerGrid g) => g.CountOf(Id);
    }
}
