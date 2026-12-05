// Rule v2.11 (docs/BONUS_LEVEL_PLAN.md 10.6), rule v2.15 (docs/BONUS_LEVELS_V3.md section 3: the three games of the
// rotation, nothing else): the hidden list of the bonus levels on the country screen. Typing the word
// "bonus", or holding the "Europe" title (the way in on a phone), opens a popup with one button per bonus level game; a
// button plays that level at once; Escape closes the popup before it closes the country screen. Runs on test storage keys only (set BEFORE any campaign change, restored in teardown)
// with SaveData in memory: the player's save is never touched.
using System.Collections;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class BonusLevelListTests
{
    private const string CampaignKey = "pio.europe.progress.bonus-list";
    private const string SkillsKey = "pio.skills.owned.bonus-list";
    private const string BonusKey = "pio.bonuslevel.bonus-list";

    private static void Type(EuropeScreen screen, string text)
    {
        foreach (char c in text) screen.TypeCharacter(c);
    }

    [UnityTest]
    public IEnumerator TypingBonus_OpensTheList_AndAButtonPlaysItsLevel()
    {
        if (GameDirector.Instance != null)
        {
            Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        SaveData.MemoryOnly = true;
        PlayerPrefs.DeleteKey(BonusKey);
        PlayerPrefs.DeleteKey(SkillsKey);
        PlayerPrefs.DeleteKey(CampaignKey);
        BonusLevelProgress.StorageKey = BonusKey;
        SkillProgress.StorageKey = SkillsKey;
        EuropeProgress.StorageKey = CampaignKey;
        EuropeProgress.ResetProgress();
        BonusLevelProgress.Reset();
        SaveData.ResetTestSettings();

        var root = new GameObject("Bonus level list test");
        try
        {
            Strings.Language = Strings.French;
            var director = root.AddComponent<GameDirector>();
            director.SuppressAutoPause = true;
            UiRoot ui = UiRoot.Instance;
            yield return null;
            yield return null;
            ui.OpenEurope();
            yield return null;
            EuropeScreen screen = EuropeScreen.Active;
            Assert.That(screen, Is.Not.Null);
            Assert.That(screen.Visible, Is.True);
            Assert.That(screen.BonusListOpen, Is.False);

            // The word must be typed whole; a wrong letter starts it over.
            Type(screen, "bonu");
            Assert.That(screen.BonusListOpen, Is.False, "four letters are not the word");
            Type(screen, "x");
            Type(screen, "s");
            Assert.That(screen.BonusListOpen, Is.False, "a wrong letter starts the word over");
            Type(screen, "bobonus");
            Assert.That(screen.BonusListOpen, Is.True, "the word opens the list");
            BonusLevelListDialog list = screen.BonusList;
            Assert.That(list.PlayButtons.Length, Is.EqualTo(BonusLevelListDialog.Entries.Count));
            // Rule v2.15 (docs/BONUS_LEVELS_V3.md section 3): the three games of the rotation and nothing else (the open
            // field and the loop level are retired). The names are the games' own texts (the slalom and the maze agents
            // own theirs); the new piggy bank level is checked by its text.
            Assert.That(list.PlayButtons.Length, Is.EqualTo(3), "the three games of the rotation");
            BonusLevelMode[] modes = { BonusLevelMode.Runner, BonusLevelMode.Maze, BonusLevelMode.Piggy };
            for (int k = 0; k < modes.Length; k++)
            {
                Assert.That(BonusLevelListDialog.Entries[k].Mode, Is.EqualTo(modes[k]), "row " + k);
                string expected = Strings.Get(BonusLevelListDialog.NameKey(BonusLevelListDialog.Entries[k]));
                Assert.That(list.PlayButtons[k].GetComponentInChildren<UnityEngine.UI.Text>().text, Is.EqualTo(expected), "row " + k);
                if (k == 0) continue;
                float above = ((RectTransform)list.PlayButtons[k - 1].transform).anchoredPosition.y;
                float here = ((RectTransform)list.PlayButtons[k].transform).anchoredPosition.y;
                Assert.That(above - here, Is.GreaterThanOrEqualTo(BonusLevelListDialog.RowHeight), "rows " + (k - 1) + " and " + k + " do not overlap");
            }
            Assert.That(list.PlayButtons[2].GetComponentInChildren<UnityEngine.UI.Text>().text, Is.EqualTo("CASSE-TIRELIRES"));
            float lastRow = ((RectTransform)list.PlayButtons[2].transform).anchoredPosition.y;
            Assert.That(lastRow - ((RectTransform)list.CloseButton.transform).anchoredPosition.y, Is.GreaterThanOrEqualTo(BonusLevelListDialog.RowHeight));

            // Escape closes the list first, and the country screen stays.
            Assert.That(screen.PrimaryAction(), Is.True);
            Assert.That(director.State, Is.EqualTo(GameState.Menu), "Enter does not play a country under the list");
            yield return null;
            Assert.That(ui.HandleBack(), Is.True);
            Assert.That(screen.BonusListOpen, Is.False, "Escape closes the list");
            yield return null;
            Assert.That(screen.Visible, Is.True, "the country screen is still there");

            // On a phone: holding the "Europe" title opens the same list; a short press does not.
            UiHoldPress hold = screen.TitleHold;
            Assert.That(hold, Is.Not.Null);
            Assert.That(hold.GetComponent<UnityEngine.UI.Button>(), Is.Not.Null, "the hold sits on the title's tap target");
            var pointer = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current);
            hold.OnPointerDown(pointer);
            yield return null;
            hold.OnPointerUp(pointer);
            float shortUntil = Time.unscaledTime + UiHoldPress.DefaultSeconds + 0.3f;
            while (Time.unscaledTime < shortUntil) yield return null;
            Assert.That(screen.BonusListOpen, Is.False, "a short press is not a hold");
            hold.OnPointerDown(pointer);
            Assert.That(hold.Pressing, Is.True);
            yield return null;
            Assert.That(screen.BonusListOpen, Is.False, "the hold has not lasted yet");
            float holdUntil = Time.unscaledTime + 10f;
            while (!screen.BonusListOpen && Time.unscaledTime < holdUntil) yield return null;
            Assert.That(screen.BonusListOpen, Is.True, "holding the title opens the list");
            Assert.That(hold.Pressing, Is.False, "one opening per press");
            hold.OnPointerUp(pointer);
            yield return null;
            Assert.That(screen.BonusListOpen, Is.True, "releasing the finger leaves the list open");
            Assert.That(ui.HandleBack(), Is.True);
            Assert.That(screen.BonusListOpen, Is.False);
            yield return null;

            // The maze, straight from the list.
            Type(screen, "BONUS");
            Assert.That(screen.BonusListOpen, Is.True, "case does not matter");
            list.PlayButtons[1].onClick.Invoke();
            yield return null;
            Assert.That(screen.BonusListOpen, Is.False);
            Assert.That(director.State, Is.EqualTo(GameState.Playing));
            Assert.That(director.Session.IsBonusLevel, Is.True);
            Assert.That(director.Session.BonusMode, Is.EqualTo(BonusLevelMode.Maze));
            Assert.That(director.InBonusLevel, Is.True);
            yield return null;
            Assert.That(screen.Visible, Is.False, "the level replaces the country screen");

            // Back on the country screen: the piggy bank level, then the runner on another field.
            director.ToMenu();
            yield return null;
            ui.OpenEurope();
            yield return null;
            Type(screen, "bonus");
            list.PlayButtons[2].onClick.Invoke();
            yield return null;
            Assert.That(director.Session.BonusMode, Is.EqualTo(BonusLevelMode.Piggy));
            Assert.That(director.InBonusLevel, Is.True);
            int firstIndex = director.Session.BonusLevelIndex;

            director.ToMenu();
            yield return null;
            ui.OpenEurope();
            yield return null;
            Type(screen, "bonus");
            list.PlayButtons[0].onClick.Invoke();
            yield return null;
            Assert.That(director.Session.BonusMode, Is.EqualTo(BonusLevelMode.Runner));
            Assert.That(director.Session.BonusLevelIndex, Is.Not.EqualTo(firstIndex), "every play takes another field");
        }
        finally
        {
            Object.Destroy(root);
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
        yield return null;
    }
}
