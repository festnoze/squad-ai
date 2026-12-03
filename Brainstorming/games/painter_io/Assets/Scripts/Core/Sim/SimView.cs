// Owned by A4 (sim). Contract 5.5.
using System;
using System.Collections.Generic;

namespace PainterIO.Core
{
    /// <summary>
    /// Read-only facade handed to controllers and views. It returns the live objects (no copies): controllers must never
    /// mutate anything reachable from it (contract 5.5).
    /// </summary>
    public sealed class SimView
    {
        private readonly Simulation sim;

        public SimView(Simulation sim)
        {
            this.sim = sim ?? throw new ArgumentNullException(nameof(sim));
        }

        public double Time => sim.Time;
        public SimConfig Config => sim.Config;
        public Arena Arena => sim.Arena;
        public OwnerGrid Grid => sim.Grid;
        public int PlayerCount => sim.Players.Count;
        public PlayerState Player(int index) => sim.Players[index];
        public Ring Ring => sim.Ring;

        // ------------------------------------------------------------------------------------------------------------
        // Skills (rule v2.1, docs/skills/SKILLS_CONTRACT.md). The per-player truth is SkillsOf(index) (= Config.Skills
        // [index], never null in a Simulation). The round-wide members further down (Traits, HomeSpeed, Config.ContactRadius,
        // Config.LassoEnabled, Config.SelfCrossAllowed, Config.BoostBonus, Config.ShieldBonus) answer for the ROUND: with
        // global rules that is every player's value, with per-player skills it is the summary written by
        // TraitRegistry.ApplySkills (exists for at least one player, strongest value of any player).

        /// <summary>
        /// True when the round was built with SimConfig.Skills: each player has skills of its own. False = global rules:
        /// SkillsOf returns the same values for every player (PlayerSkills.FromGlobal).
        /// </summary>
        public bool PerPlayerSkills => sim.PerPlayerSkills;

        /// <summary>The skills of that player (live object, never null, do not mutate).</summary>
        public PlayerSkills SkillsOf(int index) => sim.Config.Skills[index];

        /// <summary>
        /// Speed that player gets on its own domain: PawnSpeed x its Conduction factor (PawnSpeed without the skill),
        /// x its pawn speed factor when the round has some (SimConfig.PawnSpeedFactors, bot difficulty).
        /// </summary>
        public double HomeSpeedOf(int index)
        {
            double speed = sim.Config.PawnSpeed * sim.Config.Skills[index].HomeSpeedFactor;
            return sim.Config.PawnSpeedFactors != null ? speed * sim.Config.PawnSpeedFactorOf(index) : speed;
        }

        /// <summary>
        /// Bot difficulty (docs/BOT_AI_V2.md section 16): the pawn speed factor of that player (SimConfig.PawnSpeedFactors;
        /// exactly 1 without one). Below 1 = a slowed bot. It is part of EffectiveSpeed and MoveSpeedMultiplier, and NOT
        /// of TotalSpeedMultiplier (the bonuses the player earned) nor of the speed of the spark that chases the player.
        /// </summary>
        public double PawnSpeedFactorOf(int index) => sim.Config.PawnSpeedFactorOf(index);

        /// <summary>
        /// The multiplier of PawnSpeed that player moves with right now, off its own domain and off the border ride:
        /// TotalSpeedMultiplier(index) x PawnSpeedFactorOf(index). What a bot plans its own way with.
        /// </summary>
        public double MoveSpeedMultiplier(int index) => sim.MoveMultiplierAt(sim.Players[index], sim.Time);

        /// <summary>
        /// The speed (u/s) of the spark that a cut of that player's trail would spawn now: SimConfig.SparkSpeedOf of its
        /// TotalSpeedMultiplier (SparkSpeed in classic rounds). The pawn speed factor of a slowed bot does not count: its
        /// spark runs at the normal speed, so the gap closes at SparkSpeedFor - EffectiveSpeed, faster than on a normal pawn.
        /// Rule v2.8: with per-player skills, that player's own spark factor x the speed it runs at while trailing
        /// (SimConfig.PlayerSparkSpeedOf, its away speed included); 0 when it has no spark (a cut eliminates it at once).
        /// </summary>
        public double SparkSpeedFor(int index) => sim.SparkSpeedAt(sim.Players[index], sim.Time);

        /// <summary>
        /// Rule v2.8 (contract 37): the spark factor of that player in this round (SimConfig.SparkFactorOf): 0 = no spark,
        /// a cut of its exposed trail eliminates it at the cut instant; above 0 = its spark runs that many times its
        /// current speed (per-player skills) or the round's spark rule applies to everyone (global rules: the round's
        /// SparkSpeedFactor, which follows SpeedMultiplier only).
        /// </summary>
        public double SparkFactorOf(int index) => sim.Config.SparkFactorOf(index);

        /// <summary>Rule v2.8: true when a cut of that player's exposed trail eliminates it at once (per-player skills, no spark skill).</summary>
        public bool DiesOnCut(int index) => sim.InstantCut(index);

        /// <summary>Rule v2.8: the speed factor of that player while its head is outside its own domain (1 = none; always 1 with global rules).</summary>
        public double AwaySpeedFactorOf(int index) => sim.Config.Skills[index].AwaySpeedFactor;

        /// <summary>
        /// Rule v2.8: speed that player moves at outside its own domain, off the border ride: PawnSpeed x
        /// MoveSpeedMultiplier x its away speed factor. What it trails at.
        /// </summary>
        public double AwaySpeedOf(int index)
        {
            double speed = sim.Config.PawnSpeed * sim.MoveMultiplierAt(sim.Players[index], sim.Time);
            double away = sim.PerPlayerSkills ? sim.Config.Skills[index].AwaySpeedFactor : 1.0;
            return away != 1.0 ? speed * away : speed;
        }

        /// <summary>
        /// The distance at which that player's head cuts an ENEMY trail: (HeadRadius + TrailHalfWidth) x its ArcReach scale
        /// (SimConfig.ContactRadiusOf). The reach of the attacker decides a cut, never the victim's.
        /// </summary>
        public double ContactRadiusOf(int index) => sim.Config.ContactRadiusOf(index);

        /// <summary>True when crossing its own exposed trail is safe for that player; false = it is eliminated (SelfCross).</summary>
        public bool SelfCrossSafe(int index) => sim.Config.Skills[index].SelfCross;

        /// <summary>
        /// True when that player's head picks up a bonus of that type lying on the field (the engine's own test). With
        /// per-player skills: only a player that has it; another head passes over it and nothing happens. With global
        /// rules: every player.
        /// </summary>
        public bool CanPickBonus(int index, BonusType type) => sim.CanPickBonus(index, type);

        /// <summary>Seconds a bonus of that type lasts for that player once picked up (its own duration with per-player skills).</summary>
        public double BonusDurationOf(int index, BonusType type) => sim.BonusDurationOf(index, type);

        /// <summary>
        /// True when that player's head picks up the lasso ring (LassoMode.Rings; the engine's own test). With per-player
        /// skills: only a player with the lasso. With global rules: every player. With LassoMode.PerExit no ring exists and
        /// a player with the lasso (SkillsOf(index).HasLasso) gets one charge at each exit.
        /// </summary>
        public bool CanPickRing(int index) => sim.CanPickRing(index);

        // ------------------------------------------------------------------------------------------------------------
        // Field bonuses (rule v2.0, contract 35).

        /// <summary>The Boost bonus on the field (Type, Pos, SpawnTime, ExpireTime), null when there is none.</summary>
        public Bonus BoostBonus => sim.BonusOnField(BonusType.Boost);

        /// <summary>The Shield bonus on the field, null when there is none.</summary>
        public Bonus ShieldBonus => sim.BonusOnField(BonusType.Shield);

        /// <summary>Rule v2.5: the Bomb bonus on the field, null when there is none.</summary>
        public Bonus BombBonus => sim.BonusOnField(BonusType.Bomb);

        /// <summary>Rule v2.5: radius (u) of the explosion when that player picks a Bomb up (its own radius with per-player skills).</summary>
        public double BombRadiusOf(int index) => sim.BombRadiusOf(index);

        /// <summary>The bonus of that type on the field, null when there is none.</summary>
        public Bonus BonusOnField(BonusType type) => sim.BonusOnField(type);

        // ------------------------------------------------------------------------------------------------------------
        // Collectibles (rule v2.6, bonus level).

        /// <summary>
        /// The collectible items of the round (SimSetup.Collectibles order, taken ones included: Collectible.Taken, TakenAt,
        /// TakenBy). Empty when the round has none. Live objects: read only.
        /// </summary>
        public IReadOnlyList<Collectible> Collectibles => sim.Collectibles;

        /// <summary>Collectible items still on the field (0 when the round has none).</summary>
        public int CollectiblesLeft => sim.CollectiblesLeft;

        /// <summary>True while the player is alive and boosted (Boost bonus: speed x SimConfig.BoostSpeedFactor).</summary>
        public bool IsBoosted(int index)
        {
            PlayerState p = sim.Players[index];
            return p.Alive && p.Boosted;
        }

        /// <summary>The time the player's boost ends, double.NegativeInfinity when it is not boosted.</summary>
        public double BoostEndTime(int index)
        {
            PlayerState p = sim.Players[index];
            return p.Alive && p.Boosted ? p.BoostEnd : double.NegativeInfinity;
        }

        /// <summary>
        /// The speed multiplier the player has right now: SpeedMultiplier x BoostSpeedFactor while boosted (a boost whose end
        /// time has passed but not yet been cleared by the end of tick does not count). Exactly SpeedMultiplier otherwise.
        /// The pawn speed factor of the bot difficulty is NOT in it (see MoveSpeedMultiplier): this is what the player
        /// earned, and what the speed of its spark follows.
        /// </summary>
        public double TotalSpeedMultiplier(int index) => sim.SpeedMultiplierAt(sim.Players[index], sim.Time);

        /// <summary>
        /// The round's trait set (docs/BIOME_TRAITS.md section 4): Config.Traits, Classic when none. Rule v2.1: with
        /// per-player skills a skill trait (Conduction, Coalescence, Propagation, ArcReach, KillInheritance,
        /// KillSpeedBoost, KillShield) is in the set when AT LEAST ONE player has the skill, with the strongest value of
        /// any player as parameter (TraitRegistry.ApplySkills); what one player has is SkillsOf(index).
        /// </summary>
        public RuleTraits Traits => sim.Config.Traits;

        /// <summary>
        /// ScorchedEarth: the cell is neutral and still scorched now (Time &lt; EliminatedAt + Duration). Always false
        /// without the trait.
        /// </summary>
        public bool IsScorched(int cell) => sim.IsScorchedAt(cell, sim.Time);

        /// <summary>
        /// ScorchedEarth (api addition, for the fade of _PIO_ScorchMask): the time the cell's latest scorch ends, or
        /// -infinity when it was never scorched (or without the trait). Not filtered by owner or time: combine with
        /// IsScorched.
        /// </summary>
        public double ScorchEndTime(int cell) => sim.Scorch != null ? sim.Scorch.EndTime(cell) : double.NegativeInfinity;

        /// <summary>
        /// Speed a player gets on its own domain (api addition): PawnSpeed x the Conduction factor (PawnSpeed without
        /// Conduction). Off its domain a player always moves at PawnSpeed. Rule v2.1: with per-player skills this is
        /// the round's LARGEST home speed (the fastest any player goes on its own domain; PawnSpeed when nobody has
        /// Conduction); the speed of one player is HomeSpeedOf(index). With global rules both are equal.
        /// </summary>
        public double HomeSpeed => sim.Config.PawnSpeed * ConductionTrait.HomeSpeedFactorOf(sim.Config.Traits);

        /// <summary>
        /// Rule v1.6 (contract 30, api addition): true when the round keeps every living player's domain one domain
        /// (KillInheritance with Share &gt; 0 and SimConfig.InheritanceBridge not Off). Rule v1.8 (contract 32): also true
        /// in every round type when SimConfig.SingleDomain is On (the default); false in classic rounds only with Off.
        /// </summary>
        public bool SingleDomain => sim.SingleDomain;

        // ------------------------------------------------------------------------------------------------------------
        // Kill rewards (docs/BIOME_TRAITS.md section 7, api additions, kill-core wave D-2).

        /// <summary>
        /// The player's permanent speed multiplier (1.0 unless KillSpeedBoost raised it). The tick speed is PawnSpeed x
        /// SpeedMultiplier x (Conduction factor when home).
        /// </summary>
        public double SpeedMultiplier(int index) => sim.Players[index].SpeedMultiplier;

        /// <summary>
        /// Speed the player moves at in its next tick if its current cell stays the same: PawnSpeed x SpeedMultiplier x
        /// (the Boost factor while boosted) x (the border ride factor while riding) x (that player's Conduction factor
        /// when home, rule v2.1; its away speed factor of rule v2.8 when its current cell is not its own) x (that player's
        /// pawn speed factor, bot difficulty). 0 for an eliminated player.
        /// </summary>
        public double EffectiveSpeed(int index)
        {
            PlayerState p = sim.Players[index];
            if (!p.Alive) return 0.0;
            double speed = sim.Config.PawnSpeed * sim.MoveMultiplierAt(p, sim.Time);   // rule v2.0: includes a Boost
            if (p.BorderRiding) speed *= sim.Config.Skills[index].BorderRideFactor;   // rule v1.9 (contract 33), per player since v2.3
            if (p.Home) return speed * sim.Config.Skills[index].HomeSpeedFactor;
            double away = sim.AwayFactorOn(p, p.Cell);   // rule v2.8: exactly 1 with global rules
            return away != 1.0 ? speed * away : speed;
        }

        /// <summary>
        /// Rule v1.9 (contract 33, api addition): true while the player is alive and rides the arena boundary (speed x
        /// SimConfig.BorderRideFactor, heading = the boundary tangent). Always false with SimConfig.BorderRide Off.
        /// </summary>
        public bool IsBorderRiding(int index)
        {
            PlayerState p = sim.Players[index];
            return p.Alive && p.BorderRiding;
        }

        /// <summary>
        /// Rule v2.3 (api addition): true when that player can ride the boundary in this round: the rule is on and, in a
        /// round with per-player skills, the player owns the border ride skill (PlayerSkills.HasBorderRide).
        /// </summary>
        public bool CanBorderRide(int index) => sim.CanBorderRide(index);

        /// <summary>Rule v2.3 (api addition): the speed factor of that player while it rides the boundary (1 = none).</summary>
        public double BorderRideFactorOf(int index) => sim.Config.Skills[index].BorderRideFactor;

        /// <summary>Rule v1.9: the sim time the player's current ride started (NaN when it is not riding).</summary>
        public double BorderRideStartTime(int index)
        {
            PlayerState p = sim.Players[index];
            return p.Alive && p.BorderRiding ? p.BorderRideStart : double.NaN;
        }

        /// <summary>KillShield: true while the player is alive and shielded (enemy heads cannot cut its trail).</summary>
        public bool IsShielded(int index)
        {
            PlayerState p = sim.Players[index];
            return p.Alive && p.Shielded;
        }

        /// <summary>
        /// KillShield: the time the current shield ends (t_kill + Duration of the latest kill), or double.NegativeInfinity
        /// when the player is not shielded. The ShieldEnded event fires exactly at that time.
        /// </summary>
        public double ShieldEndTime(int index)
        {
            PlayerState p = sim.Players[index];
            return p.Alive && p.Shielded ? p.ShieldEnd : double.NegativeInfinity;
        }

        /// <summary>
        /// Seconds until the spark reaches the head if the head keeps moving at its trailing speed (R12/R13 closed form):
        /// (L - S) / (Spark.Speed - PawnSpeed x SpeedMultiplier), clamped at 0 (docs/BIOME_TRAITS.md 7.1: the spark speed is
        /// fixed at the cut; classic: (L - S) / (SparkSpeed - PawnSpeed)). +inf when the player has no spark (or is
        /// eliminated), or when the spark is not faster than the pawn. Rule v1.9: a chased player never rides the border
        /// (the ride ends when the spark appears), so the border ride factor never enters this closed form. Bot difficulty:
        /// a slowed player moves at PawnSpeed x SpeedMultiplier x its pawn speed factor while its spark keeps its speed.
        /// </summary>
        public double SparkCatchEta(int index)
        {
            PlayerState p = sim.Players[index];
            if (!p.Alive || p.Spark == null) return double.PositiveInfinity;
            SimConfig c = sim.Config;
            double sparkSpeed = p.Spark.Speed > 0.0 ? p.Spark.Speed : c.SparkSpeed;
            double pawn = c.PawnSpeed * sim.MoveMultiplierAt(p, sim.Time);
            double away = sim.AwayFactorOn(p, p.Cell);   // rule v2.8: a trailing head moves at its away speed (1 with global rules)
            if (away != 1.0) pawn *= away;
            double closing = sparkSpeed - pawn;
            if (!(closing > 0.0)) return double.PositiveInfinity;
            double gap = p.Trail.Length - p.Spark.S;
            return gap > 0.0 ? gap / closing : 0.0;
        }
    }
}
