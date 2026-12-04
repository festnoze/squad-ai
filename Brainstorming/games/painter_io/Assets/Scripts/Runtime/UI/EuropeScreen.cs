// The Pays screen: the 3D Europe map (EuropeMapView), the country bar and "Jouer ce pays", driven by the campaign of
// EuropeProgress (docs/europe/PROGRESSION.md). Locked countries are dimmed, skipped by the arrows and cannot be played
// (a tap selects them and shows the hint); unlocked ones carry a floating flag; won ones are shown as conquered. When
// first wins unlocked countries since the last visit, the map selects the first one and plays the reveal of their flags.
// Each opening plays the map's intro (EuropeMapView.PlayIntro: widest zoom and grazing tilt to the arrival framing at 40
// degrees in 1.5 s); a tap, a drag, a pinch, the wheel, the tilt keys or the arrows end it at once, and the reveal of the
// new flags starts when it ends.
// Hidden reset: five taps on the "Europe" title within TitleTapWindow seconds show "Réinitialiser la progression"
// (a second tap confirms). Hidden list of the bonus levels (rule v2.11): holding that title for UiHoldPress.DefaultSeconds,
// or typing "bonus" on a keyboard.
// Rule v2.6 (bonus level, docs/BONUS_LEVEL_PLAN.md 3f): the start stock line under the difficulty line while
// BonusLevelProgress.HasStock. Rule v2.7 (plan section 9): no bonus level button any more (a level is only played right
// after the victory that earns it).
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace PainterIO.Runtime
{
    public sealed class EuropeScreen : UiScreen
    {
        public const int TitleTapsToReveal = 5;
        public const float TitleTapWindow = 1.5f;
        /// <summary>The reset button hides itself after this many seconds without a confirmation.</summary>
        public const float ResetVisibleSeconds = 8f;

        private static readonly Color StatusOpen = new Color32(135, 171, 204, 255);
        private static readonly Color StatusLocked = new Color32(0xF5, 0xB7, 0x31, 0xFF);

        private readonly EuropeCatalog.Country[] entries;
        private readonly UnityEngine.UI.Text title, progress, difficulty, name, status, back, play, resetLabel;
        private readonly UnityEngine.UI.RawImage mapImage, flagImage;
        private readonly UnityEngine.UI.Image ocean;
        private readonly EuropeMapGestures gestures;
        private readonly RectTransform viewport;
        private readonly CanvasGroup launchGroup;
        private readonly UnityEngine.UI.Button launchButton;
        private readonly GameObject resetButton;
        private readonly HashSet<string> justRevealed = new HashSet<string>(StringComparer.Ordinal);
        private EuropeMapView map;
        private readonly UnityEngine.UI.Text tiltLabel;
        private int tiltShown = int.MinValue;

        /// <summary>The tilt angle is shown where the arrow keys exist: not on phones and tablets.</summary>
        public static bool ShowsTilt => !Application.isMobilePlatform;

        /// <summary>The text of the tilt label ("35°"): degrees from the vertical, 0 = top view.</summary>
        public static string TiltText(float degrees) => Mathf.RoundToInt(degrees) + "°";

        /// <summary>The tilt label's current text (tests).</summary>
        public string TiltLabelText => tiltLabel != null ? tiltLabel.text : null;
        private int selected;
        private bool progressDirty;
        private int titleTaps;
        private float lastTitleTap = -10f, resetShownAt = -100f;
        private bool resetArmed;
        // Rule v2.6: the bonus level stock line, and the values it was last filled with.
        private readonly UnityEngine.UI.Text stockLine;
        private int shownBoost = -1, shownShield = -1, shownLanguage = -1;

        public EuropeScreen(UiRoot root) : base(root, "Europe", UiRoot.MenuOrder + 1)
        {
            entries = (EuropeCatalog.Country[])EuropeCatalog.Load().countries.Clone();
            Array.Sort(entries, (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.DisplayName, b.DisplayName));
            selected = Mathf.Max(0, IndexOf(EuropeProgression.StartCountry));
            // The full screen backdrop: the flat ocean color, or the map's sky continued around the viewport while the
            // camera looks above the horizon (EuropeMapView.AttachBackdrop, the opening intro).
            ocean = UiKit.FullScreen(CanvasRect, "Ocean", EuropeMapView.OceanBackground, true);
            ocean.rectTransform.SetAsFirstSibling();
            title = UiKit.Label(Safe, "Heading", 82, UiKit.Light, TextAnchor.MiddleCenter, false, true);
            UiKit.Place(title.rectTransform, new Vector2(0.5f, 0.94f), Vector2.zero, new Vector2(900, 120));
            // Invisible tap target over the title (hidden reset).
            var titleTapTarget = UiKit.Btn(Safe, "Heading taps", new Vector2(420, 110), new Color(1, 1, 1, 0), 0, 20,
                new Color(1, 1, 1, 0), OnTitleTap, out _);
            UiKit.Place((RectTransform)titleTapTarget.transform, new Vector2(0.5f, 0.94f), Vector2.zero, new Vector2(420, 110));
            UiCursor.Hint(titleTapTarget.gameObject, UiCursorKind.Arrow, UiCursorKind.Arrow);   // a hidden reset never shows the hand
            // Rule v2.11: holding the title opens the hidden list of the bonus levels (phones have no keyboard to type on).
            TitleHold = titleTapTarget.gameObject.AddComponent<UiHoldPress>();
            TitleHold.Held = OpenBonusList;
            progress = UiKit.Label(Safe, "Progress", 34, StatusOpen, TextAnchor.MiddleCenter, false);
            UiKit.Place(progress.rectTransform, new Vector2(0.5f, 0.897f), Vector2.zero, new Vector2(900, 50));
            // Small line under the progress: the bot difficulty the next round will be played at.
            difficulty = UiKit.Label(Safe, "Difficulty", 25, StatusOpen, TextAnchor.MiddleCenter, false);
            UiKit.Place(difficulty.rectTransform, new Vector2(0.5f, 0.868f), Vector2.zero, new Vector2(900, 36));
            viewport = UiKit.Rect("Map viewport", Safe);
            viewport.anchorMin = new Vector2(0.02f, 0.28f);
            viewport.anchorMax = new Vector2(0.98f, 0.847f);
            viewport.offsetMin = viewport.offsetMax = Vector2.zero;
            // The render texture follows the viewport's aspect (MatchViewport), so the image simply fills it.
            var imageRect = UiKit.Rect("Map render", viewport);
            UiKit.Stretch(imageRect);
            mapImage = imageRect.gameObject.AddComponent<UnityEngine.UI.RawImage>();
            gestures = imageRect.gameObject.AddComponent<EuropeMapGestures>();
            gestures.Initialize(imageRect, () => map, SelectAt);
            UiCursor.Hint(imageRect.gameObject, UiCursorKind.Pan, UiCursorKind.PanGrab);   // a drag pans the map (contract 15.10)
            // PC only (the arrow keys tilt the camera): the tilt angle, bottom right of the map.
            tiltLabel = UiKit.Label(viewport, "Tilt angle", 30, UiKit.Light, TextAnchor.LowerRight);
            tiltLabel.raycastTarget = false;
            tiltLabel.rectTransform.anchorMin = tiltLabel.rectTransform.anchorMax = tiltLabel.rectTransform.pivot = new Vector2(1f, 0f);
            tiltLabel.rectTransform.anchoredPosition = new Vector2(-18f, 12f);
            tiltLabel.rectTransform.sizeDelta = new Vector2(220f, 44f);
            tiltLabel.gameObject.SetActive(ShowsTilt);

            var reset = UiKit.Btn(Safe, "Reset progress", new Vector2(700, 92), new Color32(150, 52, 52, 235), 46, 34,
                UiKit.Light, OnResetTap, out resetLabel);
            UiKit.Place((RectTransform)reset.transform, new Vector2(0.5f, 0.835f), Vector2.zero, new Vector2(700, 92));
            resetButton = reset.gameObject;
            resetButton.SetActive(false);

            var countryBar = UiKit.Rounded(Safe, "Country controls", UiKit.PanelNavy, 38);
            UiKit.Place(countryBar.rectTransform, new Vector2(0.5f, 0.225f), Vector2.zero, new Vector2(920, 168));
            var flagRect = UiKit.Rect("Flag preview", countryBar.transform);
            UiKit.Place(flagRect, UiKit.Center, new Vector2(-245, 0), new Vector2(96, 68));
            flagImage = flagRect.gameObject.AddComponent<UnityEngine.UI.RawImage>();
            flagImage.raycastTarget = false;
            name = UiKit.Label(countryBar.transform, "Country name", 59, UiKit.Light, TextAnchor.MiddleCenter, false, true);
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 33;
            name.resizeTextMaxSize = 59;
            UiKit.Place(name.rectTransform, UiKit.Center, new Vector2(52, 23), new Vector2(480, 74));
            status = UiKit.Label(countryBar.transform, "Country status", 32, StatusOpen, TextAnchor.MiddleCenter);
            status.resizeTextForBestFit = true;
            status.resizeTextMinSize = 20;
            status.resizeTextMaxSize = 32;
            UiKit.Place(status.rectTransform, UiKit.Center, new Vector2(62, -44), new Vector2(500, 44));
            AddArrow(countryBar.rectTransform, -1, "‹");
            AddArrow(countryBar.rectTransform, 1, "›");

            // Keep the secondary action beside the primary one as the safe area changes size.
            var previousScreen = UiKit.Btn(Safe, "Back", new Vector2(190, 100), UiKit.PanelNavy, 40, 33,
                UiKit.Light, root.CloseEurope, out back);
            UiKit.Place((RectTransform)previousScreen.transform, new Vector2(0.5f, 0.095f), new Vector2(-282, 0), new Vector2(190, 100));
            var launch = UiKit.PrimaryButton(Safe, "PlayCountry", new Vector2(540, 144),
                new Color32(34, 154, 148, 255), 56, () => PlaySelected(), out _, out play);
            UiKit.Place(launch, new Vector2(0.5f, 0.095f), new Vector2(107, 0), new Vector2(540, 144));
            launchGroup = launch.gameObject.AddComponent<CanvasGroup>();
            launchButton = launch.GetComponentInChildren<UnityEngine.UI.Button>();

            // Rule v2.6: the start stock line (under the difficulty line).
            stockLine = UiKit.Label(Safe, "BonusStock", 25, UiKit.Saffron, TextAnchor.MiddleCenter, false);
            UiKit.Place(stockLine.rectTransform, new Vector2(0.5f, 0.844f), Vector2.zero, new Vector2(900, 34));
            stockLine.raycastTarget = false;
            stockLine.enabled = false;

            EuropeProgress.Changed += () => progressDirty = true;
            Relabel();
            Active = this;
        }

        /// <summary>The last EuropeScreen built (EuropeShot and tests drive it through the methods below).</summary>
        public static EuropeScreen Active { get; private set; }

        /// <summary>ISO code of the selected country.</summary>
        public string SelectedCode => entries[selected].code;

        /// <summary>The map view (null until the screen was shown once).</summary>
        public EuropeMapView Map => map;

        /// <summary>The full screen backdrop behind the screen (flat ocean color, or the sky while it is in view).</summary>
        public UnityEngine.UI.Image Backdrop => ocean;

        /// <summary>The list index of a country code (the order of the arrows), -1 when unknown.</summary>
        public int IndexOf(string code) => Array.FindIndex(entries, country => country.code == code);

        /// <summary>What the arrow buttons do: the previous (-1) or next (+1) playable country; locked ones are skipped.</summary>
        public void StepSelection(int sign)
        {
            FinishIntro();   // a gesture ends the opening intro first
            int step = sign < 0 ? -1 : 1;
            for (int k = 1; k <= entries.Length; k++)
            {
                int index = ((selected + step * k) % entries.Length + entries.Length) % entries.Length;
                if (StateAt(index) == CountryProgress.Locked) continue;
                Select(index);
                return;
            }
        }

        /// <summary>Selects a country by ISO code, as a tap on the map would (locked ones too). False when unknown.</summary>
        public bool SelectCode(string code)
        {
            int index = IndexOf(code);
            if (index < 0) return false;
            FinishIntro();
            Select(index);
            return true;
        }

        /// <summary>True while the opening intro of the map plays (EuropeMapView.PlayIntro, started by each OnShow).</summary>
        public bool IntroPlaying => map != null && map.IntroPlaying;

        /// <summary>Ends the opening intro at once on its arrival pose (gestures, tests and probes).</summary>
        public void FinishIntro()
        {
            if (map != null) map.FinishIntro();
        }

        /// <summary>"Jouer ce pays": starts the selected country when it is unlocked or won. False (and nothing) when locked.</summary>
        public bool PlaySelected()
        {
            if (StateAt(selected) == CountryProgress.Locked)
            {
                status.transform.localScale = Vector3.one * 1.15f;   // eased back in Tick: points at the hint
                return false;
            }
            Director.StartCountry(entries[selected]);
            return true;
        }

        /// <summary>Rule v2.6: the start stock line is shown (BonusLevelProgress.HasStock).</summary>
        public bool StockLineShown => stockLine != null && stockLine.enabled;

        /// <summary>Rule v2.6: the text of the start stock line (empty when hidden).</summary>
        public string StockText => StockLineShown ? stockLine.text : string.Empty;

        /// <summary>Enter / Space: "Jouer ce pays" (a locked country only points at its hint, as a click does).</summary>
        public override bool PrimaryAction()
        {
            if (BonusListOpen) return true;   // Enter and Space do not play a country under the list
            Press(launchButton);
            return true;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Rule v2.11: the hidden list of the bonus levels (typing "bonus" on a keyboard, or holding the "Europe" title).

        /// <summary>The held press on the "Europe" title that opens the list (touch and mouse; tests drive it).</summary>
        public UiHoldPress TitleHold { get; }

        private BonusLevelListDialog bonusList;
        private UnityEngine.InputSystem.Keyboard typingKeyboard;
        private static int bonusListPlays;

        /// <summary>The hidden list of the bonus levels (built at its first opening; null before).</summary>
        public BonusLevelListDialog BonusList => bonusList;

        public bool BonusListOpen => bonusList != null && bonusList.IsOpen;

        /// <summary>
        /// A character typed while the country screen is shown: the word BonusLevelListDialog.Code ("bonus") opens the list
        /// of the bonus levels. Nothing while the list is open or the screen hidden.
        /// </summary>
        public void TypeCharacter(char c)
        {
            if (!Visible || BonusListOpen) return;
            if (bonusList == null) bonusList = new BonusLevelListDialog(Safe, PlayBonusLevel);
            if (bonusList.Type(c)) bonusList.Open();
        }

        /// <summary>
        /// Opens the list of the bonus levels (the held press on the title). Nothing while it is open or the screen hidden.
        /// The taps counted for the hidden reset are forgotten: a hold is not one of them.
        /// </summary>
        public void OpenBonusList()
        {
            if (!Visible || BonusListOpen) return;
            if (bonusList == null) bonusList = new BonusLevelListDialog(Safe, PlayBonusLevel);
            titleTaps = 0;
            bonusList.Open();
        }

        /// <summary>Escape / back on the country screen: closes the bonus level list when it is open (true), else nothing (false).</summary>
        public bool HandleBack()
        {
            if (!BonusListOpen) return false;
            bonusList.Close();
            return true;
        }

        /// <summary>
        /// Plays the entry picked in the list. Every play takes another level index, so another field: any index for the
        /// three games, and for the open field an index whose structure (BonusLevelRules.KindOf) is the entry's.
        /// </summary>
        private void PlayBonusLevel(BonusLevelListDialog.Entry entry)
        {
            int n = bonusListPlays++;
            int index = entry.Mode == BonusLevelMode.Field ? (int)entry.Kind + 3 * n : n;
            if (Director != null) Director.StartBonusLevelOf(entry.Mode, index);
        }

        private void ListenToTyping(bool on)
        {
            if (typingKeyboard != null) typingKeyboard.onTextInput -= TypeCharacter;
            typingKeyboard = on ? UnityEngine.InputSystem.Keyboard.current : null;
            if (typingKeyboard != null) typingKeyboard.onTextInput += TypeCharacter;
        }

        /// <summary>Close framing of the selected flag (EuropeShot frames).</summary>
        public void SetCloseUp(bool on)
        {
            if (map != null) map.SetCloseUp(on);
        }

        private CountryProgress StateAt(int index) => EuropeProgress.Current.StateOf(entries[index].code);

        private void AddArrow(RectTransform parent, int sign, string glyph)
        {
            var button = UiKit.Btn(parent, sign < 0 ? "Previous" : "Next", new Vector2(112, 110),
                UiKit.NavyLight, 35, 66, UiKit.Light,
                () => StepSelection(sign), out var label);
            UiKit.Place((RectTransform)button.transform, UiKit.Center, new Vector2(sign * 380, 0), new Vector2(112, 110));
            label.text = glyph;
        }

        public override void Relabel()
        {
            bool fr = Strings.Language == 0;
            EuropeProgression campaign = EuropeProgress.Current;
            title.text = "Europe";
            progress.text = fr ? $"{campaign.WonCount} / {entries.Length} pays conquis" : $"{campaign.WonCount} / {entries.Length} countries conquered";
            // The value the round of the selected country gets (GameSession.RoundDifficulty): automatic with the skill
            // tree on (rule v2.2), the percentage of the skills page otherwise.
            int percent = Mathf.RoundToInt((float)(GameSession.RoundDifficulty(entries[selected]) * 100.0));
            string auto = PowerSettings.AutoDifficultyActive() ? " (auto)" : "";
            difficulty.text = fr ? $"Difficulté des adversaires : {percent} %{auto}" : $"Opponent difficulty: {percent}%{auto}";
            back.text = fr ? "Retour" : "Back";
            play.text = fr ? "Jouer ce pays" : "Play this country";
            name.text = entries[selected].DisplayName;
            CountryProgress state = StateAt(selected);
            switch (state)
            {
                case CountryProgress.Locked:
                    status.text = fr ? "Verrouillé : gagne un pays voisin" : "Locked: win a neighboring country";
                    status.color = StatusLocked;
                    break;
                case CountryProgress.Won:
                    status.text = fr ? "Conquis" : "Conquered";
                    status.color = UiKit.Lighten(Palette.ColorOf(0), 0.25f);
                    break;
                default:
                    bool fresh = justRevealed.Contains(entries[selected].code);
                    status.text = fr ? (fresh ? "Nouveau ! À conquérir" : "À conquérir") : (fresh ? "New! To conquer" : "To conquer");
                    status.color = StatusOpen;
                    break;
            }
            launchGroup.alpha = state == CountryProgress.Locked ? 0.4f : 1f;
            flagImage.color = state == CountryProgress.Locked ? new Color(0.5f, 0.5f, 0.5f, 1f) : Color.white;
            resetLabel.text = resetArmed
                ? (fr ? "Confirmer la réinitialisation ?" : "Confirm the reset?")
                : (fr ? "Réinitialiser la progression" : "Reset progress");
            shownLanguage = -1;   // the stock line is filled again
            RefreshBonus();
        }

        /// <summary>
        /// Rule v2.6: the start stock line (bonus.europe.stock, boost and shield seconds) while a stock waits. The text is
        /// rebuilt only when a value or the language changed.
        /// </summary>
        private void RefreshBonus()
        {
            if (stockLine == null) return;
            int boost = BonusLevelProgress.BoostStock;
            int shield = BonusLevelProgress.ShieldStock;
            int language = Strings.Language;
            if (boost == shownBoost && shield == shownShield && language == shownLanguage) return;
            shownBoost = boost;
            shownShield = shield;
            shownLanguage = language;
            bool stock = boost > 0 || shield > 0;
            stockLine.enabled = stock;
            stockLine.text = stock ? Strings.Format("bonus.europe.stock", boost, shield) : string.Empty;
        }

        protected override void OnShow()
        {
            ListenToTyping(true);
            if (map == null)
            {
                map = EuropeMapView.Create(Root.transform, entries);
                map.AttachBackdrop(ocean, mapImage.rectTransform);
            }
            map.gameObject.SetActive(true);
            MatchViewport();
            mapImage.texture = map.Display;
            // The opening intro: from the widest zoom at a grazing tilt to the framing set by Select / PlayReveal below
            // (whose flags rise when it ends).
            map.PlayIntro();
            ApplyStates();

            // Countries unlocked since the last visit have their flags raised.
            var reveal = new List<int>();
            justRevealed.Clear();
            foreach (string code in EuropeProgress.Current.PendingReveal)
            {
                int index = IndexOf(code);
                if (index < 0) continue;
                reveal.Add(index);
                justRevealed.Add(code);
            }
            selected = DefaultSelection();
            Select(selected);
            if (reveal.Count > 0)
            {
                map.PlayReveal(reveal);
                EuropeProgress.ConsumeReveal();
            }
            progressDirty = false;
        }

        protected override void OnHide()
        {
            ListenToTyping(false);
            if (bonusList != null)
            {
                bonusList.Close();
                bonusList.ResetTyping();
            }
            gestures.ResetPointers();
            if (map != null)
            {
                map.SetCloseUp(false);
                map.gameObject.SetActive(false);
            }
            HideReset();
        }

        public override void Tick(float dt)
        {
            if (!Visible || map == null) return;
            RefreshBonus();
            gestures.Tick(dt);
            int tiltNow = Mathf.RoundToInt(map.Tilt);
            if (tiltNow != tiltShown)
            {
                tiltShown = tiltNow;
                tiltLabel.text = TiltText(map.Tilt);
            }
            if (MatchViewport()) mapImage.texture = map.Display;
            if (progressDirty)
            {
                progressDirty = false;
                ApplyStates();
                Select(selected);
            }
            status.transform.localScale = Vector3.MoveTowards(status.transform.localScale, Vector3.one, dt * 0.8f);
            if (resetButton.activeSelf && Time.unscaledTime - resetShownAt > ResetVisibleSeconds) HideReset();
        }

        /// <summary>Matches the map render texture to the viewport's aspect and pixel size.</summary>
        private bool MatchViewport()
        {
            Rect rect = viewport.rect;
            return rect.width > 1f && rect.height > 1f
                && map.SetAspect(rect.width / rect.height, rect.width * Canvas.scaleFactor, rect.height * Canvas.scaleFactor);
        }

        private void ApplyStates()
        {
            var states = new CountryProgress[entries.Length];
            for (int i = 0; i < entries.Length; i++) states[i] = StateAt(i);
            map.ApplyStates(states, Palette.ColorOf(0));
        }

        /// <summary>A random playable country that has not been won, or a playable fallback when none remain.</summary>
        private int DefaultSelection()
        {
            List<string> pool = EuropeProgress.Current.PlayablePool();
            if (pool.Count > 0) return IndexOf(pool[UnityEngine.Random.Range(0, pool.Count)]);
            if (StateAt(selected) == CountryProgress.Won) return selected;
            return Mathf.Max(0, IndexOf(EuropeProgression.StartCountry));
        }

        private void Select(int index)
        {
            selected = index;
            Relabel();
            Texture2D texture = map.Select(index, entries[index]);
            flagImage.texture = texture;
            flagImage.enabled = texture != null;
            if (texture != null)
            {
                float size = Mathf.Min(96f / texture.width, 68f / texture.height);
                flagImage.rectTransform.sizeDelta = new Vector2(texture.width * size, texture.height * size);
            }
        }

        private void SelectAt(PointerEventData click)
        {
            RectTransform rect = mapImage.rectTransform;
            int index = RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, click.position, click.pressEventCamera, out Vector2 point)
                ? map.Pick(Rect.PointToNormalized(rect.rect, point), entries) : -1;
            map.FinishIntro();   // the pick above used the pose the player saw; the tap then ends the intro
            if (index >= 0) Select(index);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Hidden reset.

        private void OnTitleTap()
        {
            float now = Time.unscaledTime;
            titleTaps = now - lastTitleTap <= TitleTapWindow ? titleTaps + 1 : 1;
            lastTitleTap = now;
            if (titleTaps < TitleTapsToReveal) return;
            titleTaps = 0;
            resetArmed = false;
            resetShownAt = now;
            resetButton.SetActive(true);
            Relabel();
        }

        private void OnResetTap()
        {
            if (!resetArmed)
            {
                resetArmed = true;
                resetShownAt = Time.unscaledTime;
                Relabel();
                return;
            }
            HideReset();
            EuropeProgress.ResetProgress();
            justRevealed.Clear();
            ApplyStates();
            Select(Mathf.Max(0, IndexOf(EuropeProgression.StartCountry)));
        }

        private void HideReset()
        {
            resetArmed = false;
            if (resetButton.activeSelf) resetButton.SetActive(false);
            Relabel();
        }
    }
}
