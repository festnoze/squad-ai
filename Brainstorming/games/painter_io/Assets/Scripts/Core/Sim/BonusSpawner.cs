// Field bonuses (rule v2.0, contract 35): the spawn, expiry and boost end rules of contract section 6 step 3, run after the
// ring spawner at the end of a tick, only when SimConfig.BonusesEnabled.
using System;
using System.Collections.Generic;

namespace PainterIO.Core
{
    /// <summary>
    /// At the end of a tick: (1) ends the boosts whose end time was reached (BoostEnded), (2) removes the bonuses nobody
    /// picked up in SimConfig.BonusLifetime (BonusExpired) and restarts that type's spawn timer, (3) spawns the bonus of each
    /// enabled type that is not on the field when Time &gt;= its next spawn time (BonusSpawned). At most one bonus of each
    /// type exists. The position is chosen like the ring (RingSpawner): up to 200 deterministic random tries (own Rng seeded
    /// from the round seed) where the disc lies inside the arena, every arena cell within BonusClearance is neutral, every
    /// live head is at least BonusMinHeadDistance away and every other bonus is at least 2 u away; with a live human the first
    /// 100 tries sample 6 to 22 u from its head. SimSetup.ForcedBonusPos wins when set. On failure the spawner retries at
    /// the next tick. The pickup itself is an event of the event engine (EventResolver, Kind.BonusPickup).
    /// Rule v2.1 (per-player skills, docs/skills/SKILLS_CONTRACT.md): the config's BoostBonus and ShieldBonus are then the
    /// summary of the players' skills (TraitRegistry.ApplySkills): a type is enabled when at least one player has it and its
    /// SpawnInterval is the smallest positive interval those players ask. Only a player that has the bonus picks it up, and
    /// the human's head is favoured only when the human is one of them.
    /// </summary>
    internal sealed class BonusSpawner
    {
        public const int Tries = 200;
        public const int HumanTries = 100;
        public const double HumanMinDistance = 6.0;
        public const double HumanMaxDistance = 22.0;
        public const double MinBonusSeparation = 2.0;

        private const ulong SeedSalt = 0x424F4E5553535057UL;

        private readonly Rng rng;

        public BonusSpawner(ulong seed)
        {
            rng = new Rng(seed ^ SeedSalt);
        }

        public void Run(Simulation sim)
        {
            SimConfig cfg = sim.Config;
            double now = sim.Time;
            // Rule v2.6 (3c): a start boost (SimSetup.StartBoostSeconds) is ended the same way when the Boost bonus is off.
            if (cfg.BoostBonus.Enabled || sim.HasStartBoost) EndBoosts(sim);
            // Rule v2.5: the three types in ascending order (Boost, Shield, Bomb); a disabled type draws nothing, so a round
            // without bombs keeps the former random draw order.
            for (int k = 0; k < BonusTypes.Count; k++)
            {
                var type = (BonusType)k;
                BonusSpec spec = cfg.BonusOf(type);
                if (!spec.Enabled) continue;
                Bonus onField = sim.BonusOnField(type);
                if (onField != null)
                {
                    if (now < onField.ExpireTime) continue;
                    sim.SetBonus(type, null);
                    sim.SetNextBonusTime(type, now + spec.SpawnInterval);
                    sim.Emit(new SimEvent { Type = SimEventType.BonusExpired, Time = now, Point = onField.Pos, Other = k });
                    continue;
                }
                if (now < sim.NextBonusTime(type)) continue;
                if (!TryPick(sim, type, out Vec2d pos)) continue;
                var bonus = new Bonus { Type = type, Pos = pos, SpawnTime = now, ExpireTime = now + cfg.BonusLifetime };
                sim.SetBonus(type, bonus);
                sim.Emit(new SimEvent { Type = SimEventType.BonusSpawned, Time = now, Point = pos, Other = k, Value = bonus.ExpireTime });
            }
        }

        /// <summary>
        /// Step (1) of Run: ends the boosts whose end time was reached at the end of this tick (BoostEnded, Value = the end).
        /// Also called by Simulation.Step without the field bonuses when the round has a start boost (rule v2.6).
        /// </summary>
        internal static void EndBoosts(Simulation sim)
        {
            double now = sim.Time;
            IReadOnlyList<PlayerState> players = sim.Players;
            for (int i = 0; i < players.Count; i++)
            {
                PlayerState p = players[i];
                if (!p.Alive || !p.Boosted || now < p.BoostEnd) continue;
                double end = p.BoostEnd;
                p.BoostEnd = double.NegativeInfinity;
                sim.Emit(new SimEvent { Type = SimEventType.BoostEnded, Time = now, Player = i, Value = end });
            }
        }

        private bool TryPick(Simulation sim, BonusType type, out Vec2d pos)
        {
            if (sim.ForcedBonusPos.HasValue)
            {
                pos = sim.ForcedBonusPos.Value;
                return true;
            }
            SimConfig cfg = sim.Config;
            double inset = cfg.ArenaMargin + cfg.BonusRadius;
            double half = sim.Arena.HalfSize - inset;
            IReadOnlyList<PlayerState> players = sim.Players;
            PlayerState human = null;
            int hi = sim.HumanIndex;
            // Rule v2.1: with per-player skills the bonus is drawn near the human only when the human can pick it up.
            if (hi >= 0 && hi < players.Count && players[hi].Alive && sim.CanPickBonus(hi, type)) human = players[hi];

            for (int k = 0; k < Tries; k++)
            {
                Vec2d p;
                if (human != null && k < HumanTries)
                {
                    double angle = rng.Range(0.0, 2.0 * Math.PI);
                    double radius = rng.Range(HumanMinDistance, HumanMaxDistance);
                    p = human.Pos + Vec2d.FromAngle(angle) * radius;
                }
                else
                {
                    double x = rng.Range(-half, half);
                    double y = rng.Range(-half, half);
                    p = new Vec2d(x, y);
                }
                if (Acceptable(sim, type, p, inset))
                {
                    pos = p;
                    return true;
                }
            }
            pos = Vec2d.Zero;
            return false;
        }

        private static bool Acceptable(Simulation sim, BonusType type, Vec2d p, double inset)
        {
            SimConfig cfg = sim.Config;
            if (sim.Arena.SignedDistance(p) > -inset) return false;
            IReadOnlyList<PlayerState> players = sim.Players;
            double min = cfg.BonusMinHeadDistance;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].Alive && Vec2d.Distance(players[i].Pos, p) < min) return false;
            }
            // Rule v2.5: a new bonus keeps MinBonusSeparation from every other bonus on the field (with only Boost and
            // Shield this is the former "the other bonus" test, same result).
            for (int k = 0; k < BonusTypes.Count; k++)
            {
                if (k == (int)type) continue;
                var other = sim.BonusOnField((BonusType)k);
                if (other != null && Vec2d.Distance(other.Pos, p) < MinBonusSeparation) return false;
            }
            if (sim.Ring != null && Vec2d.Distance(sim.Ring.Pos, p) < MinBonusSeparation) return false;
            return GridQueries.IsNeutralDisc(sim.Grid, p, cfg.BonusClearance);
        }
    }
}
