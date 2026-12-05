// Rule v2.15 (docs/BONUS_LEVELS_V3.md section 6): the runtime of the bonus level CASSE-TIRELIRES / PIGGY SMASH, attached by
// GameDirector through BonusLevelView.Attach on the level's host object (destroyed with the session).
// - Bursts: every Eliminated event of a piggy bank (a cut of its trail by the human: EliminationCause.TrailCut, or its nest
//   enclosed: DomainLost) is paid once through PiggyPayout into GameSession.AddBonusExtraCoins (coins, combo extra,
//   jackpot); the coins fly from the burst to the HUD counter (BonusLevelHud.ExtraCoinsInFlight holds them back until each
//   one lands, so the counter steps and pops at the landing, with the coin chime at a rising pitch); "+N" pops at the
//   burst; a streak of bursts within PiggyPayout.ComboWindow shows a combo banner ("DOUBLE !", "TRIPLE !"...).
// - The last burst: the jackpot (its coins fly from the screen centre), "JACKPOT !", a fountain of coins, the win jingle,
//   and GameDirector.EndBonusLevel(JackpotBeatSeconds): the results come after the celebration.
// - Finding the piggy banks: a gold arrow at the screen edge toward every piggy bank off screen, the nearest one bigger
//   and pulsing; the name of each piggy bank on screen above it; "Tirelires : 6/8" under the coin counter.
// - The look: PiggyPaint (the human's paint and the gold nests over the bonus ground) and PiggyMarkers (the gold trails,
//   the piggy bank bodies, the gold dust of a burst).
// The overlay canvas never catches input (no raycaster, CanvasGroup blocks nothing) and shows only while the level plays.
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    public sealed class PiggyLevelDriver : MonoBehaviour
    {
        /// <summary>Unscaled seconds of celebration between the last burst and the results.</summary>
        public const float JackpotBeatSeconds = 2.6f;

        /// <summary>Canvas order of the overlay: over the bonus level HUD (12), under the tutorial (15).</summary>
        public const int SortingOrder = 13;

        /// <summary>Flight of a coin to the counter: seconds (shortest, longest), delay between two coins of a burst, size.</summary>
        public const float FlightMin = 0.55f, FlightMax = 0.8f, FlightStagger = 0.035f, CoinSize = 62f;

        /// <summary>Edge arrows: inset from the screen edge, size of the nearest and of the others (canvas units).</summary>
        public const float ArrowInset = 64f, ArrowNear = 92f, ArrowFar = 56f;

        private struct Flight
        {
            public RectTransform Rect;
            public Vector2 From, Via;
            public float Start, Duration;
            public int Value;
            public int Burst;
        }

        private GameSession session;
        private BonusPiggyField field;
        private PiggyPayout payout;
        private PiggyPaint paint;
        private PiggyMarkers markers;
        private bool ended;

        private Canvas canvas;
        private RectTransform root, safe;
        private readonly List<Flight> flights = new List<Flight>();
        private readonly Stack<RectTransform> coinPool = new Stack<RectTransform>();
        private readonly List<(Text text, float start, Vector2 pos)> pops = new List<(Text, float, Vector2)>();
        private Text comboText, jackpotText, jackpotSub, leftLabel;
        private float comboStart = -100f, jackpotStart = -100f;
        private Image[] arrows;
        private Text[] names;
        private int burstSerial;
        private int shownLeft = -1;
        private readonly Dictionary<int, int> landedPerBurst = new Dictionary<int, int>();

        /// <summary>The payout of the level (tests, probes).</summary>
        public PiggyPayout Payout => payout;

        /// <summary>The paint layer (null without the bonus ground) and the markers (tests).</summary>
        public PiggyPaint Paint => paint;
        public PiggyMarkers Markers => markers;

        /// <summary>Coins still flying to the counter (tests).</summary>
        public int CoinsFlying => flights.Count;

        /// <summary>The live driver (null outside a piggy bank level).</summary>
        public static PiggyLevelDriver Current { get; private set; }

        /// <summary>BonusLevelView.Attach of the piggy bank level.</summary>
        public static void Attach(GameSession s, GameObject host)
        {
            if (s == null || host == null) return;
            var d = host.AddComponent<PiggyLevelDriver>();
            d.Bind(s, host);
        }

        private void Bind(GameSession s, GameObject host)
        {
            session = s;
            Current = this;
            field = BonusPiggyField.Generate(s.Sim.Config.Seed);
            payout = new PiggyPayout(s.Sim.Players.Count, BonusPiggyField.PiggyCount);
            BonusLevelHud.ExtraCoinsInFlight = 0;
            try { paint = PiggyPaint.Create(host, s); }
            catch (Exception e) { Debug.LogError("[PainterIO] PiggyPaint: " + e); }
            try { markers = PiggyMarkers.Create(host, s); }
            catch (Exception e) { Debug.LogError("[PainterIO] PiggyMarkers: " + e); }
            try { BuildUi(host.transform); }
            catch (Exception e) { Debug.LogError("[PainterIO] PiggyLevelDriver UI: " + e); }
            s.EventRaised += OnSimEvent;
        }

        private void OnDestroy()
        {
            if (session != null) session.EventRaised -= OnSimEvent;
            if (Current == this) Current = null;
            BonusLevelHud.ExtraCoinsInFlight = 0;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Events.

        private void OnSimEvent(SimEvent e)
        {
            if (e == null || e.Type != SimEventType.Eliminated || session == null) return;
            if (!BonusPiggyField.IsPiggy(e.Player) || e.Player >= session.Sim.Players.Count) return;
            if (!payout.TryBurst(e.Player, e.Time, out PiggyPayout.Burst burst)) return;
            session.AddBonusExtraCoins(burst.Total);
            OnBurst(burst, e);
        }

        private void OnBurst(PiggyPayout.Burst burst, SimEvent e)
        {
            burstSerial++;
            Vector2 at = markers != null && markers.LastHead(burst.Piggy, out Vector2 head) ? head : ToVector(e.Point);
            Vector2 nest = ToVector(field.Nests[burst.Piggy - 1]);
            try
            {
                if (markers != null) markers.Burst(burst.Piggy, at, nest, markers.LastPath(burst.Piggy));
            }
            catch (Exception ex) { Debug.LogError("[PainterIO] PiggyMarkers.Burst: " + ex); }

            Vector2 screen = WorldToScreen(at);
            int paid = burst.Coins + burst.ComboExtra;
            BonusLevelHud.ExtraCoinsInFlight += burst.Total;
            LaunchCoins(screen, paid, Mathf.Min(paid, burst.Coins + 2));
            Pop(screen, Strings.Format("bonus.piggy.gain", paid), burst.Streak > 1 ? 1.25f : 1f);
            Haptics.Pulse(Haptics.CutDealtMs * 2);
            if (burst.Streak >= 2) ShowCombo(burst.Streak);

            if (burst.Jackpot)
            {
                Vector2 centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
                LaunchCoins(centre, burst.JackpotCoins, burst.JackpotCoins);
                ShowJackpot();
                int h = session.HumanIndex;
                if (markers != null && h >= 0) markers.Jackpot(session.RenderPos(h));
                Sfx.PlayBonusCue(SfxId.WinJingle, -1f, 1f);
                Haptics.Pulse(80);
                if (!ended)
                {
                    ended = true;
                    GameDirector d = GameDirector.Instance;
                    if (d != null && d.Session == session) d.EndBonusLevel(JackpotBeatSeconds, true);
                }
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Overlay.

        private void BuildUi(Transform parent)
        {
            canvas = UiKit.CreateCanvas(parent, "Piggy level overlay", SortingOrder, out CanvasGroup group, out safe);
            group.blocksRaycasts = false;
            group.interactable = false;
            GraphicRaycaster raycaster = canvas.GetComponent<GraphicRaycaster>();
            if (raycaster != null) Destroy(raycaster);
            root = (RectTransform)canvas.transform;

            leftLabel = UiKit.Label(safe, "Piggy banks left", 34, UiKit.Light, TextAnchor.MiddleCenter);
            UiKit.AddOutline(leftLabel.gameObject, 2.5f, 0.85f);
            UiKit.Place(leftLabel.rectTransform, UiKit.TopCenter, new Vector2(0f, -(BonusLevelHud.CounterY + 84f)), new Vector2(600f, 50f));

            comboText = UiKit.Label(safe, "Combo", 96, new Color(1f, 0.86f, 0.3f), TextAnchor.MiddleCenter, true, true);
            UiKit.AddOutline(comboText.gameObject, 4f, 0.9f);
            UiKit.Place(comboText.rectTransform, UiKit.Center, new Vector2(0f, 330f), new Vector2(1000f, 140f));
            comboText.gameObject.SetActive(false);

            jackpotText = UiKit.Label(safe, "Jackpot", 150, new Color(1f, 0.84f, 0.22f), TextAnchor.MiddleCenter, true, true);
            UiKit.AddOutline(jackpotText.gameObject, 6f, 0.95f);
            UiKit.Place(jackpotText.rectTransform, UiKit.Center, new Vector2(0f, 120f), new Vector2(1060f, 200f));
            jackpotSub = UiKit.Label(safe, "Jackpot line", 46, UiKit.Light, TextAnchor.MiddleCenter);
            UiKit.AddOutline(jackpotSub.gameObject, 3f, 0.9f);
            UiKit.Place(jackpotSub.rectTransform, UiKit.Center, new Vector2(0f, -10f), new Vector2(1040f, 80f));
            jackpotText.gameObject.SetActive(false);
            jackpotSub.gameObject.SetActive(false);

            int n = session.Sim.Players.Count;
            arrows = new Image[n];
            names = new Text[n];
            Color gold = PiggyLevel.PiggyColor();
            for (int i = 1; i < n; i++)
            {
                if (!BonusPiggyField.IsPiggy(i)) continue;
                Image arrow = UiKit.Img(root, "Arrow " + i, UiKit.TriangleSprite, gold);
                UiKit.AddOutline(arrow.gameObject, 3f, 0.8f);
                arrow.rectTransform.anchorMin = arrow.rectTransform.anchorMax = Vector2.zero;
                arrow.rectTransform.sizeDelta = new Vector2(ArrowFar, ArrowFar);
                arrow.gameObject.SetActive(false);
                arrows[i] = arrow;
                Text label = UiKit.Label(root, "Name " + i, 30, gold, TextAnchor.MiddleCenter, false);
                UiKit.AddOutline(label.gameObject, 2.5f, 0.9f);
                label.rectTransform.anchorMin = label.rectTransform.anchorMax = Vector2.zero;
                label.rectTransform.sizeDelta = new Vector2(320f, 44f);
                label.text = session.Sim.Players[i].Name ?? PiggyLevel.NameOf(i);
                label.gameObject.SetActive(false);
                names[i] = label;
            }
        }

        private void LateUpdate()
        {
            if (canvas == null || session == null) return;
            try
            {
                GameDirector d = GameDirector.Instance;
                bool show = !session.IsClosed && (d == null || (d.Session == session && d.State == GameState.Playing));
                if (canvas.enabled != show) canvas.enabled = show;
                float now = Time.unscaledTime;
                StepFlights(now);
                if (!show) return;
                StepPops(now);
                StepBanners(now);
                StepGuides(now);
                if (payout.Left != shownLeft)
                {
                    shownLeft = payout.Left;
                    leftLabel.text = Strings.Format("bonus.piggy.left", payout.Left, payout.PiggyCount);
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] PiggyLevelDriver failed: " + e);
                enabled = false;
            }
        }

        /// <summary>
        /// count coins (at least one) flying from a screen point to the counter, carrying 'value' coins between them (the
        /// HUD shows each coin's share when it lands).
        /// </summary>
        private void LaunchCoins(Vector2 screenFrom, int value, int count)
        {
            if (value <= 0) return;
            count = Mathf.Clamp(count, 1, value);
            float now = Time.unscaledTime;
            int left = value;
            for (int k = 0; k < count; k++)
            {
                int share = left / (count - k);
                left -= share;
                RectTransform coin = TakeCoin();
                Vector2 from = ScreenToCanvas(screenFrom);
                float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                Vector2 burstOut = from + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * UnityEngine.Random.Range(90f, 220f);
                flights.Add(new Flight
                {
                    Rect = coin,
                    From = from,
                    Via = burstOut,
                    Start = now + k * FlightStagger,
                    Duration = UnityEngine.Random.Range(FlightMin, FlightMax),
                    Value = share,
                    Burst = burstSerial,
                });
                coin.anchoredPosition = from;
                coin.localScale = Vector3.zero;
                coin.gameObject.SetActive(true);
            }
        }

        private void StepFlights(float now)
        {
            if (flights.Count == 0) return;
            Vector2 target = CounterCanvasPoint();
            for (int k = flights.Count - 1; k >= 0; k--)
            {
                Flight f = flights[k];
                float t = (now - f.Start) / f.Duration;
                if (t < 0f)
                {
                    f.Rect.localScale = Vector3.zero;
                    continue;
                }
                if (t >= 1f)
                {
                    Land(f);
                    flights.RemoveAt(k);
                    continue;
                }
                // Out to the side first, then along a curve into the counter, growing then shrinking a little.
                float e = t * t * (3f - 2f * t);
                Vector2 a = Vector2.Lerp(f.From, f.Via, e);
                Vector2 b = Vector2.Lerp(f.Via, target, e);
                f.Rect.anchoredPosition = Vector2.Lerp(a, b, e);
                float s = Mathf.Lerp(1.25f, 0.75f, t) * Mathf.Clamp01(t * 8f);
                f.Rect.localScale = new Vector3(s, s, 1f);
                f.Rect.localRotation = Quaternion.Euler(0f, 0f, 540f * t);
            }
        }

        private void Land(Flight f)
        {
            BonusLevelHud.ExtraCoinsInFlight = Math.Max(0, BonusLevelHud.ExtraCoinsInFlight - f.Value);
            landedPerBurst.TryGetValue(f.Burst, out int landed);
            landedPerBurst[f.Burst] = landed + 1;
            // The chime climbs with each coin of the same burst (SfxSynth.CoinStreakPitch: up the scale and back).
            Sfx.PlayBonusCue(SfxId.CoinChime, -3f, SfxSynth.CoinStreakPitch(landed));
            if (landed % 3 == 0) Haptics.Pulse(Haptics.CoinMs);
            f.Rect.gameObject.SetActive(false);
            coinPool.Push(f.Rect);
        }

        private RectTransform TakeCoin()
        {
            if (coinPool.Count > 0) return coinPool.Pop();
            Image img = UiKit.Img(root, "Flying coin", CoinView.FlatCoinSprite, Color.white);
            img.preserveAspect = true;
            RectTransform rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(CoinSize, CoinSize);
            return rt;
        }

        private void Pop(Vector2 screen, string text, float scale)
        {
            Text t = UiKit.Label(root, "Pop", Mathf.RoundToInt(78 * scale), new Color(1f, 0.9f, 0.35f), TextAnchor.MiddleCenter, true, true);
            UiKit.AddOutline(t.gameObject, 4f, 0.9f);
            t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            t.rectTransform.sizeDelta = new Vector2(400f, 120f);
            t.text = text;
            Vector2 pos = ScreenToCanvas(screen) + new Vector2(0f, 70f);
            t.rectTransform.anchoredPosition = pos;
            pops.Add((t, Time.unscaledTime, pos));
        }

        private void StepPops(float now)
        {
            for (int k = pops.Count - 1; k >= 0; k--)
            {
                (Text text, float start, Vector2 pos) = pops[k];
                float t = (now - start) / 0.95f;
                if (t >= 1f || text == null)
                {
                    if (text != null) Destroy(text.gameObject);
                    pops.RemoveAt(k);
                    continue;
                }
                float grow = t < 0.15f ? Mathf.Lerp(0.3f, 1.35f, t / 0.15f) : Mathf.Lerp(1.35f, 1f, Mathf.Clamp01((t - 0.15f) / 0.2f));
                text.rectTransform.localScale = new Vector3(grow, grow, 1f);
                text.rectTransform.anchoredPosition = pos + new Vector2(0f, 90f * t);
                Color c = text.color;
                c.a = 1f - Mathf.Clamp01((t - 0.6f) / 0.4f);
                text.color = c;
            }
        }

        private void ShowCombo(int streak)
        {
            string key = streak == 2 ? "bonus.piggy.combo2" : streak == 3 ? "bonus.piggy.combo3" : streak == 4 ? "bonus.piggy.combo4" : null;
            comboText.text = key != null ? Strings.Get(key) : Strings.Format("bonus.piggy.comboN", streak);
            comboText.gameObject.SetActive(true);
            comboStart = Time.unscaledTime;
            Sfx.PlayBonusCue(SfxId.RingChime, -2f, 1f + 0.08f * Mathf.Min(streak, 8));
        }

        private void ShowJackpot()
        {
            jackpotText.text = Strings.Get("bonus.piggy.jackpot") + " " + Strings.Format("bonus.piggy.gain", PiggyPayout.Jackpot);
            jackpotSub.text = Strings.Get("bonus.piggy.all");
            jackpotText.gameObject.SetActive(true);
            jackpotSub.gameObject.SetActive(true);
            jackpotStart = Time.unscaledTime;
            comboText.gameObject.SetActive(false);
        }

        private void StepBanners(float now)
        {
            if (comboText.gameObject.activeSelf)
            {
                float t = (now - comboStart) / 1.1f;
                if (t >= 1f) comboText.gameObject.SetActive(false);
                else
                {
                    float s = t < 0.12f ? Mathf.Lerp(0.4f, 1.3f, t / 0.12f) : Mathf.Lerp(1.3f, 1f, Mathf.Clamp01((t - 0.12f) / 0.25f));
                    comboText.rectTransform.localScale = new Vector3(s, s, 1f);
                    Color c = comboText.color;
                    c.a = 1f - Mathf.Clamp01((t - 0.7f) / 0.3f);
                    comboText.color = c;
                }
            }
            if (jackpotText.gameObject.activeSelf)
            {
                float t = now - jackpotStart;
                float s = t < 0.18f ? Mathf.Lerp(0.3f, 1.25f, t / 0.18f) : 1f + 0.06f * Mathf.Sin((t - 0.18f) * 9f) * Mathf.Exp(-(t - 0.18f) * 1.5f);
                jackpotText.rectTransform.localScale = new Vector3(s, s, 1f);
                jackpotSub.rectTransform.localScale = Vector3.one * Mathf.Clamp01(t * 4f);
            }
        }

        /// <summary>The edge arrows toward the piggy banks off screen and the names over the ones on screen.</summary>
        private void StepGuides(float now)
        {
            Camera cam = CameraRig.Current != null ? CameraRig.Current.Camera : Camera.main;
            Simulation sim = session.Sim;
            int h = session.HumanIndex;
            Vector2 me = h >= 0 ? session.RenderPos(h) : Vector2.zero;
            int nearest = -1;
            float best = float.PositiveInfinity;
            for (int i = 1; i < arrows.Length; i++)
            {
                if (arrows[i] == null || !sim.Players[i].Alive) continue;
                float d = (session.RenderPos(i) - me).sqrMagnitude;
                if (d < best)
                {
                    best = d;
                    nearest = i;
                }
            }
            Vector2 canvasSize = root.rect.size;
            float ppu = 1f;
            if (cam != null && cam.orthographicSize > 1e-3f) ppu = canvasSize.y / (2f * cam.orthographicSize);
            for (int i = 1; i < arrows.Length; i++)
            {
                if (arrows[i] == null) continue;
                bool alive = sim.Players[i].Alive && cam != null;
                Vector2 world = session.RenderPos(i);
                Vector2 p = alive ? ScreenToCanvas(cam.WorldToScreenPoint(new Vector3(world.x, world.y, 0f))) : Vector2.zero;
                Vector2 half = 0.5f * canvasSize;
                bool onScreen = alive && Mathf.Abs(p.x) < half.x - 20f && Mathf.Abs(p.y) < half.y - 20f;
                names[i].gameObject.SetActive(onScreen);
                if (onScreen)
                {
                    names[i].rectTransform.anchoredPosition = p + half + new Vector2(0f, 1.45f * ppu);
                }
                bool arrowOn = alive && !onScreen;
                arrows[i].gameObject.SetActive(arrowOn);
                if (!arrowOn) continue;
                // On the edge of the inset rectangle, along the ray from the screen centre.
                Vector2 dir = p.sqrMagnitude > 1e-4f ? p.normalized : Vector2.up;
                float hx = Mathf.Max(1f, half.x - ArrowInset), hy = Mathf.Max(1f, half.y - ArrowInset - 120f);
                float k = Mathf.Min(Mathf.Abs(dir.x) > 1e-5f ? hx / Mathf.Abs(dir.x) : float.MaxValue,
                                    Mathf.Abs(dir.y) > 1e-5f ? hy / Mathf.Abs(dir.y) : float.MaxValue);
                Vector2 edge = dir * k;
                bool near = i == nearest;
                float size = near ? ArrowNear * (1f + 0.12f * Mathf.Sin(now * 9f)) : ArrowFar;
                RectTransform rt = arrows[i].rectTransform;
                rt.sizeDelta = new Vector2(size, size);
                rt.anchoredPosition = edge + half;
                rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
                Color c = arrows[i].color;
                c.a = near ? 1f : 0.62f;
                arrows[i].color = c;
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Coordinates (the overlay canvas: its root rect is the whole screen, anchors at its centre).

        private Vector2 WorldToScreen(Vector2 world)
        {
            Camera cam = CameraRig.Current != null ? CameraRig.Current.Camera : Camera.main;
            if (cam == null) return new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            Vector3 s = cam.WorldToScreenPoint(new Vector3(world.x, world.y, 0f));
            return new Vector2(s.x, s.y);
        }

        private Vector2 ScreenToCanvas(Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, null, out Vector2 local);
            return local;
        }

        private Vector2 CounterCanvasPoint()
        {
            BonusLevelHud hud = BonusLevelHud.Current;
            RectTransform counter = hud != null ? hud.CounterRect : null;
            if (counter != null && counter.gameObject.activeInHierarchy)
            {
                Vector2 screen = RectTransformUtility.WorldToScreenPoint(null, counter.position);
                // The coin icon sits at the left of the chip.
                return ScreenToCanvas(screen) + new Vector2(-0.3f * BonusLevelHud.ChipSize.x, 0f);
            }
            Vector2 size = root.rect.size;
            return new Vector2(0f, 0.5f * size.y - BonusLevelHud.CounterY);
        }

        private static Vector2 ToVector(Vec2d v) => new Vector2((float)v.X, (float)v.Y);
    }
}
