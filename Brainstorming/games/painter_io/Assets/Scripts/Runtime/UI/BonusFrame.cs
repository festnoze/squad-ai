// Bonus level (docs/BONUS_LEVEL_PLAN.md, designer addition of 2026-12-02): the festive screen-edge frame that tells a bonus
// level apart from a normal round ("the edges a bit golden with glitter, a slot machine, a funfair"). Three layers, all
// generated in code, none of them ever catching input (raycastTarget off):
// - a warm gold glow along the four PHYSICAL screen edges (two sliced Images on a procedural edge-glow sprite: a wide soft
//   gold band and a narrow amber rim), fully transparent toward the centre, stronger in the corners, slowly breathing;
// - glitter: a pool of small four-point sparkles twinkling in the glow band at random places (staggered phases, scale,
//   rotation and alpha animated, a new place at every twinkle);
// - marquee bulbs in a row along the SAFE AREA edges (never under a notch or a rounded corner) that light in a slow chase,
//   alternating warm white and gold.
// Rule v2.7 (plan section 9): a coin is picked several times per second, so a pickup only gives a light, short brightening
// (Flash): the glow and the bulbs brighten a little and settle back in about a quarter of a second. Flashes add up to a
// capped level, so a fast run of pickups reads as a warm streak, never as a permanent burst.
// Cheap on a phone: the sprites are built once and cached, the frame lives in two nested canvases (its per-frame changes
// never rebatch the HUD widgets), and only CanvasRenderer colours / alphas and transforms change per frame (no texture
// upload, no layout rebuild; the bulbs are laid out again only when the safe area size changes). Animated with the
// unscaled frame time handed to Tick (alive at the ready gate), frozen and dimmed while the game is paused.
// Built by BonusLevelHud (lively) and BonusSummaryScreen (calm: slow chase, no flash).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    public sealed class BonusFrame
    {
        // ------------------------------------------------------------------------------------------------------------
        // Tuning (canvas units of the 1080 x 1920 reference canvas, seconds).

        /// <summary>Width of the wide gold glow band from the physical screen edge (its alpha falls off quickly inward).</summary>
        public const float GlowBand = 132f;
        /// <summary>Peak alpha of the wide gold glow at the very edge.</summary>
        public const float GlowAlpha = 0.5f;
        /// <summary>Width and peak alpha of the narrow amber rim drawn over the wide glow.</summary>
        public const float RimBand = 34f;
        public const float RimAlpha = 0.72f;
        /// <summary>Slow breathing of the glow: period and depth (share of the alpha).</summary>
        public const float BreathSeconds = 2.8f;
        public const float BreathDepth = 0.16f;
        /// <summary>Extra glow alpha (share) at a full flash.</summary>
        public const float FlashGlowBoost = 0.25f;

        /// <summary>Sparkles in the pool (calm frame: CalmSparkleCount).</summary>
        public const int SparkleCount = 26;
        public const int CalmSparkleCount = 16;
        /// <summary>Size range of a sparkle at its peak, and its life range (one twinkle).</summary>
        public const float SparkleMinSize = 22f;
        public const float SparkleMaxSize = 46f;
        public const float SparkleMinSeconds = 0.8f;
        public const float SparkleMaxSeconds = 2.0f;
        /// <summary>Sparkles appear between SparkleInset and SparkleDepth from the physical screen edge (biased to the edge).</summary>
        public const float SparkleInset = 8f;
        public const float SparkleDepth = 104f;

        /// <summary>Target distance between two bulbs along the safe edges, bulb sprite size (halo included), inset from the safe edge.</summary>
        public const float BulbSpacing = 72f;
        public const float BulbSize = 46f;
        public const float BulbInset = 22f;
        /// <summary>Every ChaseGroup-th bulb is lit; the lit pattern moves this many bulbs per second (lively and calm speeds).</summary>
        public const int ChaseGroup = 3;
        /// <summary>Bulbs lit behind the chase head (the last one fading): above 1 so the row reads as lights, not as rivets.</summary>
        public const float LitSpan = 1.7f;
        /// <summary>Extra scale of a fully lit bulb.</summary>
        public const float LitGrow = 0.3f;
        public const float ChaseStepsPerSecond = 3.2f;
        public const float CalmChaseStepsPerSecond = 1.6f;
        /// <summary>A pickup adds FlashStep to the flash level (capped at 1), which falls back to 0 in FlashSeconds.</summary>
        public const float FlashStep = 0.5f;
        public const float FlashSeconds = 0.25f;
        /// <summary>Lowest lit share of every bulb at a full flash.</summary>
        public const float FlashBulbLevel = 0.35f;
        /// <summary>Brightness of an unlit bulb (share of its lit colour) and its alpha.</summary>
        public const float UnlitLevel = 0.62f;
        public const float UnlitAlpha = 0.85f;

        /// <summary>Alpha multiplier of the whole frame while the game is paused (and the animation stops).</summary>
        public const float PausedDim = 0.45f;

        private static readonly Color GlowGold = new Color(1f, 0.80f, 0.30f, 1f);
        private static readonly Color RimAmber = new Color(1f, 0.60f, 0.10f, 1f);
        private static readonly Color BulbWarmWhite = new Color(1f, 0.96f, 0.82f, 1f);
        private static readonly Color BulbGold = new Color(1f, 0.74f, 0.16f, 1f);
        private static readonly Color SparkWhite = new Color(1f, 0.98f, 0.88f, 1f);
        private static readonly Color SparkGold = new Color(1f, 0.86f, 0.46f, 1f);

        private static Sprite glowSprite, sparkleSprite, bulbSprite;

        private readonly bool calm;
        private readonly RectTransform canvasRect, safe;
        private readonly Image glow, rim;
        private readonly Sparkle[] sparkles;
        private readonly List<Image> bulbs = new List<Image>();
        private int bulbsUsed;
        private Vector2 laidOutFor = new Vector2(-1f, -1f);
        private readonly System.Random random = new System.Random(20261202);
        private float clock, chase, flash;
        private bool shown = true;

        private sealed class Sparkle
        {
            public Image Image;
            public RectTransform Rect;
            public float Age, Life, Size, Spin;
            public Color Color;
        }

        /// <summary>
        /// Builds the frame on a screen: the glow and the sparkles under canvasRect (the full canvas, so they reach the
        /// physical edges), the bulbs under safe (the safe area). Both roots are moved first in their parent, so the screen's
        /// widgets built before or after draw over the frame.
        /// </summary>
        public BonusFrame(RectTransform canvasRect, RectTransform safe, bool calm)
        {
            this.canvasRect = canvasRect;
            this.safe = safe;
            this.calm = calm;

            Root = UiKit.Rect("BonusFrame", canvasRect);
            UiKit.Stretch(Root);
            AddNestedCanvas(Root.gameObject);
            Root.SetAsFirstSibling();

            glow = UiKit.Img(Root, "Glow", GlowSprite, Color.white);
            glow.type = Image.Type.Sliced;
            glow.fillCenter = false;
            glow.pixelsPerUnitMultiplier = GlowBorderPixels / GlowBand;
            UiKit.Stretch(glow.rectTransform);
            rim = UiKit.Img(Root, "Rim", GlowSprite, Color.white);
            rim.type = Image.Type.Sliced;
            rim.fillCenter = false;
            rim.pixelsPerUnitMultiplier = GlowBorderPixels / RimBand;
            UiKit.Stretch(rim.rectTransform);

            RectTransform sparkleRoot = UiKit.Rect("Sparkles", Root);
            UiKit.Stretch(sparkleRoot);
            int count = calm ? CalmSparkleCount : SparkleCount;
            sparkles = new Sparkle[count];
            for (int i = 0; i < count; i++)
            {
                Image img = UiKit.Img(sparkleRoot, "Sparkle" + i, SparkleSprite, Color.white);
                RectTransform rt = img.rectTransform;
                rt.anchorMin = rt.anchorMax = Vector2.zero;   // anchoredPosition in canvas units from the bottom left
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(SparkleMaxSize, SparkleMaxSize);
                var sp = new Sparkle { Image = img, Rect = rt };
                Respawn(sp);
                sp.Age = (float)random.NextDouble() * sp.Life;   // staggered phases from the first frame
                sparkles[i] = sp;
            }

            BulbRoot = UiKit.Rect("BonusBulbs", safe);
            UiKit.Stretch(BulbRoot);
            AddNestedCanvas(BulbRoot.gameObject);
            BulbRoot.SetAsFirstSibling();

            Apply(0f);
        }

        /// <summary>The glow and sparkles root (full canvas).</summary>
        public RectTransform Root { get; }

        /// <summary>The bulbs root (safe area).</summary>
        public RectTransform BulbRoot { get; }

        /// <summary>Bulbs laid out along the safe edges (tests).</summary>
        public int BulbCount => bulbsUsed;

        /// <summary>Sparkles of the pool (tests).</summary>
        public int SparkleTotal => sparkles.Length;

        /// <summary>The flash level, 0 (none) to 1 (tests).</summary>
        public float FlashLevel => flash;

        /// <summary>Shows or hides the whole frame (both roots). Tests compare a render with and without it.</summary>
        public bool Shown
        {
            get => shown;
            set
            {
                shown = value;
                Root.gameObject.SetActive(value);
                BulbRoot.gameObject.SetActive(value);
            }
        }

        /// <summary>A pickup: a short, light brightening of the glow and the bulbs (count = pickups at once). Ignored by a calm frame.</summary>
        public void Flash(int count = 1)
        {
            if (calm || count <= 0) return;
            flash = Mathf.Min(1f, flash + FlashStep * count);
        }

        /// <summary>Back to the start of the animation (a new bonus level).</summary>
        public void Restart()
        {
            flash = 0f;
            chase = 0f;
        }

        /// <summary>One frame: dt is the unscaled frame time; paused freezes the animation and dims the frame.</summary>
        public void Tick(float dt, bool paused)
        {
            if (!shown) return;
            Vector2 safeSize = safe.rect.size;
            if ((safeSize - laidOutFor).sqrMagnitude > 0.25f) LayoutBulbs(safeSize);
            if (paused) dt = 0f;
            clock += dt;
            float speed = calm ? CalmChaseStepsPerSecond : ChaseStepsPerSecond;
            chase += dt * speed;
            if (chase > 10000f) chase -= 10000f - 10000f % ChaseGroup;   // keeps the float precise, same pattern
            flash = Mathf.Max(0f, flash - dt / FlashSeconds);
            for (int i = 0; i < sparkles.Length; i++)
            {
                Sparkle sp = sparkles[i];
                sp.Age += dt * (1f + flash);
                if (sp.Age >= sp.Life) Respawn(sp);
            }
            Apply(paused ? PausedDim : 1f);
        }

        // ------------------------------------------------------------------------------------------------------------

        private void Apply(float dim)
        {
            float breath = calm ? 1f : 1f - BreathDepth * 0.5f * (1f + Mathf.Sin(clock * 2f * Mathf.PI / BreathSeconds));
            float boost = 1f + FlashGlowBoost * flash;
            glow.canvasRenderer.SetColor(UiKit.WithAlpha(GlowGold, Mathf.Clamp01(GlowAlpha * breath * boost * dim)));
            rim.canvasRenderer.SetColor(UiKit.WithAlpha(RimAmber, Mathf.Clamp01(RimAlpha * breath * boost * dim)));

            for (int i = 0; i < sparkles.Length; i++)
            {
                Sparkle sp = sparkles[i];
                float t = Mathf.Clamp01(sp.Age / sp.Life);
                float wave = Mathf.Sin(Mathf.PI * t);
                float scale = sp.Size / SparkleMaxSize * Mathf.Pow(wave, 1.5f);
                sp.Rect.localScale = new Vector3(scale, scale, 1f);
                sp.Rect.localEulerAngles = new Vector3(0f, 0f, sp.Spin + 50f * t);
                sp.Image.canvasRenderer.SetColor(UiKit.WithAlpha(sp.Color, wave * dim));
            }

            float flashLit = FlashBulbLevel * flash;
            for (int i = 0; i < bulbsUsed; i++)
            {
                // Distance of this bulb behind the moving lit position, in bulbs (0 = fully lit, fading over one bulb).
                float p = Mathf.Repeat(i - chase, ChaseGroup);
                float lit = Mathf.Clamp01(LitSpan - p);   // the lit head, then a fading tail over the next bulb
                lit = Mathf.Max(lit, flashLit);
                Color on = (i & 1) == 0 ? BulbWarmWhite : BulbGold;
                Color off = new Color(on.r * UnlitLevel, on.g * UnlitLevel, on.b * UnlitLevel, UnlitAlpha);
                Color c = Color.Lerp(off, on, lit);
                c.a *= dim;
                bulbs[i].canvasRenderer.SetColor(c);
                float grow = 1f + LitGrow * lit;
                bulbs[i].rectTransform.localScale = new Vector3(grow, grow, 1f);
            }
        }

        private void Respawn(Sparkle sp)
        {
            sp.Age = 0f;
            sp.Life = Mathf.Lerp(SparkleMinSeconds, SparkleMaxSeconds, (float)random.NextDouble());
            sp.Size = Mathf.Lerp(SparkleMinSize, SparkleMaxSize, (float)random.NextDouble());
            sp.Spin = (float)random.NextDouble() * 90f;
            sp.Color = random.NextDouble() < 0.5 ? SparkWhite : SparkGold;
            Vector2 size = canvasRect.rect.size;
            if (size.x < 1f || size.y < 1f) size = new Vector2(UiKit.RefWidth, UiKit.RefHeight);
            // A point of the perimeter (uniform), then inward by a depth biased toward the edge.
            float along = (float)random.NextDouble() * 2f * (size.x + size.y);
            double r = random.NextDouble();
            float depth = SparkleInset + (SparkleDepth - SparkleInset) * (float)(r * r);
            Vector2 pos;
            if (along < size.x) pos = new Vector2(along, depth);                                   // bottom
            else if ((along -= size.x) < size.y) pos = new Vector2(size.x - depth, along);           // right
            else if ((along -= size.y) < size.x) pos = new Vector2(size.x - along, size.y - depth);  // top
            else pos = new Vector2(depth, size.y - (along - size.x));                                // left
            sp.Rect.anchoredPosition = pos;
        }

        /// <summary>Bulbs every ~BulbSpacing along the rectangle inset by BulbInset in the safe area, one at each corner.</summary>
        private void LayoutBulbs(Vector2 safeSize)
        {
            laidOutFor = safeSize;
            float w = Mathf.Max(0f, safeSize.x - 2f * BulbInset), h = Mathf.Max(0f, safeSize.y - 2f * BulbInset);
            if (w < 1f || h < 1f)
            {
                bulbsUsed = 0;
                for (int i = 0; i < bulbs.Count; i++) bulbs[i].enabled = false;
                return;
            }
            int nx = Mathf.Max(2, Mathf.RoundToInt(w / BulbSpacing));
            int ny = Mathf.Max(2, Mathf.RoundToInt(h / BulbSpacing));
            var points = new List<Vector2>(2 * (nx + ny));
            Vector2 o = new Vector2(BulbInset, BulbInset);
            // Clockwise from the bottom left corner: each edge from its first corner, the next corner starts the next edge.
            for (int k = 0; k < ny; k++) points.Add(o + new Vector2(0f, h * k / ny));          // left, upward
            for (int k = 0; k < nx; k++) points.Add(o + new Vector2(w * k / nx, h));           // top, rightward
            for (int k = 0; k < ny; k++) points.Add(o + new Vector2(w, h - h * k / ny));       // right, downward
            for (int k = 0; k < nx; k++) points.Add(o + new Vector2(w - w * k / nx, 0f));      // bottom, leftward
            while (bulbs.Count < points.Count)
            {
                Image img = UiKit.Img(BulbRoot, "Bulb" + bulbs.Count, BulbSprite, Color.white);
                RectTransform rt = img.rectTransform;
                rt.anchorMin = rt.anchorMax = Vector2.zero;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(BulbSize, BulbSize);
                bulbs.Add(img);
            }
            for (int i = 0; i < bulbs.Count; i++)
            {
                bool used = i < points.Count;
                bulbs[i].enabled = used;
                if (used) bulbs[i].rectTransform.anchoredPosition = points[i];
            }
            bulbsUsed = points.Count;
        }

        private static void AddNestedCanvas(GameObject go)
        {
            // A nested canvas without its own sorting: drawn in hierarchy order with its screen, but batched on its own, so
            // the per-frame colour and transform changes of the frame never rebatch the HUD widgets.
            var c = go.AddComponent<Canvas>();
            c.overrideSorting = false;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Procedural sprites (white alpha masks, tinted through the CanvasRenderer colour), built once.

        /// <summary>Border in pixels of the sliced edge-glow sprite.</summary>
        private const float GlowBorderPixels = 64f;

        /// <summary>
        /// Sliced edge glow: transparent centre; in the 64 px border the alpha rises toward the outer edge (power 1.7 of the
        /// closeness), and in the corners both closenesses add up (Euclidean), so the corners glow stronger.
        /// </summary>
        private static Sprite GlowSprite
        {
            get
            {
                if (glowSprite == null)
                {
                    const int b = 64;
                    const int size = 2 * b + 2;
                    glowSprite = UiKit.MakeSprite("PIO_BonusGlow", size, size, (x, y) =>
                    {
                        float dx = Mathf.Max(0f, b - Mathf.Min(x, size - x));
                        float dy = Mathf.Max(0f, b - Mathf.Min(y, size - y));
                        float t = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / b);
                        return Mathf.Pow(t, 1.7f);
                    }, new Vector4(b, b, b, b), false);
                }
                return glowSprite;
            }
        }

        /// <summary>A four-point star (concave sides) with a soft round glow at its heart.</summary>
        private static Sprite SparkleSprite
        {
            get
            {
                if (sparkleSprite == null)
                {
                    const int size = 64;
                    sparkleSprite = UiKit.MakeSprite("PIO_BonusSparkle", size, size, (x, y) =>
                    {
                        float u = (x / size - 0.5f) * 2f, v = (y / size - 0.5f) * 2f;
                        float s = Mathf.Pow(Mathf.Abs(u), 0.55f) + Mathf.Pow(Mathf.Abs(v), 0.55f);
                        float star = Mathf.Clamp01((1f - s) * 7f);
                        float heart = Mathf.Exp(-(u * u + v * v) * 10f) * 0.75f;
                        return Mathf.Max(star, heart);
                    }, Vector4.zero, true);
                }
                return sparkleSprite;
            }
        }

        /// <summary>A marquee bulb: an opaque round core with a soft halo around it.</summary>
        private static Sprite BulbSprite
        {
            get
            {
                if (bulbSprite == null)
                {
                    const int size = 64;
                    bulbSprite = UiKit.MakeSprite("PIO_BonusBulb", size, size, (x, y) =>
                    {
                        float d = Mathf.Sqrt((x - 32f) * (x - 32f) + (y - 32f) * (y - 32f)) / 32f;
                        float core = Mathf.Clamp01((0.42f - d) * 32f + 0.5f);
                        float halo = Mathf.Clamp01(1f - d);
                        return Mathf.Max(core, halo * halo * 0.55f);
                    }, Vector4.zero, true);
                }
                return bulbSprite;
            }
        }
    }
}
