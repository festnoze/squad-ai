// Owned by BI since wave B-2 (written by B0a). Contract 11.1: the only MonoBehaviour of the scene. Frame settings,
// per-subsystem construction, the state machine (Boot -> Menu -> Playing -> Results), pause, slow motion, the ready gate,
// the results flow and the stats. Contract 25.1: it sets BiomeTheme.Current at each session start (GameSession.Biome,
// else the -biome command line, else SaveData.Biome) and when a biome card is picked in the menu (SelectBiome).
// Wave C (game-flow, robust-04): the screen may sleep and Android renders at 30 fps while the pause panel is up (also after
// an automatic pause); NeverSleep and 60 fps come back when the pause ends (SleepTimeoutFor, AndroidTargetFrameRate).
// Wave D-2 (traits-infra, docs/BIOME_TRAITS.md section 5): rounds and the attract match get the traits of the biome being
// played (GameSession); a biome pick and any change of the trait options (SaveData.Changed: BiomeRulesOn, TraitMatrix)
// apply to the attract match immediately (GameSession.RefreshAttractTraits restarts it when its traits differ).
// Rule v1.7 (contract 31, countries first): JOUER opens the country screen, the results go on to it (ToCountryScreen) or
// replay the same country (StartRound keeps selectedCountry); HumanOutcome carries the conquest percentage and the winner.
// Rule v2.6 (bonus level, docs/BONUS_LEVEL_PLAN.md 3e and 8): StartBonusLevel plays a BonusLevelSession as a Playing session
// (ready gate of BonusLevelRules.GateSeconds); the first Begin of a country round that carries the stock consumes it
// (ConsumeStock, once). While the results are up, ToCountryScreen first lets UiRoot route the leave (post-level screen
// continuation, due bonus level after a victory), so the Escape / Android back path (SteeringInput) follows the same flow
// as the buttons. -bonuslevel [index] starts a bonus level at boot.
// Rule v2.7 (plan section 9): a bonus level is due ONLY in the results of the counted FIRST win that makes the number of
// conquered countries a multiple of BonusLevelRules.WinsPerBonusLevel (BonusLevelDue, decided in ShowResults); leaving
// those results any other way (REJOUER, a skipped level) loses it, and so does leaving the level (pause MENU, app closed).
// The level ends at time up only; its results add the coins to the wallet (BonusLevelProgress.AddHaul, LastBonusHaul; no
// stats, no campaign, no ad round end) and show the post-level screen in the Results state.
// Rule v2.9 (contract 38, continue after a rewarded ad): at the human's death in a real round that the simulation can undo
// (GameSession.CanReviveHuman) and while a rewarded ad can show (AdDirector.ContinueAvailable), the round freezes at that
// instant (Runner.Paused) and the defeat screen offers CONTINUER; the defeat's records (stats, campaign, ad round end) wait
// (defeatCommitPending). Continue revives the human in the same session and goes back to Playing behind the ready gate;
// DeclineContinue records the defeat and lets the background match play on.
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PainterIO.Runtime
{
    public enum GameState { Boot, Menu, Playing, Results }

    /// <summary>What the results screen shows about the human (contract 11.1, 15.5). Built by GameDirector only.</summary>
    public sealed class HumanOutcome
    {
        public int Rank;
        public bool SharedRank;
        /// <summary>Rule v1.7: the conquest percentage (owned cells over the conquerable cells), as the HUD shows it.</summary>
        public double AreaPercent;
        public RoundEndReason Reason;
        /// <summary>Rule v1.7: a winner of the ended round (the conqueror for RoundEndReason.Conquest); -1 before the end.</summary>
        public int Winner = -1;
        public EliminationCause Cause;
        public int Attacker = -1;
        public double CaughtDistance = -1;
        public int Captures, CutsMade, Kills, PocketsMade;
        public double SurvivedSeconds;
        public bool HadSavedReturn;
        public double LastSavedMargin;   // last chased Return of the round, for the WHY line
    }

    [DefaultExecutionOrder(-100)]
    public sealed class GameDirector : MonoBehaviour
    {
        /// <summary>Real seconds between the human's elimination and the results (a tap skips it).</summary>
        public const float DeathBeatSeconds = 1.0f;
        /// <summary>Real seconds between a round end with the human alive and the results.</summary>
        public const float EndBeatSeconds = 0.6f;
        /// <summary>Ready gate auto-start delay while SaveData.RoundsPlayed &lt; 3.</summary>
        public const float AutoStartDelayFirstRounds = 2.5f;
        /// <summary>Ready gate auto-start delay afterwards, and after a pause.</summary>
        public const float AutoStartDelay = 1.0f;
        /// <summary>Android frame rate while playing or in the menu (contract 11.1), unless -fps is given.</summary>
        public const int AndroidFrameRate = 60;
        /// <summary>Wave C (robust-04): Android frame rate while the pause panel is up, unless -fps is given.</summary>
        public const int AndroidPausedFrameRate = 30;
        /// <summary>Rule v2.6: the bonus level progress keys of the power demo capture and of the skill tree probe.</summary>
        public const string PowerDemoBonusKey = "pio.bonuslevel.powerdemocapture";
        public const string SkillTreeProbeBonusKey = "pio.bonuslevel.skilltreeprobe";

        public static GameDirector Instance { get; private set; }

        public GameState State { get; private set; } = GameState.Boot;

        /// <summary>Current session (attract or real).</summary>
        public GameSession Session { get; private set; }

        public event Action<GameState> StateChanged;

        /// <summary>Views rebind on this (also raised when an attract session restarts itself).</summary>
        public event Action<GameSession> SessionStarted;

        public bool IsPaused { get; private set; }

        public event Action<bool> PausedChanged;

        /// <summary>Set before ShowResults.</summary>
        public HumanOutcome LastOutcome { get; private set; }

        /// <summary>When true, focus loss and application pause do not pause the round (DevShot, probe, tests).</summary>
        public bool SuppressAutoPause { get; set; }

        /// <summary>The root components returned by the subsystem factories (null results are skipped).</summary>
        public IReadOnlyList<Component> Subsystems => subsystems;

        /// <summary>True between the human's elimination (or the round end) and ShowResults.</summary>
        public bool InResultsBeat => resultsScheduled && !resultsShown;

        /// <summary>Rule v2.6: a bonus level is being played (State == Playing in a session flagged IsBonusLevel).</summary>
        public bool InBonusLevel => State == GameState.Playing && Session != null && Session.IsBonusLevel;

        /// <summary>Rule v2.6: the results of a bonus level are up (State == Results in a bonus session): the post-level screen.</summary>
        public bool InBonusSummary => State == GameState.Results && Session != null && Session.IsBonusLevel;

        /// <summary>Rule v2.7: what the last bonus level collected (set by ShowResults before the Results state).</summary>
        public BonusHaul LastBonusHaul { get; private set; }

        /// <summary>
        /// Rule v2.6 (plan section 8): true while the current bonus level was started from the results of a victory after
        /// which the skill tree was due (the tree then opens after the post-level screen). False for a forced level.
        /// </summary>
        public bool BonusTreeDue { get; private set; }

        /// <summary>
        /// Rule v2.6: false turns the bonus level triggers off (no victory makes a level due, StartBonusLevel() refuses).
        /// Off under -powerdemocapture and the skill tree probe (plan 2.1: probes never trigger).
        /// </summary>
        public bool BonusLevelsEnabled { get; set; } = true;

        /// <summary>
        /// Rule v2.7 (plan section 9): the level index due after the victory whose results are up (the counted first win
        /// that made EuropeProgress.Current.WonCount a multiple of the wins per level), -1 when none. Only in the Results
        /// state of a country round: any other session (the level itself, a replay, the menu) drops it for good.
        /// </summary>
        public int DueBonusLevelIndex => State == GameState.Results && Session != null && !Session.IsAttract && !Session.IsBonusLevel
            ? dueBonusLevel : -1;

        /// <summary>Rule v2.7: a bonus level is due after the victory whose results are up (DueBonusLevelIndex &gt;= 0).</summary>
        public bool BonusLevelDue => DueBonusLevelIndex >= 0;

        /// <summary>Rule v2.9: seconds of shield the human resumes with after CONTINUER (the field Shield semantics).</summary>
        public const double ContinueShieldSeconds = Simulation.DefaultReviveShieldSeconds;

        /// <summary>
        /// Rule v2.9 (contract 38): CONTINUER is offered for the human's death behind the defeat screen (the beat or the
        /// results): the round waits frozen at that instant and nothing of the defeat is recorded yet. Ends with Continue
        /// (the round resumes) or DeclineContinue (the countdown ran out, the ad was not watched to the end, the results
        /// were left): the defeat is then recorded as before and the background match goes on.
        /// </summary>
        public bool ContinueOffered => continueOffered && (State == GameState.Results || State == GameState.Playing) && Session != null
                                       && !Session.IsClosed && !Session.IsAttract && !Session.HumanAlive;

        /// <summary>
        /// Rule v2.9: the session Continue() is re-binding the views to, set only while its SessionStarted is raised (null
        /// otherwise). A view that keeps per-round state (the HUD's reward tally) keeps it for this session only.
        /// </summary>
        public GameSession ResumingSession { get; private set; }

        /// <summary>Rule v2.9: Continue() would revive the human now (the offer stands and the simulation can undo the death).</summary>
        public bool CanContinue => ContinueOffered && State == GameState.Results && Session.CanReviveHuman;

        private readonly List<Component> subsystems = new List<Component>();

        // Ready gate.
        private float gateTimer;
        private float gateDelay = AutoStartDelayFirstRounds;

        // Slow motion.
        private bool slowActive;
        private float slowScale = 1f, slowStart, slowHold, slowRamp;
        private bool firstCutSlowMoUsed;

        // Results flow.
        private bool resultsScheduled, resultsShown, resultsSkippable;
        private float resultsAt, resultsScheduledAt;
        private int humanCaptures;
        private bool hadSavedReturn;
        private double lastSavedMargin;
        private int caughtAttacker = -1;
        private double caughtDistance = -1;

        private bool updateErrorLogged;
        private bool biomePicked;   // a menu pick wins over the -biome command line for the rest of the run
        private EuropeCatalog.Country selectedCountry;
        // Rule v2.6: the start stock of the current country round was consumed (at its first Begin).
        private bool stockConsumed;
        // Rule v2.7: the bonus level index due after the current results (-1 = none); cleared by every SetSession.
        private int dueBonusLevel = -1;
        // Rule v2.9 (contract 38): CONTINUER is offered for the human's last death (the round is frozen at that instant),
        // and the records of that defeat (stats, campaign, ad round end) wait until the offer is gone without a revive.
        private bool continueOffered;
        private bool defeatCommitPending;

        // ------------------------------------------------------------------------------------------------------------
        // Lifecycle.

        private void Awake()
        {
            // Rule v2.6: the bonus level progress (and the skill progress) get their test key BEFORE the campaign key changes,
            // so a campaign change on a test key never clamps and saves the player's own bonus level progress.
            if (LaunchArgs.Has("-powerdemocapture"))
            {
                SaveData.MemoryOnly = true;
                BonusLevelsEnabled = false;
                PlayerPrefs.DeleteKey(PowerDemoBonusKey);
                BonusLevelProgress.StorageKey = PowerDemoBonusKey;
                EuropeProgress.StorageKey = "pio.europe.progress.powerdemocapture";
            }
            if (SkillTreeProbe.Requested)
            {
                // The skill tree probe plays a campaign of its own: nothing of the player's save is read or written.
                SaveData.MemoryOnly = true;
                BonusLevelsEnabled = false;   // its victories must open the tree (plan 2.1: probes never trigger a bonus level)
                PlayerPrefs.DeleteKey(SkillTreeProbeBonusKey);
                BonusLevelProgress.StorageKey = SkillTreeProbeBonusKey;
                SkillProgress.StorageKey = SkillTreeProbe.SkillsKey;
                EuropeProgress.StorageKey = SkillTreeProbe.CampaignKey;
            }
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[PainterIO] a second GameDirector was created; it is destroyed");
                Destroy(gameObject);
                return;
            }
            Instance = this;
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            transform.localScale = Vector3.one;

            Guard("FrameSettings", ApplyFrameSettings);
            Guard("Biome", () => BiomeTheme.SetCurrent(ResolveBiome(null)));
            Build("CameraRig", () => CameraRig.Create(this));
            Build("LiquidRenderer", () => LiquidRenderer.Create(this));
            Build("ActorViews", () => ActorViews.Create(this));
            Build("SteeringInput", () => SteeringInput.Create(this));
            Build("UiRoot", () => UiRoot.Create(this));
            Build("Sfx", () => Sfx.Create(this));
            Build("MusicPlayer", () => MusicPlayer.Create(this));   // docs/AUDIO_CREDITS.md: menu and in-game music
            Build("BiomeFx", () => BiomeFx.Create(this));
            Build("PlayerProbe", () => PlayerProbe.TryCreate(this));
            Build("DevShot", () => DevShot.TryCreate(this));
            Build("PowerDemoCapture", () => PowerDemoCapture.TryCreate(this));
            Build("EuropeShot", () => EuropeShot.TryCreate(this));
            Build("SkillTreeProbe", () => SkillTreeProbe.TryCreate(this));
            Guard("Ads", AdService.Boot);   // docs/ADS.md: config, provider, consent; no ad ever shows before a round ended
            Guard("Menu", ToMenu);
            // Rule v2.6 (tests, shots): -bonuslevel [index] starts a bonus level at boot, due or not.
            if (LaunchArgs.Has("-bonuslevel")) Guard("BonusLevel", () => StartBonusLevelAt(true, false, LaunchBonusLevelIndex()));
            SaveData.Changed += OnSaveDataChanged;
            // Rule v2.1: the skill tree state (a purchase, a refund, the credits earned) also feeds the attract match.
            SkillProgress.Changed += OnSaveDataChanged;
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            SaveData.Changed -= OnSaveDataChanged;
            SkillProgress.Changed -= OnSaveDataChanged;
            if (Session != null)
            {
                Session.EventRaised -= OnSessionEvent;
                Session.Restarted -= OnSessionRestarted;
                Session.Close();
            }
            foreach (Component c in subsystems)
            {
                if (c != null && c.gameObject != gameObject && c.transform.parent != transform) Destroy(c.gameObject);
            }
            subsystems.Clear();
            Instance = null;
            try
            {
                Screen.sleepTimeout = SleepTimeout.SystemSetting;
            }
            catch (Exception)
            {
                // Not fatal while tearing down.
            }
        }

        private void Update()
        {
            GameSession s = Session;
            if (s == null) return;
            float dt = Time.unscaledDeltaTime;
            try
            {
                UpdateReadyGate(s, dt);
                UpdateStartStock(s);
                UpdateSlowMo(s);
                s.Advance(dt);
                UpdateResultsFlow();
            }
            catch (Exception e)
            {
                if (!updateErrorLogged)
                {
                    updateErrorLogged = true;
                    Debug.LogError("[PainterIO] GameDirector update failed: " + e);
                }
            }
        }

        private void OnApplicationPause(bool pause)
        {
            if (!pause) return;
            SaveData.Flush();
            AutoPause();
        }

        private void OnApplicationFocus(bool focus)
        {
            if (!focus) AutoPause();
        }

        // ------------------------------------------------------------------------------------------------------------
        // Public flow.

        /// <summary>New real session (human + 3 bots) from SaveData, State = Playing.</summary>
        public void StartRound()
        {
            try
            {
                ulong seed = (ulong)DateTime.UtcNow.Ticks;
                bool lasso = LaunchArgs.Lasso ?? SaveData.LassoOn;
                GameSession round = GameSession.CreateRound(seed, lasso, selectedCountry);
                Debug.Log("[PainterIO] round biome=" + BiomeTheme.CommandNameOf(GameSession.ActiveBiome()) + " traits=" + round.Traits
                          + " powers=" + PowerSettings.Resolve().Key
                          + (round.SkillsKey != null ? " skills=[" + round.SkillsKey + "]" : "")
                          + " arena=" + round.Sim.Config.ArenaHalfSize.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                          + " grid=" + round.Sim.Grid.Size);
                SetSession(round, GameState.Playing);
                AdRewards.OnRoundStarted();
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] StartRound failed: " + e);
            }
        }

        /// <summary>
        /// Starts a round on the country (its polygon arena and starts), State = Playing; "Rejouer" (StartRound) replays
        /// the same country. Null plays the classic square arena: since rule v1.7 the menu never does that (JOUER opens
        /// the country screen); only launch flags, the probe, DevShot and tests still play the square.
        /// </summary>
        public void StartCountry(EuropeCatalog.Country country)
        {
            selectedCountry = country;
            StartRound();
        }

        /// <summary>The country of the last StartCountry (null for the square arena).</summary>
        public EuropeCatalog.Country SelectedCountry => selectedCountry;

        /// <summary>
        /// Rule v1.7 (countries first): back to the menu state with the country screen open, where a won round plays the
        /// reveal of the newly unlocked flags ("Suivant" on the results). The attract match runs behind it as usual.
        /// </summary>
        public void ToCountryScreen()
        {
            // Rule v2.6: while the results are up, UiRoot routes the leave first (the post-level screen's continuation, or the
            // due bonus level after a victory); this is also the Escape / Android back path of SteeringInput.
            if (State == GameState.Results)
            {
                // Rule v2.9: leaving the defeat screen gives up CONTINUER (the defeat is recorded first).
                DeclineContinue();
                UiRoot routing = UiRoot.Instance;
                bool routed = false;
                if (routing != null) Guard("ResultsLeave", () => routed = routing.InterceptResultsLeave());
                if (routed) return;
            }
            ToMenu();
            UiRoot ui = UiRoot.Instance;
            if (ui != null && State == GameState.Menu) Guard("CountryScreen", ui.OpenEurope);
        }

        /// <summary>Starts a prepared real session (DevShot, probe), State = Playing. The session keeps its own AwaitingStart.</summary>
        public void StartRound(GameSession session)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            if (session.IsAttract) throw new ArgumentException("StartRound needs a non-attract session", nameof(session));
            SetSession(session, GameState.Playing);
        }

        /// <summary>
        /// Rule v2.7 (docs/BONUS_LEVEL_PLAN.md section 9): starts the bonus level due after the victory whose results are up
        /// (DueBonusLevelIndex) as a Playing session waiting at the ready gate (auto start after BonusLevelRules.GateSeconds).
        /// Only from Menu or Results. Without force: only while BonusLevelDue and BonusLevelsEnabled; false (and nothing)
        /// otherwise. force plays a level even when none is due or the triggers are off (-bonuslevel, tests): the due index
        /// when there is one, else the index of the last level earned by the campaign (0 at least). treeDueAfter tells that
        /// the skill tree was due after the victory that leads here, so the post-level screen opens it (BonusTreeDue).
        /// UiRoot calls it from the victory results.
        /// </summary>
        public bool StartBonusLevel(bool force = false, bool treeDueAfter = false) => StartBonusLevelAt(force, treeDueAfter, -1);

        /// <summary>
        /// Rule v2.11: plays a bonus level of that game now, whatever is due (the hidden list of the country screen,
        /// BonusLevelListDialog). levelIndex chooses the field (its seed, and for BonusLevelMode.Field the coin structure);
        /// below 0 = the index StartBonusLevel(true) would play. Only from Menu or Results; the level pays its coins like
        /// any forced level.
        /// </summary>
        public bool StartBonusLevelOf(BonusLevelMode mode, int levelIndex = -1) => StartBonusLevelAt(true, false, levelIndex, mode);

        private bool StartBonusLevelAt(bool force, bool treeDueAfter, int levelIndex, BonusLevelMode? mode = null)
        {
            if (State != GameState.Menu && State != GameState.Results) return false;
            try
            {
                int due = DueBonusLevelIndex;
                if (!force && (!BonusLevelsEnabled || due < 0)) return false;
                int index = levelIndex >= 0 ? levelIndex
                    : due >= 0 ? due
                    : Math.Max(0, BonusLevelProgress.LevelIndexFor(EuropeProgress.Current.WonCount));
                GameSession level = mode.HasValue ? BonusLevelSession.Create(index, mode.Value) : BonusLevelSession.CreateForLevel(index);
                if (level == null) return false;
                SetSession(level, GameState.Playing);   // also drops the due level: it is being played now, never again
                gateDelay = (float)BonusLevelRules.GateSeconds;
                BonusTreeDue = treeDueAfter;
                AttachBonusDriver(level);
                Debug.Log("[PainterIO] bonus level " + index + " (" + level.BonusMode + ") started"
                          + (force ? " (forced)" : "") + (treeDueAfter ? " (tree due after)" : ""));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] StartBonusLevel failed: " + e);
                return false;
            }
        }

        // Rule v2.15 (docs/BONUS_LEVELS_V3.md section 8): the level's own runtime behaviour (BonusLevelView.Attach) lives on
        // a child object of the director, destroyed when the session is replaced (SetSession).
        private GameObject bonusDriverHost;

        /// <summary>The object that holds the components of the bonus level being played; null outside one or without a driver.</summary>
        public GameObject BonusDriverHost => bonusDriverHost;

        private void AttachBonusDriver(GameSession level)
        {
            BonusLevelView view = level != null ? level.LevelView : null;
            if (view == null || view.Attach == null) return;
            bonusDriverHost = new GameObject("Bonus level driver");
            bonusDriverHost.transform.SetParent(transform, false);
            GameObject host = bonusDriverHost;
            Guard("BonusDriver", () => view.Attach(level, host));
        }

        /// <summary>
        /// Rule v2.15: ends the bonus level being played before its time is up (the chest is open, the finish line is
        /// crossed, every piggy bank is burst): the results come after beatSeconds of unscaled time (the celebration),
        /// and with freeze the simulation stops at this instant (the pawn no longer moves, the timer no longer runs).
        /// False outside a bonus level or when its end is already on its way. Coins won during the beat still count
        /// (the haul is read when the results show).
        /// </summary>
        public bool EndBonusLevel(float beatSeconds = 0f, bool freeze = true)
        {
            GameSession s = Session;
            if (s == null || !InBonusLevel || resultsScheduled || resultsShown) return false;
            if (LastOutcome == null) LastOutcome = BuildOutcome(s, false);
            if (freeze) s.Runner.Paused = true;
            ScheduleResults(Mathf.Max(0f, beatSeconds), false);
            return true;
        }

        /// <summary>
        /// Rule v2.7: the level index due after these results, -1 when none: a counted FIRST win on a country (firstWin, the
        /// answer of EuropeProgress.OnRoundResults) that makes WonCount a multiple of the wins per level, triggers on.
        /// </summary>
        private int BonusLevelDueAfter(bool firstWin)
        {
            if (!firstWin || !BonusLevelsEnabled || selectedCountry == null) return -1;
            int won = EuropeProgress.Current.WonCount;
            if (!BonusLevelProgress.DueAfterWin(won)) return -1;
            return Math.Max(0, BonusLevelProgress.LevelIndexFor(won));
        }

        /// <summary>The level index given after -bonuslevel (a whole number), else -1 (the due or last earned level).</summary>
        private static int LaunchBonusLevelIndex()
        {
            string v = LaunchArgs.Value("-bonuslevel");
            if (!string.IsNullOrEmpty(v)
                && int.TryParse(v, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int index)
                && index >= 0) return index;
            return -1;
        }

        /// <summary>Attract session behind the menu, State = Menu.</summary>
        public void ToMenu()
        {
            try
            {
                SetSession(GameSession.CreateAttract((ulong)DateTime.UtcNow.Ticks), GameState.Menu);
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] ToMenu failed: " + e);
            }
        }

        /// <summary>
        /// Contract 25.1: a biome card was picked in the menu. Saves it (SaveData.Biome) and makes it current at once: the
        /// attract match behind the menu switches biome without a restart (views re-bind on BiomeTheme.Changed).
        /// </summary>
        public void SelectBiome(BiomeId biome)
        {
            BiomeId id = BiomeTheme.Clamp((int)biome);
            biomePicked = true;
            SaveData.Biome = (int)id;
            if (Session != null) Session.Biome = null;
            BiomeTheme.SetCurrent(id);
            RefreshAttractTraits();
        }

        /// <summary>
        /// Wave D-2: the attract match behind the menu takes the traits of the selected biome at once (a biome pick, the
        /// "Regles des biomes" option or the trait matrix changed). Real rounds keep their traits until they end.
        /// </summary>
        private void RefreshAttractTraits()
        {
            GameSession s = Session;
            if (s == null || !s.IsAttract || s.IsClosed || State != GameState.Menu) return;
            Guard("AttractTraits", () => s.RefreshAttractTraits());
        }

        private void OnSaveDataChanged()
        {
            if (this == null) return;
            RefreshAttractTraits();
        }

        /// <summary>The biome a session plays in: its own Biome, else -biome (until a menu pick), else SaveData.Biome.</summary>
        public BiomeId ResolveBiome(GameSession s)
        {
            if (s != null && s.Biome.HasValue) return BiomeTheme.Clamp((int)s.Biome.Value);
            if (!biomePicked && LaunchArgs.Biome.HasValue) return LaunchArgs.Biome.Value;
            return BiomeTheme.Clamp(SaveData.Biome);
        }

        /// <summary>Called ONLY by GameDirector itself (results flow, contract 11.1).</summary>
        public void ShowResults()
        {
            GameSession s = Session;
            if (s == null || s.IsAttract || State != GameState.Playing || resultsShown) return;
            if (LastOutcome == null) LastOutcome = BuildOutcome(s, !s.HumanAlive);
            resultsShown = true;
            ForceUnpause();
            if (s.IsBonusLevel)
            {
                ShowBonusResults(s);
                return;
            }
            if (ContinueOffered)
            {
                // Rule v2.9: the defeat may still be undone (CONTINUER): nothing of it is recorded until the offer is gone
                // without a revive (DeclineContinue), so a cancelled defeat never counts and a round counts once.
                defeatCommitPending = true;
                SetState(GameState.Results);
                return;
            }
            RecordRoundResults(s);
            SetState(GameState.Results);
            SaveData.Flush();
        }

        /// <summary>
        /// What the results of a real round record (contract 15.5 and the rules after it): the stats, the campaign results,
        /// the bonus level due after a victory (rule v2.7) and the ad round end (the interstitial decision, the spent help).
        /// </summary>
        private void RecordRoundResults(GameSession s)
        {
            Guard("RecordStats", () => RecordStats(s, LastOutcome));
            bool firstWin = false;
            Guard("EuropeProgress", () => firstWin = EuropeProgress.OnRoundResults(s, LastOutcome, selectedCountry));
            // Rule v2.7: the bonus level is due in these results only (dropped by the next SetSession, whatever it is).
            int due = -1;
            Guard("BonusLevelDue", () => due = BonusLevelDueAfter(firstWin));
            dueBonusLevel = due;
            if (due >= 0) Debug.Log("[PainterIO] bonus level " + due + " due after this victory");
            Guard("Ads", () => AdDirector.OnRoundEnded(s, LastOutcome));
        }

        /// <summary>
        /// Rule v2.9 (contract 38): CONTINUER was tapped and its rewarded ad watched to the end. The SAME session goes on:
        /// the human is revived in its restored domain (Simulation.Revive, ContinueShieldSeconds of shield counted in sim
        /// time, so from the moment the ready gate opens), the defeat is cancelled (none of it was recorded), the state is
        /// Playing again behind the ready gate (auto start after AutoStartDelay or at the first steering input), and the
        /// views re-bind to the session (SessionStarted: camera on the pawn, HUD, sounds, music by the state). False (and
        /// nothing) when CanContinue is false.
        /// </summary>
        public bool Continue()
        {
            GameSession s = Session;
            if (!CanContinue) return false;
            bool revived = false;
            Guard("Revive", () => revived = s.ReviveHuman(ContinueShieldSeconds));
            if (!revived) return false;
            continueOffered = false;
            defeatCommitPending = false;
            resultsScheduled = resultsShown = resultsSkippable = false;
            LastOutcome = null;
            caughtAttacker = -1;
            caughtDistance = -1;
            slowActive = false;
            s.Runner.TimeScale = 1f;
            gateTimer = 0f;
            gateDelay = AutoStartDelay;
            ForceUnpause();
            ResumingSession = s;
            try
            {
                RaiseSessionStarted(s);
            }
            finally
            {
                ResumingSession = null;
            }
            SetState(GameState.Playing);
            s.AwaitStart();
            s.ForwardPendingEvents();
            Debug.Log("[PainterIO] continue: the human is revived at t=" + s.Sim.Time.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
            return true;
        }

        /// <summary>
        /// Rule v2.9: CONTINUER is no longer offered for this death (its countdown ran out, the ad was closed early or
        /// failed, no ad was ready, the results were left). The deferred defeat is recorded now, exactly as ShowResults
        /// would have, and the round, frozen since the death, plays on behind the results as before. No-op otherwise.
        /// </summary>
        public void DeclineContinue()
        {
            if (!continueOffered && !defeatCommitPending) return;
            continueOffered = false;
            GameSession s = Session;
            if (s != null && !s.IsClosed && !s.AwaitingStart) s.Runner.Paused = false;
            CommitDefeat();
        }

        private void CommitDefeat()
        {
            if (!defeatCommitPending) return;
            defeatCommitPending = false;
            GameSession s = Session;
            if (s == null || s.IsAttract) return;
            RecordRoundResults(s);
            SaveData.Flush();
        }

        /// <summary>Rule v2.9: CONTINUER can be offered for the human's death in this session (the ad side is checked too).</summary>
        private static bool ContinueEligible(GameSession s)
        {
            // CanReviveHuman needs the revivable flag, which only GameSession.CreateRound sets (the real rounds).
            return s != null && !s.IsAttract && !s.IsBonusLevel && s.CanReviveHuman && AdDirector.ContinueAvailable(s);
        }

        /// <summary>
        /// Tests only: ShowResults with this outcome in place of the one built from the session (a victory or a defeat the
        /// test cannot play out). The rest of the results path (stats, campaign, due bonus level, ads) runs as usual.
        /// </summary>
        public void ShowResults(HumanOutcome outcome)
        {
            GameSession s = Session;
            if (s == null || s.IsAttract || State != GameState.Playing || resultsShown) return;
            if (outcome != null) LastOutcome = outcome;
            ShowResults();
        }

        /// <summary>
        /// Rule v2.7 (plan section 9): the results of a bonus level, at time up. Adds the coins collected to the wallet
        /// (BonusLevelProgress.AddHaul), keeps the haul for the post-level screen (LastBonusHaul), then the Results state.
        /// No stats, no campaign results, no AdDirector.OnRoundEnded.
        /// </summary>
        private void ShowBonusResults(GameSession s)
        {
            BonusHaul haul = default;
            Guard("BonusLevel", () =>
            {
                haul = BonusLevelSession.HaulOf(s);
                int added = BonusLevelProgress.AddHaul(haul);
                Debug.Log("[PainterIO] bonus level " + haul.LevelIndex + ": coins " + added + " of " + haul.CoinsOnField
                          + ", wallet " + BonusLevelProgress.Coins);
            });
            LastBonusHaul = haul;
            SetState(GameState.Results);
            SaveData.Flush();
        }

        /// <summary>Only while State == Playing in a non-attract session with the human alive; sets Runner.Paused.
        /// Leaving pause goes back through the ready gate (AwaitingStart, resumes on input or after 1.0 s).</summary>
        public void SetPaused(bool paused)
        {
            if (paused == IsPaused) return;
            GameSession s = Session;
            if (paused)
            {
                if (s == null || s.IsAttract || State != GameState.Playing || !s.HumanAlive || s.Sim.Ended || resultsScheduled) return;
                IsPaused = true;
                s.Runner.Paused = true;
            }
            else
            {
                IsPaused = false;
                if (s != null && !s.IsAttract && State == GameState.Playing && !s.IsClosed)
                {
                    s.AwaitStart();
                    gateTimer = 0f;
                    gateDelay = AutoStartDelay;
                }
            }
            ApplyPauseSettings();
            RaisePausedChanged(paused);
        }

        /// <summary>Runner.TimeScale = timeScale for holdSeconds of real time, then a linear ramp back to 1 over rampSeconds.</summary>
        public void SlowMo(float timeScale, float holdSeconds, float rampSeconds)
        {
            slowScale = Mathf.Clamp(float.IsNaN(timeScale) ? 1f : timeScale, 0.02f, 1f);
            slowHold = Mathf.Max(0f, holdSeconds);
            slowRamp = Mathf.Max(0f, rampSeconds);
            slowStart = Time.unscaledTime;
            slowActive = true;
            if (Session != null) Session.Runner.TimeScale = slowScale;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Internals.

        private void SetSession(GameSession next, GameState state)
        {
            // Rule v2.9: a defeat left with CONTINUER still offered is recorded before its session goes away.
            if (continueOffered || defeatCommitPending) Guard("CommitDefeat", DeclineContinue);
            continueOffered = false;
            defeatCommitPending = false;
            GameSession old = Session;
            if (old != null)
            {
                old.EventRaised -= OnSessionEvent;
                old.Restarted -= OnSessionRestarted;
                old.Close();
            }
            ForceUnpause();
            Guard("FrameRate", () => ApplyTargetFrameRate(false));   // StartRound, ToMenu: never left at the pause rate
            slowActive = false;
            firstCutSlowMoUsed = false;
            resultsScheduled = resultsShown = resultsSkippable = false;
            humanCaptures = 0;
            hadSavedReturn = false;
            lastSavedMargin = 0.0;
            caughtAttacker = -1;
            caughtDistance = -1;
            LastOutcome = null;
            updateErrorLogged = false;
            gateTimer = 0f;
            gateDelay = SaveData.RoundsPlayed < 3 ? AutoStartDelayFirstRounds : AutoStartDelay;
            stockConsumed = false;
            BonusTreeDue = false;   // StartBonusLevel sets it again for its own session
            dueBonusLevel = -1;     // rule v2.7: a due level not started from its results is lost
            if (bonusDriverHost != null)
            {
                // Rule v2.15: the runtime behaviour of the bonus level that ends here goes with its session.
                Destroy(bonusDriverHost);
                bonusDriverHost = null;
            }

            Session = next;
            next.Runner.TimeScale = 1f;
            Guard("Biome", () => BiomeTheme.SetCurrent(ResolveBiome(next)));
            next.EventRaised += OnSessionEvent;
            next.Restarted += OnSessionRestarted;
            RaiseSessionStarted(next);
            SetState(state);
        }

        private void SetState(GameState state)
        {
            State = state;
            ApplySleepTimeout();
            Action<GameState> handler = StateChanged;
            if (handler == null) return;
            foreach (Delegate d in handler.GetInvocationList())
            {
                try
                {
                    ((Action<GameState>)d)(state);
                }
                catch (Exception e)
                {
                    Debug.LogError("[PainterIO] StateChanged subscriber failed: " + e);
                }
            }
        }

        private void RaiseSessionStarted(GameSession s)
        {
            Action<GameSession> handler = SessionStarted;
            if (handler == null) return;
            foreach (Delegate d in handler.GetInvocationList())
            {
                try
                {
                    ((Action<GameSession>)d)(s);
                }
                catch (Exception e)
                {
                    Debug.LogError("[PainterIO] SessionStarted subscriber failed: " + e);
                }
            }
        }

        private void RaisePausedChanged(bool paused)
        {
            Action<bool> handler = PausedChanged;
            if (handler == null) return;
            foreach (Delegate d in handler.GetInvocationList())
            {
                try
                {
                    ((Action<bool>)d)(paused);
                }
                catch (Exception e)
                {
                    Debug.LogError("[PainterIO] PausedChanged subscriber failed: " + e);
                }
            }
        }

        private void ForceUnpause()
        {
            if (!IsPaused) return;
            IsPaused = false;
            ApplyPauseSettings();
            RaisePausedChanged(false);
        }

        /// <summary>Wave C (robust-04): sleep timeout and Android frame rate after every change of IsPaused.</summary>
        private void ApplyPauseSettings()
        {
            ApplySleepTimeout();
            Guard("FrameRate", () => ApplyTargetFrameRate(IsPaused));
        }

        private void OnSessionRestarted(GameSession s)
        {
            if (s == Session) RaiseSessionStarted(s);
        }

        private void AutoPause()
        {
            if (SuppressAutoPause || Application.isBatchMode) return;
            if (State == GameState.Playing && Session != null && !Session.IsAttract) SetPaused(true);
        }

        private void UpdateReadyGate(GameSession s, float dt)
        {
            if (!s.AwaitingStart || IsPaused || State != GameState.Playing) return;
            // Rule v2.15 (agent BM): a long frame (a level start that builds its world) counts as at most
            // CameraRig.MaxDeltaTime, so it cannot open the gate before the player saw anything.
            gateTimer += Mathf.Min(dt, CameraRig.MaxDeltaTime);
            bool steered = s.HumanController != null && s.HumanController.Desired.HasValue;
            if (steered || gateTimer >= gateDelay) s.Begin();
        }

        /// <summary>
        /// Rule v2.6 (plan 2.6): the first Begin of a country round that carries the bonus level stock (GameSession
        /// StartBoostSeconds / StartShieldSeconds above 0, attached by CreateRound) consumes it, once, whatever happens next.
        /// Leaving that round before the gate opened keeps it. Also covers a Begin called from outside (probe, tests).
        /// </summary>
        private void UpdateStartStock(GameSession s)
        {
            if (stockConsumed || s.IsAttract || s.IsBonusLevel || s.IsClosed || s.AwaitingStart || State != GameState.Playing) return;
            if (s.StartBoostSeconds <= 0 && s.StartShieldSeconds <= 0) return;
            stockConsumed = true;
            Guard("BonusStock", () =>
            {
                BonusLevelProgress.ConsumeStock();
                Debug.Log("[PainterIO] start stock spent: boost " + s.StartBoostSeconds + " s, shield " + s.StartShieldSeconds + " s");
            });
        }

        private void UpdateSlowMo(GameSession s)
        {
            if (!slowActive) return;
            float t = Time.unscaledTime - slowStart;
            float scale;
            if (t < slowHold) scale = slowScale;
            else if (slowRamp > 0f && t < slowHold + slowRamp) scale = Mathf.Lerp(slowScale, 1f, (t - slowHold) / slowRamp);
            else
            {
                scale = 1f;
                slowActive = false;
            }
            s.Runner.TimeScale = scale;
        }

        private void UpdateResultsFlow()
        {
            if (!resultsScheduled || resultsShown) return;
            float now = Time.unscaledTime;
            bool skip = resultsSkippable && now - resultsScheduledAt > 0.15f && TapThisFrame();
            if (now >= resultsAt || skip) ShowResults();
        }

        private static bool TapThisFrame()
        {
            try
            {
                Pointer p = Pointer.current;
                return p != null && p.press.wasPressedThisFrame;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void ScheduleResults(float delay, bool skippable)
        {
            if (resultsScheduled) return;
            resultsScheduled = true;
            resultsSkippable = skippable;
            resultsScheduledAt = Time.unscaledTime;
            resultsAt = resultsScheduledAt + delay;
        }

        private void OnSessionEvent(SimEvent e)
        {
            GameSession s = Session;
            if (s == null || s.IsAttract || State != GameState.Playing) return;
            int h = s.HumanIndex;
            if (h < 0) return;
            switch (e.Type)
            {
                case SimEventType.Cut:
                    if (e.Player == h)
                    {
                        // Rule v2.8: without the spark skill this cut kills the human at once: no cut slow motion (nor the
                        // first-cut tutorial one), the death beat follows.
                        if (s.Sim.View.DiesOnCut(h)) break;
                        if (!SaveData.TutCutDone && !firstCutSlowMoUsed)
                        {
                            firstCutSlowMoUsed = true;
                            SlowMo(0.3f, 1.2f, 0.3f);
                        }
                        else SlowMo(0.25f, 0.12f, 0.08f);
                    }
                    else if (e.Other == h && s.HumanAlive) SlowMo(0.25f, 0.08f, 0.05f);
                    break;
                case SimEventType.Return:
                    if (e.Player != h) break;
                    if (e.Cells != null && e.Cells.Length > 0) humanCaptures++;
                    if (e.Chased && !s.IsFlickerReturn(e))
                    {
                        hadSavedReturn = true;
                        lastSavedMargin = e.Margin;
                    }
                    break;
                case SimEventType.SparkCaught:
                    if (e.Player == h)
                    {
                        caughtAttacker = e.Other;
                        caughtDistance = e.DistanceHome;
                    }
                    break;
                case SimEventType.Eliminated:
                    if (e.Player == h && !resultsScheduled)
                    {
                        if (e.Cause != EliminationCause.Spark) caughtAttacker = e.Other;
                        // Rule v2.9: when CONTINUER can undo this death, the round waits frozen at this instant (nothing
                        // moves behind the defeat screen or under the ad) until the offer is taken or gone.
                        continueOffered = ContinueEligible(s);
                        if (continueOffered) s.Runner.Paused = true;
                        LastOutcome = BuildOutcome(s, true);
                        ScheduleResults(DeathBeatSeconds, true);
                    }
                    break;
                // Rule v2.7: a bonus level ends at time up only (RoundEnded below), however many coins are picked.
                case SimEventType.RoundEnded:
                    if (!resultsScheduled && s.HumanAlive)
                    {
                        LastOutcome = BuildOutcome(s, false);
                        ScheduleResults(EndBeatSeconds, false);
                    }
                    else if (LastOutcome != null && s.Sim.Result != null && !resultsShown)
                    {
                        LastOutcome.Reason = s.Sim.Result.Reason;
                        LastOutcome.Winner = WinnerOf(s.Sim, h);
                    }
                    break;
            }
        }

        private HumanOutcome BuildOutcome(GameSession s, bool eliminated)
        {
            Simulation sim = s.Sim;
            int h = s.HumanIndex;
            PlayerState p = sim.Players[h];
            var o = new HumanOutcome { Rank = sim.RankOf(h) };
            for (int j = 0; j < sim.Players.Count; j++)
            {
                if (j != h && sim.RankOf(j) == o.Rank) o.SharedRank = true;
            }
            int cells;
            if (eliminated) cells = p.FinalCells;
            else if (sim.Result != null) cells = sim.Result.FinalCells[h];
            else cells = sim.Grid.CountOf(p.Id);
            o.AreaPercent = sim.ConquestPercentOf(cells);   // rule v1.7: the percentage the HUD showed
            o.Reason = sim.Ended && sim.Result != null ? sim.Result.Reason : RoundEndReason.None;
            o.Winner = WinnerOf(sim, h);
            o.Cause = eliminated ? p.Cause : EliminationCause.None;
            if (eliminated)
            {
                o.Attacker = caughtAttacker;
                o.CaughtDistance = p.Cause == EliminationCause.Spark ? caughtDistance : -1;
            }
            o.Captures = humanCaptures;
            o.CutsMade = p.CutsMade;
            o.Kills = p.Kills;
            o.PocketsMade = p.PocketsMade;
            if (eliminated) o.SurvivedSeconds = double.IsNaN(p.EliminatedAt) ? sim.Time : p.EliminatedAt;
            else o.SurvivedSeconds = sim.Result != null ? sim.Result.EndTime : sim.Time;
            o.HadSavedReturn = hadSavedReturn;
            o.LastSavedMargin = lastSavedMargin;
            return o;
        }

        /// <summary>A winner of the ended round, the human first when it shares the first place; -1 before the end.</summary>
        private static int WinnerOf(Simulation sim, int human)
        {
            if (!sim.Ended || sim.Result == null || sim.Result.Winners == null || sim.Result.Winners.Count == 0) return -1;
            return sim.Result.Winners.Contains(human) ? human : sim.Result.Winners[0];
        }

        private static void RecordStats(GameSession s, HumanOutcome o)
        {
            if (o == null || !s.CountsForStats) return;
            if (SaveData.TuningModified || LaunchArgs.HasTuningOverride) return;
            if (o.AreaPercent > SaveData.BestArea) SaveData.BestArea = (float)o.AreaPercent;
            if (o.Rank == 1) SaveData.Wins = SaveData.Wins + 1;
            SaveData.RoundsPlayed = SaveData.RoundsPlayed + 1;
        }

        private void ApplyFrameSettings()
        {
            int fps = LaunchArgs.Fps;
#if UNITY_ANDROID && !UNITY_EDITOR
            QualitySettings.vSyncCount = 0;
            ApplyTargetFrameRate(IsPaused);
            if (Screen.height > 1920)
            {
                var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                if (urp != null) urp.renderScale = Mathf.Min(urp.renderScale, 1920f / Screen.height);
            }
#else
            if (fps > 0)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = fps;
            }
            else
            {
                QualitySettings.vSyncCount = 1;
                Application.targetFrameRate = -1;
            }
#endif
            ApplySleepTimeout();
        }

        /// <summary>
        /// Wave C (robust-04): SleepTimeout.NeverSleep only while a round is played and not paused (the pause panel, also
        /// after an automatic pause, lets the screen sleep), SleepTimeout.SystemSetting otherwise.
        /// </summary>
        public static int SleepTimeoutFor(GameState state, bool paused)
        {
            return state == GameState.Playing && !paused ? SleepTimeout.NeverSleep : SleepTimeout.SystemSetting;
        }

        /// <summary>
        /// Wave C (robust-04): the Android frame rate. The -fps value when given, else 30 while paused and 60 otherwise.
        /// (Windows stays on vSync, see ApplyFrameSettings.)
        /// </summary>
        public static int AndroidTargetFrameRate(int fpsArg, bool paused)
        {
            if (fpsArg > 0) return fpsArg;
            return paused ? AndroidPausedFrameRate : AndroidFrameRate;
        }

        /// <summary>
        /// Application.targetFrameRate on Android only (AndroidTargetFrameRate); nothing elsewhere. Never touches the
        /// renderScale or vSync lines of ApplyFrameSettings.
        /// </summary>
        private static void ApplyTargetFrameRate(bool paused)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            int target = AndroidTargetFrameRate(LaunchArgs.Fps, paused);
            if (Application.targetFrameRate != target) Application.targetFrameRate = target;
#endif
        }

        private void ApplySleepTimeout()
        {
            try
            {
                Screen.sleepTimeout = SleepTimeoutFor(State, IsPaused);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] sleep timeout: " + e.Message);
            }
        }

        private void Build(string subsystem, Func<Component> factory)
        {
            try
            {
                Component root = factory();
                if (root == null) return;
                subsystems.Add(root);
                if (root.gameObject != gameObject && root.transform.parent == null) root.transform.SetParent(transform, true);
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] " + subsystem + " failed: " + e);
            }
        }

        private static void Guard(string subsystem, Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] " + subsystem + " failed: " + e);
            }
        }
    }
}
