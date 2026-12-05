using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace PainterIO.Runtime
{
    /// <summary>
    /// Owns pointers that started on the map, keeping taps, drags and pinches separate: a tap selects (selectAt), a drag
    /// of one pointer turns the globe under it (EuropeMapView.Rotate) and flings it on release (EuropeMapView.Fling), a
    /// pinch zooms. A new touch stops a fling.
    /// </summary>
    public sealed class EuropeMapGestures : MonoBehaviour, IPointerDownHandler, IPointerUpHandler,
        IDragHandler, IInitializePotentialDragHandler
    {
        private sealed class Pointer
        {
            public Vector2 Start, Last;
            public bool Consumed;
            public bool Dragged;   // turned the globe (a release may fling it)
        }

        private const float DragThresholdPixels = 12f;
        private readonly Dictionary<int, Pointer> pointers = new Dictionary<int, Pointer>();
        private RectTransform area;
        private Func<EuropeMapView> map;
        private Action<PointerEventData> select;
        private float pinchDistance;

        public void Initialize(RectTransform rect, Func<EuropeMapView> getMap, Action<PointerEventData> selectAt)
        {
            area = rect;
            map = getMap;
            select = selectAt;
        }

        public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold = false;

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || area == null) return;
            pointers[e.pointerId] = new Pointer { Start = e.position, Last = e.position };
            map()?.StopFling();
            if (pointers.Count >= 2)
            {
                foreach (Pointer pointer in pointers.Values)
                {
                    pointer.Consumed = true;
                    pointer.Dragged = false;   // a pinch never ends in a fling
                }
                pinchDistance = Distance();
            }
        }

        public void OnDrag(PointerEventData e)
        {
            if (!pointers.TryGetValue(e.pointerId, out Pointer pointer)) return;
            Vector2 previous = pointer.Last;
            pointer.Last = e.position;
            if (pointers.Count >= 2)
            {
                float distance = Distance();
                if (pinchDistance > 1f && distance > 1f) map()?.Zoom(Mathf.Log(distance / pinchDistance) / 0.16f);
                pinchDistance = distance;
                return;
            }

            if (!pointer.Consumed && (e.position - pointer.Start).sqrMagnitude < DragThresholdPixels * DragThresholdPixels)
                return;
            if (!pointer.Consumed) previous = pointer.Start;
            pointer.Consumed = true;
            pointer.Dragged = true;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(area, previous, e.pressEventCamera, out Vector2 a) &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(area, e.position, e.pressEventCamera, out Vector2 b) &&
                area.rect.width > 0f && area.rect.height > 0f)
                map()?.Rotate(new Vector2((b.x - a.x) / area.rect.width, (b.y - a.y) / area.rect.height));
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (!pointers.TryGetValue(e.pointerId, out Pointer pointer)) return;
            pointers.Remove(e.pointerId);
            if (pointer.Dragged && pointers.Count == 0) map()?.Fling();
            if (!pointer.Consumed && pointers.Count == 0 &&
                RectTransformUtility.RectangleContainsScreenPoint(area, e.position, e.pressEventCamera)) select?.Invoke(e);
            pinchDistance = pointers.Count >= 2 ? Distance() : 0f;
        }

        private float Distance()
        {
            using (var iterator = pointers.Values.GetEnumerator())
            {
                if (!iterator.MoveNext()) return 0f;
                Vector2 first = iterator.Current.Last;
                return iterator.MoveNext() ? Vector2.Distance(first, iterator.Current.Last) : 0f;
            }
        }

        public void ResetPointers()
        {
            pointers.Clear();
            pinchDistance = 0f;
        }

        private void OnDisable() => ResetPointers();

        /// <summary>Zoom steps of one notch of the mouse wheel (EuropeMapView.Zoom: a step is 16 % of the view size).</summary>
        public const float WheelStepsPerNotch = 1.5f;
        /// <summary>A wheel turned fast counts for at most this many notches in one frame.</summary>
        public const float MaxWheelNotches = 3f;

        /// <summary>
        /// The zoom steps for a mouse wheel reading (Mouse.scroll.y of one frame): up zooms in. A notch reads 120 on a
        /// mouse wheel; smaller readings (a touchpad, a platform that reports lines) count as notches themselves.
        /// </summary>
        public static float WheelSteps(float scrollY)
        {
            if (float.IsNaN(scrollY) || scrollY == 0f) return 0f;
            float notches = Mathf.Abs(scrollY) >= 20f ? scrollY / 120f : scrollY;
            return Mathf.Clamp(notches, -MaxWheelNotches, MaxWheelNotches) * WheelStepsPerNotch;
        }

        /// <summary>Speed of the camera tilt while an arrow key is held, in degrees per second.</summary>
        public const float TiltDegreesPerSecond = 40f;

        public void Tick(float dt)
        {
            // PC: the mouse wheel zooms while the cursor is over the map.
            Mouse mouse = Mouse.current;
            if (mouse != null && area != null)
            {
                float steps = WheelSteps(mouse.scroll.ReadValue().y);
                if (steps != 0f && RectTransformUtility.RectangleContainsScreenPoint(area, mouse.position.ReadValue(), null)) map()?.Zoom(steps);
            }
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            // PC: the up and down arrows tilt the camera (up: a lower view, toward the horizon; down: back to the top view).
            // The zoom stays on the mouse wheel and the pinch.
            float direction = (keyboard.upArrowKey.isPressed ? 1f : 0f) - (keyboard.downArrowKey.isPressed ? 1f : 0f);
            if (direction != 0f) map()?.TiltBy(direction * dt * TiltDegreesPerSecond);
        }
    }
}
