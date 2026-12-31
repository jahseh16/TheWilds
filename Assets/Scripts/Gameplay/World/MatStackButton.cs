using UnityEngine;
using UnityEngine.EventSystems;

namespace Wilds.Gameplay
{
    internal sealed class MatStackButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        internal CraftingPanel Panel;
        internal ItemId Item;
        internal bool Remove;
        int? finger;
        float next;
        bool repeated;

        // A tap is a normal Button click. A hold repeats from the delay onward
        // and must not also apply a click on release.
        internal void Click()
        {
            if (!repeated) Panel.ChangeSelection(Item, Remove);
            repeated = false;
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (finger.HasValue || e.button != PointerEventData.InputButton.Left) return;
            repeated = false;
            finger = e.pointerId;
            next = Time.unscaledTime + 0.38f;
        }

        void Update()
        {
            if (!finger.HasValue || Time.unscaledTime < next) return;
            repeated = true;
            if (!Panel.ChangeSelection(Item, Remove)) finger = null;
            next = Time.unscaledTime + 0.16f;
        }

        public void OnPointerUp(PointerEventData e) { if (finger == e.pointerId) finger = null; }
        public void OnPointerExit(PointerEventData e) => OnPointerUp(e);
        void OnDisable() { finger = null; repeated = false; }
    }
}
