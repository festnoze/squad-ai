// Rule v2.1 (docs/skills/SKILLS_CONTRACT.md): "-skilltreeprobe <dir>" checks the skill tree in a REAL round of a built
// player, with no OS input and without touching the player's save (GameDirector switches to memory-only settings and to
// probe storage keys for the campaign and the tree before anything is read). The probe gives itself a campaign of 14
// conquered countries (42 credits), buys skills through SkillProgress, starts France from the country screen, lets a
// V2 bot brain steer the human pawn (the round runs 8 times faster, 5 minutes of game) and waits for the real results.
// After a real victory it presses the results' main button and checks that the skill tree opens, then that closing it
// shows the country screen; a lost round is played again (MaxRounds). Screenshots: results.png, tree_after_victory.png,
// map_after_tree.png. Every log line starts with "[SkillTreeProbe]"; the last one is PASS or FAIL. Exit code 0 / 1.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    [DefaultExecutionOrder(-500)]
    public sealed class SkillTreeProbe : MonoBehaviour
    {
        public const string Flag = "-skilltreeprobe";
        public const string CampaignKey = "pio.europe.progress.skilltreeprobe";
        public const string SkillsKey = "pio.skills.owned.skilltreeprobe";
        public const int MaxRounds = 8;
        public const float RoundSeconds = 300f;
        public const float FastForward = SimRunner.MaxStepsPerFrame;
        public const float RoundTimeoutSeconds = 240f;

        /// <summary>
        /// What the probe buys, in order, while the credits allow (a plausible first build). Rule v2.13: one entry per
        /// purchase, a repeated id buys the next level of an evolving node.
        /// </summary>
        private static readonly string[] Purchases =
        {
            "conduction", "arc", "coalescence", "selfcross-1", "bonus", "propagation", "conduction", "arc",
            "propagation", "inheritance-1",
        };

        private GameDirector director;
        private string dir;
        private AiController pilot;
        private Simulation pilotedSim;
        private bool piloting;
        private bool done;

        /// <summary>True when the flag is on the command line (GameDirector then isolates the save before anything is read).</summary>
        public static bool Requested => LaunchArgs.Has(Flag);

        /// <summary>The probe component when "-skilltreeprobe &lt;dir&gt;" is on the command line, else null.</summary>
        public static SkillTreeProbe TryCreate(GameDirector d)
        {
            if (!Requested) return null;
            string target = LaunchArgs.Value(Flag);
            if (string.IsNullOrEmpty(target) || target.StartsWith("-", StringComparison.Ordinal))
            {
                Debug.LogError("[SkillTreeProbe] " + Flag + " needs a directory argument");
                return null;
            }
            var go = new GameObject("SkillTreeProbe");
            var probe = go.AddComponent<SkillTreeProbe>();
            probe.director = d;
            probe.dir = Path.GetFullPath(target);
            if (d != null) d.SuppressAutoPause = true;
            Application.runInBackground = true;
            return probe;
        }

        private void Start()
        {
            try { Directory.CreateDirectory(dir); }
            catch (Exception e) { Debug.LogError("[SkillTreeProbe] cannot create " + dir + ": " + e.Message); }
            StartCoroutine(Run());
        }

        private void Update()
        {
            // The round runs as fast as the runner allows; a slow motion of the game takes over while it lasts.
            if (piloting && director != null && director.Session != null && director.State == GameState.Playing)
                director.Session.Runner.TimeScale = FastForward;
        }

        private IEnumerator Run()
        {
            float waitStart = Time.realtimeSinceStartup;
            while (director == null || director.State != GameState.Menu)
            {
                if (Time.realtimeSinceStartup - waitStart > 15f) { Finish(false, "the menu never showed"); yield break; }
                yield return null;
            }
            yield return null;

            // A campaign of 14 conquered countries, in a storage of its own.
            EuropeProgress.ResetProgress();
            for (int k = 0; k < 14; k++)
            {
                IReadOnlyList<string> pool = EuropeProgress.Current.PlayablePool();
                if (pool.Count == 0) break;
                EuropeProgress.RecordWin(pool[0]);
            }
            SkillProgress.Refund();
            SaveData.RoundSeconds = RoundSeconds;
            var bought = new List<string>();
            for (int k = 0; k < Purchases.Length; k++)
            {
                if (SkillProgress.Buy(SkillTree.Find(Purchases[k]))) bought.Add(Purchases[k]);
            }
            Debug.Log("[SkillTreeProbe] campaign won=" + EuropeProgress.Current.WonCount + " earned=" + SkillProgress.CreditsEarned
                      + " left=" + SkillProgress.Credits + " botCredits=" + SkillProgress.BotCredits + " treeOn=" + SkillProgress.TreeOn
                      + " bought=" + string.Join(",", bought));
            if (!SkillProgress.TreeOn) { Finish(false, "the skill tree option is off"); yield break; }
            if (bought.Count == 0) { Finish(false, "no skill could be bought"); yield break; }

            UiRoot ui = UiRoot.Instance;
            for (int round = 1; round <= MaxRounds; round++)
            {
                ui.OpenEurope();
                yield return null;
                yield return null;
                EuropeScreen screen = EuropeScreen.Active;
                if (screen == null || !screen.SelectCode("FR") || !screen.PlaySelected())
                {
                    Finish(false, "the France round did not start from the country screen");
                    yield break;
                }
                GameSession session = director.Session;
                Simulation sim = session.Sim;
                Debug.Log("[SkillTreeProbe] round " + round + " perPlayerSkills=" + sim.PerPlayerSkills + " seed=" + sim.Config.Seed
                          + " duration=" + sim.Config.RoundDuration + " skills=" + session.SkillsKey);
                if (!sim.PerPlayerSkills) { Finish(false, "the round does not play per-player skills"); yield break; }

                // A V2 brain steers the human pawn: it sets the human's ExternalController right before each tick.
                AiTraits traits = AiTraits.Generate(AiArchetype.Conqueror, sim.Config.Seed + 99UL);
                traits.ApplyDifficulty(1.0);
                pilot = new AiController(traits, sim.Config.Seed + 99UL);
                pilotedSim = sim;
                sim.BeforeTick += Pilot;
                piloting = true;
                session.Begin();

                float started = Time.realtimeSinceStartup;
                while (director.State == GameState.Playing)
                {
                    if (Time.realtimeSinceStartup - started > RoundTimeoutSeconds) { Finish(false, "round " + round + " never ended"); yield break; }
                    yield return null;
                }
                piloting = false;
                sim.BeforeTick -= Pilot;
                if (director.State != GameState.Results) { Finish(false, "round " + round + " ended in state " + director.State); yield break; }

                HumanOutcome outcome = director.LastOutcome;
                int rank = outcome != null ? outcome.Rank : -1;
                Debug.Log("[SkillTreeProbe] round " + round + " ended: rank=" + rank + " reason=" + (outcome != null ? outcome.Reason.ToString() : "?")
                          + " simTime=" + sim.Time.ToString("F0") + " won=" + EuropeProgress.Current.WonCount);
                yield return new WaitForSecondsRealtime(ResultsScreen.InputGuardSeconds + 0.4f);
                Button[] buttons = ui.Results.Canvas.GetComponentsInChildren<Button>(true);
                Button main = Array.Find(buttons, b => b.name == "Face" && b.transform.parent.name == "NextCountry");
                Button secondary = Array.Find(buttons, b => b.name == "Replay");
                if (main == null || secondary == null) { Finish(false, "results buttons not found"); yield break; }

                if (rank != 1)
                {
                    // A defeat: the map button must go straight to the country screen, never to the tree.
                    secondary.onClick.Invoke();
                    yield return null;
                    yield return null;
                    if (ui.IsSkillTreeOpen) { Finish(false, "the skill tree opened after a defeat"); yield break; }
                    Debug.Log("[SkillTreeProbe] round " + round + " lost: no tree, back to the country screen; playing again");
                    continue;
                }

                // A real victory: the main button opens the tree before the country screen.
                yield return Shot("results.png");
                main.onClick.Invoke();
                yield return null;
                yield return null;
                if (!ui.IsSkillTreeOpen) { Finish(false, "the skill tree did not open after the victory"); yield break; }
                if (EuropeScreen.Active != null && EuropeScreen.Active.Visible) { Finish(false, "the country screen showed before the tree closed"); yield break; }
                yield return new WaitForSecondsRealtime(0.8f);
                yield return Shot("tree_after_victory.png");
                ui.CloseSkillTree();
                yield return null;
                yield return null;
                if (ui.IsSkillTreeOpen) { Finish(false, "the skill tree did not close"); yield break; }
                if (EuropeScreen.Active == null || !EuropeScreen.Active.Visible) { Finish(false, "the country screen did not show after the tree"); yield break; }
                // The map's opening intro ends first (never a frame in its middle).
                float introWait = Time.realtimeSinceStartup;
                while (EuropeScreen.Active.IntroPlaying && Time.realtimeSinceStartup - introWait < EuropeMapView.IntroSeconds + 5f) yield return null;
                yield return new WaitForSecondsRealtime(0.8f);
                yield return Shot("map_after_tree.png");
                Finish(true, "victory in round " + round + ": results, skill tree, country screen");
                yield break;
            }
            Finish(false, "no victory in " + MaxRounds + " rounds (the flow after a victory was not reached)");
        }

        private void Pilot(Simulation sim)
        {
            if (!piloting || sim != pilotedSim || director == null || director.Session == null) return;
            ExternalController human = director.Session.HumanController;
            int index = director.Session.HumanIndex;
            if (human == null || index < 0 || !sim.Players[index].Alive) return;
            try
            {
                double? heading = pilot.DesiredHeading(sim.View, index);
                if (heading.HasValue) human.Desired = heading;
            }
            catch (Exception e)
            {
                Debug.LogError("[SkillTreeProbe] pilot failed: " + e);
                piloting = false;
            }
        }

        private IEnumerator Shot(string name)
        {
            string path = Path.Combine(dir, name);
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception) { }
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(path);
            float start = Time.realtimeSinceStartup;
            while (!File.Exists(path) && Time.realtimeSinceStartup - start < 5f) yield return null;
            yield return new WaitForSecondsRealtime(0.2f);
            Debug.Log("[SkillTreeProbe] shot " + name + (File.Exists(path) ? "" : " (missing)"));
        }

        private void Finish(bool pass, string detail)
        {
            if (done) return;
            done = true;
            piloting = false;
            Debug.Log("[SkillTreeProbe] " + (pass ? "PASS: " : "FAIL: ") + detail);
            try
            {
                PlayerPrefs.DeleteKey(CampaignKey);
                PlayerPrefs.DeleteKey(SkillsKey);
                PlayerPrefs.Save();
            }
            catch (Exception) { }
            Application.Quit(pass ? 0 : 1);
        }
    }
}
