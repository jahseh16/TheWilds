using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Wilds
{
    public class VirtualJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public InputBridge input;
        public RectTransform knob;
        public float radius = 110f;
        RectTransform rt;
        bool held;

        void Awake() { rt = (RectTransform)transform; }

        public void OnPointerDown(PointerEventData e) { held = true; OnDrag(e); }

        // Safety net for a lost "pointer up" (focus change, OS gesture, editor quirks): if nothing is pressing the screen
        // any more, the stick goes back to the centre.
        void Update()
        {
            if (!held) return;
            bool pressing = Mouse.current != null && Mouse.current.leftButton.isPressed;
            var ts = Touchscreen.current;
            if (!pressing && ts != null)
                foreach (var t in ts.touches) if (t.press.isPressed) { pressing = true; break; }
            if (!pressing) ResetStick();
        }

        public void OnDrag(PointerEventData e)
        {
            if (!held) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, e.position, e.pressEventCamera, out var local);
            Vector2 v = Vector2.ClampMagnitude(local, radius);
            knob.anchoredPosition = v;
            input.UiMove = v / radius;
        }

        public void OnPointerUp(PointerEventData e) { ResetStick(); }

        void ResetStick()
        {
            held = false;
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
