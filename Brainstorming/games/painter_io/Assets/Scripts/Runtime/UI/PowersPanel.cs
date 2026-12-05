// Rule v2.0 (contract 15.2 and 35, docs/powers_ui.json): the Powers page. The biome cards of the menu only pick the visual and
// audio theme; every power and rule is set here, from the table PowerSettings.All. The page replaces the menu content (UiRoot hides
// the menu while it is open), opened by the "Pouvoirs" / "Powers" button next to Options and closed by its Back button (or the
// Escape / back action).
//
// Layout: a header (Back button and title), then one vertical scroll list (ScrollRect with a RectMask2D viewport: touch drag and
// mouse wheel). The list starts with a preset block (Classic, Liquid, Fire, Electric and Reset), then the rows of PowerSettings.All
// under one header per PowerGroup. A row (PowerRowView) shows its icon, name, one-line description, the switch when it has one and,
// below, its values (minus, number, plus) or its options (segmented control). Rows whose values are inactive are dimmed.
// Every control writes through PowerSettings (so SaveData.Changed fires and the attract match behind restarts as GameDirector does);
// this page keeps no state of its own and re-reads PowerSettings on every SaveData.Changed (UiRoot relabels all screens).
//
// Rule v2.1 (docs/skills/SKILLS_CONTRACT.md): the player reads "Compétences" / "Skills" (the code keeps its names). The list
// starts with two option rows (OptionRowView): "Arbre de compétences" / "Skill tree" (SkillProgress.TreeOn, on by default) and
// "Mélange de biomes" / "Biome mix" (SkillProgress.BiomeMixOn, off by default). While the skill tree is on, what it overrides
// is shown greyed and does not react: the preset buttons and the rows of PowerSettings.OverriddenByTree (the biome powers, both
// field bonuses, safe self-crossing and the lasso). The base rules, the round rows and the bot difficulty stay active.
// A third option row, "Affichage du nombre d'images par seconde" / "Show frames per second" (SaveData.ShowFps, off by
// default), is a pure display preference (FpsCounter): the Reset button and the presets leave it alone.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    public sealed class PowersPanel : UiScreen
    {
        /// <summary>Width of the list (rows, preset block, group headers); narrower safe areas shrink it.</summary>
        public const float ListWidth = 1000f;
        public const float SideMargin = 16f;
        /// <summary>Distance from the safe top to the top of the list (the header: Back button and title).</summary>
        public const float HeaderHeight = 200f;
        public const float BottomMargin = 24f;
        public const float RowGap = 14f;
        public const float GroupHeaderHeight = 96f;
        public const float PresetBlockHeight = 206f;
        public const float EndPadding = 48f;
        /// <summary>Opacity of the navy veil over the attract match behind the page.</summary>
        public const float DimAlpha = 0.9f;
        /// <summary>Mouse wheel speed in canvas units per notch.</summary>
        public const float WheelSensitivity = 60f;

        private readonly Text title, backLabel, presetsTitle, resetLabel;
        private readonly RectTransform viewport, content;
        private readonly ScrollRect scroll;
        private readonly Button resetButton;
        private readonly Button[] presetButtons;
        private readonly Image[] presetFaces;
        private readonly Text[] presetLabels;
        private readonly string[] presetIds;
        private readonly List<RectTransform> boxes = new List<RectTransform>();
        private readonly List<PowerRowView> rows = new List<PowerRowView>();
        private readonly List<OptionRowView> options = new List<OptionRowView>();
        private readonly List<KeyValuePair<Text, PowerGroup>> groupTitles = new List<KeyValuePair<Text, PowerGroup>>();
        private readonly GameObject helpOverlay;
        private readonly RectTransform helpDialog;
        private readonly Text helpTitle, helpDescription, helpCloseLabel;
        private readonly PowerDemoPlayer helpDemo;
        private PowerDef helpPower;
        private float widthSeen = -1f;

        public PowersPanel(UiRoot root) : base(root, "Powers", UiRoot.MenuOrder + 2)
        {
            // A navy veil over the attract match; it also keeps the page's touches from reaching anything behind.
            Image dim = UiKit.FullScreen(CanvasRect, "Dim", UiKit.WithAlpha(UiKit.Navy, DimAlpha), true);
            dim.rectTransform.SetAsFirstSibling();

            // Header: Back button (left) and title.
            Button back = UiKit.Btn(Safe, "Back", new Vector2(200f, 88f), UiKit.PanelNavy, 40f, 36, UiKit.Light, OnBack, out backLabel);
            UiKit.Place((RectTransform)back.transform, UiKit.TopLeft, new Vector2(24f + 100f, -80f), new Vector2(200f, 88f));
            title = UiKit.Label(Safe, "Title", 58, UiKit.Light, TextAnchor.MiddleCenter, true, true);
            UiKit.Place(title.rectTransform, UiKit.TopCenter, new Vector2(0f, -80f), new Vector2(600f, 110f));

            // The scroll list: a transparent hit image (so a drag that starts between rows still scrolls), a rect mask and the content.
            Image hit = UiKit.Img(Safe, "Viewport", null, new Color(1f, 1f, 1f, 0f), true);
            hit.canvasRenderer.cullTransparentMesh = false;
            viewport = hit.rectTransform;
            UiKit.Stretch(viewport);
            viewport.offsetMin = new Vector2(SideMargin, BottomMargin);
            viewport.offsetMax = new Vector2(-SideMargin, -HeaderHeight);
            hit.gameObject.AddComponent<RectMask2D>();
            content = UiKit.Rect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, 100f);
            scroll = hit.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.elasticity = 0.1f;
            scroll.inertia = true;
            scroll.decelerationRate = 0.135f;
            scroll.scrollSensitivity = WheelSensitivity;

            // Rule v2.1: the options of the page (skill tree mode, biome mix, then the frames per second display), the first things of the list.
            float y = 0f;
            options.Add(new OptionRowView(Box("OptionTree", y, OptionRowView.Height), "power.option.tree.name", "power.option.tree.desc",
                                          () => SkillProgress.TreeOn, on => { SkillProgress.TreeOn = on; RefreshAll(); }));
            y += OptionRowView.Height + RowGap;
            options.Add(new OptionRowView(Box("OptionBiomeMix", y, OptionRowView.Height), "power.option.mix.name", "power.option.mix.desc",
                                          () => SkillProgress.BiomeMixOn, on => { SkillProgress.BiomeMixOn = on; RefreshAll(); }));
            y += OptionRowView.Height + RowGap;
            options.Add(new OptionRowView(Box("OptionFps", y, OptionRowView.Height), "power.option.fps.name", "power.option.fps.desc",
                                          () => SaveData.ShowFps, on => { SaveData.ShowFps = on; RefreshAll(); }));
            y += OptionRowView.Height + RowGap;

            // Preset block (greyed while the skill tree is on: a preset only sets skill switches).
            RectTransform presetBlock = Box("Presets", y, PresetBlockHeight);
            Image presetBg = UiKit.Rounded(presetBlock, "Bg", UiKit.WithAlpha(UiKit.PanelNavy, 0.94f), 36f, true);
            UiKit.Stretch(presetBg.rectTransform);
            presetsTitle = UiKit.Label(presetBlock, "PresetsTitle", 42, UiKit.Saffron, TextAnchor.MiddleLeft, false);
            UiKit.Place(presetsTitle.rectTransform, UiKit.TopLeft, new Vector2(24f + 260f, -54f), new Vector2(520f, 70f));
            resetButton = UiKit.Btn(presetBlock, "ResetAll", new Vector2(340f, 76f), UiKit.NavyLight, 38f, 30, UiKit.Light,
                                    () => PowerSettings.ResetToDefaults(), out resetLabel);
            UiKit.Place((RectTransform)resetButton.transform, UiKit.TopRight, new Vector2(-(24f + 170f), -54f), new Vector2(340f, 76f));
            IReadOnlyList<PowerPreset> presets = PowerSettings.Presets;
            presetButtons = new Button[presets.Count];
            presetFaces = new Image[presets.Count];
            presetLabels = new Text[presets.Count];
            presetIds = new string[presets.Count];
            for (int i = 0; i < presets.Count; i++)
            {
                string presetId = presets[i].Id;
                Button pb = UiKit.Btn(presetBlock, "Preset" + presetId, new Vector2(230f, 84f), UiKit.NavyLight, 42f, 34, UiKit.Light,
                                      () => { if (!SkillProgress.TreeOn) PowerSettings.ApplyPreset(presetId); }, out Text presetLabel);
                UiKit.Place((RectTransform)pb.transform, UiKit.TopCenter, new Vector2(0f, -148f), new Vector2(230f, 84f));
                presetButtons[i] = pb;
                presetFaces[i] = (Image)pb.targetGraphic;
                presetLabels[i] = presetLabel;
                presetIds[i] = presetId;
            }
            LayoutPresets(ListWidth);
            y += PresetBlockHeight + RowGap;

            // Group headers and rows, in the order of the table.
            PowerGroup lastGroup = PowerGroup.BiomePower;
            bool first = true;
            IReadOnlyList<PowerDef> all = PowerSettings.All;
            for (int k = 0; k < all.Count; k++)
            {
                PowerDef def = all[k];
                if (!PowerSettings.OnPage(def)) continue;   // the round settings are in the Options panel
                if (first || def.Group != lastGroup)
                {
                    first = false;
                    lastGroup = def.Group;
                    RectTransform header = Box("Group" + def.Group, y, GroupHeaderHeight);
                    Text groupText = UiKit.Label(header, "Title", 44, UiKit.Saffron, TextAnchor.LowerLeft, false);
                    UiKit.Stretch(groupText.rectTransform);
                    groupText.rectTransform.offsetMin = new Vector2(24f, 8f);
                    groupText.rectTransform.offsetMax = new Vector2(-24f, -4f);
                    groupTitles.Add(new KeyValuePair<Text, PowerGroup>(groupText, def.Group));
                    y += GroupHeaderHeight;
                }
                float rowHeight = PowerRowView.HeightOf(def);
                RectTransform rowBox = Box("Row" + def.Id, y, rowHeight);
                rows.Add(new PowerRowView(rowBox, def, () => OpenHelp(def)));
                y += rowHeight + RowGap;
            }
            content.sizeDelta = new Vector2(0f, y + EndPadding);

            // One reusable modal. It is a later sibling than the list, so its backdrop captures all underlying taps.
            Image backdrop = UiKit.FullScreen(Safe, "Power help backdrop", UiKit.WithAlpha(UiKit.Navy, 0.86f), true);
            Button backdropButton = backdrop.gameObject.AddComponent<Button>();
            backdropButton.targetGraphic = backdrop;
            backdropButton.navigation = new Navigation { mode = Navigation.Mode.None };   // arrows steer the pawn, never the UI
            UiKit.Wire(backdropButton, "Close power help", CloseHelp);
            UiCursor.Hint(backdrop.gameObject, UiCursorKind.Arrow, UiCursorKind.Arrow);   // a tap outside the dialog: no hand
            helpOverlay = backdrop.gameObject;
            helpDialog = UiKit.Rect("Power help dialog", backdrop.transform);
            UiKit.Place(helpDialog, UiKit.Center, Vector2.zero, new Vector2(880f, 1050f));
            Image dialogBg = UiKit.Rounded(helpDialog, "Background", new Color32(0x22, 0x2F, 0x57, 0xFF), 48f, true);
            UiKit.Stretch(dialogBg.rectTransform);
            // Consume clicks on the dialog itself instead of letting them close the backdrop.
            Button dialogBlocker = dialogBg.gameObject.AddComponent<Button>();
            dialogBlocker.targetGraphic = dialogBg;
            dialogBlocker.transition = Selectable.Transition.None;
            dialogBlocker.navigation = new Navigation { mode = Navigation.Mode.None };
            helpTitle = UiKit.Label(helpDialog, "Title", 56, UiKit.Light, TextAnchor.MiddleCenter, true, true);
            helpTitle.resizeTextForBestFit = true;
            helpTitle.resizeTextMinSize = 34;
            helpTitle.resizeTextMaxSize = 56;
            UiKit.Place(helpTitle.rectTransform, UiKit.TopCenter, new Vector2(0f, -72f), new Vector2(760f, 100f));

            Image videoBg = UiKit.Rounded(helpDialog, "Video background", UiKit.Navy, 24f);
            UiKit.Place(videoBg.rectTransform, UiKit.TopCenter, new Vector2(0f, -328f), new Vector2(768f, 432f));
            RectTransform videoRect = UiKit.Rect("Power demo", videoBg.transform);
            UiKit.Stretch(videoRect);
            videoRect.offsetMin = new Vector2(6f, 6f);
            videoRect.offsetMax = new Vector2(-6f, -6f);
            var video = videoRect.gameObject.AddComponent<RawImage>();
            video.raycastTarget = false;
            helpDemo = PowerDemoPlayer.Attach(video);

            helpDescription = UiKit.Paragraph(helpDialog, "Description", 36, UiKit.Light, TextAnchor.MiddleCenter, 760f);
            helpDescription.verticalOverflow = VerticalWrapMode.Truncate;
            helpDescription.resizeTextForBestFit = true;
            helpDescription.resizeTextMinSize = 24;
            helpDescription.resizeTextMaxSize = 36;
            UiKit.Place(helpDescription.rectTransform, UiKit.Center, new Vector2(0f, -155f), new Vector2(760f, 245f));
            Button closeHelp = UiKit.Btn(helpDialog, "Close", new Vector2(360f, 104f), UiKit.NavyLight, 52f, 40,
                                         UiKit.Light, CloseHelp, out helpCloseLabel);
            UiKit.Place((RectTransform)closeHelp.transform, UiKit.BottomCenter, new Vector2(0f, 80f), new Vector2(360f, 104f));
            helpOverlay.SetActive(false);
        }

        /// <summary>The rows of the list, in table order (tests).</summary>
        internal IReadOnlyList<PowerRowView> Rows => rows;

        /// <summary>The option rows of the top of the list: 0 the skill tree, 1 the biome mix, 2 the frames per second display (tests).</summary>
        internal IReadOnlyList<OptionRowView> Options => options;

        /// <summary>The scroll rect of the list (tests).</summary>
        internal ScrollRect Scroll => scroll;

        /// <summary>The button of a preset (tests), null for an unknown id.</summary>
        internal Button PresetButton(string id)
        {
            int i = System.Array.IndexOf(presetIds, id);
            return i >= 0 ? presetButtons[i] : null;
        }

        /// <summary>The "Reset" button (tests).</summary>
        internal Button ResetButton => resetButton;

        /// <summary>The id of the preset button drawn highlighted, null when none (tests).</summary>
        internal string HighlightedPreset
        {
            get
            {
                for (int i = 0; i < presetFaces.Length; i++)
                {
                    if (presetFaces[i].color == UiKit.Light) return presetIds[i];
                }
                return null;
            }
        }

        /// <summary>Called by UiRoot when the page opens: redraws every control from PowerSettings.</summary>
        public void OnOpened()
        {
            RefreshAll();
        }

        protected override void OnShow()
        {
            RefreshAll();
            widthSeen = -1f;   // refit the rows to the safe area on the first tick
        }

        protected override void OnHide() => CloseHelp();

        /// <summary>Whether an explanation modal is currently displayed.</summary>
        public bool HelpOpen => helpOverlay.activeSelf;

        private void OpenHelp(PowerDef def)
        {
            helpPower = def;
            RelabelHelp();
            helpOverlay.SetActive(true);
            helpDemo.Show(def.Id);
            UiKit.Deselect();
        }

        public void CloseHelp()
        {
            helpDemo.Stop();
            helpOverlay.SetActive(false);
            helpPower = null;
            UiKit.Deselect();
        }

        private void RelabelHelp()
        {
            helpCloseLabel.text = Strings.Get("options.close");
            if (helpPower == null) return;
            helpTitle.text = Strings.Get(helpPower.NameKey);
            helpDescription.text = PowerHelpContent.Description(helpPower.Id);
        }

        public override void Relabel()
        {
            title.text = Strings.Get("powers.title");
            backLabel.text = Strings.Get("options.back");
            presetsTitle.text = Strings.Get("power.presets");
            resetLabel.text = Strings.Get("power.reset");
            for (int i = 0; i < presetLabels.Length; i++) presetLabels[i].text = Strings.Get(PresetNameKey(presetIds[i]));
            for (int g = 0; g < groupTitles.Count; g++) groupTitles[g].Key.text = Strings.Get(GroupKey(groupTitles[g].Value));
            for (int o = 0; o < options.Count; o++) options[o].Relabel();
            for (int r = 0; r < rows.Count; r++) rows[r].Relabel();
            RefreshPresets();
            RefreshGroupTitles();
            RelabelHelp();
        }

        public override void Tick(float dt)
        {
            FitWidth();
            if (!Visible) return;
            float scale = Mathf.Min(1f, Mathf.Max(0.01f, (Safe.rect.width - 40f) / 880f),
                                    Mathf.Max(0.01f, (Safe.rect.height - 40f) / 1050f));
            helpDialog.localScale = new Vector3(scale, scale, 1f);
            for (int o = 0; o < options.Count; o++) options[o].Tick(dt);
            for (int r = 0; r < rows.Count; r++) rows[r].Tick(dt);
        }

        // ------------------------------------------------------------------------------------------------------------

        /// <summary>The Strings key of a group header.</summary>
        internal static string GroupKey(PowerGroup group)
        {
            switch (group)
            {
                case PowerGroup.BiomePower: return "power.group.biome";
                case PowerGroup.FieldBonus: return "power.group.bonus";
                case PowerGroup.Lasso: return "power.group.lasso";
                case PowerGroup.Round: return "power.group.round";
                case PowerGroup.Bots: return "power.group.bots";
                default: return "power.group.base";
            }
        }

        private static string PresetNameKey(string presetId)
        {
            IReadOnlyList<PowerPreset> presets = PowerSettings.Presets;
            for (int i = 0; i < presets.Count; i++)
            {
                if (presets[i].Id == presetId) return presets[i].NameKey;
            }
            return "power.preset." + presetId;
        }

        private void OnBack()
        {
            if (HelpOpen) { CloseHelp(); return; }
            if (Root != null) Root.ClosePowers();
        }

        /// <summary>Enter / Space: closes the explanation that is open, else leaves the page (its Back button).</summary>
        public override bool PrimaryAction()
        {
            UiRoot.RaiseButtonClicked();
            OnBack();
            return true;
        }

        private void RefreshAll()
        {
            for (int o = 0; o < options.Count; o++) options[o].Refresh();
            for (int r = 0; r < rows.Count; r++) rows[r].Refresh();
            RefreshPresets();
            RefreshGroupTitles();
        }

        /// <summary>
        /// The preset that matches the current switches is drawn light on navy text, the others navy. Rule v2.1: while the
        /// skill tree is on the presets do nothing (they only set skill switches): no highlight, greyed, not clickable.
        /// </summary>
        private void RefreshPresets()
        {
            bool locked = SkillProgress.TreeOn;
            string match = locked ? null : PowerSettings.MatchingPreset();
            float alpha = locked ? PowerRowView.LockedAlpha : 1f;
            presetsTitle.color = UiKit.WithAlpha(UiKit.Saffron, alpha);
            for (int i = 0; i < presetFaces.Length; i++)
            {
                bool selected = match != null && presetIds[i] == match;
                presetButtons[i].interactable = !locked;
                presetFaces[i].color = UiKit.WithAlpha(selected ? UiKit.Light : UiKit.NavyLight, alpha);
                presetLabels[i].color = UiKit.WithAlpha(selected ? UiKit.Navy : UiKit.Light, alpha);
            }
        }

        /// <summary>Rule v2.1: the header of a group whose rows the skill tree overrides is greyed like its rows.</summary>
        private void RefreshGroupTitles()
        {
            bool tree = SkillProgress.TreeOn;
            for (int g = 0; g < groupTitles.Count; g++)
            {
                PowerGroup group = groupTitles[g].Value;
                bool locked = tree && (group == PowerGroup.BiomePower || group == PowerGroup.FieldBonus || group == PowerGroup.Lasso);
                groupTitles[g].Key.color = UiKit.WithAlpha(UiKit.Saffron, locked ? PowerRowView.LockedAlpha : 1f);
            }
        }

        /// <summary>A top-anchored, horizontally centered box of the list (its width follows the safe area, see FitWidth).</summary>
        private RectTransform Box(string name, float top, float height)
        {
            RectTransform rt = UiKit.Rect(name, content);
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(ListWidth, height);
            rt.anchoredPosition = new Vector2(0f, -top);
            boxes.Add(rt);
            return rt;
        }

        /// <summary>The list is ListWidth wide, narrower when the safe area (minus the margins) is: boxes and preset buttons follow.</summary>
        private void FitWidth()
        {
            float available = viewport.rect.width;
            if (!(available > 1f)) return;
            float w = Mathf.Min(ListWidth, available);
            if (Mathf.Abs(w - widthSeen) < 0.01f) return;
            widthSeen = w;
            for (int b = 0; b < boxes.Count; b++) boxes[b].sizeDelta = new Vector2(w, boxes[b].sizeDelta.y);
            LayoutPresets(w);
        }

        private void LayoutPresets(float width)
        {
            int n = presetButtons.Length;
            if (n == 0) return;
            const float gap = 10f;
            float buttonWidth = Mathf.Clamp((width - 32f - gap * (n - 1)) / n, 120f, 240f);
            for (int i = 0; i < n; i++)
            {
                RectTransform rt = (RectTransform)presetButtons[i].transform;
                rt.sizeDelta = new Vector2(buttonWidth, 84f);
                rt.anchoredPosition = new Vector2((i - (n - 1) * 0.5f) * (buttonWidth + gap), -148f);
            }
        }
    }

    /// <summary>
    /// One row of the Powers page: icon, name, one-line description, the switch (when the row has one) and, below, its values
    /// (a stepper each) or its options (a segmented control). The row reads and writes PowerSettings only.
    /// </summary>
    public sealed class PowerRowView
    {
        public const float HeaderHeight = 150f;
        public const float ValueLineHeight = 100f;
        public const float BottomPad = 10f;
        public const float Inset = 24f;
        /// <summary>Left edge of the name, description and value labels (after the icon).</summary>
        public const float TextLeft = 120f;
        /// <summary>Opacity of the values of a row whose switch makes them inactive.</summary>
        public const float DimmedAlpha = 0.45f;
        /// <summary>Rule v2.1: opacity of a row (and of the presets and group headers) the skill tree overrides.</summary>
        public const float LockedAlpha = 0.4f;
        public const float StepSize = 84f;
        public const float NumberWidth = 170f;

        private sealed class Line
        {
            public PowerValue Value;
            public Text Label, Number;
            public Button Minus, Plus;
        }

        public readonly PowerDef Def;
        private readonly Image icon;
        private readonly Text nameText, descText;
        private readonly UiSwitch sw;
        private readonly CanvasGroup valuesGroup;
        private readonly CanvasGroup rowGroup;
        private readonly UiSegments segments;
        private readonly List<Line> lines = new List<Line>();

        /// <summary>The height of the row of a power: the header and one line per value (or one for the options).</summary>
        public static float HeightOf(PowerDef def)
        {
            int count = def.Kind == PowerKind.Choice ? 1 : def.Values.Count;
            return HeaderHeight + count * ValueLineHeight + (count > 0 ? BottomPad : 0f);
        }

        public PowerRowView(RectTransform root, PowerDef def, UnityEngine.Events.UnityAction showHelp = null)
        {
            Def = def;
            string id = def.Id;
            // Rule v2.1: the whole row greys out and stops reacting while the skill tree overrides it (Refresh). The group
            // keeps blocking raycasts, so a drag that starts on a greyed row still scrolls the list.
            rowGroup = root.gameObject.AddComponent<CanvasGroup>();
            Image bg = UiKit.Rounded(root, "Bg", UiKit.WithAlpha(UiKit.PanelNavy, 0.94f), 36f, true);
            UiKit.Stretch(bg.rectTransform);

            // Icon on a navy chip, vertically centered on the header.
            Image chip = UiKit.Img(root, "IconChip", UiKit.CircleSprite, UiKit.WithAlpha(UiKit.Navy, 0.9f));
            UiKit.Place(chip.rectTransform, UiKit.TopLeft, new Vector2(Inset + 42f, -75f), new Vector2(84f, 84f));
            icon = UiKit.Img(chip.transform, "Icon", TraitIcons.ForPower(id), UiKit.Light);
            UiKit.Place(icon.rectTransform, UiKit.Center, Vector2.zero, new Vector2(58f, 58f));

            // Name and description between the icon and the switch.
            float rightSpace = (def.HasSwitch ? Inset + UiSwitch.Width + 16f : Inset) + 90f;
            nameText = UiKit.Label(root, "Name", 44, UiKit.Light, TextAnchor.MiddleLeft, false);
            FitText(nameText, 28, 44);
            Fill(nameText.rectTransform, TextLeft, rightSpace, 14f, 70f);
            descText = UiKit.Label(root, "Desc", 28, UiKit.WithAlpha(UiKit.Light, 0.72f), TextAnchor.UpperLeft, false);
            FitText(descText, 20, 28);
            Fill(descText.rectTransform, TextLeft, rightSpace, 74f, 142f);

            Button help = UiKit.Btn(root, "Info", new Vector2(74f, 74f), UiKit.NavyLight, 37f, 46,
                                     UiKit.Light, showHelp, out Text helpLabel);
            helpLabel.text = "i";
            float helpRight = def.HasSwitch ? Inset + UiSwitch.Width + 16f : Inset;
            UiKit.Place((RectTransform)help.transform, UiKit.TopRight,
                        new Vector2(-(helpRight + 37f), -75f), new Vector2(74f, 74f));

            if (def.HasSwitch)
            {
                sw = new UiSwitch(root, Vector2.zero, on =>
                {
                    if (Locked) Refresh();   // overridden by the skill tree: the switch goes back to the saved state
                    else PowerSettings.SetOn(id, on);
                });
                RectTransform sr = sw.Rect;
                sr.anchorMin = UiKit.TopRight;
                sr.anchorMax = UiKit.TopRight;
                sr.anchoredPosition = new Vector2(-(Inset + UiSwitch.Width * 0.5f), -75f);
            }
            bool hasValues = def.Kind == PowerKind.Choice || def.Values.Count > 0;
            if (!hasValues) return;

            // Values (dimmed as a whole when inactive).
            RectTransform values = UiKit.Rect("Values", root);
            UiKit.Stretch(values);
            valuesGroup = values.gameObject.AddComponent<CanvasGroup>();
            if (def.Kind == PowerKind.Choice)
            {
                var keys = new string[def.ChoiceKeys.Count];
                for (int c = 0; c < keys.Length; c++) keys[c] = def.ChoiceKeys[c];
                float segmentWidth = keys.Length <= 3 ? 280f : 210f;
                segments = new UiSegments(values, new Vector2(0f, -(HeaderHeight + ValueLineHeight * 0.5f)), keys, segmentWidth, 84f,
                                          index => PowerSettings.SetChoice(id, index));
                return;
            }
            for (int k = 0; k < def.Values.Count; k++)
            {
                PowerValue value = def.Values[k];
                float cy = -(HeaderHeight + ValueLineHeight * (k + 0.5f));
                var line = new Line { Value = value };
                line.Label = UiKit.Label(values, "ValueLabel" + k, 34, UiKit.WithAlpha(UiKit.Light, 0.85f), TextAnchor.MiddleLeft, false);
                RectTransform lr = line.Label.rectTransform;
                lr.anchorMin = UiKit.TopLeft;
                lr.anchorMax = UiKit.TopLeft;
                lr.pivot = new Vector2(0f, 0.5f);
                lr.sizeDelta = new Vector2(420f, 70f);
                lr.anchoredPosition = new Vector2(TextLeft, cy);
                // Stepper from the right edge: [-] number [+].
                line.Plus = MakeStep(values, "Plus" + k, "+", new Vector2(-(Inset + StepSize * 0.5f), cy), () => Step(value, 1));
                line.Number = UiKit.Label(values, "Number" + k, 40, UiKit.Light, TextAnchor.MiddleCenter, false);
                RectTransform nr = line.Number.rectTransform;
                nr.anchorMin = UiKit.TopRight;
                nr.anchorMax = UiKit.TopRight;
                nr.pivot = UiKit.Center;
                nr.sizeDelta = new Vector2(NumberWidth, 70f);
                nr.anchoredPosition = new Vector2(-(Inset + StepSize + 8f + NumberWidth * 0.5f), cy);
                line.Minus = MakeStep(values, "Minus" + k, "-",
                                      new Vector2(-(Inset + StepSize + 8f + NumberWidth + 8f + StepSize * 0.5f), cy), () => Step(value, -1));
                lines.Add(line);
            }
        }

        /// <summary>The displayed name of the row (tests).</summary>
        internal string NameText => nameText.text;

        /// <summary>The displayed description of the row (tests).</summary>
        internal string DescText => descText.text;

        /// <summary>The row's switch, null for a row without one (tests).</summary>
        internal UiSwitch Switch => sw;

        /// <summary>The segmented control of a Choice row, null otherwise (tests).</summary>
        internal UiSegments Segments => segments;

        /// <summary>Number of steppers of the row (tests).</summary>
        internal int StepperCount => lines.Count;

        /// <summary>The "+" or "-" button of stepper i (tests).</summary>
        internal Button StepButton(int i, bool plus) => plus ? lines[i].Plus : lines[i].Minus;

        /// <summary>The number text of stepper i (tests).</summary>
        internal string NumberText(int i) => lines[i].Number.text;

        /// <summary>The opacity of the values block (1 when active, DimmedAlpha when inactive), 1 for a row without values (tests).</summary>
        internal float ValuesAlpha => valuesGroup != null ? valuesGroup.alpha : 1f;

        /// <summary>False when the values block ignores touches (tests).</summary>
        internal bool ValuesInteractable => valuesGroup == null || valuesGroup.interactable;

        /// <summary>Rule v2.1: true while the skill tree is on and overrides this row: it is greyed and does not react.</summary>
        public bool Locked => SkillProgress.TreeOn && PowerSettings.OverriddenByTree(Def);

        /// <summary>The opacity of the whole row (1, or LockedAlpha while Locked) (tests).</summary>
        internal float RowAlpha => rowGroup != null ? rowGroup.alpha : 1f;

        public void Relabel()
        {
            nameText.text = Strings.Get(Def.NameKey);
            descText.text = Strings.Get(Def.DescKey);
            for (int k = 0; k < lines.Count; k++) lines[k].Label.text = Strings.Get(lines[k].Value.LabelKey);
            if (segments != null) segments.Relabel();
            Refresh();
        }

        public void Tick(float dt)
        {
            if (sw != null) sw.Tick(dt);
        }

        /// <summary>Redraws the row from PowerSettings: switch, dimming, numbers, enabled steppers, selected option.</summary>
        public void Refresh()
        {
            bool needsSelfCross = Def.Id == PowerIds.Lasso && !PowerSettings.IsOn(PowerIds.SelfCross);
            bool on = !Def.HasSwitch || PowerSettings.IsOn(Def.Id);
            bool locked = Locked;
            // Rule v2.2: with the skill tree on, the bot difficulty row shows the automatic value of the campaign.
            bool autoDifficulty = locked && Def.Id == PowerIds.BotDifficulty;
            descText.text = Strings.Get(autoDifficulty ? "power.difficulty_auto"
                : locked ? "power.tree_overrides" : (needsSelfCross ? "power.lasso_requires_selfcross" : Def.DescKey));
            if (rowGroup != null)
            {
                rowGroup.alpha = locked ? LockedAlpha : 1f;
                rowGroup.interactable = !locked;
            }
            if (sw != null) sw.Set(on);
            if (sw != null) sw.Rect.GetComponent<UnityEngine.UI.Button>().interactable = !needsSelfCross;
            bool plainSwitch = Def.Kind == PowerKind.Switch || Def.Kind == PowerKind.SwitchWithValues;
            icon.color = UiKit.WithAlpha(UiKit.Light, plainSwitch && !on ? 0.5f : 1f);
            if (valuesGroup != null)
            {
                // A switched-off power keeps its values readable (dimmed) and editable.
                bool active = Def.Kind != PowerKind.SwitchWithValues || on;
                valuesGroup.alpha = active ? 1f : DimmedAlpha;
                valuesGroup.interactable = true;
            }
            for (int k = 0; k < lines.Count; k++)
            {
                Line line = lines[k];
                double v = PowerSettings.GetValue(Def.Id, line.Value.Id);
                line.Number.text = PowerSettings.FormatValue(line.Value, autoDifficulty ? System.Math.Round(SkillProgress.AutoDifficulty * 100.0) : v);
                line.Minus.interactable = v > line.Value.Min + 1e-6;
                line.Plus.interactable = v < line.Value.Max - 1e-6;
            }
            if (segments != null) segments.Select(PowerSettings.GetChoice(Def.Id));
        }

        private void Step(PowerValue value, int direction)
        {
            if (Locked) return;
            double current = PowerSettings.GetValue(Def.Id, value.Id);
            PowerSettings.SetValue(Def.Id, value.Id, current + direction * value.Step);
        }

        private static Button MakeStep(RectTransform parent, string name, string glyph, Vector2 pos, UnityEngine.Events.UnityAction onClick)
        {
            Button b = UiKit.Btn(parent, name, new Vector2(StepSize, StepSize), UiKit.NavyLight, 42f, 54, UiKit.Light, onClick, out Text label);
            label.text = glyph;
            RectTransform rt = (RectTransform)b.transform;
            rt.anchorMin = UiKit.TopRight;
            rt.anchorMax = UiKit.TopRight;
            rt.pivot = UiKit.Center;
            rt.sizeDelta = new Vector2(StepSize, StepSize);
            rt.anchoredPosition = pos;
            return b;
        }

        /// <summary>Wrapping text that shrinks to its box (never overflows it) instead of spilling over its neighbours.</summary>
        internal static void FitText(Text t, int minSize, int maxSize)
        {
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = minSize;
            t.resizeTextMaxSize = maxSize;
        }

        /// <summary>Stretches rt across its parent between left and right insets, hanging from the top (distances below the parent's top).</summary>
        internal static void Fill(RectTransform rt, float left, float right, float topEdge, float bottomEdge)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(left, -bottomEdge);
            rt.offsetMax = new Vector2(-right, -topEdge);
        }
    }

    /// <summary>
    /// Rule v2.1 (docs/skills/SKILLS_CONTRACT.md): one option row of the top of the skills page: a name, a one-line
    /// description and a switch. Not a PowerDef: the row reads and writes its option through the two delegates
    /// (SkillProgress.TreeOn, SkillProgress.BiomeMixOn, SaveData.ShowFps; each raises SaveData.Changed, which relabels the page).
    /// </summary>
    public sealed class OptionRowView
    {
        public const float Height = 150f;

        private readonly string nameKey, descKey;
        private readonly System.Func<bool> read;
        private readonly Text nameText, descText;
        private readonly UiSwitch sw;

        public OptionRowView(RectTransform root, string nameKey, string descKey, System.Func<bool> read, System.Action<bool> write)
        {
            this.nameKey = nameKey;
            this.descKey = descKey;
            this.read = read;
            Image bg = UiKit.Rounded(root, "Bg", UiKit.WithAlpha(UiKit.PanelNavy, 0.94f), 36f, true);
            UiKit.Stretch(bg.rectTransform);

            float rightSpace = PowerRowView.Inset + UiSwitch.Width + 16f;
            nameText = UiKit.Label(root, "Name", 44, UiKit.Light, TextAnchor.MiddleLeft, false);
            PowerRowView.FitText(nameText, 28, 44);
            PowerRowView.Fill(nameText.rectTransform, PowerRowView.Inset + 8f, rightSpace, 14f, 70f);
            descText = UiKit.Label(root, "Desc", 28, UiKit.WithAlpha(UiKit.Light, 0.72f), TextAnchor.UpperLeft, false);
            PowerRowView.FitText(descText, 20, 28);
            PowerRowView.Fill(descText.rectTransform, PowerRowView.Inset + 8f, rightSpace, 74f, 142f);

            sw = new UiSwitch(root, Vector2.zero, write);
            RectTransform sr = sw.Rect;
            sr.anchorMin = UiKit.TopRight;
            sr.anchorMax = UiKit.TopRight;
            sr.anchoredPosition = new Vector2(-(PowerRowView.Inset + UiSwitch.Width * 0.5f), -75f);
        }

        /// <summary>The displayed name of the option (tests).</summary>
        internal string NameText => nameText.text;

        /// <summary>The displayed description of the option (tests).</summary>
        internal string DescText => descText.text;

        /// <summary>The option's switch (tests).</summary>
        internal UiSwitch Switch => sw;

        public void Relabel()
        {
            nameText.text = Strings.Get(nameKey);
            descText.text = Strings.Get(descKey);
            Refresh();
        }

        /// <summary>Redraws the switch from the saved option.</summary>
        public void Refresh()
        {
            sw.Set(read());
        }

        public void Tick(float dt)
        {
            sw.Tick(dt);
        }
    }
}
