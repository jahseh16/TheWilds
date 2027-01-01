using UnityEngine;
using UnityEngine.EventSystems;

namespace Wilds.Gameplay
{
    public sealed class TestMovementButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public HumanoidMovementTest target;
        public Vector2 direction;
        bool held;
        public void OnPointerDown(PointerEventData data) { held = true; target.HoldDirection(direction); }
        public void OnPointerUp(PointerEventData data) => Release();
        public void OnPointerExit(PointerEventData data) => Release();
        void OnDisable() => Release();
        void Release() { if (held && target != null) target.HoldDirection(Vector2.zero); held = false; }
    }
}
