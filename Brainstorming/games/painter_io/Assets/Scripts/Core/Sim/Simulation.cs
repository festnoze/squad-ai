// Owned by A4 (sim). Contract sections 4 (rules R1-R20), 5.5 (API) and 6 (event engine).
// Simulation owns the round state and the tick skeleton; EventResolver runs steps 1-2 of section 6 (motion, event loop,
// group application) and RingSpawner the ring rule of step 3.
using System;
using System.Collections.Generic;

namespace PainterIO.Core
{
    /// <summary>
    /// One round of Painter IO (contract 5.5). Deterministic: same config, setup and controller decisions give the same
    /// StateHash. Step() advances exactly one tick of 1 / TickRate seconds (the last tick may be partial, section 6).
    /// </summary>
    public sealed class Simulation
    {
        /// <summary>Raised in resolution order during Step.</summary>
        public event Action<SimEvent> EventRaised;

        /// <summary>Raised at the start of Step(), before controllers are polled (tests, probe: key on the integer Tick).</summary>
        public event Action<Simulation> BeforeTick;

        private readonly PlayerState[] players;
        private readonly List<SimEvent> lastEvents = new List<SimEvent>();
        private readonly EventResolver resolver;
        private readonly RingSpawner ringSpawner;
        private readonly BonusSpawner bonusSpawner;
        private readonly SimSetup setup;

        // Rule v2.0 (contract 35): the field bonuses, one slot per BonusType (null = none on the field) and the time each
        // type may spawn next. Never touched while SimConfig.BonusesEnabled is false.
        private readonly Bonus[] bonuses = new Bonus[BonusTypes.Count];
        private readonly double[] nextBonusTime = new double[BonusTypes.Count];

        // Biome traits (docs/BIOME_TRAITS.md section 4). Empty / false / "" in classic rounds, where none of the trait
        // code paths runs, so the classic simulation and its StateHash are bit-identical to the ones without traits.
        private readonly bool traitsActive;
        private readonly string traitKey;
        private readonly List<SimEvent> traitEvents = new List<SimEvent>();
        private readonly List<int> captureScratch = new List<int>();
        private readonly List<ScorchedEarthTrait.Batch> scorchScratch = new List<ScorchedEarthTrait.Batch>();
        private double traitTime = double.NaN;

        // R19: rank of an eliminated player, fixed when the Step that eliminated it returns (0 while alive).
        internal readonly int[] EliminatedRank;

        // Rule v2.6 (bonus level, docs/BONUS_LEVEL_PLAN.md 3b and 3c). Null / false when the setup gives no collectible and
        // no start effect: none of these code paths runs, so such a round is bit-identical to one before v2.6.
        private static readonly IReadOnlyList<Collectible> NoCollectibles = Array.AsReadOnly(new Collectible[0]);
        private readonly CollectibleField collectibleField;
        private readonly double[] startBoost;       // per player, seconds (0 = none); null without any start effect
        private readonly double[] startShield;
        private readonly bool hasStartEffects;
        private readonly bool hasStartBoost;
        private bool startEffectsPending;

        // Rule v2.9 (continue after a rewarded ad, contract 38). Null when the setup flags nobody as revivable: none of the
        // revive code runs and nothing is hashed, so such a round is bit-identical to one before v2.9.
        private readonly bool[] revivable;
        private readonly int[][] reviveCells;   // per player: its domain just before its last elimination (ascending), else null

        /// <summary>
        /// Builds the round. The config is cloned (later changes to the caller's object do not leak into the round) and
        /// its PlayerCount is set to controllers.Length, which is the player count of the round. A null controller keeps
        /// its player's heading. Throws ArgumentException if HeadGrace &lt;= PawnSpeed * Dt (section 3.1).
        /// Traits (docs/BIOME_TRAITS.md section 4): the config traits of Config.Traits are applied to the CLONED config
        /// (TraitRegistry.ApplyConfig), then the behaviour traits are created (TraitRegistry.CreateBehaviours) and
        /// attached; with a speed trait the HeadGrace check uses PawnSpeed x the largest factor it can return.
        /// Skills (rule v2.1, docs/skills/SKILLS_CONTRACT.md): Config.Skills is ALWAYS filled, one entry per player, and
        /// every skill is read per player from it. config.Skills null (global rules, bit-identical to the simulation before
        /// v2.1): each entry is PlayerSkills.FromGlobal(Config), so every player plays the round's traits and fields.
        /// config.Skills supplied (PerPlayerSkills): the entries are the caller's (cloned; ArgumentException on another
        /// length than the player count or on an entry PlayerSkills.Validate rejects) and the global skill rules of Config
        /// are rewritten as their summary (TraitRegistry.ApplySkills): the behaviour traits attached are those at least one
        /// player needs, a bonus type exists when one player has it, the HeadGrace check uses the largest speed factor
        /// any player can reach.
        /// Rule v2.6 (bonus level): SimSetup.Collectibles become Collectibles (picked up by the end of tick sweep,
        /// CollectiblePicked); SimSetup.StartBoostSeconds / StartShieldSeconds set PlayerState.BoostEnd / ShieldEnd at t = 0
        /// (the first Step raises BoostStarted / ShieldStarted at time 0 before the motion) and a start boost counts in the
        /// HeadGrace check. ArgumentException on a negative or non-finite start effect or a bad collectible.
        /// </summary>
        public Simulation(SimConfig config, IController[] controllers, SimSetup setup = null)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (controllers == null) throw new ArgumentNullException(nameof(controllers));
            if (config.TickRate <= 0) throw new ArgumentException("TickRate must be > 0", nameof(config));
            if (!(config.HeadGrace > config.PawnSpeed * config.Dt))
                throw new ArgumentException("HeadGrace (" + config.HeadGrace + ") must exceed PawnSpeed * Dt ("
                                            + config.PawnSpeed * config.Dt + "): the segment drawn in one tick must never be exposed", nameof(config));
            if (!(config.RoundDuration > 0.0)) throw new ArgumentException("RoundDuration must be > 0", nameof(config));
            if (!(config.EventEpsilonSeconds >= 0.0)) throw new ArgumentException("EventEpsilonSeconds must be >= 0", nameof(config));

            int n = controllers.Length;
            if (n < 1) throw new ArgumentException("at least one controller (player) is required", nameof(controllers));
            if (n > 254) throw new ArgumentException("at most 254 players (grid owner ids)", nameof(controllers));
            if (setup != null && setup.StartPositions != null && setup.StartPositions.Length < n)
                throw new ArgumentException("SimSetup.StartPositions is shorter than the player count", nameof(setup));
            if ((setup == null || setup.StartPositions == null) && n > 4)
                throw new ArgumentException("default start positions exist for 4 players only", nameof(controllers));
            if (setup != null && setup.StartHeadings != null && setup.StartHeadings.Length < n)
                throw new ArgumentException("SimSetup.StartHeadings is shorter than the player count", nameof(setup));
            if (config.Skills != null)
            {
                if (config.Skills.Length != n)
                    throw new ArgumentException("SimConfig.Skills has " + config.Skills.Length + " entries for " + n + " players", nameof(config));
                for (int i = 0; i < n; i++)
                {
                    string error = config.Skills[i]?.Validate();   // a null entry is a player without skills
                    if (error != null) throw new ArgumentException("SimConfig.Skills[" + i + "]: " + error, nameof(config));
                }
            }

            // Rule v2.6: start effects (validated here, applied once the players exist).
            double[] boostSeconds = ReadStartSeconds(setup?.StartBoostSeconds, n, nameof(SimSetup.StartBoostSeconds), out bool anyBoost);
            double[] shieldSeconds = ReadStartSeconds(setup?.StartShieldSeconds, n, nameof(SimSetup.StartShieldSeconds), out bool anyShield);

            if (config.PawnSpeedFactors != null)
            {
                for (int i = 0; i < config.PawnSpeedFactors.Length; i++)
                {
                    double f = config.PawnSpeedFactors[i];
                    if (!(f > 0.0) || double.IsInfinity(f))
                        throw new ArgumentException("SimConfig.PawnSpeedFactors[" + i + "] must be finite and > 0", nameof(config));
                }
            }

            if (config.HasSpeedRamp)
            {
                // Rule v2.11: the ramp of the bonus runner.
                if (!(config.SpeedRampStart > 0.0) || !(config.SpeedRampEnd > 0.0) || double.IsInfinity(config.SpeedRampStart)
                    || double.IsInfinity(config.SpeedRampEnd) || double.IsInfinity(config.SpeedRampSeconds))
                    throw new ArgumentException("SimConfig speed ramp: the factors must be finite and > 0, the length finite", nameof(config));
            }
            if (config.Slalom != null)
            {
                // Rule v2.15: the slalom control.
                string error = config.Slalom.Validate();
                if (error != null) throw new ArgumentException("SimConfig.Slalom: " + error, nameof(config));
            }

            Config = config.Clone();
            if (!Config.SelfCrossAllowed) Config.LassoEnabled = false;
            Config.PlayerCount = n;
            TraitRegistry.ApplyConfig(Config.Traits, Config);
            // Rule v2.1 (docs/skills/SKILLS_CONTRACT.md): from here on Config.Skills holds one entry per player and every
            // skill is read from it. Global rules: the entries mirror the config's traits and fields. Supplied skills: the
            // config's global skill rules become their summary, read only for round-wide facts (which traits to attach,
            // whether a bonus or the ring exists, the spawn intervals).
            PerPlayerSkills = Config.Skills != null;
            if (PerPlayerSkills) TraitRegistry.ApplySkills(Config);
            else
            {
                var skills = new PlayerSkills[n];
                for (int i = 0; i < n; i++) skills[i] = PlayerSkills.FromGlobal(Config);
                Config.Skills = skills;
            }
            this.setup = setup;
            Controllers = (IController[])controllers.Clone();
            Arena = new Arena(Config.ArenaHalfSize, Config.ArenaCornerRadius, Config.ArenaMargin, Config.ArenaBoundary);
            Grid = new OwnerGrid(Arena, Config.CellSize);
            EndTick = (long)Math.Ceiling(Config.RoundDuration * Config.TickRate - 1e-9);
            NextRingTime = Config.LassoFirstSpawn;
            HumanIndex = setup != null ? setup.HumanIndex : 0;
            ForcedRingPos = setup != null ? setup.ForcedRingPos : null;
            ForcedBonusPos = setup != null ? setup.ForcedBonusPos : null;
            nextBonusTime[(int)BonusType.Boost] = Config.BoostBonus.SpawnInterval;
            nextBonusTime[(int)BonusType.Shield] = Config.ShieldBonus.SpawnInterval;
            nextBonusTime[(int)BonusType.Bomb] = Config.BombBonus.SpawnInterval;

            players = new PlayerState[n];
            EliminatedRank = new int[n];
            double d = Config.StartDiscOffset;
            for (int i = 0; i < n; i++)
            {
                Vec2d start;
                if (setup != null && setup.StartPositions != null) start = setup.StartPositions[i];
                else start = DefaultStart(i, d);

                double heading;
                if (setup != null && setup.StartHeadings != null) heading = setup.StartHeadings[i];
                else heading = (start.LengthSq > 0.0) ? (-start).Angle() : 0.0;   // R2: toward the arena center

                string name = (setup != null && setup.Names != null && i < setup.Names.Length && setup.Names[i] != null)
                    ? setup.Names[i] : "P" + (i + 1);

                players[i] = new PlayerState
                {
                    Index = i,
                    Id = (byte)(i + 1),
                    Name = name,
                    IsHuman = i == HumanIndex,
                    Pos = start,
                    PrevPos = start,
                    Heading = heading,
                    DesiredHeading = heading,
                    Pocket = new CellMask(Grid.Size),
                };
            }
            Players = Array.AsReadOnly(players);

            // Rule v2.9 (contract 38): the revivable players (nothing at all is kept for a round without any).
            if (setup != null && setup.Revivable != null)
            {
                bool any = false;
                var flags = new bool[n];
                for (int i = 0; i < n && i < setup.Revivable.Length; i++)
                {
                    flags[i] = setup.Revivable[i];
                    any |= flags[i];
                }
                if (any)
                {
                    revivable = flags;
                    reviveCells = new int[n][];
                }
            }

            // Rule v2.6 (3c): the start effects are active from t = 0 (the first Step raises their started events).
            hasStartBoost = anyBoost;
            hasStartEffects = anyBoost || anyShield;
            if (hasStartEffects)
            {
                startBoost = boostSeconds;
                startShield = shieldSeconds;
                for (int i = 0; i < n; i++)
                {
                    if (startBoost[i] > 0.0) players[i].BoostEnd = startBoost[i];
                    if (startShield[i] > 0.0) players[i].ShieldEnd = startShield[i];
                }
                startEffectsPending = true;
            }
            // Rule v2.6 (3b): the collectible items.
            if (setup != null && setup.Collectibles != null && setup.Collectibles.Length > 0)
                collectibleField = new CollectibleField(setup.Collectibles);

            // R2 domain: discs at the start positions unless the setup fills the grid itself.
            if (setup != null && setup.Domain != null) setup.Domain(Grid);
            else for (int i = 0; i < n; i++) Grid.FillDisc(players[i].Pos, Config.StartDiscRadius, players[i].Id);

            // R5: the current cell comes from the start position once; afterwards only section 6 changes it. A player
            // whose start cell is not its own (custom setups only) starts trailing from its head, so the state is
            // consistent (Home == owner(Cell) == Id) from the first frame.
            for (int i = 0; i < n; i++)
            {
                PlayerState p = players[i];
                if (!Grid.TryCellOf(p.Pos, out int ci, out int cj))
                    throw new ArgumentException("start position of player " + i + " is outside the grid: " + p.Pos, nameof(setup));
                p.Cell = Grid.Index(ci, cj);
                p.Home = Grid.Cells[p.Cell] == p.Id;
                if (!p.Home) p.Trail.Start(p.Pos);
            }

            View = new SimView(this);

            // Behaviour traits, attached once the grid and the players exist.
            traitsActive = !Config.Traits.IsClassic;
            traitKey = traitsActive ? Config.Traits.ToKey() : "";
            Behaviours = TraitRegistry.CreateBehaviours(Config.Traits).ToArray();
            var kills = new List<IKillTrait>();
            for (int b = 0; b < Behaviours.Length; b++)
            {
                Behaviours[b].Attach(this, Config.Traits.Get(Behaviours[b].Id));
                if (Behaviours[b] is IKillTrait kill) kills.Add(kill);
                if (Behaviours[b] is KillInheritanceTrait inheritance) Inheritance = inheritance;
            }
            KillTraits = kills.ToArray();
            // HeadGrace check (docs/BIOME_TRAITS.md 7.1): the maximum REACHABLE speed factor. Factors multiply (PawnSpeed x
            // SpeedMultiplier x Conduction), so the largest reachable one is the product of every speed skill's maximum
            // (each >= 1). Rule v2.1: per player, from its own skills (PlayerSkills.MaxOwnSpeedFactor: the larger of
            // Conduction and the away speed of rule v2.8, which never apply in the same tick, then KillSpeedBoost), then the
            // border ride and the Boost bonus when that
            // player can be boosted; the check uses the largest product of any player. With global rules every player has
            // the same product, the one the speed traits gave before v2.1.
            double maxOwn = 1.0, maxFactor = 1.0;
            for (int i = 0; i < n; i++)
            {
                PlayerSkills s = Config.Skills[i];
                double f = s.MaxOwnSpeedFactor;
                if (f > maxOwn) maxOwn = f;
                // Rule v1.9 (contract 33): a riding head moves BorderRideFactor times faster, so the check covers that factor too.
                if (Config.BorderRide == BorderRideRule.On && s.BorderRideFactor > 1.0) f *= s.BorderRideFactor;   // the player's own (v2.3)
                // Rule v2.0 (contract 35): a boosted head moves BoostSpeedFactor times faster.
                bool boostable = PerPlayerSkills ? s.HasBoost : Config.BoostBonus.Enabled;
                // Rule v2.6 (3c): a start boost makes the player boosted whatever its skills and the round's bonuses.
                if (hasStartBoost && startBoost[i] > 0.0) boostable = true;
                if (boostable && Config.BoostSpeedFactor > 1.0) f *= Config.BoostSpeedFactor;
                // Bot difficulty: a pawn speed factor above 1 (the game never gives one) makes the tick step longer too.
                double pawn = Config.PawnSpeedFactorOf(i);
                if (pawn > 1.0) f *= pawn;
                if (f > maxFactor) maxFactor = f;
            }
            MaxSpeedFactor = maxOwn;
            // Rule v2.11: the speed ramp multiplies every pawn's step.
            if (Config.HasSpeedRamp) maxFactor *= Config.SpeedRampMax;
            // Rule v2.15: the slalom adds its turbo (the Boost) and the sideways move to the longest step of a tick.
            if (Config.Slalom != null) maxFactor = Config.Slalom.MaxDisplacementFactor(maxFactor, Config.PawnSpeed, Config.BoostSpeedFactor);
            // Rule v1.8 (contract 32): the single-domain rule holds in every round type (SimConfig.SingleDomain = On, the
            // default). With SingleDomain = Off it belongs to the KillInheritance path only (rule v1.6, contract 30): Off,
            // Share 0 (nothing is ever inherited) and every round without the trait then keep the pre-v1.6 behaviour.
            SingleDomain = Config.SingleDomain == SingleDomainRule.On
                           || (Inheritance != null && Inheritance.Share > 0.0 && Config.InheritanceBridge != InheritanceBridgeRule.Off);
            if (maxFactor > 1.0 && !(Config.HeadGrace > Config.PawnSpeed * maxFactor * Config.Dt))
                throw new ArgumentException("HeadGrace (" + Config.HeadGrace + ") must exceed PawnSpeed x max trait speed factor x Dt ("
                                            + Config.PawnSpeed * maxFactor * Config.Dt + ", traits " + traitKey
                                            + "): the segment drawn in one tick must never be exposed", nameof(config));

            resolver = new EventResolver(this);
            ringSpawner = new RingSpawner(Config.Seed);
            bonusSpawner = new BonusSpawner(Config.Seed);
        }

        public SimConfig Config { get; }
        public Arena Arena { get; }
        public OwnerGrid Grid { get; }
        public IReadOnlyList<PlayerState> Players { get; }
        public long Tick { get; private set; }

        /// <summary>(long)Math.Ceiling(RoundDuration * TickRate - 1e-9).</summary>
        public long EndTick { get; }

        /// <summary>Tick / (double)TickRate (never accumulated); RoundDuration after the last tick.</summary>
        public double Time => Tick >= EndTick ? Config.RoundDuration : Tick / (double)Config.TickRate;

        public bool Ended { get; private set; }
        public RoundResult Result { get; private set; }
        public Ring Ring { get; internal set; }
        public double NextRingTime { get; internal set; }

        /// <summary>Rule v2.0: the bonus of that type on the field, null when there is none (always null with the bonus disabled).</summary>
        public Bonus BonusOnField(BonusType type) => bonuses[(int)type];

        /// <summary>Rule v2.0: the time the bonus of that type may spawn next (it spawns at the first tick end at or after it).</summary>
        public double NextBonusTime(BonusType type) => nextBonusTime[(int)type];

        /// <summary>
        /// Rule v2.6 (bonus level): the collectible items of the round in SimSetup.Collectibles order, taken ones included
        /// (Collectible.Taken). Empty when the setup gave none. Live objects: read only.
        /// </summary>
        public IReadOnlyList<Collectible> Collectibles => collectibleField != null ? collectibleField.Items : NoCollectibles;

        /// <summary>Rule v2.6: collectible items still on the field (0 when the round has none).</summary>
        public int CollectiblesLeft => collectibleField != null ? collectibleField.Left : 0;

        /// <summary>Rule v2.6 (3c): true when the setup gave at least one player a start boost (its end is then cleared even without the Boost bonus).</summary>
        internal bool HasStartBoost => hasStartBoost;

        internal void SetBonus(BonusType type, Bonus bonus) => bonuses[(int)type] = bonus;

        internal void SetNextBonusTime(BonusType type, double time) => nextBonusTime[(int)type] = time;

        /// <summary>Rule v2.0: PlayerState.SpeedMultiplier x BoostSpeedFactor while boosted at 'time' (exactly SpeedMultiplier otherwise).</summary>
        internal double SpeedMultiplierAt(PlayerState p, double time)
        {
            return p.BoostEnd > time ? p.SpeedMultiplier * Config.BoostSpeedFactor : p.SpeedMultiplier;
        }

        /// <summary>
        /// Rule v2.8 (contract 37): speed (u/s) of the spark a cut at 'time' spawns on that victim. Global rules (no
        /// per-player skills): Config.SparkSpeedOf(SpeedMultiplierAt), exactly as before. Per-player skills:
        /// Config.PlayerSparkSpeedOf (the victim's own factor x the speed it runs at while trailing, its away speed
        /// included); 0 when the victim has no spark (a cut then eliminates it, see InstantCut).
        /// </summary>
        internal double SparkSpeedAt(PlayerState victim, double time)
        {
            double m = SpeedMultiplierAt(victim, time);
            return PerPlayerSkills ? Config.PlayerSparkSpeedOf(victim.Index, m) : Config.SparkSpeedOf(m);
        }

        /// <summary>Rule v2.8: true when a cut of that player's exposed trail eliminates it at once (per-player skills, no spark skill).</summary>
        internal bool InstantCut(int player) => PerPlayerSkills && !(Config.Skills[player].SparkSpeedFactor > 0.0);

        /// <summary>
        /// Rule v2.8: the away speed factor that player moves with in a tick that starts with its head on cell 'cell':
        /// PlayerSkills.AwaySpeedFactor when the cell is not its own (per-player skills only), else exactly 1.
        /// </summary>
        internal double AwayFactorOn(PlayerState p, int cell)
        {
            if (!PerPlayerSkills) return 1.0;
            double f = Config.Skills[p.Index].AwaySpeedFactor;
            return f != 1.0 && Grid.Cells[cell] != p.Id ? f : 1.0;
        }

        /// <summary>
        /// Bot difficulty: the multiplier of PawnSpeed that player MOVES with at 'time': SpeedMultiplierAt x its pawn speed
        /// factor (SimConfig.PawnSpeedFactors). Exactly SpeedMultiplierAt without factors. The spark of that player does
        /// not use it (it keeps SparkSpeedOf(SpeedMultiplierAt)).
        /// </summary>
        internal double MoveMultiplierAt(PlayerState p, double time)
        {
            double m = SpeedMultiplierAt(p, time);
            return Config.PawnSpeedFactors != null ? m * Config.PawnSpeedFactorOf(p.Index) : m;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Skills (rule v2.1, docs/skills/SKILLS_CONTRACT.md).

        /// <summary>
        /// True when the caller supplied SimConfig.Skills: each player plays its own skills. False = global rules (the
        /// simulation before v2.1, bit-identical); Config.Skills is filled all the same, with the same entry for everyone.
        /// </summary>
        public bool PerPlayerSkills { get; }

        /// <summary>
        /// Rule v2.3: whether that player rides the boundary (BorderRide.Move). The rule must be on; with per-player
        /// skills the player must also own the border ride skill (a factor above 1), else it slides along the boundary
        /// as with the rule off. Global rules: every player rides, whatever the round's factor (the pre-v2.3 rule).
        /// </summary>
        internal bool CanBorderRide(int player)
        {
            if (Config.BorderRide != BorderRideRule.On) return false;
            return !PerPlayerSkills || Config.Skills[player].BorderRideFactor > 1.0;
        }

        /// <summary>
        /// Whether that player's head picks up a bonus of that type lying on the field. Per-player skills: only a player
        /// that has it (HasBoost / HasShield); another head passes over it and nothing happens. Global rules: every player
        /// (the pre-v2.1 rule: whatever lies on the field can be picked up, a bonus placed by DebugPlaceBonus included).
        /// </summary>
        internal bool CanPickBonus(int player, BonusType type)
        {
            if (!PerPlayerSkills) return true;
            PlayerSkills s = Config.Skills[player];
            return type == BonusType.Boost ? s.HasBoost : type == BonusType.Shield ? s.HasShield : s.HasBomb;
        }

        /// <summary>
        /// Rule v2.5: radius (u) of the explosion when that player picks a Bomb up: its own PlayerSkills.BombRadius with
        /// per-player skills, the round's SimConfig.BombRadius with global rules.
        /// </summary>
        internal double BombRadiusOf(int player)
        {
            return PerPlayerSkills ? Config.Skills[player].BombRadius : Config.BombRadius;
        }

        /// <summary>
        /// Seconds a bonus of that type lasts for that player: its own duration with per-player skills, the round's
        /// BonusSpec.Duration with global rules (read from the config, so a disabled type placed by DebugPlaceBonus keeps
        /// its pre-v2.1 duration).
        /// </summary>
        internal double BonusDurationOf(int player, BonusType type)
        {
            if (!PerPlayerSkills) return Config.BonusOf(type).Duration;
            PlayerSkills s = Config.Skills[player];
            return type == BonusType.Boost ? s.BoostDuration : type == BonusType.Shield ? s.ShieldDuration : 0.0;
        }

        /// <summary>
        /// Whether that player's head picks up the lasso ring (LassoMode.Rings). Per-player skills: only a player with
        /// HasLasso. Global rules: every player (the pre-v2.1 rule, a ring placed by DebugPlaceRing included).
        /// </summary>
        internal bool CanPickRing(int player) => !PerPlayerSkills || Config.Skills[player].HasLasso;

        // ------------------------------------------------------------------------------------------------------------
        // Revive (rule v2.9, contract 38: continue after a rewarded ad).

        /// <summary>The seconds of shield a revived player gets in the game (the field Shield semantics).</summary>
        public const double DefaultReviveShieldSeconds = 3.0;

        /// <summary>True when the setup flagged that player as revivable (SimSetup.Revivable).</summary>
        public bool IsRevivable(int playerIndex)
        {
            return revivable != null && playerIndex >= 0 && playerIndex < revivable.Length && revivable[playerIndex];
        }

        /// <summary>
        /// The cells recorded at that player's last elimination (its domain just before it, ascending; a copy), null when
        /// nothing is recorded (not revivable, alive, or never eliminated).
        /// </summary>
        public int[] ReviveRecordOf(int playerIndex)
        {
            if (reviveCells == null || playerIndex < 0 || playerIndex >= reviveCells.Length || reviveCells[playerIndex] == null) return null;
            return (int[])reviveCells[playerIndex].Clone();
        }

        /// <summary>
        /// True when Revive(playerIndex, ...) would bring that player back: it is revivable, eliminated, has a record, the
        /// round clock has not reached its end, at least one rival is alive, and the round is either still running or was
        /// ended by that very elimination (LastSurvivor or AllEliminated at the player's EliminatedAt). A round ended for
        /// another reason (time up, a conquest goal, a later death) cannot be re-opened.
        /// </summary>
        public bool CanRevive(int playerIndex)
        {
            if (!IsRevivable(playerIndex)) return false;
            PlayerState p = players[playerIndex];
            int[] cells = reviveCells[playerIndex];
            if (p.Alive || cells == null || cells.Length == 0) return false;
            if (Tick >= EndTick) return false;
            bool rival = false;
            for (int i = 0; i < players.Length && !rival; i++)
            {
                if (i != playerIndex && players[i].Alive) rival = true;
            }
            if (!rival) return false;
            if (!Ended) return true;
            if (Result == null) return false;
            if (Result.Reason != RoundEndReason.LastSurvivor && Result.Reason != RoundEndReason.AllEliminated) return false;
            return Result.EndTime == p.EliminatedAt;
        }

        /// <summary>
        /// Rule v2.9 (contract 38): brings an eliminated revivable player back at the current time (between two Steps).
        /// False (and nothing changes) when CanRevive is false. LastEvents then holds the events of the revive only: Revived,
        /// ShieldStarted (when shieldSeconds &gt; 0), and what the restoration did to the rivals (DomainSevered,
        /// DomainStolen + Exit, Eliminated with Cause DomainLost, a RoundEnded). The player is alive and home with no trail,
        /// spark, pocket, charge, boost or kill speed boost (SpeedMultiplier 1), its recorded domain is its own again
        /// (whoever holds those cells now loses them), its head stands on the deepest cell of that domain (the cell
        /// farthest from its edge, ties by the lowest index) with its heading unchanged, and it is shielded until the
        /// current time + shieldSeconds (the field Shield mechanism: ShieldEnded fires at that exact time). A round that
        /// the elimination had ended is re-opened. ArgumentException on a negative or non-finite shieldSeconds.
        /// </summary>
        public bool Revive(int playerIndex, double shieldSeconds)
        {
            if (!(shieldSeconds >= 0.0) || double.IsInfinity(shieldSeconds))
                throw new ArgumentException("shieldSeconds must be finite and >= 0", nameof(shieldSeconds));
            if (!CanRevive(playerIndex)) return false;
            int[] cells = reviveCells[playerIndex];
            reviveCells[playerIndex] = null;
            lastEvents.Clear();
            if (Ended)
            {
                Ended = false;
                Result = null;
            }
            resolver.Revive(playerIndex, cells, shieldSeconds, Time);
            return true;
        }

        /// <summary>Rule v2.9: revivable players exist in this round (the event engine then records their eliminations).</summary>
        internal bool ReviveTracking => revivable != null;

        /// <summary>Rule v2.9: the event engine records the domain of a revivable player at its elimination (ascending).</summary>
        internal void RecordForRevive(int playerIndex, int[] cells)
        {
            if (IsRevivable(playerIndex)) reviveCells[playerIndex] = cells;
        }

        /// <summary>Events of the last Step, in resolution order.</summary>
        public IReadOnlyList<SimEvent> LastEvents => lastEvents;

        /// <summary>Times the event loop hit MaxEventsPerTick (tests assert 0).</summary>
        public int EventCapHits { get; internal set; }

        public SimView View { get; }

        // Internal plumbing for EventResolver and RingSpawner.
        internal IController[] Controllers { get; }
        internal PlayerState[] PlayerArray => players;
        internal int HumanIndex { get; }
        internal Vec2d? ForcedRingPos { get; }
        internal Vec2d? ForcedBonusPos { get; }

        // ------------------------------------------------------------------------------------------------------------
        // Trait plumbing (docs/BIOME_TRAITS.md sections 4 and 6). Internal: traits live in this assembly.

        /// <summary>The attached behaviour traits in TraitId order (empty in classic rounds).</summary>
        internal ISimTrait[] Behaviours { get; }

        /// <summary>
        /// The largest speed factor a player's own skills can reach (PlayerSkills.MaxOwnSpeedFactor, the largest of any
        /// player; with global rules the product of the speed traits' MaxSpeedFactor, 1 without speed traits). The
        /// HeadGrace check (docs/BIOME_TRAITS.md 7.1) also counts the border ride and the Boost bonus.
        /// </summary>
        internal double MaxSpeedFactor { get; }

        /// <summary>The attached kill traits (IKillTrait) in TraitId order (empty in classic rounds and without kill traits).</summary>
        internal IKillTrait[] KillTraits { get; }

        /// <summary>The attached KillInheritance trait, else null.</summary>
        internal KillInheritanceTrait Inheritance { get; }

        /// <summary>
        /// Rule v1.6 (single domain, contract 30): KillInheritance is attached with Share &gt; 0 and
        /// Config.InheritanceBridge is not Off. Only then does the event engine keep every living player's domain one
        /// 8-connected domain (inheritance bridge and severance, closures that take their trail footprint, safety check).
        /// Rule v1.8 (contract 32): also true in every round when Config.SingleDomain is On (the default); the closures
        /// then take the band of their trail (EventResolver.LinkCapture).
        /// </summary>
        internal bool SingleDomain { get; }

        /// <summary>
        /// docs/BIOME_TRAITS.md section 7, after step b of a group: every kill trait for every kill (killer alive), in kill
        /// order then TraitId order; the events each call raises are emitted right after it.
        /// </summary>
        internal void NotifyKills(List<KillInfo> kills)
        {
            for (int k = 0; k < kills.Count; k++) NotifyKill(kills[k]);
        }

        /// <summary>Every kill trait for one kill, in TraitId order; the events each call raises are emitted right after it.</summary>
        internal void NotifyKill(KillInfo kill)
        {
            for (int t = 0; t < KillTraits.Length; t++)
            {
                traitEvents.Clear();
                KillTraits[t].OnKill(this, kill, traitEvents);
                for (int e = 0; e < traitEvents.Count; e++) Emit(traitEvents[e]);
            }
            traitEvents.Clear();
        }

        /// <summary>The ScorchedEarth trait when attached (it registers itself), else null.</summary>
        internal ScorchedEarthTrait Scorch { get; set; }

        /// <summary>Start time of the current (or last) Step: Time before the tick advanced.</summary>
        internal double TickStartTime { get; private set; }

        /// <summary>The clock of the trait hooks: the group time while a group is applied (step a hooks), else Time.</summary>
        internal double TraitTime
        {
            get => double.IsNaN(traitTime) ? Time : traitTime;
            set => traitTime = value;
        }

        /// <summary>Scorched at 'time' (ScorchedEarth): neutral and time &lt; its scorch end. False without the trait.</summary>
        internal bool IsScorchedAt(int cell, double time)
        {
            return Scorch != null && Scorch.IsScorched(cell, time);
        }

        /// <summary>Section 6 step 1: the product of the behaviours' SpeedFactor for p (1 when classic).</summary>
        internal double SpeedFactorOf(PlayerState p)
        {
            double f = 1.0;
            for (int b = 0; b < Behaviours.Length; b++) f *= Behaviours[b].SpeedFactor(this, p);
            return f;
        }

        /// <summary>Section 6 step a: lets every behaviour add cells to an unchased capture; ascending and distinct result.</summary>
        internal int[] AugmentCapture(PlayerState p, int[] cells)
        {
            captureScratch.Clear();
            captureScratch.AddRange(cells);
            for (int b = 0; b < Behaviours.Length; b++) Behaviours[b].AugmentCapture(this, p, captureScratch);
            if (captureScratch.Count == cells.Length) return cells;
            captureScratch.Sort();
            int w = 0;
            for (int r = 0; r < captureScratch.Count; r++)
            {
                if (w > 0 && captureScratch[w - 1] == captureScratch[r]) continue;
                captureScratch[w++] = captureScratch[r];
            }
            var result = new int[w];
            captureScratch.CopyTo(0, result, 0, w);
            return result;
        }

        /// <summary>After an elimination neutralized its cells (freed ascending), at group time t.</summary>
        internal void NotifyEliminated(PlayerState p, int[] freed, double t)
        {
            for (int b = 0; b < Behaviours.Length; b++) Behaviours[b].OnEliminated(this, p, freed, t);
        }

        /// <summary>Section 6 step 3 trait hook (Time = tick end), then the events they raised, in order.</summary>
        private void RunEndOfTickTraits()
        {
            traitTime = double.NaN;
            traitEvents.Clear();
            for (int b = 0; b < Behaviours.Length; b++) Behaviours[b].EndOfTick(this, traitEvents);
            for (int e = 0; e < traitEvents.Count; e++) Emit(traitEvents[e]);
            traitEvents.Clear();
        }

        /// <summary>One tick (section 6 steps 0-3); no-op when Ended.</summary>
        public void Step()
        {
            if (Ended) return;
            lastEvents.Clear();

            // Step 0. Handlers may call the Debug* hooks; everything below reads the state after them.
            BeforeTick?.Invoke(this);
            if (Ended) return;

            long k = Tick;
            double t0 = Time;
            TickStartTime = t0;
            if (startEffectsPending) RaiseStartEffects(t0);
            double uEnd = 1.0;
            bool lastTick = k >= EndTick - 1;
            if (lastTick)
            {
                double x = Config.RoundDuration * Config.TickRate - k;
                uEnd = (x > 1.0 - 1e-9) ? 1.0 : x;
            }

            // Steps 1 and 2.
            resolver.BeginTick(t0, uEnd, lastTick);
            double uStop = resolver.RunEventLoop();

            // Step 3 (uStop = uEnd unless the round ended inside the tick, then the state freezes at that instant).
            resolver.EndTick(uStop);
            Tick = k + 1;
            if (!Ended)
            {
                // Trait hook of step 3: after the trail appends, positions and sparks, before the ring spawner.
                if (Behaviours.Length > 0)
                {
                    RunEndOfTickTraits();
                    // Rule v1.7: a trait that grew a domain outside an event group (Propagation) can meet the goal too.
                    if (!Ended && ConquestReached()) EndRound(RoundEndReason.Conquest, Time);
                }
                if (Ended) return;
                ringSpawner.Run(this);
                if (Config.BonusesEnabled) bonusSpawner.Run(this);
                else if (hasStartBoost) BonusSpawner.EndBoosts(this);   // rule v2.6: a start boost ends without the bonuses too
                else if (Config.Slalom != null && Config.Slalom.HasTurbos) BonusSpawner.EndBoosts(this);   // rule v2.15: a turbo ends too
                // Rule v2.6 (bonus level): the collectible sweep, after the spawners (only with collectibles).
                if (collectibleField != null)
                {
                    collectibleField.Run(this, t0, uStop);
                    // Rule v2.11 (bonus loop level): the items lying on a player's domain, only when the grid changed.
                    if (Config.CollectByDomain) collectibleField.RunDomain(this);
                }
                if (Tick >= EndTick && !Ended)
                {
                    // Defensive: TimeUp is a candidate of the last tick, so the round has ended by now.
                    EndRound(RoundEndReason.TimeUp, Config.RoundDuration);
                }
            }
        }

        /// <summary>R20: owned cells / arena (non-void) cells * 100 (current ownership; 0 for an eliminated player).</summary>
        public double AreaPercent(int playerIndex)
        {
            CheckPlayer(playerIndex);
            int arena = Grid.ArenaCellCount;
            return arena > 0 ? 100.0 * Grid.CountOf(players[playerIndex].Id) / arena : 0.0;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Conquest goal (rule v1.7, contract 31; geometry and threshold in Conquest.cs).

        private bool[] conquestMask;
        private int conquestCells = -1;

        /// <summary>
        /// Arena cells some player can own by capture (Conquest.ConquerableMask, seeded with the players' positions): the
        /// denominator of the conquest percentage. Built on first use and cached (the reachable pieces never change).
        /// </summary>
        public int ConquestCellCount
        {
            get
            {
                EnsureConquestMask();
                return conquestCells;
            }
        }

        /// <summary>True when the cell (index j * Size + i) is conquerable.</summary>
        public bool IsConquerable(int cell)
        {
            EnsureConquestMask();
            return (uint)cell < (uint)conquestMask.Length && conquestMask[cell];
        }

        /// <summary>Owned cells that meet the goal: Conquest.TargetCells(ConquestCellCount, Config.ConquestShare).</summary>
        public int ConquestTargetCells => Conquest.TargetCells(ConquestCellCount, Config.ConquestShare);

        /// <summary>The conquest percentage of a player (current ownership, 0 for an eliminated player): what the HUD shows.</summary>
        public double ConquestPercent(int playerIndex)
        {
            CheckPlayer(playerIndex);
            return Conquest.Percent(Grid.CountOf(players[playerIndex].Id), ConquestCellCount);
        }

        /// <summary>The conquest percentage of a cell count (FinalCells of a result, an eliminated player's last domain).</summary>
        public double ConquestPercentOf(int cells) => Conquest.Percent(cells, ConquestCellCount);

        /// <summary>
        /// Rule v1.7: true when a living player owns ConquestTargetCells. The mask is built only once a player owns
        /// ConquestLazyFloor x the goal share of the arena cells (every shipped level has at least that share of conquerable
        /// cells), so rounds far from the goal never pay for it.
        /// </summary>
        internal bool ConquestReached()
        {
            double share = Config.ConquestShare;
            if (!(share > 0.0)) return false;
            int best = 0;
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i].Alive) best = Math.Max(best, Grid.CountOf(players[i].Id));
            }
            if (best <= 0) return false;
            if (conquestMask == null)
            {
                double floor = Conquest.LazyFloor * (Math.Min(1.0, share) - Conquest.DisplaySlack) * Grid.ArenaCellCount;
                if (best < floor) return false;
            }
            return best >= ConquestTargetCells;
        }

        private void EnsureConquestMask()
        {
            if (conquestMask != null) return;
            var seeds = new Vec2d[players.Length];
            for (int i = 0; i < players.Length; i++) seeds[i] = players[i].Pos;
            conquestMask = Conquest.ConquerableMask(Arena, Grid, seeds, out conquestCells);
        }

        /// <summary>
        /// R19 competition rank. Eliminated: 1 + players alive after its event group (final once its Step returned).
        /// Alive: Result.Ranks once Ended, else 1 + alive players with strictly more cells (provisional).
        /// </summary>
        public int RankOf(int playerIndex)
        {
            CheckPlayer(playerIndex);
            if (Ended && Result != null) return Result.Ranks[playerIndex];
            PlayerState p = players[playerIndex];
            if (!p.Alive) return EliminatedRank[playerIndex];
            int mine = Grid.CountOf(p.Id);
            int rank = 1;
            for (int i = 0; i < players.Length; i++)
            {
                if (i != playerIndex && players[i].Alive && Grid.CountOf(players[i].Id) > mine) rank++;
            }
            return rank;
        }

        /// <summary>
        /// FNV-1a (64 bit) over Tick, grid cells, and per player: position rounded to 1e-9, Cell, flags (Alive, Home,
        /// Charged), heading rounded to 1e-9, trail points rounded to 1e-9, spark S rounded to 1e-9, pocket count;
        /// then the ring position. Only when at least one trait is enabled (classic hash unchanged): the trait key, then
        /// the scorch state (end time rounded to 1e-9 and cell count of every scorch still running). Only when a kill
        /// trait is attached (docs/BIOME_TRAITS.md 7.1, so the D-1 trait sets keep their hashes): per player the
        /// SpeedMultiplier, ExitWasCut, ShieldEnd and Spark.Speed (rounded to 1e-9). Only with PerPlayerSkills (rule v2.1,
        /// so every round with global rules keeps its hash): the skills of each player (rule v2.8 appends the spark and away
        /// speed factors). Rule v2.6, appended last and only when
        /// present: the start effects (given seconds, BoostEnd and ShieldEnd per player), then the collectibles (count, and
        /// per item kind, position, taken flag, TakenAt and TakenBy).
        /// </summary>
        public ulong StateHash()
        {
            ulong h = 14695981039346656037UL;
            h = HashLong(h, Tick);
            byte[] cells = Grid.Cells;
            for (int c = 0; c < cells.Length; c++) h = HashByte(h, cells[c]);
            for (int i = 0; i < players.Length; i++)
            {
                PlayerState p = players[i];
                h = HashVec(h, p.Pos);
                h = HashLong(h, p.Cell);
                h = HashByte(h, (byte)((p.Alive ? 1 : 0) | (p.Home ? 2 : 0) | (p.Charged ? 4 : 0) | (p.Spark != null ? 8 : 0)));
                h = HashLong(h, Round9(p.Heading));
                IReadOnlyList<Vec2d> pts = p.Trail.Points;
                int count = p.Trail.Count;
                h = HashLong(h, count);
                for (int k = 0; k < count; k++) h = HashVec(h, pts[k]);
                if (p.Spark != null) h = HashLong(h, Round9(p.Spark.S));
                h = HashLong(h, p.Pocket.Count);
            }
            if (Ring != null) h = HashVec(h, Ring.Pos);
            if (Config.BonusesEnabled)
            {
                // Rule v2.0 (contract 35): the bonus state, only when a bonus is enabled (disabled keeps every hash).
                for (int b = 0; b < bonuses.Length; b++)
                {
                    // Rule v2.5: the Bomb slot is hashed only when the Bomb is enabled (every earlier hash keeps its value).
                    if (b == (int)BonusType.Bomb && !Config.BombBonus.Enabled) continue;
                    h = HashByte(h, (byte)(bonuses[b] != null ? 1 : 0));
                    if (bonuses[b] != null)
                    {
                        h = HashVec(h, bonuses[b].Pos);
                        h = HashLong(h, Round9(bonuses[b].ExpireTime));
                    }
                    else
                    {
                        h = HashLong(h, Round9(nextBonusTime[b]));
                    }
                }
                for (int i = 0; i < players.Length; i++)
                {
                    h = HashLong(h, Round9(players[i].BoostEnd));
                    h = HashLong(h, Round9(players[i].ShieldEnd));
                }
            }
            if (Config.BorderRide == BorderRideRule.On)
            {
                // Rule v1.9 (contract 33): the ride state, only when the rule is on (Off keeps every hash).
                for (int i = 0; i < players.Length; i++)
                {
                    PlayerState p = players[i];
                    h = HashByte(h, (byte)((p.BorderRiding ? 1 : 0) | (p.BorderRideSign > 0 ? 2 : 0) | (p.BorderRideSign < 0 ? 4 : 0)));
                    h = HashLong(h, Round9(p.BorderContactStart));
                }
            }
            if (traitsActive)
            {
                h = HashLong(h, traitKey.Length);
                for (int c = 0; c < traitKey.Length; c++) h = HashLong(h, traitKey[c]);
                if (Scorch != null)
                {
                    Scorch.CopyActive(Time, scorchScratch);
                    h = HashLong(h, scorchScratch.Count);
                    for (int k = 0; k < scorchScratch.Count; k++)
                    {
                        h = HashLong(h, Round9(scorchScratch[k].Until));
                        h = HashLong(h, scorchScratch[k].Count);
                    }
                }
                if (KillTraits.Length > 0)
                {
                    for (int i = 0; i < players.Length; i++)
                    {
                        PlayerState p = players[i];
                        h = HashLong(h, Round9(p.SpeedMultiplier));
                        h = HashByte(h, (byte)(p.ExitWasCut ? 1 : 0));
                        h = HashLong(h, Round9(p.ShieldEnd));
                        if (p.Spark != null) h = HashLong(h, Round9(p.Spark.Speed));
                    }
                }
            }
            if (PerPlayerSkills)
            {
                // Rule v2.1: the skills of each player are rules of the round, like the trait key. Only when the caller
                // supplied them (global rules keep every hash). The state they drive is hashed above: the summary of the
                // skills turns on the trait, kill trait and bonus sections.
                for (int i = 0; i < players.Length; i++)
                {
                    PlayerSkills s = Config.Skills[i];
                    h = HashLong(h, Round9(s.HomeSpeedFactor));
                    h = HashLong(h, Round9(s.ContactScale));
                    h = HashLong(h, Round9(s.CoalescenceMaxHoleArea));
                    h = HashLong(h, Round9(s.PropagationInterval));
                    h = HashLong(h, s.PropagationRings);
                    h = HashLong(h, Round9(s.InheritanceShare));
                    h = HashLong(h, Round9(s.KillSpeedBoostPerKill));
                    h = HashLong(h, Round9(s.KillSpeedBoostCap));
                    h = HashLong(h, Round9(s.KillShieldDuration));
                    h = HashByte(h, (byte)((s.SelfCross ? 1 : 0) | (s.Lasso ? 2 : 0)));
                    h = HashLong(h, Round9(s.BoostDuration));
                    h = HashLong(h, Round9(s.BoostSpawnInterval));
                    h = HashLong(h, Round9(s.ShieldDuration));
                    h = HashLong(h, Round9(s.ShieldSpawnInterval));
                    // Rule v2.8: the spark and away speed skills (only rounds with per-player skills hash them).
                    h = HashLong(h, Round9(s.SparkSpeedFactor));
                    h = HashLong(h, Round9(s.AwaySpeedFactor));
                }
            }
            if (hasStartEffects)
            {
                // Rule v2.6 (3c): only when the setup gave a start effect (every other round keeps its hash): the given
                // seconds (rules of the round) and the boost and shield ends of each player.
                for (int i = 0; i < players.Length; i++)
                {
                    h = HashLong(h, Round9(startBoost[i]));
                    h = HashLong(h, Round9(startShield[i]));
                    h = HashLong(h, Round9(players[i].BoostEnd));
                    h = HashLong(h, Round9(players[i].ShieldEnd));
                }
            }
            if (reviveCells != null)
            {
                // Rule v2.9 (contract 38): only when a revive record exists (a round without one keeps its hash): the player
                // index, the cell count and every recorded cell.
                for (int i = 0; i < reviveCells.Length; i++)
                {
                    int[] record = reviveCells[i];
                    if (record == null) continue;
                    h = HashLong(h, i);
                    h = HashLong(h, record.Length);
                    for (int k = 0; k < record.Length; k++) h = HashLong(h, record[k]);
                }
            }
            if (collectibleField != null)
            {
                // Rule v2.6 (3b): only when the round has collectibles: the count, then per item its kind, position, taken
                // flag, pickup time (rounded to 1e-9) and picker.
                h = HashLong(h, collectibleField.Count);
                for (int k = 0; k < collectibleField.Count; k++)
                {
                    Collectible c = collectibleField[k];
                    h = HashByte(h, (byte)c.Kind);
                    h = HashVec(h, c.Pos);
                    h = HashByte(h, (byte)(c.Taken ? 1 : 0));
                    if (c.Taken)
                    {
                        h = HashLong(h, Round9(c.TakenAt));
                        h = HashLong(h, c.TakenBy);
                    }
                }
            }
            return h;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Test and probe hooks (test-only). They do not raise events.

        /// <summary>
        /// Contract 10.0 item 4: the player becomes trailing with this trail (at least 2 points). Heading =
        /// DesiredHeading = direction of the last segment, Pos = PrevPos = last point, Cell = TryCellOf(head) (throws
        /// InvalidOperationException if that cell is owned by the player), Home = false. Any spark and pocket are cleared
        /// (and ExitWasCut: this is a new exit). SpeedMultiplier and the shield are kept.
        /// </summary>
        public void DebugSetTrail(int player, IReadOnlyList<Vec2d> points)
        {
            CheckPlayer(player);
            if (points == null || points.Count < 2) throw new ArgumentException("a trail needs at least 2 points", nameof(points));
            PlayerState p = players[player];
            if (!p.Alive) throw new InvalidOperationException("player " + player + " is eliminated");
            Vec2d head = points[points.Count - 1];
            if (!Grid.TryCellOf(head, out int ci, out int cj)) throw new ArgumentException("trail head outside the grid", nameof(points));
            int cell = Grid.Index(ci, cj);
            if (Grid.Cells[cell] == p.Id)
                throw new InvalidOperationException("DebugSetTrail: the head cell of player " + player + " is its own domain");

            p.Trail.Start(points[0]);
            for (int k = 1; k < points.Count; k++) p.Trail.Append(points[k]);
            Vec2d dir = head - points[points.Count - 2];
            double heading = dir.LengthSq > 0.0 ? dir.Angle() : p.Heading;
            p.Heading = heading;
            p.DesiredHeading = heading;
            p.Pos = head;
            p.PrevPos = head;
            p.Cell = cell;
            p.Home = false;
            p.Spark = null;
            p.ExitWasCut = false;
            p.Pocket.Clear();
        }

        /// <summary>
        /// Spawns a spark now on the victim's trail as if cut: Spark { SCut = sCut, TimeCut = Time, Attacker, S = PrevS =
        /// sCut, Speed = Config.SparkSpeedOf(victim.SpeedMultiplier) }, ExitWasCut = true, attacker CutsMade++ (attacker may
        /// be -1: nobody is credited). No-op if the victim already has a spark, is home, is eliminated or is shielded
        /// (KillShield). sCut &gt;= L gives a catch at the next tick start. A forced cut has no contact geometry (no head
        /// touched the trail): under rule v1.6 (contract 30) a kill by such a spark never makes an inheritance bridge, so
        /// inherited domain that does not touch the killer's domain is severed.
        /// </summary>
        public void DebugForceCut(int victim, double sCut, int attacker)
        {
            CheckPlayer(victim);
            PlayerState v = players[victim];
            if (v.Spark != null || !v.Alive || v.Home || v.Shielded) return;
            v.Spark = new Spark
            {
                SCut = sCut, TimeCut = Time, Attacker = attacker, S = sCut, PrevS = sCut, Speed = ForcedSparkSpeed(v),
                ExitWasCutBefore = v.ExitWasCut,
            };
            v.ExitWasCut = true;
            if (attacker >= 0 && attacker < players.Length) players[attacker].CutsMade++;
        }

        /// <summary>
        /// The speed of a forced spark: SparkSpeedAt (global rules: Config.SparkSpeedOf, as before). Rule v2.8: a forced cut
        /// always spawns a spark, so a player without the spark skill gets the round's Config.SparkSpeedOf.
        /// </summary>
        private double ForcedSparkSpeed(PlayerState v)
        {
            double speed = SparkSpeedAt(v, Time);
            return speed > 0.0 ? speed : Config.SparkSpeedOf(SpeedMultiplierAt(v, Time));
        }

        public void DebugSetCharged(int player, bool charged)
        {
            CheckPlayer(player);
            players[player].Charged = charged;
        }

        /// <summary>Places (or moves) the ring at pos now, SpawnTime = Time.</summary>
        public void DebugPlaceRing(Vec2d pos)
        {
            Ring = new Ring { Pos = pos, SpawnTime = Time };
        }

        /// <summary>Places (or moves) the bonus of that type now (tests): SpawnTime = Time, ExpireTime = Time + BonusLifetime.</summary>
        public void DebugPlaceBonus(BonusType type, Vec2d pos)
        {
            bonuses[(int)type] = new Bonus { Type = type, Pos = pos, SpawnTime = Time, ExpireTime = Time + Config.BonusLifetime };
        }

        // ------------------------------------------------------------------------------------------------------------
        // Internal helpers.

        internal void Emit(SimEvent e)
        {
            lastEvents.Add(e);
            EventRaised?.Invoke(e);
        }

        /// <summary>R19 round end at group time t: final ranks, FinalCells of the alive players, RoundEnded.</summary>
        internal void EndRound(RoundEndReason reason, double t)
        {
            if (Ended) return;
            int n = players.Length;
            var result = new RoundResult
            {
                Reason = reason,
                EndTime = reason == RoundEndReason.TimeUp ? Config.RoundDuration : t,
                Ranks = new int[n],
                FinalCells = new int[n],
                FinalAreaPercent = new double[n],
                Winners = new List<int>(),
            };
            for (int i = 0; i < n; i++)
            {
                PlayerState p = players[i];
                if (p.Alive)
                {
                    p.FinalCells = Grid.CountOf(p.Id);
                    int rank = 1;
                    for (int j = 0; j < n; j++)
                    {
                        if (j != i && players[j].Alive && Grid.CountOf(players[j].Id) > p.FinalCells) rank++;
                    }
                    result.Ranks[i] = rank;
                }
                else
                {
                    result.Ranks[i] = EliminatedRank[i];
                }
            }
            int arena = Grid.ArenaCellCount;
            for (int i = 0; i < n; i++)
            {
                result.FinalCells[i] = players[i].FinalCells;
                result.FinalAreaPercent[i] = arena > 0 ? 100.0 * players[i].FinalCells / arena : 0.0;
                if (result.Ranks[i] == 1) result.Winners.Add(i);
            }
            Result = result;
            Ended = true;
            Emit(new SimEvent { Type = SimEventType.RoundEnded, Time = t });
        }

        /// <summary>
        /// Rule v2.6 (3c): the started events of the start effects, once, in the first Step before the motion (t = 0): per
        /// player in index order, BoostStarted (Value = the end) then ShieldStarted (Other = -1, Point = the head, Value =
        /// the end). An effect a BeforeTick hook already removed raises nothing.
        /// </summary>
        private void RaiseStartEffects(double t)
        {
            startEffectsPending = false;
            for (int i = 0; i < players.Length; i++)
            {
                PlayerState p = players[i];
                if (!p.Alive) continue;
                if (startBoost[i] > 0.0 && p.Boosted)
                    Emit(new SimEvent { Type = SimEventType.BoostStarted, Time = t, Player = i, Value = p.BoostEnd });
                if (startShield[i] > 0.0 && p.Shielded)
                    Emit(new SimEvent { Type = SimEventType.ShieldStarted, Time = t, Player = i, Other = -1, Point = p.Pos, Value = p.ShieldEnd });
            }
        }

        /// <summary>
        /// Rule v2.6: a start effect array as n entries (missing entries of a shorter array are 0, extra entries ignored).
        /// any = at least one entry &gt; 0. ArgumentException on a negative, NaN or infinite entry.
        /// </summary>
        private static double[] ReadStartSeconds(double[] given, int n, string name, out bool any)
        {
            any = false;
            var seconds = new double[n];
            if (given == null) return seconds;
            for (int i = 0; i < given.Length; i++)
            {
                double s = given[i];
                if (!(s >= 0.0) || double.IsInfinity(s))
                    throw new ArgumentException("SimSetup." + name + "[" + i + "] must be finite and >= 0", "setup");
                if (i >= n) continue;
                seconds[i] = s;
                if (s > 0.0) any = true;
            }
            return seconds;
        }

        private static Vec2d DefaultStart(int i, double d)
        {
            // R2 / Tuning.StartDiscOffset: (-d,-d), (d,-d), (d,d), (-d,d) for players 0..3.
            switch (i)
            {
                case 0: return new Vec2d(-d, -d);
                case 1: return new Vec2d(d, -d);
                case 2: return new Vec2d(d, d);
                default: return new Vec2d(-d, d);
            }
        }

        private void CheckPlayer(int index)
        {
            if ((uint)index >= (uint)players.Length)
                throw new ArgumentOutOfRangeException(nameof(index), index, "player index outside [0, PlayerCount)");
        }

        private static long Round9(double v)
        {
            if (double.IsNaN(v)) return long.MinValue;
            double r = Math.Round(v * 1e9);
            if (r >= 9.2e18) return long.MaxValue;
            if (r <= -9.2e18) return long.MinValue + 1;
            return (long)r;
        }

        private static ulong HashVec(ulong h, Vec2d v)
        {
            h = HashLong(h, Round9(v.X));
            return HashLong(h, Round9(v.Y));
        }

        private static ulong HashLong(ulong h, long v)
        {
            ulong u = unchecked((ulong)v);
            for (int b = 0; b < 8; b++)
            {
                h = HashByte(h, (byte)(u & 0xFF));
                u >>= 8;
            }
            return h;
        }

        private static ulong HashByte(ulong h, byte b)
        {
            unchecked
            {
                h ^= b;
                h *= 1099511628211UL;
            }
            return h;
        }
    }
}
