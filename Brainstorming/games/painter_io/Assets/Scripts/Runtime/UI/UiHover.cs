// Tells whether the pointer is over a UI object (a mouse hovering it, or a finger held on it): the EventSystem sends the
// enter and exit events to the raycast target this sits on. Used by the skill tree for the tooltip of a node. Clear()
// forgets the pointer when the screen closes, since a disabled canvas never gets the exit event.
using UnityEngine;
using UnityEngine.EventSystems;

namespace PainterIO.Runtime
{
    public sealed class UiHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        /// <summary>True between the pointer's enter and its exit.</summary>
        public bool Hovered { get; private set; }

        public void OnPointerEnter(PointerEventData eventData) => Hovered = true;

        public void OnPointerExit(PointerEventData eventData) => Hovered = false;

        public void Clear() => Hovered = false;

        private void OnDisable() => Hovered = false;
    }
}
