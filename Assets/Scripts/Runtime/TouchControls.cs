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

    /// <summary>
    /// Drag anywhere on the right side of the screen to rotate the camera. The drag is measured in inches of finger travel
    /// (pixels / Screen.dpi), so the same swipe turns the view the same amount on any phone; it is a distance, not a speed,
    /// so it does not depend on the frame rate. CameraRig smooths the result.
    /// </summary>
    public class LookArea : MonoBehaviour, IDragHandler
    {
        public InputBridge input;
        public float degreesPerInch = 80f;       // a ~2.3 inch swipe (half of a phone held sideways) turns ~180 deg
        public float sensitivity = 1f;           // player setting multiplier
        public void OnDrag(PointerEventData e)
        {
            float dpi = Screen.dpi > 50f ? Screen.dpi : 400f;
            input.UiLook += e.delta * (degreesPerInch * sensitivity / dpi);
        }
    }
}
