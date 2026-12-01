// Owned by B4. Contract 15.2: the Options panel (opened from the menu). Son, Vibrations, Langue FR/EN, Qualité
// Auto/Haute/Moyenne/Basse and a version label. Closing the panel flushes SaveData.
// Rule v2.0 (contract 35, docs/powers_ui.json): every power and rule (lasso, spark speed, round time, country size, ...) moved
// to the Powers page (PowersPanel, opened from the menu), so the hidden test settings, the "Règles des biomes" switch, the trait
// matrix button, the lasso switch and the country size row are gone from here. The country size lives only in the Powers page.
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
        private static readonly float[] ZoomChoices = { 1f, 2f, 3f };
        private readonly List<KeyValuePair<Text, string>> rowLabels = new List<KeyValuePair<Text, string>>();
        private readonly UiSwitch sound, haptics, autoZoom, characters;
        private readonly UiSegments language, quality, zoom;
        private readonly RectTransform closeRect;
        private readonly CanvasGroup panelGroup;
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

            sound = Switch(panel, "options.sound", ref y, v => SaveData.SoundOn = v);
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
            zoom = Segments(panel, "options.zoom", ref y, new[] { "options.country_size_1", "options.country_size_2", "options.country_size_3" }, 100f,
                            i => { SaveData.AutoZoomOn = false; autoZoom.Set(false); SaveData.CameraZoom = ZoomChoices[i]; });
            zoomLabel = rowLabels[rowLabels.Count - 1].Key;

            y -= 68f;
            Button reset = UiKit.Btn(panel, "Reset all", new Vector2(450f, 88f), UiKit.NavyLight, 44f, 40, UiKit.Light, OpenReset, out resetLabel);
            UiKit.Place((RectTransform)reset.transform, UiKit.TopCenter, new Vector2(0f, y), new Vector2(450f, 88f));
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
            resetTitle.text = Strings.Get("options.reset_title");
            resetWarning.text = Strings.Get("options.reset_warning");
            resetConfirmLabel.text = Strings.Get("options.reset_confirm");
            resetCancelLabel.text = Strings.Get("options.reset_cancel");
            language.Relabel();
            quality.Relabel();
            zoom.Relabel();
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
            ((Image)closeRect.GetComponent<Button>().targetGraphic).color = Palette.ColorAt(Palette.HumanColor);
            sound.Tick(dt);
            haptics.Tick(dt);
            characters.Tick(dt);
            autoZoom.Tick(dt);
            RefreshZoom();
        }

        // ------------------------------------------------------------------------------------------------------------

        private void Refresh()
        {
            sound.Set(SaveData.SoundOn);
            haptics.Set(SaveData.HapticsOn);
            characters.Set(SaveData.CharactersOn);
            autoZoom.Set(SaveData.AutoZoomOn);
            language.Select(Strings.Language);
            quality.Select(SaveData.Quality);
            RefreshZoom();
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

        public bool ResetConfirmationOpen => resetOverlay.activeSelf;

        private void OpenReset()
        {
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

        protected override void OnHide() => CancelReset();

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
