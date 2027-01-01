using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Wilds
{
    /// <summary>
    /// The feel of a menu button: under the pointer its plate and rim light up softly and the text leans in; pressed, it sinks.
    /// The click itself is the Button's. Built by MenuStyle.
    /// </summary>
    public class MenuButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        const float Speed = 9f;                  // 1/s: about a tenth of a second per change

        internal Button button;
        internal Image plate, rim;
        internal RectTransform label;
        internal Color idle, lit, down;
        internal float lean = 14f;

        CanvasGroup group;
        float hover, press, off = -1f;
        bool over, held;
        Vector2 labelHome;

        void Awake() { group = gameObject.AddComponent<CanvasGroup>(); }
        void Start() { if (label != null) labelHome = label.anchoredPosition; }
        void OnDisable() { over = held = false; hover = press = 0f; off = -1f; }

        public void OnPointerEnter(PointerEventData e) => over = true;
        public void OnPointerExit(PointerEventData e) => over = held = false;
        public void OnPointerDown(PointerEventData e) => held = true;
        public void OnPointerUp(PointerEventData e) { held = false; if (e is ExtendedPointerEventData x && x.pointerType == UIPointerType.Touch) over = false; }

        void Update()
        {
            bool on = button.interactable;
            float h = on && over ? 1f : 0f, p = on && held ? 1f : 0f, o = on ? 1f : 0.38f;
            if (h == hover && p == press && o == off) return;
            float d = Speed * Time.unscaledDeltaTime;
            hover = Mathf.MoveTowards(hover, h, d); press = Mathf.MoveTowards(press, p, d * 1.8f);
            off = off < 0f ? o : Mathf.MoveTowards(off, o, d);
            float k = hover * hover * (3f - 2f * hover);
            plate.color = Color.Lerp(Color.Lerp(idle, lit, k), down, press);
            rim.color = Color.Lerp(MenuStyle.Rim, MenuStyle.RimLit, Mathf.Max(k, press));
            if (label != null) label.anchoredPosition = labelHome + new Vector2(lean * k, 0f);
            transform.localScale = Vector3.one * (1f - 0.018f * press);
            group.alpha = off;
        }
    }
}
