using UnityEngine;
using UnityEngine.EventSystems;

namespace Wilds.Gameplay
{
    internal sealed class MatStackButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        internal TouchUI Hud;
        internal ItemId Item;
        internal bool Remove;
        int? finger;
        float next;

        public void OnPointerDown(PointerEventData e)
        {
            if (finger.HasValue || e.button != PointerEventData.InputButton.Left) return;
            // Removing the last unit hides this slot synchronously. Set the finger
            // first so OnDisable can cancel it before the slot is reused.
            finger = e.pointerId;
            if (!Hud.ChangeSelection(Item, Remove)) finger = null;
            next = Time.unscaledTime + 0.38f;
        }

        void Update()
        {
            if (!finger.HasValue || Time.unscaledTime < next) return;
            if (!Hud.ChangeSelection(Item, Remove)) finger = null;
            next = Time.unscaledTime + 0.16f;
        }

        public void OnPointerUp(PointerEventData e) { if (finger == e.pointerId) finger = null; }
        public void OnPointerExit(PointerEventData e) => OnPointerUp(e);
        void OnDisable() => finger = null;
    }
}
