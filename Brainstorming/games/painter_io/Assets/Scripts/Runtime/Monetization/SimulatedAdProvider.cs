// Ads (docs/ADS.md): the development ad provider. Its "ad" is a full screen overlay with a countdown and a Skip button
// that unlocks after AdConfig.simulatedSkippableAfter seconds, so the frequency rules, the rewards and the flow around the
// results can be tried without any SDK, account or network. Its privacy form is a notice standing in for the consent
// form of a real network. Never ship it: a player build logs a warning at initialization.
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    public sealed class SimulatedAdProvider : IAdProvider
    {
        private AdConfig config = AdConfig.Defaults();

        public string Name => AdConfig.ProviderSimulated;
        public bool Initialized { get; private set; }
        public bool SupportsPrivacyOptions => Initialized;

        public Task<bool> aInitialize(AdConfig adConfig)
        {
            config = adConfig ?? AdConfig.Defaults();
            Initialized = true;
            if (!Application.isEditor)
                Debug.LogWarning("[Ads] the simulated ad provider runs in a player build: set \"provider\" in Resources/Config/ads.json to a real network before release");
            return Task.FromResult(true);
        }

        public bool IsReady(AdFormat format) => Initialized && SimulatedAdOverlay.Current == null;

        public Task<AdShowResult> aShow(AdFormat format, string placement)
        {
            if (!IsReady(format)) return Task.FromResult(AdShowResult.Of(AdOutcome.NotReady));
            return SimulatedAdOverlay.aShowAd(format, placement, config.simulatedSeconds, config.simulatedSkippableAfter);
        }

        public async Task<bool> aShowPrivacyOptions()
        {
            if (!Initialized || SimulatedAdOverlay.Current != null) return false;
            await SimulatedAdOverlay.aShowNotice(Strings.Get("ads.privacy.title"), Strings.Get("ads.privacy.body"));
            return true;
        }
    }

    /// <summary>
    /// The overlay of the simulated provider, above every screen (sorting order 500). Its backdrop swallows every touch,
    /// so nothing behind it can be pressed. Runs on unscaled time. Destroyed early, it completes as skipped.
    /// </summary>
    public sealed class SimulatedAdOverlay : MonoBehaviour
    {
        public const int SortingOrder = 500;

        /// <summary>The overlay on screen, or null.</summary>
        public static SimulatedAdOverlay Current { get; private set; }

        /// <summary>The overlay's button (Skip, Collect, or Close on a notice).</summary>
        public Button ActionButton { get; private set; }

        private TaskCompletionSource<AdShowResult> done;
        private AdFormat format;
        private bool notice;
        private float duration, skipAfter, elapsed;
        private Text countdown, actionLabel;
        private Image progress;

        private static readonly Color Backdrop = new Color(0.02f, 0.03f, 0.08f, 0.97f);
        private static readonly Color Card = new Color32(0x22, 0x2F, 0x57, 0xFF);

        /// <summary>
        /// Shows a fake ad; completes with Completed when its time ran out (rewarded when the format is), Skipped when
        /// the player closed it before (a rewarded ad then gives nothing, as a real one).
        /// </summary>
        public static Task<AdShowResult> aShowAd(AdFormat adFormat, string placement, float seconds, float skippableAfter)
        {
            SimulatedAdOverlay overlay = Create(false);
            overlay.format = adFormat;
            overlay.duration = Mathf.Max(1f, seconds);
            overlay.skipAfter = Mathf.Clamp(skippableAfter, 0f, overlay.duration);
            string kind = Strings.Get(adFormat == AdFormat.Rewarded ? "ads.simulated.rewarded" : "ads.simulated.interstitial");
            overlay.Build(Strings.Get("ads.simulated.title"), Strings.Format("ads.simulated.body", kind, placement ?? "-"));
            return overlay.done.Task;
        }

        /// <summary>Shows a notice with a Close button (the stand-in of a consent form).</summary>
        public static Task<AdShowResult> aShowNotice(string title, string body)
        {
            SimulatedAdOverlay overlay = Create(true);
            overlay.Build(title, body);
            return overlay.done.Task;
        }

        private static SimulatedAdOverlay Create(bool isNotice)
        {
            var go = new GameObject("Simulated ad", typeof(RectTransform));
            DontDestroyOnLoad(go);
            var overlay = go.AddComponent<SimulatedAdOverlay>();
            overlay.notice = isNotice;
            overlay.done = new TaskCompletionSource<AdShowResult>();
            Current = overlay;
            return overlay;
        }

        private void Build(string title, string body)
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(UiKit.RefWidth, UiKit.RefHeight);
            scaler.screenMatchMode = UiKit.ScreenMatch;
            gameObject.AddComponent<GraphicRaycaster>();

            UiKit.FullScreen(transform, "Backdrop", Backdrop, true);

            RectTransform card = UiKit.Rect("Card", transform);
            UiKit.Place(card, UiKit.Center, new Vector2(0f, 60f), new Vector2(900f, 760f));
            Image cardBg = UiKit.Rounded(card, "Background", Card, 56f);
            UiKit.Stretch(cardBg.rectTransform);

            Text badge = UiKit.Label(card, "Badge", 34, UiKit.Saffron, TextAnchor.MiddleCenter, false);
            UiKit.Place(badge.rectTransform, UiKit.TopCenter, new Vector2(0f, -70f), new Vector2(820f, 60f));
            badge.text = Strings.Get(notice ? "ads.privacy.badge" : "ads.simulated.badge");

            Text titleText = UiKit.Label(card, "Title", 64, UiKit.Light, TextAnchor.MiddleCenter, true, true);
            titleText.resizeTextForBestFit = true;
            titleText.resizeTextMinSize = 36;
            titleText.resizeTextMaxSize = 64;
            UiKit.Place(titleText.rectTransform, UiKit.TopCenter, new Vector2(0f, -170f), new Vector2(820f, 110f));
            titleText.text = title;

            Text bodyText = UiKit.Paragraph(card, "Body", 40, UiKit.WithAlpha(UiKit.Light, 0.88f), TextAnchor.MiddleCenter, 780f);
            bodyText.resizeTextForBestFit = true;
            bodyText.resizeTextMinSize = 26;
            bodyText.resizeTextMaxSize = 40;
            UiKit.Place(bodyText.rectTransform, UiKit.Center, new Vector2(0f, 60f), new Vector2(780f, 260f));
            bodyText.text = body;

            countdown = UiKit.Label(card, "Countdown", 44, UiKit.Light, TextAnchor.MiddleCenter, false);
            UiKit.Place(countdown.rectTransform, UiKit.BottomCenter, new Vector2(0f, 270f), new Vector2(780f, 60f));
            countdown.enabled = !notice;

            Image track = UiKit.Rounded(card, "Track", UiKit.WithAlpha(UiKit.Navy, 0.8f), 8f);
            UiKit.Place(track.rectTransform, UiKit.BottomCenter, new Vector2(0f, 222f), new Vector2(700f, 16f));
            track.enabled = !notice;
            progress = UiKit.Rounded(track.transform, "Fill", UiKit.Saffron, 8f);
            progress.rectTransform.anchorMin = new Vector2(0f, 0f);
            progress.rectTransform.anchorMax = new Vector2(0f, 1f);
            progress.rectTransform.pivot = new Vector2(0f, 0.5f);
            progress.rectTransform.offsetMin = progress.rectTransform.offsetMax = Vector2.zero;
            progress.enabled = !notice;

            ActionButton = UiKit.Btn(card, "Action", new Vector2(520f, 120f), Palette.ColorOf(0), 60f, 48, UiKit.Light, OnAction, out actionLabel);
            UiKit.Place((RectTransform)ActionButton.transform, UiKit.BottomCenter, new Vector2(0f, 100f), new Vector2(520f, 120f));
            Refresh();
        }

        private void Update()
        {
            if (done == null || done.Task.IsCompleted) return;
            elapsed += Time.unscaledDeltaTime;
            Refresh();
        }

        private bool Finished => notice || elapsed >= duration;

        private void Refresh()
        {
            if (actionLabel == null) return;
            if (notice)
            {
                actionLabel.text = Strings.Get("ads.close");
                return;
            }
            float left = Mathf.Max(0f, duration - elapsed);
            countdown.text = Strings.Format("ads.simulated.countdown", Mathf.CeilToInt(left));
            ((RectTransform)progress.transform).sizeDelta = new Vector2(700f * Mathf.Clamp01(elapsed / duration), 0f);
            bool canAct = Finished || elapsed >= skipAfter;
            ActionButton.interactable = canAct;
            actionLabel.color = UiKit.WithAlpha(UiKit.Light, canAct ? 1f : 0.45f);
            actionLabel.text = Strings.Get(Finished ? (format == AdFormat.Rewarded ? "ads.simulated.collect" : "ads.close") : "ads.simulated.skip");
        }

        private void OnAction()
        {
            if (done == null || done.Task.IsCompleted) return;
            if (!notice && !Finished && elapsed < skipAfter) return;
            bool finished = Finished;
            Complete(new AdShowResult
            {
                Outcome = finished ? AdOutcome.Completed : AdOutcome.Skipped,
                Rewarded = finished && !notice && format == AdFormat.Rewarded,
            });
        }

        private void Complete(AdShowResult result)
        {
            TaskCompletionSource<AdShowResult> source = done;
            done = null;
            if (Current == this) Current = null;
            Destroy(gameObject);
            source?.TrySetResult(result);
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
            TaskCompletionSource<AdShowResult> source = done;
            done = null;
            source?.TrySetResult(AdShowResult.Of(AdOutcome.Skipped));
        }
    }
}
