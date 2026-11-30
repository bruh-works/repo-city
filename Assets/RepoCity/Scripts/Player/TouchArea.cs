using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace RepoCity
{
    /// <summary>A part of the phone's controls (TouchControls) that a finger works: down, drag and up, with no drag
    /// threshold, so a stick or a look drag follows the thumb from its first movement.</summary>
    public class TouchArea : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IInitializePotentialDragHandler
    {
        public Action<PointerEventData> down, up, drag;
        public void OnPointerDown(PointerEventData e) => down?.Invoke(e);
        public void OnPointerUp(PointerEventData e) => up?.Invoke(e);
        public void OnDrag(PointerEventData e) => drag?.Invoke(e);
        public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold = false;
    }
}
