// Bonus level, rule v2.15 (docs/BONUS_LEVELS_V3.md section 5): the screen part of the treasure maze, built by
// TreasureMazeDriver on its own overlay canvas (sorting order 13, over the bonus HUD's 12) under the level's host, so it
// goes with the session. Nothing here takes input (no raycast target, the canvas group blocks nothing).
// - The golden compass: a gold needle (TreasureCompassArrow) circling the pawn at CompassRadius, pointing at the chest,
//   with the straight distance under it ("34 m"); it beats faster as the chest gets near and fades out in the room
//   (CompassHideDistance), during the opening shot, the pause and once the chest is open.
// - The opening sequence (TreasureChestPayout's timing): "TRÉSOR !" pops over the chest at the touch; BurstCoins gold
//   coins burst out of the chest and fly to the HUD's coin counter (each lands at LandingTime, when the counter has been
//   paid for it); "+50" pops big over the chest; then "+N RAPIDITÉ" counts the time bonus up, coin by coin, as it is paid.
using System;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    public sealed class TreasureMazeFx
    {
        public const int SortingOrder = 13;
        /// <summary>The needle circles the pawn this far from it (reference pixels), its size, and the distance label below it.</summary>
        public const float CompassRadius = 175f, NeedleSize = 96f, DistanceOffset = 78f;
        /// <summary>The compass fades out when the chest is closer than this (u): the pawn is in the room, the chest in view.</summary>
        public const float CompassHideDistance = 7.5f;
        public const float CompassFadeSeconds = 0.25f;
        /// <summary>Size of a flying coin (reference pixels) at its launch and on landing.</summary>
        public const float CoinStartSize = 96f, CoinEndSize = 60f;
        public static readonly Color BonusColor = new Color32(0x8F, 0xE3, 0xFF, 0xFF);

        private readonly Canvas canvas;
        private readonly RectTransform canvasRect, safe;
        private readonly RectTransform compass, needle;
        private readonly CanvasGroup compassGroup;
        private readonly Text distance;
        private readonly Text title, plus, bonus;
        private readonly RectTransform[] coins = new RectTransform[TreasureChestPayout.BurstCoins];
        private readonly Vector2[] coinBend = new Vector2[TreasureChestPayout.BurstCoins];
        private float compassAlpha, clock;
        private int distanceShown = -1, bonusShown = -1;

        public TreasureMazeFx(Transform parent)
        {
            canvas = UiKit.CreateCanvas(parent, "TreasureMazeFx", SortingOrder, out CanvasGroup group, out safe);
            group.blocksRaycasts = false;
            group.interactable = false;
            canvasRect = (RectTransform)canvas.transform;

            // Compass: needle and distance, placed every frame around the pawn.
            compass = UiKit.Rect("Compass", safe);
            compass.anchorMin = compass.anchorMax = UiKit.Center;
            compass.sizeDelta = Vector2.zero;
            compassGroup = compass.gameObject.AddComponent<CanvasGroup>();
            compassGroup.alpha = 0f;
            compassGroup.blocksRaycasts = false;
            needle = UiKit.Rect("Needle", compass);
            UiKit.Place(needle, UiKit.Center, Vector2.zero, new Vector2(NeedleSize, NeedleSize));
            var arrow = needle.gameObject.AddComponent<TreasureCompassArrow>();
            arrow.raycastTarget = false;
            distance = UiKit.Label(compass, "Distance", 40, UiKit.Saffron, TextAnchor.MiddleCenter, true, true);
            UiKit.AddOutline(distance.gameObject, 3f, 0.9f);
            UiKit.Place(distance.rectTransform, UiKit.Center, Vector2.zero, new Vector2(220f, 60f));

            // Sequence texts.
            title = UiKit.Label(safe, "TreasureTitle", 104, UiKit.Saffron, TextAnchor.MiddleCenter, true, true);
            UiKit.AddOutline(title.gameObject, 5f, 0.95f);
            UiKit.Place(title.rectTransform, UiKit.Center, Vector2.zero, new Vector2(1000f, 140f));
            plus = UiKit.Label(safe, "Plus50", 190, UiKit.Saffron, TextAnchor.MiddleCenter, true, true);
            UiKit.AddOutline(plus.gameObject, 7f, 0.95f);
            UiKit.Place(plus.rectTransform, UiKit.Center, Vector2.zero, new Vector2(900f, 230f));
            bonus = UiKit.Label(safe, "TimeBonus", 66, BonusColor, TextAnchor.MiddleCenter, true, true);
            UiKit.AddOutline(bonus.gameObject, 4f, 0.95f);
            UiKit.Place(bonus.rectTransform, UiKit.Center, Vector2.zero, new Vector2(1000f, 100f));
            SetAlpha(title, 0f);
            SetAlpha(plus, 0f);
            SetAlpha(bonus, 0f);

            // The flying coins (the drawn gold coin of the currency).
            var rng = new System.Random(77);
            for (int k = 0; k < coins.Length; k++)
            {
                Image img = UiKit.Img(safe, "FlyingCoin" + k, CoinView.FlatCoinSprite, Color.white);
                coins[k] = img.rectTransform;
                UiKit.Place(coins[k], UiKit.Center, Vector2.zero, new Vector2(CoinStartSize, CoinStartSize));
                img.gameObject.SetActive(false);
                float side = (float)(rng.NextDouble() * 2.0 - 1.0);
                coinBend[k] = new Vector2(side * 420f, 380f + (float)rng.NextDouble() * 360f);
            }
        }

        /// <summary>The overlay canvas (tests switch it to ScreenSpaceCamera to render it into a picture).</summary>
        public Canvas Canvas => canvas;

        /// <summary>Compass alpha (0 hidden, 1 shown), the distance text, the texts of the sequence: for tests and probes.</summary>
        public float CompassAlpha => compassAlpha;
        public string DistanceText => distance.text;
        public float NeedleAngle => needle.localEulerAngles.z;
        public string TitleText => title.text;
        public string PlusText => plus.text;
        public string BonusText => bonus.text;
        public float PlusAlpha => plus.color.a;
        public float BonusAlpha => bonus.color.a;

        /// <summary>Flying coins on screen this frame.</summary>
        public int CoinsInFlight
        {
            get
            {
                int n = 0;
                foreach (RectTransform c in coins) n += c.gameObject.activeSelf ? 1 : 0;
                return n;
            }
        }

        public void Relabel()
        {
            title.text = Strings.Get("bonus.maze.found");
            plus.text = Strings.Format("bonus.maze.chest", TreasureChestPayout.ChestCoins);
            distanceShown = -1;
            bonusShown = -1;
        }

        /// <summary>
        /// One frame. compassWanted: the level shows the compass now (not in the opening shot, not paused, chest closed,
        /// level running). head and chestPos in world units; sequence: unscaled seconds since the opening (negative while
        /// closed); payout: the chest's payout (for the time bonus counted).
        /// </summary>
        public void Tick(float dt, Camera cam, bool compassWanted, Vector2 head, Vector2 chestPos, float sequence, TreasureChestPayout payout)
        {
            if (canvas == null) return;
            clock += Mathf.Max(0f, dt);
            if (title.text.Length <= 1) Relabel();
            float dist = Vector2.Distance(head, chestPos);
            float hide = Mathf.Clamp01((dist - CompassHideDistance) / 2f);
            float target = compassWanted && cam != null ? hide : 0f;
            compassAlpha = Mathf.MoveTowards(compassAlpha, target, dt / CompassFadeSeconds);
            compassGroup.alpha = compassAlpha;
            if (compassAlpha > 0.001f && cam != null)
            {
                Vector2 pawn = WorldToLocal(cam, head);
                Vector2 dir = dist > 1e-3f ? (chestPos - head) / dist : Vector2.up;
                // It beats faster as the chest gets near (about 1 Hz far away, 2.6 Hz close).
                float near = Mathf.Clamp01(1f - dist / 60f);
                float beat = 0.5f + 0.5f * Mathf.Sin(clock * Mathf.PI * 2f * (1f + 1.6f * near));
                needle.anchoredPosition = pawn + dir * CompassRadius;
                needle.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
                float s = 1f + 0.12f * beat * beat;
                needle.localScale = new Vector3(s, s, 1f);
                distance.rectTransform.anchoredPosition = needle.anchoredPosition + new Vector2(0f, -DistanceOffset);
                int meters = Mathf.Max(1, Mathf.RoundToInt(dist));
                if (meters != distanceShown)
                {
                    distanceShown = meters;
                    distance.text = Strings.Format("bonus.maze.distance", meters);
                }
            }

            if (sequence < 0f || payout == null || !payout.Opened)
            {
                SetAlpha(title, 0f);
                SetAlpha(plus, 0f);
                SetAlpha(bonus, 0f);
                foreach (RectTransform c in coins)
                {
                    if (c.gameObject.activeSelf) c.gameObject.SetActive(false);
                }
                return;
            }
            Vector2 chestLocal = cam != null ? WorldToLocal(cam, chestPos) : Vector2.zero;
            float end = (float)payout.SequenceSeconds;
            float fadeOut = Mathf.Clamp01((end - sequence) / 0.35f);

            // "TRÉSOR !" at the touch, high over the chest.
            float tt = sequence;
            SetAlpha(title, Mathf.Clamp01(tt / 0.08f) * Mathf.Clamp01((1.9f - tt) / 0.3f));
            title.rectTransform.anchoredPosition = chestLocal + new Vector2(0f, 330f + 30f * Mathf.Clamp01(tt / 1.5f));
            Pop(title.rectTransform, tt, 1.3f);

            // "+50" over the chest.
            float pt = sequence - (float)TreasureChestPayout.PopAt;
            SetAlpha(plus, pt < 0f ? 0f : Mathf.Clamp01(pt / 0.06f) * fadeOut);
            plus.rectTransform.anchoredPosition = chestLocal + new Vector2(0f, 190f + 40f * Mathf.Clamp01((sequence - (float)TreasureChestPayout.CountStart) / 0.3f));
            Pop(plus.rectTransform, pt, 1.45f);

            // "+N RAPIDITÉ" counted up under it.
            float ct = sequence - (float)TreasureChestPayout.CountStart;
            int counted = payout.BonusDueAt(sequence);
            bool showBonus = ct >= 0f && payout.TimeBonus > 0;
            SetAlpha(bonus, showBonus ? Mathf.Clamp01(ct / 0.1f) * fadeOut : 0f);
            bonus.rectTransform.anchoredPosition = chestLocal + new Vector2(0f, 60f);
            if (showBonus && counted != bonusShown)
            {
                bonusShown = counted;
                bonus.text = Strings.Format("bonus.maze.time_bonus", counted);
                bonus.rectTransform.localScale = new Vector3(1.12f, 1.12f, 1f);
            }
            else
            {
                float k = Mathf.MoveTowards(bonus.rectTransform.localScale.x, 1f, dt * 1.5f);
                bonus.rectTransform.localScale = new Vector3(k, k, 1f);
            }

            // The flying coins: out of the chest, up, then to the counter.
            Vector2 counter = CounterLocal(chestLocal);
            Vector2 mouth = chestLocal + new Vector2(0f, 40f);
            for (int i = 0; i < coins.Length; i++)
            {
                float launch = (float)TreasureChestPayout.LaunchTime(i);
                float u = (sequence - launch) / (float)TreasureChestPayout.FlightSeconds;
                bool flying = u >= 0f && u < 1f;
                RectTransform c = coins[i];
                if (c.gameObject.activeSelf != flying) c.gameObject.SetActive(flying);
                if (!flying) continue;
                Vector2 ctrl = mouth + coinBend[i];
                float a = 1f - u;
                Vector2 p = a * a * mouth + 2f * a * u * ctrl + u * u * counter;
                c.anchoredPosition = p;
                float size = Mathf.Lerp(CoinStartSize, CoinEndSize, u);
                float flip = Mathf.Abs(Mathf.Cos((sequence - launch) * 9f + i));
                c.sizeDelta = new Vector2(size * Mathf.Max(0.25f, flip), size);
            }
        }

        public void Destroy()
        {
            if (canvas != null) UnityEngine.Object.Destroy(canvas.gameObject);
        }

        // ------------------------------------------------------------------------------------------------------------

        /// <summary>A world point in the canvas's safe-area space (centre anchored).</summary>
        private Vector2 WorldToLocal(Camera cam, Vector2 world)
        {
            Vector3 screen = cam.WorldToScreenPoint(new Vector3(world.x, world.y, 0f));
            RectTransformUtility.ScreenPointToLocalPointInRectangle(safe, new Vector2(screen.x, screen.y), UiCamera, out Vector2 local);
            return local - safe.rect.center;
        }

        /// <summary>The camera of the canvas for the screen to canvas conversions (null for an overlay canvas).</summary>
        private Camera UiCamera => canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;

        /// <summary>The HUD's coin counter in the canvas's safe-area space; above the chest when there is no HUD.</summary>
        private Vector2 CounterLocal(Vector2 fallbackFrom)
        {
            BonusLevelHud hud = BonusLevelHud.Current;
            RectTransform counter = hud != null ? hud.CounterRect : null;
            if (counter == null || !counter.gameObject.activeInHierarchy) return fallbackFrom + new Vector2(0f, 900f);
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(null, counter.TransformPoint(new Vector3(counter.rect.xMin + BonusLevelHud.ChipIconSize * 0.5f + 22f, counter.rect.center.y, 0f)));
            RectTransformUtility.ScreenPointToLocalPointInRectangle(safe, screen, UiCamera, out Vector2 local);
            return local - safe.rect.center;
        }

        /// <summary>A pop: from 0 to overshoot then back to 1 in about 0.35 s after t = 0.</summary>
        private static void Pop(RectTransform rt, float t, float overshoot)
        {
            float s;
            if (t <= 0f) s = 0.01f;
            else if (t < 0.16f) s = Mathf.Lerp(0.2f, overshoot, t / 0.16f);
            else if (t < 0.36f) s = Mathf.Lerp(overshoot, 1f, (t - 0.16f) / 0.2f);
            else s = 1f;
            rt.localScale = new Vector3(s, s, 1f);
        }

        private static void SetAlpha(Text t, float a)
        {
            Color c = t.color;
            if (Mathf.Abs(c.a - a) < 1e-4f) return;
            c.a = Mathf.Clamp01(a);
            t.color = c;
        }
    }
}
