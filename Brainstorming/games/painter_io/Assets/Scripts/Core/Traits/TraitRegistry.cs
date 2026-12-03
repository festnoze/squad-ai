// Owned by traits-core (wave D-1). docs/BIOME_TRAITS.md section 4: the one place that maps trait ids to code.
using System;
using System.Collections.Generic;

namespace PainterIO.Core
{
    /// <summary>
    /// Maps trait ids to code (docs/BIOME_TRAITS.md section 4). Config traits rewrite fields of the round's CLONED
    /// SimConfig (never the caller's object); behaviour traits are ISimTrait instances. Adding a trait = one line here.
    /// </summary>
    public static class TraitRegistry
    {
        /// <summary>
        /// Applies the enabled config traits to cfg, in TraitId order (they touch disjoint fields):
        /// Inertia: TurnRateDeg = P1. SparkSpeed: SparkSpeedFactor = P1. ArcReach: ContactScale = P1.
        /// RingInterval: LassoFirstSpawn = LassoRespawn = P1. Behaviour traits and a null or classic set change nothing.
        /// </summary>
        public static void ApplyConfig(RuleTraits traits, SimConfig cfg)
        {
            if (cfg == null) throw new ArgumentNullException(nameof(cfg));
            if (traits == null) return;
            IReadOnlyList<TraitSpec> specs = traits.Specs;
            for (int k = 0; k < specs.Count; k++)
            {
                TraitSpec s = specs[k];
                if (!s.Enabled) continue;
                switch (s.Id)
                {
                    case TraitId.Inertia: cfg.TurnRateDeg = s.P1; break;
                    case TraitId.SparkSpeed: cfg.SparkSpeedFactor = s.P1; break;
                    case TraitId.ArcReach: cfg.ContactScale = s.P1; break;
                    case TraitId.RingInterval:
                        cfg.LassoFirstSpawn = s.P1;
                        cfg.LassoRespawn = s.P1;
                        break;
                }
            }
        }

        /// <summary>
        /// Rule v2.1 (docs/skills/SKILLS_CONTRACT.md): true for the traits a PlayerSkills entry replaces when
        /// SimConfig.Skills is supplied (Coalescence, Propagation, Conduction, ArcReach, KillInheritance, KillSpeedBoost,
        /// KillShield). Inertia, SparkSpeed, ScorchedEarth and RingInterval stay rules of the round.
        /// </summary>
        public static bool IsSkillTrait(TraitId id)
        {
            switch (id)
            {
                case TraitId.Coalescence:
                case TraitId.Propagation:
                case TraitId.Conduction:
                case TraitId.ArcReach:
                case TraitId.KillInheritance:
                case TraitId.KillSpeedBoost:
                case TraitId.KillShield:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Rule v2.1: rewrites the GLOBAL skill rules of cfg as the summary of cfg.Skills (the Simulation calls it on its
        /// cloned config when the caller supplied Skills; nothing happens when Skills is null or empty). Per player the
        /// engine reads cfg.Skills only; the summary answers "does this exist in the round, and how strong can it be":
        /// - cfg.Traits: the caller's skill trait entries are dropped (they are ignored), the other traits are kept, and one
        ///   entry is added per skill trait at least one player needs, so the behaviour traits attached are exactly those:
        ///   Conduction (a HomeSpeedFactor other than 1; P1 = the largest factor), ArcReach (a ContactScale other than 1;
        ///   P1 = the largest scale), Coalescence (P1 = the largest hole area), Propagation (P1 = the shortest interval,
        ///   P2 = the most rings), KillInheritance (P1 = the largest share), KillSpeedBoost (P1 = the largest per kill
        ///   value, P2 = the largest cap), KillShield (P1 = the longest duration).
        /// - cfg.ContactScale = the largest ContactScale; cfg.SelfCrossAllowed = at least one player has SelfCross;
        ///   cfg.LassoEnabled = at least one player has HasLasso.
        /// - cfg.BoostBonus / cfg.ShieldBonus: Enabled = at least one player has it; SpawnInterval = the smallest positive
        ///   interval asked by those players (TraitDefaults.BonusSpawnInterval when none asked); Duration = the longest
        ///   duration of any player (the engine uses the picker's own).
        /// - cfg.BombBonus (rule v2.5): Enabled = at least one player has HasBomb; SpawnInterval = the smallest positive
        ///   interval asked; cfg.BombRadius = the largest radius of any player (the engine uses the picker's own).
        /// Null entries of cfg.Skills become PlayerSkills.None. Throws ArgumentException when a summary value is not a
        /// valid trait parameter (PlayerSkills.Validate rejects such entries first).
        /// </summary>
        public static void ApplySkills(SimConfig cfg)
        {
            if (cfg == null) throw new ArgumentNullException(nameof(cfg));
            PlayerSkills[] skills = cfg.Skills;
            if (skills == null || skills.Length == 0) return;

            bool conduction = false, arc = false, coalescence = false, propagation = false;
            bool inheritance = false, killSpeed = false, killShield = false;
            bool selfCross = false, lasso = false, boost = false, shield = false;
            double homeFactor = double.NegativeInfinity, scale = double.NegativeInfinity;
            double holeArea = 0.0, interval = double.PositiveInfinity, share = 0.0, perKill = 0.0, cap = 0.0, killShieldDuration = 0.0;
            int rings = 0;
            double boostDuration = 0.0, boostInterval = double.PositiveInfinity;
            double shieldDuration = 0.0, shieldInterval = double.PositiveInfinity;
            bool bomb = false;
            double bombRadius = 0.0, bombInterval = double.PositiveInfinity;
            for (int k = 0; k < skills.Length; k++)
            {
                if (skills[k] == null) skills[k] = PlayerSkills.None;
                PlayerSkills s = skills[k];
                if (s.HomeSpeedFactor != 1.0) conduction = true;
                if (s.HomeSpeedFactor > homeFactor) homeFactor = s.HomeSpeedFactor;
                if (s.ContactScale != 1.0) arc = true;
                if (s.ContactScale > scale) scale = s.ContactScale;
                if (s.HasCoalescence)
                {
                    coalescence = true;
                    holeArea = Math.Max(holeArea, s.CoalescenceMaxHoleArea);
                }
                if (s.HasPropagation)
                {
                    propagation = true;
                    interval = Math.Min(interval, s.PropagationInterval);
                    rings = Math.Max(rings, s.PropagationRings);
                }
                if (s.HasInheritance)
                {
                    inheritance = true;
                    share = Math.Max(share, s.InheritanceShare);
                }
                if (s.HasKillSpeedBoost)
                {
                    killSpeed = true;
                    perKill = Math.Max(perKill, s.KillSpeedBoostPerKill);
                    cap = Math.Max(cap, s.KillSpeedBoostCap);
                }
                if (s.HasKillShield)
                {
                    killShield = true;
                    killShieldDuration = Math.Max(killShieldDuration, s.KillShieldDuration);
                }
                if (s.SelfCross) selfCross = true;
                if (s.HasLasso) lasso = true;
                if (s.HasBoost)
                {
                    boost = true;
                    boostDuration = Math.Max(boostDuration, s.BoostDuration);
                    if (s.BoostSpawnInterval > 0.0 && s.BoostSpawnInterval < boostInterval) boostInterval = s.BoostSpawnInterval;
                }
                if (s.HasShield)
                {
                    shield = true;
                    shieldDuration = Math.Max(shieldDuration, s.ShieldDuration);
                    if (s.ShieldSpawnInterval > 0.0 && s.ShieldSpawnInterval < shieldInterval) shieldInterval = s.ShieldSpawnInterval;
                }
                if (s.HasBomb)
                {
                    bomb = true;
                    bombRadius = Math.Max(bombRadius, s.BombRadius);
                    if (s.BombSpawnInterval > 0.0 && s.BombSpawnInterval < bombInterval) bombInterval = s.BombSpawnInterval;
                }
            }

            var specs = new List<TraitSpec>();
            if (cfg.Traits != null)
            {
                IReadOnlyList<TraitSpec> given = cfg.Traits.Specs;
                for (int k = 0; k < given.Count; k++)
                {
                    if (!IsSkillTrait(given[k].Id)) specs.Add(given[k]);
                }
            }
            if (coalescence) specs.Add(new TraitSpec(TraitId.Coalescence, holeArea));
            if (propagation) specs.Add(new TraitSpec(TraitId.Propagation, interval, rings));
            if (conduction) specs.Add(new TraitSpec(TraitId.Conduction, homeFactor));
            if (arc) specs.Add(new TraitSpec(TraitId.ArcReach, scale));
            if (inheritance) specs.Add(new TraitSpec(TraitId.KillInheritance, share));
            if (killSpeed) specs.Add(new TraitSpec(TraitId.KillSpeedBoost, perKill, cap));
            if (killShield) specs.Add(new TraitSpec(TraitId.KillShield, killShieldDuration));
            cfg.Traits = new RuleTraits(specs);

            cfg.ContactScale = scale;
            cfg.SelfCrossAllowed = selfCross;
            cfg.LassoEnabled = lasso;
            cfg.BoostBonus = boost
                ? new BonusSpec(true, double.IsPositiveInfinity(boostInterval) ? TraitDefaults.BonusSpawnInterval : boostInterval, boostDuration)
                : new BonusSpec(false, TraitDefaults.BonusSpawnInterval, TraitDefaults.BoostDuration);
            cfg.ShieldBonus = shield
                ? new BonusSpec(true, double.IsPositiveInfinity(shieldInterval) ? TraitDefaults.BonusSpawnInterval : shieldInterval, shieldDuration)
                : new BonusSpec(false, TraitDefaults.BonusSpawnInterval, TraitDefaults.ShieldBonusDuration);
            cfg.BombBonus = new BonusSpec(bomb, double.IsPositiveInfinity(bombInterval) ? TraitDefaults.BonusSpawnInterval : bombInterval, 0.0);
            cfg.BombRadius = bomb ? bombRadius : TraitDefaults.BombRadius;
        }

        /// <summary>New, not yet attached instances of the enabled behaviour traits, in TraitId order (empty when classic).</summary>
        public static List<ISimTrait> CreateBehaviours(RuleTraits traits)
        {
            var list = new List<ISimTrait>();
            if (traits == null) return list;
            IReadOnlyList<TraitSpec> specs = traits.Specs;
            for (int k = 0; k < specs.Count; k++)
            {
                TraitSpec s = specs[k];
                if (!s.Enabled) continue;
                ISimTrait trait = Create(s.Id);
                if (trait != null) list.Add(trait);
            }
            return list;
        }

        /// <summary>A new instance of a behaviour trait, null for a config trait (api addition).</summary>
        public static ISimTrait Create(TraitId id)
        {
            switch (id)
            {
                case TraitId.Coalescence: return new CoalescenceTrait();
                case TraitId.Propagation: return new PropagationTrait();
                case TraitId.ScorchedEarth: return new ScorchedEarthTrait();
                case TraitId.Conduction: return new ConductionTrait();
                case TraitId.KillInheritance: return new KillInheritanceTrait();
                case TraitId.KillSpeedBoost: return new KillSpeedBoostTrait();
                case TraitId.KillShield: return new KillShieldTrait();
                default: return null;
            }
        }
    }
}
