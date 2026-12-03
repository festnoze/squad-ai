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
            SkillNode conduction = SkillTree.Find("conduction-1");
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

            // 2. A first win gives the credits of one start node; buying it unlocks the next level.
            EuropeProgress.RecordWin("FR");
            Assert.That(SkillProgress.Credits, Is.EqualTo(SkillTree.CreditsPerWin));
            int countries = EuropeCatalog.Load().countries.Length;
            Assert.That(PowerSettings.BotDifficulty(), Is.EqualTo(1.0 / (countries - 1)).Within(1e-9), "each conquest raises the difficulty");
            Assert.That(PowerSettings.AutoDifficultyActive(), Is.True);
            Assert.That(SkillProgress.StateOf(SkillTree.Find("conduction-2")), Is.EqualTo(SkillState.Locked));
            Assert.That(SkillProgress.Buy(conduction), Is.True);
            Assert.That(SkillProgress.Credits, Is.EqualTo(0));
            Assert.That(SkillProgress.StateOf(conduction), Is.EqualTo(SkillState.Owned));
            Assert.That(SkillProgress.StateOf(SkillTree.Find("conduction-2")), Is.EqualTo(SkillState.Available));

            // 3. A country round plays each participant's own skills; no field bonus exists while the human owns none.
            ui.OpenEurope();
            yield return null;
            EuropeScreen screen = EuropeScreen.Active;
            Assert.That(screen.SelectCode("FR"), Is.True);
            Assert.That(screen.PlaySelected(), Is.True);
            Assert.That(director.State, Is.EqualTo(GameState.Playing));
            Simulation sim = director.Session.Sim;
            Assert.That(sim.PerPlayerSkills, Is.True, "a tree round gives every player its own skills");
            Assert.That(sim.Config.Skills[0].HomeSpeedFactor, Is.EqualTo(1.15).Within(1e-9), "the human plays what it bought");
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

    // The card of an owned node refunds it: at once when no other owned node needs it, after a confirmation listing
    // everything that goes with it otherwise. Cancel goes back to the card; Refund closes the confirmation and the card.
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
            int earned = 5 * SkillTree.CreditsPerWin;
            SkillNode conduction1 = SkillTree.Find("conduction-1"), conduction2 = SkillTree.Find("conduction-2"), boost1 = SkillTree.Find("boost-1");
            int all = conduction1.Cost + conduction2.Cost + boost1.Cost;
            Assert.That(earned, Is.GreaterThanOrEqualTo(all), "the test can afford its three nodes");
            ui.OpenSkillTree();
            yield return null;
            SkillTreeScreen tree = ui.Tree;

            // An available node: the card's button buys it and the card closes.
            tree.OpenCard(conduction1);
            yield return null;
            tree.Card.ActionButton.onClick.Invoke();
            Assert.That(SkillProgress.Owns("conduction-1"), Is.True, "the button of an available node buys it");
            Assert.That(tree.CardOpen, Is.False);
            Assert.That(SkillProgress.Buy(conduction2), Is.True);
            Assert.That(SkillProgress.Buy(boost1), Is.True);
            Assert.That(SkillProgress.Credits, Is.EqualTo(earned - all));

            // A node no owned node needs: refunded at once, the card closes, no confirmation.
            Assert.That(SkillProgress.RefundValue(conduction2), Is.EqualTo(conduction2.Cost));
            tree.OpenCard(conduction2);
            yield return null;
            Assert.That(tree.Card.ActionButton.interactable, Is.True, "the button of an owned node is a refund button");
            tree.Card.ActionButton.onClick.Invoke();
            Assert.That(tree.NodeRefund.IsOpen, Is.False);
            Assert.That(tree.CardOpen, Is.False, "the card closes after the refund");
            Assert.That(SkillProgress.Owns("conduction-2"), Is.False);
            Assert.That(SkillProgress.Owns("conduction-1"), Is.True, "the other nodes stay");
            Assert.That(SkillProgress.Credits, Is.EqualTo(earned - conduction1.Cost - boost1.Cost));

            // A node another owned node needs: the confirmation lists both and shows the total; nothing is refunded yet.
            tree.OpenCard(conduction1);
            yield return null;
            tree.Card.ActionButton.onClick.Invoke();
            Assert.That(tree.NodeRefund.IsOpen, Is.True, "boost-1 needs conduction-1: the refund asks first");
            Assert.That(tree.CardOpen, Is.True, "the card stays under the confirmation");
            Assert.That(tree.NodeRefund.Nodes.Count, Is.EqualTo(2));
            Assert.That(tree.NodeRefund.Nodes[0].Id, Is.EqualTo("conduction-1"));
            Assert.That(tree.NodeRefund.Nodes[1].Id, Is.EqualTo("boost-1"));
            Assert.That(tree.NodeRefund.Total, Is.EqualTo(conduction1.Cost + boost1.Cost));
            Assert.That(SkillProgress.Owns("conduction-1"), Is.True);

            // Cancel: back to the card, nothing changed.
            tree.NodeRefund.CancelButton.onClick.Invoke();
            Assert.That(tree.NodeRefund.IsOpen, Is.False);
            Assert.That(tree.CardOpen, Is.True, "cancel goes back to the card");
            Assert.That(SkillProgress.Owns("boost-1"), Is.True);

            // Refund: everything listed is given back, the confirmation and the card both close.
            tree.Card.ActionButton.onClick.Invoke();
            Assert.That(tree.NodeRefund.IsOpen, Is.True);
            tree.NodeRefund.ConfirmButton.onClick.Invoke();
            Assert.That(tree.NodeRefund.IsOpen, Is.False, "the confirmation closes");
            Assert.That(tree.CardOpen, Is.False, "and so does the card under it");
            Assert.That(SkillProgress.OwnedIds.Count, Is.EqualTo(0));
            Assert.That(SkillProgress.Credits, Is.EqualTo(earned));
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
