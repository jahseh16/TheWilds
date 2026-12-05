using UnityEngine;
using UnityEngine.EventSystems;

namespace Wilds
{
    /// <summary>Tells InputBridge while a touch button is held down (automatic weapons keep firing).</summary>
    public class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public InputBridge input;
        public void OnPointerDown(PointerEventData e) { if (input != null) input.UiHitHeld = true; }
        public void OnPointerUp(PointerEventData e) { if (input != null) input.UiHitHeld = false; }
        void OnDisable() { if (input != null) input.UiHitHeld = false; }
    }
}
