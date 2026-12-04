// Bonus level, rule v2.11 (docs/BONUS_LEVEL_PLAN.md section 10): the coin field of the loop level. Pure and deterministic.
using System;
using System.Collections.Generic;

namespace PainterIO.Core
{
    /// <summary>
    /// The loop level: a small classic arena (rounded square of half size ArenaHalfSize) where the pawn starts on its usual
    /// start disc in the middle of neutral ground, and where a coin is taken as soon as it lies on the player's domain
    /// (SimConfig.CollectByDomain): drawing a loop around a cluster and coming home takes the whole cluster at once. The
    /// coins are InnerClusters clusters of 7 on a ring of radius InnerRing, OuterClusters clusters of 8 on a ring of radius
    /// OuterRing, and Singles loose coins between the two rings. Nothing lies on the start disc. Same seed, same field.
    /// </summary>
    public static class BonusLoopField
    {
        public const double ArenaHalfSize = 24.0;

        /// <summary>Radius of the two rings of clusters (u).</summary>
        public const double InnerRing = 9.5, OuterRing = 16.5;

        public const int InnerClusters = 4, OuterClusters = 6, Singles = 6;

        /// <summary>Distance between two neighbouring coins of a cluster (u).</summary>
        public const double ClusterStep = 1.75;

        /// <summary>A loose coin is laid at least this far from every other coin (u).</summary>
        public const double SingleClear = 2.6;

        private const ulong SeedSalt = 0x4C4F4F504649454CUL;   // "LOOPFIEL"

        /// <summary>The coins of that seed around the origin (the start of the pawn).</summary>
        public static CollectibleSpec[] Generate(ulong seed)
        {
            var rng = new Rng(seed ^ SeedSalt);
            var coins = new List<Vec2d>();
            double turn = 2.0 * Math.PI;

            double phase = rng.Range(0.0, turn);
            for (int k = 0; k < InnerClusters; k++)
            {
                double a = phase + turn * k / InnerClusters + rng.Range(-0.25, 0.25);
                Cluster(coins, Vec2d.FromAngle(a) * (InnerRing + rng.Range(-1.0, 1.0)), rng.Range(0.0, turn), false);
            }
            phase = rng.Range(0.0, turn);
            for (int k = 0; k < OuterClusters; k++)
            {
                double a = phase + turn * k / OuterClusters + rng.Range(-0.2, 0.2);
                Cluster(coins, Vec2d.FromAngle(a) * (OuterRing + rng.Range(-0.8, 0.8)), rng.Range(0.0, turn), true);
            }
            double middle = 0.5 * (InnerRing + OuterRing);
            int laid = 0;
            for (int attempt = 0; attempt < 20 * Singles && laid < Singles; attempt++)
            {
                Vec2d p = Vec2d.FromAngle(rng.Range(0.0, turn)) * (middle + rng.Range(-1.0, 1.0));
                bool clear = true;
                for (int k = 0; k < coins.Count && clear; k++) clear = Vec2d.Distance(coins[k], p) >= SingleClear;
                if (!clear) continue;
                coins.Add(p);
                laid++;
            }

            var result = new CollectibleSpec[coins.Count];
            for (int k = 0; k < coins.Count; k++) result[k] = new CollectibleSpec(CollectibleKind.Credit, coins[k]);
            return result;
        }

        /// <summary>A coin and the six around it, plus (extra) an eighth one in the second shell.</summary>
        private static void Cluster(List<Vec2d> coins, Vec2d centre, double angle, bool extra)
        {
            coins.Add(centre);
            for (int k = 0; k < 6; k++) coins.Add(centre + Vec2d.FromAngle(angle + k * Math.PI / 3.0) * ClusterStep);
            if (extra) coins.Add(centre + Vec2d.FromAngle(angle + Math.PI / 6.0) * (ClusterStep * Math.Sqrt(3.0)));
        }
    }
}
