// Mouse cursor of the UI, Windows only (designer request of 2026-12-03, contract 15.10). Hovering a button shows the hand
// with the pointing finger; hovering a map that pans (the country screen, the skill tree) shows the open hand, closed while
// the left button drags it; everything else keeps the system arrow.
//
// UiCursorDriver (installed by UiRoot.Create on the UiRoot object, only where UiCursor.Enabled: WindowsPlayer and
// WindowsEditor) raycasts the UI under the mouse once per frame through the EventSystem (every raycaster, topmost hit
// first) and UiCursor.Decide picks the cursor by walking up from the topmost hit:
// - a live UiCursorHint met first gives its Kind (its PressedKind while the left button is held after a press that started
//   on it; that pressed kind holds while the drag goes on, even when the pointer leaves the hint);
// - else the first enabled Selectable met ends the walk: Hand when UiCursor.IsClickable (interactable Button with a
//   transition, Toggle, Slider, Scrollbar, Dropdown, the code-built volume slider), Arrow otherwise (a non-interactable or
//   greyed control, a dialog blocker or backdrop Button without transition, a plain drag-area Selectable);
// - no hit, or nothing on the walk: Arrow.
// A press on a button inside a hinted area (a node of the skill tree) that then drags past the EventSystem drag threshold
// switches to the area's PressedKind, as the area's gestures take that drag.
// The system only reads: it never blocks a raycast, never changes a Selectable and never takes an event, so the steering
// of a round (SteeringInput) is untouched; in play the field has no UI hit (system arrow) and the HUD buttons show the hand.
// The cursor goes back to the system arrow when the application loses the focus, when the driver is disabled or destroyed
// (the editor keeps a custom cursor otherwise) and when UiCursor.Enabled turns false.
//
// The cursors are drawn in code once, at their first use (white shape, navy outline, soft drop shadow), at a size that
// follows the screen DPI (32, 48 or 64 px, UiCursor.SizeFor), and applied as hardware cursors (CursorMode.Auto). A picture
// delivered as Resources/UI/Cursors/hand.png, pan.png or pan-grab.png (imported with Texture Type "Cursor": readable,
// RGBA32, no mip map) replaces the drawing without code; its hot spot is at the same relative place as the drawing's.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    /// <summary>The cursors of the UI. Other code names these values: never renumber them.</summary>
    public enum UiCursorKind { Arrow = 0, Hand = 1, Pan = 2, PanGrab = 3 }

    /// <summary>
    /// Forces the cursor over this object and its children (the nearest hint met from the hit object up wins, before any
    /// Selectable of the same object): Kind on hover, PressedKind while the left button holds a press that started on it.
    /// </summary>
    public sealed class UiCursorHint : MonoBehaviour
    {
        public UiCursorKind Kind;
        public UiCursorKind PressedKind;
    }

    /// <summary>The decision rule, the platform switch, the drawn cursors and the system cursor state (see the file header).</summary>
    public static class UiCursor
    {
        /// <summary>Side in pixels of the cursors at 96 DPI (100 % Windows scaling); the drawings are designed on this grid.</summary>
        public const int BaseSize = 32;
        /// <summary>Largest drawn cursor (200 % Windows scaling and above).</summary>
        public const int MaxSize = 64;
        /// <summary>
        /// Share of the design grid the drawings are painted at, from the top left corner of the texture (designer request
        /// of 2026-12-03: every cursor a little smaller). The hot spots shrink with them; a delivered picture is not scaled.
        /// </summary>
        public const float DrawScale = 0.8f;
        /// <summary>Resources folder of the optional delivered pictures (hand.png, pan.png, pan-grab.png).</summary>
        public const string ResourceFolder = "UI/Cursors/";

        /// <summary>Tests: forces the system on (true) or off (false); null follows the platform (IsSupportedPlatform).</summary>
        public static bool? EnabledOverride;

        /// <summary>Tests: when set, the driver reads this screen position instead of the mouse (and ignores the focus).</summary>
        public static Vector2? TestPointerPosition;

        /// <summary>Tests: the left button state that goes with TestPointerPosition.</summary>
        public static bool TestPointerHeld;

        /// <summary>The kind the driver picked last (Arrow when none ran yet or after a reset).</summary>
        public static UiCursorKind CurrentKind { get; private set; }

        /// <summary>The kind last handed to Cursor.SetCursor (Arrow when none yet).</summary>
        public static UiCursorKind AppliedKind => applied < 0 ? UiCursorKind.Arrow : (UiCursorKind)applied;

        /// <summary>The cursor system runs on this platform: Windows player and Windows editor only.</summary>
        public static bool IsSupportedPlatform(RuntimePlatform platform)
        {
            return platform == RuntimePlatform.WindowsPlayer || platform == RuntimePlatform.WindowsEditor;
        }

        /// <summary>EnabledOverride, else the platform rule.</summary>
        public static bool Enabled => EnabledOverride ?? IsSupportedPlatform(Application.platform);

        // Kind as int, -1 while unknown (nothing applied in this play session).
        private static int applied = -1;
        private static readonly Texture2D[] textures = new Texture2D[4];
        private static readonly Vector2[] hotSpots = new Vector2[4];
        private static bool errorLogged, pictureWarned;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            applied = -1;
            CurrentKind = UiCursorKind.Arrow;
            EnabledOverride = null;
            TestPointerPosition = null;
            TestPointerHeld = false;
        }

        /// <summary>
        /// Adds the driver to host where the system is enabled (UiRoot.Create). Returns null, and adds nothing, elsewhere
        /// (Android, iOS: no per-frame cost).
        /// </summary>
        public static UiCursorDriver Install(GameObject host)
        {
            if (host == null || !Enabled) return null;
            UiCursorDriver driver = host.GetComponent<UiCursorDriver>();
            return driver != null ? driver : host.AddComponent<UiCursorDriver>();
        }

        /// <summary>Adds (or updates) the UiCursorHint of go.</summary>
        public static UiCursorHint Hint(GameObject go, UiCursorKind kind, UiCursorKind pressedKind)
        {
            if (go == null) return null;
            UiCursorHint hint = go.GetComponent<UiCursorHint>();
            if (hint == null) hint = go.AddComponent<UiCursorHint>();
            hint.Kind = kind;
            hint.PressedKind = pressedKind;
            return hint;
        }

        // ------------------------------------------------------------------------------------------------------------
        // The decision.

        /// <summary>
        /// The cursor for the topmost UI hit (null: no hit). held: the left button is down; pressHint: the hint the current
        /// press started on (or took over by dragging), null when none.
        /// </summary>
        public static UiCursorKind Decide(GameObject topHit, bool held, UiCursorHint pressHint)
        {
            if (held && IsLive(pressHint)) return pressHint.PressedKind;
            for (Transform t = topHit != null ? topHit.transform : null; t != null; t = t.parent)
            {
                if (t.TryGetComponent(out UiCursorHint hint) && IsLive(hint)) return hint.Kind;
                if (t.TryGetComponent(out Selectable s) && s.enabled) return IsClickable(s) ? UiCursorKind.Hand : UiCursorKind.Arrow;
            }
            return UiCursorKind.Arrow;
        }

        /// <summary>The hint the walk of Decide stops on for this hit; null when it stops on a Selectable or finds nothing.</summary>
        public static UiCursorHint HintAt(GameObject topHit)
        {
            for (Transform t = topHit != null ? topHit.transform : null; t != null; t = t.parent)
            {
                if (t.TryGetComponent(out UiCursorHint hint) && IsLive(hint)) return hint;
                if (t.TryGetComponent(out Selectable s) && s.enabled) return null;
            }
            return null;
        }

        /// <summary>The nearest live hint on the hit or above it, whatever Selectable lies between (null when none).</summary>
        public static UiCursorHint NearestHint(GameObject topHit)
        {
            for (Transform t = topHit != null ? topHit.transform : null; t != null; t = t.parent)
            {
                if (t.TryGetComponent(out UiCursorHint hint) && IsLive(hint)) return hint;
            }
            return null;
        }

        /// <summary>
        /// A control that shows the hand: enabled, active, interactable (its CanvasGroups included), and one of: a Button
        /// with a transition (the game's surfaces, dialog blockers and backdrops, are Buttons without one), a Toggle, a
        /// Slider, a Scrollbar, a Dropdown, or a Selectable carrying UiSliderInput (the code-built volume slider).
        /// </summary>
        public static bool IsClickable(Selectable s)
        {
            if (s == null || !s.enabled || !s.gameObject.activeInHierarchy || !s.IsInteractable()) return false;
            if (s is Button) return s.transition != Selectable.Transition.None;
            if (s is Toggle || s is Slider || s is Scrollbar || s is Dropdown) return true;
            return s.GetComponent<UiSliderInput>() != null;
        }

        private static bool IsLive(UiCursorHint hint)
        {
            return hint != null && hint.enabled && hint.gameObject.activeInHierarchy;
        }

        /// <summary>The topmost UI object under position (every raycaster of es, sorted by the EventSystem), null for none.</summary>
        public static GameObject RaycastTop(EventSystem es, Vector2 position, PointerEventData data, List<RaycastResult> results)
        {
            results.Clear();
            if (es == null || data == null) return null;
            data.position = position;
            es.RaycastAll(data, results);
            for (int i = 0; i < results.Count; i++)
            {
                if (results[i].gameObject != null) return results[i].gameObject;
            }
            return null;
        }

        // ------------------------------------------------------------------------------------------------------------
        // The system cursor.

        /// <summary>Records the picked kind and applies it (Cursor.SetCursor only when the kind changes).</summary>
        public static void Pick(UiCursorKind kind)
        {
            CurrentKind = kind;
            Apply(kind);
        }

        /// <summary>Back to the system arrow (focus lost, driver disabled or destroyed, system switched off).</summary>
        public static void ResetToArrow()
        {
            CurrentKind = UiCursorKind.Arrow;
            if (applied == (int)UiCursorKind.Arrow) return;
            Apply(UiCursorKind.Arrow);
        }

        /// <summary>Forgets which cursor is applied, so the next pick sets it again (a new driver, a new play session).</summary>
        public static void ForgetApplied()
        {
            applied = -1;
        }

        private static void Apply(UiCursorKind kind)
        {
            if ((int)kind == applied) return;
            applied = (int)kind;
            try
            {
                Vector2 hot = Vector2.zero;
                Texture2D tex = kind == UiCursorKind.Arrow ? null : TextureOf(kind, out hot);
                if (tex == null) Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
                else Cursor.SetCursor(tex, hot, CursorMode.Auto);
            }
            catch (Exception e)
            {
                LogOnce("apply", e);
            }
        }

        /// <summary>The cursor texture of a kind (delivered picture, else drawing), built at the first call; null for Arrow.</summary>
        public static Texture2D TextureOf(UiCursorKind kind, out Vector2 hotSpot)
        {
            hotSpot = Vector2.zero;
            int k = (int)kind;
            if (k <= 0 || k >= textures.Length) return null;
            if (textures[k] == null)
            {
                Texture2D tex = LoadPicture(kind, out Vector2 hot);
                if (tex == null) tex = DrawCursor(kind, SizeFor(Screen.dpi), out hot);
                textures[k] = tex;
                hotSpots[k] = hot;
            }
            hotSpot = hotSpots[k];
            return textures[k];
        }

        /// <summary>The Resources name of a kind's optional picture (under ResourceFolder), null for Arrow.</summary>
        public static string PictureName(UiCursorKind kind)
        {
            switch (kind)
            {
                case UiCursorKind.Hand: return "hand";
                case UiCursorKind.Pan: return "pan";
                case UiCursorKind.PanGrab: return "pan-grab";
                default: return null;
            }
        }

        private static Texture2D LoadPicture(UiCursorKind kind, out Vector2 hotSpot)
        {
            hotSpot = Vector2.zero;
            string name = PictureName(kind);
            if (name == null) return null;
            Texture2D tex;
            try
            {
                tex = Resources.Load<Texture2D>(ResourceFolder + name);
            }
            catch (Exception)
            {
                return null;
            }
            if (tex == null) return null;
            // Cursor.SetCursor needs a readable RGBA32 texture without mip chain (Texture Type "Cursor" in the importer).
            if (!tex.isReadable || tex.format != TextureFormat.RGBA32 || tex.mipmapCount > 1)
            {
                if (!pictureWarned)
                {
                    pictureWarned = true;
                    Debug.LogWarning("[PainterIO] cursor picture " + ResourceFolder + name + " is not readable RGBA32 without mip maps "
                                     + "(import it with Texture Type \"Cursor\"): the drawn cursor is used");
                }
                return null;
            }
            Vector2 rel = HotSpotUnits(kind) / BaseSize;
            hotSpot = new Vector2(Mathf.Clamp(rel.x * tex.width, 0f, tex.width - 1), Mathf.Clamp(rel.y * tex.height, 0f, tex.height - 1));
            return tex;
        }

        private static void LogOnce(string what, Exception e)
        {
            if (errorLogged) return;
            errorLogged = true;
            Debug.LogWarning("[PainterIO] UiCursor " + what + " failed: " + e.Message);
        }

        // ------------------------------------------------------------------------------------------------------------
        // The drawings. Signed distance shapes on a 32 x 32 design grid (origin top left, y down: the cursor convention),
        // painted back to front, each part with its navy outline then its white fill, over one soft shadow of the whole.

        /// <summary>Outline width in design units (1.5 px at 32 px).</summary>
        public const float OutlineUnits = 1.5f;
        private const float ShadowAlpha = 0.4f;
        private const float ShadowBlurUnits = 1.3f;
        private static readonly Vector2 ShadowOffsetUnits = new Vector2(1.1f, 1.6f);
        private static readonly Color OutlineColor = new Color32(0x15, 0x1D, 0x38, 0xFF);
        private static readonly Color FillTop = Color.white;
        private static readonly Color FillBottom = new Color32(0xDC, 0xE2, 0xF2, 0xFF);

        /// <summary>
        /// The drawn cursor side for a screen DPI (Screen.dpi, 0 when unknown): 32 up to 125 % scaling, 48 up to 175 %, 64 above,
        /// so the hardware cursor keeps about the size of the Windows cursors.
        /// </summary>
        public static int SizeFor(float dpi)
        {
            if (!(dpi > 0f) || float.IsInfinity(dpi)) return BaseSize;
            float scale = dpi / 96f;
            if (scale >= 1.75f) return MaxSize;
            if (scale >= 1.25f) return 48;
            return BaseSize;
        }

        /// <summary>
        /// The hot spot of a kind on the 32 unit design grid (origin top left): fingertip, palm centre, fist centre. A drawn
        /// cursor has it at this place times DrawScale.
        /// </summary>
        public static Vector2 HotSpotUnits(UiCursorKind kind)
        {
            switch (kind)
            {
                case UiCursorKind.Hand: return new Vector2(12f, 2f);
                case UiCursorKind.Pan: return new Vector2(16f, 20f);
                case UiCursorKind.PanGrab: return new Vector2(16f, 19f);
                default: return Vector2.zero;
            }
        }

        /// <summary>
        /// A drawn cursor as a readable RGBA32 texture of size x size without mip chain (what Cursor.SetCursor needs), with its
        /// hot spot in pixels from the top left. Null for Arrow (the system cursor).
        /// </summary>
        public static Texture2D DrawCursor(UiCursorKind kind, int size, out Vector2 hotSpot)
        {
            Color32[] px = DrawPixels(kind, size, out hotSpot);
            if (px == null) return null;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "PIO_Cursor_" + kind + "_" + size,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
#if UNITY_EDITOR
            tex.alphaIsTransparency = true;
#endif
            tex.SetPixels32(px);
            tex.Apply(false, false);   // keep it readable: the cursor is read back by the platform
            return tex;
        }

        /// <summary>
        /// The pixels of a drawn cursor (straight alpha, row 0 at the bottom as Texture2D stores them), size clamped to
        /// 16..256, and its hot spot in pixels from the top left. Null for Arrow.
        /// </summary>
        public static Color32[] DrawPixels(UiCursorKind kind, int size, out Vector2 hotSpot)
        {
            hotSpot = Vector2.zero;
            Func<Vector2, float>[] layers = LayersOf(kind);
            if (layers == null) return null;
            size = Mathf.Clamp(size, 16, 256);
            float scale = size / (float)BaseSize * DrawScale;   // pixels per design unit
            var px = new Color32[size * size];
            for (int py = 0; py < size; py++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / scale, (py + 0.5f) / scale);
                    Color c = Shade(layers, p, scale);
                    px[(size - 1 - py) * size + x] = c;
                }
            }
            Vector2 hot = HotSpotUnits(kind) * scale;
            hotSpot = new Vector2(Mathf.Clamp(hot.x, 0f, size - 1), Mathf.Clamp(hot.y, 0f, size - 1));
            return px;
        }

        /// <summary>One pixel: the shadow, then each part's outline and fill (premultiplied "over"), returned with straight alpha.</summary>
        private static Color Shade(Func<Vector2, float>[] layers, Vector2 p, float scale)
        {
            // Premultiplied accumulator.
            float r = 0f, g = 0f, b = 0f, a = 0f;

            float union = float.MaxValue;
            Vector2 ps = p - ShadowOffsetUnits;
            for (int i = 0; i < layers.Length; i++) union = Mathf.Min(union, layers[i](ps));
            float shadowD = union - OutlineUnits;
            float shadow = ShadowAlpha * (1f - Mathf.SmoothStep(0f, 1f, (shadowD + ShadowBlurUnits) / (2f * ShadowBlurUnits)));
            Over(ref r, ref g, ref b, ref a, OutlineColor, shadow);

            float t = Mathf.Clamp01((p.y - 4f) / 24f);
            Color fill = Color.Lerp(FillTop, FillBottom, t * t);
            for (int i = 0; i < layers.Length; i++)
            {
                float d = layers[i](p);
                Over(ref r, ref g, ref b, ref a, OutlineColor, Coverage(d - OutlineUnits, scale));
                Over(ref r, ref g, ref b, ref a, fill, Coverage(d, scale));
            }
            if (a <= 0.0001f) return new Color(OutlineColor.r, OutlineColor.g, OutlineColor.b, 0f);
            return new Color(r / a, g / a, b / a, a);
        }

        /// <summary>Anti-aliased coverage of a signed distance in design units (one pixel wide edge).</summary>
        private static float Coverage(float d, float scale) => Mathf.Clamp01(0.5f - d * scale);

        private static void Over(ref float r, ref float g, ref float b, ref float a, Color c, float alpha)
        {
            if (alpha <= 0f) return;
            float k = 1f - alpha;
            r = c.r * alpha + r * k;
            g = c.g * alpha + g * k;
            b = c.b * alpha + b * k;
            a = alpha + a * k;
        }

        /// <summary>The parts of a drawing, back to front (each painted with its own outline), null for Arrow.</summary>
        private static Func<Vector2, float>[] LayersOf(UiCursorKind kind)
        {
            switch (kind)
            {
                case UiCursorKind.Hand:
                    // Pointing hand, back of the hand: the thumb behind, the palm with the raised index, then the three
                    // folded fingers as rounds stacked over the top of the palm, the little finger first and the middle
                    // finger on top (their outlines draw the creases).
                    return new Func<Vector2, float>[] { HandThumb, HandBody, p => HandFinger(p, 2), p => HandFinger(p, 1), p => HandFinger(p, 0) };
                case UiCursorKind.Pan:
                    // Open hand, fingers spread: one silhouette, the outlines meet between the fingers.
                    return new Func<Vector2, float>[]
                    {
                        p =>
                        {
                            float d = RoundBox(p, new Vector2(16f, 20.5f), new Vector2(7f, 6.5f), 4.5f);
                            d = SmoothMin(d, Capsule(p, new Vector2(11.4f, 16f), new Vector2(8.2f, 7f), 2f), 0.9f);
                            d = SmoothMin(d, Capsule(p, new Vector2(14.9f, 15f), new Vector2(13.9f, 4.2f), 2f), 0.9f);
                            d = SmoothMin(d, Capsule(p, new Vector2(18.3f, 15f), new Vector2(19.8f, 5f), 2f), 0.9f);
                            d = SmoothMin(d, Capsule(p, new Vector2(21.4f, 17f), new Vector2(25f, 9.8f), 1.9f), 0.9f);
                            d = SmoothMin(d, Capsule(p, new Vector2(10.5f, 22f), new Vector2(4.4f, 15.6f), 2.4f), 0.9f);
                            return d;
                        },
                    };
                case UiCursorKind.PanGrab:
                    // Closed fist, back of the hand: the thumb behind, the fist, then the four knuckles over its top edge.
                    return new Func<Vector2, float>[]
                    {
                        p => Capsule(p, new Vector2(9f, 22f), new Vector2(5f, 17.5f), 2.5f),
                        p => RoundBox(p, new Vector2(16f, 19.5f), new Vector2(8.5f, 7.5f), 5f),
                        p => Capsule(p, new Vector2(23.2f, 13.6f), new Vector2(23.2f, 16.2f), 2.3f),
                        p => Capsule(p, new Vector2(19.4f, 11.8f), new Vector2(19.4f, 15f), 2.6f),
                        p => Capsule(p, new Vector2(10.6f, 12.2f), new Vector2(10.6f, 15.2f), 2.6f),
                        p => Capsule(p, new Vector2(15f, 11.2f), new Vector2(15f, 14.6f), 2.7f),
                    };
                default:
                    return null;
            }
        }

        // The pointing hand (retouched on 2026-12-03, designer request: a bigger and more lifelike hand, fingers less folded,
        // a shorter raised index, the folded fingers kept as outlined rounds). The index runs from the hot spot (y = 2) down
        // to the knuckle line HandKnuckleY, the top of the palm; the round of a folded finger stands HandRise above that
        // line and is HandLength long between its two centres; the rounds stay inside the width of the palm. A lower
        // HandKnuckleY with larger HandRise gives a shorter index and more open fingers.
        // Preview sheets of the variants: ArtHandoff/Cursors/preview/hand-variants-rounds.png (this one is "G").
        private const float HandIndexX = 12f, HandIndexRadius = 2.8f;
        private const float HandKnuckleY = 12.5f, HandBottomY = 28.2f;
        /// <summary>Narrowing of each side of the palm toward the wrist.</summary>
        private const float HandTaper = 1.8f;
        /// <summary>Palm kept to the right of the little finger's round.</summary>
        private const float HandSideMargin = 0.9f;
        private const float HandThumbRadius = 2.8f, HandThumbOut = 3.8f, HandThumbUp = 0.3f;
        // Middle, ring and little finger: x offset from the index, radius, height above the knuckle line, length.
        private static readonly float[] HandPitch = { 4.9f, 9f, 12.7f };
        private static readonly float[] HandRadius = { 2.5f, 2.4f, 2.1f };
        private static readonly float[] HandRise = { 4.4f, 3.4f, 1.8f };
        private static readonly float[] HandLength = { 2.4f, 2.2f, 2f };

        private static float HandLeft => HandIndexX - HandIndexRadius - 0.4f;
        private static float HandRight => HandIndexX + HandPitch[2] + HandRadius[2] + HandSideMargin;
        private static float HandHalfHeight => (HandBottomY - HandKnuckleY) * 0.5f;

        private static float HandThumb(Vector2 p)
        {
            float hh = HandHalfHeight;
            return Capsule(p, new Vector2(HandLeft + 2.6f, HandKnuckleY + hh * 1.3f),
                           new Vector2(HandLeft - HandThumbOut, HandKnuckleY + hh * HandThumbUp), HandThumbRadius);
        }

        /// <summary>The palm (a full width upper body and a narrower heel) with the raised index.</summary>
        private static float HandBody(Vector2 p)
        {
            float cx = (HandLeft + HandRight) * 0.5f, hw = (HandRight - HandLeft) * 0.5f, hh = HandHalfHeight;
            float d = SmoothMin(RoundBox(p, new Vector2(cx, HandKnuckleY + hh * 0.6f), new Vector2(hw, hh * 0.6f), 4.5f),
                                RoundBox(p, new Vector2(cx - HandTaper * 0.3f, HandBottomY - hh * 0.8f), new Vector2(hw - HandTaper, hh * 0.8f), 4f),
                                2.5f);
            return SmoothMin(d, Capsule(p, new Vector2(HandIndexX, 2f + HandIndexRadius), new Vector2(HandIndexX, HandKnuckleY + 3f), HandIndexRadius), 1.2f);
        }

        /// <summary>The round of a folded finger (0 middle, 1 ring, 2 little).</summary>
        private static float HandFinger(Vector2 p, int finger)
        {
            float x = HandIndexX + HandPitch[finger];
            float top = HandKnuckleY - HandRise[finger] + HandRadius[finger];
            return Capsule(p, new Vector2(x, top), new Vector2(x, top + HandLength[finger]), HandRadius[finger]);
        }
        private static float Capsule(Vector2 p, Vector2 a, Vector2 b, float radius)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(1e-6f, Vector2.Dot(ba, ba)));
            return (pa - ba * h).magnitude - radius;
        }

        private static float RoundBox(Vector2 p, Vector2 centre, Vector2 half, float radius)
        {
            float qx = Mathf.Abs(p.x - centre.x) - half.x + radius;
            float qy = Mathf.Abs(p.y - centre.y) - half.y + radius;
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            return outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
        }

        private static float SmoothMin(float a, float b, float k)
        {
            float h = Mathf.Clamp01(0.5f + 0.5f * (b - a) / k);
            return Mathf.Lerp(b, a, h) - k * h * (1f - h);
        }
    }

    /// <summary>
    /// Per frame (LateUpdate, after UiRoot has shown and hidden its screens): the UI under the mouse, the press tracking
    /// and UiCursor.Pick. Added by UiCursor.Install only where UiCursor.Enabled.
    /// </summary>
    [DefaultExecutionOrder(310)]
    public sealed class UiCursorDriver : MonoBehaviour
    {
        private readonly List<RaycastResult> results = new List<RaycastResult>();
        private PointerEventData data;
        private EventSystem dataOwner;
        private bool focused = true, wasHeld, errorLogged;
        private UiCursorHint pressHint, pendingHint;
        private Vector2 pressPosition;

        private void OnEnable()
        {
            UiCursor.ForgetApplied();
        }

        private void LateUpdate()
        {
            try
            {
                Step();
            }
            catch (Exception e)
            {
                if (!errorLogged)
                {
                    errorLogged = true;
                    Debug.LogWarning("[PainterIO] UiCursorDriver failed: " + e);
                }
                Release();
            }
        }

        private void Step()
        {
            if (!UiCursor.Enabled)
            {
                Release();
                return;
            }
            Vector2 position;
            bool held;
            if (UiCursor.TestPointerPosition.HasValue)
            {
                position = UiCursor.TestPointerPosition.Value;
                held = UiCursor.TestPointerHeld;
            }
            else
            {
                Mouse mouse = Mouse.current;
                if (!focused || mouse == null)
                {
                    Release();
                    return;
                }
                position = mouse.position.ReadValue();
                held = mouse.leftButton.isPressed;
            }

            EventSystem es = EventSystem.current;
            GameObject top = null;
            if (es != null)
            {
                if (data == null || dataOwner != es)
                {
                    data = new PointerEventData(es);
                    dataOwner = es;
                }
                top = UiCursor.RaycastTop(es, position, data, results);
            }

            if (held && !wasHeld)
            {
                // A new press: on a hint it takes the pressed kind at once; on a button inside a hinted area, once it drags.
                pressHint = UiCursor.HintAt(top);
                pendingHint = pressHint == null ? UiCursor.NearestHint(top) : null;
                pressPosition = position;
            }
            else if (!held)
            {
                pressHint = null;
                pendingHint = null;
            }
            else if (pressHint == null && pendingHint != null)
            {
                float threshold = es != null ? Mathf.Max(1, es.pixelDragThreshold) : 10f;
                if ((position - pressPosition).sqrMagnitude >= threshold * threshold)
                {
                    pressHint = pendingHint;
                    pendingHint = null;
                }
            }
            wasHeld = held;
            UiCursor.Pick(UiCursor.Decide(top, held, pressHint));
        }

        private void Release()
        {
            pressHint = null;
            pendingHint = null;
            wasHeld = false;
            UiCursor.ResetToArrow();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            focused = hasFocus;
            if (!hasFocus) Release();
        }

        private void OnDisable()
        {
            Release();
        }

        private void OnDestroy()
        {
            Release();
        }
    }
}
