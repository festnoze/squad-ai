// A tool, not a check: captures the frames of one power demo video in the editor, so a demo can be redone without
// building the player. Skipped unless the environment variable PIO_DEMO_CAPTURE names the output folder:
//   $env:PIO_DEMO_CAPTURE = "C:\some\folder"
//   pwsh -NoProfile -File tools/unity.ps1 -Agent demo -UnityArgs "test . --mode PlayMode --filter PowerDemoTool --report-format junit --output TestResults/demo.xml --timeout 900"
// The frames (640 x 360, one every 4 ticks, 15 per second of game) go to <folder>/<demo name>; encode them with ffmpeg
// as tools/encode_power_effect_demos.py does (libx264 baseline, yuv420p, crf 18) into Assets/Resources/PowerDemos.
using System;
using System.Collections;
using NUnit.Framework;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class PowerDemoToolTests
{
    private const string CampaignKey = "pio.europe.progress.demo-tool";
    private const string SkillsKey = "pio.skills.owned.demo-tool";

    [UnityTest]
    [Timeout(240000)]
    public IEnumerator PowerDemoTool_KillInheritance()
    {
        return Capture("KillInheritance");
    }

    [UnityTest]
    [Timeout(240000)]
    public IEnumerator PowerDemoTool_SeveredDomain()
    {
        return Capture("SeveredTerritory");
    }

    [UnityTest]
    [Timeout(240000)]
    public IEnumerator PowerDemoTool_BombBonus()
    {
        return Capture("BombBonus");
    }

    private static IEnumerator Capture(string demo)
    {
        string folder = Environment.GetEnvironmentVariable("PIO_DEMO_CAPTURE");
        if (string.IsNullOrEmpty(folder)) Assert.Ignore("a capture tool: set PIO_DEMO_CAPTURE to an output folder to run it");

        if (GameDirector.Instance != null)
        {
            UnityEngine.Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        EuropeProgress.StorageKey = CampaignKey;
        SkillProgress.StorageKey = SkillsKey;
        SaveData.MemoryOnly = true;
        SaveData.ResetTestSettings();
        SaveData.GroundPicture = GroundPictures.Classic;   // the demos show the plain ground, not a random picture
        var root = new GameObject("Power demo tool");
        try
        {
            var director = root.AddComponent<GameDirector>();
            yield return null;
            yield return null;
            PowerDemoCapture capture = PowerDemoCapture.CaptureOnly(director, folder, demo);
            float started = Time.realtimeSinceStartup;
            while (!capture.Done && Time.realtimeSinceStartup - started < 200f) yield return null;
            Assert.That(capture.Done, Is.True, "the capture did not finish");
            UnityEngine.Object.Destroy(capture.gameObject);
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
            PlayerPrefs.DeleteKey(CampaignKey);
            PlayerPrefs.DeleteKey(SkillsKey);
            EuropeProgress.StorageKey = null;
            SkillProgress.StorageKey = null;
            SaveData.MemoryOnly = false;
        }
        yield return null;
    }
}
