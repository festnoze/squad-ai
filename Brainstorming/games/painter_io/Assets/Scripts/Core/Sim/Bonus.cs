// Field bonuses (rule v2.0, contract 35, designer request "boost and shield pickups on the field").
namespace PainterIO.Core
{
    /// <summary>The field bonuses. Values are stable (saved, hashed, used as array indices: BonusTypes.Count of them).</summary>
    public enum BonusType
    {
        /// <summary>Temporary speed multiplier (SimConfig.BoostSpeedFactor) for BonusSpec.Duration seconds.</summary>
        Boost = 0,
        /// <summary>Temporary invincibility of the trail (the KillShield semantics) for BonusSpec.Duration seconds.</summary>
        Shield = 1,
        /// <summary>
        /// Rule v2.5 (docs/skills/SKILLS_CONTRACT.md section 9): no lasting effect. The head that picks it up sets it off:
        /// every rival head within the picker's bomb radius is eliminated and the disc becomes the picker's domain.
        /// </summary>
        Bomb = 2,
    }

    public static class BonusTypes
    {
        /// <summary>Number of BonusType values (the size of the per-type arrays).</summary>
        public const int Count = 3;
    }

    /// <summary>
    /// How the lasso charge is earned (SimConfig.LassoMode). Only read when SimConfig.LassoEnabled is true.
    /// </summary>
    public enum LassoMode
    {
        /// <summary>The pre-v2.0 behaviour (the Core default, every pinned hash keeps its value): a ring appears on the field and a head that touches it holds one charge.</summary>
        Rings = 0,
        /// <summary>
        /// No ring ever exists. Every player gets one charge at each exit from its domain (PlayerState.Charged is set at
        /// the Exit); the first pocket consumes it, an unused charge is discarded when the player returns.
        /// </summary>
        PerExit = 1,
    }

    /// <summary>One field bonus configuration (value type, so SimConfig.Clone copies it).</summary>
    public struct BonusSpec
    {
        /// <summary>False (the default): the bonus never spawns.</summary>
        public bool Enabled;

        /// <summary>Seconds between two spawns of this bonus: the first spawn happens at this time, then this long after a pickup or an expiry.</summary>
        public double SpawnInterval;

        /// <summary>Seconds the effect lasts once picked up.</summary>
        public double Duration;

        public BonusSpec(bool enabled, double spawnInterval, double duration)
        {
            Enabled = enabled;
            SpawnInterval = spawnInterval;
            Duration = duration;
        }
    }

    /// <summary>A bonus lying on the field (at most one of each type exists).</summary>
    public sealed class Bonus
    {
        public BonusType Type;
        public Vec2d Pos;
        public double SpawnTime;

        /// <summary>Time the bonus vanishes when nobody picked it up (SpawnTime + SimConfig.BonusLifetime).</summary>
        public double ExpireTime;
    }
}
