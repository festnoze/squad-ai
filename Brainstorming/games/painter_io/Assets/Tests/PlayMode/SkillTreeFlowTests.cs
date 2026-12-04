// Rule v2.1 (docs/skills/SKILLS_CONTRACT.md): the skill tree is reachable from the home screen and opens after a counted
// victory (never after a defeat, never with the option off); a purchase changes the human's skills of the next round and
// the opponents draw skills of their own without the shared field bonuses. Runs on test storage keys only.
using System.Collections;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class SkillTreeFlowTests
{
    private const string CampaignKey = "pio.europe.progress.skilltree-test";
    private const string SkillsKey = "pio.skills.owned.skilltree-test";

    [UnityTest]
    public IEnumerator TreeOpensFromTheMenuAndAfterAVictory()
    {
        if (GameDirector.Instance != null)
        {
            Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        EuropeProgress.StorageKey = CampaignKey;
        EuropeProgress.ResetProgress();
        PlayerPrefs.DeleteKey(SkillsKey);
        SkillProgress.StorageKey = SkillsKey;
        SaveData.MemoryOnly = true;   // options and stats never reach the player's PlayerPrefs
        SaveData.ResetTestSettings();
        var root = new GameObject("Skill tree flow test");
        try
        {
            var director = root.AddComponent<GameDirector>();
            director.BonusLevelsEnabled = false;   // this test follows the tree alone; the bonus level before it is BonusLevelFlowTests' subject
            UiRoot ui = UiRoot.Instance;
            Assert.That(SkillProgress.TreeOn, Is.True, "the skill tree is on by default");
            Assert.That(SkillProgress.BiomeMixOn, Is.False, "the biome mix is off by default");
            yield return null;
            yield return null;

            // 1. The home screen button opens the tree; closing it gives the menu back.
            Button[] menuButtons = ui.Menu.Canvas.GetComponentsInChildren<Button>(true);
            Button treeButton = System.Array.Find(menuButtons, b => b.name == "Face" && b.transform.parent.name == "SkillTree");
            Assert.That(treeButton, Is.Not.Null, "the home screen has a skill tree button");
            Assert.That(treeButton.transform.parent.gameObject.activeSelf, Is.True, "shown in skill tree mode");
            treeButton.onClick.Invoke();
            yield return null;
            Assert.That(ui.IsSkillTreeOpen, Is.True, "the button opens the tree");
            Assert.That(ui.Tree, Is.Not.Null);
            SkillNode conduction = SkillTree.Find("conduction");
            Assert.That(SkillProgress.Credits, Is.EqualTo(0), "a new campaign has no credit");
            Assert.That(PowerSettings.BotDifficulty(), Is.EqualTo(0.0), "rule v2.2: the first country is played at 0 percent");
            Assert.That(SkillProgress.CanBuy(conduction), Is.False);
            ui.Tree.OpenCard(conduction);   // every node can be opened, affordable or not
            yield return null;
            Assert.That(ui.Tree.CardOpen, Is.True);
            ui.CloseSkillTree();
            yield return null;
            Assert.That(ui.IsSkillTreeOpen, Is.False);
            Assert.That(ui.Menu.Visible, Is.True);

            // 2. A first win gives the credits of one level of a start node (rule v2.13: Vitesse interne level 1).
            EuropeProgress.RecordWin("FR");
            Assert.That(SkillProgress.Credits, Is.EqualTo(SkillTree.CreditsPerWin));
            int countries = EuropeCatalog.Load().countries.Length;
            Assert.That(PowerSettings.BotDifficulty(), Is.EqualTo(1.0 / (countries - 1)).Within(1e-9), "each conquest raises the difficulty");
            Assert.That(PowerSettings.AutoDifficultyActive(), Is.True);
            Assert.That(SkillProgress.StateOf(conduction), Is.EqualTo(SkillState.Available));
            Assert.That(SkillProgress.Buy(conduction), Is.True);
            Assert.That(SkillProgress.Credits, Is.EqualTo(0));
            Assert.That(SkillProgress.StateOf(conduction), Is.EqualTo(SkillState.Owned));
            Assert.That(SkillProgress.LevelOf(conduction), Is.EqualTo(1));
            Assert.That(SkillProgress.CanBuy(conduction), Is.False, "level 2 costs 3 more credits");

            // 3. A country round plays each participant's own skills; no field bonus exists while the human owns none.
            ui.OpenEurope();
            yield return null;
            EuropeScreen screen = EuropeScreen.Active;
            Assert.That(screen.SelectCode("FR"), Is.True);
            Assert.That(screen.PlaySelected(), Is.True);
            Assert.That(director.State, Is.EqualTo(GameState.Playing));
            Simulation sim = director.Session.Sim;
            Assert.That(sim.PerPlayerSkills, Is.True, "a tree round gives every player its own skills");
            Assert.That(sim.Config.Skills[0].HomeSpeedFactor, Is.EqualTo(1.2).Within(1e-9), "the human plays what it bought (rule v2.13: 1 + 0.2 n)");
            Assert.That(sim.Config.Skills[0].SelfCross, Is.False);
            for (int i = 1; i < sim.Players.Count; i++)
            {
                Assert.That(sim.Config.Skills[i], Is.Not.Null);
                Assert.That(sim.Config.Skills[i].HasBoost || sim.Config.Skills[i].HasShield, Is.False, "bonuses are the human's shared skills");
            }
            Assert.That(sim.Config.BonusesEnabled, Is.False);

            // 4. A defeat never opens the tree.
            director.ShowResults();
            ui.Results.ShowOutcome(new HumanOutcome { Rank = 2, Reason = RoundEndReason.TimeUp });
            yield return new WaitForSecondsRealtime(ResultsScreen.InputGuardSeconds + 0.15f);
            Button[] resultButtons = ui.Results.Canvas.GetComponentsInChildren<Button>(true);
            Button secondary = System.Array.Find(resultButtons, b => b.name == "Replay");
            Button main = System.Array.Find(resultButtons, b => b.name == "Face" && b.transform.parent.name == "NextCountry");
            secondary.onClick.Invoke();   // "RETOUR" after a defeat
            yield return null;
            Assert.That(ui.IsSkillTreeOpen, Is.False, "no tree after a defeat");
            Assert.That(director.State, Is.EqualTo(GameState.Menu));
            Assert.That(EuropeScreen.Active.Visible, Is.True);

            // 5. A victory opens the tree before the country screen.
            Assert.That(screen.PlaySelected(), Is.True);
            director.ShowResults();
            ui.Results.ShowOutcome(new HumanOutcome { Rank = 1, Reason = RoundEndReason.Conquest });
            yield return new WaitForSecondsRealtime(ResultsScreen.InputGuardSeconds + 0.15f);
            main.onClick.Invoke();   // "PAYS SUIVANT" after a victory
            yield return null;
            Assert.That(ui.IsSkillTreeOpen, Is.True, "the tree opens after a victory");
            Assert.That(EuropeScreen.Active.Visible, Is.False, "the country screen waits for the tree");
            ui.CloseSkillTree();
            yield return null;
            Assert.That(ui.IsSkillTreeOpen, Is.False);
            Assert.That(director.State, Is.EqualTo(GameState.Menu));
            Assert.That(EuropeScreen.Active.Visible, Is.True, "closing the tree shows the country screen");

            // 6. With the option off the victory goes straight to the country screen and the round plays the page's rules.
            SkillProgress.TreeOn = false;
            yield return null;
            Assert.That(treeButton.transform.parent.gameObject.activeSelf, Is.False, "no home button with the option off");
            Assert.That(PowerSettings.AutoDifficultyActive(), Is.False);
            Assert.That(PowerSettings.BotDifficulty(), Is.EqualTo(PowerSettings.GetValue(PowerIds.BotDifficulty, PowerIds.Percent) / 100.0),
                        "tree off: the difficulty is the page's percentage");
            Assert.That(screen.PlaySelected(), Is.True);
            Assert.That(director.Session.Sim.PerPlayerSkills, Is.False, "the page's switches apply to everyone");
            director.ShowResults();
            ui.Results.ShowOutcome(new HumanOutcome { Rank = 1, Reason = RoundEndReason.Conquest });
            yield return new WaitForSecondsRealtime(ResultsScreen.InputGuardSeconds + 0.15f);
            main.onClick.Invoke();
            yield return null;
            Assert.That(ui.IsSkillTreeOpen, Is.False);
            Assert.That(EuropeScreen.Active.Visible, Is.True);
        }
        finally
        {
            Object.Destroy(root);
            EuropeProgress.ResetProgress();
            PlayerPrefs.DeleteKey(CampaignKey);
            PlayerPrefs.DeleteKey(SkillsKey);
            EuropeProgress.StorageKey = null;
            SkillProgress.StorageKey = null;
            SaveData.MemoryOnly = false;
        }
        yield return null;
    }

    // Rule v2.13 (EVOLVING_SKILLS section 7). The card of an EVOLVING node: its main button reads "Acheter" at level 0 and
    // "Améliorer" afterwards and buys one level, and the card stays open on the new level (it closed after a purchase
    // before rule v2.13: the line "current -> next" now moves under the player's eyes); a SEPARATE button refunds one level
    // (it was the same button, turned into Refund when the node could not be bought): at once while the node stays at
    // level 1 or more or nothing needs it (the card stays open), after a confirmation listing everything that goes with it
    // when it goes back to level 0. Cancel goes back to the card; Refund closes the confirmation and the card. The card of
    // a UNIQUE node is as before: Buy, then Refund on the same button, the card closing after each.
    [UnityTest]
    public IEnumerator CardRefundsOneNodeAndAsksWhenOthersNeedIt()
    {
        if (GameDirector.Instance != null)
        {
            Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        EuropeProgress.StorageKey = CampaignKey;
        EuropeProgress.ResetProgress();
        PlayerPrefs.DeleteKey(SkillsKey);
        SkillProgress.StorageKey = SkillsKey;
        SaveData.MemoryOnly = true;
        SaveData.ResetTestSettings();
        var root = new GameObject("Skill tree refund test");
        try
        {
            root.AddComponent<GameDirector>();
            UiRoot ui = UiRoot.Instance;
            yield return null;
            foreach (string code in new[] { "FR", "BE", "LU", "DE", "CH" }) EuropeProgress.RecordWin(code);
            int earned = 5 * SkillTree.CreditsPerWin;   // 15
            // Rule v2.13: the Bonus node (6 per level) and two lines that need it (3 and 4 per level).
            SkillNode bonus = SkillTree.Find("bonus"), boost = SkillTree.Find("boost-duration"), shield = SkillTree.Find("shield-duration");
            Assert.That(earned, Is.EqualTo(2 * bonus.Cost + boost.Cost), "two bonus levels and a speed bonus level spend every credit");
            ui.OpenSkillTree();
            yield return null;
            SkillTreeScreen tree = ui.Tree;

            // An available evolving node: "Acheter", no refund button; the main button buys a level and the card stays open.
            SkillTreeCard card = tree.Card;
            tree.OpenCard(bonus);
            yield return null;
            Assert.That(card.ActionLabel, Is.EqualTo("Acheter"));
            Assert.That(card.RefundShown, Is.False, "nothing to refund at level 0");
            card.ActionButton.onClick.Invoke();
            Assert.That(SkillProgress.LevelOf(bonus), Is.EqualTo(1), "the button of an available node buys it");
            Assert.That(tree.CardOpen, Is.True, "the card of an evolving node stays open on its new level");
            Assert.That(card.ActionLabel, Is.EqualTo("Améliorer"));
            Assert.That(card.Subtitle, Does.EndWith("Niveau 1"));
            Assert.That(card.RefundShown, Is.True);
            card.ActionButton.onClick.Invoke();
            Assert.That(SkillProgress.LevelOf(bonus), Is.EqualTo(2), "Améliorer raises the level again");
            Assert.That(card.CurrentValue, Is.EqualTo("20 s"));
            Assert.That(card.NextValue, Is.EqualTo("15 s"));
            Assert.That(SkillProgress.Buy(boost), Is.True);
            Assert.That(SkillProgress.Credits, Is.EqualTo(0));
            Assert.That(card.ActionButton.interactable, Is.False, "not enough credits for another level: the disabled look");
            Assert.That(card.ActionShown, Is.True, "still shown (the field bonus has no safety stop since 2026-12-04)");

            // The refund button gives one level of a node at level 2 back at once (nothing loses its prerequisite); the
            // card stays open on level 1.
            Assert.That(SkillProgress.RefundValue(bonus), Is.EqualTo(bonus.Cost), "one level");
            card.RefundButton.onClick.Invoke();
            Assert.That(tree.NodeRefund.IsOpen, Is.False);
            Assert.That(tree.CardOpen, Is.True, "the card stays open after one level refunded");
            Assert.That(SkillProgress.LevelOf(bonus), Is.EqualTo(1));
            Assert.That(SkillProgress.LevelOf(boost), Is.EqualTo(1), "the other nodes stay");
            Assert.That(SkillProgress.Credits, Is.EqualTo(bonus.Cost));
            Assert.That(SkillProgress.Buy(shield), Is.True);
            Assert.That(SkillProgress.Credits, Is.EqualTo(bonus.Cost - shield.Cost));

            // The last level of a node others need: the confirmation lists them all and shows the total; nothing is refunded yet.
            card.RefundButton.onClick.Invoke();
            Assert.That(tree.NodeRefund.IsOpen, Is.True, "the bonus lines need the bonus node: the refund asks first");
            Assert.That(tree.CardOpen, Is.True, "the card stays under the confirmation");
            Assert.That(tree.NodeRefund.Nodes.Count, Is.EqualTo(3));
            Assert.That(tree.NodeRefund.Nodes[0].Id, Is.EqualTo("bonus"));
            Assert.That(tree.NodeRefund.Nodes[1].Id, Is.EqualTo("boost-duration"));
            Assert.That(tree.NodeRefund.Nodes[2].Id, Is.EqualTo("shield-duration"));
            Assert.That(tree.NodeRefund.Total, Is.EqualTo(bonus.Cost + boost.Cost + shield.Cost));
            Assert.That(SkillProgress.Owns("bonus"), Is.True);

            // Cancel: back to the card, nothing changed.
            tree.NodeRefund.CancelButton.onClick.Invoke();
            Assert.That(tree.NodeRefund.IsOpen, Is.False);
            Assert.That(tree.CardOpen, Is.True, "cancel goes back to the card");
            Assert.That(SkillProgress.Owns("boost-duration"), Is.True);

            // Refund: everything listed is given back, the confirmation and the card both close.
            card.RefundButton.onClick.Invoke();
            Assert.That(tree.NodeRefund.IsOpen, Is.True);
            tree.NodeRefund.ConfirmButton.onClick.Invoke();
            Assert.That(tree.NodeRefund.IsOpen, Is.False, "the confirmation closes");
            Assert.That(tree.CardOpen, Is.False, "and so does the card under it");
            Assert.That(SkillProgress.NodeLevels.Count, Is.EqualTo(0));
            Assert.That(SkillProgress.Credits, Is.EqualTo(earned));

            // A unique node, as before: "Acheter" buys it and the card closes; once owned the same button refunds it.
            SkillNode selfCross = SkillTree.Find("selfcross-1");
            tree.OpenCard(selfCross);
            yield return null;
            Assert.That(card.ActionLabel, Is.EqualTo("Acheter"));
            Assert.That(card.RefundShown, Is.False, "a unique node has no separate refund button");
            card.ActionButton.onClick.Invoke();
            Assert.That(SkillProgress.Owns("selfcross-1"), Is.True);
            Assert.That(tree.CardOpen, Is.False, "the card of a unique node closes after the purchase");
            tree.OpenCard(selfCross);
            yield return null;
            Assert.That(card.ActionLabel, Is.EqualTo("Rembourser"));
            Assert.That(card.ActionButton.interactable, Is.True);
            card.ActionButton.onClick.Invoke();
            Assert.That(SkillProgress.Owns("selfcross-1"), Is.False);
            Assert.That(tree.CardOpen, Is.False);
        }
        finally
        {
            Object.Destroy(root);
            EuropeProgress.ResetProgress();
            PlayerPrefs.DeleteKey(CampaignKey);
            PlayerPrefs.DeleteKey(SkillsKey);
            EuropeProgress.StorageKey = null;
            SkillProgress.StorageKey = null;
            SaveData.MemoryOnly = false;
        }
        yield return null;
    }
}
