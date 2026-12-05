using System.Collections;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class EuropeMenuTests
{
    private const string TestKey = "pio.europe.progress.playmode-test";

    [UnityTest]
    public IEnumerator NeighboringPlayableCountriesUseDifferentColors()
    {
        var catalog = EuropeCatalog.Load();
        var map = EuropeMapView.Create(null, catalog.countries);
        try
        {
            var states = new CountryProgress[catalog.countries.Length];
            for (int i = 0; i < states.Length; i++)
                states[i] = i % 2 == 0 ? CountryProgress.Unlocked : CountryProgress.Won;
            map.ApplyStates(states, Color.red);
            var colors = new System.Collections.Generic.Dictionary<string, Color>();
            var properties = new MaterialPropertyBlock();
            foreach (var country in catalog.countries)
            {
                var land = map.transform.Find(country.code + " " + country.name).GetComponent<Renderer>();
                land.GetPropertyBlock(properties);
                colors.Add(country.code, properties.GetColor("_Tint"));
            }
            foreach (var code in EuropeProgress.Graph.Codes)
                foreach (var neighbor in EuropeProgress.Graph.Neighbors(code))
                    Assert.That(colors[code], Is.Not.EqualTo(colors[neighbor.Code]), code + " borders " + neighbor.Code);
        }
        finally { Object.Destroy(map.gameObject); }
        yield return null;
    }

    [UnityTest]
    public IEnumerator MapGesturesSeparateTapDragAndPinch()
    {
        var root = new GameObject("Map gesture test", typeof(RectTransform));
        var eventRoot = new GameObject("Gesture event system", typeof(UnityEngine.EventSystems.EventSystem));
        try
        {
            var rect = (RectTransform)root.transform;
            rect.sizeDelta = new Vector2(500, 500);
            rect.position = new Vector3(Screen.width / 2f, Screen.height / 2f, 0f);
            var gestures = root.AddComponent<EuropeMapGestures>();
            int taps = 0;
            gestures.Initialize(rect, () => null, _ => taps++);
            var system = eventRoot.GetComponent<UnityEngine.EventSystems.EventSystem>();
            var first = new UnityEngine.EventSystems.PointerEventData(system) { pointerId = 1, position = rect.position };
            gestures.OnPointerDown(first);
            gestures.OnPointerUp(first);
            Assert.That(taps, Is.EqualTo(1), "A short tap selects a country.");

            gestures.OnPointerDown(first);
            first.position += new Vector2(40f, 0f);
            gestures.OnDrag(first);
            gestures.OnPointerUp(first);
            Assert.That(taps, Is.EqualTo(1), "A drag must not select a country.");

            first.position = rect.position;
            var second = new UnityEngine.EventSystems.PointerEventData(system) { pointerId = 2, position = first.position + Vector2.right * 80f };
            gestures.OnPointerDown(first);
            gestures.OnPointerDown(second);
            second.position += Vector2.right * 30f;
            gestures.OnDrag(second);
            gestures.OnPointerUp(second);
            gestures.OnPointerUp(first);
            Assert.That(taps, Is.EqualTo(1), "Neither finger of a pinch may select a country.");
        }
        finally
        {
            Object.Destroy(root);
            Object.Destroy(eventRoot);
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator OpensMapAndStartsACountryRound()
    {
        if (GameDirector.Instance != null)
        {
            Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        EuropeProgress.StorageKey = TestKey;
        EuropeProgress.ResetProgress();
        SkillProgress.StorageKey = TestKey + ".skills";
        SaveData.MemoryOnly = true;   // the results below record stats: never into the player's PlayerPrefs
        SaveData.ResetTestSettings();
        var root = new GameObject("Europe menu test");
        try
        {
            var director = root.AddComponent<GameDirector>();
            director.BonusLevelsEnabled = false;   // the map flow alone; the bonus level after a victory is BonusLevelFlowTests' subject
            Assert.That(director.State, Is.EqualTo(GameState.Menu));
            var ui = UiRoot.Instance;

            // Rule v1.7 (countries first): no "Pays" button; JOUER opens the country screen.
            var menuButtons = ui.Menu.Canvas.GetComponentsInChildren<UnityEngine.UI.Button>(true);
            Assert.That(System.Array.Exists(menuButtons, b => b.name == "Countries"), Is.False, "the Pays button is gone");
            var play = System.Array.Find(menuButtons, b => b.name == "Face" && b.transform.parent.name == "Play");
            Assert.That(play, Is.Not.Null);
            play.onClick.Invoke();
            yield return null;
            yield return null;
            Assert.That(director.State, Is.EqualTo(GameState.Menu), "JOUER does not start a square round");
            Assert.That(EuropeScreen.Active, Is.Not.Null);
            Assert.That(EuropeScreen.Active.Visible, Is.True, "JOUER shows the country screen");
            Assert.That(ui.Menu.Visible, Is.False);

            var map = root.GetComponentInChildren<EuropeMapView>();
            Assert.That(map, Is.Not.Null);
            var screen = EuropeScreen.Active;
            Assert.That(screen, Is.Not.Null);
            Assert.That(map.Display, Is.Not.Null);
            // The opening intro (designer, 2026-12-04) ends on the arrival pose: exactly 40 degrees, the framing reached.
            yield return WaitIntroEnd(map);
            Assert.That(map.Tilt, Is.EqualTo(EuropeMapView.DefaultTilt), "the map arrives at 40 degrees (designer, 2026-12-05 evening; 50, 40 and 35 before)");
            Assert.That(map.ViewSize, Is.EqualTo(map.TargetViewSize));
            // PC: the tilt angle is written at the bottom right of the map and follows the camera.
            if (EuropeScreen.ShowsTilt)
            {
                yield return null;
                Assert.That(screen.TiltLabelText, Is.EqualTo("40°"), "the map opens at 40 degrees (designer, 2026-12-05 evening; 50, 40 and 35 before)");
                map.TiltBy(10f);
                yield return null;
                Assert.That(screen.TiltLabelText, Is.EqualTo("50°"));
                map.TiltBy(-10f);
                yield return null;
            }
            yield return AssertOpeningIntro(ui, screen, map);
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                Assert.That(map.Display.IsCreated(), Is.True);
                Assert.That(MapHasLand(map.Display), Is.True, "The map camera must render land over the sea.");
            }
            Assert.That(map.SetAspect(0.75f, 900f, 1200f), Is.True);
            RenderTexture enlarged = map.Display;
            Assert.That(enlarged.height, Is.EqualTo(Mathf.Min(2432, SystemInfo.maxTextureSize)));
            Assert.That(map.SetAspect(0.75f, 900f, 1200f), Is.False, "A stable viewport must reuse its render texture.");
            Assert.That(map.Display, Is.SameAs(enlarged));
            Assert.That(map.SetAspect(0.75f, 450f, 600f), Is.True, "A same-aspect resize must update the resolution.");

            // A new campaign: France selected, its flag the only one standing.
            Assert.That(screen.SelectedCode, Is.EqualTo("FR"));
            Assert.That(map.ActiveFlagCount, Is.EqualTo(1));
            Assert.That(map.HasFlag(screen.IndexOf("FR")), Is.True);
            Assert.That(map.ActiveMedalCount, Is.EqualTo(0));
            var cloth = map.transform.Find("Flags/Flag FR/Cloth").GetComponent<Renderer>();
            Assert.That(cloth.enabled && cloth.gameObject.activeInHierarchy, Is.True);

            // The arrows skip locked countries: France is the only stop.
            screen.StepSelection(1);
            Assert.That(screen.SelectedCode, Is.EqualTo("FR"));

            // A locked country can be looked at but not played.
            Assert.That(screen.SelectCode("DE"), Is.True);
            Assert.That(screen.PlaySelected(), Is.False);
            Assert.That(director.State, Is.EqualTo(GameState.Menu));

            // A first win on France: two flags rise next time the map opens, France keeps its flag and gains a crown.
            AssertCount(EuropeProgress.RecordWin("FR"), 2);
            ui.CloseEurope();
            yield return null;
            ui.OpenEurope();
            yield return null;
            Assert.That(map.ActiveFlagCount, Is.EqualTo(3));
            Assert.That(map.HasFlag(screen.IndexOf("FR")), Is.True);
            Assert.That(map.transform.Find("Flags/Flag FR/Crown").gameObject.activeInHierarchy, Is.True);
            Assert.That(map.transform.Find("Flags/Flag FR/Conquest glow").gameObject.activeInHierarchy, Is.True);
            Assert.That(map.ActiveMedalCount, Is.EqualTo(0));
            Assert.That(map.IsRevealing, Is.True);
            Assert.That(EuropeProgress.Current.PendingReveal.Count, Is.EqualTo(0), "the reveal plays once");
            Assert.That(EuropeProgress.Current.StateOf(screen.SelectedCode), Is.EqualTo(CountryProgress.Unlocked));

            var randomState = UnityEngine.Random.state;
            var selectedCountries = new System.Collections.Generic.HashSet<string>();
            try
            {
                UnityEngine.Random.InitState(12345);
                for (int i = 0; i < 20; i++)
                {
                    ui.CloseEurope();
                    ui.OpenEurope();
                    Assert.That(EuropeProgress.Current.StateOf(screen.SelectedCode), Is.EqualTo(CountryProgress.Unlocked));
                    selectedCountries.Add(screen.SelectedCode);
                }
                Assert.That(selectedCountries.Count, Is.EqualTo(2), "Both unconquered countries can be selected.");
            }
            finally { UnityEngine.Random.state = randomState; }

            // Hidden reset: five taps on the title show the button, which asks for a confirmation.
            var buttons = screen.Canvas.GetComponentsInChildren<UnityEngine.UI.Button>(true);
            var titleTaps = System.Array.Find(buttons, b => b.name == "Heading taps");
            var reset = System.Array.Find(buttons, b => b.name == "Reset progress");
            Assert.That(reset.gameObject.activeSelf, Is.False);
            for (int i = 0; i < EuropeScreen.TitleTapsToReveal; i++) titleTaps.onClick.Invoke();
            Assert.That(reset.gameObject.activeSelf, Is.True);
            reset.onClick.Invoke();
            Assert.That(EuropeProgress.Current.WonCount, Is.EqualTo(1), "the first tap only arms the reset");
            reset.onClick.Invoke();
            Assert.That(EuropeProgress.Current.WonCount, Is.EqualTo(0));
            Assert.That(EuropeProgress.Current.PlayablePool(), Is.EqualTo(new[] { "FR" }));
            Assert.That(map.ActiveFlagCount, Is.EqualTo(1));
            Assert.That(map.ActiveMedalCount, Is.EqualTo(0));
            Assert.That(reset.gameObject.activeSelf, Is.False);

            foreach (var country in EuropeCatalog.Load().countries) EuropeProgress.Current.RecordWin(country.code);
            ui.CloseEurope();
            ui.OpenEurope();
            Assert.That(EuropeProgress.Current.PlayablePool(), Is.Empty);
            Assert.That(EuropeProgress.Current.StateOf(screen.SelectedCode), Is.EqualTo(CountryProgress.Won));
            EuropeProgress.ResetProgress();

            Assert.That(screen.SelectCode("FR"), Is.True);
            Assert.That(screen.PlaySelected(), Is.True);
            Assert.That(director.State, Is.EqualTo(GameState.Playing));
            Assert.That(director.Session.Sim.Arena.Polygon, Is.Not.Null);
            Assert.That(director.Session.Sim.Config.RoundDuration, Is.EqualTo(900.0), "rule v1.7: 15 min country rounds");
            Assert.That(director.Session.Sim.Config.ConquestShare, Is.EqualTo(1.0), "the goal is 100 %");
            Assert.That(director.Session.Sim.ConquestCellCount, Is.GreaterThan(0));
            Assert.That(map.gameObject.activeSelf, Is.False);

            // Failure highlights retry and keeps the map as the secondary action.
            director.ShowResults();
            Assert.That(director.State, Is.EqualTo(GameState.Results));
            Strings.Language = Strings.French;
            ui.Results.ShowOutcome(new HumanOutcome { Rank = 2, Reason = RoundEndReason.TimeUp });
            yield return new WaitForSecondsRealtime(ResultsScreen.InputGuardSeconds + 0.15f);
            var resultButtons = ui.Results.Canvas.GetComponentsInChildren<UnityEngine.UI.Button>(true);
            var replay = System.Array.Find(resultButtons, b => b.name == "Replay");
            var next = System.Array.Find(resultButtons, b => b.name == "Face" && b.transform.parent.name == "NextCountry");
            Assert.That(replay, Is.Not.Null);
            Assert.That(next, Is.Not.Null);
            Assert.That(next.GetComponentInChildren<UnityEngine.UI.Text>().text, Is.EqualTo("REJOUER"));
            Assert.That(replay.GetComponentInChildren<UnityEngine.UI.Text>().text, Is.EqualTo("RETOUR"));
            next.onClick.Invoke();
            Assert.That(director.State, Is.EqualTo(GameState.Playing));
            Assert.That(director.Session.Sim.Arena.Polygon, Is.Not.Null, "REJOUER keeps the country");
            Assert.That(director.SelectedCountry.code, Is.EqualTo("FR"));

            director.ShowResults();
            ui.Results.ShowOutcome(new HumanOutcome { Rank = 2, Reason = RoundEndReason.TimeUp });
            yield return new WaitForSecondsRealtime(ResultsScreen.InputGuardSeconds + 0.15f);
            replay.onClick.Invoke();
            yield return null;
            Assert.That(director.State, Is.EqualTo(GameState.Menu));
            Assert.That(EuropeScreen.Active.Visible, Is.True, "SUIVANT shows the country screen");
            Assert.That(ui.Menu.Visible, Is.False);
            Assert.That(map.gameObject.activeSelf, Is.True);
            Assert.That(director.Session.IsAttract, Is.True, "the attract match runs behind the country screen");

            // A victory still highlights progression to the map.
            Assert.That(screen.PlaySelected(), Is.True);
            director.ShowResults();
            ui.Results.ShowOutcome(new HumanOutcome { Rank = 1, Reason = RoundEndReason.Conquest });
            yield return new WaitForSecondsRealtime(ResultsScreen.InputGuardSeconds + 0.15f);
            Assert.That(next.GetComponentInChildren<UnityEngine.UI.Text>().text, Is.EqualTo("SUIVANT"));
            next.onClick.Invoke();
            yield return null;
            // Rule v2.1: in skill tree mode (the default) a victory shows the skill tree first (SkillTreeFlowTests).
            if (ui.IsSkillTreeOpen)
            {
                ui.CloseSkillTree();
                yield return null;
            }
            Assert.That(screen.Visible, Is.True);

            // Back from the country screen: the menu (whose JOUER brings the countries again).
            ui.CloseEurope();
            yield return null;
            Assert.That(ui.Menu.Visible, Is.True);
            director.StartRound();   // launch flags, probe and tests may still play; the menu never does it with no country
            Assert.That(director.Session.Sim.Arena.Polygon, Is.Not.Null, "the last country is kept");
            director.ToMenu();
            Assert.That(director.Session.Sim.Arena.Polygon, Is.Null);
        }
        finally
        {
            Object.Destroy(root);
            EuropeProgress.ResetProgress();
            PlayerPrefs.DeleteKey(TestKey);
            PlayerPrefs.DeleteKey(TestKey + ".skills");
            EuropeProgress.StorageKey = null;
            SkillProgress.StorageKey = null;
            SaveData.MemoryOnly = false;
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator OptionsResetConfirmsAndBackCancels()
    {
        if (GameDirector.Instance != null)
        {
            Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        string previousKey = EuropeProgress.StorageKey;
        bool previousMemoryOnly = SaveData.MemoryOnly;
        EuropeProgress.StorageKey = TestKey;
        EuropeProgress.ResetProgress();
        SaveData.MemoryOnly = true;
        var root = new GameObject("Options reset test");
        try
        {
            root.AddComponent<GameDirector>();
            UiRoot ui = UiRoot.Instance;
            EuropeProgress.RecordWin("FR");
            SaveData.MusicVolume = 0.25f;
            SaveData.SfxVolume = 0f;
            PowerSettings.SetValue(PowerIds.BotDifficulty, PowerIds.Percent, 75);
            ui.OpenOptions();
            yield return null;
            var buttons = ui.Settings.Canvas.GetComponentsInChildren<UnityEngine.UI.Button>(true);
            var reset = System.Array.Find(buttons, b => b.name == "Reset all");
            var confirm = System.Array.Find(buttons, b => b.name == "Confirm" && b.transform.parent.name == "Reset confirmation");
            Assert.That(reset, Is.Not.Null);
            Assert.That(confirm, Is.Not.Null);
            reset.onClick.Invoke();
            Assert.That(ui.Settings.ResetConfirmationOpen, Is.True);
            Assert.That(reset.GetComponentInParent<CanvasGroup>().interactable, Is.False);
            yield return null;
            Assert.That(ui.HandleBack(), Is.True);
            Assert.That(ui.Settings.ResetConfirmationOpen, Is.False);
            Assert.That(ui.Settings.Visible, Is.True);
            Assert.That(EuropeProgress.Current.WonCount, Is.EqualTo(1));
            Assert.That(SaveData.MusicVolume, Is.EqualTo(0.25f).Within(1e-5f));
            Assert.That(SaveData.SfxVolume, Is.EqualTo(0f));

            reset.onClick.Invoke();
            confirm.onClick.Invoke();
            Assert.That(ui.Settings.ResetConfirmationOpen, Is.False);
            Assert.That(reset.GetComponentInParent<CanvasGroup>().interactable, Is.True);
            Assert.That(EuropeProgress.Current.WonCount, Is.EqualTo(0));
            Assert.That(SaveData.MusicVolume, Is.EqualTo(SaveData.DefaultMusicVolume));
            Assert.That(SaveData.SfxVolume, Is.EqualTo(SaveData.DefaultSfxVolume));
            Assert.That(SaveData.SoundOn, Is.True);
            Assert.That(PowerSettings.GetValue(PowerIds.BotDifficulty, PowerIds.Percent), Is.EqualTo(20), "the page's percentage is back to its default");
            // Rule v2.2: the reset also turns the skill tree back on, so the round difficulty is the automatic one (no win: 0).
            Assert.That(PowerSettings.AutoDifficultyActive(), Is.True);
            Assert.That(PowerSettings.BotDifficulty(), Is.EqualTo(0.0).Within(1e-6));
        }
        finally
        {
            Object.Destroy(root);
            EuropeProgress.StorageKey = previousKey;
            PlayerPrefs.DeleteKey(TestKey);
            SaveData.MemoryOnly = previousMemoryOnly;
        }
        yield return null;
    }

    /// <summary>Waits (condition and timeout, never a bare delay) until the map's opening intro has ended.</summary>
    private static IEnumerator WaitIntroEnd(EuropeMapView map)
    {
        float start = Time.realtimeSinceStartup;
        while (map.IntroPlaying && Time.realtimeSinceStartup - start < EuropeMapView.IntroSeconds + 8f) yield return null;
        Assert.That(map.IntroPlaying, Is.False, "the opening intro ends");
    }

    /// <summary>
    /// The opening intro (designer, 2026-12-04; on the globe since 2026-12-05): right after the screen opens the camera
    /// has the whole globe in view (widest zoom, IntroTilt) and the sky around it is drawn; while it plays the tilt and
    /// the zoom only move toward the arrival pose; it ends exactly on it (40 degrees, the arrival framing; the limb of the
    /// globe can show there for a wide framing). A gesture during the intro ends it at once and then acts as usual.
    /// Leaves the map open on its arrival pose (40 degrees).
    /// </summary>
    private static IEnumerator AssertOpeningIntro(UiRoot ui, EuropeScreen screen, EuropeMapView map)
    {
        ui.CloseEurope();
        yield return null;
        ui.OpenEurope();
        Assert.That(map.IntroPlaying, Is.True, "each opening plays the intro");
        Assert.That(screen.IntroPlaying, Is.True);
        Assert.That(map.Tilt, Is.EqualTo(EuropeMapView.IntroTilt).Within(1e-3f), "the intro starts face on");
        Assert.That(map.ViewSize, Is.EqualTo(map.MaxZoomOutSize).Within(1e-4f), "the intro starts with the whole globe in view");
        Assert.That(map.EffectiveTilt(), Is.EqualTo(0f).Within(1e-3f), "the widest view looks straight at the globe");
        float arrivalSize = map.TargetViewSize;
        Vector3 arrivalCenter = map.TargetViewCenter;
        Assert.That(arrivalSize, Is.LessThanOrEqualTo(map.ViewSize + 1e-4f));

        // The sky around the globe: the procedural EuropeSky shader, drawn at the start (the whole planet in view).
        var skyShader = Resources.Load<Shader>("Shaders/EuropeSky");
        Assert.That(skyShader, Is.Not.Null, "Resources/Shaders/EuropeSky.shader");
        Assert.That(skyShader.name, Is.EqualTo("PainterIO/EuropeSky"));
        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            Assert.That(skyShader.isSupported, Is.True);
        Assert.That(map.Sky, Is.Not.Null, "the sky quad exists");
        Assert.That(map.Sky.gameObject.activeInHierarchy, Is.True);
        Assert.That(map.Sky.sharedMaterial.shader, Is.SameAs(skyShader));
        Assert.That(map.SkyVisible, Is.True, "with the whole globe in view the corners look past it");
        // The full screen backdrop continues the sky around the viewport (same rays, same shared HLSL).
        var backdropShader = Resources.Load<Shader>("Shaders/EuropeSkyBackdrop");
        Assert.That(backdropShader, Is.Not.Null, "Resources/Shaders/EuropeSkyBackdrop.shader");
        Assert.That(backdropShader.name, Is.EqualTo(EuropeMapView.BackdropShaderName));
        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            Assert.That(backdropShader.isSupported, Is.True);
        Assert.That(screen.Backdrop, Is.Not.Null);
        Assert.That(map.BackdropSkyVisible, Is.True, "the screen around the map shows the sky at the start");
        Assert.That(screen.Backdrop.material.shader, Is.SameAs(backdropShader));

        float previousTilt = map.Tilt, previousSize = map.ViewSize;
        int between = 0, lowestLabel = int.MaxValue;
        float start = Time.realtimeSinceStartup;
        while (map.IntroPlaying)
        {
            Assert.That(Time.realtimeSinceStartup - start, Is.LessThan(EuropeMapView.IntroSeconds + 8f), "the intro ends");
            yield return null;
            Assert.That(map.Tilt, Is.GreaterThanOrEqualTo(previousTilt - 1e-4f), "the tilt only goes up toward 40");
            Assert.That(map.Tilt, Is.LessThanOrEqualTo(EuropeMapView.DefaultTilt + 1e-4f));
            Assert.That(map.ViewSize, Is.LessThanOrEqualTo(previousSize + 1e-4f), "the zoom only goes in toward the arrival");
            Assert.That(map.ViewSize, Is.GreaterThanOrEqualTo(arrivalSize - 1e-4f));
            if (map.IntroPlaying && map.Tilt > EuropeMapView.IntroTilt + 0.5f && map.Tilt < EuropeMapView.DefaultTilt - 0.5f) between++;
            if (EuropeScreen.ShowsTilt && int.TryParse(screen.TiltLabelText.TrimEnd('°'), out int shown))
                lowestLabel = Mathf.Min(lowestLabel, shown);
            previousTilt = map.Tilt;
            previousSize = map.ViewSize;
        }
        Assert.That(between, Is.GreaterThan(0), "the tilt and the zoom move through in-between values");
        Assert.That(map.Tilt, Is.EqualTo(EuropeMapView.DefaultTilt), "the intro ends exactly at 40 degrees");
        Assert.That(map.ViewSize, Is.EqualTo(arrivalSize), "the intro ends exactly on today's arrival zoom");
        Assert.That(map.TargetViewSize, Is.EqualTo(arrivalSize));
        Assert.That(map.ViewCenter, Is.EqualTo(arrivalCenter));
        // The limb of the globe can show at the arrival pose (it depends on the selected country and on the viewport), so
        // only the backdrop's material is checked against what the map reports.
        if (map.BackdropSkyVisible)
            Assert.That(screen.Backdrop.material.shader, Is.SameAs(backdropShader), "the backdrop continues the sky");
        else
            Assert.That(screen.Backdrop.material, Is.SameAs(screen.Backdrop.defaultMaterial), "no sky: the backdrop is the flat ocean image");
        if (EuropeScreen.ShowsTilt)
        {
            Assert.That(lowestLabel, Is.LessThan((int)EuropeMapView.DefaultTilt), "the label shows the angle while it changes");
            yield return null;
            Assert.That(screen.TiltLabelText, Is.EqualTo("40°"));
        }

        // A gesture during the intro (here the tilt keys) ends it on the arrival pose, then acts as usual.
        ui.CloseEurope();
        yield return null;
        ui.OpenEurope();
        Assert.That(map.IntroPlaying, Is.True);
        map.TiltBy(10f);
        Assert.That(map.IntroPlaying, Is.False, "a gesture ends the intro");
        Assert.That(map.Tilt, Is.EqualTo(EuropeMapView.DefaultTilt + 10f).Within(1e-4f), "then the gesture acts from 40 degrees");
        Assert.That(map.ViewSize, Is.EqualTo(map.TargetViewSize));
        map.TiltBy(-10f);
        Assert.That(map.Tilt, Is.EqualTo(EuropeMapView.DefaultTilt).Within(1e-4f));

        // The arrow buttons too (they change the selection).
        ui.CloseEurope();
        yield return null;
        ui.OpenEurope();
        Assert.That(screen.IntroPlaying, Is.True);
        screen.StepSelection(1);
        Assert.That(screen.IntroPlaying, Is.False, "the arrow buttons end the intro");
        Assert.That(map.Tilt, Is.EqualTo(EuropeMapView.DefaultTilt));
        yield return null;
    }

    private static void AssertCount(System.Collections.Generic.IReadOnlyList<string> list, int count)
    {
        Assert.That(list.Count, Is.EqualTo(count));
    }

    private static bool MapHasLand(RenderTexture map)
    {
        RenderTexture previous = RenderTexture.active;
        var pixels = new Texture2D(map.width, map.height, TextureFormat.RGB24, false);
        try
        {
            RenderTexture.active = map;
            pixels.ReadPixels(new Rect(0, 0, map.width, map.height), 0, 0);
            Color32[] colors = pixels.GetPixels32();
            return System.Array.Exists(colors, color => color.g > 80 && color.b > 80);
        }
        finally
        {
            RenderTexture.active = previous;
            Object.Destroy(pixels);
        }
    }
}
