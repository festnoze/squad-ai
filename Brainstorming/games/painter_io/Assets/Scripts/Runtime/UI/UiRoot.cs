// Owned by B4. Contract 11.1 entry point of the uGUI (15: menu, HUD, results, tutorial, options, pause and quit panels).
// Everything is built in code: one Screen Space Overlay canvas per screen (UiKit.CreateCanvas), an EventSystem with
// InputSystemUIInputModule, and plain C# screen classes driven by this component's LateUpdate. Screens are shown and hidden
// by toggling their Canvas and CanvasGroup (never the GameObject).
//
// Integration API (see the B4 report):
// - UiRoot.Instance: the live UiRoot (null before GameDirector.Awake builds it).
// - HandleBack(): the Escape / Android back action in Menu (closes Options, else toggles the "Quitter ?" panel). SteeringInput
//   (B3) may call it; UiRoot also reacts to Keyboard.escapeKey in Menu itself, and both paths are deduplicated per frame,
//   so calling it from B3 is safe. ShowQuitPanel / HideQuitPanel / IsQuitPanelOpen / IsOptionsOpen are also public.
// - Every UI button click calls Sfx.PlayUiClick and raises UiRoot.ButtonClicked (static event).
// - Every toast that becomes visible calls Sfx.PlayToastTick and raises UiRoot.ToastShown (static event, with its text).
// Rule v2.6 (bonus level, docs/BONUS_LEVEL_PLAN.md 3e, 3f and 8): BonusLevelHud replaces the Hud and the tutorial while a
// bonus level plays (it alone gets the sim events); BonusSummaryScreen (the post-level screen) replaces the results in the
// Results state of a bonus session. Rule v2.7 (plan section 9): after the victory that earns a level
// (GameDirector.BonusLevelDue), the results' SUIVANT and the Escape / back path start it (the skill tree that was due waits
// for the post-level screen); the post-level screen's CONTINUER (and Escape / back) opens the skill tree when the tree mode
// is on and (the tree was due or a credit was bought there), with the country screen as the tree's continuation, else goes
// to the country screen. No interstitial is shown around the post-level screen.
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace PainterIO.Runtime
{
    [DefaultExecutionOrder(300)]
    public sealed class UiRoot : MonoBehaviour
    {
        public const int HudOrder = 10;
        /// <summary>Rule v2.6: the bonus level HUD and intro card (BonusLevelHud).</summary>
        public const int BonusHudOrder = 12;
        public const int TutorialOrder = 15;
        public const int MenuOrder = 20;
        public const int ResultsOrder = 30;
        /// <summary>Rule v2.1: the skill tree screen, over the menu, the country screen and the results it can open from.</summary>
        public const int SkillTreeOrder = 35;
        public const int OptionsOrder = 40;
        public const int PauseOrder = 50;
        public const int QuitOrder = 60;
        /// <summary>The frames per second label (FpsCounter): above every screen and the simulated ad (500).</summary>
        public const int FpsOrder = 1000;

        /// <summary>The live UiRoot (null before GameDirector.Awake built it, or after it was destroyed).</summary>
        public static UiRoot Instance { get; private set; }

        /// <summary>Raised on every UI button click, before its action (B5: UI click sound).</summary>
        public static event Action ButtonClicked;

        /// <summary>Raised when a toast becomes visible, with its text (B5: toast tick).</summary>
        public static event Action<string> ToastShown;

        private GameDirector director;
        private GameSession boundSession;
        private readonly List<UiScreen> screens = new List<UiScreen>();
        private readonly HashSet<string> failedScreens = new HashSet<string>();
        private bool relabelPending = true;
        private bool optionsOpen, quitOpen, europeOpen, powersOpen;
        private EuropeScreen europe;
        // Rule v2.1: the skill tree screen (built on first use), the state it was opened in and what to do when it closes.
        private SkillTreeScreen skillTree;
        private bool skillTreeOpen, skillTreeFailed;
        private GameState skillTreeState = GameState.Menu;
        private Action skillTreeClosed;
        private int backFrame = -1;
        private GameState stateLastFrame = GameState.Boot;
        private bool escapeErrorLogged;
        // Rule v2.6: the current Results state was already left by one path (button, Escape, continuation); reset on entry.
        private bool resultsLeft;

        public GameDirector Director => director;
        public Hud Hud { get; private set; }
        public MenuScreen Menu { get; private set; }
        public ResultsScreen Results { get; private set; }
        public TutorialOverlay Tutorial { get; private set; }
        public SettingsPanel Settings { get; private set; }
        public PowersPanel Powers { get; private set; }
        public PausePanel Pause { get; private set; }
        public QuitPanel Quit { get; private set; }
        /// <summary>Rule v2.6: the HUD and intro card of a bonus level.</summary>
        public BonusLevelHud BonusHud { get; private set; }
        /// <summary>Rule v2.6: the summary shown in the Results state of a bonus level.</summary>
        public BonusSummaryScreen BonusSummary { get; private set; }
        /// <summary>The frames per second label of the Admin option SaveData.ShowFps (every state, on top of everything).</summary>
        public FpsCounter Fps { get; private set; }

        /// <summary>
        /// Dev aid for screenshots: "-uidemo options,powers,quit,pause,board,hint,selfcross" forces those screens visible (visual only: the pause
        /// overlay does not pause, Options and quit show in Menu, the leaderboard starts expanded, the step 0 steering hint shows during play,
        /// TutorialOverlay shows the self-crossing bubble during play) so a DevShot run can
        /// capture them. "skilltree" opens the skill tree screen over the menu. Never used by the game itself.
        /// </summary>
        public static bool DemoShows(string screen)
        {
            if (demoScreens == null)
            {
                string v = LaunchArgs.Value("-uidemo");
                demoScreens = string.IsNullOrEmpty(v) || v.StartsWith("-", StringComparison.Ordinal)
                    ? new string[0]
                    : v.ToLowerInvariant().Split(',');
            }
            return Array.IndexOf(demoScreens, screen) >= 0;
        }

        private static string[] demoScreens;

        public bool IsQuitPanelOpen => quitOpen;
        public bool IsOptionsOpen => optionsOpen;
        public bool IsPowersOpen => powersOpen;
        public bool IsSkillTreeOpen => skillTreeOpen;

        /// <summary>The skill tree screen (null until it was opened once).</summary>
        public SkillTreeScreen Tree => skillTree;

        public static UiRoot Create(GameDirector d)
        {
            var go = new GameObject("UiRoot");
            var ui = go.AddComponent<UiRoot>();
            ui.director = d;
            Instance = ui;
            ui.Guard("EventSystem", () => EnsureEventSystem(go.transform));
            ui.Guard("Cursor", () => UiCursor.Install(go));   // Windows only (contract 15.10); covers lazily built screens
            ui.Build("Hud", () => ui.Hud = new Hud(ui));
            ui.Build("Tutorial", () => ui.Tutorial = new TutorialOverlay(ui));
            ui.Build("Menu", () => ui.Menu = new MenuScreen(ui));
            ui.Build("Results", () => ui.Results = new ResultsScreen(ui));
            ui.Build("BonusLevelHud", () => ui.BonusHud = new BonusLevelHud(ui));
            ui.Build("BonusSummary", () => ui.BonusSummary = new BonusSummaryScreen(ui));
            ui.Build("Settings", () => ui.Settings = new SettingsPanel(ui));
            ui.Build("Powers", () => ui.Powers = new PowersPanel(ui));
            ui.Build("Pause", () => ui.Pause = new PausePanel(ui));
            ui.Build("Quit", () => ui.Quit = new QuitPanel(ui));
            ui.Build("Fps", () => ui.Fps = new FpsCounter(ui));
            if (d != null)
            {
                d.SessionStarted += ui.OnSessionStarted;
                d.StateChanged += ui.OnStateChanged;
                d.PausedChanged += ui.OnPausedChanged;
            }
            SaveData.Changed += ui.OnSaveChanged;
            ui.RelabelAll();
            ui.ApplyVisibility(true);
            return ui;
        }

        private void OnDestroy()
        {
            SaveData.Changed -= OnSaveChanged;
            if (boundSession != null) boundSession.EventRaised -= OnSimEvent;
            boundSession = null;
            if (director != null)
            {
                director.SessionStarted -= OnSessionStarted;
                director.StateChanged -= OnStateChanged;
                director.PausedChanged -= OnPausedChanged;
            }
            if (Instance == this) Instance = null;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Public API.

        /// <summary>
        /// Escape / Android back in Menu: closes Options if open (first its ground list or its reset
        /// confirmation), else toggles the "Quitter ?" panel. Deduplicated per
        /// frame (UiRoot's own Escape handling and SteeringInput may both call it). Returns false outside Menu.
        /// </summary>
        public bool HandleBack()
        {
            if (director == null || director.State != GameState.Menu) return false;
            if (backFrame == Time.frameCount) return true;
            backFrame = Time.frameCount;
            if (skillTreeOpen)
            {
                // The skill tree first closes its node card or its refund confirmation, then itself.
                if (skillTree == null || !skillTree.HandleBack()) CloseSkillTree();
            }
            else if (powersOpen && Powers != null && Powers.HelpOpen) Powers.CloseHelp();
            else if (powersOpen) ClosePowers();
            else if (europeOpen)
            {
                // Rule v2.11: Escape first closes the hidden bonus level list of the country screen.
                if (europe == null || !europe.HandleBack()) CloseEurope();
            }
            // The ground picture drop-down list closes first (without change), then the reset confirmation, then Options.
            else if (optionsOpen && Settings != null && Settings.GroundListOpen) Settings.CloseGroundList();
            else if (optionsOpen && Settings != null && Settings.ResetConfirmationOpen) Settings.CancelReset();
            else if (optionsOpen) CloseOptions();
            else if (quitOpen) HideQuitPanel();
            else
            {
                quitOpen = true;
                ApplyVisibility(false);
            }
            return true;
        }

        /// <summary>
        /// Enter / Space: the main button of the visible screen on top (highest canvas order) that takes the key
        /// (UiScreen.PrimaryAction): JOUER on the menu, "Jouer ce pays" on the map, the main button of the results, Close,
        /// Resume, ... Nothing while an ad is on screen or the state changed this frame. Returns true when a screen took it.
        /// </summary>
        public bool HandleConfirm()
        {
            if (director == null || director.State != stateLastFrame) return false;
            if (AdService.Showing || AdDirector.Busy) return false;
            int below = int.MaxValue;
            while (true)
            {
                // The next visible screen under the last one asked.
                UiScreen top = null;
                for (int i = 0; i < screens.Count; i++)
                {
                    UiScreen sc = screens[i];
                    if (sc == null || !sc.Visible || sc.Canvas == null) continue;
                    int order = sc.Canvas.sortingOrder;
                    if (order >= below || (top != null && order <= top.Canvas.sortingOrder)) continue;
                    top = sc;
                }
                if (top == null) return false;
                below = top.Canvas.sortingOrder;
                bool taken = false;
                UiScreen asked = top;
                Safe(asked.Name + ".PrimaryAction", () => taken = asked.PrimaryAction());
                if (taken) return true;
            }
        }

        public void OpenEurope()
        {
            if (director == null || director.State != GameState.Menu) return;
            if (europe == null) europe = new EuropeScreen(this);
            europeOpen = true;
            ApplyVisibility(false);
        }

        public void CloseEurope()
        {
            europeOpen = false;
            ApplyVisibility(false);
        }

        /// <summary>
        /// Rule v2.1 (docs/skills/SKILLS_CONTRACT.md section 7): opens the skill tree screen, from the menu (the home
        /// screen button) or over the results (after a counted victory). onClosed runs once when the player closes the
        /// screen (Back button, Escape / Android back); it is dropped when the game state changes under the screen
        /// (the round was left another way). Returns false, and never calls onClosed, when the screen cannot open
        /// (no director, another state, the screen failed to build): the caller then goes on by itself.
        /// </summary>
        public bool OpenSkillTree(Action onClosed = null)
        {
            if (director == null) return false;
            GameState st = director.State;
            if (st != GameState.Menu && st != GameState.Results) return false;
            if (!EnsureSkillTree()) return false;
            quitOpen = false;
            optionsOpen = false;
            skillTreeOpen = true;
            skillTreeState = st;
            skillTreeClosed = onClosed;
            ApplyVisibility(false);
            return true;
        }

        /// <summary>Closes the skill tree screen and runs the onClosed of OpenSkillTree.</summary>
        public void CloseSkillTree()
        {
            if (!skillTreeOpen) return;
            skillTreeOpen = false;
            Action closed = skillTreeClosed;
            skillTreeClosed = null;
            ApplyVisibility(false);
            if (closed != null) Guard("SkillTreeClosed", closed);
        }

        /// <summary>
        /// Rule v2.7 (plan section 9): after the victory that earns a bonus level, starts it from the results (SUIVANT or
        /// the Escape / back path). The skill tree that was due after the victory is NOT consumed here: it is handed to the
        /// level (GameDirector.BonusTreeDue) and opens after the post-level screen. False (and nothing) when the results do
        /// not show a victory, no bonus level is due after it (GameDirector.BonusLevelDue), the triggers are off, or the
        /// level could not start.
        /// </summary>
        public bool TryStartDueBonusLevel()
        {
            if (director == null || director.State != GameState.Results || resultsLeft) return false;
            GameSession s = director.Session;
            if (s == null || s.IsAttract || s.IsBonusLevel || Results == null || !Results.ShowsVictory) return false;
            if (!director.BonusLevelsEnabled || !director.BonusLevelDue) return false;
            bool treeDue = Results.TreePending;
            resultsLeft = true;
            if (director.StartBonusLevel(false, treeDue)) return true;
            resultsLeft = false;
            return false;
        }

        /// <summary>
        /// Rule v2.6: called by GameDirector.ToCountryScreen while the results are up (the Escape / Android back path of
        /// SteeringInput and every continuation). The first call of a Results state routes it: the post-level screen goes on
        /// as its CONTINUER does; victory results with a due bonus level start it. True when the leave was taken over (the
        /// caller then does nothing); false lets the caller go to the country screen (always after the first leave).
        /// </summary>
        public bool InterceptResultsLeave()
        {
            if (director == null || director.State != GameState.Results || resultsLeft) return false;
            if (director.InBonusSummary)
            {
                LeaveBonusSummary();
                return true;
            }
            return TryStartDueBonusLevel();
        }

        /// <summary>The post-level screen's CONTINUER (ShowHaul's onNext); ignored once the screen was left.</summary>
        private void OnBonusSummaryNext()
        {
            if (resultsLeft || director == null || !director.InBonusSummary) return;
            LeaveBonusSummary();
        }

        /// <summary>
        /// Rule v2.7 (plan section 9): the skill tree when the tree mode is on and (the tree was due after the victory or a
        /// credit was bought on the post-level screen), the country screen following it; else the country screen. No
        /// interstitial.
        /// </summary>
        private void LeaveBonusSummary()
        {
            resultsLeft = true;
            GameDirector d = director;
            BonusSummaryScreen summary = BonusSummary;
            bool tree = false;
            Safe("BonusSummaryTree", () => tree = SkillProgress.TreeOn
                                                  && (d.BonusTreeDue || (summary != null && summary.BoughtCreditSinceShown)));
            if (tree && OpenSkillTree(() => d.ToCountryScreen())) return;
            d.ToCountryScreen();
        }

        /// <summary>Builds the skill tree screen on first use; false when it failed (logged once, never retried).</summary>
        private bool EnsureSkillTree()
        {
            if (skillTree != null) return true;
            if (skillTreeFailed) return false;
            try
            {
                skillTree = new SkillTreeScreen(this);
            }
            catch (Exception e)
            {
                skillTreeFailed = true;
                skillTree = null;
                Debug.LogError("[PainterIO] UI SkillTree failed: " + e);
            }
            return skillTree != null;
        }

        /// <summary>Opens the "Quitter ?" panel (Menu only; closes Options). Deduplicated per frame with HandleBack.</summary>
        public void ShowQuitPanel()
        {
            if (director == null || director.State != GameState.Menu) return;
            if (backFrame == Time.frameCount) return;
            backFrame = Time.frameCount;
            if (skillTreeOpen) CloseSkillTree();
            if (powersOpen) ClosePowers();
            if (optionsOpen) CloseOptions();
            quitOpen = true;
            ApplyVisibility(false);
        }

        public void HideQuitPanel()
        {
            quitOpen = false;
            ApplyVisibility(false);
        }

        public void OpenOptions()
        {
            if (director != null && director.State != GameState.Menu) return;
            quitOpen = false;
            optionsOpen = true;
            if (Settings != null) Settings.OnOpened();
            ApplyVisibility(false);
        }

        public void CloseOptions()
        {
            if (!optionsOpen) return;
            optionsOpen = false;
            SaveData.Flush();
            ApplyVisibility(false);
        }

        /// <summary>Rule v2.0: opens the Powers page (Menu only), in place of the menu content.</summary>
        public void OpenPowers()
        {
            if (director != null && director.State != GameState.Menu) return;
            quitOpen = false;
            optionsOpen = false;
            powersOpen = true;
            if (Powers != null) Powers.OnOpened();
            ApplyVisibility(false);
        }

        /// <summary>Closes the Powers page (the changes were saved as they were made; flushes SaveData).</summary>
        public void ClosePowers()
        {
            if (!powersOpen) return;
            powersOpen = false;
            SaveData.Flush();
            ApplyVisibility(false);
        }

        internal static void RaiseButtonClicked()
        {
            try
            {
                Sfx.PlayUiClick();   // B5's UI click (no-op without Sfx or with sound off)
            }
            catch (Exception e)
            {
                LogSoundOnce(e);
            }
            Action handler = ButtonClicked;
            if (handler == null) return;
            foreach (Delegate d in handler.GetInvocationList())
            {
                try
                {
                    ((Action)d)();
                }
                catch (Exception e)
                {
                    Debug.LogError("[PainterIO] UiRoot.ButtonClicked subscriber failed: " + e);
                }
            }
        }

        internal static void RaiseToastShown(string text)
        {
            try
            {
                Sfx.PlayToastTick();   // B5's toast tick
            }
            catch (Exception e)
            {
                LogSoundOnce(e);
            }
            Action<string> handler = ToastShown;
            if (handler == null) return;
            foreach (Delegate d in handler.GetInvocationList())
            {
                try
                {
                    ((Action<string>)d)(text);
                }
                catch (Exception e)
                {
                    Debug.LogError("[PainterIO] UiRoot.ToastShown subscriber failed: " + e);
                }
            }
        }

        private static bool soundErrorLogged;

        private static void LogSoundOnce(Exception e)
        {
            if (soundErrorLogged) return;
            soundErrorLogged = true;
            Debug.LogWarning("[PainterIO] UI sound failed: " + e.Message);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Director and session events.

        private void OnSessionStarted(GameSession s)
        {
            if (boundSession != null && boundSession != s) boundSession.EventRaised -= OnSimEvent;
            if (s != null)
            {
                s.EventRaised -= OnSimEvent;
                s.EventRaised += OnSimEvent;
            }
            boundSession = s;
            if (Hud != null) Safe("Hud", () => Hud.Bind(s));
            if (Tutorial != null) Safe("Tutorial", () => Tutorial.Bind(s));
        }

        private void OnStateChanged(GameState state)
        {
            if (state != GameState.Menu)
            {
                optionsOpen = false;
                quitOpen = false;
                powersOpen = false;
            }
            if (state == GameState.Results) resultsLeft = false;
            if (state == GameState.Results && director != null && director.InBonusSummary)
            {
                // Rule v2.7: the results of a bonus level are its post-level screen; the results screen (and its tree flag)
                // stay as they are.
                GameDirector d = director;
                if (BonusSummary != null) Safe("BonusSummary", () => BonusSummary.ShowHaul(d.LastBonusHaul, OnBonusSummaryNext));
            }
            else if (state == GameState.Results && Results != null) Safe("Results", () => Results.ShowOutcome(director != null ? director.LastOutcome : null));
            else if (Results != null)
            {
                // Rule v2.1: a counted victory left without the results' main button (Escape / Android back goes straight
                // to the country screen) still shows the skill tree first; the country screen waits under it.
                bool treeDue = false;
                Safe("Results", () => treeDue = Results.TakeTreePending());
                if (treeDue && state == GameState.Menu) OpenSkillTree();
            }
            ApplyVisibility(false);
            // Gate B: never keep a selected Selectable into play, or arrows / WASD would also navigate the UI.
            if (state == GameState.Playing) UiKit.Deselect();
        }

        private void OnPausedChanged(bool paused)
        {
            ApplyVisibility(false);
            if (!paused) UiKit.Deselect();
        }

        private void OnSaveChanged()
        {
            relabelPending = true;
        }

        private void OnSimEvent(SimEvent e)
        {
            GameSession s = director != null ? director.Session : null;
            if (s == null || s != boundSession || s.IsAttract || e == null) return;
            if (s.IsBonusLevel)
            {
                // Rule v2.6: the bonus level HUD alone reacts (the Hud and the tutorial are hidden during the level).
                if (BonusHud != null)
                {
                    try
                    {
                        BonusHud.OnSimEvent(e);
                    }
                    catch (Exception ex)
                    {
                        LogScreenOnce("BonusLevelHud.OnSimEvent", ex);
                    }
                }
                return;
            }
            bool lassoBubble = false;
            if (Tutorial != null)
            {
                try
                {
                    lassoBubble = Tutorial.OnSimEvent(s, e);
                }
                catch (Exception ex)
                {
                    LogScreenOnce("Tutorial.OnSimEvent", ex);
                }
            }
            if (Hud != null)
            {
                try
                {
                    Hud.OnSimEvent(s, e, lassoBubble);
                }
                catch (Exception ex)
                {
                    LogScreenOnce("Hud.OnSimEvent", ex);
                }
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Frame.

        private void Update()
        {
            try
            {
                Keyboard kb = Keyboard.current;
                bool esc = kb != null && kb.escapeKey.wasPressedThisFrame;
                // Only when the state was already Menu last frame: an Escape that just took Results back to the menu
                // (SteeringInput) must not also open the quit panel.
                if (esc && director != null && director.State == GameState.Menu && stateLastFrame == GameState.Menu) HandleBack();
                // PC: Enter or Space presses the main button of the screen on top.
                if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                    HandleConfirm();
            }
            catch (Exception e)
            {
                if (!escapeErrorLogged)
                {
                    escapeErrorLogged = true;
                    Debug.LogError("[PainterIO] UiRoot escape handling failed: " + e);
                }
            }
        }

        private void LateUpdate()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (relabelPending) RelabelAll();
            ApplyVisibility(false);
            for (int i = 0; i < screens.Count; i++)
            {
                UiScreen sc = screens[i];
                try
                {
                    sc.Tick(dt);
                    sc.UpdateFade(dt);
                }
                catch (Exception e)
                {
                    LogScreenOnce(sc.Name, e);
                }
            }
            stateLastFrame = director != null ? director.State : GameState.Boot;
        }

        private void RelabelAll()
        {
            relabelPending = false;
            for (int i = 0; i < screens.Count; i++)
            {
                UiScreen sc = screens[i];
                try
                {
                    sc.Relabel();
                }
                catch (Exception e)
                {
                    LogScreenOnce(sc.Name + ".Relabel", e);
                }
            }
        }

        private void ApplyVisibility(bool instant)
        {
            GameState st = director != null ? director.State : GameState.Boot;
            bool paused = director != null && director.IsPaused;
            if (st != GameState.Menu)
            {
                optionsOpen = false;
                quitOpen = false;
                europeOpen = false;
                powersOpen = false;
            }
            else if (DemoShows("options")) optionsOpen = true;
            else if (DemoShows("powers")) powersOpen = true;
            else if (DemoShows("quit")) quitOpen = true;
            else if (DemoShows("skilltree") && !skillTreeOpen && EnsureSkillTree())
            {
                skillTreeOpen = true;
                skillTreeState = GameState.Menu;
            }
            // The skill tree only lives in the state it was opened in: a state change under it closes it without its callback.
            if (skillTreeOpen && (st != skillTreeState || skillTree == null))
            {
                skillTreeOpen = false;
                skillTreeClosed = null;
            }
            Show(Menu, (st == GameState.Menu || st == GameState.Boot) && !europeOpen && !powersOpen && !skillTreeOpen, instant);
            // The country screen waits for the skill tree to close (its flag reveal plays when it shows).
            Show(europe, st == GameState.Menu && europeOpen && !skillTreeOpen, instant);
            Show(skillTree, skillTreeOpen, instant);
            // Rule v2.6: a bonus level swaps the Hud and the tutorial for its own HUD, and the results for its summary.
            GameSession session = director != null ? director.Session : null;
            bool bonus = session != null && session.IsBonusLevel;
            Show(Hud, st == GameState.Playing && !bonus, instant);
            Show(Tutorial, st == GameState.Playing && !bonus, instant);
            Show(BonusHud, st == GameState.Playing && bonus, instant);
            Show(Results, st == GameState.Results && !bonus, instant);
            Show(BonusSummary, st == GameState.Results && bonus, instant);
            Show(Settings, st == GameState.Menu && optionsOpen, instant);
            Show(Powers, st == GameState.Menu && powersOpen, instant);
            Show(Pause, st == GameState.Playing && (paused || DemoShows("pause")), instant);
            Show(Quit, st == GameState.Menu && quitOpen, instant);
            Show(Fps, SaveData.ShowFps, instant);   // a display option: every state, whatever else is open
            if (Menu != null) Menu.SetInteractable(!optionsOpen && !quitOpen && !europeOpen && !powersOpen && !skillTreeOpen);
        }

        private static void Show(UiScreen s, bool visible, bool instant)
        {
            if (s != null) s.SetVisible(visible, instant);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Construction helpers.

        internal void Register(UiScreen s)
        {
            if (s != null && !screens.Contains(s)) screens.Add(s);
        }

        private void Build(string name, Action build)
        {
            try
            {
                build();
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] UI " + name + " failed: " + e);
            }
        }

        private void Guard(string name, Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] UI " + name + " failed: " + e);
            }
        }

        private void Safe(string name, Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                LogScreenOnce(name, e);
            }
        }

        private void LogScreenOnce(string name, Exception e)
        {
            if (failedScreens.Add(name)) Debug.LogError("[PainterIO] UI " + name + " failed: " + e);
        }

        private static void EnsureEventSystem(Transform parent)
        {
            EventSystem es = EventSystem.current;
            if (es == null) es = FindAnyObjectByType<EventSystem>();
            if (es == null)
            {
                var go = new GameObject("EventSystem");
                go.transform.SetParent(parent, false);
                es = go.AddComponent<EventSystem>();
            }
            var legacy = es.GetComponent<StandaloneInputModule>();
            if (legacy != null) Destroy(legacy);
            if (es.GetComponent<InputSystemUIInputModule>() == null) es.gameObject.AddComponent<InputSystemUIInputModule>();
            es.sendNavigationEvents = false;
        }
    }

    /// <summary>
    /// Base of the code-built screens: one canvas (with CanvasGroup and SafeArea child), shown and hidden with a short alpha
    /// fade by toggling the Canvas and the CanvasGroup only.
    /// </summary>
    public abstract class UiScreen
    {
        public const float FadeSeconds = 0.16f;

        protected readonly UiRoot Root;
        public readonly string Name;
        public readonly Canvas Canvas;
        public readonly CanvasGroup Group;
        public readonly RectTransform Safe;
        public readonly RectTransform CanvasRect;
        private float alpha;

        public bool Visible { get; private set; }

        protected UiScreen(UiRoot root, string name, int sortingOrder)
        {
            Root = root;
            Name = name;
            Canvas = UiKit.CreateCanvas(root.transform, name, sortingOrder, out CanvasGroup group, out RectTransform safe);
            Group = group;
            Safe = safe;
            CanvasRect = (RectTransform)Canvas.transform;
            Canvas.enabled = false;
            Group.alpha = 0f;
            Group.interactable = false;
            Group.blocksRaycasts = false;
            root.Register(this);
        }

        protected GameDirector Director => Root != null ? Root.Director : null;

        protected GameSession Session => Director != null ? Director.Session : null;

        /// <summary>False keeps the screen visible but ignores input (results guard, modal on top).</summary>
        protected virtual bool AcceptsInput => true;

        /// <summary>False for overlays that must never block steering (tutorial).</summary>
        protected virtual bool BlocksRaycasts => true;

        public void SetVisible(bool visible, bool instant)
        {
            if (visible != Visible)
            {
                Visible = visible;
                if (visible)
                {
                    Canvas.enabled = true;
                    OnShow();
                }
                else OnHide();
            }
            if (instant)
            {
                alpha = Visible ? 1f : 0f;
                ApplyAlpha();
            }
        }

        public void UpdateFade(float dt)
        {
            float target = Visible ? 1f : 0f;
            alpha = Mathf.MoveTowards(alpha, target, dt / FadeSeconds);
            ApplyAlpha();
        }

        private void ApplyAlpha()
        {
            Group.alpha = alpha;
            Group.blocksRaycasts = Visible && BlocksRaycasts;
            Group.interactable = Visible && AcceptsInput;
            if (!Visible && alpha <= 0f && Canvas.enabled) Canvas.enabled = false;
        }

        protected virtual void OnShow() { }

        protected virtual void OnHide() { }

        /// <summary>
        /// Enter / Space (UiRoot.HandleConfirm, asked from the top screen down): does what the screen's main button does
        /// (Play, Close, Resume, ...). True when the screen took the key, also when it chose to do nothing with it (a
        /// confirmation of something that cannot be undone never answers the keyboard); false lets the screen under it
        /// have the key (the HUD, the tutorial).
        /// </summary>
        public virtual bool PrimaryAction() => false;

        /// <summary>Clicks a button as the pointer would (click sound, action), if it can be clicked now. False when it cannot.</summary>
        protected static bool Press(UnityEngine.UI.Button button)
        {
            if (button == null || !button.isActiveAndEnabled || !button.IsInteractable()) return false;
            button.onClick.Invoke();
            return true;
        }

        public virtual void Relabel() { }

        public virtual void Tick(float dt) { }
    }
}
