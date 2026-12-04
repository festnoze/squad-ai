// Owned by B4. Contract 15.5: the results, shown by GameDirector only (after the 1.0 s death beat, or 0.6 s after a round end
// with the human alive). Reads GameDirector.LastOutcome only, never Simulation.Result, and never updates later. Big rank
// ("1er", "Ex æquo 1er"), final area, the cause line and the WHY line (saved margin, caught by whom and how far from home,
// domain lost, time up, last survivor, all eliminated), the stats line, a "réglages modifiés" tag when the test settings
// (or a command-line override) differ from Tuning, and REJOUER / MENU. Buttons ignore input for 0.5 s after the panel
// appears. The background match keeps playing behind a navy dim.
// Wave C (feel-11): a darker dim (0.86) behind the key numbers, cause and WHY paragraphs 880 units wide, and the lines below
// the area stacked from their measured heights, so an empty WHY line leaves no empty band (StackLines).
// Wave D-2 (traits-ui, docs/BIOME_TRAITS.md 7.2): when the human earned kill rewards this round, the stats block gains a
// second line ("1 terrain pris · vitesse +20 % · 2 boucliers", from Hud.Rewards); a saved return whose spark a shield put out
// reads "Étincelle éteinte : boucle perdue." instead of "Sauvé de justesse" (its margin is 0). Nothing changes otherwise.
// Rule v1.7 (contract 31): the area is the conquest percentage ("territoire conquis"), a conquest win reads "Territoire
// conquis à 100 % !" (a rival's: "Safran a conquis tout le territoire."), a time-up end adds "Le plus grand territoire
// l'emporte.", and the buttons are SUIVANT (the country screen, GameDirector.ToCountryScreen) and REJOUER (the same
// country again).
// Rule v2.9 (contract 38): on a defeat that GameDirector can undo, CONTINUER (the "watch an ad" icon, the label and a 10 s
// countdown: a number and a draining ring, unscaled time, held under an ad) sits above REJOUER and RETOUR, which move into
// the room of the rewarded help offer (hidden meanwhile). Watched to the end, the ad resumes the round (GameDirector.Continue);
// closed early, or at 0, the button goes away for this death and the help offer comes back as before.
using PainterIO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    public sealed class ResultsScreen : UiScreen
    {
        public const float InputGuardSeconds = 0.5f;
        /// <summary>Navy dim over the background match.</summary>
        public const float DimAlpha = 0.86f;
        /// <summary>Width of the cause and WHY paragraphs (wrap on).</summary>
        public const float ParagraphWidth = 880f;
        /// <summary>Top of the cause paragraph, below the area caption (TopCenter, y up).</summary>
        public const float CauseTop = -815f;
        /// <summary>Vertical gap between the cause, WHY and stats blocks, and between the stats and the tuning tag.</summary>
        public const float LineGap = 40f;
        public const float TagGap = 30f;
        public const float TagHeight = 64f;
        /// <summary>Main button center above the safe bottom and size (its light rim adds 6 units around it).</summary>
        public const float ReplayY = 440f;
        public static readonly Vector2 ReplaySize = new Vector2(640f, 170f);

        private static readonly Color Saffron = UiKit.Saffron;

        private readonly Text rankShadow, rankHighlight, rankText, areaText, areaCaption, causeLine, whyLine, statsLine, tagText;
        private readonly Image tagBg;
        private readonly Text replayLabel, menuLabel;
        private readonly Image replayBg;
        private readonly RectTransform secondaryButton;
        private readonly RectTransform panel;
        // Ads (docs/ADS.md): the rewarded offer of this results screen, under the two buttons.
        private readonly Button offerButton;
        private readonly Text offerLabel;
        private AdOffer offer;
        private bool offerClaimed;
        private HumanOutcome outcome;
        // Rule v2.9 (contract 38): the CONTINUER button above REJOUER and RETOUR on a defeat that can be undone.
        private readonly RectTransform nextButton;
        private readonly RectTransform continueGroup;
        private readonly Button continueButton;
        private readonly Text continueLabel, continueNumber;
        private readonly Image continueRing;
        private bool continueActive, continueClaiming;
        private float continueTotal = 10f, continueLeft = 10f;
        private float shownAt = -10f;
        private float appear;
        // Rule v2.1: set when the results show a counted victory on a country in skill tree mode; taken by whoever opens the tree.
        private bool treePending;

        public ResultsScreen(UiRoot root) : base(root, "Results", UiRoot.ResultsOrder)
        {
            Image dim = UiKit.FullScreen(CanvasRect, "Dim", UiKit.WithAlpha(UiKit.Navy, DimAlpha), false);
            dim.rectTransform.SetAsFirstSibling();

            panel = UiKit.Rect("Panel", Safe);
            UiKit.Stretch(panel);

            rankShadow = UiKit.Label(panel, "RankShadow", 230, UiKit.WithAlpha(UiKit.Navy, 0.85f), TextAnchor.MiddleCenter, false, true);
            UiKit.Place(rankShadow.rectTransform, UiKit.TopCenter, new Vector2(7f, -440f - 13f), new Vector2(1000f, 300f));
            rankHighlight = UiKit.Label(panel, "RankHighlight", 230, Color.white, TextAnchor.MiddleCenter, false, true);
            UiKit.Place(rankHighlight.rectTransform, UiKit.TopCenter, new Vector2(-4f, -440f + 4f), new Vector2(1000f, 300f));
            rankText = UiKit.Label(panel, "Rank", 230, Palette.ColorOf(0), TextAnchor.MiddleCenter, false, true);
            UiKit.Place(rankText.rectTransform, UiKit.TopCenter, new Vector2(0f, -440f), new Vector2(1000f, 300f));

            areaText = UiKit.Label(panel, "Area", 120, UiKit.Light, TextAnchor.MiddleCenter);
            UiKit.Place(areaText.rectTransform, UiKit.TopCenter, new Vector2(0f, -650f), new Vector2(900f, 150f));
            areaCaption = UiKit.Label(panel, "AreaCaption", 38, UiKit.WithAlpha(UiKit.Light, 0.7f), TextAnchor.MiddleCenter);
            UiKit.Place(areaCaption.rectTransform, UiKit.TopCenter, new Vector2(0f, -740f), new Vector2(900f, 56f));

            // Vertical positions are set by Layout() from the measured line heights; these are the defaults.
            causeLine = UiKit.Paragraph(panel, "Cause", 48, UiKit.Light, TextAnchor.MiddleCenter, ParagraphWidth);
            UiKit.Place(causeLine.rectTransform, UiKit.TopCenter, new Vector2(0f, -880f), new Vector2(ParagraphWidth, 140f));
            whyLine = UiKit.Paragraph(panel, "Why", 44, Saffron, TextAnchor.MiddleCenter, ParagraphWidth);
            UiKit.Place(whyLine.rectTransform, UiKit.TopCenter, new Vector2(0f, -1020f), new Vector2(ParagraphWidth, 130f));
            statsLine = UiKit.Paragraph(panel, "Stats", 38, UiKit.WithAlpha(UiKit.Light, 0.85f), TextAnchor.MiddleCenter, 980f);
            statsLine.supportRichText = true;
            UiKit.Place(statsLine.rectTransform, UiKit.TopCenter, new Vector2(0f, -1150f), new Vector2(980f, 110f));

            tagBg = UiKit.Rounded(panel, "TuningTag", UiKit.WithAlpha(Saffron, 0.22f), 32f);
            UiKit.Place(tagBg.rectTransform, UiKit.TopCenter, new Vector2(0f, -1240f), new Vector2(380f, TagHeight));
            tagText = UiKit.Label(tagBg.transform, "Text", 32, Saffron, TextAnchor.MiddleCenter, false);
            UiKit.Stretch(tagText.rectTransform);

            // The main action retries on failure and opens the country screen on success.
            RectTransform next = UiKit.PrimaryButton(Safe, "NextCountry", ReplaySize, Palette.ColorOf(0), 72, OnPrimary,
                                                     out replayBg, out replayLabel);
            UiKit.Place(next, UiKit.BottomCenter, new Vector2(0f, ReplayY), ReplaySize);
            nextButton = next;
            Button replay = UiKit.Btn(Safe, "Replay", new Vector2(440f, 124f), UiKit.WithAlpha(UiKit.NavyLight, 0.95f), 62f, 52, UiKit.Light, OnSecondary, out menuLabel);
            secondaryButton = (RectTransform)replay.transform;
            UiKit.Place(secondaryButton, UiKit.BottomCenter, new Vector2(0f, 250f), new Vector2(440f, 124f));

            // Ads: one opt-in rewarded offer (bonus credits after a win, easier opponents after a defeat), hidden when none.
            offerButton = UiKit.Btn(Safe, "AdOffer", OfferSize, UiKit.WithAlpha(UiKit.Navy, 0.9f), 48f, 40, UiKit.Saffron, aOnOffer, out offerLabel);
            UiKit.Place((RectTransform)offerButton.transform, UiKit.BottomCenter, new Vector2(0f, OfferY), OfferSize);
            offerLabel.resizeTextForBestFit = true;
            offerLabel.resizeTextMinSize = 26;
            offerLabel.resizeTextMaxSize = 40;
            offerButton.gameObject.SetActive(false);

            // Rule v2.9: CONTINUER, a green pill: the "watch an ad" icon on the left, the label, the countdown on the right
            // (a number from 10 to 0 inside a ring that drains). Hidden unless the defeat can be undone.
            continueGroup = UiKit.PrimaryButton(Safe, "Continue", ContinueSize, ContinueFill, 64, aOnContinue, out Image continueFace, out continueLabel);
            UiKit.Place(continueGroup, UiKit.BottomCenter, new Vector2(0f, ContinueY), ContinueSize);
            continueButton = continueFace.GetComponent<Button>();
            RectTransform labelRect = continueLabel.rectTransform;
            labelRect.offsetMin = new Vector2(ContinueSize.y, 0f);
            labelRect.offsetMax = new Vector2(-ContinueSize.y, 0f);
            continueLabel.resizeTextForBestFit = true;
            continueLabel.resizeTextMinSize = 40;
            continueLabel.resizeTextMaxSize = 64;
            BuildAdIcon(continueFace.transform);
            Image ringBack = UiKit.Img(continueFace.transform, "RingBack", UiKit.RingSprite, UiKit.WithAlpha(UiKit.Navy, 0.35f));
            UiKit.Place(ringBack.rectTransform, new Vector2(1f, 0.5f), new Vector2(-ContinueSize.y * 0.5f - 6f, 0f), new Vector2(112f, 112f));
            continueRing = UiKit.Img(continueFace.transform, "Ring", UiKit.RingSprite, UiKit.Light);
            continueRing.type = Image.Type.Filled;
            continueRing.fillMethod = Image.FillMethod.Radial360;
            continueRing.fillOrigin = (int)Image.Origin360.Top;
            continueRing.fillClockwise = false;
            continueRing.fillAmount = 1f;
            UiKit.Place(continueRing.rectTransform, new Vector2(1f, 0.5f), new Vector2(-ContinueSize.y * 0.5f - 6f, 0f), new Vector2(112f, 112f));
            continueNumber = UiKit.Label(continueFace.transform, "Countdown", 54, UiKit.Light, TextAnchor.MiddleCenter, true, true);
            UiKit.Place(continueNumber.rectTransform, new Vector2(1f, 0.5f), new Vector2(-ContinueSize.y * 0.5f - 6f, 2f), new Vector2(112f, 112f));
            UiKit.AddOutline(continueNumber.gameObject, 2f, 0.35f);
            continueGroup.gameObject.SetActive(false);
        }

        // Rule v2.9: the layout of the three buttons while CONTINUER is shown (the rewarded help offer is hidden then, so
        // RETOUR takes the bottom slot). Bottom anchored centers in reference units: the pill (with its rim) tops out at
        // y = 601, under the stack of a defeat (a two-line cause, a WHY line, two stats lines and the tuning tag end at 635
        // on a 1080 x 1920 screen); REJOUER below it, RETOUR at the bottom where the help offer was.
        public const float ContinueY = 520f;
        public static readonly Vector2 ContinueSize = new Vector2(700f, 150f);
        public const float ReplayYWithContinue = 330f;
        public const float SecondaryYWithContinue = 165f;
        public const float SecondaryY = 250f;
        private static readonly Color ContinueFill = new Color32(0x2E, 0xB8, 0x6B, 0xFF);

        /// <summary>The Resources path of the "watch an ad" icon (Assets/Resources/UI/ad-continue.png).</summary>
        public const string ContinueIconPath = "UI/ad-continue";

        /// <summary>Rule v2.9: CONTINUER is on the screen (tests).</summary>
        public bool ContinueShown => continueActive && continueGroup.gameObject.activeSelf;

        /// <summary>Rule v2.9: seconds left on the CONTINUER countdown (tests).</summary>
        public float ContinueSecondsLeft => continueLeft;

        /// <summary>Rule v2.9: the number the countdown shows (tests).</summary>
        public string ContinueCountdownText => continueNumber.text;

        /// <summary>Rule v2.9: what CONTINUER does, for accessibility tools; never drawn on the screen (the icon says it).</summary>
        public static string ContinueHint => Strings.Get("results.continue_hint");

        /// <summary>The "watch an ad" icon inside CONTINUER, on its left; a drawn screen with a play triangle when the picture is missing.</summary>
        private static void BuildAdIcon(Transform face)
        {
            var anchor = new Vector2(0f, 0.5f);
            var center = new Vector2(ContinueSize.y * 0.5f + 8f, 0f);
            Sprite sprite = LoadSprite(ContinueIconPath);
            if (sprite != null)
            {
                Image icon = UiKit.Img(face, "AdIcon", sprite, Color.white);
                icon.preserveAspect = true;
                UiKit.Place(icon.rectTransform, anchor, center, new Vector2(140f, 134f));
                return;
            }
            Image screen = UiKit.Rounded(face, "AdIcon", UiKit.Navy, 16f);
            UiKit.Place(screen.rectTransform, anchor, center, new Vector2(120f, 86f));
            UiKit.AddOutline(screen.gameObject, 3f, 0.9f);
            Image play = UiKit.Img(screen.transform, "Play", UiKit.TriangleSprite, UiKit.Light);
            UiKit.Place(play.rectTransform, UiKit.Center, new Vector2(4f, 0f), new Vector2(44f, 44f));
            play.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -90f);   // the sprite points up: now it points right
        }

        /// <summary>A Resources sprite, or a sprite made from the texture when it was imported as a plain texture; null when missing.</summary>
        private static Sprite LoadSprite(string path)
        {
            try
            {
                Sprite s = Resources.Load<Sprite>(path);
                if (s != null) return s;
                Texture2D tex = Resources.Load<Texture2D>(path);
                if (tex == null) return null;
                s = Sprite.Create(tex, new UnityEngine.Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                s.name = tex.name;
                return s;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[PainterIO] icon " + path + " failed to load: " + e.Message);
                return null;
            }
        }

        /// <summary>The rewarded offer button: its place above the bottom edge and its size.</summary>
        public const float OfferY = 96f;
        public static readonly Vector2 OfferSize = new Vector2(700f, 96f);

        /// <summary>The rewarded offer currently shown (tests).</summary>
        public AdOffer Offer => offerButton.gameObject.activeSelf ? offer : AdOffer.None;

        /// <summary>Buttons ignore input for 0.5 s after the panel appears.</summary>
        protected override bool AcceptsInput => Time.unscaledTime - shownAt >= InputGuardSeconds;

        /// <summary>The cause line currently shown (tests, probe).</summary>
        public string CauseText => causeLine.text;

        /// <summary>The WHY line currently shown, or null when hidden.</summary>
        public string WhyText => whyLine.enabled ? whyLine.text : null;

        public void ShowOutcome(HumanOutcome o)
        {
            outcome = o;
            shownAt = Time.unscaledTime;
            appear = 0f;
            treePending = TreeDueAfter(o);
            offerClaimed = false;
            // Rule v2.9: CONTINUER when the director still offers it and an ad can show; when it cannot, the offer ends
            // here (the defeat is recorded) before the rewarded help offer is computed, which then shows as before.
            GameDirector d = Director;
            continueTotal = AdService.Config.continueSeconds;
            continueLeft = continueTotal;
            continueClaiming = false;
            continueActive = d != null && d.CanContinue && AdDirector.ContinueAvailable(Session);
            if (!continueActive && d != null && d.ContinueOffered) d.DeclineContinue();
            offer = continueActive ? AdOffer.None : AdDirector.OfferFor(d, Session, o);
            Fill();
        }

        /// <summary>
        /// Rule v2.1 (docs/skills/SKILLS_CONTRACT.md section 7): true when the skill tree must open before the country
        /// screen: the skill tree option is on and the round is a counted victory on a country (the rule of
        /// EuropeProgress.OnRoundResults: a real round on a country, stats-valid settings, the human first). Never
        /// after a defeat, nor with the option off.
        /// </summary>
        private bool TreeDueAfter(HumanOutcome o)
        {
            try
            {
                GameDirector d = Director;
                GameSession s = Session;
                if (o == null || d == null || s == null || s.IsAttract || d.SelectedCountry == null) return false;
                if (!SkillProgress.TreeOn) return false;
                bool tuned = SaveData.TuningModified || LaunchArgs.HasTuningOverride;
                return EuropeProgress.IsCountedWin(s.CountsForStats, tuned, o);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[PainterIO] Skill tree check after the round failed: " + e.Message);
                return false;
            }
        }

        /// <summary>
        /// True once per counted victory, while the skill tree was not opened for it yet (UiRoot calls it when the
        /// results are left: the Escape / Android back path skips the main button).
        /// </summary>
        internal bool TakeTreePending()
        {
            bool pending = treePending;
            treePending = false;
            return pending;
        }

        /// <summary>Rule v2.6: the skill tree is due after these results and was not opened yet (read without taking it).</summary>
        public bool TreePending => treePending;

        /// <summary>Rule v2.6: the results show a victory (rank 1), the only results a due bonus level starts from.</summary>
        public bool ShowsVictory => outcome != null && outcome.Rank == 1;

        protected override void OnShow()
        {
            if (Time.unscaledTime - shownAt > 0.1f)
            {
                shownAt = Time.unscaledTime;
                appear = 0f;
                if (outcome == null && Director != null) outcome = Director.LastOutcome;
                Fill();
            }
        }

        public override void Relabel()
        {
            Fill();
        }

        public override void Tick(float dt)
        {
            appear = Mathf.Min(1f, appear + dt / 0.35f);
            float k = 1f - (1f - appear) * (1f - appear);
            float s = Mathf.Lerp(0.82f, 1f, k);
            panel.localScale = new Vector3(s, s, 1f);
            TickContinue(dt);
        }

        /// <summary>
        /// Rule v2.9: the CONTINUER countdown, on unscaled time (dt), held while its ad (or any ad) is on screen and while a
        /// player build is in the background. At 0 the button goes away and the offer ends (GameDirector.DeclineContinue).
        /// </summary>
        private void TickContinue(float dt)
        {
            if (!continueActive) return;
            GameDirector d = Director;
            if (!Visible || d == null || d.State != GameState.Results) return;
            if (!continueClaiming && !d.ContinueOffered)
            {
                EndContinueOffer();
                return;
            }
            bool background = !Application.isFocused && !Application.isBatchMode && !Application.isEditor;
            bool hold = continueClaiming || AdDirector.Busy || AdService.Showing || background;
            if (!hold) continueLeft = Mathf.Max(0f, continueLeft - dt);
            UpdateCountdown();
            if (continueLeft <= 0f && !continueClaiming) EndContinueOffer();
        }

        private void UpdateCountdown()
        {
            continueNumber.text = Mathf.CeilToInt(continueLeft).ToString(System.Globalization.CultureInfo.InvariantCulture);
            continueRing.fillAmount = continueTotal > 0f ? Mathf.Clamp01(continueLeft / continueTotal) : 0f;
        }

        /// <summary>Rule v2.9: CONTINUER goes away for this death; the defeat is recorded and the help offer comes back as before.</summary>
        private void EndContinueOffer()
        {
            continueActive = false;
            continueClaiming = false;
            GameDirector d = Director;
            if (d != null) d.DeclineContinue();
            offer = AdDirector.OfferFor(d, Session, outcome);
            Fill();
        }

        private async void aOnContinue()
        {
            if (!AcceptsInput || !continueActive || continueClaiming || AdDirector.Busy) return;
            continueClaiming = true;
            continueButton.interactable = false;
            bool earned = false;
            try
            {
                earned = await AdDirector.aClaimContinue();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[PainterIO] Continue ad failed: " + e.Message);
            }
            if (continueLabel == null) return;   // the screen was destroyed under the ad
            continueClaiming = false;
            continueButton.interactable = true;
            GameDirector d = Director;
            if (earned && d != null && d.Continue())
            {
                continueActive = false;   // the round resumes: the results are hidden by the state change
                return;
            }
            // Closed early, failed, or the round can no longer resume: the button is gone for this death.
            EndContinueOffer();
        }

        private void Fill()
        {
            HumanOutcome o = outcome;
            bool failed = o != null && o.Rank != 1;
            FillOffer();
            replayLabel.text = Strings.Get(failed ? "results.retry" : "results.next_country");
            menuLabel.text = Strings.Get(failed ? "results.return_map" : "results.replay");
            secondaryButton.sizeDelta = new Vector2(failed ? 600f : 440f, 124f);
            // Rule v2.9: CONTINUER above REJOUER and RETOUR, the two moved down into the room of the hidden help offer.
            continueGroup.gameObject.SetActive(continueActive);
            continueLabel.text = Strings.Get("results.continue");
            continueButton.interactable = !continueClaiming;
            nextButton.anchoredPosition = new Vector2(0f, continueActive ? ReplayYWithContinue : ReplayY);
            secondaryButton.anchoredPosition = new Vector2(0f, continueActive ? SecondaryYWithContinue : SecondaryY);
            if (continueActive) UpdateCountdown();
            int human = Session != null && Session.HumanIndex >= 0 ? Session.HumanIndex : 0;
            Color hc = Palette.ColorOf(human);
            replayBg.color = hc;
            rankText.color = hc;
            rankHighlight.color = UiKit.Lighten(hc, 0.6f);
            areaCaption.text = Strings.Get("results.area_caption");
            tagText.text = Strings.Get("results.tuning_modified");
            bool tuned = SaveData.TuningModified || LaunchArgs.HasTuningOverride;
            tagBg.enabled = tuned;
            tagText.enabled = tuned;
            tagBg.rectTransform.sizeDelta = new Vector2(Mathf.Max(260f, tagText.preferredWidth + 56f), TagHeight);

            if (o == null)
            {
                SetRank(Strings.Rank(1, false));
                areaText.text = Strings.Area(0.0);
                causeLine.text = Strings.Get("results.time_up");
                SetWhy(null);
                statsLine.text = Strings.Format("results.stats", Strings.Count("results.stat.captures", 0), Strings.Count("results.stat.cuts", 0),
                                                Strings.Count("results.stat.kills", 0), Strings.Count("results.stat.pockets", 0), Strings.Duration(0.0));
                Layout();
                return;
            }

            SetRank(Strings.Rank(o.Rank, o.SharedRank));
            areaText.text = Strings.Area(o.AreaPercent);
            BuildLines(o, out string cause, out string why);
            RewardTally rewards = Root != null && Root.Hud != null ? Root.Hud.Rewards : null;
            // Wave D-2: the saved line of a return whose spark a shield put out (margin 0) says so.
            if (rewards != null && rewards.LastChasedReturnQuenched && o.Cause == EliminationCause.None && o.HadSavedReturn)
                why = Strings.Get("toast.quenched_return");
            causeLine.text = cause;
            SetWhy(why);
            statsLine.text = StatsLine(o, rewards, Strings.Language);
            Layout();
        }

        /// <summary>
        /// The stats line of 15.5, plus (wave D-2) the human's kill rewards on a second line when it earned some:
        /// "7 captures · 2 coupes · 1 élimination · 1 poche · 1:12" then "1 terrain pris · vitesse +20 %" (a line of its own,
        /// so no reward item is split by the wrap). Public static for tests.
        /// </summary>
        public static string StatsLine(HumanOutcome o, RewardTally rewards, int language)
        {
            string line = Strings.FormatIn(language, "results.stats",
                Strings.Count("results.stat.captures", o.Captures, language),
                Strings.Count("results.stat.cuts", o.CutsMade, language),
                Strings.Count("results.stat.kills", o.Kills, language),
                Strings.Count("results.stat.pockets", o.PocketsMade, language),
                Strings.Duration(o.SurvivedSeconds));
            string extra = rewards != null ? rewards.StatsItems(language) : null;
            return string.IsNullOrEmpty(extra) ? line : line + "\n" + extra;
        }

        /// <summary>Vertical centers (TopCenter, y up) of the lines below the area, from StackLines.</summary>
        internal struct LineStack
        {
            public float CauseY, WhyY, StatsY, TagY;
            /// <summary>Bottom edge of the tuning tag (the lowest element of the stack).</summary>
            public float Bottom;
        }

        /// <summary>
        /// feel-11: stacks the cause, WHY (skipped when whyHeight &lt;= 0, so no empty slot remains), stats and tag blocks
        /// from CauseTop down, LineGap apart (TagGap above the tag). Heights are the measured text heights.
        /// </summary>
        internal static LineStack StackLines(float causeHeight, float whyHeight, float statsHeight)
        {
            var s = new LineStack();
            float y = CauseTop;
            causeHeight = Mathf.Max(1f, causeHeight);
            s.CauseY = y - causeHeight * 0.5f;
            y -= causeHeight + LineGap;
            if (whyHeight > 0f)
            {
                s.WhyY = y - whyHeight * 0.5f;
                y -= whyHeight + LineGap;
            }
            else s.WhyY = s.CauseY;
            statsHeight = Mathf.Max(1f, statsHeight);
            s.StatsY = y - statsHeight * 0.5f;
            y -= statsHeight + TagGap;
            s.TagY = y - TagHeight * 0.5f;
            s.Bottom = y - TagHeight;
            return s;
        }

        private void Layout()
        {
            float causeH = LineHeight(causeLine);
            float whyH = whyLine.enabled ? LineHeight(whyLine) : 0f;
            float statsH = LineHeight(statsLine);
            LineStack s = StackLines(causeH, whyH, statsH);
            Place(causeLine, s.CauseY, causeH);
            if (whyLine.enabled) Place(whyLine, s.WhyY, whyH);
            Place(statsLine, s.StatsY, statsH);
            tagBg.rectTransform.anchoredPosition = new Vector2(0f, s.TagY);
        }

        /// <summary>The wrapped height of a paragraph at its width (one line at least).</summary>
        private static float LineHeight(Text t)
        {
            float h = t.preferredHeight;
            float oneLine = t.fontSize * 1.2f;
            return float.IsNaN(h) || h < oneLine ? oneLine : h;
        }

        private static void Place(Text t, float centerY, float height)
        {
            RectTransform rt = t.rectTransform;
            rt.sizeDelta = new Vector2(rt.sizeDelta.x, height + 8f);
            rt.anchoredPosition = new Vector2(0f, centerY);
        }

        /// <summary>
        /// The cause line and the WHY line of 15.5 for an outcome (why is null when there is none). Public static for tests.
        /// </summary>
        public static void BuildLines(HumanOutcome o, out string cause, out string why)
        {
            why = null;
            if (o == null)
            {
                cause = Strings.Get("results.time_up");
                return;
            }
            bool eliminated = o.Cause != EliminationCause.None;
            if (eliminated)
            {
                if (o.Cause == EliminationCause.Spark)
                {
                    bool hasDistance = o.CaughtDistance >= 0.0 && !double.IsNaN(o.CaughtDistance);
                    string dist = hasDistance ? Strings.Decimal(o.CaughtDistance, 1) : null;
                    if (o.Attacker >= 0)
                    {
                        string name = Strings.PlayerName(o.Attacker, -1);
                        cause = hasDistance ? Strings.Format("results.caught", name, dist) : Strings.Format("results.caught_nodist", name);
                    }
                    else cause = hasDistance ? Strings.Format("results.caught_unknown", dist) : Strings.Format("results.caught_unknown", "?");
                }
                else if (o.Cause == EliminationCause.SelfCross) cause = Strings.Get("results.self_cross");
                // Rule v2.5: caught in the explosion of a bomb (the attacker is the player that picked it up).
                else if (o.Cause == EliminationCause.Bomb)
                    cause = o.Attacker >= 0 ? Strings.Format("results.bomb", Strings.PlayerName(o.Attacker, -1)) : Strings.Get("results.bomb_unknown");
                // Rule v2.8: no spark skill, the trail was cut and the human died at once (the attacker is the cutter).
                else if (o.Cause == EliminationCause.TrailCut)
                    cause = o.Attacker >= 0 ? Strings.Format("results.trail_cut", Strings.PlayerName(o.Attacker, -1)) : Strings.Get("results.trail_cut_unknown");
                else cause = Strings.Get("results.territory_lost");
                if (o.Reason == RoundEndReason.AllEliminated) why = Strings.Get("results.all_eliminated");
                return;
            }
            switch (o.Reason)
            {
                case RoundEndReason.LastSurvivor:
                    cause = Strings.Get("results.last_survivor");
                    break;
                case RoundEndReason.AllEliminated:
                    cause = Strings.Get("results.all_eliminated");
                    break;
                case RoundEndReason.Conquest:
                    // Rule v1.7: the human conquered the goal, or a rival did while the human was still alive.
                    bool mine = o.Rank == 1 || o.Winner < 0;
                    cause = mine ? Strings.Get("results.conquest") : Strings.Format("results.conquest_rival", Strings.PlayerName(o.Winner, -1));
                    break;
                default:
                    cause = Strings.Get("results.time_up");
                    break;
            }
            if (o.HadSavedReturn) why = Hud.SavedLine(o.LastSavedMargin);
            else if (o.Reason == RoundEndReason.TimeUp) why = Strings.Get("results.time_up_winner");
        }

        private void SetRank(string rank)
        {
            rankText.text = rank;
            rankShadow.text = rank;
            rankHighlight.text = rank;
            int size = rank.Length > 6 ? 150 : 230;
            rankText.fontSize = rankShadow.fontSize = rankHighlight.fontSize = size;
        }

        private void SetWhy(string why)
        {
            whyLine.enabled = !string.IsNullOrEmpty(why);
            whyLine.text = string.IsNullOrEmpty(why) ? " " : why;
        }

        /// <summary>The offer button: its text for the offer, or what was earned once claimed; hidden without an offer.</summary>
        private void FillOffer()
        {
            if (offerButton == null) return;
            bool show = offer != AdOffer.None && !continueActive;   // rule v2.9: hidden while CONTINUER is offered
            offerButton.gameObject.SetActive(show);
            if (!show) return;
            offerButton.interactable = !offerClaimed;
            offerLabel.color = offerClaimed ? UiKit.Light : UiKit.Saffron;
            if (offerClaimed) offerLabel.text = Strings.Get(offer == AdOffer.Credit ? "ads.offer.done.credit" : "ads.offer.done.help");
            else if (offer == AdOffer.Credit) offerLabel.text = Strings.Count("ads.offer.credit", AdService.Config.rewardCredits);
            else offerLabel.text = Strings.Get("ads.offer.help");
        }

        private async void aOnOffer()
        {
            if (!AcceptsInput || AdDirector.Busy || offerClaimed || offer == AdOffer.None) return;
            try
            {
                bool earned = await AdDirector.aClaim(offer, Director);
                if (offerLabel == null) return;   // the screen was destroyed under the ad
                if (earned)
                {
                    offerClaimed = true;
                    FillOffer();
                }
                else offerLabel.text = Strings.Get("ads.offer.unavailable");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[PainterIO] Rewarded offer failed: " + e.Message);
            }
        }

        // Ads: both ways out of the results go through AdDirector.LeaveResults, which shows the interstitial when one is
        // due and then does the action (at once, in the same frame, when no ad is due). The action only runs if the
        // game is still on the results (the player may have left through Escape under a simulated ad).
        private void OnReplay()
        {
            if (!AcceptsInput || AdDirector.Busy) return;
            GameDirector d = Director;
            if (d == null) return;
            GiveUpContinue(d);
            AdDirector.aLeaveResults(() =>
            {
                if (d != null && d.State == GameState.Results) d.StartRound();
            });
        }

        /// <summary>
        /// Rule v2.9: leaving the results gives up CONTINUER; the defeat is recorded first, so the interstitial decision of
        /// these results (AdDirector.OnRoundEnded) is made before aLeaveResults reads it.
        /// </summary>
        private void GiveUpContinue(GameDirector d)
        {
            if (!continueActive && !d.ContinueOffered) return;
            continueActive = false;
            d.DeclineContinue();
        }

        /// <summary>
        /// Enter / Space: the main button (retry after a defeat, next country after a win), after the input guard like a click.
        /// Rule v2.9: never CONTINUER (a key press must not start an ad); REJOUER stays the main action.
        /// </summary>
        public override bool PrimaryAction()
        {
            Press(replayBg.GetComponent<Button>());
            return true;
        }

        private void OnPrimary()
        {
            if (outcome != null && outcome.Rank != 1) OnReplay();
            else OnNextCountry();
        }

        private void OnSecondary()
        {
            if (outcome != null && outcome.Rank != 1) OnNextCountry();
            else OnReplay();
        }

        /// <summary>
        /// Rule v1.7: "SUIVANT" goes on to the country screen, whatever the outcome. Rule v2.1: after a counted
        /// victory in skill tree mode the skill tree opens first, and the country screen follows when it closes.
        /// Rule v2.7 (bonus level, plan section 9): after the victory that earns a bonus level (GameDirector.BonusLevelDue),
        /// the bonus level starts instead, and the tree that was due waits for the post-level screen
        /// (UiRoot.TryStartDueBonusLevel does not take it). The interstitial of these results (AdDirector.aLeaveResults)
        /// still plays first, as it did before the tree.
        /// </summary>
        private void OnNextCountry()
        {
            if (!AcceptsInput || AdDirector.Busy) return;
            GameDirector d = Director;
            if (d == null) return;
            GiveUpContinue(d);
            AdDirector.aLeaveResults(() =>
            {
                if (d == null || d.State != GameState.Results) return;
                if (Root != null && Root.TryStartDueBonusLevel()) return;
                if (TakeTreePending() && Root != null && Root.OpenSkillTree(() => d.ToCountryScreen())) return;
                d.ToCountryScreen();
            });
        }
    }
}
