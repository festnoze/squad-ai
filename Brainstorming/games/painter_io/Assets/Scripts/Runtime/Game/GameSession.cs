// Owned by BI since wave B-2 (written by B0a). Contract 11.2 (GameSession, round and attract factories) and 23.3 (bot seeds, lineups, Exit/Return
// debounce helpers). Also holds LaunchArgs, the command-line reader shared by GameDirector, DevShot and the probe.
// Wave D-2 (traits-infra, docs/BIOME_TRAITS.md section 5): LaunchArgs reads -classic, -traits "<key>" and -trait <Id>=0|1.
// Rule v2.0 (contract 35, docs/powers_api.md): the biome holds no power. CreateRound / CreateAttract take every power from
// PowerSettings.Resolve() (the saved settings plus the command line), whatever the biome; the attract match restarts itself
// when its powers change (RefreshAttractTraits); the bot difficulty comes from PowerSettings.BotDifficulty.
// Rule v2.1 (docs/skills/SKILLS_CONTRACT.md): with the skill tree on (PowerSettings.TreeActive) CreateRound, RoundConfig and
// the attract match give each participant its own skills (SimConfig.Skills: the human's purchases, a seeded draw for each
// bot, the human's field bonuses shared by everyone; TreeSkills). SkillsOf is what the runtime reads to show or decide something for ONE player; CharacterBiome is
// the biome whose character a player shows (the "biome mix" option).
// Rule v2.6 (docs/BONUS_LEVEL_PLAN.md): IsBonusLevel / BonusLevelIndex mark a bonus level session (BonusLevelSession.Create);
// CreateRound gives a COUNTRY round the human's bonus level stock as start effects (StartBoostSeconds, StartShieldSeconds).
// Rule v2.7 (plan section 9): the stock is bought with bonus coins (packs, caps BonusLevelRules.BoostStockCap / ShieldStockCap);
// CreateRound reads it the same way.
using System;
using System.Collections.Generic;
using System.Globalization;
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    /// <summary>
    /// One running Simulation with its runner, its human input and its event forwarding. Events of a Step are forwarded
    /// AFTER Sim.Step returns, in resolution order, during Runner.Advance; each subscriber runs in its own try/catch.
    /// </summary>
    public sealed class GameSession
    {
        /// <summary>23.3 debounce: an exit shorter than this whose Return has no cells is presentation noise.</summary>
        public const double FlickerSeconds = 0.25;

        /// <summary>23.3: the pearl detach starts when the trail is longer than this (or the exit lasted FlickerSeconds).</summary>
        public const double DetachTrailLength = 0.35;

        /// <summary>Real seconds an ended attract round stays on screen before the next one starts.</summary>
        public const float AttractRestartDelay = 2.0f;

        private readonly IController[] controllers;
        private readonly SimConfig config;
        private readonly SimSetup setup;
        private readonly HashSet<Delegate> loggedSubscribers = new HashSet<Delegate>();
        private double[] exitStart;
        private double[] lastExitDuration;
        private bool closed;
        private float endedFor;
        private int attractRound;
        private string skillsKey;
        private ulong simSeed;
        private int[] characterDraw;

        public GameSession(SimConfig config, SimSetup setup, IController[] controllers, bool isAttract)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (controllers == null) throw new ArgumentNullException(nameof(controllers));
            this.config = config.Clone();
            skillsKey = SkillsKeyOf(config.Skills);   // read before the Simulation fills its own config
            simSeed = config.Seed;
            this.setup = setup;
            this.controllers = (IController[])controllers.Clone();
            IsAttract = isAttract;
            Sim = new Simulation(this.config, this.controllers, setup);
            int human = setup != null ? setup.HumanIndex : 0;
            HumanIndex = isAttract || human < 0 || human >= Sim.Players.Count ? -1 : human;
            HumanController = HumanIndex >= 0 ? this.controllers[HumanIndex] as ExternalController : null;
            AwaitingStart = false;
            BindRunner(new SimRunner(Sim));
        }

        public Simulation Sim { get; private set; }
        public bool IsAttract { get; }

        /// <summary>-1 in attract.</summary>
        public int HumanIndex { get; }

        /// <summary>The human's ExternalController; null in attract (and in scripted sessions whose human is scripted).</summary>
        public ExternalController HumanController { get; }

        public SimRunner Runner { get; private set; }

        /// <summary>True for rounds started by StartRound: their results update SaveData stats. False for attract,
        /// probe, DevShot and test sessions.</summary>
        public bool CountsForStats { get; set; }

        /// <summary>Rule v2.6 (docs/BONUS_LEVEL_PLAN.md 3a): true for a bonus level session (BonusLevelSession.Create).</summary>
        public bool IsBonusLevel { get; internal set; }

        /// <summary>Rule v2.6: the level index of a bonus level session (the seed of its coin field); 0 otherwise.</summary>
        public int BonusLevelIndex { get; internal set; }

        /// <summary>Rule v2.11: the game a bonus level session plays (BonusLevelSession.Create); Field for any other session.</summary>
        public BonusLevelMode BonusMode { get; internal set; }

        /// <summary>Rule v2.11: how a bonus level is shown (camera, ground, walls); null = the open field of rule v2.7.</summary>
        public BonusLevelView LevelView { get; internal set; }

        /// <summary>
        /// Rule v2.15 (docs/BONUS_LEVELS_V3.md): coins of a bonus level that are not items of the field (the treasure
        /// chest of the maze, a piggy bank that bursts, a time bonus). BonusExtraCoins is what the human won so far (the
        /// level's own code adds to it), BonusExtraCoinsPossible the most the level can pay that way.
        /// BonusLevelSession.HaulOf adds both to the haul. Never negative.
        /// </summary>
        public int BonusExtraCoins { get; private set; }
        public int BonusExtraCoinsPossible { get; internal set; }

        /// <summary>Adds coins to BonusExtraCoins (a negative amount is ignored); returns the new total.</summary>
        public int AddBonusExtraCoins(int coins)
        {
            if (coins > 0) BonusExtraCoins += coins;
            return BonusExtraCoins;
        }

        /// <summary>
        /// Rule v2.6 (2.6, 3c): the Boost stock (rule v2.7: bought with bonus coins) attached to this country round by CreateRound (whole
        /// seconds, given to the human through SimSetup.StartBoostSeconds, active from sim time 0); 0 when none. CreateRound
        /// does NOT consume the stock: GameDirector does at the first Begin of the round.
        /// </summary>
        public int StartBoostSeconds { get; internal set; }

        /// <summary>Rule v2.6: the Shield stock attached to this country round (whole seconds, SimSetup.StartShieldSeconds); 0 when none.</summary>
        public int StartShieldSeconds { get; internal set; }

        /// <summary>
        /// Contract 25.1: a biome forced for this session (probe, tests, DemoScenario.CreateSession(out m, biome)); null
        /// follows the -biome command line, else SaveData.Biome. GameDirector applies it when the session starts.
        /// </summary>
        public BiomeId? Biome { get; set; }

        /// <summary>Forwarded after each Sim.Step returns, in resolution order, during Runner.Advance (per-subscriber try/catch).</summary>
        public event Action<SimEvent> EventRaised;

        /// <summary>Raised when an attract session replaced its ended Simulation by a new one (views rebind).</summary>
        public event Action<GameSession> Restarted;

        /// <summary>Interpolation factor between PrevPos and Pos for rendering.</summary>
        public float Alpha => Runner.Alpha;

        /// <summary>Lerp(PrevPos, Pos, Alpha) in Unity units.</summary>
        public Vector2 RenderPos(int player)
        {
            PlayerState p = Sim.Players[player];
            double a = Runner.Alpha;
            return new Vector2((float)(p.PrevPos.X + (p.Pos.X - p.PrevPos.X) * a),
                               (float)(p.PrevPos.Y + (p.Pos.Y - p.PrevPos.Y) * a));
        }

        /// <summary>Lerp(Spark.PrevS, Spark.S, Alpha), same Alpha as RenderPos; NaN when the player has no spark.</summary>
        public double RenderSparkS(int player)
        {
            Spark s = Sim.Players[player].Spark;
            if (s == null) return double.NaN;
            return s.PrevS + (s.S - s.PrevS) * Runner.Alpha;
        }

        public bool HumanAlive => HumanIndex >= 0 && Sim.Players[HumanIndex].Alive;

        /// <summary>Wave D-2: the trait set of the running simulation (Sim.Config.Traits; classic = no trait).</summary>
        public RuleTraits Traits => Sim.Config.Traits ?? RuleTraits.Classic;

        /// <summary>
        /// Wave D-2, rule v2.0: a change of the powers applies to the attract match immediately: an attract session whose
        /// config differs from PowerSettings.Resolve() (traits, lasso, bonuses, border ride, ...) replaces its simulation now
        /// (like the restart after a round end: Restarted is raised). Returns true when it restarted. No-op for other sessions.
        /// </summary>
        public bool RefreshAttractTraits()
        {
            if (!IsAttract || closed) return false;
            ResolvedPowers powers = PowerSettings.Resolve();
            // Rule v2.1: the tree mode and the skills it gives are compared too: the same seed is drawn again with the
            // current state of the human's tree (the bots' budget base and the shared field bonuses) and the match
            // restarts only when what its players would get differs.
            PlayerSkills[] wanted = powers.TreeMode ? TreeSkills(simSeed, Sim.Players.Count, -1) : null;
            if (wanted != null) powers.CapSpeedFor(wanted);   // as ApplyPowers does, so the border ride factor compares equal
            if (SkillsKeyOf(wanted) == skillsKey && powers.Matches(Sim.Config)) return false;
            RestartAttract();
            return true;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Rule v2.1: per-participant skills and characters.

        /// <summary>
        /// Null when this session's simulation was built with the round's global rules (the page's switches, a scripted or
        /// test config); else the text of every participant's skills ("P0: ... | P1: ..."), for logs and for
        /// RefreshAttractTraits.
        /// </summary>
        public string SkillsKey => skillsKey;

        /// <summary>The skills of that player in the running simulation (never null). See the static SkillsOf.</summary>
        public PlayerSkills SkillsOf(int player) => SkillsOf(Sim, player);

        /// <summary>
        /// The biome whose CHARACTER that player shows (the portrait drawn by PearlView): the round's biome
        /// (BiomeTheme.Current) for the human and whenever the "biome mix" option (SkillProgress.BiomeMixOn) is off; with
        /// the option on, each bot gets a biome drawn from the round seed, stable for the whole simulation, the bots
        /// sharing a shuffle of the BiomeTheme.Count biomes (five since 2026-12-03, decision D6) so that up to that many of
        /// them all differ (a round has at most four players, so the bots always differ). The bot's DOMAIN follows the same
        /// biome (BiomeMixRenderer draws it with that biome's composite and palette); the ground around it, the frame of
        /// the arena, the trails outside a domain, the effects and the sounds stay the round's biome.
        /// </summary>
        public BiomeId CharacterBiome(int playerIndex)
        {
            BiomeId round = BiomeTheme.Current.Id;
            if (playerIndex == HumanIndex || !SkillProgress.BiomeMixOn) return round;
            int[] draw = characterDraw;
            if (draw == null || playerIndex < 0 || playerIndex >= draw.Length) return round;
            return BiomeTheme.Clamp(draw[playerIndex]);
        }

        /// <summary>
        /// The character biome draw of a simulation: one BiomeId (as int) per player index. The players other than the
        /// human take, in index order, the entries of a shuffle of the BiomeTheme.Count biomes seeded by the round seed
        /// (a bot past the last entry starts the shuffle again). The human's entry is not used (CharacterBiome answers the
        /// round's biome). The shuffle length follows BiomeTheme.Count, so the draw of a given seed changed when the
        /// biome count went from three to five (view only: the simulation hash does not depend on it).
        /// </summary>
        public static int[] CharacterDraw(ulong roundSeed, int playerCount, int humanIndex)
        {
            var draw = new int[Math.Max(0, playerCount)];
            var order = new int[BiomeTheme.Count];
            for (int k = 0; k < order.Length; k++) order[k] = k;
            ulong seed;
            unchecked
            {
                seed = roundSeed * 2862933555777941757UL + 0xB10E5UL;
            }
            var rng = new Rng(seed);
            for (int k = order.Length - 1; k > 0; k--)
            {
                int j = rng.NextInt(k + 1);
                int swap = order[k];
                order[k] = order[j];
                order[j] = swap;
            }
            int bot = 0;
            for (int i = 0; i < draw.Length; i++)
            {
                if (i == humanIndex) continue;
                draw[i] = order[bot % order.Length];
                bot++;
            }
            return draw;
        }

        private static SimConfig fallbackConfig;
        private static PlayerSkills fallbackSkills;

        /// <summary>
        /// The skills of that player in a running simulation: Simulation.Config.Skills[player] (the contract: always
        /// filled, from the caller's array or with the round's global values). Never null: when the entry is missing
        /// (index out of range) the round's global values answer (PlayerSkills.FromGlobal). Do not mutate the result.
        /// </summary>
        public static PlayerSkills SkillsOf(Simulation sim, int player)
        {
            if (sim == null) return NoSkills;
            SimConfig c = sim.Config;
            PlayerSkills s = c.SkillsOf(player);
            if (s != null) return s;
            if (!ReferenceEquals(fallbackConfig, c) || fallbackSkills == null)
            {
                fallbackConfig = c;
                fallbackSkills = PlayerSkills.FromGlobal(c);
            }
            return fallbackSkills;
        }

        private static readonly PlayerSkills NoSkills = PlayerSkills.None;

        /// <summary>
        /// The skills of a round played with the skill tree, by player index: the human's purchases
        /// (SkillProgress.HumanSkills) at humanIndex (-1: none, the attract match, where every player is a bot), and for
        /// every other player the bot draw of that round seed and index (BotSkillDraw.Skills with the budget base
        /// SkillProgress.BotCredits). The field bonuses are SHARED: a bot never draws them and every bot carries the
        /// human's bonus values (SkillTree.CopyShared: Boost, Shield and, rule v2.5, Bomb), so a bonus the human owns is on
        /// the field for everyone, with the same spawn interval and duration or radius (also in the attract match, which
        /// takes the saved human's bonuses).
        /// Bot difficulty (docs/BOT_AI_V2.md section 16): in a REAL round (humanIndex 0 or more) the share of the budget
        /// base each bot may spend follows the round's difficulty (RoundDifficulty: 25 to 45 percent at 0, 80 to 100
        /// percent at 1; BotSkillDraw.Skills with a difficulty). The attract match (humanIndex -1) keeps the plain 60 to
        /// 100 percent draw: the campaign difficulty never applies to it.
        /// </summary>
        public static PlayerSkills[] TreeSkills(ulong roundSeed, int playerCount, int humanIndex)
        {
            var skills = new PlayerSkills[Math.Max(0, playerCount)];
            PlayerSkills human = SkillProgress.HumanSkills();
            int credits = SkillProgress.BotCredits;
            bool realRound = humanIndex >= 0;
            double difficulty = realRound ? RoundDifficulty(null) : 0.0;
            for (int i = 0; i < skills.Length; i++)
            {
                if (i == humanIndex) skills[i] = human;
                else if (realRound) skills[i] = BotSkillDraw.Skills(roundSeed, i, credits, human, difficulty);
                else skills[i] = BotSkillDraw.Skills(roundSeed, i, credits, human);
            }
            return skills;
        }

        /// <summary>
        /// Puts the saved powers into the config (PowerSettings.Resolve().ApplyTo) and, with the skill tree on, makes it a
        /// tree round for playerCount players (humanIndex -1: every player is a bot): SimConfig.Skills = TreeSkills(
        /// config.Seed, ...), no skill trait and no Inertia, LassoMode.PerExit, the border ride factor lowered when the
        /// fastest of these players would outrun HeadGrace (ResolvedPowers.CapSpeedFor). The Simulation rewrites the
        /// global skill fields of ITS config as the summary of the skills (TraitRegistry.ApplySkills); here they stay at
        /// the tree mode values of Resolve (no lasso, no bonus). Returns the resolved powers.
        /// </summary>
        private static ResolvedPowers ApplyPowers(SimConfig config, int playerCount, int humanIndex)
        {
            ResolvedPowers powers = PowerSettings.Resolve();
            PlayerSkills[] skills = powers.TreeMode ? TreeSkills(config.Seed, playerCount, humanIndex) : null;
            if (skills != null) powers.CapSpeedFor(skills);
            powers.ApplyTo(config);
            config.Skills = skills;
            return powers;
        }

        /// <summary>The text of a set of per-player skills ("P0: ... | P1: ..."), null for null (a round of the global rules).</summary>
        public static string SkillsKeyOf(PlayerSkills[] skills)
        {
            if (skills == null) return null;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < skills.Length; i++)
            {
                if (i > 0) sb.Append(" | ");
                sb.Append('P').Append(i.ToString(CultureInfo.InvariantCulture)).Append(": ").Append(Describe(skills[i]));
            }
            return sb.ToString();
        }

        /// <summary>One participant's skills as a short invariant text ("conduction=1.3 arc=1.5 selfcross lasso"), "none" for a classic player.</summary>
        public static string Describe(PlayerSkills s)
        {
            if (s == null) return "none";
            var sb = new System.Text.StringBuilder();
            void Add(string text)
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(text);
            }
            string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
            if (s.HasConduction) Add("conduction=" + N(s.HomeSpeedFactor));
            if (s.ContactScale != 1.0) Add("arc=" + N(s.ContactScale));
            if (s.HasCoalescence) Add("coalescence=" + N(s.CoalescenceMaxHoleArea));
            if (s.HasPropagation) Add("propagation=" + N(s.PropagationInterval) + "/" + s.PropagationRings.ToString(CultureInfo.InvariantCulture));
            if (s.HasInheritance) Add("inheritance=" + N(s.InheritanceShare));
            if (s.HasKillSpeedBoost) Add("killspeed=" + N(s.KillSpeedBoostPerKill) + "/" + N(s.KillSpeedBoostCap));
            if (s.HasKillShield) Add("killshield=" + N(s.KillShieldDuration));
            if (s.SelfCross) Add("selfcross");
            if (s.Lasso) Add("lasso");
            if (s.HasBoost) Add("boost=" + N(s.BoostDuration) + "/" + N(s.BoostSpawnInterval));
            if (s.HasShield) Add("shield=" + N(s.ShieldDuration) + "/" + N(s.ShieldSpawnInterval));
            if (s.HasBomb) Add("bomb=" + N(s.BombRadius) + "/" + N(s.BombSpawnInterval));   // rule v2.5: radius / spawn interval
            if (s.HasBorderRide) Add("borderride=" + N(s.BorderRideFactor));
            if (s.BridgeHalfWidth > 0.0) Add("bridge=" + N(s.BridgeHalfWidth));
            if (s.SeveredCapture) Add("severed");
            // Rule v2.8: the spark factor (absent = no spark: a cut kills at once) and the away speed.
            if (s.HasSpark) Add("spark=" + N(s.SparkSpeedFactor));
            if (s.HasAwaySpeed) Add("away=" + N(s.AwaySpeedFactor));
            return sb.Length > 0 ? sb.ToString() : "none";
        }

        /// <summary>True while the round waits for the human (Runner.Paused).</summary>
        public bool AwaitingStart { get; private set; }

        /// <summary>Clears AwaitingStart and unpauses (unless GameDirector is paused).</summary>
        public void Begin()
        {
            if (closed) return;
            AwaitingStart = false;
            GameDirector d = GameDirector.Instance;
            Runner.Paused = d != null && d.Session == this && d.IsPaused;
        }

        /// <summary>
        /// Enters the ready gate (contract 11.2): AwaitingStart = true, Runner.Paused = true and HumanController.Desired =
        /// null, so the next deliberate steering input (or GameDirector's auto-start delay) calls Begin. Used by
        /// CreateRound and by GameDirector when a pause ends.
        /// </summary>
        public void AwaitStart()
        {
            if (closed) return;
            AwaitingStart = true;
            Runner.Paused = true;
            if (HumanController != null) HumanController.Desired = null;
        }

        /// <summary>
        /// Frame driver used by GameDirector: Runner.Advance(deltaTime) plus the endless attract restart. Returns the steps.
        /// </summary>
        public int Advance(float deltaTime)
        {
            if (closed) return 0;
            int steps = Runner.Advance(deltaTime);
            if (IsAttract && Sim.Ended && !closed)
            {
                endedFor += Mathf.Max(0f, deltaTime);
                if (endedFor >= AttractRestartDelay) RestartAttract();
            }
            return steps;
        }

        /// <summary>Stops the runner and drops every subscriber (GameDirector calls it when it replaces the session).</summary>
        public void Close()
        {
            if (closed) return;
            closed = true;
            Runner.Paused = true;
            EventRaised = null;
            Restarted = null;
        }

        public bool IsClosed => closed;

        // ------------------------------------------------------------------------------------------------------------
        // 23.3 Exit/Return debounce helpers (views, sounds, haptics, toasts and HumanOutcome share them).

        /// <summary>Sim time at which the player's current exit started; NaN when home or eliminated.</summary>
        public double ExitStartTime(int player)
        {
            return exitStart != null && player >= 0 && player < exitStart.Length ? exitStart[player] : double.NaN;
        }

        /// <summary>Seconds the player's current exit has lasted (0 when home).</summary>
        public double ExitAge(int player)
        {
            double start = ExitStartTime(player);
            return double.IsNaN(start) ? 0.0 : Math.Max(0.0, Sim.Time - start);
        }

        /// <summary>23.3: the pearl visibly left its domain (trail longer than 0.35 u or exit older than 0.25 s).</summary>
        public bool HasVisibleDetach(int player)
        {
            PlayerState p = Sim.Players[player];
            if (!p.Alive || p.Home) return false;
            return p.Trail.Length > DetachTrailLength || ExitAge(player) >= FlickerSeconds;
        }

        /// <summary>
        /// 23.3: true for a Return that presentation and stats ignore: no captured cells, not chased, and its exit lasted
        /// less than FlickerSeconds (the diagonal-edge flicker of wave A). Valid while the event is being forwarded and
        /// until the player's next Return.
        /// </summary>
        public bool IsFlickerReturn(SimEvent e)
        {
            if (e == null || e.Type != SimEventType.Return) return false;
            if (e.Cells != null && e.Cells.Length > 0) return false;
            if (e.Chased) return false;
            if (lastExitDuration == null || e.Player < 0 || e.Player >= lastExitDuration.Length) return false;
            return lastExitDuration[e.Player] < FlickerSeconds;
        }

        /// <summary>Duration of the exit closed by the player's last Return (NaN before any).</summary>
        public double LastExitDuration(int player)
        {
            return lastExitDuration != null && player >= 0 && player < lastExitDuration.Length ? lastExitDuration[player] : double.NaN;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Factories.

        /// <summary>
        /// A real round: human index 0 (ExternalController, Desired = null) + bots 1..3 (Balanced, Greedy, Aggressive).
        /// Config from Tuning, then the saved powers and settings (PowerSettings.Resolve: whatever the biome), then the
        /// command-line overrides; lassoEnabled is the lasso (the caller passes -lasso or the saved power); AwaitingStart = true.
        /// Rule v2.1: with the skill tree on (PowerSettings.TreeActive) the human plays SkillProgress.HumanSkills() and each
        /// bot the draw of its index plus the human's field bonuses (see TreeSkills, RoundConfig); lassoEnabled is then ignored.
        /// Bot difficulty (docs/BOT_AI_V2.md section 16): the ONE value RoundDifficulty(country) sets everything about the
        /// opponents: their brain and line-up (BotFactory.Create), their pawn speed (SimConfig.PawnSpeedFactors from
        /// BotFactory.SpeedFactors: 0.80 at 0, 1 from 0.75 on; the human always 1) and, with the skill tree, the share of
        /// the skill budget they spend (TreeSkills).
        /// </summary>
        public static GameSession CreateRound(ulong seed, bool lassoEnabled, EuropeCatalog.Country country = null)
        {
            SimConfig config = RoundConfig(seed, lassoEnabled);
            var controllers = new IController[Tuning.PlayerCount];
            controllers[0] = new ExternalController();
            bool gentle = !SaveData.TutExitDone;
            double difficulty = RoundDifficulty(country);
            for (int i = 1; i < controllers.Length; i++)
            {
                controllers[i] = BotFactory.Create(Brain(), i, BotSeed(seed, i), gentle, false, difficulty);
            }
            // The speed handicap of the opponents at low difficulty (null from 0.75 on: the simulation is then untouched).
            config.PawnSpeedFactors = BotFactory.SpeedFactors(controllers.Length, 0, difficulty);
            var setup = new SimSetup
            {
                PlayerCount = controllers.Length,
                Names = DefaultNames(controllers.Length, 0),
                HumanIndex = 0,
                // Rule v2.9 (contract 38): the human of a real round can be revived after a rewarded ad (GameDirector.Continue).
                Revivable = RevivableHuman(controllers.Length, 0),
            };
            if (country != null)
            {
                // Rule v2.12 (docs/COUNTRY_SIZE.md): a country round gets the play area of the country's rank; the
                // classic square arena (no country) keeps Tuning's size.
                CountrySize.Apply(config, country);
                country.Configure(config, setup);
            }
            // Rule v2.6 (docs/BONUS_LEVEL_PLAN.md 2.6, 3c): a country round (never the square arena, the attract match, a
            // probe or a bonus level, none of which come through here with a country) starts with the human's bonus level
            // stock active from t = 0. Only read here: GameDirector consumes the stock at the first Begin of the round.
            int boostStock = 0, shieldStock = 0;
            if (country != null) AttachStartStock(config, setup, 0, controllers.Length, out boostStock, out shieldStock);
            var session = new GameSession(config, setup, controllers, false)
            {
                CountsForStats = true,
                StartBoostSeconds = boostStock,
                StartShieldSeconds = shieldStock,
            };
            session.AwaitStart();
            return session;
        }

        /// <summary>Rule v2.9: SimSetup.Revivable with only the human flagged.</summary>
        private static bool[] RevivableHuman(int playerCount, int human)
        {
            var flags = new bool[playerCount];
            if (human >= 0 && human < playerCount) flags[human] = true;
            return flags;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Rule v2.9 (contract 38): continue after a rewarded ad.

        private bool revivePending;

        /// <summary>True when the human of this session can be revived now (Simulation.CanRevive; false in attract and once closed).</summary>
        public bool CanReviveHuman => !closed && HumanIndex >= 0 && Sim.CanRevive(HumanIndex);

        /// <summary>
        /// Revives the human (Simulation.Revive, shield of shieldSeconds from the current sim time). Its events are kept for
        /// ForwardPendingEvents, so the caller decides when the views hear them (after the state is back to Playing). False
        /// when CanReviveHuman is false.
        /// </summary>
        public bool ReviveHuman(double shieldSeconds)
        {
            if (!CanReviveHuman) return false;
            if (!Sim.Revive(HumanIndex, shieldSeconds)) return false;
            revivePending = true;
            return true;
        }

        /// <summary>Forwards the events of the last ReviveHuman to the EventRaised subscribers, once (no-op otherwise).</summary>
        public void ForwardPendingEvents()
        {
            if (!revivePending) return;
            revivePending = false;
            OnStepped(Sim);
        }

        /// <summary>
        /// Rule v2.6: gives the player at 'human' the bonus level stock (BonusLevelProgress.BoostStock / ShieldStock, whole
        /// seconds) through SimSetup.StartBoostSeconds / StartShieldSeconds (arrays of playerCount entries, the others 0;
        /// left null when that stock is empty). A start boost makes the human boostable even without the Boost skill, so
        /// its border ride factor is lowered when the Boost factor would take its speed product above
        /// PowerSettings.MaxSpeedProduct (the Simulation's HeadGrace check throws otherwise; never reached with the tree's
        /// values, see BonusLevelSessionTests). Does not consume the stock.
        /// </summary>
        private static void AttachStartStock(SimConfig config, SimSetup setup, int human, int playerCount, out int boost, out int shield)
        {
            boost = Math.Max(0, BonusLevelProgress.BoostStock);
            shield = Math.Max(0, BonusLevelProgress.ShieldStock);
            if (boost > 0)
            {
                setup.StartBoostSeconds = new double[playerCount];
                setup.StartBoostSeconds[human] = boost;
                CapSpeedForStartBoost(config, human);
            }
            if (shield > 0)
            {
                setup.StartShieldSeconds = new double[playerCount];
                setup.StartShieldSeconds[human] = shield;
            }
            if (boost > 0 || shield > 0)
            {
                Debug.Log("[PainterIO] round starts with the bonus level stock: boost " + boost.ToString(CultureInfo.InvariantCulture)
                          + " s, shield " + shield.ToString(CultureInfo.InvariantCulture) + " s");
            }
        }

        /// <summary>
        /// Rule v2.6: the speed bound of a player given a start boost (see AttachStartStock). Per-player skills: that player's
        /// border ride factor (when it cannot already be boosted, CapSpeedFor counted the Boost otherwise); global rules: the
        /// round's factor (when the Boost bonus is off, Resolve counted it otherwise).
        /// </summary>
        private static void CapSpeedForStartBoost(SimConfig config, int player)
        {
            if (config.BorderRide != BorderRideRule.On) return;
            double boostFactor = Math.Max(1.0, config.BoostSpeedFactor);
            if (config.Skills != null)
            {
                if (player < 0 || player >= config.Skills.Length) return;
                PlayerSkills s = config.Skills[player];
                if (s == null || s.HasBoost || !s.HasBorderRide) return;
                double others = s.MaxOwnSpeedFactor * boostFactor;
                if (others * s.BorderRideFactor > PowerSettings.MaxSpeedProduct)
                    s.BorderRideFactor = Math.Max(1.0001, PowerSettings.MaxSpeedProduct / others);
                return;
            }
            if (config.BoostBonus.Enabled) return;
            double global = PlayerSkills.FromGlobal(config).MaxOwnSpeedFactor * boostFactor;
            if (global * config.BorderRideFactor > PowerSettings.MaxSpeedProduct)
                config.BorderRideFactor = Math.Max(1.0, PowerSettings.MaxSpeedProduct / global);
        }

        /// <summary>
        /// 4 bots (Balanced, Balanced, Greedy, Aggressive), endless: restarts itself on round end. Rule v2.0: with the saved
        /// powers (PowerSettings.Resolve), re-resolved at every restart.
        /// </summary>
        public static GameSession CreateAttract(ulong seed)
        {
            return new GameSession(AttractConfig(seed), AttractSetup(), AttractControllers(seed), true);
        }

        /// <summary>
        /// Bot difficulty of a round (docs/BOT_AI_V2.md section 16, 0..1): PowerSettings.BotDifficulty(), which answers the
        /// command line "-aidiff 0.8" first, then the automatic value of the campaign while the skill tree is on, else the
        /// saved percentage of the BotDifficulty row. The country is not read. CreateRound and TreeSkills apply this one
        /// value to the brains, the line-up, the pawn speed and the skill budget of the opponents.
        /// </summary>
        public static double RoundDifficulty(EuropeCatalog.Country country)
        {
            // Ads (docs/ADS.md): a rewarded "help" lowers the difficulty of one round.
            return AdRewards.Apply(PowerSettings.BotDifficulty());
        }

        /// <summary>23.3 bot seed rule: roundSeed * 7919 + i * 104729 + 17 (unchecked).</summary>
        public static ulong BotSeed(ulong roundSeed, int playerIndex)
        {
            unchecked
            {
                return roundSeed * 7919UL + (ulong)playerIndex * 104729UL + 17UL;
            }
        }

        /// <summary>
        /// The biome a new round or attract match plays in: GameDirector.ResolveBiome(null) (the -biome command line until
        /// a menu pick, else SaveData.Biome); without a director, -biome else SaveData.Biome.
        /// </summary>
        public static BiomeId ActiveBiome()
        {
            GameDirector d = GameDirector.Instance;
            if (d != null) return d.ResolveBiome(null);
            return LaunchArgs.Biome ?? BiomeTheme.Clamp(SaveData.Biome);
        }

        /// <summary>
        /// The config of a real round (also used by tests): see CreateRound. Rule v2.0: every power comes from
        /// PowerSettings.Resolve() (traits, per-exit lasso, field bonuses, spark speed, border ride, severed domain, bridge band,
        /// conquest goal), whatever the biome; the round time from SaveData.RoundSeconds or -roundDuration. lassoEnabled overrides
        /// the lasso of the resolved powers. Always built from scratch (never from a previous Simulation.Config, which carries
        /// applied config traits).
        /// Rule v2.1 (docs/skills/SKILLS_CONTRACT.md): with the skill tree on (PowerSettings.TreeActive: the option, and no
        /// -classic / -traits / -trait / -lasso on the command line) the config is a tree round for Tuning.PlayerCount
        /// players with the human at index 0: SimConfig.Skills is set (TreeSkills), Traits carries no skill trait and
        /// no Inertia, lassoEnabled is ignored; only the base rules come from the page. Tree off: Skills stays null.
        /// </summary>
        public static SimConfig RoundConfig(ulong seed, bool lassoEnabled)
        {
            var config = new SimConfig { Seed = seed };
            ResolvedPowers powers = ApplyPowers(config, Tuning.PlayerCount, 0);
            config.RoundDuration = FromSetting(SaveData.RoundSeconds);
            if (LaunchArgs.RoundDuration.HasValue) config.RoundDuration = LaunchArgs.RoundDuration.Value;
            config.LassoMode = LassoMode.PerExit;
            if (!powers.TreeMode) config.LassoEnabled = lassoEnabled && config.SelfCrossAllowed;
            return config;
        }

        /// <summary>
        /// The config of a scripted or test round with an explicit trait set (null = classic): the probe's bot round, tests.
        /// Pre-v2.0 semantics: the lasso is the ring on the field (LassoMode.Rings), no field bonus, the spark speed factor and
        /// the ring delay from SaveData, border ride on.
        /// </summary>
        public static SimConfig RoundConfig(ulong seed, bool lassoEnabled, RuleTraits traits)
        {
            var config = new SimConfig { Seed = seed, Traits = traits ?? RuleTraits.Classic };
            // SaveData stores floats: round back to the setting's step so the default 1.8f gives exactly Tuning's 1.8.
            config.SparkSpeedFactor = FromSetting(SaveData.SparkFactor);
            config.RoundDuration = FromSetting(SaveData.RoundSeconds);
            config.LassoFirstSpawn = FromSetting(SaveData.RingDelay);
            config.LassoRespawn = config.LassoFirstSpawn;
            if (LaunchArgs.SparkFactor.HasValue) config.SparkSpeedFactor = LaunchArgs.SparkFactor.Value;
            if (LaunchArgs.RoundDuration.HasValue) config.RoundDuration = LaunchArgs.RoundDuration.Value;
            if (LaunchArgs.RingInterval.HasValue)
            {
                config.LassoFirstSpawn = LaunchArgs.RingInterval.Value;
                config.LassoRespawn = LaunchArgs.RingInterval.Value;
            }
            config.LassoEnabled = lassoEnabled;
            config.BorderRide = BorderRideRule.On;   // rule v1.9 (contract 33): the border ride is on in the game
            return config;
        }

        /// <summary>Player names: the human is "Toi" (EN "You"), each bot is named after its displayed color.</summary>
        public static string[] DefaultNames(int playerCount, int humanIndex)
        {
            var names = new string[playerCount];
            for (int i = 0; i < playerCount; i++)
            {
                names[i] = i == humanIndex
                    ? Strings.Get(Palette.HumanNameKey)
                    : Strings.Get(Palette.ColorNameKey(Palette.ColorIndexOf(i)));
            }
            return names;
        }

        /// <summary>A float test setting as the double it stands for (every setting step is a multiple of 0.1).</summary>
        private static double FromSetting(float value)
        {
            return Math.Round((double)value, 3);
        }

        private static SimConfig AttractConfig(ulong seed)
        {
            var config = new SimConfig { Seed = seed };
            // The menu preview plays the saved powers (round time and country size stay default). Rule v2.1: with the skill
            // tree every player of the preview is a bot with the skills of its draw (and the human's shared bonuses).
            ResolvedPowers powers = ApplyPowers(config, Tuning.PlayerCount, -1);
            if (!powers.TreeMode) config.LassoEnabled = (LaunchArgs.Lasso ?? SaveData.LassoOn) && config.SelfCrossAllowed;
            return config;
        }

        private static SimSetup AttractSetup()
        {
            return new SimSetup { PlayerCount = Tuning.PlayerCount, Names = DefaultNames(Tuning.PlayerCount, -1), HumanIndex = -1 };
        }

        private static IController[] AttractControllers(ulong seed)
        {
            var controllers = new IController[Tuning.PlayerCount];
            for (int i = 0; i < controllers.Length; i++)
            {
                controllers[i] = BotFactory.Create(Brain(), i, BotSeed(seed, i), false, true);
            }
            return controllers;
        }

        /// <summary>The bot brain of real rounds and the attract match: V2 unless "-bots legacy" is on the command line.</summary>
        private static BotBrain Brain()
        {
            string value = LaunchArgs.Value("-bots");
            if (string.Equals(value, "legacy", StringComparison.OrdinalIgnoreCase)) return BotBrain.Legacy;
            if (string.Equals(value, "v2", StringComparison.OrdinalIgnoreCase)) return BotBrain.V2;
            return BotFactory.DefaultBrain;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Internals.

        private void RestartAttract()
        {
            attractRound++;
            ulong seed;
            unchecked
            {
                seed = config.Seed + (ulong)attractRound * 0x9E3779B97F4A7C15UL;
            }
            SimConfig next = AttractConfig(seed);
            SimRunner old = Runner;
            skillsKey = SkillsKeyOf(next.Skills);
            simSeed = seed;
            Sim = new Simulation(next, AttractControllers(seed), AttractSetup());
            var runner = new SimRunner(Sim) { Paused = old.Paused, TimeScale = old.TimeScale };
            old.Stepped -= OnStepped;
            BindRunner(runner);
            endedFor = 0f;
            Action<GameSession> handler = Restarted;
            if (handler == null) return;
            foreach (Delegate d in handler.GetInvocationList())
            {
                try
                {
                    ((Action<GameSession>)d)(this);
                }
                catch (Exception e)
                {
                    LogSubscriberOnce(d, "Restarted", e);
                }
            }
        }

        private void BindRunner(SimRunner runner)
        {
            Runner = runner;
            int n = Sim.Players.Count;
            characterDraw = CharacterDraw(simSeed, n, HumanIndex);
            exitStart = new double[n];
            lastExitDuration = new double[n];
            for (int i = 0; i < n; i++)
            {
                exitStart[i] = Sim.Players[i].Home ? double.NaN : Sim.Time;
                lastExitDuration[i] = double.NaN;
            }
            runner.Stepped += OnStepped;
        }

        private void OnStepped(Simulation sim)
        {
            if (closed || sim != Sim) return;
            IReadOnlyList<SimEvent> events = sim.LastEvents;
            int count = events.Count;
            if (count == 0) return;
            // Copy first: a handler may stop the session, and LastEvents is reused by the next Step.
            var batch = new SimEvent[count];
            for (int k = 0; k < count; k++) batch[k] = events[k];
            for (int k = 0; k < batch.Length; k++)
            {
                SimEvent e = batch[k];
                Track(e);
                Action<SimEvent> handler = EventRaised;
                if (handler == null || closed) continue;
                foreach (Delegate d in handler.GetInvocationList())
                {
                    try
                    {
                        ((Action<SimEvent>)d)(e);
                    }
                    catch (Exception ex)
                    {
                        LogSubscriberOnce(d, e.Type.ToString(), ex);
                    }
                }
            }
        }

        private void Track(SimEvent e)
        {
            int p = e.Player;
            if (p < 0 || p >= exitStart.Length) return;
            switch (e.Type)
            {
                case SimEventType.Exit:
                    exitStart[p] = e.Time;
                    break;
                case SimEventType.Return:
                    lastExitDuration[p] = double.IsNaN(exitStart[p]) ? double.PositiveInfinity : e.Time - exitStart[p];
                    exitStart[p] = double.NaN;
                    break;
                case SimEventType.Eliminated:
                    exitStart[p] = double.NaN;
                    break;
            }
        }

        private void LogSubscriberOnce(Delegate d, string what, Exception e)
        {
            if (!loggedSubscribers.Add(d)) return;
            string name = d.Method != null ? d.Method.DeclaringType?.Name + "." + d.Method.Name : "?";
            Debug.LogError("[PainterIO] GameSession subscriber " + name + " failed on " + what + ": " + e);
        }
    }

    /// <summary>
    /// Command-line options of the player (Windows; harmless elsewhere): -fps n, -lasso 0|1, -sparkFactor x,
    /// -roundDuration s, -ringInterval s, -biome liquid|fire|electric|air|virus, -devshot dir, -probe, -mute. Wave D-2
    /// (BIOME_TRAITS 5): -classic, -traits "&lt;RuleTraits key&gt;" (or "default": the biome's line of the table) and
    /// -trait &lt;Id&gt;=0|1 (repeatable). Rule v2.12 (docs/COUNTRY_SIZE.md): -countryLargestArea f and -countrySizeRatio f
    /// (the two country size parameters). Parsed once; tests may call Reload.
    /// </summary>
    public static class LaunchArgs
    {
        private static string[] args;
        private static bool parsed;
        private static int fps;
        private static bool? lasso;
        private static double? sparkFactor, roundDuration, ringInterval, countryLargestArea, countrySizeRatio;
        private static BiomeId? biome;
        private static bool classic;
        private static string traitsKey;
        private static List<KeyValuePair<TraitId, bool>> traitToggles = new List<KeyValuePair<TraitId, bool>>();
        private static string traitArgsError;

        /// <summary>-fps n (0 when absent).</summary>
        public static int Fps { get { Parse(); return fps; } }

        /// <summary>-lasso 0|1 (null when absent).</summary>
        public static bool? Lasso { get { Parse(); return lasso; } }

        /// <summary>-sparkFactor x, clamped to [1.05, 5].</summary>
        public static double? SparkFactor { get { Parse(); return sparkFactor; } }

        /// <summary>-roundDuration s, clamped to [5, 900] (rule v1.7: 900 s is the default round time limit).</summary>
        public static double? RoundDuration { get { Parse(); return roundDuration; } }

        /// <summary>-ringInterval s, clamped to [1, 300].</summary>
        public static double? RingInterval { get { Parse(); return ringInterval; } }

        /// <summary>
        /// Rule v2.12: -countryLargestArea f, the play area of the largest country in classic arenas (overrides
        /// country_size.json), through CountrySizing.ClampLargestArea ([0.25, 4], not &gt; 0 gives the default); null when absent.
        /// </summary>
        public static double? CountryLargestArea { get { Parse(); return countryLargestArea; } }

        /// <summary>
        /// Rule v2.12: -countrySizeRatio f, largest over smallest country play area (overrides country_size.json), through
        /// CountrySizing.ClampSizeRatio ([1, 10], not &gt; 0 gives the default); null when absent.
        /// </summary>
        public static double? CountrySizeRatio { get { Parse(); return countrySizeRatio; } }

        /// <summary>-biome liquid|fire|electric|air|virus (or 0..4), null when absent or not a biome (contract 25.1).</summary>
        public static BiomeId? Biome { get { Parse(); return biome; } }

        /// <summary>Wave D-2: -classic (every trait off for every round, the attract match and scripted sessions).</summary>
        public static bool Classic { get { Parse(); return classic; } }

        /// <summary>
        /// Wave D-2: the value of -traits (trimmed), null when absent or unparsable (see TraitArgsError). Either a valid
        /// RuleTraits key or BiomeTraitTable's "default" keyword.
        /// </summary>
        public static string TraitsKey { get { Parse(); return traitsKey; } }

        /// <summary>Wave D-2: every valid -trait &lt;Id&gt;=0|1, in command-line order (true = on).</summary>
        public static IReadOnlyList<KeyValuePair<TraitId, bool>> TraitToggles { get { Parse(); return traitToggles; } }

        /// <summary>Wave D-2: the first invalid trait argument (null when every one parsed); BiomeTraitTable logs it once.</summary>
        public static string TraitArgsError { get { Parse(); return traitArgsError; } }

        /// <summary>Any trait flag is on the command line (-classic, -traits or -trait).</summary>
        public static bool HasTraitArgs => Classic || TraitsKey != null || TraitToggles.Count > 0;

        /// <summary>
        /// A command-line tuning override is active (stats are then not recorded). Wave D-2: an explicit -traits set
        /// (other than "default") or a -trait toggle counts, like a modified trait matrix; -classic is a normal option.
        /// </summary>
        public static bool HasTuningOverride => SparkFactor.HasValue || RoundDuration.HasValue || RingInterval.HasValue
                                                || (TraitsKey != null && !BiomeTraitTable.IsDefaultKeyword(TraitsKey))
                                                || TraitToggles.Count > 0;

        /// <summary>True when the flag (for example "-probe") is on the command line (case-insensitive).</summary>
        public static bool Has(string flag)
        {
            Parse();
            return IndexOf(flag) >= 0;
        }

        /// <summary>The argument following the flag, or null.</summary>
        public static string Value(string flag)
        {
            Parse();
            int k = IndexOf(flag);
            return k >= 0 && k + 1 < args.Length ? args[k + 1] : null;
        }

        /// <summary>Re-reads the options from the given arguments (null: the process command line).</summary>
        public static void Reload(string[] commandLine = null)
        {
            parsed = false;
            args = commandLine;
            Parse();
        }

        private static void Parse()
        {
            if (parsed) return;
            parsed = true;
            if (args == null)
            {
                try
                {
                    args = Environment.GetCommandLineArgs();
                }
                catch (Exception)
                {
                    args = new string[0];
                }
            }
            fps = 0;
            lasso = null;
            sparkFactor = roundDuration = ringInterval = countryLargestArea = countrySizeRatio = null;
            biome = BiomeTheme.Parse(ValueRaw("-biome"));
            if (TryDouble("-fps", out double f) && f >= 1.0) fps = (int)Math.Min(1000.0, Math.Round(f));
            string l = ValueRaw("-lasso");
            if (l != null) lasso = l.Trim() != "0" && !l.Trim().Equals("false", StringComparison.OrdinalIgnoreCase);
            if (TryDouble("-sparkFactor", out double s)) sparkFactor = Clamp(s, 1.05, 5.0);
            if (TryDouble("-roundDuration", out double r)) roundDuration = Clamp(r, 5.0, 900.0);
            if (TryDouble("-ringInterval", out double i)) ringInterval = Clamp(i, 1.0, 300.0);
            if (TryDouble("-countryLargestArea", out double la)) countryLargestArea = CountrySizing.ClampLargestArea(la);
            if (TryDouble("-countrySizeRatio", out double sr)) countrySizeRatio = CountrySizing.ClampSizeRatio(sr);
            ParseTraits();
        }

        /// <summary>-classic, -traits and every -trait (BIOME_TRAITS 5). Errors are kept in traitArgsError.</summary>
        private static void ParseTraits()
        {
            classic = IndexOf("-classic") >= 0;
            traitsKey = null;
            traitToggles = new List<KeyValuePair<TraitId, bool>>();
            traitArgsError = null;
            if (IndexOf("-traits") >= 0)
            {
                string key = ValueRaw("-traits");
                if (key == null || key.StartsWith("-", StringComparison.Ordinal)) traitArgsError = "-traits needs a value (a RuleTraits key or 'default')";
                else if (BiomeTraitTable.IsDefaultKeyword(key)) traitsKey = key.Trim();
                else
                {
                    try
                    {
                        RuleTraits.Parse(key);
                        traitsKey = key.Trim();
                    }
                    catch (FormatException e)
                    {
                        traitArgsError = "-traits '" + key + "' ignored: " + e.Message;
                    }
                }
            }
            for (int k = 0; args != null && k < args.Length; k++)
            {
                if (!string.Equals(args[k], "-trait", StringComparison.OrdinalIgnoreCase)) continue;
                string v = k + 1 < args.Length ? args[k + 1] : null;
                if (TryParseToggle(v, out TraitId id, out bool on)) traitToggles.Add(new KeyValuePair<TraitId, bool>(id, on));
                else if (traitArgsError == null) traitArgsError = "-trait '" + v + "' ignored (expected <Id>=0|1, Id one of " + string.Join(", ", TraitDefaults.All) + ")";
            }
        }

        /// <summary>"Id=1", "Id=0" (also on / off, true / false; Id by name or number).</summary>
        private static bool TryParseToggle(string text, out TraitId id, out bool on)
        {
            id = 0;
            on = false;
            if (string.IsNullOrEmpty(text)) return false;
            int eq = text.IndexOf('=');
            if (eq <= 0) return false;
            if (!BiomeTraitTable.TryParseTraitId(text.Substring(0, eq), out id)) return false;
            string v = text.Substring(eq + 1).Trim().ToLowerInvariant();
            if (v == "1" || v == "on" || v == "true") on = true;
            else if (v == "0" || v == "off" || v == "false") on = false;
            else return false;
            return true;
        }

        private static int IndexOf(string flag)
        {
            if (args == null) return -1;
            for (int k = 0; k < args.Length; k++)
            {
                if (string.Equals(args[k], flag, StringComparison.OrdinalIgnoreCase)) return k;
            }
            return -1;
        }

        private static string ValueRaw(string flag)
        {
            int k = IndexOf(flag);
            return k >= 0 && k + 1 < args.Length ? args[k + 1] : null;
        }

        private static bool TryDouble(string flag, out double value)
        {
            value = 0.0;
            string v = ValueRaw(flag);
            if (v == null) return false;
            v = v.Replace(',', '.');
            return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                   && !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static double Clamp(double v, double min, double max) => v < min ? min : (v > max ? max : v);
    }
}
