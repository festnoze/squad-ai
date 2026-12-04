// A press held in place: calls Held once when a pointer (finger or mouse) stays down on this object for Seconds. The
// press is dropped when the pointer is released, leaves the object, or the object is disabled. It sits beside a Button
// without changing it: a short tap still clicks. Used by the country screen (EuropeScreen): holding the "Europe" title
// opens the hidden list of the bonus levels, the touch counterpart of typing "bonus" on a keyboard (rule v2.11).
using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace PainterIO.Runtime
{
    public sealed class UiHoldPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public const float DefaultSeconds = 0.8f;

        /// <summary>How long the pointer must stay down (unscaled seconds).</summary>
        public float Seconds = DefaultSeconds;

        /// <summary>Called once per press, when it has lasted Seconds.</summary>
        public Action Held;

        private float downAt = -1f;

        /// <summary>A press is being timed.</summary>
        public bool Pressing => downAt >= 0f;

        public void OnPointerDown(PointerEventData eventData) => downAt = Time.unscaledTime;

        public void OnPointerUp(PointerEventData eventData) => downAt = -1f;

        public void OnPointerExit(PointerEventData eventData) => downAt = -1f;

        private void OnDisable() => downAt = -1f;

        private void Update()
        {
            if (downAt < 0f || Time.unscaledTime - downAt < Seconds) return;
            downAt = -1f;
            Held?.Invoke();
        }
    }
}
