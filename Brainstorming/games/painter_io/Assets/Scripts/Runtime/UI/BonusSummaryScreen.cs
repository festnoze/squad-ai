// Bonus level (docs/BONUS_LEVEL_PLAN.md section 9, rule v2.7): the post-level screen, shown when a bonus level ends in place
// of the results (UiRoot shows it while State == Results and the session is a bonus level; never together with
// ResultsScreen). A near-opaque navy backdrop (the field behind never competes with a text), the calm version of the
// festive frame (BonusFrame), then from the top: "Niveau bonus terminé !", the spinning coin with "+37 pièces" (the coins of
// this level; "Aucune pièce cette fois" when none), the shop (BonusShopPanel: the wallet total, the three offers, the start
// stock), "Les pièces non dépensées sont conservées.", and ONE button, CONTINUER, which calls the onNext given to ShowHaul
// once. Spending is optional. Its input is ignored for 0.5 s after the screen appears; Enter / Space (PrimaryAction) press
// CONTINUER after that guard. Escape / Android back is the Flow's (it may call PressNext). BoughtCreditSinceShown tells the
// flow whether a credit was bought here (the skill tree then opens).
using System;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    public sealed class BonusSummaryScreen : UiScreen
    {
        /// <summary>Canvas order of the post-level screen (the results' order: the two are never visible together).</summary>
        public const int SortingOrder = UiRoot.ResultsOrder;
        public const float InputGuardSeconds = 0.5f;
        /// <summary>The navy backdrop over the field: near opaque, so the pawn never shows through a line of text.</summary>
        public const float DimAlpha = 0.96f;
        /// <summary>Top of the stack of lines below the safe top, and the width of the lines and of the shop.</summary>
        public const float StackTop = 150f;
        public const float LineWidth = 960f;
        public const int TitleFontSize = 84;
        /// <summary>The line of the coins won: coin size, text size, height.</summary>
        public const float CoinSize = 124f;
        public const int GainFontSize = 80;
        public const float GainHeight = 136f;
        /// <summary>Gaps: under the title, under the coins won, under the shop.</summary>
        public const float TitleGap = 18f, GainGap = 28f, ShopGap = 22f;
        public const int KeptFontSize = 36;
        /// <summary>CONTINUER: centre above the safe bottom, size.</summary>
        public const float NextY = 210f;
        public static readonly Vector2 NextSize = new Vector2(620f, 160f);

        /// <summary>The last BonusSummaryScreen built (UiRoot builds one), for tests and probes.</summary>
        public static BonusSummaryScreen Current { get; private set; }

        private readonly BonusFrame frame;
        private readonly RectTransform panel;
        private readonly Text title, gainText, keptText;
        private readonly RectTransform gainRow, coinHolder;
        private readonly CanvasGroup coinGroup;
        private readonly BonusShopPanel shop;
        private readonly Image nextFace;
        private readonly Text nextLabel;
        private readonly Button nextButton;

        private BonusHaul haul;
        private Action onNext;
        private bool nextUsed;
        private float shownAt = -10f;
        private float appear = 1f;

        public BonusSummaryScreen(UiRoot root) : base(root, "BonusSummary", SortingOrder)
        {
            Current = this;

            // Calm festive frame, then the backdrop UNDER it (both moved first in the canvas: the backdrop ends first).
            frame = new BonusFrame(CanvasRect, Safe, true);
            Image dim = UiKit.FullScreen(CanvasRect, "Dim", UiKit.WithAlpha(UiKit.Navy, DimAlpha), false);
            dim.rectTransform.SetAsFirstSibling();

            panel = UiKit.Rect("Panel", Safe);
            UiKit.Stretch(panel);

            title = UiKit.Label(panel, "Title", TitleFontSize, UiKit.Saffron, TextAnchor.MiddleCenter, true, true);
            title.horizontalOverflow = HorizontalWrapMode.Wrap;
            UiKit.Place(title.rectTransform, UiKit.TopCenter, new Vector2(0f, -StackTop), new Vector2(LineWidth, 120f));

            // The coins of this level: the coin and "+37 pièces", centred as a group.
            gainRow = UiKit.Rect("Gain", panel);
            UiKit.Place(gainRow, UiKit.TopCenter, new Vector2(0f, -320f), new Vector2(LineWidth, GainHeight));
            coinHolder = UiKit.Rect("Coin", gainRow);
            UiKit.Place(coinHolder, UiKit.Center, Vector2.zero, new Vector2(CoinSize, CoinSize));
            coinGroup = coinHolder.gameObject.AddComponent<CanvasGroup>();
            coinGroup.blocksRaycasts = false;
            coinGroup.interactable = false;
            try
            {
                CoinIcon.Add(coinHolder, "Spin", CoinSize);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] BonusSummaryScreen: coin icon failed: " + e.Message);
            }
            gainText = UiKit.Label(gainRow, "Text", GainFontSize, UiKit.Saffron, TextAnchor.MiddleLeft, true, true);
            RectTransform gt = gainText.rectTransform;
            gt.anchorMin = gt.anchorMax = UiKit.Center;
            gt.pivot = new Vector2(0f, 0.5f);
            gt.sizeDelta = new Vector2(LineWidth - CoinSize, GainHeight);

            // The shop: wallet total, offers, start stock.
            shop = new BonusShopPanel(panel, "Shop", LineWidth);
            shop.Bought += OnBought;

            keptText = UiKit.Paragraph(panel, "Kept", KeptFontSize, UiKit.WithAlpha(UiKit.Light, 0.85f), TextAnchor.MiddleCenter, LineWidth);
            UiKit.Place(keptText.rectTransform, UiKit.TopCenter, new Vector2(0f, -1300f), new Vector2(LineWidth, 60f));

            // ONE button: CONTINUER.
            RectTransform next = UiKit.PrimaryButton(Safe, "Next", NextSize, Palette.ColorOf(0), 72, OnNextClicked, out nextFace, out nextLabel);
            UiKit.Place(next, UiKit.BottomCenter, new Vector2(0f, NextY), NextSize);
            nextButton = nextFace.GetComponent<Button>();

            Fill();
        }

        // ------------------------------------------------------------------------------------------------------------
        // API.

        /// <summary>
        /// Shows what a bonus level gave (haul: the coins collected and lying on the field; the wallet already holds them)
        /// with the shop. onNext runs once, when CONTINUER is pressed (click, Enter / Space, PressNext) after the guard.
        /// Clears BoughtCreditSinceShown.
        /// </summary>
        public void ShowHaul(BonusHaul haul, Action onNext)
        {
            this.haul = haul;
            this.onNext = onNext;
            nextUsed = false;
            boughtCreditsAtShow = BonusLevelProgress.BoughtCredits;
            shownAt = Time.unscaledTime;
            appear = 0f;
            Fill();
        }

        /// <summary>CONTINUER, as its click (the Escape / Android back path may call it). False during the guard or when already used.</summary>
        public bool PressNext()
        {
            if (!AcceptsInput || nextUsed) return false;
            nextUsed = true;
            Action action = onNext;
            onNext = null;
            if (action != null)
            {
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    Debug.LogError("[PainterIO] BonusSummaryScreen next failed: " + e);
                }
            }
            return true;
        }

        /// <summary>Enter / Space: CONTINUER, after the input guard like a click (the key is always taken).</summary>
        public override bool PrimaryAction()
        {
            Press(nextButton);
            return true;
        }

        protected override bool AcceptsInput => Time.unscaledTime - shownAt >= InputGuardSeconds;

        /// <summary>
        /// True when a skill credit was bought since the last ShowHaul. Read from the wallet's counter, so it holds whoever
        /// called BonusLevelProgress.Buy (this screen's shop or anything else).
        /// </summary>
        public bool BoughtCreditSinceShown => BonusLevelProgress.BoughtCredits > boughtCreditsAtShow;

        private int boughtCreditsAtShow;

        // ------------------------------------------------------------------------------------------------------------
        // Read-outs (tests, probes).

        public BonusFrame Frame => frame;
        public BonusShopPanel Shop => shop;
        public Button NextButton => nextButton;
        public string NextText => nextLabel != null ? nextLabel.text : null;
        public string TitleText => title.text;
        /// <summary>"+37 pièces", or "Aucune pièce cette fois".</summary>
        public string GainText => gainText.text;
        /// <summary>"Les pièces non dépensées sont conservées."</summary>
        public string KeptText => keptText.text;
        /// <summary>The haul last given to ShowHaul.</summary>
        public BonusHaul Haul => haul;
        /// <summary>The alpha of the backdrop over the field.</summary>
        public float BackdropAlpha => DimAlpha;

        // ------------------------------------------------------------------------------------------------------------
        // Frame.

        protected override void OnShow()
        {
            if (Time.unscaledTime - shownAt > 0.1f)
            {
                shownAt = Time.unscaledTime;
                appear = 0f;
            }
            Fill();
        }

        public override void Relabel()
        {
            Fill();
        }

        public override void Tick(float dt)
        {
            if (!Visible) return;
            frame.Tick(dt, false);
            shop.Tick(dt);
            appear = Mathf.Min(1f, appear + dt / 0.35f);
            float k = 1f - (1f - appear) * (1f - appear);
            float s = Mathf.Lerp(0.85f, 1f, k);
            panel.localScale = new Vector3(s, s, 1f);
            // The coin lands with a small overshoot.
            float c = appear < 1f ? 1f + 0.18f * Mathf.Sin(Mathf.PI * appear) : 1f;
            coinHolder.localScale = new Vector3(c, c, 1f);
        }

        private void OnNextClicked()
        {
            PressNext();
        }

        private void OnBought(BonusOffer offer)
        {
            // Nothing to record: BoughtCreditSinceShown reads the wallet's counter.
        }

        private void Fill()
        {
            title.text = Strings.Get("bonus.summary.title");
            nextLabel.text = Strings.Get("bonus.summary.next");
            keptText.text = Strings.Get("bonus.summary.kept");
            GameSession s = Session;
            int human = s != null && s.HumanIndex >= 0 ? s.HumanIndex : 0;
            nextFace.color = Palette.ColorOf(human);

            if (haul.Coins > 0)
            {
                gainText.text = Strings.Count("bonus.summary.gain", haul.Coins);
                gainText.color = UiKit.Saffron;
                coinGroup.alpha = 1f;
            }
            else
            {
                gainText.text = Strings.Get("bonus.summary.none");
                gainText.color = UiKit.WithAlpha(UiKit.Light, 0.8f);
                coinGroup.alpha = 0.45f;
            }
            // Centre the group "coin  text" on the screen's axis from the measured text width.
            float textW = PreferredWidth(gainText);
            float group = CoinSize + 24f + textW;
            float x = -group * 0.5f;
            coinHolder.anchoredPosition = new Vector2(x + CoinSize * 0.5f, 0f);
            gainText.rectTransform.sizeDelta = new Vector2(textW + 16f, GainHeight);
            gainText.rectTransform.anchoredPosition = new Vector2(x + CoinSize + 24f, 0f);

            shop.Refresh();
            Layout();
        }

        /// <summary>Stacks the lines from StackTop down, from their measured heights.</summary>
        private void Layout()
        {
            float y = StackTop - 50f;
            Place(title.rectTransform, ref y, LineHeight(title), TitleGap, true);
            Place(gainRow, ref y, GainHeight, GainGap, false);
            shop.Rect.anchoredPosition = new Vector2(0f, -y);
            y += BonusShopPanel.TotalHeight + ShopGap;
            Place(keptText.rectTransform, ref y, LineHeight(keptText), 0f, true);
        }

        /// <summary>Puts rt's centre 'height / 2' below y (TopCenter, y measured downward), then moves y past it and the gap.</summary>
        private static void Place(RectTransform rt, ref float y, float height, float gap, bool resize)
        {
            if (resize) rt.sizeDelta = new Vector2(rt.sizeDelta.x, height + 8f);
            rt.anchoredPosition = new Vector2(0f, -(y + height * 0.5f));
            y += height + gap;
        }

        private static float LineHeight(Text t)
        {
            float h = t.preferredHeight;
            float oneLine = t.fontSize * 1.2f;
            return float.IsNaN(h) || h < oneLine ? oneLine : h;
        }

        private static float PreferredWidth(Text t)
        {
            float w = t.preferredWidth;
            return float.IsNaN(w) || w < 1f ? t.fontSize * 4f : w;
        }
    }
}
