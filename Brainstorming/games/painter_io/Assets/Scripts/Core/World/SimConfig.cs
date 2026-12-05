using System;

namespace PainterIO.Core
{
    /// <summary>
    /// Rule v1.5 (contract 29): what becomes of the pieces of a living player's domain that a transfer cut off from the
    /// piece it keeps (SimConfig.SeveredDomain).
    /// </summary>
    public enum SeveredDomainRule
    {
        /// <summary>The pre-v1.5 behaviour: the victim keeps every piece (bit-identical to the simulation before v1.5).</summary>
        Off = 0,
        /// <summary>The severed pieces become neutral (plain neutral, never scorched). The default.</summary>
        Neutral = 1,
        /// <summary>The severed pieces go to the player whose capture made the cut.</summary>
        Capturer = 2,
    }

    /// <summary>
    /// Rule v1.6 (contract 30, designer request "your domain must be one single domain"): what KillInheritance does when the
    /// inherited domain does not touch the killer's domain (SimConfig.InheritanceBridge). Only read when KillInheritance is
    /// enabled with Share &gt; 0: classic rounds and the other trait sets never look at it.
    /// </summary>
    public enum InheritanceBridgeRule
    {
        /// <summary>The pre-v1.6 behaviour: the inherited domain stays an island (bit-identical to the simulation before v1.6).</summary>
        Off = 0,
        /// <summary>
        /// Single domain with a bridge (the default): the line of the kill (the killer's trail from its exit to the cut point
        /// and the victim's trail from the cut point back to its domain) becomes a band of domain that joins the inherited
        /// domain; whatever still stays apart is severed (neutral). Closures that would leave a detached part also take their
        /// trail footprint.
        /// </summary>
        Bridge = 1,
        /// <summary>Single domain without the band: the killer keeps its anchor piece, inherited domain apart from it is neutral.</summary>
        AnchorOnly = 2,
    }

    /// <summary>
    /// Rule v2.14 (contract 7 step 4): what a return does with a hole of the returner's domain that its trail entered
    /// (SimConfig.EnteredHole).
    /// </summary>
    public enum EnteredHoleRule
    {
        /// <summary>The behaviour before v2.14, bit-identical: a hole enclosed by own domain alone is never captured.</summary>
        Off = 0,
        /// <summary>The default: the hole the trail entered is captured whole, on both sides of the trail.</summary>
        Capture = 1,
    }

    /// <summary>
    /// Rule v1.8 (contract 32, designer request "the domain must always stay contiguous"): whether the single-domain
    /// guarantee of rule v1.6 holds in every round type (SimConfig.SingleDomain).
    /// </summary>
    public enum SingleDomainRule
    {
        /// <summary>
        /// The pre-v1.8 behaviour, bit-identical: the single-domain machinery runs only on the KillInheritance path (rule
        /// v1.6, SimConfig.InheritanceBridge); classic, Liquide and Electricite rounds have no guarantee.
        /// </summary>
        Off = 0,
        /// <summary>
        /// The default: in every round type every living player's domain stays one 8-connected domain. A return whose
        /// capture would leave the domain in pieces (a detached lasso pocket or region, a trail that joins two separate
        /// pieces) takes the band of its trail; whatever an own or simultaneous action still leaves apart is severed.
        /// </summary>
        On = 1,
    }

    /// <summary>
    /// Rule v1.9 (contract 33, designer request "border ride"): whether a head that runs along the arena boundary for more
    /// than SimConfig.BorderRideDelay seconds rides it at SimConfig.BorderRideFactor times its speed (SimConfig.BorderRide).
    /// </summary>
    public enum BorderRideRule
    {
        /// <summary>The pre-v1.9 behaviour, bit-identical (the Core default, so every pinned hash keeps its value).</summary>
        Off = 0,
        /// <summary>The border ride is on (the game turns it on for real rounds: GameSession.RoundConfig).</summary>
        On = 1,
    }

    /// <summary>
    /// Mutable per-round configuration (contract 3.2): one public field per Tuning entry, same name, initialized from
    /// Tuning, plus the seed. A Simulation reads only its SimConfig, never Tuning directly, so tests and the runtime
    /// test settings can change any value.
    /// </summary>
    public sealed class SimConfig
    {
        public ulong Seed = 1;

        // Arena (R1).
        public double ArenaHalfSize = Tuning.ArenaHalfSize;
        public double ArenaCornerRadius = Tuning.ArenaCornerRadius;
        public double ArenaMargin = Tuning.ArenaMargin;
        public double CellSize = Tuning.CellSize;
        public ArenaPolygon ArenaBoundary;

        // Players and start (R2).
        public int PlayerCount = Tuning.PlayerCount;
        public double StartDiscRadius = Tuning.StartDiscRadius;
        public double StartDiscOffset = Tuning.StartDiscOffset;

        // Motion (R3, R4).
        public double PawnSpeed = Tuning.PawnSpeed;
        public double TurnRateDeg = Tuning.TurnRateDeg;
        public double BorderHoldAngleDeg = Tuning.BorderHoldAngleDeg;

        /// <summary>
        /// Rule v2.11 (bonus runner): a speed ramp shared by every pawn. The tick speed is multiplied by SpeedRampAt(tick
        /// start time): SpeedRampStart at t = 0, growing linearly to SpeedRampEnd at t = SpeedRampSeconds, then constant.
        /// SpeedRampSeconds 0 (the default) = no ramp: the factor is never read and the round is bit-identical.
        /// </summary>
        public double SpeedRampStart = 1.0, SpeedRampEnd = 1.0, SpeedRampSeconds = 0.0;

        /// <summary>
        /// Rule v2.11 (bonus loop level): a collectible lying on a cell owned by a living player is picked up by that player
        /// at the end of the tick (CollectibleField.RunDomain), so enclosing items in a captured loop takes them all at once.
        /// False (the default): items are only picked up by a head.
        /// </summary>
        public bool CollectByDomain;

        /// <summary>
        /// Rule v2.15 (bonus SLALOM, docs/BONUS_LEVELS_V3.md section 4): the slalom control. Every pawn runs along +y and
        /// its x follows the target its controller hands over (ISlalomPilot), within the cone of SlalomSteer; turbo zones
        /// give the Boost. Null (the default) = off: never read, the round is bit-identical. Not hashed.
        /// </summary>
        public SlalomSteer Slalom;

        /// <summary>
        /// Rule v2.15 (bonus piggy level, docs/BONUS_LEVELS_V3.md section 6): per player index, true when that player's
        /// returns capture nothing: its trail is cleared at the return as usual (a Return event with no cell), but its
        /// domain never grows and it never takes a cell of anybody. The piggy banks of the level keep their small nest
        /// forever, so their loops stay exposed trails and they can never take the human's land. Null (the default) or a
        /// shorter array = every player captures as usual (bit-identical to the simulation without it). Not hashed.
        /// </summary>
        public bool[] NonCapturingPlayers;

        /// <summary>Rule v2.15: true when NonCapturingPlayers marks that player (its returns capture nothing).</summary>
        public bool CapturesNothing(int playerIndex)
        {
            return NonCapturingPlayers != null && playerIndex >= 0 && playerIndex < NonCapturingPlayers.Length && NonCapturingPlayers[playerIndex];
        }

        // Contacts and La Revanche (R10 to R13).
        public double HeadRadius = Tuning.HeadRadius;
        public double TrailHalfWidth = Tuning.TrailHalfWidth;
        public double HeadGrace = Tuning.HeadGrace;
        /// <summary>R12: spark speed factor of the round. Rule v2.8: not read by the engine in a round with per-player skills (each player's PlayerSkills.SparkSpeedFactor, 0 = no spark).</summary>
        public double SparkSpeedFactor = Tuning.SparkSpeedFactor;

        // Round (R19).
        public double RoundDuration = Tuning.RoundDuration;

        /// <summary>
        /// Rule v1.7 (contract 31): the conquest goal as a share of the conquerable cells (Simulation.ConquestCellCount).
        /// A player owning Conquest.TargetCells of them ends the round at once and wins (RoundEndReason.Conquest). 1.0 (the
        /// default) is the goal the HUD shows as 100 %; values above 1 count as 1; 0 or less turns the goal off.
        /// </summary>
        public double ConquestShare = Conquest.DefaultShare;

        // Le Lasso (R15 to R17).
        public bool LassoEnabled = Tuning.LassoEnabled;
        /// <summary>Whether crossing one's own exposed trail is safe.</summary>
        public bool SelfCrossAllowed = true;
        public double LassoFirstSpawn = Tuning.LassoFirstSpawn;
        public double LassoRespawn = Tuning.LassoRespawn;
        public double RingRadius = Tuning.RingRadius;
        public double RingMinHeadDistance = Tuning.RingMinHeadDistance;
        public double RingClearance = Tuning.RingClearance;
        public double LassoMinArc = Tuning.LassoMinArc;
        public double LassoMinArea = Tuning.LassoMinArea;

        // Event engine (section 6).
        public int TickRate = Tuning.TickRate;
        public double EventEpsilonSeconds = Tuning.EventEpsilonSeconds;
        public int MaxEventsPerTick = Tuning.MaxEventsPerTick;

        // Bots (section 9).
        public int BotCount = Tuning.BotCount;

        // Biome traits (docs/BIOME_TRAITS.md section 4, contract 27).

        /// <summary>
        /// The trait set of the round. The Simulation applies its config traits to its cloned config (so the caller's
        /// object keeps its values) and attaches its behaviour traits. Classic (the default, or null) = no trait, the
        /// simulation is bit-identical to the one without traits.
        /// </summary>
        public RuleTraits Traits = RuleTraits.Classic;

        /// <summary>Cut contact radius multiplier (ArcReach): ContactRadius = (HeadRadius + TrailHalfWidth) x ContactScale.</summary>
        public double ContactScale = 1.0;

        /// <summary>
        /// docs/BIOME_TRAITS.md 7.1 (kill-core, api addition): true (the default) = a spark runs at SparkSpeedFactor x
        /// PawnSpeed x the victim's SpeedMultiplier at the cut, so the brief's "1.8 fois la vitesse du pion" stays true with
        /// speed bonuses; false = always SparkSpeedFactor x PawnSpeed (a boosted player escapes more easily). Irrelevant
        /// while every SpeedMultiplier is 1 (classic rounds, rounds without KillSpeedBoost). Rule v2.8: read only in rounds
        /// without per-player skills; with them the spark always follows the victim's speed (PlayerSparkSpeedOf).
        /// </summary>
        public bool SparkFollowsVictimSpeed = true;

        /// <summary>
        /// Rule v1.5 (contract 29, designer request "la partie dans laquelle l'ennemi n'est pas ne lui appartient plus"): when
        /// a capture cuts a living rival's domain into separate pieces, the rival keeps only the piece where it is (its
        /// pawn's cell, or the cell it left home from while trailing; the largest piece when that cell is not in one) and
        /// the other pieces of that split become neutral (Neutral, the default) or the cutter's (Capturer). Off restores
        /// the pre-v1.5 behaviour exactly. A core rule, not a biome trait: "Regles classiques" keep it.
        /// </summary>
        public SeveredDomainRule SeveredDomain = SeveredDomainRule.Neutral;

        /// <summary>
        /// Rule v1.6 (contract 30, KillInheritance path only): Bridge (default) keeps every living player's domain one
        /// 8-connected domain in rounds with KillInheritance (Share &gt; 0) and joins the inherited domain with the band of
        /// the kill line; AnchorOnly keeps one domain without the band; Off restores the pre-v1.6 behaviour exactly.
        /// Ignored (and never read) without KillInheritance, so classic rounds and the other trait sets are unchanged.
        /// </summary>
        public InheritanceBridgeRule InheritanceBridge = InheritanceBridgeRule.Bridge;

        /// <summary>
        /// Rule v1.6: half width (u) of the bridge band: every cell whose center lies within this distance of the kill line
        /// becomes the killer's, plus the supercover raster of the line itself (the footprint a closure gives a trail), so
        /// the band is never thinner than one cell. Default TraitDefaults.KillInheritanceBandHalfWidth (0.45 u = HeadRadius:
        /// a band as wide as the pearl, about 7 cells).
        /// </summary>
        public double InheritanceBandHalfWidth = TraitDefaults.KillInheritanceBandHalfWidth;

        /// <summary>
        /// Rule v1.8 (contract 32): On (default) keeps every living player's domain one 8-connected domain in every
        /// round type (classic and every trait set): a return whose capture would leave the domain in pieces takes the band
        /// of its trail (half width InheritanceBandHalfWidth plus the supercover raster of the trail), so the pieces become
        /// one domain; an own or simultaneous action that still leaves a part apart keeps the piece of the return cell and
        /// severs the rest (neutral). Enemy-caused splits keep rule v1.5 (SeveredDomain). With KillInheritance the v1.6
        /// bridge applies (InheritanceBridge Off then behaves as AnchorOnly). Off restores the pre-v1.8 behaviour exactly
        /// (the guarantee only on the KillInheritance path). Not hashed.
        /// </summary>
        public SingleDomainRule SingleDomain = SingleDomainRule.On;

        /// <summary>
        /// Rule v2.14 (contract 7 step 4, designer bug report 2026-12-04): Capture (default) makes a return whose trail
        /// entered a hole of the returner's domain (cells enclosed by own domain alone) capture that hole whole. Off
        /// restores the behaviour before v2.14 exactly: such a return captures nothing of the hole. Not hashed.
        /// </summary>
        public EnteredHoleRule EnteredHole = EnteredHoleRule.Capture;

        /// <summary>
        /// Rule v1.9 (contract 33): border ride switch. Off (the Core default) is bit-identical to the simulation before
        /// v1.9; the game sets On in GameSession.RoundConfig.
        /// </summary>
        public BorderRideRule BorderRide = BorderRideRule.Off;

        /// <summary>Rule v1.9: speed factor of a riding head (a factor of the tick speed product, like Conduction).</summary>
        public double BorderRideFactor = 3.0;

        /// <summary>Rule v1.9: seconds of continuous contact with the boundary (sim time) before the ride starts.</summary>
        public double BorderRideDelay = 1.0;

        // Rule v2.0 (contract 35): lasso charge mode and field bonuses. Every default reproduces the pre-v2.0 simulation exactly.

        /// <summary>
        /// Rule v2.0: how the lasso charge is earned while LassoEnabled. Rings (the default) is the pre-v2.0 ring on the field;
        /// PerExit gives every player one charge at each exit from its domain and never spawns a ring.
        /// </summary>
        public LassoMode LassoMode = LassoMode.Rings;

        /// <summary>Rule v2.0: the Boost field bonus (Enabled false by default: bit-identical to the simulation before v2.0).</summary>
        public BonusSpec BoostBonus = new BonusSpec(false, TraitDefaults.BonusSpawnInterval, TraitDefaults.BoostDuration);

        /// <summary>Rule v2.0: the Shield field bonus (Enabled false by default).</summary>
        public BonusSpec ShieldBonus = new BonusSpec(false, TraitDefaults.BonusSpawnInterval, TraitDefaults.ShieldBonusDuration);

        /// <summary>
        /// Rule v2.5: the Bomb field bonus (Enabled false by default: bit-identical to the simulation before v2.5). Its
        /// Duration is not used (a bomb has no lasting effect); the radius of its explosion is BombRadius.
        /// </summary>
        public BonusSpec BombBonus = new BonusSpec(false, TraitDefaults.BonusSpawnInterval, 0.0);

        /// <summary>Rule v2.5: radius (u) of the explosion of a Bomb with global rules (per-player skills: the picker's PlayerSkills.BombRadius).</summary>
        public double BombRadius = TraitDefaults.BombRadius;

        /// <summary>Rule v2.0: speed factor of a boosted player (a factor of the tick speed product, like Conduction). A constant, not a setting.</summary>
        public double BoostSpeedFactor = TraitDefaults.BoostSpeedFactor;

        /// <summary>Rule v2.0: seconds a bonus waits on the field before it vanishes (the spawn timer then restarts).</summary>
        public double BonusLifetime = TraitDefaults.BonusLifetime;

        /// <summary>Rule v2.0: pickup disc radius of a bonus (a head picks it up within HeadRadius + BonusRadius).</summary>
        public double BonusRadius = Tuning.RingRadius;

        /// <summary>Rule v2.0: a bonus never spawns closer than this to a live head (u).</summary>
        public double BonusMinHeadDistance = Tuning.RingMinHeadDistance;

        /// <summary>Rule v2.0: every arena cell within this radius of a bonus spawn point must be neutral (u).</summary>
        public double BonusClearance = Tuning.RingClearance;

        /// <summary>
        /// Rule v2.6 (bonus level): pickup disc radius of a collectible item (a head picks it up within HeadRadius +
        /// CollectibleRadius, the reach of a field bonus). Read only in rounds with SimSetup.Collectibles.
        /// </summary>
        public double CollectibleRadius = Tuning.RingRadius;

        /// <summary>
        /// Rule v2.1 (docs/skills/SKILLS_CONTRACT.md): the skills of each participant, by player index. Null (the default)
        /// = the pre-v2.1 meaning, bit-identical: every player plays the round's global rules (Traits, ContactScale,
        /// SelfCrossAllowed, LassoEnabled, BoostBonus, ShieldBonus). Not null = one entry per player (the Simulation
        /// throws on another length), and these per-player values REPLACE the global ones for the skills: the Conduction,
        /// Coalescence, Propagation, ArcReach, KillInheritance, KillSpeedBoost and KillShield entries of Traits, and the
        /// fields ContactScale, SelfCrossAllowed, LassoEnabled, BoostBonus and ShieldBonus are then ignored. The
        /// Simulation's own config (Simulation.Config) ALWAYS has Skills filled: from the caller's array (cloned) or, when
        /// it was null, with PlayerSkills.FromGlobal for every player. When the caller supplied the array, the Simulation
        /// also rewrites the global skill rules of ITS config as the summary of the array (TraitRegistry.ApplySkills): a
        /// skill trait, the lasso or a bonus is there when at least one player has it, with the strongest value of any
        /// player (ContactScale and so ContactRadius = the largest reach, BoostBonus.SpawnInterval = the smallest interval
        /// asked). Simulation.PerPlayerSkills tells which case a round is in.
        /// </summary>
        public PlayerSkills[] Skills;

        /// <summary>
        /// Bot difficulty (docs/BOT_AI_V2.md section 16): a speed factor per player index, applied to that player's pawn
        /// speed in every tick (a factor of the tick speed product, like SpeedMultiplier and Conduction). Null (the
        /// default) = no factor at all, bit-identical to the simulation before it existed; an entry of exactly 1 moves that
        /// player as before. The game gives the bots of a real round a factor below 1 at low difficulty
        /// (AiDifficulty.SpeedFactor, BotFactory.SpeedFactors) and never one above 1. A shorter array leaves the other
        /// players at 1; every entry must be finite and &gt; 0 (the Simulation throws otherwise). The factor is the
        /// PAWN's only: the spark that chases a slowed player keeps its normal speed (SparkSpeedOf of the player's
        /// SpeedMultiplier and Boost, not of this factor), so a slowed player is caught sooner.
        /// </summary>
        public double[] PawnSpeedFactors;

        /// <summary>The pawn speed factor of that player: PawnSpeedFactors[playerIndex], 1 when the array is null or shorter.</summary>
        public double PawnSpeedFactorOf(int playerIndex)
        {
            return PawnSpeedFactors != null && playerIndex >= 0 && playerIndex < PawnSpeedFactors.Length ? PawnSpeedFactors[playerIndex] : 1.0;
        }

        /// <summary>The skills of that player (Simulation.Config only: never null there). Null when Skills is null or the index is out of range.</summary>
        public PlayerSkills SkillsOf(int playerIndex)
        {
            return Skills != null && playerIndex >= 0 && playerIndex < Skills.Length ? Skills[playerIndex] : null;
        }

        /// <summary>Rule v2.1: the cut contact distance of THAT player's head on an enemy trail (its own ContactScale; the global one when Skills is null).</summary>
        public double ContactRadiusOf(int attackerIndex)
        {
            PlayerSkills s = SkillsOf(attackerIndex);
            return (HeadRadius + TrailHalfWidth) * (s != null ? s.ContactScale : ContactScale);
        }

        /// <summary>Rule v2.1: the speed factor of that player on its own domain (its Conduction; the global trait when Skills is null).</summary>
        public double HomeSpeedFactorOf(int playerIndex)
        {
            PlayerSkills s = SkillsOf(playerIndex);
            return s != null ? s.HomeSpeedFactor : ConductionTrait.HomeSpeedFactorOf(Traits);
        }

        /// <summary>
        /// Rule v2.4: true when the pieces that player's capture cuts off a rival's domain become its own: the round's rule
        /// is Capturer, or the rule is on (not Off) and that player has the severed capture skill.
        /// </summary>
        public bool SeveredToCutter(int cutterIndex)
        {
            if (SeveredDomain == SeveredDomainRule.Capturer) return true;
            if (SeveredDomain == SeveredDomainRule.Off) return false;
            PlayerSkills s = SkillsOf(cutterIndex);
            return s != null && s.SeveredCapture;
        }

        /// <summary>Rule v2.4: the half width of the bands that player builds (its bridge skill, else InheritanceBandHalfWidth).</summary>
        public double BandHalfWidthOf(int playerIndex)
        {
            PlayerSkills s = SkillsOf(playerIndex);
            return s != null && s.BridgeHalfWidth > 0.0 ? s.BridgeHalfWidth : InheritanceBandHalfWidth;
        }

        /// <summary>
        /// Rule v2.8 (contract 37): the spark factor of that player in this round, for readers (bots, HUD, tests): 0 = no
        /// spark, a cut of its exposed trail eliminates it at once (EliminationCause.TrailCut); above 0 = the spark that
        /// runs up its cut trail goes that many times its current speed. Skills null (a caller's config without per-player
        /// skills): the round's SparkSpeedFactor. On a Simulation's config with global rules every entry holds the round's
        /// factor (PlayerSkills.FromGlobal), so the answer is the same.
        /// </summary>
        public double SparkFactorOf(int playerIndex)
        {
            PlayerSkills s = SkillsOf(playerIndex);
            return s != null ? s.SparkSpeedFactor : SparkSpeedFactor;
        }

        /// <summary>Rule v2.8: true when a cut of that player's exposed trail spawns a spark (SparkFactorOf &gt; 0), false = it dies at the cut.</summary>
        public bool HasSparkOf(int playerIndex) => SparkFactorOf(playerIndex) > 0.0;

        /// <summary>Rule v2.8: the speed factor of that player while its head is outside its own domain (1 = none; always 1 when Skills is null).</summary>
        public double AwaySpeedFactorOf(int playerIndex)
        {
            PlayerSkills s = SkillsOf(playerIndex);
            return s != null ? s.AwaySpeedFactor : 1.0;
        }

        /// <summary>
        /// Rule v2.8: speed (u/s) of the spark spawned on that victim in a round WITH per-player skills, given the victim's
        /// SpeedMultiplier (with its Boost) at the cut: SparkFactorOf(victim) x PawnSpeed x victimSpeedMultiplier x
        /// AwaySpeedFactorOf(victim), i.e. the factor times the speed the victim runs at while trailing (a trailing head is
        /// away from its domain; the bot difficulty pawn factor and the border ride never count, as for SparkSpeedOf). The
        /// spark always follows the victim's speed here (SparkFollowsVictimSpeed is a rule of rounds without per-player
        /// skills). 0 when the victim has no spark. Rounds without per-player skills use SparkSpeedOf.
        /// </summary>
        public double PlayerSparkSpeedOf(int victimIndex, double victimSpeedMultiplier)
        {
            return SparkFactorOf(victimIndex) * PawnSpeed * victimSpeedMultiplier * AwaySpeedFactorOf(victimIndex);
        }

        /// <summary>The bonus configuration of a type.</summary>
        public BonusSpec BonusOf(BonusType type) => type == BonusType.Boost ? BoostBonus : type == BonusType.Shield ? ShieldBonus : BombBonus;

        /// <summary>True when at least one field bonus is enabled.</summary>
        public bool BonusesEnabled => BoostBonus.Enabled || ShieldBonus.Enabled || BombBonus.Enabled;

        /// <summary>Bonus pickup distance: HeadRadius + BonusRadius.</summary>
        public double BonusPickupRadius => HeadRadius + BonusRadius;

        /// <summary>Rule v2.6: collectible pickup distance: HeadRadius + CollectibleRadius.</summary>
        public double CollectiblePickupRadius => HeadRadius + CollectibleRadius;

        /// <summary>Rule v2.11: true when the round has a speed ramp (SpeedRampSeconds &gt; 0).</summary>
        public bool HasSpeedRamp => SpeedRampSeconds > 0.0;

        /// <summary>Rule v2.11: the speed ramp factor at sim time t (1 without a ramp).</summary>
        public double SpeedRampAt(double t)
        {
            if (!HasSpeedRamp) return 1.0;
            double u = t <= 0.0 ? 0.0 : t >= SpeedRampSeconds ? 1.0 : t / SpeedRampSeconds;
            return SpeedRampStart + (SpeedRampEnd - SpeedRampStart) * u;
        }

        /// <summary>Rule v2.11: the largest factor the speed ramp reaches (1 without a ramp).</summary>
        public double SpeedRampMax => HasSpeedRamp ? Math.Max(SpeedRampStart, SpeedRampEnd) : 1.0;

        /// <summary>Tick duration in seconds.</summary>
        public double Dt => 1.0 / TickRate;

        /// <summary>
        /// Base spark speed in u/s (R12): SparkSpeedFactor x PawnSpeed (the BASE pawn speed, never a trait factor). The speed
        /// of an actual spark is Spark.Speed = SparkSpeedOf(victim.SpeedMultiplier), equal to this in classic rounds.
        /// </summary>
        public double SparkSpeed => SparkSpeedFactor * PawnSpeed;

        /// <summary>
        /// Speed of a spark spawned on a victim with this SpeedMultiplier (docs/BIOME_TRAITS.md 7.1, api addition):
        /// SparkSpeed x victimSpeedMultiplier when SparkFollowsVictimSpeed, else SparkSpeed. Exactly SparkSpeed for 1.0.
        /// </summary>
        public double SparkSpeedOf(double victimSpeedMultiplier)
        {
            return SparkFollowsVictimSpeed ? SparkSpeed * victimSpeedMultiplier : SparkSpeed;
        }

        /// <summary>Cut contact distance (R10): (HeadRadius + TrailHalfWidth) x ContactScale (x 1.0 is exact: classic unchanged).</summary>
        public double ContactRadius => (HeadRadius + TrailHalfWidth) * ContactScale;

        /// <summary>Ring pickup distance (R15): HeadRadius + RingRadius.</summary>
        public double PickupRadius => HeadRadius + RingRadius;

        /// <summary>Max heading change in radians per second (R3); 0 means instant turns.</summary>
        public double TurnRateRad => TurnRateDeg * (Math.PI / 180.0);

        /// <summary>BorderHoldAngleDeg in radians, the holdAngleRad argument of Arena.Step (R4).</summary>
        public double BorderHoldAngleRad => BorderHoldAngleDeg * (Math.PI / 180.0);

        /// <summary>Ownership grid side in cells: round(2 ArenaHalfSize / CellSize) = 512 by default (contract 3.1).</summary>
        public int GridSize => (int)Math.Round(2.0 * ArenaHalfSize / CellSize);

        /// <summary>Field-by-field copy; Traits is deep-copied (RuleTraits.Clone), null becomes Classic.</summary>
        public SimConfig Clone()
        {
            var copy = (SimConfig)MemberwiseClone();
            copy.Traits = Traits == null ? RuleTraits.Classic : Traits.Clone();
            if (PawnSpeedFactors != null) copy.PawnSpeedFactors = (double[])PawnSpeedFactors.Clone();
            if (NonCapturingPlayers != null) copy.NonCapturingPlayers = (bool[])NonCapturingPlayers.Clone();
            if (Skills != null)
            {
                copy.Skills = new PlayerSkills[Skills.Length];
                for (int k = 0; k < Skills.Length; k++) copy.Skills[k] = Skills[k] != null ? Skills[k].Clone() : PlayerSkills.None;
            }
            return copy;
        }
    }
}
