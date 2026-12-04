// Rule v2.7 (docs/BONUS_LEVEL_PLAN.md section 9): the flow around the bonus level. A level is due ONLY in the results of the
// counted FIRST win that makes the number of conquered countries a multiple of 2: it starts after the 2nd first win, never
// after the 1st nor the 3rd, never after a replay, never from the country screen (no button exists). SUIVANT (or Escape /
// back) on those results starts it without consuming the skill tree that was due; the level hides the Hud and the tutorial
// and shows the bonus HUD; the coins collected reach the wallet at time up (no credit, no stats); the post-level screen is
// shown, and its CONTINUER (or Escape / back) opens the tree when it was due or a credit was bought there, else the country
// screen. Pause MENU in a level pays nothing and nothing is offered later. A stock bought with coins is applied and spent at
// the next country round. Victories are fed through GameDirector.ShowResults(HumanOutcome), the real results path.
// Runs on test storage keys only (bonus, skills and campaign keys set BEFORE any campaign change, SaveData.MemoryOnly),
// restored in the teardown, so the player's own save is never read nor written.
using System;
using System.Collections;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class BonusLevelFlowTests
{
    private const string CampaignKey = "pio.europe.progress.bonusflow-test";
    private const string SkillsKey = "pio.skills.owned.bonusflow-test";
    private const string BonusKey = "pio.bonuslevel.bonusflow-test";

    /// <summary>Real seconds a whole bonus level may take in the test (30 s of sim time, sped up).</summary>
    private const float LevelTimeoutSeconds = 90f;

    /// <summary>Countries next to France, tried in this order for the 2nd and 3rd first wins.</summary>
    private static readonly string[] Neighbours = { "BE", "LU", "DE", "CH", "IT", "ES" };

    // ----------------------------------------------------------------------------------------------------------------
    // 1st win: no level. 2nd first win: SUIVANT, level, coins to the wallet, post-level screen, tree, country screen.
    // Replay: no level. 3rd first win: no level.

    [UnityTest]
    public IEnumerator LevelOnlyAfterTheSecondFirstWin_CoinsReachTheWallet_TreeThenCountryScreen()
    {
        yield return Isolate();
        var root = new GameObject("Bonus level flow test");
        try
        {
            var director = root.AddComponent<GameDirector>();
            UiRoot ui = UiRoot.Instance;
            yield return null;
            yield return null;
            Assert.That(SkillProgress.TreeOn, Is.True, "the skill tree is on by default");
            Assert.That(director.BonusLevelsEnabled, Is.True);
            Assert.That(ui.BonusHud, Is.Not.Null, "the bonus level HUD is built with the other screens");
            Assert.That(ui.BonusSummary, Is.Not.Null, "the post-level screen is built with the other screens");
            ui.OpenEurope();
            yield return null;
            EuropeScreen screen = EuropeScreen.Active;
            Assert.That(screen, Is.Not.Null);
            Assert.That(FindButton(screen.Canvas, b => b.name == "BonusLevel"), Is.Null, "the country screen has no bonus level button");
            Assert.That(director.StartBonusLevel(), Is.False, "nothing is due from the country screen");

            // 1st first win: the tree is due, no bonus level.
            Assert.That(PlayAndWin(director, screen, "FR"), Is.True);
            Assert.That(EuropeProgress.Current.WonCount, Is.EqualTo(1));
            Assert.That(director.BonusLevelDue, Is.False, "one first win earns no bonus level");
            yield return PressResultsNext(ui);
            Assert.That(director.InBonusLevel, Is.False, "no bonus level after the 1st win");
            Assert.That(ui.IsSkillTreeOpen, Is.True, "the tree that was due opens");
            ui.CloseSkillTree();
            yield return null;
            Assert.That(director.State, Is.EqualTo(GameState.Menu));
            Assert.That(EuropeScreen.Active.Visible, Is.True);

            // 2nd first win: SUIVANT starts the level, the tree that was due waits.
            string second = FirstPlayable(Neighbours, false);
            Assert.That(second, Is.Not.Null, "a neighbour of France is unlocked");
            Assert.That(PlayAndWin(director, screen, second), Is.True);
            Assert.That(EuropeProgress.Current.WonCount, Is.EqualTo(2));
            Assert.That(director.BonusLevelDue, Is.True, "the 2nd first win earns a bonus level");
            Assert.That(director.DueBonusLevelIndex, Is.EqualTo(0));
            Assert.That(ui.Results.TreePending, Is.True, "a counted victory in tree mode makes the tree due");
            int roundsPlayed = SaveData.RoundsPlayed;
            int creditsBefore = SkillProgress.Credits;
            int coinsBefore = BonusLevelProgress.Coins;
            yield return PressResultsNext(ui);

            Assert.That(director.State, Is.EqualTo(GameState.Playing), "SUIVANT starts the bonus level");
            Assert.That(director.InBonusLevel, Is.True);
            GameSession level = director.Session;
            Assert.That(level.IsBonusLevel, Is.True);
            Assert.That(level.CountsForStats, Is.False);
            Assert.That(level.BonusLevelIndex, Is.EqualTo(0));
            Assert.That(level.AwaitingStart, Is.True, "the level waits at the ready gate (intro card)");
            Assert.That(director.BonusTreeDue, Is.True, "the tree that was due after the victory is handed to the level");
            Assert.That(director.BonusLevelDue, Is.False, "the due level is being played: it is never offered again");
            Assert.That(ui.IsSkillTreeOpen, Is.False, "the tree does not open before the bonus level");
            Assert.That(ui.Hud.Visible, Is.False, "the Hud is hidden during a bonus level");
            Assert.That(ui.Tutorial.Visible, Is.False, "the tutorial is hidden during a bonus level");
            Assert.That(ui.BonusHud.Visible, Is.True, "the bonus HUD shows");
            Assert.That(ui.Results.Visible, Is.False);
            Assert.That(AdDirector.InterstitialDue, Is.False, "no interstitial is left due around the bonus level");
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(coinsBefore), "nothing is paid before the end");

            // Steering collects coins; the level runs to time up, however many coins are picked.
            int picked = 0;
            level.EventRaised += e =>
            {
                if (e != null && e.Type == SimEventType.CollectiblePicked && e.Player == level.HumanIndex) picked++;
            };
            Simulation sim = level.Sim;
            Assert.That(sim.Collectibles.Count, Is.GreaterThan(0), "the bonus field has coins");
            Action<Simulation> pilot = s => Steer(level, s);
            sim.BeforeTick += pilot;
            level.Runner.TimeScale = 3f;
            level.HumanController.Desired = 0.0;   // a steering input opens the gate
            float started = Time.realtimeSinceStartup;
            while (director.State == GameState.Playing && Time.realtimeSinceStartup - started < LevelTimeoutSeconds) yield return null;
            sim.BeforeTick -= pilot;
            yield return null;

            Assert.That(director.State, Is.EqualTo(GameState.Results), "the level ends by itself");
            Assert.That(sim.Ended, Is.True);
            Assert.That(sim.Time, Is.GreaterThanOrEqualTo(sim.Config.RoundDuration - 0.05), "the level ends at time up only");
            Assert.That(director.InBonusSummary, Is.True);
            Assert.That(ui.BonusSummary.Visible, Is.True, "the post-level screen replaces the results");
            Assert.That(ui.Results.Visible, Is.False);
            Assert.That(ui.BonusHud.Visible, Is.False);
            BonusHaul haul = director.LastBonusHaul;
            Assert.That(picked, Is.GreaterThanOrEqualTo(1), "steering toward the coins collects some");
            Assert.That(haul.LevelIndex, Is.EqualTo(0));
            Assert.That(haul.Coins, Is.EqualTo(picked), "the haul is what was picked");
            Assert.That(haul.CoinsOnField, Is.GreaterThanOrEqualTo(haul.Coins));
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(coinsBefore + haul.Coins), "the coins reach the wallet at time up");
            Assert.That(SkillProgress.Credits, Is.EqualTo(creditsBefore), "coins are not credits");
            Assert.That(SaveData.RoundsPlayed, Is.EqualTo(roundsPlayed), "a bonus level is not a played round");
            Assert.That(EuropeProgress.Current.WonCount, Is.EqualTo(2), "a bonus level is not a campaign round");
            Assert.That(AdDirector.InterstitialDue, Is.False, "no interstitial after the post-level screen");

            // CONTINUER: the tree was due, so it opens; the country screen follows when it closes.
            yield return new WaitForSecondsRealtime(BonusSummaryScreen.InputGuardSeconds + 0.2f);
            Assert.That(ui.BonusSummary.PressNext(), Is.True, "CONTINUER");
            yield return null;
            Assert.That(ui.IsSkillTreeOpen, Is.True, "the tree that was due opens after the post-level screen");
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(coinsBefore + haul.Coins), "leaving the screen pays nothing more");
            ui.CloseSkillTree();
            yield return null;
            Assert.That(director.State, Is.EqualTo(GameState.Menu));
            Assert.That(EuropeScreen.Active.Visible, Is.True, "the country screen follows the tree");
            Assert.That(director.StartBonusLevel(), Is.False, "the level is not offered again from the country screen");

            // Replay of a won country at an even count: no level.
            Assert.That(PlayAndWin(director, screen, "FR"), Is.True);
            Assert.That(EuropeProgress.Current.WonCount, Is.EqualTo(2), "a replay conquers nothing new");
            Assert.That(director.BonusLevelDue, Is.False, "a replay never gives a bonus level");
            yield return PressResultsNext(ui);
            Assert.That(director.InBonusLevel, Is.False, "no bonus level after a replay");
            if (ui.IsSkillTreeOpen)
            {
                ui.CloseSkillTree();
                yield return null;
            }
            Assert.That(director.State, Is.EqualTo(GameState.Menu));

            // 3rd first win: no level.
            string third = FirstPlayable(Neighbours, false);
            Assert.That(third, Is.Not.Null, "another neighbour of France is unlocked");
            Assert.That(PlayAndWin(director, screen, third), Is.True);
            Assert.That(EuropeProgress.Current.WonCount, Is.EqualTo(3));
            Assert.That(director.BonusLevelDue, Is.False, "the 3rd first win earns no bonus level");
            yield return PressResultsNext(ui);
            Assert.That(director.InBonusLevel, Is.False, "no bonus level after the 3rd win");
            if (ui.IsSkillTreeOpen)
            {
                ui.CloseSkillTree();
                yield return null;
            }
            Assert.That(director.State, Is.EqualTo(GameState.Menu));
        }
        finally
        {
            Object.Destroy(root);
            Restore();
        }
        yield return null;
    }

    // ----------------------------------------------------------------------------------------------------------------
    // Escape on the victory results starts the level; pause MENU loses it; the post-level screen goes to the tree only when
    // it was due or a credit was bought there; a stock bought with coins is spent at the next country round.

    [UnityTest]
    public IEnumerator EscapeStartsTheLevel_PauseMenuLosesIt_CreditBoughtOpensTheTree_StockIsSpent()
    {
        yield return Isolate();
        var root = new GameObject("Bonus level escape test");
        try
        {
            var director = root.AddComponent<GameDirector>();
            UiRoot ui = UiRoot.Instance;
            yield return null;
            yield return null;

            // Nothing due: StartBonusLevel refuses; forced it plays (the -bonuslevel path); leaving it pays nothing.
            Assert.That(director.StartBonusLevel(), Is.False, "nothing is due");
            Assert.That(director.StartBonusLevel(true), Is.True, "forced (-bonuslevel, tests)");
            Assert.That(director.InBonusLevel, Is.True);
            Assert.That(director.BonusTreeDue, Is.False);
            director.ToMenu();
            yield return null;
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(0), "leaving a level unfinished pays nothing");

            // The 2nd first win; Escape / back on its results starts the level, as SUIVANT does.
            EuropeProgress.RecordWin("FR");
            ui.OpenEurope();
            yield return null;
            EuropeScreen screen = EuropeScreen.Active;
            string second = FirstPlayable(Neighbours, false);
            Assert.That(second, Is.Not.Null);
            Assert.That(PlayAndWin(director, screen, second), Is.True);
            Assert.That(director.BonusLevelDue, Is.True);
            yield return null;
            director.ToCountryScreen();   // what SteeringInput does on Escape / Android back in Results
            yield return null;
            Assert.That(director.InBonusLevel, Is.True, "Escape on the victory results starts the due level");
            Assert.That(director.BonusTreeDue, Is.True);
            Assert.That(ui.IsSkillTreeOpen, Is.False);

            // Collect a little, then pause: no RECOMMENCER; MENU leaves the level unpaid, and it is lost.
            GameSession level = director.Session;
            Simulation sim = level.Sim;
            Action<Simulation> pilot = s => Steer(level, s);
            sim.BeforeTick += pilot;
            level.Runner.TimeScale = 3f;
            level.HumanController.Desired = 0.0;
            float steerUntil = Time.realtimeSinceStartup + 1.5f;
            while (director.InBonusLevel && Time.realtimeSinceStartup < steerUntil) yield return null;
            sim.BeforeTick -= pilot;
            Assert.That(director.InBonusLevel, Is.True, "the level is still running");
            director.SetPaused(true);
            yield return null;
            Assert.That(ui.Pause.Visible, Is.True);
            Assert.That(ui.Pause.RestartShown, Is.False, "no RECOMMENCER during a bonus level");
            Button menu = FindButton(ui.Pause.Canvas, b => b.name == "Menu");
            Assert.That(menu, Is.Not.Null, "the pause MENU button");
            menu.onClick.Invoke();
            yield return null;
            Assert.That(director.State, Is.EqualTo(GameState.Menu));
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(0), "MENU pays nothing, whatever was picked");
            Assert.That(director.BonusLevelDue, Is.False);
            Assert.That(director.StartBonusLevel(), Is.False, "the left level is lost: nothing to start");

            // No catch-up: the next counted victory (a replay) offers nothing.
            ui.OpenEurope();
            yield return null;
            Assert.That(PlayAndWin(director, screen, "FR"), Is.True);
            Assert.That(director.BonusLevelDue, Is.False, "an earlier victory never gives a level later");
            director.ToCountryScreen();
            yield return null;
            Assert.That(director.InBonusLevel, Is.False);
            if (ui.IsSkillTreeOpen)
            {
                ui.CloseSkillTree();
                yield return null;
            }
            Assert.That(director.State, Is.EqualTo(GameState.Menu));

            // A level with no tree due and nothing bought: Escape on the post-level screen goes to the country screen.
            yield return PlayForcedLevelToTimeUp(director);
            Assert.That(director.InBonusSummary, Is.True, "time up shows the post-level screen");
            Assert.That(ui.BonusSummary.Visible, Is.True);
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(director.LastBonusHaul.Coins), "the haul reaches the wallet");
            Assert.That(ui.BonusSummary.BoughtCreditSinceShown, Is.False);
            director.ToCountryScreen();   // Escape / back = CONTINUER
            yield return null;
            Assert.That(ui.IsSkillTreeOpen, Is.False, "no tree due, no credit bought: no tree");
            Assert.That(director.State, Is.EqualTo(GameState.Menu));
            Assert.That(EuropeScreen.Active.Visible, Is.True, "the post-level screen goes on to the country screen");

            // A level after which a credit is bought on the post-level screen: CONTINUER opens the tree.
            yield return PlayForcedLevelToTimeUp(director);
            Assert.That(director.InBonusSummary, Is.True);
            int credits = SkillProgress.Credits;
            BonusLevelProgress.SetCoins(BonusLevelProgress.PriceOf(BonusOffer.Credit));
            Assert.That(BonusLevelProgress.CanBuy(BonusOffer.Credit), Is.True);
            Assert.That(BonusLevelProgress.Buy(BonusOffer.Credit), Is.True, "a credit bought with coins");
            yield return null;
            Assert.That(SkillProgress.Credits, Is.EqualTo(credits + 1), "the bought credit reaches the skill tree");
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(0));
            Assert.That(ui.BonusSummary.BoughtCreditSinceShown, Is.True, "the post-level screen saw the credit bought");
            yield return new WaitForSecondsRealtime(BonusSummaryScreen.InputGuardSeconds + 0.2f);
            Assert.That(ui.BonusSummary.PressNext(), Is.True, "CONTINUER");
            yield return null;
            Assert.That(ui.IsSkillTreeOpen, Is.True, "a credit bought on the post-level screen opens the tree");
            ui.CloseSkillTree();
            yield return null;
            Assert.That(director.State, Is.EqualTo(GameState.Menu));
            Assert.That(EuropeScreen.Active.Visible, Is.True, "the country screen follows the tree");

            // Packs bought with coins: the stock line shows; the next country round carries the stock and spends it at
            // its first Begin.
            Assert.That(screen.StockLineShown, Is.False, "no stock yet");
            BonusLevelProgress.SetCoins(BonusLevelProgress.PriceOf(BonusOffer.SpeedPack) + BonusLevelProgress.PriceOf(BonusOffer.ShieldPack));
            Assert.That(BonusLevelProgress.Buy(BonusOffer.SpeedPack), Is.True, "a speed pack");
            Assert.That(BonusLevelProgress.Buy(BonusOffer.ShieldPack), Is.True, "an immunity pack");
            Assert.That(BonusLevelProgress.Coins, Is.EqualTo(0));
            int boost = BonusLevelProgress.BoostStock;
            int shield = BonusLevelProgress.ShieldStock;
            Assert.That(boost, Is.EqualTo(BonusLevelRules.SpeedPackSeconds));
            Assert.That(shield, Is.EqualTo(BonusLevelRules.ShieldPackSeconds));
            yield return null;
            Assert.That(screen.StockLineShown, Is.True, "the stock line shows while a stock waits");
            Assert.That(screen.SelectCode("FR"), Is.True);
            Assert.That(screen.PlaySelected(), Is.True);
            GameSession round = director.Session;
            Assert.That(round.IsBonusLevel, Is.False);
            Assert.That(round.StartBoostSeconds, Is.EqualTo(boost), "the round carries the boost stock");
            Assert.That(round.StartShieldSeconds, Is.EqualTo(shield), "the round carries the shield stock");
            Assert.That(round.AwaitingStart, Is.True);
            yield return null;
            Assert.That(BonusLevelProgress.HasStock, Is.True, "the stock is kept while the round waits at the gate");
            round.HumanController.Desired = 0.0;   // the first steering input: Begin
            yield return null;
            yield return null;
            Assert.That(round.AwaitingStart, Is.False);
            Assert.That(BonusLevelProgress.HasStock, Is.False, "the first Begin spends the stock");
            Assert.That(round.Sim.Players[round.HumanIndex].BoostEnd, Is.EqualTo((double)boost).Within(1e-9));
            Assert.That(round.Sim.Players[round.HumanIndex].ShieldEnd, Is.EqualTo((double)shield).Within(1e-9));
        }
        finally
        {
            Object.Destroy(root);
            Restore();
        }
        yield return null;
    }

    // ----------------------------------------------------------------------------------------------------------------
    // Helpers.

    /// <summary>Destroys a live director, then points every progress at an empty test key (bonus and skills FIRST).</summary>
    private static IEnumerator Isolate()
    {
        if (GameDirector.Instance != null)
        {
            Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        SaveData.MemoryOnly = true;   // options and stats never reach the player's PlayerPrefs
        PlayerPrefs.DeleteKey(BonusKey);
        PlayerPrefs.DeleteKey(SkillsKey);
        PlayerPrefs.DeleteKey(CampaignKey);
        BonusLevelProgress.StorageKey = BonusKey;
        SkillProgress.StorageKey = SkillsKey;
        EuropeProgress.StorageKey = CampaignKey;
        EuropeProgress.ResetProgress();
        BonusLevelProgress.Reset();
        SaveData.ResetTestSettings();
        BonusLevelSession.ForcedMode = BonusLevelMode.Field;   // these flows play the open field of rule v2.7 (v2.11 added other games)
    }

    /// <summary>Empties the test keys (the campaign reset still lands on the test bonus key), then restores the real keys.</summary>
    private static void Restore()
    {
        BonusLevelSession.ForcedMode = null;
        EuropeProgress.ResetProgress();
        BonusLevelProgress.Reset();
        PlayerPrefs.DeleteKey(CampaignKey);
        PlayerPrefs.DeleteKey(SkillsKey);
        PlayerPrefs.DeleteKey(BonusKey);
        EuropeProgress.StorageKey = null;
        SkillProgress.StorageKey = null;
        BonusLevelProgress.StorageKey = null;
        SaveData.MemoryOnly = false;
    }

    /// <summary>
    /// Plays the country from the country screen and ends the round as a victory through the real results path
    /// (GameDirector.ShowResults with a rank 1 outcome: stats, campaign, due bonus level, ads). False when it could not.
    /// </summary>
    private static bool PlayAndWin(GameDirector director, EuropeScreen screen, string code)
    {
        if (!screen.SelectCode(code) || !screen.PlaySelected()) return false;
        if (director.State != GameState.Playing || director.Session == null || director.Session.IsBonusLevel) return false;
        director.ShowResults(new HumanOutcome { Rank = 1, Reason = RoundEndReason.Conquest });
        return director.State == GameState.Results;
    }

    /// <summary>Waits for the input guard of the results, then clicks their main button ("SUIVANT" after a victory).</summary>
    private static IEnumerator PressResultsNext(UiRoot ui)
    {
        yield return new WaitForSecondsRealtime(ResultsScreen.InputGuardSeconds + 0.15f);
        Button main = FindButton(ui.Results.Canvas, b => b.name == "Face" && b.transform.parent.name == "NextCountry");
        Assert.That(main, Is.Not.Null, "the results main button");
        main.onClick.Invoke();
        yield return null;
    }

    /// <summary>A forced bonus level from the menu, no steering (the gate opens by itself), sped up to time up.</summary>
    private static IEnumerator PlayForcedLevelToTimeUp(GameDirector director)
    {
        Assert.That(director.StartBonusLevel(true), Is.True, "a forced level starts from the menu");
        Assert.That(director.BonusTreeDue, Is.False, "a forced level has no tree due");
        GameSession level = director.Session;
        level.Runner.TimeScale = 8f;
        float started = Time.realtimeSinceStartup;
        while (director.State == GameState.Playing && Time.realtimeSinceStartup - started < LevelTimeoutSeconds) yield return null;
        yield return null;
    }

    /// <summary>The first code of the list that can be played (not locked); with won false, also not won yet.</summary>
    private static string FirstPlayable(string[] codes, bool won)
    {
        foreach (string code in codes)
        {
            CountryProgress state = EuropeProgress.Current.StateOf(code);
            if (state == CountryProgress.Locked) continue;
            if (!won && state == CountryProgress.Won) continue;
            return code;
        }
        return null;
    }

    private static Button FindButton(Canvas canvas, Predicate<Button> match)
    {
        Button[] buttons = canvas.GetComponentsInChildren<Button>(true);
        return Array.Find(buttons, match);
    }

    /// <summary>
    /// Before each tick: heads for the coin that is cheapest to reach (distance, weighted by how far it lies off the current
    /// heading, so the pawn does not circle around a coin it just missed).
    /// </summary>
    private static void Steer(GameSession level, Simulation sim)
    {
        int h = level.HumanIndex;
        if (h < 0 || level.HumanController == null) return;
        PlayerState p = sim.Players[h];
        if (!p.Alive) return;
        double bestCost = double.MaxValue, bestHeading = p.Heading;
        foreach (Collectible c in sim.Collectibles)
        {
            if (c.Taken) continue;
            double dx = c.Pos.X - p.Pos.X, dy = c.Pos.Y - p.Pos.Y;
            double heading = Math.Atan2(dy, dx);
            double off = Math.Abs(Math.IEEERemainder(heading - p.Heading, 2.0 * Math.PI));
            double cost = Math.Sqrt(dx * dx + dy * dy) * (1.0 + off);
            if (cost < bestCost)
            {
                bestCost = cost;
                bestHeading = heading;
            }
        }
        level.HumanController.Desired = bestHeading;
    }
}
