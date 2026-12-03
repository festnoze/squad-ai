// The volume rows of the Options (2026-12-02): "Musique" and "Bruitages", each a speaker icon and a 0..100 % slider. The
// UI kit had no slider (the zoom row is a row of segments), so this one is built like the other code-built controls:
// a rounded track, a fill in the human's color and a round knob, on a transparent hit area as tall as a button so a finger
// can grab it. Touch and mouse: press anywhere on the track to jump there, drag to slide (no drag threshold). Keyboard:
// the Options panel sends Left / Right to the focused row (SettingsPanel; Up / Down change the focused row). The icon is a
// button: it mutes the row, and brings back the level it had before when the row is muted. The icon shows the plain
// speaker, or the muted speaker (a cross beside it) when the level is 0 % (SoundIcons, drawn in code like TraitIcons).
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    /// <summary>The speaker icons of the volume rows: white alpha masks drawn from signed distances, tinted by the Image.</summary>
    public static class SoundIcons
    {
        /// <summary>Texture size of the icons (pixels).</summary>
        public const int Size = 96;

        private static Sprite speaker, muted;

        /// <summary>A speaker with two sound waves.</summary>
        public static Sprite Speaker
        {
            get
            {
                if (speaker == null) speaker = Draw("PIO_UiSpeaker", SpeakerShape);
                return speaker;
            }
        }

        /// <summary>A speaker with a cross in place of the waves.</summary>
        public static Sprite SpeakerMuted
        {
            get
            {
                if (muted == null) muted = Draw("PIO_UiSpeakerMuted", MutedShape);
                return muted;
            }
        }

        /// <summary>The icon of a row at this level: the muted speaker at 0 % (AudioLevels.IsMuted), the plain one otherwise.</summary>
        public static Sprite For(float level) => ShowsMuted(level) ? SpeakerMuted : Speaker;

        /// <summary>True when a row at this level shows the muted speaker.</summary>
        public static bool ShowsMuted(float level) => AudioLevels.IsMuted(level);

        /// <summary>Share of the icon's pixels at least half covered (tests: both icons draw something, and differ).</summary>
        public static float Coverage(bool mutedIcon)
        {
            Func<Vector2, float> f = mutedIcon ? (Func<Vector2, float>)MutedShape : SpeakerShape;
            int covered = 0;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                    if (f(new Vector2((x + 0.5f) / Size, (y + 0.5f) / Size)) < 0f) covered++;
            return covered / (float)(Size * Size);
        }

        // Icon units: 0..1 on both axes, y up; each shape returns a signed distance, negative inside.

        private static float Body(Vector2 p)
        {
            float box = Box(p, new Vector2(0.205f, 0.5f), new Vector2(0.085f, 0.125f)) - 0.02f;
            float cone = Poly(p, new[] { new Vector2(0.27f, 0.375f), new Vector2(0.50f, 0.17f), new Vector2(0.50f, 0.83f), new Vector2(0.27f, 0.625f) });
            return Mathf.Min(box, cone - 0.012f);
        }

        private static float SpeakerShape(Vector2 p)
        {
            var c = new Vector2(0.47f, 0.5f);
            float d = Body(p);
            d = Mathf.Min(d, Arc(p, c, 0.17f, 0.045f, -42f, 42f));
            return Mathf.Min(d, Arc(p, c, 0.32f, 0.045f, -46f, 46f));
        }

        private static float MutedShape(Vector2 p)
        {
            float d = Body(p);
            d = Mathf.Min(d, Segment(p, new Vector2(0.63f, 0.37f), new Vector2(0.87f, 0.63f), 0.05f));
            return Mathf.Min(d, Segment(p, new Vector2(0.63f, 0.63f), new Vector2(0.87f, 0.37f), 0.05f));
        }

        private static float Box(Vector2 p, Vector2 c, Vector2 half)
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x - c.x) - half.x, Mathf.Abs(p.y - c.y) - half.y);
            return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f);
        }

        private static float Segment(Vector2 p, Vector2 a, Vector2 b, float halfWidth)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(1e-9f, Vector2.Dot(ba, ba)));
            return (pa - ba * h).magnitude - halfWidth;
        }

        /// <summary>A ring stroke from angle a0 to a1 (degrees, counterclockwise) with round caps.</summary>
        private static float Arc(Vector2 p, Vector2 c, float r, float halfWidth, float a0Deg, float a1Deg)
        {
            Vector2 q = p - c;
            float ang = Mathf.Atan2(q.y, q.x) * Mathf.Rad2Deg;
            while (ang < a0Deg) ang += 360f;
            while (ang >= a0Deg + 360f) ang -= 360f;
            if (ang <= a1Deg) return Mathf.Abs(q.magnitude - r) - halfWidth;
            float a0 = a0Deg * Mathf.Deg2Rad, a1 = a1Deg * Mathf.Deg2Rad;
            Vector2 e0 = c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * r;
            Vector2 e1 = c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * r;
            return Mathf.Min((p - e0).magnitude, (p - e1).magnitude) - halfWidth;
        }

        /// <summary>Signed distance to a simple polygon (either winding).</summary>
        private static float Poly(Vector2 p, Vector2[] v)
        {
            float d = Vector2.Dot(p - v[0], p - v[0]);
            float s = 1f;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
            {
                Vector2 e = v[j] - v[i];
                Vector2 w = p - v[i];
                Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Mathf.Max(1e-9f, Vector2.Dot(e, e)));
                d = Mathf.Min(d, Vector2.Dot(b, b));
                bool c1 = p.y >= v[i].y, c2 = p.y < v[j].y, c3 = e.x * w.y > e.y * w.x;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
            }
            return s * Mathf.Sqrt(d);
        }

        private static Sprite Draw(string name, Func<Vector2, float> shape)
        {
            const float inv = 1f / Size;
            return UiKit.MakeSprite(name, Size, Size, (x, y) => Mathf.Clamp01(0.5f - shape(new Vector2(x * inv, y * inv)) * Size),
                                    Vector4.zero, true);
        }
    }

    /// <summary>
    /// A volume row's control: speaker icon button and 0..1 slider (snapped to AudioLevels.Step), reading and writing its
    /// level through the given delegates (SaveData.MusicVolume / SfxVolume). Positions are top-center anchored in the parent.
    /// </summary>
    public sealed class UiVolumeSlider
    {
        public const float IconSize = 76f;
        public const float TrackHeight = 20f;
        public const float KnobSize = 60f;
        public const float HitHeight = 92f;
        /// <summary>Keyboard step (Left / Right).</summary>
        public const float KeyStep = 0.1f;

        private readonly Func<float> read;
        private readonly Action<float> write;
        private readonly Action released;
        private readonly RectTransform track, fill, knob, focusRing;
        private readonly Image iconImage, fillImage;
        private readonly Button iconButton;
        private readonly float width;
        private float value;
        private float restoreLevel = 1f;

        /// <param name="parent">The row's parent (the Options panel).</param>
        /// <param name="name">Object name prefix ("Music", "Sfx").</param>
        /// <param name="y">Row centre (top-center anchored, like the other rows).</param>
        /// <param name="iconX">Centre x of the icon.</param>
        /// <param name="trackLeft">Left end x of the track.</param>
        /// <param name="trackRight">Right end x of the track.</param>
        /// <param name="read">Reads the stored level.</param>
        /// <param name="write">Stores a new level (already snapped).</param>
        /// <param name="released">Runs when a pointer drag or a key step ends (the effects row plays a click there), may be null.</param>
        public UiVolumeSlider(RectTransform parent, string name, float y, float iconX, float trackLeft, float trackRight,
                              Func<float> read, Action<float> write, Action released)
        {
            this.read = read;
            this.write = write;
            this.released = released;
            width = Mathf.Max(10f, trackRight - trackLeft);
            float centreX = (trackLeft + trackRight) * 0.5f;

            // Icon button (transparent hit area, the speaker drawn on it).
            iconButton = UiKit.Btn(parent, name + " mute", new Vector2(IconSize, IconSize), new Color(1f, 1f, 1f, 0f), IconSize * 0.5f, 0,
                                   UiKit.Light, ToggleMute, out _);
            UiKit.Place((RectTransform)iconButton.transform, UiKit.TopCenter, new Vector2(iconX, y), new Vector2(IconSize, IconSize));
            iconImage = UiKit.Img(iconButton.transform, "Icon", SoundIcons.Speaker, UiKit.Light);
            UiKit.Place(iconImage.rectTransform, UiKit.Center, Vector2.zero, new Vector2(IconSize - 8f, IconSize - 8f));
            UiKit.AddShadow(iconImage.gameObject);

            // Hit area: transparent, taller and a knob wider than the track (touch).
            Image hit = UiKit.Img(parent, name + " slider", null, new Color(1f, 1f, 1f, 0f), true);
            hit.canvasRenderer.cullTransparentMesh = false;   // an invisible hit area must still be "rendered" for the raycaster
            UiKit.Place(hit.rectTransform, UiKit.TopCenter, new Vector2(centreX, y), new Vector2(width + KnobSize, HitHeight));

            Image trackImage = UiKit.Rounded(hit.transform, "Track", UiKit.Navy, TrackHeight * 0.5f);
            track = trackImage.rectTransform;
            UiKit.Place(track, UiKit.Center, Vector2.zero, new Vector2(width, TrackHeight));

            fillImage = UiKit.Rounded(track, "Fill", Palette.ColorAt(Palette.HumanColor), TrackHeight * 0.5f);
            fill = fillImage.rectTransform;
            fill.anchorMin = new Vector2(0f, 0.5f);
            fill.anchorMax = new Vector2(0f, 0.5f);
            fill.pivot = new Vector2(0f, 0.5f);
            fill.anchoredPosition = Vector2.zero;

            Image knobImage = UiKit.Img(track, "Knob", UiKit.CircleSprite, UiKit.Light);
            knob = knobImage.rectTransform;
            knob.anchorMin = knob.anchorMax = new Vector2(0f, 0.5f);
            knob.pivot = new Vector2(0.5f, 0.5f);
            knob.sizeDelta = new Vector2(KnobSize, KnobSize);
            UiKit.AddShadow(knobImage.gameObject);

            Image ring = UiKit.Img(knob, "Focus", UiKit.RingSprite, UiKit.WithAlpha(UiKit.Light, 0.85f));
            focusRing = ring.rectTransform;
            UiKit.Place(focusRing, UiKit.Center, Vector2.zero, new Vector2(KnobSize + 22f, KnobSize + 22f));
            ring.gameObject.SetActive(false);

            var input = hit.gameObject.AddComponent<UiSliderInput>();
            input.Bind(this);
            // Every raycast target of the UI is a Selectable (the rule that keeps stray graphics from blocking the steering).
            // This one has no transition and no navigation: the slider handles its own pointer and key input.
            var selectable = hit.gameObject.AddComponent<Selectable>();
            selectable.transition = Selectable.Transition.None;
            selectable.navigation = new Navigation { mode = Navigation.Mode.None };

            Refresh();
        }

        /// <summary>The level shown (0..1).</summary>
        public float Value => value;

        /// <summary>True when the icon shows the muted speaker.</summary>
        public bool IconMuted => iconImage.sprite == SoundIcons.SpeakerMuted;

        /// <summary>The icon's Image (tests).</summary>
        public Image Icon => iconImage;

        /// <summary>The icon's mute button (tests).</summary>
        public Button MuteButton => iconButton;

        /// <summary>Re-reads the stored level (panel opened, reset, another screen changed it).</summary>
        public void Refresh()
        {
            Show(read != null ? read() : value);
        }

        /// <summary>Per frame: the fill follows the human's color.</summary>
        public void Tick()
        {
            fillImage.color = Palette.ColorAt(Palette.HumanColor);
        }

        /// <summary>Shows or hides the keyboard focus ring around the knob.</summary>
        public void SetFocused(bool focused)
        {
            if (focusRing.gameObject.activeSelf != focused) focusRing.gameObject.SetActive(focused);
        }

        /// <summary>Sets the level as the player would (snapped, stored, shown).</summary>
        public void SetValue(float level)
        {
            float v = AudioLevels.Snap(level);
            if (!AudioLevels.IsMuted(v)) restoreLevel = v;
            if (Mathf.Abs(v - value) < AudioLevels.Step * 0.5f && Mathf.Abs(v - (read != null ? read() : v)) < AudioLevels.Step * 0.5f)
            {
                Show(v);
                return;
            }
            write?.Invoke(v);
            Show(v);
        }

        /// <summary>One keyboard step (direction -1 or +1, KeyStep each).</summary>
        public void Step(int direction)
        {
            if (direction == 0) return;
            SetValue(value + Mathf.Sign(direction) * KeyStep);
            released?.Invoke();
        }

        /// <summary>The icon button: mute, or bring back the level from before the mute (full level when there is none).</summary>
        public void ToggleMute()
        {
            if (!AudioLevels.IsMuted(value))
            {
                restoreLevel = value;
                SetValue(0f);
            }
            else SetValue(AudioLevels.IsMuted(restoreLevel) ? 1f : restoreLevel);
        }

        /// <summary>The level under a screen point (pointer events), or -1 when the point cannot be mapped.</summary>
        internal float LevelAt(Vector2 screenPoint, Camera eventCamera)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(track, screenPoint, eventCamera, out Vector2 local)) return -1f;
            return Mathf.Clamp01((local.x - track.rect.xMin) / Mathf.Max(1f, track.rect.width));
        }

        internal void OnPointerLevel(float level)
        {
            if (level < 0f) return;
            SetValue(level);
        }

        internal void OnPointerReleased()
        {
            released?.Invoke();
        }

        /// <summary>The control answers the pointer: every CanvasGroup above it is interactable (the reset dialog blocks it).</summary>
        internal bool Interactable()
        {
            Transform t = track;
            while (t != null)
            {
                CanvasGroup g = t.GetComponent<CanvasGroup>();
                if (g != null)
                {
                    if (!g.interactable) return false;
                    if (g.ignoreParentGroups) return true;
                }
                t = t.parent;
            }
            return true;
        }

        private void Show(float level)
        {
            value = Mathf.Clamp01(float.IsNaN(level) ? 0f : level);
            if (!AudioLevels.IsMuted(value)) restoreLevel = value;
            float x = value * width;
            fill.sizeDelta = new Vector2(Mathf.Max(TrackHeight, x), TrackHeight);
            fill.gameObject.SetActive(!AudioLevels.IsMuted(value));
            knob.anchoredPosition = new Vector2(x, 0f);
            bool mutedIcon = SoundIcons.ShowsMuted(value);
            iconImage.sprite = mutedIcon ? SoundIcons.SpeakerMuted : SoundIcons.Speaker;
            iconImage.color = mutedIcon ? UiKit.WithAlpha(UiKit.Light, 0.6f) : UiKit.Light;
        }
    }

    /// <summary>Pointer input of a UiVolumeSlider: press jumps to the point, drag slides (no drag threshold), release reports.</summary>
    public sealed class UiSliderInput : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IInitializePotentialDragHandler
    {
        private UiVolumeSlider slider;
        private bool pressed;

        /// <summary>The slider last pressed by a pointer (SettingsPanel gives it the keyboard focus).</summary>
        public static UiVolumeSlider LastPressed { get; private set; }

        /// <summary>Pointer presses on any volume slider so far (SettingsPanel hides its keyboard focus ring on a new one).</summary>
        public static int PressCount { get; private set; }

        internal void Bind(UiVolumeSlider owner) => slider = owner;

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            eventData.useDragThreshold = false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (slider == null || !slider.Interactable()) return;
            pressed = true;
            LastPressed = slider;
            PressCount++;
            slider.OnPointerLevel(slider.LevelAt(eventData.position, eventData.pressEventCamera));
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (slider == null || !pressed || !slider.Interactable()) return;
            slider.OnPointerLevel(slider.LevelAt(eventData.position, eventData.pressEventCamera));
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!pressed) return;
            pressed = false;
            if (slider != null) slider.OnPointerReleased();
        }

        private void OnDisable()
        {
            pressed = false;
        }
    }
}
