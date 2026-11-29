using UnityEngine;
using UnityEngine.EventSystems;

namespace Wilds
{
    public class VirtualJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public InputBridge input;
        public RectTransform knob;
        public float radius = 110f;
        RectTransform rt;

        void Awake() { rt = (RectTransform)transform; }

        public void OnPointerDown(PointerEventData e) { OnDrag(e); }

        public void OnDrag(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, e.position, e.pressEventCamera, out var local);
            Vector2 v = Vector2.ClampMagnitude(local, radius);
            knob.anchoredPosition = v;
            input.UiMove = v / radius;
        }

        public void OnPointerUp(PointerEventData e) { ResetStick(); }

        void ResetStick()
        {
            if (knob != null) knob.anchoredPosition = Vector2.zero;
            if (input != null) input.UiMove = Vector2.zero;
        }

        // Never leave the stick stuck: finger lifted, focus lost, app paused, or object disabled.
        void OnDisable() { ResetStick(); }
        void OnApplicationFocus(bool focus) { if (!focus) ResetStick(); }
        void OnApplicationPause(bool paused) { if (paused) ResetStick(); }
    }

    /// <summary>Drag anywhere on the right side of the screen to rotate the camera.</summary>
    public class LookArea : MonoBehaviour, IDragHandler
    {
        public InputBridge input;
        public float sensitivity = 0.12f;
        public void OnDrag(PointerEventData e) { input.UiLook += e.delta * sensitivity; }
    }
}
