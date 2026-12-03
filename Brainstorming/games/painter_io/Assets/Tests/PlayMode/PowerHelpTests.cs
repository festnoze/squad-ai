using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class PowerHelpTests
{
    [UnityTest]
    public IEnumerator DemonstrationsArePresentAndOneActuallyPlaysAndStops()
    {
        foreach (PowerDef power in PowerSettings.All)
        {
            var clip = Resources.Load<UnityEngine.Video.VideoClip>("PowerDemos/" + power.Id);
            Assert.That(clip, Is.Not.Null, power.Id + " must have a video");
            Assert.That(clip.length, Is.GreaterThan(0).And.LessThanOrEqualTo(5.0), power.Id);
        }

        var root = new GameObject("Video playback test", typeof(RectTransform), typeof(RawImage));
        try
        {
            var image = root.GetComponent<RawImage>();
            var demo = PowerDemoPlayer.Attach(image);
            demo.Show(PowerIds.Lasso);
            var player = root.GetComponent<UnityEngine.Video.VideoPlayer>();
            float timeout = Time.realtimeSinceStartup + 10f;
            while (!player.isPlaying && Time.realtimeSinceStartup < timeout) yield return null;
            Assert.That(player.isPlaying, Is.True, "The video must actually start playing");
            Assert.That(player.isLooping, Is.True);
            Assert.That(image.texture, Is.Not.Null, "The video must be visible in the popup");
            demo.Stop();
            Assert.That(player.isPlaying, Is.False);
            Assert.That(image.texture, Is.Null);
        }
        finally { Object.Destroy(root); }
        yield return null;
    }

    [UnityTest]
    public IEnumerator EveryPowerOpensHelpAndBackClosesOnlyTheHelp()
    {
        if (GameDirector.Instance != null)
        {
            Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        int language = Strings.Language;
        bool memoryOnly = SaveData.MemoryOnly;
        SaveData.MemoryOnly = true;
        var root = new GameObject("Power help test");
        try
        {
            root.AddComponent<GameDirector>();
            UiRoot ui = UiRoot.Instance;
            ui.OpenPowers();
            yield return null;
            Assert.That(ui.Powers.Visible, Is.True);
            var before = Snapshot();
            var buttons = ui.Powers.Canvas.GetComponentsInChildren<Button>(true);
            var texts = ui.Powers.Canvas.GetComponentsInChildren<Text>(true);
            Text title = System.Array.Find(texts, t => t.name == "Title" && t.transform.parent.name == "Power help dialog");
            Text description = System.Array.Find(texts, t => t.name == "Description" && t.transform.parent.name == "Power help dialog");
            Assert.That(title, Is.Not.Null);
            Assert.That(description, Is.Not.Null);
            foreach (PowerDef power in PowerSettings.All)
            {
                if (!PowerSettings.OnPage(power)) continue;   // the round settings are in the Options panel
                Button info = System.Array.Find(buttons, b => b.name == "Info" && b.transform.parent.name == "Row" + power.Id);
                Assert.That(info, Is.Not.Null, power.Id + " must have an information button");
                info.onClick.Invoke();
                Assert.That(ui.Powers.HelpOpen, Is.True, power.Id);
                Assert.That(title.text, Is.EqualTo(Strings.Get(power.NameKey)), power.Id);
                Assert.That(description.text, Is.EqualTo(PowerHelpContent.Description(power.Id)), power.Id);
                Assert.That(description.text, Is.Not.Empty, power.Id);
                yield return null; // the back action is deduplicated once per frame
                Assert.That(ui.HandleBack(), Is.True);
                Assert.That(ui.Powers.HelpOpen, Is.False, power.Id);
                Assert.That(ui.Powers.Visible, Is.True, "Back closes the help, not the powers page");
            }
            CollectionAssert.AreEqual(before, Snapshot(), "Reading help must not change any settings");
        }
        finally
        {
            Object.Destroy(root);
            Strings.Language = language;
            SaveData.MemoryOnly = memoryOnly;
        }
        yield return null;
    }

    private static List<string> Snapshot()
    {
        var result = new List<string>();
        foreach (PowerDef power in PowerSettings.All)
        {
            result.Add(power.Id);
            if (power.HasSwitch) result.Add(PowerSettings.IsOn(power.Id).ToString());
            if (power.Kind == PowerKind.Choice) result.Add(PowerSettings.GetChoice(power.Id).ToString());
            foreach (PowerValue value in power.Values) result.Add(PowerSettings.GetValue(power.Id, value.Id).ToString("R"));
        }
        return result;
    }
}
