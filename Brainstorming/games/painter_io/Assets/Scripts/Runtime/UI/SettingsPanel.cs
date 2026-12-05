// Owned by B4. Contract 15.2: the Options panel (opened from the menu). Musique and Bruitages (two volume sliders with a
// speaker icon, UiVolumeSlider, since 2026-12-02; they replaced the "Son" switch), Vibrations, Langue FR/EN, Qualité
// Auto/Haute/Moyenne/Basse, the zoom, the size of the in-round mini-map (Petite/Moyenne/Grande), the ground picture (a
// drop-down list since 2026-12-05, GroundPicker), the
// round time (5/10/15 min, back here from the skills page on 2026-12-02) and a version label. Closing the panel flushes
// SaveData. The country size row (x1/x2/x3/x5) was removed on 2026-12-04: each country now has its own play area
// (docs/COUNTRY_SIZE.md).
// Rule v2.0 (contract 35, docs/powers_ui.json): every power and rule (lasso, spark speed, round time, ...) moved
// to the Powers page (PowersPanel, opened from the menu), so the hidden test settings, the "Règles des biomes" switch, the trait
// matrix button and the lasso switch are gone from here.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    public sealed class SettingsPanel : UiScreen
    {
        public const float PanelWidth = 920f;
        public const float RowHeight = 112f;

        private readonly RectTransform panel;
        private readonly Text title, versionText, closeLabel, resetLabel, resetTitle, resetWarning, resetConfirmLabel, resetCancelLabel;
        private Text zoomLabel;
        private readonly Text groundLabel;
        private readonly RectTransform groundRect;
        private readonly GroundPicker groundList;
        public const float GroundButtonWidth = 440f;
        private static readonly float[] ZoomChoices = { 1f, 2f, 3f };
        private readonly List<KeyValuePair<Text, string>> rowLabels = new List<KeyValuePair<Text, string>>();
        private readonly UiSwitch haptics, autoZoom, characters;
        // 2026-12-02: the "Son" switch became two volume rows, "Musique" and "Bruitages" (UiVolumeSlider).
        private readonly UiVolumeSlider music, effects;
        private UiVolumeSlider keyFocus;
        private int seenPresses;
        public const float VolumeLabelFontSize = 42f;
        private readonly UiSegments language, quality, zoom, miniMap, roundTime;
        private readonly RectTransform closeRect;
        private readonly CanvasGroup panelGroup;
        // Ads (docs/ADS.md): the privacy button sits beside "Reset all" when the ad provider offers a consent form.
        private readonly RectTransform resetRect;
        private readonly Button privacyButton;
        private readonly Text privacyLabel;
        private readonly float resetRowY;
        private readonly GameObject resetOverlay;
        private readonly RectTransform resetDialog;

        public SettingsPanel(UiRoot root) : base(root, "Options", UiRoot.OptionsOrder)
        {
            Image dim = UiKit.FullScreen(CanvasRect, "Dim", UiKit.WithAlpha(UiKit.Navy, 0.7f), false);
            dim.rectTransform.SetAsFirstSibling();

            panel = UiKit.Rect("Panel", Safe);
            panelGroup = panel.gameObject.AddComponent<CanvasGroup>();
            UiKit.Place(panel, UiKit.Center, Vector2.zero, new Vector2(PanelWidth, 1000f));
            Image shadow = UiKit.Rounded(panel, "Shadow", UiKit.WithAlpha(UiKit.Navy, 0.7f), 60f);
            UiKit.Stretch(shadow.rectTransform);
            shadow.rectTransform.offsetMin = new Vector2(-4f, -18f);
            shadow.rectTransform.offsetMax = new Vector2(4f, -6f);
            Image edge = UiKit.Rounded(panel, "Edge", UiKit.WithAlpha(UiKit.Light, 0.16f), 59f);
            UiKit.Stretch(edge.rectTransform);
            edge.rectTransform.offsetMin = new Vector2(-3f, -3f);
            edge.rectTransform.offsetMax = new Vector2(3f, 3f);
            Image panelBg = UiKit.Rounded(panel, "Background", new Color32(0x22, 0x2F, 0x57, 0xFF), 56f);
            UiKit.Stretch(panelBg.rectTransform);

            title = UiKit.Label(panel, "Title", 72, UiKit.Light, TextAnchor.MiddleCenter, true, true);
            float y = -90f;
            UiKit.Place(title.rectTransform, UiKit.TopCenter, new Vector2(0f, y), new Vector2(PanelWidth, 110f));
            y -= 120f;

            music = VolumeRow(panel, "options.music", "Music", ref y, () => SaveData.MusicVolume, v => SaveData.MusicVolume = v, null);
            effects = VolumeRow(panel, "options.sfx", "Sfx", ref y, () => SaveData.SfxVolume, v => SaveData.SfxVolume = v, PlayLevelClick);
            haptics = Switch(panel, "options.haptics", ref y, v => SaveData.HapticsOn = v);
            characters = Switch(panel, "options.characters", ref y, v => SaveData.CharactersOn = v);
            language = Segments(panel, "options.language", ref y, new[] { "options.lang_fr", "options.lang_en" }, 110f,
                                i => Strings.Language = i);
            Text qLabel = RowLabel(panel, "options.quality", y);
            qLabel.rectTransform.anchoredPosition = new Vector2(qLabel.rectTransform.anchoredPosition.x, y);
            y -= 92f;
            quality = new UiSegments(panel, new Vector2(0f, y), new[] { "options.quality_auto", "options.quality_high", "options.quality_medium", "options.quality_low" },
                                     196f, 92f, i => SaveData.Quality = i);
            y -= RowHeight;
            autoZoom = Switch(panel, "options.auto_zoom", ref y, v => SaveData.AutoZoomOn = v);
            zoom = Segments(panel, "options.zoom", ref y, new[] { "options.zoom_1", "options.zoom_2", "options.zoom_3" }, 100f,
                            i => { SaveData.AutoZoomOn = false; autoZoom.Set(false); SaveData.CameraZoom = ZoomChoices[i]; });
            zoomLabel = rowLabels[rowLabels.Count - 1].Key;
            miniMap = Segments(panel, "options.minimap", ref y, new[] { "options.minimap_small", "options.minimap_medium", "options.minimap_large" }, 170f,
                               i => SaveData.MiniMapSize = i);
            // The picture of the free ground: one button that shows the current choice and opens the drop-down list of every
            // choice (GroundPicker, built at the end of the constructor: it covers the whole screen).
            RowLabel(panel, "options.ground", y);
            Button ground = UiKit.Btn(panel, "Ground picture", new Vector2(GroundButtonWidth, 84f), UiKit.NavyLight, 42f, 38, UiKit.Light, OpenGroundList, out groundLabel);
            groundRect = (RectTransform)ground.transform;
            UiKit.Place(groundRect, UiKit.TopCenter, new Vector2(PanelWidth * 0.5f - 64f - GroundButtonWidth * 0.5f, y), new Vector2(GroundButtonWidth, 84f));
            groundLabel.resizeTextForBestFit = true;
            groundLabel.resizeTextMinSize = 24;
            groundLabel.resizeTextMaxSize = 38;
            y -= RowHeight;
            // The round time (a row of the skills page until 2026-12-02). Last row: the panel height follows y, so it
            // shrank by one RowHeight when the country size row below it was removed (2026-12-04).
            roundTime = Segments(panel, "options.round_time", ref y, new[] { "options.round_5", "options.round_10", "options.round_15" }, 130f,
                                 i => SaveData.RoundSeconds = SaveData.RoundSecondsChoices[i]);
            // Its label is the longest of the panel: a smaller size keeps it clear of the three segments.
            rowLabels[rowLabels.Count - 1].Key.fontSize = 40;

            y -= 68f;
            Button reset = UiKit.Btn(panel, "Reset all", new Vector2(450f, 88f), UiKit.NavyLight, 44f, 40, UiKit.Light, OpenReset, out resetLabel);
            resetRect = (RectTransform)reset.transform;
            resetRowY = y;
            UiKit.Place(resetRect, UiKit.TopCenter, new Vector2(0f, y), new Vector2(450f, 88f));
            privacyButton = UiKit.Btn(panel, "Ad privacy", new Vector2(410f, 88f), UiKit.NavyLight, 44f, 36, UiKit.Light, aOnPrivacy, out privacyLabel);
            UiKit.Place((RectTransform)privacyButton.transform, UiKit.TopCenter, new Vector2(218f, y), new Vector2(410f, 88f));
            privacyLabel.resizeTextForBestFit = true;
            privacyLabel.resizeTextMinSize = 24;
            privacyLabel.resizeTextMaxSize = 36;
            privacyButton.gameObject.SetActive(false);
            y -= 110f;

            // Version label (plain text, no hidden gesture any more).
            versionText = UiKit.Label(panel, "Version", 34, UiKit.WithAlpha(UiKit.Light, 0.55f), TextAnchor.MiddleCenter);
            UiKit.Place(versionText.rectTransform, UiKit.TopCenter, new Vector2(0f, y + 10f), new Vector2(420f, 80f));

            // Close.
            Button close = UiKit.Btn(panel, "Close", new Vector2(460f, 130f), Palette.ColorOf(0), 65f, 56, UiKit.Light, OnClose, out closeLabel);
            closeRect = (RectTransform)close.transform;
            closeRect.anchorMin = closeRect.anchorMax = new Vector2(0.5f, 0f);
            closeRect.pivot = new Vector2(0.5f, 0f);
            closeRect.anchoredPosition = new Vector2(0f, 50f);

            // The panel is as tall as its rows (down to the version label) plus the close button.
            panel.sizeDelta = new Vector2(PanelWidth, -(y + 10f) + 50f + 210f);

            Image backdrop = UiKit.FullScreen(Safe, "Reset backdrop", UiKit.WithAlpha(UiKit.Navy, 0.82f), true);
            Button backdropButton = backdrop.gameObject.AddComponent<Button>();
            backdropButton.targetGraphic = backdrop;
            backdropButton.navigation = new Navigation { mode = Navigation.Mode.None };   // arrows steer the pawn, never the UI
            UiKit.Wire(backdropButton, "Cancel reset", CancelReset);
            UiCursor.Hint(backdrop.gameObject, UiCursorKind.Arrow, UiCursorKind.Arrow);   // a tap outside the dialog: no hand
            resetOverlay = backdrop.gameObject;
            resetDialog = UiKit.Rect("Reset confirmation", backdrop.transform);
            UiKit.Place(resetDialog, UiKit.Center, Vector2.zero, new Vector2(880f, 580f));
            Image dialogBg = UiKit.Rounded(resetDialog, "Background", new Color32(0x22, 0x2F, 0x57, 0xFF), 48f);
            UiKit.Stretch(dialogBg.rectTransform);
            resetTitle = UiKit.Label(resetDialog, "Title", 58, UiKit.Light, TextAnchor.MiddleCenter, true, true);
            UiKit.Place(resetTitle.rectTransform, UiKit.TopCenter, new Vector2(0f, -82f), new Vector2(800f, 100f));
            resetWarning = UiKit.Paragraph(resetDialog, "Warning", 40, UiKit.Light, TextAnchor.MiddleCenter, 760f);
            UiKit.Place(resetWarning.rectTransform, UiKit.Center, new Vector2(0f, 35f), new Vector2(760f, 230f));
            Button cancel = UiKit.Btn(resetDialog, "Cancel", new Vector2(350f, 104f), UiKit.NavyLight, 52f, 40, UiKit.Light, CancelReset, out resetCancelLabel);
            UiKit.Place((RectTransform)cancel.transform, UiKit.BottomCenter, new Vector2(-195f, 90f), new Vector2(350f, 104f));
            Button confirm = UiKit.Btn(resetDialog, "Confirm", new Vector2(350f, 104f), new Color32(150, 52, 52, 255), 52f, 40, UiKit.Light, ConfirmReset, out resetConfirmLabel);
            UiKit.Place((RectTransform)confirm.transform, UiKit.BottomCenter, new Vector2(195f, 90f), new Vector2(350f, 104f));
            resetOverlay.SetActive(false);

            // The drop-down list of the ground picture, over everything (a later sibling than the safe area).
            groundList = new GroundPicker(CanvasRect, Safe, PickGround);
        }

        public void OnOpened()
        {
            Refresh();
        }

        public override void Relabel()
        {
            title.text = Strings.Get("options.title");
            foreach (KeyValuePair<Text, string> kv in rowLabels) kv.Key.text = Strings.Get(kv.Value);
            versionText.text = Strings.Format("options.version", Application.version);
            closeLabel.text = Strings.Get("options.close");
            resetLabel.text = Strings.Get("options.reset_all");
            privacyLabel.text = Strings.Get("ads.privacy.button");
            resetTitle.text = Strings.Get("options.reset_title");
            resetWarning.text = Strings.Get("options.reset_warning");
            resetConfirmLabel.text = Strings.Get("options.reset_confirm");
            resetCancelLabel.text = Strings.Get("options.reset_cancel");
            language.Relabel();
            quality.Relabel();
            zoom.Relabel();
            miniMap.Relabel();
            roundTime.Relabel();
            Refresh();
        }

        public override void Tick(float dt)
        {
            // Fit the panel inside the safe area (landscape windows, small screens).
            float availH = Safe.rect.height - 60f, availW = Safe.rect.width - 40f;
            float h = panel.sizeDelta.y, w = panel.sizeDelta.x;
            float s = 1f;
            if (h > 0f && availH > 0f) s = Mathf.Min(s, availH / h);
            if (w > 0f && availW > 0f) s = Mathf.Min(s, availW / w);
            panel.localScale = new Vector3(s, s, 1f);
            resetDialog.localScale = new Vector3(s, s, 1f);
            groundList.Tick(s);
            ((Image)closeRect.GetComponent<Button>().targetGraphic).color = Palette.ColorAt(Palette.HumanColor);
            music.Tick();
            effects.Tick();
            TickVolumeKeys();
            haptics.Tick(dt);
            characters.Tick(dt);
            autoZoom.Tick(dt);
            RefreshZoom();
        }

        // ------------------------------------------------------------------------------------------------------------

        private void Refresh()
        {
            music.Refresh();
            effects.Refresh();
            haptics.Set(SaveData.HapticsOn);
            characters.Set(SaveData.CharactersOn);
            autoZoom.Set(SaveData.AutoZoomOn);
            language.Select(Strings.Language);
            quality.Select(SaveData.Quality);
            miniMap.Select(SaveData.MiniMapSize);
            groundLabel.text = GroundPictures.Label(SaveData.GroundPicture);
            groundList.Relabel(SaveData.GroundPicture);
            int round = 0;
            for (int i = 1; i < SaveData.RoundSecondsChoices.Length; i++)
                if (Mathf.Abs(SaveData.RoundSeconds - SaveData.RoundSecondsChoices[i]) < Mathf.Abs(SaveData.RoundSeconds - SaveData.RoundSecondsChoices[round])) round = i;
            roundTime.Select(round);
            RefreshZoom();
            RefreshPrivacy();
        }

        /// <summary>Ads: the privacy button shows beside "Reset all" when the provider offers a consent form (GDPR), else "Reset all" keeps the row.</summary>
        private void RefreshPrivacy()
        {
            bool privacy = AdService.PrivacyOptionsAvailable;
            if (privacyButton.gameObject.activeSelf != privacy) privacyButton.gameObject.SetActive(privacy);
            resetRect.sizeDelta = new Vector2(privacy ? 410f : 450f, 88f);
            resetRect.anchoredPosition = new Vector2(privacy ? -218f : 0f, resetRowY);
        }

        private async void aOnPrivacy()
        {
            try
            {
                await AdService.aShowPrivacyOptions();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[PainterIO] Ad privacy options failed: " + e.Message);
            }
        }

        private void RefreshZoom()
        {
            float value = SaveData.CameraZoom;
            zoomLabel.text = Strings.Get("options.zoom") + " ×" + Strings.Decimal(value, 2);
            int selected = -1;
            for (int i = 0; i < ZoomChoices.Length; i++)
                if (Mathf.Abs(value - ZoomChoices[i]) < 0.005f) { selected = i; break; }
            zoom.Select(selected);
        }

        private void OnClose()
        {
            if (Root != null) Root.CloseOptions();
        }

        /// <summary>The ground picture button: opens the drop-down list, the current choice highlighted.</summary>
        private void OpenGroundList()
        {
            groundList.Open(groundRect, panel.localScale.x, SaveData.GroundPicture);
        }

        /// <summary>A row of the drop-down list was tapped: store the choice (canonical) and show it on the button.</summary>
        private void PickGround(string choice)
        {
            SaveData.GroundPicture = GroundPictures.Canonical(choice);
            groundLabel.text = GroundPictures.Label(SaveData.GroundPicture);
        }

        /// <summary>True while the drop-down list of the ground picture is open.</summary>
        public bool GroundListOpen => groundList.IsOpen;

        /// <summary>Closes the drop-down list of the ground picture without changing the choice (Escape, Android back).</summary>
        public void CloseGroundList() => groundList.Close();

        /// <summary>The drop-down list of the ground picture (tests).</summary>
        public GroundPicker GroundList => groundList;

        public bool ResetConfirmationOpen => resetOverlay.activeSelf;

        /// <summary>The round time row (tests).</summary>
        public UiSegments RoundTime => roundTime;

        /// <summary>
        /// Enter / Space: Close; with the ground list open, closes the list only. Nothing while the reset confirmation is open
        /// (a reset is never confirmed from the keyboard).
        /// </summary>
        public override bool PrimaryAction()
        {
            if (GroundListOpen) CloseGroundList();
            else if (!ResetConfirmationOpen) Press(closeRect.GetComponent<Button>());
            return true;
        }

        private void OpenReset()
        {
            CloseGroundList();
            panelGroup.interactable = false;
            resetOverlay.SetActive(true);
            UiKit.Deselect();
        }

        public void CancelReset()
        {
            resetOverlay.SetActive(false);
            panelGroup.interactable = true;
            UiKit.Deselect();
        }

        private void ConfirmReset()
        {
            SaveData.ResetOptionsAndPowers();
            EuropeProgress.ResetProgress();
            SaveData.Flush();
            CancelReset();
            Relabel();
        }

        protected override void OnHide()
        {
            CloseGroundList();
            CancelReset();
            SetKeyFocus(null);
        }

        /// <summary>Rule v1.7: the round time limit in minutes ("15 min"). Public static for tests.</summary>
        public static string RoundValueText(float seconds, int language)
        {
            return Strings.FormatIn(language, "options.minutes_value", Strings.Decimal(seconds / 60.0, 0, language));
        }

        private Text RowLabel(RectTransform parent, string key, float y)
        {
            Text t = UiKit.Label(parent, key, 46, UiKit.Light, TextAnchor.MiddleLeft);
            t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2(0f, 1f);
            t.rectTransform.pivot = new Vector2(0f, 0.5f);
            t.rectTransform.sizeDelta = new Vector2(480f, 80f);
            t.rectTransform.anchoredPosition = new Vector2(64f, y);
            rowLabels.Add(new KeyValuePair<Text, string>(t, key));
            return t;
        }

        /// <summary>The music and sound effects rows (tests).</summary>
        public UiVolumeSlider MusicSlider => music;
        public UiVolumeSlider EffectsSlider => effects;

        /// <summary>
        /// A volume row: the label on the left, then the speaker icon and the slider up to the right margin of the panel
        /// (the switches' right edge). The label is a little smaller than the others so "Sound effects" stays clear of the icon.
        /// </summary>
        private UiVolumeSlider VolumeRow(RectTransform parent, string key, string name, ref float y, System.Func<float> read,
                                         System.Action<float> write, System.Action released)
        {
            Text label = RowLabel(parent, key, y);
            label.fontSize = (int)VolumeLabelFontSize;
            float right = PanelWidth * 0.5f - 64f - UiVolumeSlider.KnobSize * 0.5f;
            float left = right - 310f;
            float iconX = left - 26f - UiVolumeSlider.IconSize * 0.5f;
            var slider = new UiVolumeSlider(parent, name, y, iconX, left, right, read, write, released);
            y -= RowHeight;
            return slider;
        }

        /// <summary>
        /// Keyboard for the volume rows while the panel is open (and no confirmation is): Left / Right move the focused row
        /// by 10 %, Up / Down pick the row (the music row first; a pointer press on a slider also gives it the focus). The focus
        /// ring shows from the first key press until the panel closes or a pointer takes over.
        /// </summary>
        private void TickVolumeKeys()
        {
            if (UiSliderInput.PressCount != seenPresses)
            {
                // A pointer took over: hide the keyboard focus ring (the pressed row gets the focus for the next key).
                seenPresses = UiSliderInput.PressCount;
                SetKeyFocus(null);
            }
            if (!Visible || ResetConfirmationOpen || GroundListOpen) return;
            UnityEngine.InputSystem.Keyboard kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null) return;
            bool up = kb.upArrowKey.wasPressedThisFrame, down = kb.downArrowKey.wasPressedThisFrame;
            int step = kb.leftArrowKey.wasPressedThisFrame ? -1 : (kb.rightArrowKey.wasPressedThisFrame ? 1 : 0);
            if (!up && !down && step == 0) return;
            UiVolumeSlider current = keyFocus ?? (UiSliderInput.LastPressed == effects ? effects : music);
            if (up) current = music;
            else if (down) current = effects;
            SetKeyFocus(current);
            if (step != 0) current.Step(step);
        }

        private void SetKeyFocus(UiVolumeSlider slider)
        {
            keyFocus = slider;
            music.SetFocused(slider == music);
            effects.SetFocused(slider == effects);
        }

        /// <summary>The effects row plays the UI click at its new level when a drag or a key step ends.</summary>
        private static void PlayLevelClick()
        {
            try
            {
                Sfx.PlayUiClick();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[PainterIO] Options level click failed: " + e.Message);
            }
        }

        private UiSwitch Switch(RectTransform parent, string key, ref float y, System.Action<bool> onChange)
        {
            RowLabel(parent, key, y);
            var sw = new UiSwitch(parent, new Vector2(PanelWidth * 0.5f - 64f - 80f, y), onChange);
            y -= RowHeight;
            return sw;
        }

        private UiSegments Segments(RectTransform parent, string key, ref float y, string[] keys, float width, System.Action<int> onPick)
        {
            RowLabel(parent, key, y);
            float total = keys.Length * width + (keys.Length - 1) * 12f;
            var seg = new UiSegments(parent, new Vector2(PanelWidth * 0.5f - 64f - total * 0.5f, y), keys, width, 84f, onPick);
            y -= RowHeight;
            return seg;
        }
    }

    /// <summary>An on/off pill switch (track + knob), language neutral. Used by the Options and Pause panels.</summary>
    public sealed class UiSwitch
    {
        public const float Width = 150f, Height = 80f;
        private readonly Image track;
        private readonly RectTransform knob;
        private readonly RectTransform rect;
        private readonly System.Action<bool> onChange;
        private bool on;
        private float knobX;

        public UiSwitch(RectTransform parent, Vector2 topCenterPos, System.Action<bool> onChange)
        {
            this.onChange = onChange;
            Button b = UiKit.Btn(parent, "Switch", new Vector2(Width, Height), UiKit.NavyLight, Height * 0.5f, 0, UiKit.Light, Toggle, out _);
            RectTransform rt = (RectTransform)b.transform;
            UiKit.Place(rt, UiKit.TopCenter, topCenterPos, new Vector2(Width, Height));
            rect = rt;
            track = (Image)b.targetGraphic;
            Image k = UiKit.Img(rt, "Knob", UiKit.CircleSprite, UiKit.Light);
            knob = k.rectTransform;
            UiKit.Place(knob, UiKit.Center, Vector2.zero, new Vector2(Height - 14f, Height - 14f));
            UiKit.AddShadow(k.gameObject);
            Set(false);
            knob.anchoredPosition = new Vector2(knobX, 0f);
        }

        public bool On => on;

        /// <summary>The switch's rect (the powers page re-anchors it to the right edge of its row).</summary>
        public RectTransform Rect => rect;

        public void Set(bool value)
        {
            on = value;
            track.color = on ? Palette.ColorAt(Palette.HumanColor) : UiKit.NavyLight;
            knobX = on ? (Width - Height) * 0.5f : -(Width - Height) * 0.5f;
        }

        public void Tick(float dt)
        {
            Vector2 p = knob.anchoredPosition;
            p.x = Mathf.MoveTowards(p.x, knobX, dt * 900f);
            knob.anchoredPosition = p;
            if (on) track.color = Palette.ColorAt(Palette.HumanColor);
        }

        private void Toggle()
        {
            Set(!on);
            onChange?.Invoke(on);
        }
    }

    /// <summary>A row of exclusive pill buttons (Langue FR/EN, Qualité Auto/Haute/Moyenne/Basse).</summary>
    public sealed class UiSegments
    {
        private readonly Image[] bgs;
        private readonly Text[] labels;
        private readonly string[] keys;
        private readonly System.Action<int> onPick;
        private int selected = -1;

        public UiSegments(RectTransform parent, Vector2 topCenterPos, string[] keys, float width, float height, System.Action<int> onPick)
        {
            this.keys = keys;
            this.onPick = onPick;
            bgs = new Image[keys.Length];
            labels = new Text[keys.Length];
            float total = keys.Length * width + (keys.Length - 1) * 12f;
            for (int i = 0; i < keys.Length; i++)
            {
                int index = i;
                Button b = UiKit.Btn(parent, "Segment" + i, new Vector2(width, height), UiKit.NavyLight, height * 0.5f, 38, UiKit.Light,
                                     () => Pick(index), out Text label);
                float x = topCenterPos.x - total * 0.5f + width * 0.5f + i * (width + 12f);
                UiKit.Place((RectTransform)b.transform, UiKit.TopCenter, new Vector2(x, topCenterPos.y), new Vector2(width, height));
                bgs[i] = (Image)b.targetGraphic;
                labels[i] = label;
            }
            Relabel();
        }

        public int Selected => selected;

        public void Relabel()
        {
            for (int i = 0; i < keys.Length; i++) labels[i].text = Strings.Get(keys[i]);
        }

        public void Select(int index)
        {
            selected = index;
            for (int i = 0; i < bgs.Length; i++)
            {
                bool sel = i == index;
                bgs[i].color = sel ? UiKit.Light : UiKit.NavyLight;
                labels[i].color = sel ? UiKit.Navy : UiKit.Light;
            }
        }

        private void Pick(int index)
        {
            Select(index);
            onPick?.Invoke(index);
        }
    }
}
