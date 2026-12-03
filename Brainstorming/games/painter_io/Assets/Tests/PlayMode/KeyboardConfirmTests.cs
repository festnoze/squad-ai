// PC keyboard: Enter / Space press the main button of the screen on top (UiRoot.HandleConfirm, what UiRoot.Update calls
// when one of those keys goes down). Walks menu -> country screen -> round -> pause, then the panels of the menu. Runs
// on test storage keys only.
using System.Collections;
using NUnit.Framework;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class KeyboardConfirmTests
{
    private const string CampaignKey = "pio.europe.progress.keyboard-confirm";
    private const string SkillsKey = "pio.skills.owned.keyboard-confirm";

    [UnityTest]
    public IEnumerator Confirm_PressesTheMainButtonOfTheTopScreen()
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
        var root = new GameObject("Keyboard confirm test");
        try
        {
            GameDirector director = root.AddComponent<GameDirector>();
            director.SuppressAutoPause = true;
            UiRoot ui = UiRoot.Instance;
            for (int k = 0; k < 3; k++) yield return null;
            Assert.That(director.State, Is.EqualTo(GameState.Menu));

            // Menu: JOUER opens the country screen.
            Assert.That(ui.HandleConfirm(), Is.True);
            for (int k = 0; k < 3; k++) yield return null;
            Assert.That(EuropeScreen.Active, Is.Not.Null);
            Assert.That(EuropeScreen.Active.Visible, Is.True, "Enter on the menu is JOUER");
            Assert.That(ui.Menu.Visible, Is.False);

            // Country screen: "Jouer ce pays" starts the selected country.
            Assert.That(EuropeScreen.Active.SelectCode("FR"), Is.True);
            Assert.That(ui.HandleConfirm(), Is.True);
            Assert.That(director.State, Is.EqualTo(GameState.Playing), "Enter on the country screen plays the country");
            Assert.That(director.SelectedCountry.code, Is.EqualTo("FR"));
            for (int k = 0; k < 3; k++) yield return null;

            // In play nothing takes the key; on the pause panel it resumes.
            Assert.That(ui.HandleConfirm(), Is.False, "the HUD has no main button");
            Assert.That(director.State, Is.EqualTo(GameState.Playing));
            director.SetPaused(true);
            Assert.That(director.IsPaused, Is.True);
            for (int k = 0; k < 3; k++) yield return null;
            Assert.That(ui.HandleConfirm(), Is.True);
            Assert.That(director.IsPaused, Is.False, "Enter on the pause panel is REPRENDRE");

            // Back in the menu: Options closes, the quit panel answers NON.
            director.ToMenu();
            for (int k = 0; k < 3; k++) yield return null;
            ui.OpenOptions();
            for (int k = 0; k < 3; k++) yield return null;
            Assert.That(ui.IsOptionsOpen, Is.True);
            Assert.That(ui.HandleConfirm(), Is.True);
            Assert.That(ui.IsOptionsOpen, Is.False, "Enter on the options is Fermer");
            for (int k = 0; k < 3; k++) yield return null;
            ui.ShowQuitPanel();
            for (int k = 0; k < 3; k++) yield return null;
            Assert.That(ui.IsQuitPanelOpen, Is.True);
            Assert.That(ui.HandleConfirm(), Is.True);
            Assert.That(ui.IsQuitPanelOpen, Is.False, "Enter on the quit panel is NON");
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
