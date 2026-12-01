using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace PainterIO.Runtime
{
    /// <summary>Owns pointers that started on the map, keeping taps, drags and pinches separate.</summary>
    public sealed class EuropeMapGestures : MonoBehaviour, IPointerDownHandler, IPointerUpHandler,
        IDragHandler, IInitializePotentialDragHandler
    {
        private sealed class Pointer
        {
            public Vector2 Start, Last;
            public bool Consumed;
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
            if (pointers.Count >= 2)
            {
                foreach (Pointer pointer in pointers.Values) pointer.Consumed = true;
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
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(area, previous, e.pressEventCamera, out Vector2 a) &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(area, e.position, e.pressEventCamera, out Vector2 b) &&
                area.rect.width > 0f && area.rect.height > 0f)
                map()?.Pan(new Vector2((b.x - a.x) / area.rect.width, (b.y - a.y) / area.rect.height));
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (!pointers.TryGetValue(e.pointerId, out Pointer pointer)) return;
            pointers.Remove(e.pointerId);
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

        public void Tick(float dt)
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            float direction = (keyboard.upArrowKey.isPressed ? 1f : 0f) - (keyboard.downArrowKey.isPressed ? 1f : 0f);
            if (direction != 0f) map()?.Zoom(direction * dt * 4f);
        }
    }
}
