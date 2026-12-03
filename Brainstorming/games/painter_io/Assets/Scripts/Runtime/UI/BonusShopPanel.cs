// Bonus level shop (docs/BONUS_LEVEL_PLAN.md section 9, rule v2.7): the reusable widget that spends the coins of the wallet
// (BonusLevelProgress.Coins). Built in code under any parent (BonusSummaryScreen after a bonus level, the CONVERTIR popup of
// SkillTreeScreen), from the top down:
// - the wallet: the spinning coin (CoinIcon, the icon of the coin currency) and "Tu as 125 pièces";
// - three offer rows (BonusOffer): an icon, what you get ("1 crédit" with the skill credit token, "Vitesse : 60 s" /
//   "Immunité : 30 s" with the Boost / Shield drawings), a detail line ("au début de la prochaine manche"), and a buy button
//   that carries the price in coins (coin icon and "20 pièces", from BonusLevelProgress.PriceOf; the sizes come from
//   BonusLevelRules, never from a text). When BonusLevelProgress.CanBuy is false the button is disabled and the row says why
//   ("Il te manque 5 pièces", "Stock plein (120 s max)");
// - the start stock waiting for the next country round, when there is one ("Au départ : vitesse 60 s · immunité 30 s").
// A buy calls BonusLevelProgress.Buy (the button plays the UI click like every button), pops the wallet number, refreshes
// the rows and raises Bought. The panel also listens to BonusLevelProgress.Changed (a buy elsewhere, a reset). Only the buy
// buttons catch touches. The root is anchored at the top centre of its parent (pivot top centre); the caller sets its
// anchoredPosition and gives it TotalHeight of room.
using System;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    public sealed class BonusShopPanel
    {
        /// <summary>The wallet line: height, coin size, font size, gap under it.</summary>
        public const float WalletHeight = 100f;
        public const float WalletIconSize = 80f;
        public const int WalletFontSize = 54;
        public const float WalletGap = 20f;
        /// <summary>An offer row: height, gap between rows, icon size (its disc), corner radius.</summary>
        public const float RowHeight = 168f;
        public const float RowGap = 16f;
        public const float RowIconSize = 96f;
        public const float RowRadius = 34f;
        /// <summary>Font sizes (best fit down to the *Min sizes) of the row lines: what you get, the detail, the reason.</summary>
        public const int TitleFontSize = 44, TitleFontMin = 28;
        public const int DetailFontSize = 30, DetailFontMin = 20;
        public const int ReasonFontSize = 28, ReasonFontMin = 20;
        /// <summary>The buy button (price in coins): size, coin size, label font size.</summary>
        public static readonly Vector2 BuyButtonSize = new Vector2(270f, 100f);
        public const float BuyIconSize = 48f;
        public const int BuyFontSize = 38;
        /// <summary>The start stock line under the rows: gap above it, height, font size.</summary>
        public const float StockGap = 14f;
        public const float StockHeight = 50f;
        public const int StockFontSize = 32;
        /// <summary>The pop of the wallet number after a buy.</summary>
        public const float WalletPopSeconds = 0.35f;
        public const float WalletPopScale = 1.25f;

        /// <summary>The offers, in row order.</summary>
        public static readonly BonusOffer[] Offers = { BonusOffer.Credit, BonusOffer.SpeedPack, BonusOffer.ShieldPack };

        /// <summary>Icon tints of the packs (the colours of the field bonuses, BonusView).</summary>
        public static readonly Color BoostTint = BonusView.BoostColor;
        public static readonly Color ShieldTint = UiKit.Lighten(BonusView.ShieldColor, 0.3f);
        /// <summary>The colour of the line that says why an offer cannot be bought.</summary>
        public static readonly Color ReasonColor = new Color32(0xFF, 0x9C, 0x8C, 0xFF);

        /// <summary>The room the panel takes (wallet, three rows, stock line), whatever is shown.</summary>
        public static float TotalHeight => WalletHeight + WalletGap + 3f * RowHeight + 2f * RowGap + StockGap + StockHeight;

        private sealed class Row
        {
            public BonusOffer Offer;
            public RectTransform Rect;
            public Text Title, Detail, Reason;
            public Button Buy;
            public Image BuyFace;
            public Text BuyLabel;
            public bool CanBuy;
        }

        private readonly float width;
        private readonly RectTransform wallet, walletIcon;
        private readonly Text walletText, stockText;
        private readonly Row[] rows = new Row[3];
        private float walletPop;
        private bool dirty = true;

        /// <summary>Builds the panel under parent, 'width' wide (the rows' width).</summary>
        public BonusShopPanel(Transform parent, string name, float width)
        {
            this.width = width;
            Rect = UiKit.Rect(name, parent);
            Rect.anchorMin = Rect.anchorMax = UiKit.TopCenter;
            Rect.pivot = new Vector2(0.5f, 1f);
            Rect.sizeDelta = new Vector2(width, TotalHeight);
            Rect.anchoredPosition = Vector2.zero;

            // Wallet.
            wallet = UiKit.Rect("Wallet", Rect);
            UiKit.Place(wallet, UiKit.TopCenter, new Vector2(0f, -WalletHeight * 0.5f), new Vector2(width, WalletHeight));
            walletIcon = UiKit.Rect("Icon", wallet);
            UiKit.Place(walletIcon, UiKit.Center, Vector2.zero, new Vector2(WalletIconSize, WalletIconSize));
            AddCoin(walletIcon, WalletIconSize);
            walletText = UiKit.Label(wallet, "Text", WalletFontSize, UiKit.Saffron, TextAnchor.MiddleLeft, true, true);
            RectTransform wt = walletText.rectTransform;
            wt.anchorMin = wt.anchorMax = UiKit.Center;
            wt.pivot = new Vector2(0f, 0.5f);
            wt.sizeDelta = new Vector2(width - WalletIconSize, WalletHeight);

            // Offers.
            for (int i = 0; i < Offers.Length; i++) rows[i] = BuildRow(i, Offers[i]);

            // Start stock.
            stockText = UiKit.Label(Rect, "Stock", StockFontSize, UiKit.WithAlpha(UiKit.Light, 0.88f), TextAnchor.MiddleCenter);
            SkillTreeCard.Fit(stockText, 22, StockFontSize);
            UiKit.Place(stockText.rectTransform, UiKit.TopCenter, new Vector2(0f, -(TotalHeight - StockHeight * 0.5f)), new Vector2(width, StockHeight));

            BonusLevelProgress.Changed += OnProgressChanged;
            Refresh();
        }

        // ------------------------------------------------------------------------------------------------------------
        // API.

        /// <summary>The root (anchored at the top centre of the parent, pivot top centre).</summary>
        public RectTransform Rect { get; }

        /// <summary>A buy went through (after BonusLevelProgress.Buy and the refresh).</summary>
        public event Action<BonusOffer> Bought;

        /// <summary>Reads the wallet, the prices, the buy states and the stock again.</summary>
        public void Refresh()
        {
            dirty = false;
            int coins = BonusLevelProgress.Coins;
            walletText.text = Strings.Format("bonus.shop.wallet", Strings.Count("bonus.coins", coins));
            // Centre the group "coin  text" on the panel's axis from the measured text width.
            float textW = PreferredWidth(walletText);
            float group = WalletIconSize + 18f + textW;
            float x = -group * 0.5f;
            walletIcon.anchoredPosition = new Vector2(x + WalletIconSize * 0.5f, 0f);
            walletText.rectTransform.sizeDelta = new Vector2(textW + 16f, WalletHeight);
            walletText.rectTransform.anchoredPosition = new Vector2(x + WalletIconSize + 18f, 0f);

            for (int i = 0; i < rows.Length; i++) FillRow(rows[i]);

            int boost = BonusLevelProgress.BoostStock, shield = BonusLevelProgress.ShieldStock;
            string stock = StockLine(boost, shield, Strings.Language);
            stockText.gameObject.SetActive(stock != null);
            stockText.text = stock ?? string.Empty;
        }

        /// <summary>One frame (the wallet pop, a refresh asked while hidden). dt: unscaled seconds.</summary>
        public void Tick(float dt)
        {
            if (dirty) Refresh();
            walletPop = Mathf.Max(0f, walletPop - dt / WalletPopSeconds);
            float s = 1f + (WalletPopScale - 1f) * Mathf.Sin(Mathf.PI * walletPop);
            walletText.rectTransform.localScale = new Vector3(s, s, 1f);
        }

        /// <summary>Taps the buy button of an offer as the pointer would. False when the button cannot be pressed now.</summary>
        public bool PressBuy(BonusOffer offer)
        {
            Button b = BuyButton(offer);
            if (b == null || !b.isActiveAndEnabled || !b.IsInteractable()) return false;
            b.onClick.Invoke();
            return true;
        }

        /// <summary>The buy button of an offer (tests).</summary>
        public Button BuyButton(BonusOffer offer) => RowOf(offer)?.Buy;

        /// <summary>"Tu as 125 pièces".</summary>
        public string WalletText => walletText.text;

        /// <summary>True while the wallet number pops (after a buy).</summary>
        public bool WalletPopping => walletPop > 0f;

        /// <summary>The start stock line, or null when hidden (no stock waits).</summary>
        public string StockText => stockText.gameObject.activeSelf ? stockText.text : null;

        /// <summary>What an offer gives ("1 crédit", "Vitesse : 60 s").</summary>
        public string TitleText(BonusOffer offer) => RowOf(offer)?.Title.text;

        /// <summary>The detail line of an offer ("au début de la prochaine manche").</summary>
        public string DetailText(BonusOffer offer) => RowOf(offer)?.Detail.text;

        /// <summary>The price on the buy button ("20 pièces").</summary>
        public string PriceText(BonusOffer offer) => RowOf(offer)?.BuyLabel.text;

        /// <summary>Why the offer cannot be bought, or null when it can.</summary>
        public string ReasonText(BonusOffer offer)
        {
            Row r = RowOf(offer);
            return r != null && r.Reason.gameObject.activeSelf ? r.Reason.text : null;
        }

        /// <summary>True when the row shows the offer as buyable (button enabled).</summary>
        public bool Buyable(BonusOffer offer) => RowOf(offer)?.CanBuy ?? false;

        /// <summary>
        /// The start stock line ("Au départ : vitesse 60 s · immunité 30 s", only the parts above 0), null when both are 0.
        /// Public static for tests.
        /// </summary>
        public static string StockLine(int boostSeconds, int shieldSeconds, int language)
        {
            if (boostSeconds > 0 && shieldSeconds > 0) return Strings.FormatIn(language, "bonus.shop.stock", boostSeconds, shieldSeconds);
            if (boostSeconds > 0) return Strings.FormatIn(language, "bonus.shop.stock_boost", boostSeconds);
            if (shieldSeconds > 0) return Strings.FormatIn(language, "bonus.shop.stock_shield", shieldSeconds);
            return null;
        }

        /// <summary>
        /// Why an offer cannot be bought now, in the current language, or null when BonusLevelProgress.CanBuy says it can:
        /// a pack that would pass its stock cap ("Stock plein (120 s max)"), else the coins missing ("Il te manque 5
        /// pièces"), else "Indisponible". Public static for tests.
        /// </summary>
        public static string ReasonFor(BonusOffer offer)
        {
            if (BonusLevelProgress.CanBuy(offer)) return null;
            if (offer == BonusOffer.SpeedPack && BonusLevelProgress.BoostStock + BonusLevelRules.SpeedPackSeconds > BonusLevelRules.BoostStockCap)
                return Strings.Format("bonus.shop.full", BonusLevelRules.BoostStockCap);
            if (offer == BonusOffer.ShieldPack && BonusLevelProgress.ShieldStock + BonusLevelRules.ShieldPackSeconds > BonusLevelRules.ShieldStockCap)
                return Strings.Format("bonus.shop.full", BonusLevelRules.ShieldStockCap);
            int price = BonusLevelProgress.PriceOf(offer);
            int missing = price == int.MaxValue ? 0 : price - BonusLevelProgress.Coins;
            if (missing > 0) return Strings.Count("bonus.shop.missing", missing);
            return Strings.Get("bonus.shop.unavailable");
        }

        // ------------------------------------------------------------------------------------------------------------

        private Row RowOf(BonusOffer offer)
        {
            for (int i = 0; i < rows.Length; i++)
                if (rows[i] != null && rows[i].Offer == offer) return rows[i];
            return null;
        }

        private void OnProgressChanged()
        {
            // The panel may outlive its objects (an EditMode test destroys the UiRoot): unsubscribe then.
            if (Rect == null)
            {
                BonusLevelProgress.Changed -= OnProgressChanged;
                return;
            }
            dirty = true;
            if (!Rect.gameObject.activeInHierarchy) return;
            try
            {
                Refresh();
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] Bonus shop refresh failed: " + e);
            }
        }

        private void OnBuy(BonusOffer offer)
        {
            bool bought = BonusLevelProgress.Buy(offer);   // raises Changed, which refreshes the panel
            if (bought) walletPop = 1f;
            Refresh();
            if (bought) Bought?.Invoke(offer);
        }

        private void FillRow(Row r)
        {
            switch (r.Offer)
            {
                case BonusOffer.Credit:
                    r.Title.text = Strings.Count("bonus.shop.credit", 1);
                    r.Detail.text = Strings.Get("bonus.shop.credit_detail");
                    break;
                case BonusOffer.SpeedPack:
                    r.Title.text = Strings.Format("bonus.shop.speed", BonusLevelRules.SpeedPackSeconds);
                    r.Detail.text = Strings.Get("bonus.shop.next_round");
                    break;
                default:
                    r.Title.text = Strings.Format("bonus.shop.shield", BonusLevelRules.ShieldPackSeconds);
                    r.Detail.text = Strings.Get("bonus.shop.next_round");
                    break;
            }
            int price = BonusLevelProgress.PriceOf(r.Offer);
            r.BuyLabel.text = price == int.MaxValue ? "-" : Strings.Count("bonus.coins", price);
            string reason = ReasonFor(r.Offer);
            r.CanBuy = reason == null;
            r.Buy.interactable = r.CanBuy;
            r.BuyFace.color = r.CanBuy ? UiKit.Saffron : UiKit.NavyLight;
            r.BuyLabel.color = r.CanBuy ? UiKit.Navy : UiKit.WithAlpha(UiKit.Light, 0.7f);
            r.Reason.gameObject.SetActive(!r.CanBuy);
            r.Reason.text = reason ?? string.Empty;
            // Two lines centred in the row, three when the reason shows.
            SetY(r.Title, r.CanBuy ? 24f : 42f);
            SetY(r.Detail, r.CanBuy ? -28f : -6f);
            SetY(r.Reason, -50f);
        }

        private static void SetY(Text t, float y)
        {
            Vector2 p = t.rectTransform.anchoredPosition;
            t.rectTransform.anchoredPosition = new Vector2(p.x, y);
        }

        private Row BuildRow(int index, BonusOffer offer)
        {
            var r = new Row { Offer = offer };
            r.Rect = UiKit.Rect("Offer " + offer, Rect);
            float y = WalletHeight + WalletGap + index * (RowHeight + RowGap) + RowHeight * 0.5f;
            UiKit.Place(r.Rect, UiKit.TopCenter, new Vector2(0f, -y), new Vector2(width, RowHeight));
            Image bg = UiKit.Rounded(r.Rect, "Background", UiKit.WithAlpha(UiKit.NavyLight, 0.62f), RowRadius);
            UiKit.Stretch(bg.rectTransform);

            // Icon on a soft disc.
            RectTransform icon = UiKit.Rect("Icon", r.Rect);
            UiKit.Place(icon, new Vector2(0f, 0.5f), new Vector2(26f + RowIconSize * 0.5f, 0f), new Vector2(RowIconSize, RowIconSize));
            Color tint = offer == BonusOffer.SpeedPack ? BoostTint : offer == BonusOffer.ShieldPack ? ShieldTint : UiKit.Saffron;
            Image disc = UiKit.Img(icon, "Disc", UiKit.CircleSprite, UiKit.WithAlpha(UiKit.Navy, 0.75f));
            UiKit.Stretch(disc.rectTransform);
            Image ring = UiKit.Img(icon, "Ring", UiKit.RingSprite, UiKit.WithAlpha(tint, 0.7f));
            UiKit.Stretch(ring.rectTransform);
            if (offer == BonusOffer.Credit)
            {
                // The skill credit keeps its own token (never the coin): the two currencies must never be confused.
                SkillTreeArt.AddCredit(icon, "Credit", RowIconSize * 0.72f);
            }
            else
            {
                Sprite sprite = TraitIcons.ForPower(offer == BonusOffer.SpeedPack ? PowerIds.BoostBonus : PowerIds.ShieldBonus);
                Image img = UiKit.Img(icon, "Image", sprite, tint);
                img.preserveAspect = true;
                UiKit.Place(img.rectTransform, UiKit.Center, Vector2.zero, new Vector2(RowIconSize * 0.62f, RowIconSize * 0.62f));
            }

            // Text column between the icon and the buy button.
            float left = 26f + RowIconSize + 22f;
            float column = Mathf.Max(120f, width - left - (24f + BuyButtonSize.x + 20f));
            r.Title = ColumnText(r.Rect, "Title", TitleFontSize, TitleFontMin, UiKit.Light, left, column, 56f, true);
            r.Detail = ColumnText(r.Rect, "Detail", DetailFontSize, DetailFontMin, UiKit.WithAlpha(UiKit.Light, 0.78f), left, column, 42f, false);
            r.Reason = ColumnText(r.Rect, "Reason", ReasonFontSize, ReasonFontMin, ReasonColor, left, column, 38f, false);

            // Buy button: the coin and the price.
            r.Buy = UiKit.Btn(r.Rect, "Buy " + offer, BuyButtonSize, UiKit.Saffron, BuyButtonSize.y * 0.5f, 0, UiKit.Navy, () => OnBuy(offer), out _);
            RectTransform br = (RectTransform)r.Buy.transform;
            UiKit.Place(br, new Vector2(1f, 0.5f), new Vector2(-(24f + BuyButtonSize.x * 0.5f), 0f), BuyButtonSize);
            r.BuyFace = (Image)r.Buy.targetGraphic;
            RectTransform coin = UiKit.Rect("Icon", br);
            UiKit.Place(coin, new Vector2(0f, 0.5f), new Vector2(22f + BuyIconSize * 0.5f, 0f), new Vector2(BuyIconSize, BuyIconSize));
            AddCoin(coin, BuyIconSize);
            r.BuyLabel = UiKit.Label(br, "Price", BuyFontSize, UiKit.Navy, TextAnchor.MiddleCenter, false, true);
            SkillTreeCard.Fit(r.BuyLabel, 24, BuyFontSize);
            UiKit.Stretch(r.BuyLabel.rectTransform);
            r.BuyLabel.rectTransform.offsetMin = new Vector2(22f + BuyIconSize + 6f, 6f);
            r.BuyLabel.rectTransform.offsetMax = new Vector2(-18f, -6f);
            return r;
        }

        private static Text ColumnText(RectTransform row, string name, int size, int min, Color color, float left, float column, float height, bool title)
        {
            Text t = UiKit.Label(row, name, size, color, TextAnchor.MiddleLeft, true, title);
            SkillTreeCard.Fit(t, min, size);
            RectTransform rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.sizeDelta = new Vector2(column, height);
            rt.anchoredPosition = new Vector2(left, 0f);
            return t;
        }

        private static float PreferredWidth(Text t)
        {
            float w = t.preferredWidth;
            return float.IsNaN(w) || w < 1f ? t.fontSize * 4f : w;
        }

        /// <summary>The spinning UI coin (CoinIcon), 'size' across, centred in holder.</summary>
        private static void AddCoin(RectTransform holder, float size)
        {
            try
            {
                CoinIcon.Add(holder, "Coin", size);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] BonusShopPanel: coin icon failed: " + e.Message);
            }
        }
    }
}
