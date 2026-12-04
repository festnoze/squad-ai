// Skill tree screen (designer request 2026-12-03): pan and zoom of the tree. Mobile: one finger drags the tree, two fingers
// pinch to zoom (toward their middle). Windows: the left OR the right mouse button held drags it, the wheel zooms toward the
// cursor. A tap or a left click on a node still opens its card: a pointer that moved less than DragThreshold is a tap; a
// pinch and a right button drag never select anything.
// The pattern of EuropeMapGestures (the Europe map): the component sits on the tree's viewport and owns the pointers that
// start on it, nodes included (a node is a Button, which has no drag handler, so its drags reach the viewport), and the
// wheel events over it (a node has no scroll handler either, so the scroll reaches the viewport too).
//
// Fix of 2026-12-03 (the designer saw no drag on Windows), three causes:
// - the pan was clamped "centred along an axis where the tree is smaller than the view": at the default zoom the tree
//   fits the view, so a drag moved nothing until the player zoomed in. ClampPan is now a soft limit (KeepShare);
// - the pointers were forgotten every frame: the Input System UI module keeps ONE PointerEventData per mouse (and per
//   touch) for its three buttons and swaps each button's state in and out of it, so after its update the object holds
//   the MIDDLE button's state (pointerDrag null) and the "released" test on it dropped the left button's pointer before
//   its next drag event. A pointer is now keyed by id and button and its release is read from the device (Tick);
// - the right button was ignored.
//
// SkillTreeView holds the math as pure static functions (EditMode tests): the clamps of the zoom and of the pan, the zoom
// toward a point, the tap / drag threshold, the wheel and the smoothing. Coordinates are the viewport's local space
// (origin at its centre); 'pan' is the content's anchoredPosition (the content is anchored at the viewport's centre with a
// centred pivot) and 'scale' its localScale.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace PainterIO.Runtime
{
    /// <summary>The pan and zoom math of the skill tree (pure functions, no Unity object).</summary>
    public static class SkillTreeView
    {
        /// <summary>The closest zoom (content scale): a node then spans about a quarter of a phone's width.</summary>
        public const float CloseUpScale = 2f;
        /// <summary>The zoom range is at least this wide (the close-up is at least this many times the whole-tree scale).</summary>
        public const float MinZoomRange = 1.5f;
        /// <summary>A tap becomes a drag past this distance: inches on a screen of known dpi, within pixel bounds.</summary>
        public const float DragInches = 0.06f, MinDragPixels = 12f, MaxDragPixels = 48f, UnknownDpiDragPixels = 16f;
        /// <summary>Zoom factor of one wheel step (EuropeMapGestures.WheelSteps: a notch is 1.5 steps).</summary>
        public const float ZoomPerWheelStep = 1.12f;
        /// <summary>How fast the wheel zoom and a fling settle (per second, exponential).</summary>
        public const float ZoomSharpness = 14f;
        /// <summary>Speed kept after one second of a fling (ScrollRect's default deceleration).</summary>
        public const float FlingDeceleration = 0.135f;
        /// <summary>A fling slower than this (units per second) stops.</summary>
        public const float FlingStop = 20f;
        /// <summary>
        /// The soft pan limit: on each axis the tree's bounds always cover at least this share of the view (all of the
        /// tree when it is smaller than that), so the tree can be dragged freely, at every zoom, but never lost.
        /// </summary>
        public const float KeepShare = 0.4f;

        /// <summary>The scale at which the whole content fits the view (the smaller of the two axes).</summary>
        public static float FitScale(Vector2 content, Vector2 view)
        {
            if (!(content.x > 0f) || !(content.y > 0f) || !(view.x > 0f) || !(view.y > 0f)) return 1f;
            return Mathf.Min(view.x / content.x, view.y / content.y);
        }

        /// <summary>
        /// The zoom range: from the scale where the whole tree fits (never above the default scale, so the default view
        /// can always be reached) to a comfortable close-up (CloseUpScale, and at least MinZoomRange times the minimum).
        /// </summary>
        public static void ScaleRange(float defaultScale, Vector2 content, Vector2 view, out float min, out float max)
        {
            min = Mathf.Min(defaultScale > 0f ? defaultScale : 1f, FitScale(content, view));
            max = Mathf.Max(CloseUpScale, min * MinZoomRange, defaultScale);
        }

        public static float ClampScale(float scale, float min, float max)
        {
            if (float.IsNaN(scale)) return min;
            return Mathf.Clamp(scale, min, Mathf.Max(min, max));
        }

        /// <summary>
        /// How far the pan may go from the centre along one axis: the scaled content [pan - extent / 2, pan + extent / 2]
        /// keeps an overlap of KeepShare x view with the view [-view / 2, view / 2] (all of the content when it is smaller
        /// than that), so the limit is (extent + view) / 2 - min(KeepShare x view, extent).
        /// </summary>
        public static float PanLimit(float content, float scale, float view)
        {
            float extent = Mathf.Max(0f, content * scale);
            return Mathf.Max(0f, (extent + view) * 0.5f - Mathf.Min(KeepShare * view, extent));
        }

        /// <summary>
        /// The soft pan limit (what a drag, a fling and a zoom keep): free as long as the tree's bounds still cover
        /// KeepShare of the view on each axis; no snap back toward the centre.
        /// </summary>
        public static Vector2 ClampPan(Vector2 pan, Vector2 content, float scale, Vector2 view)
        {
            float limitX = PanLimit(content.x, scale, view.x);
            float limitY = PanLimit(content.y, scale, view.y);
            float x = float.IsNaN(pan.x) ? 0f : Mathf.Clamp(pan.x, -limitX, limitX);
            float y = float.IsNaN(pan.y) ? 0f : Mathf.Clamp(pan.y, -limitY, limitY);
            return new Vector2(x, y);
        }

        /// <summary>
        /// The pan of the default view: along an axis where the scaled content is larger than the view, its edges stay
        /// outside the view's edges; along an axis where it is smaller, it is centred (the whole tree in view).
        /// </summary>
        public static Vector2 CoverPan(Vector2 pan, Vector2 content, float scale, Vector2 view)
        {
            float limitX = Mathf.Max(0f, (content.x * scale - view.x) * 0.5f);
            float limitY = Mathf.Max(0f, (content.y * scale - view.y) * 0.5f);
            float x = float.IsNaN(pan.x) ? 0f : Mathf.Clamp(pan.x, -limitX, limitX);
            float y = float.IsNaN(pan.y) ? 0f : Mathf.Clamp(pan.y, -limitY, limitY);
            return new Vector2(x, y);
        }

        /// <summary>
        /// The pan after zooming from 'scale' to 'newScale' so that the content point under 'focus' (viewport space) stays
        /// under it: the content point is (focus - pan) / scale, so the new pan is focus - (focus - pan) x newScale / scale.
        /// </summary>
        public static Vector2 ZoomAbout(Vector2 pan, float scale, float newScale, Vector2 focus)
        {
            if (!(scale > 0f)) return pan;
            return focus - (focus - pan) * (newScale / scale);
        }

        /// <summary>The content point (from the content's centre, content units) under a viewport point.</summary>
        public static Vector2 ContentPoint(Vector2 pan, float scale, Vector2 viewPoint)
        {
            return scale > 0f ? (viewPoint - pan) / scale : Vector2.zero;
        }

        /// <summary>The tap / drag threshold in pixels for a screen of that dpi (0 or unknown: UnknownDpiDragPixels).</summary>
        public static float DragThreshold(float dpi)
        {
            if (!(dpi > 1f) || float.IsInfinity(dpi)) return UnknownDpiDragPixels;
            return Mathf.Clamp(dpi * DragInches, MinDragPixels, MaxDragPixels);
        }

        /// <summary>True when a pointer that went down at 'start' and is now at 'current' (pixels) is a drag, not a tap.</summary>
        public static bool IsDrag(Vector2 start, Vector2 current, float threshold)
        {
            return (current - start).sqrMagnitude >= threshold * threshold;
        }

        /// <summary>The zoom factor of a raw mouse wheel reading (Mouse.scroll.y of one frame): above 1 zooms in, 1 for nothing.</summary>
        public static float WheelFactor(float scrollY)
        {
            float steps = EuropeMapGestures.WheelSteps(scrollY);
            return steps == 0f ? 1f : Mathf.Pow(ZoomPerWheelStep, steps);
        }

        /// <summary>
        /// The zoom factor of a wheel event measured in notches (BaseInputModule.ConvertPointerEventScrollDeltaToTicks of
        /// the scroll event's delta): up zooms in, at most EuropeMapGestures.MaxWheelNotches notches at once.
        /// </summary>
        public static float WheelTicksFactor(float ticks)
        {
            if (float.IsNaN(ticks) || ticks == 0f) return 1f;
            float notches = Mathf.Clamp(ticks, -EuropeMapGestures.MaxWheelNotches, EuropeMapGestures.MaxWheelNotches);
            return Mathf.Pow(ZoomPerWheelStep, notches * EuropeMapGestures.WheelStepsPerNotch);
        }

        /// <summary>The scale of a pinch whose fingers went from 'fromDistance' to 'toDistance' apart (unchanged for a degenerate pinch).</summary>
        public static float PinchScale(float scale, float fromDistance, float toDistance)
        {
            if (!(fromDistance > 1f) || !(toDistance > 1f)) return scale;
            return scale * toDistance / fromDistance;
        }

        /// <summary>One frame of an exponential approach of 'target' (frame rate independent).</summary>
        public static float Smooth(float current, float target, float sharpness, float dt)
        {
            if (!(dt > 0f)) return current;
            return Mathf.Lerp(current, target, 1f - Mathf.Exp(-sharpness * dt));
        }

        /// <summary>The fling velocity after dt seconds (it keeps FlingDeceleration of itself per second; zero below FlingStop).</summary>
        public static Vector2 Decelerate(Vector2 velocity, float dt)
        {
            if (!(dt > 0f)) return velocity;
            Vector2 v = velocity * Mathf.Pow(FlingDeceleration, dt);
            return v.sqrMagnitude < FlingStop * FlingStop ? Vector2.zero : v;
        }
    }

    /// <summary>Owns the pointers that start on the skill tree, keeping taps, drags and pinches separate; takes the wheel over it.</summary>
    public sealed class SkillTreeGestures : MonoBehaviour, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler,
        IEndDragHandler, IPointerUpHandler, IScrollHandler
    {
        private enum Source { Other, Device, Touch }

        private sealed class Pointer
        {
            public Vector2 Start, Last;
            public bool Consumed, Moved;
            public PointerEventData.InputButton Button;
            public Source Source;
            public int TouchId;
            public UnityEngine.InputSystem.Pointer Device;
            public PointerEventData Data;
            public GameObject Pressed;
        }

        private readonly Dictionary<int, Pointer> pointers = new Dictionary<int, Pointer>();
        private RectTransform area;
        private Func<bool> blocked;
        private Action<Vector2> panBy;
        private Action<float, Vector2> zoomAt;
        private Action<GameObject> tapOn;
        private Action<Vector2> fling;
        private float pinchDistance;
        private Vector2 pinchCentre;
        private Vector2 velocity;

        /// <summary>True while at least one pointer that started on the tree is held (the screen stops a fling).</summary>
        public bool Held => pointers.Count > 0;

        /// <summary>
        /// rect: the viewport (the area that takes the gestures). blocked: true while a popup is open (no gesture).
        /// panBy(delta): move the content by a viewport-space delta. zoomAt(factor, focus): zoom by a factor toward a
        /// viewport-space point (the wheel asks for a smooth zoom, a pinch for an immediate one, see WheelZoom).
        /// tapOn(object): a left press that moved a little (a drag started under the threshold) and was released: the
        /// screen opens the node under it (a press that did not move at all is a plain Button click).
        /// flingWith(velocity): a drag released while moving, viewport units per second.
        /// </summary>
        public void Initialize(RectTransform rect, Func<bool> isBlocked, Action<Vector2> panBy, Action<float, Vector2> zoomAt,
                               Action<GameObject> tapOn, Action<Vector2> flingWith)
        {
            area = rect;
            blocked = isBlocked;
            this.panBy = panBy;
            this.zoomAt = zoomAt;
            this.tapOn = tapOn;
            fling = flingWith;
        }

        /// <summary>True when the last zoomAt came from the mouse wheel (the screen eases it in).</summary>
        public bool WheelZoom { get; private set; }

        private bool Blocked => blocked != null && blocked();

        /// <summary>The left and the right button drag; the middle button is not a gesture of the tree.</summary>
        private static bool Drags(PointerEventData.InputButton button)
        {
            return button == PointerEventData.InputButton.Left || button == PointerEventData.InputButton.Right;
        }

        private static int Key(PointerEventData e) => e.pointerId * 4 + (int)e.button;

        public void OnInitializePotentialDrag(PointerEventData e)
        {
            // Every movement reaches OnDrag at once; this component tells a tap from a drag (SkillTreeView.IsDrag).
            e.useDragThreshold = false;
            if (!Drags(e.button) || area == null || Blocked) return;
            var pointer = new Pointer
            {
                Start = e.position, Last = e.position, Button = e.button, Pressed = e.pointerPressRaycast.gameObject, Data = e,
            };
            if (e is ExtendedPointerEventData ext)
            {
                if (ext.pointerType == UIPointerType.Touch)
                {
                    pointer.Source = Source.Touch;
                    pointer.TouchId = ext.touchId;
                }
                else if (ext.pointerType == UIPointerType.MouseOrPen && ext.device is UnityEngine.InputSystem.Pointer device)
                {
                    pointer.Source = Source.Device;
                    pointer.Device = device;
                }
            }
            // A right press never selects: its Button ignores it, and it never becomes a tap here.
            if (e.button != PointerEventData.InputButton.Left) pointer.Consumed = true;
            pointers[Key(e)] = pointer;
            velocity = Vector2.zero;
            if (pointers.Count >= 2)
            {
                // A pinch never selects: not by this component, and not by the Button of a node a finger rests on
                // without moving (the input module only clicks a pointer still eligible for a click).
                foreach (Pointer p in pointers.Values) p.Consumed = true;
                e.eligibleForClick = false;
                Pinch(out pinchDistance, out pinchCentre);
            }
        }

        public void OnBeginDrag(PointerEventData e)
        {
        }

        public void OnDrag(PointerEventData e)
        {
            if (!pointers.TryGetValue(Key(e), out Pointer pointer)) return;
            if (Blocked)
            {
                ResetPointers();
                return;
            }
            Vector2 previous = pointer.Last;
            pointer.Last = e.position;
            if (pointers.Count >= 2)
            {
                e.eligibleForClick = false;
                Pinch(out float distance, out Vector2 centre);
                if (pinchDistance > 1f && distance > 1f)
                {
                    WheelZoom = false;
                    zoomAt?.Invoke(distance / pinchDistance, pinchCentre);
                    panBy?.Invoke(centre - pinchCentre);
                }
                pinchDistance = distance;
                pinchCentre = centre;
                return;
            }

            bool beyond = SkillTreeView.IsDrag(pointer.Start, e.position, SkillTreeView.DragThreshold(Screen.dpi));
            if (pointer.Button == PointerEventData.InputButton.Left && !pointer.Consumed && !beyond) return;
            if (!pointer.Consumed || (pointer.Button != PointerEventData.InputButton.Left && !pointer.Moved))
            {
                // The first movement past the threshold (a right drag pans from its first movement): the drag starts from
                // the press point, so the tree follows the pointer exactly.
                previous = pointer.Start;
                pointer.Moved = true;
            }
            pointer.Consumed = true;
            if (ToLocal(previous, out Vector2 a) && ToLocal(e.position, out Vector2 b))
            {
                Vector2 delta = b - a;
                panBy?.Invoke(delta);
                float dt = Mathf.Max(1e-3f, Time.unscaledDeltaTime);
                velocity = Vector2.Lerp(velocity, delta / dt, 0.5f);
            }
        }

        public void OnEndDrag(PointerEventData e)
        {
            Release(e, true);
        }

        public void OnPointerUp(PointerEventData e)
        {
            // Only a press on the viewport itself (not on a node) gets here; a drag also ends in OnEndDrag.
            if (!e.dragging) Release(e, false);
        }

        /// <summary>The mouse wheel over the tree (over a node too: a Button has no scroll handler): zooms toward the pointer.</summary>
        public void OnScroll(PointerEventData e)
        {
            if (area == null || Blocked || !ToLocal(e.position, out Vector2 focus)) return;
            float ticks = e.scrollDelta.y;
            BaseInputModule module = EventSystem.current != null ? EventSystem.current.currentInputModule : null;
            if (module != null) ticks = module.ConvertPointerEventScrollDeltaToTicks(e.scrollDelta).y;
            float factor = SkillTreeView.WheelTicksFactor(ticks);
            if (factor == 1f) return;
            WheelZoom = true;
            zoomAt?.Invoke(factor, focus);
        }

        private void Release(PointerEventData e, bool mayTap)
        {
            if (!pointers.TryGetValue(Key(e), out Pointer pointer)) return;
            pointers.Remove(Key(e));
            if (pointers.Count == 0)
            {
                bool tap = !pointer.Consumed && mayTap && pointer.Button == PointerEventData.InputButton.Left;
                if (tap && !Blocked) tapOn?.Invoke(pointer.Pressed);
                else if (pointer.Consumed && velocity.sqrMagnitude > SkillTreeView.FlingStop * SkillTreeView.FlingStop) fling?.Invoke(velocity);
                velocity = Vector2.zero;
            }
            if (pointers.Count >= 2) Pinch(out pinchDistance, out pinchCentre);
            else pinchDistance = 0f;
        }

        /// <summary>The distance between the first two pointers and their middle, in viewport space.</summary>
        private void Pinch(out float distance, out Vector2 centre)
        {
            distance = 0f;
            centre = Vector2.zero;
            Vector2 first = Vector2.zero;
            int seen = 0;
            foreach (Pointer pointer in pointers.Values)
            {
                if (!ToLocal(pointer.Last, out Vector2 p)) continue;
                if (seen == 0) first = p;
                else
                {
                    distance = Vector2.Distance(first, p);
                    centre = (first + p) * 0.5f;
                    return;
                }
                seen++;
            }
            centre = first;
        }

        private bool ToLocal(Vector2 screen, out Vector2 local)
        {
            local = Vector2.zero;
            return area != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(area, screen, null, out local);
        }

        public void ResetPointers()
        {
            pointers.Clear();
            pinchDistance = 0f;
            velocity = Vector2.zero;
        }

        private void OnDisable() => ResetPointers();

        private readonly List<int> stale = new List<int>();

        /// <summary>
        /// Each frame (SkillTreeScreen.Tick): forgets the pointers released without an event reaching this component (a
        /// node pressed and released without moving: its Button clicked). The release is read from the device (the mouse
        /// button, the touch), never from the PointerEventData, which the input module shares between the three buttons
        /// of a pointer. A pointer of unknown origin (a test's own PointerEventData) ends when its drag handler is cleared.
        /// </summary>
        public void Tick(float dt)
        {
            stale.Clear();
            foreach (KeyValuePair<int, Pointer> kv in pointers)
            {
                if (!StillPressed(kv.Value)) stale.Add(kv.Key);
            }
            for (int k = 0; k < stale.Count; k++) pointers.Remove(stale[k]);
            if (pointers.Count < 2) pinchDistance = 0f;
        }

        private static bool StillPressed(Pointer pointer)
        {
            switch (pointer.Source)
            {
                case Source.Device:
                {
                    if (pointer.Device == null || !pointer.Device.added) return false;
                    if (pointer.Device is Mouse mouse)
                        return pointer.Button == PointerEventData.InputButton.Right ? mouse.rightButton.isPressed : mouse.leftButton.isPressed;
                    return pointer.Device.press.isPressed;
                }
                case Source.Touch:
                {
                    Touchscreen screen = Touchscreen.current;
                    if (screen == null) return false;
                    foreach (var touch in screen.touches)
                    {
                        if (touch.touchId.ReadValue() == pointer.TouchId && touch.press.isPressed) return true;
                    }
                    return false;
                }
                default:
                    // Not from the Input System UI module (a test's own PointerEventData, not shared between buttons):
                    // released once its drag handler is cleared, as a module clears it on release.
                    return pointer.Data != null && pointer.Data.pointerDrag != null;
            }
        }
    }
}
