// Bonus level (docs/BONUS_LEVEL_PLAN.md section 9, rule v2.7): the HUD of a bonus level, shown by UiRoot in place of the
// Hud while the session is a bonus level (GameSession.IsBonusLevel). Built in code like every screen:
// - the festive screen-edge frame (BonusFrame: gold glow, glitter, marquee bulbs), behind everything, the whole level long;
//   each coin picked gives it a light, short flash (several coins per second never make it burst for good);
// - the pause button of the Hud (same look and rule), the countdown "0:30" at the top centre (m:ss, Strings.Clock, read
//   from the current session; it pulses in the last 10 s like the Hud's);
// - ONE counter under the timer: the spinning coin (CoinIcon, the icon of the coin currency) and the number of coins
//   collected in this level. The value is recomputed every frame from the session's collectibles (right whatever events
//   were missed); it pops a little at each pickup, the pops adding up to a capped level so a fast run stays readable;
// - the intro card while the level waits at its ready gate for the first time: "NIVEAU BONUS", the kind of the level
//   (BonusLevelRules.KindOf: "COURSE", "CHASSE AU TRÉSOR", "COURSE AU TRÉSOR") with its one-line tip, a big spinning coin,
//   "Ramasse un maximum de pièces en 30 s !", what the coins are for ("Échange-les ensuite contre des crédits ou des
//   bonus."), with "Glisse pour commencer" under the pawn (also shown, alone, when the gate comes back after a pause).
// It resets itself whenever the director's session changes to a new bonus level session. Never catches steering input:
// only the pause button is raycastable.
using System;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    public sealed class BonusLevelHud : UiScreen
    {
        /// <summary>Canvas order of the bonus level HUD (over the Hud's 10, under the tutorial's 15).</summary>
        public const int SortingOrder = 12;
        /// <summary>Top row (countdown and pause button): centre below the safe top.</summary>
        public const float TopRowY = 100f;
        public const int TimerFontSize = 70;
        /// <summary>The coin counter: centre below the safe top, chip size, icon size, value font size.</summary>
        public const float CounterY = 226f;
        public static readonly Vector2 ChipSize = new Vector2(300f, 100f);
        public const float ChipIconSize = 72f;
        public const int ChipFontSize = 58;
        /// <summary>Pop of the counter: a pickup adds PopStep to the pop level (capped at 1), which falls back in PopSeconds.</summary>
        public const float PopStep = 0.55f;
        public const float PopSeconds = 0.3f;
        public const float PopScale = 1.22f;
        /// <summary>Intro card: its bottom edge above the screen centre (the pawn), width, inner padding, text width, fade time.</summary>
        public const float IntroBottom = 170f;
        public const float IntroWidth = 920f;
        public const float IntroPadding = 44f;
        public const float IntroTextWidth = 820f;
        /// <summary>The spinning coin of the intro card.</summary>
        public const float IntroCoinSize = 120f;
        /// <summary>The kind of the level under the title: name font size, tip font size.</summary>
        public const int KindFontSize = 56, KindTipFontSize = 36;
        /// <summary>The colour of the kind's name (a light cyan, apart from the gold title and coin).</summary>
        public static readonly Color KindColor = new Color32(0x8F, 0xE3, 0xFF, 0xFF);
        /// <summary>Space kept free above the card (the countdown row) and the lowest the card's bottom may go above the centre.</summary>
        public const float IntroTopReserve = 176f;
        public const float IntroMinBottom = 70f;
        public const float IntroFadeSeconds = 0.25f;
        /// <summary>"Glisse pour commencer": centre below the screen centre (under the pawn).</summary>
        public const float SwipeY = -250f;

        private static readonly Color TimerDanger = new Color32(0xFF, 0x5E, 0x52, 0xFF);

        /// <summary>The last BonusLevelHud built (UiRoot builds one), for tests and probes.</summary>
        public static BonusLevelHud Current { get; private set; }

        private readonly BonusFrame frame;
        private readonly Text timerLabel;
        private readonly RectTransform timerRect;
        private readonly CanvasGroup pauseGroup;
        private readonly CanvasGroup counterGroup;
        private readonly RectTransform counterRect;
        private readonly Text counterValue;
        private readonly CanvasGroup introGroup;
        private readonly RectTransform introCard, introCoin;
        private readonly Text introTitle, introKind, introTip, introText, introUse, swipeLabel;
        private readonly CanvasGroup swipeGroup;

        private GameSession bound;
        private long timerKey = long.MinValue;
        private int coinsTaken = -1, coinsOnField, otherItems;
        private float pop, introAlpha, swipeAlpha, swipeClock, laidOutHeight = -1f;
        private bool cardWanted;

        public BonusLevelHud(UiRoot root) : base(root, "BonusLevelHud", SortingOrder)
        {
            Current = this;

            // The festive frame first: every widget below draws over it.
            frame = new BonusFrame(CanvasRect, Safe, false);

            // Countdown, top centre.
            timerLabel = UiKit.Label(Safe, "Countdown", TimerFontSize, UiKit.Light, TextAnchor.MiddleCenter);
            timerRect = timerLabel.rectTransform;
            UiKit.Place(timerRect, UiKit.TopCenter, new Vector2(0f, -TopRowY), new Vector2(360f, 110f));

            // Pause button: the Hud's (round, "II", 96 px, 60 % opacity), on the timer's row at the left.
            Button pause = UiKit.Btn(Safe, "PauseButton", new Vector2(Hud.PauseButtonSize, Hud.PauseButtonSize), UiKit.WithAlpha(UiKit.Navy, 0.85f),
                                     Hud.PauseButtonSize * 0.5f, 0, UiKit.Light, OnPauseClicked, out _);
            RectTransform pr = (RectTransform)pause.transform;
            UiKit.Place(pr, UiKit.TopLeft, new Vector2(52f + Hud.PauseButtonSize * 0.5f, -TopRowY), new Vector2(Hud.PauseButtonSize, Hud.PauseButtonSize));
            ((Image)pause.targetGraphic).sprite = UiKit.CircleSprite;
            ((Image)pause.targetGraphic).type = Image.Type.Simple;
            for (int k = 0; k < 2; k++)
            {
                Image bar = UiKit.Rounded(pr, "Bar" + k, UiKit.Light, 6f);
                UiKit.Place(bar.rectTransform, UiKit.Center, new Vector2(k == 0 ? -11f : 11f, 0f), new Vector2(13f, 40f));
            }
            pauseGroup = pause.gameObject.AddComponent<CanvasGroup>();
            pauseGroup.alpha = Hud.PauseButtonOpacity;

            // The coin counter under the timer.
            counterRect = UiKit.Rect("Coins", Safe);
            UiKit.Place(counterRect, UiKit.TopCenter, new Vector2(0f, -CounterY), ChipSize);
            counterGroup = counterRect.gameObject.AddComponent<CanvasGroup>();
            counterGroup.blocksRaycasts = false;
            counterGroup.interactable = false;
            float radius = ChipSize.y * 0.5f;
            Image rim = UiKit.Rounded(counterRect, "Rim", UiKit.WithAlpha(UiKit.Saffron, 0.6f), radius + 3f);
            UiKit.Stretch(rim.rectTransform);
            rim.rectTransform.offsetMin = new Vector2(-3f, -3f);
            rim.rectTransform.offsetMax = new Vector2(3f, 3f);
            Image bg = UiKit.Rounded(counterRect, "Background", UiKit.WithAlpha(UiKit.Navy, 0.82f), radius);
            UiKit.Stretch(bg.rectTransform);
            AddCoin(counterRect, new Vector2(0f, 0.5f), new Vector2(22f + ChipIconSize * 0.5f, 0f), ChipIconSize, "BonusLevelHud counter");
            counterValue = UiKit.Label(counterRect, "Value", ChipFontSize, UiKit.Light, TextAnchor.MiddleCenter);
            RectTransform vr = counterValue.rectTransform;
            vr.anchorMin = new Vector2(0f, 0f);
            vr.anchorMax = new Vector2(1f, 1f);
            vr.offsetMin = new Vector2(22f + ChipIconSize + 8f, 0f);
            vr.offsetMax = new Vector2(-22f, 0f);

            // Intro card, above the pawn (the screen centre).
            RectTransform intro = UiKit.Rect("Intro", Safe);
            UiKit.Stretch(intro);
            introGroup = intro.gameObject.AddComponent<CanvasGroup>();
            introGroup.blocksRaycasts = false;
            introGroup.interactable = false;
            introCard = UiKit.Rect("Card", intro);
            introCard.anchorMin = introCard.anchorMax = UiKit.Center;
            introCard.pivot = new Vector2(0.5f, 0f);
            introCard.sizeDelta = new Vector2(IntroWidth, 600f);
            introCard.anchoredPosition = new Vector2(0f, IntroBottom);
            Image cardRim = UiKit.Rounded(introCard, "Rim", UiKit.WithAlpha(UiKit.Saffron, 0.9f), 62f);
            UiKit.Stretch(cardRim.rectTransform);
            cardRim.rectTransform.offsetMin = new Vector2(-6f, -6f);
            cardRim.rectTransform.offsetMax = new Vector2(6f, 6f);
            Image cardBg = UiKit.Rounded(introCard, "Background", UiKit.WithAlpha(UiKit.PanelNavy, 0.95f), 56f);
            UiKit.Stretch(cardBg.rectTransform);

            introTitle = UiKit.Label(introCard, "Title", 92, UiKit.Saffron, TextAnchor.MiddleCenter, true, true);
            UiKit.Place(introTitle.rectTransform, UiKit.TopCenter, new Vector2(0f, -100f), new Vector2(IntroTextWidth, 112f));
            introKind = UiKit.Label(introCard, "Kind", KindFontSize, KindColor, TextAnchor.MiddleCenter, true, true);
            SkillTreeCard.Fit(introKind, 34, KindFontSize);
            UiKit.Place(introKind.rectTransform, UiKit.TopCenter, new Vector2(0f, -190f), new Vector2(IntroTextWidth, 70f));
            introTip = UiKit.Paragraph(introCard, "Tip", KindTipFontSize, UiKit.Light, TextAnchor.MiddleCenter, IntroTextWidth);
            UiKit.Place(introTip.rectTransform, UiKit.TopCenter, new Vector2(0f, -250f), new Vector2(IntroTextWidth, 60f));
            introCoin = UiKit.Rect("Coin", introCard);
            UiKit.Place(introCoin, UiKit.TopCenter, new Vector2(0f, -230f), new Vector2(IntroCoinSize, IntroCoinSize));
            AddCoin(introCoin, UiKit.Center, Vector2.zero, IntroCoinSize, "BonusLevelHud intro");
            introText = UiKit.Paragraph(introCard, "Text", 46, UiKit.Light, TextAnchor.MiddleCenter, IntroTextWidth);
            UiKit.Place(introText.rectTransform, UiKit.TopCenter, new Vector2(0f, -360f), new Vector2(IntroTextWidth, 120f));
            introUse = UiKit.Paragraph(introCard, "Use", 38, UiKit.WithAlpha(UiKit.Saffron, 0.95f), TextAnchor.MiddleCenter, IntroTextWidth);
            UiKit.Place(introUse.rectTransform, UiKit.TopCenter, new Vector2(0f, -480f), new Vector2(IntroTextWidth, 100f));

            // "Glisse pour commencer", under the pawn.
            swipeLabel = UiKit.Label(Safe, "Swipe", 50, UiKit.Light, TextAnchor.MiddleCenter);
            UiKit.AddOutline(swipeLabel.gameObject, 3f, 0.8f);
            UiKit.Place(swipeLabel.rectTransform, UiKit.Center, new Vector2(0f, SwipeY), new Vector2(900f, 90f));
            swipeGroup = swipeLabel.gameObject.AddComponent<CanvasGroup>();
            swipeGroup.blocksRaycasts = false;
            swipeGroup.interactable = false;
            swipeGroup.alpha = 0f;

            introGroup.alpha = 0f;
            Relabel();
        }

        // ------------------------------------------------------------------------------------------------------------
        // Read-outs (tests, probes).

        /// <summary>The festive frame of the level.</summary>
        public BonusFrame Frame => frame;

        /// <summary>The countdown text ("0:30").</summary>
        public string TimerText => timerLabel.text;

        /// <summary>Coins collected in this level / lying on the field at the start, as counted by the HUD.</summary>
        public int CoinsTaken => Math.Max(0, coinsTaken);
        public int CoinsOnField => coinsOnField;

        /// <summary>The counter text ("12").</summary>
        public string CoinText => counterValue.text;

        /// <summary>The counter chip (tests: its place and scale).</summary>
        public RectTransform CounterRect => counterRect;

        /// <summary>True while the intro card is wanted (first ready gate of the level) and on screen.</summary>
        public bool IntroShown => cardWanted && introAlpha > 0.5f;

        public string IntroTitleText => introTitle.text;
        /// <summary>The kind of the level ("COURSE") and its tip.</summary>
        public string IntroKindText => introKind.text;
        public string IntroTipText => introTip.text;

        /// <summary>The text keys of a level kind: its name ("bonus.kind.race") and its tip ("bonus.kind.race_tip").</summary>
        public static string KindNameKey(BonusLevelKind kind)
        {
            switch (kind)
            {
                case BonusLevelKind.Hunt: return "bonus.kind.hunt";
                case BonusLevelKind.Mixed: return "bonus.kind.mixed";
                default: return "bonus.kind.race";
            }
        }

        public static string KindTipKey(BonusLevelKind kind) => KindNameKey(kind) + "_tip";

        /// <summary>Rule v2.11: the text key of a level mode's name ("bonus.mode.maze"; its tip adds "_tip"); null for Field (KindNameKey).</summary>
        public static string ModeNameKey(BonusLevelMode mode)
        {
            switch (mode)
            {
                case BonusLevelMode.Runner: return "bonus.mode.runner";
                case BonusLevelMode.Maze: return "bonus.mode.maze";
                case BonusLevelMode.Loop: return "bonus.mode.loop";
                case BonusLevelMode.Piggy: return "bonus.mode.piggy";
                default: return null;
            }
        }
        public string IntroSentenceText => introText.text;
        /// <summary>The line that says what coins are for.</summary>
        public string IntroUseText => introUse.text;
        public string SwipeText => swipeLabel.text;

        // ------------------------------------------------------------------------------------------------------------
        // Events (UiRoot forwards the session's events).

        /// <summary>A sim event of the current session: a coin picked by the human updates the counter at once (pop, flash).</summary>
        public void OnSimEvent(SimEvent e)
        {
            if (e == null || e.Type != SimEventType.CollectiblePicked) return;
            GameSession s = Session;
            if (s == null || s.IsAttract || !s.IsBonusLevel) return;
            if (s != bound) Reset(s);
            if (s.HumanIndex >= 0 && e.Player != s.HumanIndex) return;
            RefreshCounter(s.Sim);   // the poll then sees no change: one reaction per pickup
        }

        // ------------------------------------------------------------------------------------------------------------
        // Frame.

        public override void Relabel()
        {
            timerKey = long.MinValue;
            introTitle.text = Strings.Get("bonus.intro.title");
            BonusLevelKind kind = BonusLevelRules.KindOf(bound != null ? Math.Max(0, bound.BonusLevelIndex) : 0);
            // Rule v2.11: the game of the level (runner, maze, loop) names the card; the open field keeps its structure's name.
            string nameKey = (bound != null ? ModeNameKey(bound.BonusMode) : null) ?? KindNameKey(kind);
            introKind.text = Strings.Get(nameKey);
            introTip.text = Strings.Get(nameKey + "_tip");
            double seconds = bound != null && bound.Sim != null ? bound.Sim.Config.RoundDuration : BonusLevelRules.Duration;
            introText.text = Strings.Format("bonus.intro.text", ((int)Math.Round(seconds)).ToString(System.Globalization.CultureInfo.InvariantCulture));
            introUse.text = Strings.Get("bonus.intro.use");
            swipeLabel.text = Strings.Get("bonus.intro.swipe");
            counterValue.text = Strings.Format("bonus.hud.coins", CoinsTaken);
            LayoutIntro();
        }

        public override void Tick(float dt)
        {
            GameSession s = Session;
            if (s == null || s.IsAttract || s.IsClosed || !s.IsBonusLevel)
            {
                bound = null;
                return;
            }
            if (s != bound) Reset(s);
            if (!Visible) return;

            Simulation sim = s.Sim;
            GameDirector d = Director;
            bool paused = d != null && d.IsPaused;
            frame.Tick(dt, paused);

            // Countdown (the full level time while the level waits at its gate).
            double remaining = Math.Max(0.0, sim.Config.RoundDuration - sim.Time);
            long tkey = (long)Math.Ceiling(remaining - 1e-6);
            if (tkey != timerKey)
            {
                timerKey = tkey;
                timerLabel.text = Strings.Clock(remaining);
            }
            Color accent = BiomeTheme.Current.UiAccent;
            if (!sim.Ended && !s.AwaitingStart && remaining > 0.0 && remaining <= Hud.LastSeconds)
            {
                float frac = (float)(remaining - Math.Floor(remaining));
                float p = frac * frac * frac * frac;
                timerRect.localScale = Vector3.one * (1f + 0.22f * p);
                timerLabel.color = Color.Lerp(accent, TimerDanger, 0.35f + 0.65f * p);
            }
            else
            {
                timerRect.localScale = Vector3.one;
                timerLabel.color = remaining <= 0.0 ? TimerDanger : accent;
            }

            // Counter, from the session's collectibles, and its pop.
            RefreshCounter(sim);
            pop = Mathf.Max(0f, pop - dt / PopSeconds);
            float k = pop * pop * (3f - 2f * pop);
            float scale = 1f + (PopScale - 1f) * k;
            counterRect.localScale = new Vector3(scale, scale, 1f);

            // Pause button: the Hud's rule.
            bool canPause = d != null && d.State == GameState.Playing && s.HumanAlive && !sim.Ended && !d.InResultsBeat && !d.IsPaused;
            pauseGroup.alpha = canPause ? Hud.PauseButtonOpacity : 0f;
            pauseGroup.blocksRaycasts = canPause;
            pauseGroup.interactable = canPause;

            // Intro card: only at the first gate of the level (sim time 0); the swipe hint at every gate.
            if (Mathf.Abs(Safe.rect.height - laidOutHeight) > 0.5f) LayoutIntro();
            cardWanted = s.AwaitingStart && sim.Time <= 1e-9 && !sim.Ended;
            introAlpha = Mathf.MoveTowards(introAlpha, cardWanted ? 1f : 0f, dt / IntroFadeSeconds);
            introGroup.alpha = introAlpha;
            counterGroup.alpha = 1f - introAlpha;
            bool swipeWanted = s.AwaitingStart && !paused && !sim.Ended;
            swipeAlpha = Mathf.MoveTowards(swipeAlpha, swipeWanted ? 1f : 0f, dt / IntroFadeSeconds);
            swipeClock += dt;
            swipeGroup.alpha = swipeAlpha * (0.7f + 0.3f * Mathf.Sin(swipeClock * 2f * Mathf.PI / 1.4f));
        }

        protected override void OnShow()
        {
            GameSession s = Session;
            if (s != null && !s.IsAttract && s.IsBonusLevel && s != bound) Reset(s);
        }

        // ------------------------------------------------------------------------------------------------------------

        /// <summary>A new bonus level session: the field counted once, counter, pop, intro card (shown at once), frame.</summary>
        private void Reset(GameSession s)
        {
            bound = s;
            CountField(s.Sim, out coinsOnField, out otherItems);
            coinsTaken = -1;
            ExtraCoinsInFlight = 0;
            pop = 0f;
            counterRect.localScale = Vector3.one;
            cardWanted = s.AwaitingStart && s.Sim.Time <= 1e-9;
            introAlpha = cardWanted ? 1f : 0f;
            swipeAlpha = s.AwaitingStart ? 1f : 0f;
            swipeClock = 0f;
            introGroup.alpha = introAlpha;
            counterGroup.alpha = 1f - introAlpha;
            frame.Restart();
            RefreshCounter(s.Sim);
            Relabel();
        }

        /// <summary>
        /// Rule v2.15 (docs/BONUS_LEVELS_V3.md section 8): coins already paid to GameSession.BonusExtraCoins that the counter
        /// must not show yet because they are still flying to it (the level's own code raises it when it pays and lowers it
        /// as each coin lands, so the counter steps and pops at the landing). Reset to 0 with every new level.
        /// </summary>
        public static int ExtraCoinsInFlight { get; set; }

        /// <summary>Rewrites the counter when the coins taken changed; a rise pops it and flashes the frame.</summary>
        private void RefreshCounter(Simulation sim)
        {
            int taken = CoinsTakenIn(sim);
            // Rule v2.15: plus the coins that are not items of the field (chest, piggy banks), once they have landed.
            if (bound != null) taken += Math.Max(0, bound.BonusExtraCoins - Math.Max(0, ExtraCoinsInFlight));
            if (taken == coinsTaken) return;
            int gained = coinsTaken >= 0 ? taken - coinsTaken : 0;
            coinsTaken = taken;
            counterValue.text = Strings.Format("bonus.hud.coins", taken);
            if (gained > 0)
            {
                pop = Mathf.Min(1f, pop + PopStep);
                frame.Flash(gained);
            }
        }

        /// <summary>
        /// Coins taken. The v2.7 field holds only coins, so it is the items taken (no walk over thousands of items per
        /// frame); a field with other kinds (an old layout) is walked.
        /// </summary>
        private int CoinsTakenIn(Simulation sim)
        {
            if (sim == null) return 0;
            var items = sim.View.Collectibles;
            if (otherItems == 0) return Math.Max(0, items.Count - sim.CollectiblesLeft);
            int taken = 0;
            for (int i = 0; i < items.Count; i++)
            {
                Collectible c = items[i];
                if (c != null && c.Kind == CollectibleKind.Credit && c.Taken) taken++;
            }
            return taken;
        }

        /// <summary>Coins lying on the field at the start (taken included) and items of any other kind.</summary>
        private static void CountField(Simulation sim, out int coins, out int others)
        {
            coins = others = 0;
            if (sim == null) return;
            var items = sim.View.Collectibles;
            for (int i = 0; i < items.Count; i++)
            {
                Collectible c = items[i];
                if (c == null) continue;
                if (c.Kind == CollectibleKind.Credit) coins++;
                else others++;
            }
        }

        /// <summary>Stacks the intro card's lines from their measured heights and sizes the card around them.</summary>
        private void LayoutIntro()
        {
            float y = IntroPadding;
            Place(introTitle.rectTransform, ref y, 112f, 2f, true);
            Place(introKind.rectTransform, ref y, KindFontSize * 1.2f, 4f, true);
            Place(introTip.rectTransform, ref y, LineHeight(introTip), 18f, true);
            Place(introCoin, ref y, IntroCoinSize, 18f, false);
            Place(introText.rectTransform, ref y, LineHeight(introText), 22f, true);
            Place(introUse.rectTransform, ref y, LineHeight(introUse), 0f, true);
            y += IntroPadding;
            introCard.sizeDelta = new Vector2(IntroWidth, y);
            // The card stays under the countdown on short or notched screens: its bottom moves down toward the pawn
            // (never closer than IntroMinBottom above the screen centre) when IntroBottom would push it into the top row.
            float half = Safe.rect.height * 0.5f;
            laidOutHeight = Safe.rect.height;
            if (half < 1f) half = UiKit.RefHeight * 0.5f;
            float bottom = Mathf.Clamp(half - IntroTopReserve - y, IntroMinBottom, IntroBottom);
            introCard.anchoredPosition = new Vector2(0f, bottom);
        }

        /// <summary>Puts rt's centre 'height / 2' below y (TopCenter, y measured downward), then moves y past it and the gap.</summary>
        private static void Place(RectTransform rt, ref float y, float height, float gap, bool resize)
        {
            if (resize) rt.sizeDelta = new Vector2(rt.sizeDelta.x, height + 8f);
            rt.anchoredPosition = new Vector2(0f, -(y + height * 0.5f));
            y += height + gap;
        }

        /// <summary>The wrapped height of a paragraph at its width (one line at least).</summary>
        private static float LineHeight(Text t)
        {
            float h = t.preferredHeight;
            float oneLine = t.fontSize * 1.2f;
            return float.IsNaN(h) || h < oneLine ? oneLine : h;
        }

        /// <summary>The spinning UI coin (CoinIcon, the icon of the coin currency), 'size' across, in a holder at pos.</summary>
        private static void AddCoin(RectTransform parent, Vector2 anchor, Vector2 pos, float size, string who)
        {
            RectTransform holder = UiKit.Rect("Icon", parent);
            UiKit.Place(holder, anchor, pos, new Vector2(size, size));
            try
            {
                CoinIcon.Add(holder, "Coin", size);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] " + who + ": coin icon failed: " + e.Message);
            }
        }

        private void OnPauseClicked()
        {
            GameDirector d = Director;
            if (d != null) d.SetPaused(true);
        }
    }
}
