// Admin option "Affichage du nombre d'images par seconde" / "Show frames per second" (SaveData.ShowFps, off by default; the
// third option row of the Admin page, PowersPanel). While it is on, a small label at the top left of the safe area shows the
// frames per second on every screen (menus, country screen, skill tree, rounds, results, pause, ads). A pure display
// preference: it is not a power, never part of a preset, of PowerSettings.ResetToDefaults, of ResolvedPowers or of any
// round fingerprint.
//
// How the value is measured (FpsMeter), and why:
// - The source is Time.unscaledDeltaTime, read directly here and NOT the dt UiRoot passes to Tick (that one is clamped to
//   0.1 s for the animations, so it would hide every hitch). Unscaled because the game changes Time.timeScale (pause, slow
//   motion): the scaled deltaTime would read 0 or a fraction of the real frame time. unscaledDeltaTime is the real time
//   between the starts of two consecutive frames as Unity measures it (on platforms with presentation timing it comes from
//   the display's frame pacing), so it is the frame time the player actually sees.
// - The shown number is an AVERAGE OVER A FIXED REAL-TIME WINDOW: whole frames are counted until their summed time reaches
//   WindowSeconds (0.5 s), then fps = frames / summed time. This is the exact definition of a frame rate (frames per
//   second of real time), i.e. the harmonic mean of the per-frame rates, so one slow frame weighs as much as the time it
//   took. No frame straddles two windows, so there is no edge bias. Rejected: 1 / deltaTime of the last frame (jitters
//   every frame with vsync and timer noise, unreadable), an exponential moving average or Time.smoothDeltaTime (lags
//   behind real changes and never settles on the true average after a hitch), averaging per-frame fps values (an
//   arithmetic mean of rates overstates the rate when frame times vary).
// - A second, smaller line shows the slowest frame of the same window as a rate ("min 41" = the longest frame took
//   1/41 s): the average hides stutter, this line shows it. It is refreshed with the average, so it stays readable.
// - A frame longer than SuspendSeconds (5 s) is the app coming back from the background or a debugger break, not a
//   rendered frame: it is dropped and the window restarts (the last value stays shown).
// - Caveat: Time.captureDeltaTime (not used by this game) would make unscaledDeltaTime report the capture step.
//
// Cost: the label changes at most twice a second and only when the shown integers change; the strings of each integer
// are cached per language (no allocation per frame). The counter has its own Screen Space Overlay canvas (FpsOrder, above
// every screen and the simulated ad), so its text rebuild never dirties another canvas. Nothing in it is a raycast target
// and its CanvasGroup never blocks raycasts: it can never take a touch or a click.
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    /// <summary>
    /// The frame rate accumulator of the counter: whole frames over a fixed real-time window (see the file header). Pure
    /// C#: tests feed it frame times.
    /// </summary>
    public sealed class FpsMeter
    {
        /// <summary>Real time covered by one measure (the label refreshes at this pace).</summary>
        public const double WindowSeconds = 0.5;
        /// <summary>A frame at least this long is a suspension (background, debugger), not a frame: it restarts the window.</summary>
        public const double SuspendSeconds = 5.0;
        /// <summary>Largest value shown.</summary>
        public const int MaxShown = 999;

        private int frames;
        private double elapsed, longest;

        /// <summary>Average frame rate of the last complete window, rounded; -1 before the first window closed.</summary>
        public int Fps { get; private set; } = -1;

        /// <summary>Rate of the longest frame of the last complete window (1 / its time), rounded; -1 before the first window.</summary>
        public int WorstFps { get; private set; } = -1;

        public bool HasValue => Fps >= 0;

        /// <summary>Forgets the open window and the last values.</summary>
        public void Reset()
        {
            frames = 0;
            elapsed = 0.0;
            longest = 0.0;
            Fps = -1;
            WorstFps = -1;
        }

        /// <summary>
        /// Adds one frame of the given real duration in seconds. Returns true when it closed a window (Fps and WorstFps
        /// changed then). Non-positive, NaN and infinite times are ignored.
        /// </summary>
        public bool AddFrame(double seconds)
        {
            if (!(seconds > 0.0) || double.IsInfinity(seconds)) return false;
            if (seconds >= SuspendSeconds)
            {
                frames = 0;
                elapsed = 0.0;
                longest = 0.0;
                return false;
            }
            frames++;
            elapsed += seconds;
            if (seconds > longest) longest = seconds;
            if (elapsed < WindowSeconds) return false;
            Fps = Rate(frames, elapsed);
            WorstFps = Rate(1, longest);
            frames = 0;
            elapsed = 0.0;
            longest = 0.0;
            return true;
        }

        /// <summary>frames / seconds rounded to the nearest integer and clamped to 0..MaxShown (0 for a non-positive time).</summary>
        public static int Rate(int frames, double seconds)
        {
            if (!(seconds > 0.0) || frames <= 0) return 0;
            double r = System.Math.Round(frames / seconds, System.MidpointRounding.AwayFromZero);
            return r >= MaxShown ? MaxShown : (int)r;
        }
    }

    /// <summary>The frames per second label (see the file header). Shown by UiRoot while SaveData.ShowFps is on.</summary>
    public sealed class FpsCounter : UiScreen
    {
        /// <summary>Distance from the top left corner of the safe area.</summary>
        public const float Margin = 10f;
        public const int MainFontSize = 32;
        public const int WorstFontSize = 22;
        public const float PadX = 14f;
        public const float Height = 78f;

        private readonly FpsMeter meter = new FpsMeter();
        private readonly RectTransform box;
        private readonly Text main, worst;
        // Cached texts of each integer in the language they were built in (cleared by Relabel).
        private readonly string[] mainCache = new string[FpsMeter.MaxShown + 1];
        private readonly string[] worstCache = new string[FpsMeter.MaxShown + 1];
        private string placeholderMain, placeholderWorst;
        private int shownFps = -2, shownWorst = -2;

        public FpsCounter(UiRoot root) : base(root, "Fps", UiRoot.FpsOrder)
        {
            Image bg = UiKit.Rounded(Safe, "Bg", UiKit.WithAlpha(UiKit.Navy, 0.6f), 18f);   // raycastTarget false
            box = bg.rectTransform;
            box.anchorMin = UiKit.TopLeft;
            box.anchorMax = UiKit.TopLeft;
            box.pivot = UiKit.TopLeft;
            box.anchoredPosition = new Vector2(Margin, -Margin);
            box.sizeDelta = new Vector2(150f, Height);

            main = UiKit.Label(box, "Fps", MainFontSize, UiKit.Light, TextAnchor.MiddleLeft);
            Line(main.rectTransform, 4f, 44f);
            worst = UiKit.Label(box, "Worst", WorstFontSize, UiKit.WithAlpha(UiKit.Light, 0.8f), TextAnchor.MiddleLeft);
            Line(worst.rectTransform, 44f, Height - 4f);
        }

        /// <summary>The meter (tests).</summary>
        internal FpsMeter Meter => meter;

        /// <summary>The main line, e.g. "60 FPS" (tests).</summary>
        internal string MainText => main.text;

        /// <summary>The slowest frame line, e.g. "min 41" (tests).</summary>
        internal string WorstText => worst.text;

        protected override bool BlocksRaycasts => false;

        protected override bool AcceptsInput => false;

        protected override void OnShow() => Restart();

        protected override void OnHide() => meter.Reset();

        public override void Relabel()
        {
            System.Array.Clear(mainCache, 0, mainCache.Length);
            System.Array.Clear(worstCache, 0, worstCache.Length);
            placeholderMain = Strings.Format("fps.value", "--");
            placeholderWorst = Strings.Format("fps.min", "--");
            shownFps = shownWorst = -2;
            ShowValues();
        }

        public override void Tick(float dt)
        {
            if (!Visible) return;
            // Unclamped and unscaled real frame time (the dt argument is clamped for animations).
            if (meter.AddFrame(Time.unscaledDeltaTime)) ShowValues();
        }

        private void Restart()
        {
            meter.Reset();
            shownFps = shownWorst = -2;
            ShowValues();
        }

        /// <summary>Writes the meter's values, touching the texts (and the layout) only when a shown integer changed.</summary>
        private void ShowValues()
        {
            if (placeholderMain == null) return;   // before the first Relabel
            int fps = meter.Fps, low = meter.WorstFps;
            if (fps == shownFps && low == shownWorst) return;
            shownFps = fps;
            shownWorst = low;
            main.text = fps < 0 ? placeholderMain : Cached(mainCache, fps, "fps.value");
            worst.text = low < 0 ? placeholderWorst : Cached(worstCache, low, "fps.min");
            float w = Mathf.Max(main.preferredWidth, worst.preferredWidth) + 2f * PadX;
            box.sizeDelta = new Vector2(Mathf.Ceil(w), Height);
        }

        private static string Cached(string[] cache, int value, string key)
        {
            int i = Mathf.Clamp(value, 0, FpsMeter.MaxShown);
            string s = cache[i];
            if (s == null)
            {
                s = Strings.Format(key, i.ToString(System.Globalization.CultureInfo.InvariantCulture));
                cache[i] = s;
            }
            return s;
        }

        /// <summary>Stretches a line across the box (PadX each side), between top and bottom distances below its top.</summary>
        private static void Line(RectTransform rt, float top, float bottom)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.offsetMin = new Vector2(PadX, -bottom);
            rt.offsetMax = new Vector2(-PadX, -top);
        }
    }
}
