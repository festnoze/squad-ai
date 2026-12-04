// Written by A1 as complete data types (contract 5.5), owned by A4.
namespace PainterIO.Core
{
    // TrailCut (rule v2.8, contract 37), appended: in a round with per-player skills, a player WITHOUT the spark skill is
    // eliminated at the instant its exposed trail is cut (Other = the cutter, a kill of the cutter like a Spark catch; no
    // spark, no SparkCaught event: the Cut event comes first, then Eliminated, in the same group time).
    public enum EliminationCause { None = 0, Spark = 1, DomainLost = 2, SelfCross = 3, Bomb = 4, TrailCut = 5 }

    public enum SimEventType
    {
        Exit, Return, Cut, SparkCaught, Eliminated, DomainStolen, LassoPocket,
        LassoCrossNoCharge, RingSpawned, RingPicked, RoundEnded,
        DomainGrew,   // docs/BIOME_TRAITS.md section 4, appended at the END: Propagation growth (Player, Cells, tick end time)

        // docs/BIOME_TRAITS.md section 7 (kill rewards), appended at the END. Time = the kill's group time, except
        // ShieldEnded (the exact shield end instant). Point = the victim's head at the kill (SparkCaught.Point), except
        // ShieldEnded (unset).
        DomainInherited,   // KillInheritance: Player = killer, Other = victim, Point = the victim's head, Cells = inherited
        SpeedBoosted,         // KillSpeedBoost: Player = killer, Other = victim, Value = the new SpeedMultiplier
        ShieldStarted,        // KillShield: Player = killer, Other = victim, Value = the shield end time, Chased = a spark
                              // on the killer's trail was extinguished (its loop stays lost: ExitWasCut)
        ShieldEnded,          // KillShield: Player, Value = the end time (= Time)

        // Rule v1.5 (contract 29), appended at the END. Raised in section 6 step a right after the Return events of the
        // group whose captures cut the domain: Player = the victim, Other = the cutter (the lowest-index returner that
        // took cells of the split domain), Recipient = the player that received the severed cells (Other with
        // SeveredDomainRule.Capturer) or -1 when they became neutral, Cells = the severed cells (ascending).
        DomainSevered,

        // Rule v1.6 (contract 30, KillInheritance bridge), appended at the END. Raised in section 6 step b right after the
        // kill rewards of a kill (DomainInherited first) when the inherited domain was joined to the killer's domain by
        // the bridge band: Player = the killer, Other = the victim, Point = the victim's head at the kill (as
        // DomainInherited), Cells = the band cells that became the killer's (ascending; cells it already owned are not
        // listed). The single-domain rule severs whatever stays apart with DomainSevered (Other = -1, Recipient = -1).
        InheritanceBridged,

        // Rule v2.0 (contract 35, field bonuses), appended at the END. Only raised when a bonus is enabled.
        // BonusSpawned: Point = the position, Value = the expiry time, Cells null, Other = the BonusType (0 Boost, 1 Shield).
        // BonusPicked: Player = the picker, Point = the bonus position, Other = the BonusType.
        // BonusExpired: Point = the position, Other = the BonusType (nobody picked it in BonusLifetime).
        // BoostStarted: Player, Value = the boost end time (also raised on a refresh). BoostEnded: Player, Value = the end time.
        // A picked Shield raises ShieldStarted (Player = picker, Other = -1, Value = the end time) and its end raises the
        // usual ShieldEnded.
        BonusSpawned,
        BonusPicked,
        BonusExpired,
        BoostStarted,
        BoostEnded,

        // Rule v2.5 (docs/skills/SKILLS_CONTRACT.md section 9, Bomb bonus), appended at the END. Raised right after the
        // BonusPicked of a Bomb (Other = 2): Player = the picker, Point = the bomb position (the centre of the explosion),
        // Value = the radius of the explosion (u), Cells = the cells that became the picker's (the disc and the band of its
        // trail; ascending; cells it already owned are not listed; may be empty). The eliminations of the rivals caught in
        // the disc follow (Eliminated with Cause Bomb, Other = the picker).
        BombExploded,

        // Rule v2.6 (bonus level, docs/BONUS_LEVEL_PLAN.md 3b), appended at the END. Only raised in a round with
        // SimSetup.Collectibles, at the end of a tick that did not end the round, in order of Time then item index:
        // Time = the analytic contact instant, Player = the picker, Point = the item position, Other = (int)CollectibleKind,
        // Value = the item index (SimSetup.Collectibles / Simulation.Collectibles).
        CollectiblePicked,

        // Rule v2.9 (continue after a rewarded ad, contract 38), appended at the END. Raised by Simulation.Revive (outside
        // a Step, Time = the revive time): Player = the revived player, Point = its new head (the deepest cell of its
        // restored domain), Cells = the restored cells (ascending). A ShieldStarted (Other = -1) follows when the revive
        // gives a shield, then the usual DomainSevered / DomainStolen / Exit / Eliminated of the rivals it affects.
        Revived,
    }

    /// <summary>One resolved event of a Step (section 6), raised in resolution order.</summary>
    public sealed class SimEvent
    {
        public SimEventType Type;
        public double Time;           // the group time of section 6
        public int Player = -1;
        public int Other = -1;        // Cut: the attacker (R11). SparkCaught, and Eliminated with Cause Spark: Spark.Attacker.
                                      // Eliminated with Cause TrailCut (rule v2.8): the cutter. Cause Bomb: the picker.
                                      // DomainStolen, and Eliminated with Cause DomainLost: the returning player that
                                      // took the cell (lowest index if several). Otherwise -1.
        public Vec2d Point;           // Cut: PointAt(s_cut). Exit / Return: crossing point. LassoPocket / LassoCrossNoCharge: X.
                                      // SparkCaught: head.
        public double S;              // Cut: s_cut
        public int[] Cells;           // Return: captured (applied) cells, always empty when Chased (contract 24, R13 v1.4);
                                      // Eliminated: freed cells; LassoPocket: pocket cells added; DomainGrew: grown
                                      // cells; DomainSevered: severed cells; InheritanceBridged: band cells (all
                                      // ascending)
        public bool Chased;           // Return: the exit was cut (PlayerState.ExitWasCut, docs/BIOME_TRAITS.md 7.1; classic:
                                      // the player had a spark at the return instant): saved, captures nothing.
                                      // ShieldStarted: the shield extinguished a spark on the killer's trail
        public double Margin;         // Return while chased: (L - S) / Spark.Speed at the return instant; 0 when not chased
                                      // or when the spark was already extinguished (KillShield)
        public double DistanceHome;   // SparkCaught: distance to nearest own cell computed BEFORE Neutralize (u), or -1
        public EliminationCause Cause;
        public double Value;          // api addition (docs/BIOME_TRAITS.md section 7): SpeedBoosted: the new SpeedMultiplier;
                                      // ShieldStarted / ShieldEnded: the shield end time. CollectiblePicked (rule v2.6):
                                      // the item index. Otherwise 0
        public int Recipient = -1;    // api addition (rule v1.5, contract 29): DomainSevered: the player index that
                                      // received the severed cells, -1 when they became neutral. Otherwise -1

        public override string ToString()
        {
            return Type + " t=" + Time.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                   + " player=" + Player + " other=" + Other + (Cause != EliminationCause.None ? " cause=" + Cause : "");
        }
    }
}
