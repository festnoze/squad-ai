// Rule v2.1 (docs/skills/SKILLS_CONTRACT.md): the skills of ONE participant. Until v2.0 every power was a rule of the
// round, the same for every player (SimConfig.Traits and a few SimConfig fields). With the skill tree each participant,
// human or bot, plays with its own set: SimConfig.Skills holds one PlayerSkills per player index.
using System;

namespace PainterIO.Core
{
    /// <summary>
    /// What one participant can do beyond the base rules. The default instance (None) is the classic player: no speed
    /// bonus, normal reach, no passive growth, no kill reward, crossing its own trail is lethal, no lasso, no bonus pickup.
    /// </summary>
    public sealed class PlayerSkills
    {
        /// <summary>Conduction: speed factor while the player's current cell is its own (1 = none).</summary>
        public double HomeSpeedFactor = 1.0;

        /// <summary>
        /// Arc reach: multiplier of the contact distance when THIS player's head cuts an enemy trail
        /// ((HeadRadius + TrailHalfWidth) x ContactScale; 1 = none). It never changes how easily this player is cut.
        /// </summary>
        public double ContactScale = 1.0;

        /// <summary>Coalescence: neutral holes of this player's domain strictly smaller than this area (u^2) fill in (0 = none).</summary>
        public double CoalescenceMaxHoleArea;

        /// <summary>Propagation: seconds between two growth instants of this player's domain (0 = none).</summary>
        public double PropagationInterval;

        /// <summary>Propagation: rings grown at each instant (0 = none; meaningful only with PropagationInterval &gt; 0).</summary>
        public int PropagationRings;

        /// <summary>Kill inheritance: share of the victim's domain this player gets when its spark eliminates a rival (0 = none, 1 = all).</summary>
        public double InheritanceShare;

        /// <summary>Kill speed boost ("Elan"): added to this player's SpeedMultiplier per kill (0 = none).</summary>
        public double KillSpeedBoostPerKill;

        /// <summary>Kill speed boost: the multiplier is capped at 1 + this value.</summary>
        public double KillSpeedBoostCap;

        /// <summary>Kill shield ("Sang-froid"): seconds of trail invincibility after a kill by this player (0 = none).</summary>
        public double KillShieldDuration;

        /// <summary>Safe self-crossing: false = crossing its own exposed trail eliminates this player.</summary>
        public bool SelfCross;

        /// <summary>Lasso (per exit charge). Only effective with SelfCross.</summary>
        public bool Lasso;

        /// <summary>Boost field bonus: seconds a Boost lasts for this player (0 = this player cannot pick a Boost up).</summary>
        public double BoostDuration;

        /// <summary>Boost field bonus: the spawn interval this player asks for, seconds (0 = no opinion). The round uses the smallest one asked.</summary>
        public double BoostSpawnInterval;

        /// <summary>Shield field bonus: seconds a Shield lasts for this player (0 = this player cannot pick a Shield up).</summary>
        public double ShieldDuration;

        /// <summary>Shield field bonus: the spawn interval this player asks for, seconds (0 = no opinion). The round uses the smallest one asked.</summary>
        public double ShieldSpawnInterval;

        /// <summary>Bomb field bonus (rule v2.5): radius (u) of the explosion when this player picks a Bomb up (0 = this player cannot pick a Bomb up).</summary>
        public double BombRadius;

        /// <summary>Bomb field bonus: the spawn interval this player asks for, seconds (0 = no opinion). The round uses the smallest one asked.</summary>
        public double BombSpawnInterval;

        /// <summary>
        /// Border ride (rule v2.3): speed factor while this player rides the arena boundary (SimConfig.BorderRide On).
        /// 1 = this player has no border ride: in a round with per-player skills it then never rides (it slides along the
        /// boundary as with the rule off). FromGlobal copies SimConfig.BorderRideFactor, so with global rules every player
        /// rides at the round's factor, whatever its value.
        /// </summary>
        public double BorderRideFactor = 1.0;

        /// <summary>
        /// Severed capture (rule v2.4): the pieces THIS player's capture cuts off a living rival's domain become this
        /// player's. False: they follow the round's rule (SimConfig.SeveredDomain). Never read when that rule is Off.
        /// </summary>
        public bool SeveredCapture;

        /// <summary>
        /// Bridge band (rule v2.4): half width (u) of the bands THIS player builds (the band of its trail that keeps its
        /// domain whole, the band of its kill line). 0 = the round's SimConfig.InheritanceBandHalfWidth.
        /// </summary>
        public double BridgeHalfWidth;

        /// <summary>
        /// Spark (rule v2.8): in a round with per-player skills, the speed of the spark that runs up THIS player's cut
        /// trail, as a factor of this player's current speed. 0 = no spark: the first cut of this player's exposed trail
        /// eliminates it at the cut instant (EliminationCause.TrailCut). Never read in a round without per-player skills
        /// (Skills == null): the round's SimConfig.SparkSpeedFactor then applies to everyone (SimConfig.SparkFactorOf).
        /// </summary>
        public double SparkSpeedFactor;

        /// <summary>
        /// Away speed (rule v2.8): speed factor while this player's head is OUTSIDE its own domain (1 = none). Conduction
        /// (HomeSpeedFactor) applies at home and this one away, so the two never multiply.
        /// </summary>
        public double AwaySpeedFactor = 1.0;

        /// <summary>A new classic player (no skill at all).</summary>
        public static PlayerSkills None => new PlayerSkills();

        public bool HasConduction => HomeSpeedFactor > 1.0;
        public bool HasCoalescence => CoalescenceMaxHoleArea > 0.0;
        public bool HasPropagation => PropagationInterval > 0.0 && PropagationRings > 0;
        public bool HasInheritance => InheritanceShare > 0.0;
        public bool HasKillSpeedBoost => KillSpeedBoostPerKill > 0.0 && KillSpeedBoostCap > 0.0;
        public bool HasKillShield => KillShieldDuration > 0.0;
        public bool HasLasso => Lasso && SelfCross;
        public bool HasBoost => BoostDuration > 0.0;
        public bool HasShield => ShieldDuration > 0.0;
        public bool HasBomb => BombRadius > 0.0;
        public bool HasBorderRide => BorderRideFactor > 1.0;
        public bool HasSpark => SparkSpeedFactor > 0.0;
        public bool HasAwaySpeed => AwaySpeedFactor > 1.0;

        public PlayerSkills Clone() => (PlayerSkills)MemberwiseClone();

        /// <summary>
        /// The largest speed factor this player's own skills can reach: max(1, HomeSpeedFactor, AwaySpeedFactor) x (1 +
        /// max(0, KillSpeedBoostCap)). Conduction (home) and away speed (rule v2.8) never apply at the same time, so only
        /// the larger counts. The field Boost and the border ride are not counted. The Simulation's HeadGrace check
        /// multiplies it by this player's BorderRideFactor (rule on) and SimConfig.BoostSpeedFactor (player with HasBoost)
        /// and keeps the largest product of any player.
        /// </summary>
        public double MaxOwnSpeedFactor
        {
            get
            {
                double f = 1.0;
                double place = Math.Max(HomeSpeedFactor, AwaySpeedFactor);
                if (place > 1.0) f *= place;
                double kill = 1.0 + Math.Max(0.0, KillSpeedBoostCap);
                if (kill > 1.0) f *= kill;
                return f;
            }
        }

        /// <summary>
        /// Null when a Simulation can play these values, else the reason (the Simulation constructor throws
        /// ArgumentException on a supplied entry that fails). Every number must be finite; HomeSpeedFactor and ContactScale
        /// &gt; 0; InheritanceShare in [0, 1]; PropagationRings in [0, 64]; every other value &gt;= 0.
        /// </summary>
        public string Validate()
        {
            if (!(HomeSpeedFactor > 0.0) || double.IsInfinity(HomeSpeedFactor)) return "HomeSpeedFactor must be finite and > 0";
            if (!(ContactScale > 0.0) || double.IsInfinity(ContactScale)) return "ContactScale must be finite and > 0";
            if (!(BorderRideFactor > 0.0) || double.IsInfinity(BorderRideFactor)) return "BorderRideFactor must be finite and > 0";
            if (!(AwaySpeedFactor > 0.0) || double.IsInfinity(AwaySpeedFactor)) return "AwaySpeedFactor must be finite and > 0";
            if (!(InheritanceShare >= 0.0 && InheritanceShare <= 1.0)) return "InheritanceShare must be in [0, 1]";
            if (PropagationRings < 0 || PropagationRings > 64) return "PropagationRings must be in [0, 64]";
            string error = NonNegative(CoalescenceMaxHoleArea, nameof(CoalescenceMaxHoleArea))
                           ?? NonNegative(PropagationInterval, nameof(PropagationInterval))
                           ?? NonNegative(KillSpeedBoostPerKill, nameof(KillSpeedBoostPerKill))
                           ?? NonNegative(KillSpeedBoostCap, nameof(KillSpeedBoostCap))
                           ?? NonNegative(KillShieldDuration, nameof(KillShieldDuration))
                           ?? NonNegative(BoostDuration, nameof(BoostDuration))
                           ?? NonNegative(BoostSpawnInterval, nameof(BoostSpawnInterval))
                           ?? NonNegative(ShieldDuration, nameof(ShieldDuration))
                           ?? NonNegative(ShieldSpawnInterval, nameof(ShieldSpawnInterval))
                           ?? NonNegative(BridgeHalfWidth, nameof(BridgeHalfWidth))
                           ?? NonNegative(BombRadius, nameof(BombRadius))
                           ?? NonNegative(BombSpawnInterval, nameof(BombSpawnInterval))
                           ?? NonNegative(SparkSpeedFactor, nameof(SparkSpeedFactor));
            return error;
        }

        private static string NonNegative(double value, string name)
        {
            return value >= 0.0 && !double.IsInfinity(value) ? null : name + " must be finite and >= 0";
        }

        /// <summary>
        /// The skills every player has under the round's GLOBAL rules (the pre-v2.1 meaning of a config): read from the
        /// config's traits and fields. Call it on the Simulation's cloned config AFTER TraitRegistry.ApplyConfig, so
        /// ContactScale already holds the ArcReach value and SparkSpeedFactor the SparkSpeed trait's. One new instance per
        /// call. Rule v2.8: SparkSpeedFactor = the round's SimConfig.SparkSpeedFactor (only read by readers such as
        /// SimConfig.SparkFactorOf: with global rules the engine keeps the round's spark formula), AwaySpeedFactor 1. SeveredCapture and BridgeHalfWidth
        /// keep their defaults: those mean "the round's rule" (SimConfig.SeveredToCutter, BandHalfWidthOf).
        /// </summary>
        public static PlayerSkills FromGlobal(SimConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            RuleTraits traits = config.Traits ?? RuleTraits.Classic;
            var s = new PlayerSkills
            {
                ContactScale = config.ContactScale,
                SelfCross = config.SelfCrossAllowed,
                Lasso = config.LassoEnabled && config.SelfCrossAllowed,
                BorderRideFactor = config.BorderRideFactor,
                // Rule v2.8: with global rules every player has the round's spark (never 0 there) and no away speed.
                SparkSpeedFactor = config.SparkSpeedFactor,
            };
            TraitSpec spec = traits.Get(TraitId.Conduction);
            if (spec != null) s.HomeSpeedFactor = spec.P1;
            spec = traits.Get(TraitId.Coalescence);
            if (spec != null) s.CoalescenceMaxHoleArea = spec.P1;
            spec = traits.Get(TraitId.Propagation);
            if (spec != null)
            {
                s.PropagationInterval = spec.P1;
                s.PropagationRings = (int)Math.Round(spec.P2);
            }
            spec = traits.Get(TraitId.KillInheritance);
            if (spec != null) s.InheritanceShare = spec.P1;
            spec = traits.Get(TraitId.KillSpeedBoost);
            if (spec != null)
            {
                s.KillSpeedBoostPerKill = spec.P1;
                s.KillSpeedBoostCap = spec.P2;
            }
            spec = traits.Get(TraitId.KillShield);
            if (spec != null) s.KillShieldDuration = spec.P1;
            if (config.BoostBonus.Enabled)
            {
                s.BoostDuration = config.BoostBonus.Duration;
                s.BoostSpawnInterval = config.BoostBonus.SpawnInterval;
            }
            if (config.ShieldBonus.Enabled)
            {
                s.ShieldDuration = config.ShieldBonus.Duration;
                s.ShieldSpawnInterval = config.ShieldBonus.SpawnInterval;
            }
            if (config.BombBonus.Enabled)
            {
                s.BombRadius = config.BombRadius;
                s.BombSpawnInterval = config.BombBonus.SpawnInterval;
            }
            return s;
        }
    }
}
