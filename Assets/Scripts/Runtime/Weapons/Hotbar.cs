using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Wilds
{
    /// <summary>
    /// The local player's quick bar: 6 touch slots at the bottom centre. Slot 1 = empty hands (chop / mine), slots 2-6 hold
    /// weapons of the WeaponLibrary. Tapping a slot equips it at once (WeaponSystem.Equipped -> NetworkPlayer syncs it);
    /// the active slot has a bright border. "ARMAS (40)" opens a grid of every weapon in the library: tapping one puts it
    /// in the active slot (or slot 2 when the hands slot is active) to try it live. Keys 1-6 also pick a slot.
    /// Also draws the small crosshair in the screen centre while a firearm is out. One overlay canvas, built once.
    /// </summary>
    public class Hotbar : MonoBehaviour
    {
        public const int SlotCount = 6;
        static readonly string[] Defaults = { "American Pistol", "American AssaultRifle", "German SMG", "American Sniper", "Russian Machinegun" };
        static readonly Color SlotColor = new Color(0.10f, 0.11f, 0.10f, 0.70f);
        static readonly Color ActiveBorder = new Color(1f, 0.86f, 0.35f, 1f);
        static readonly Color IdleBorder = new Color(1f, 1f, 1f, 0.25f);

        WeaponSystem weapons;
        readonly int[] slots = new int[SlotCount];
        readonly Image[] borders = new Image[SlotCount];
        readonly Text[] labels = new Text[SlotCount];
        int active;
        GameObject panel, crosshair;
        TouchUI hud;
        Font font;

        public void Bind(WeaponSystem w)
        {
            weapons = w;
            slots[0] = -1;
            for (int i = 1; i < SlotCount; i++) slots[i] = Find(Defaults[i - 1], i - 1);
            hud = FindAnyObjectByType<TouchUI>();
            Build();
            Select(0);
        }

        int Find(string name, int fallback)
        {
            var lib = weapons.Library;
            for (int i = 0; i < lib.weapons.Count; i++) if (lib.weapons[i].displayName == name) return i;
            return Mathf.Min(fallback, weapons.Count - 1);
        }

        /// <summary>Makes slot s the active one and equips what it holds.</summary>
        public void Select(int s)
        {
            active = Mathf.Clamp(s, 0, SlotCount - 1);
            weapons.Equip(slots[active]);
            Refresh();
        }

        /// <summary>Puts library weapon w into the active slot (the hands slot stays hands: slot 2 is used then).</summary>
        public void Assign(int w)
        {
            if (active == 0) active = 1;
            slots[active] = w;
            Select(active);
        }

        void Refresh()
        {
            for (int i = 0; i < SlotCount; i++)
            {
                borders[i].color = i == active ? ActiveBorder : IdleBorder;
                labels[i].text = (i + 1) + "\n" + ShortName(slots[i]);
            }
            bool armed = weapons.Index >= 0;
            crosshair.SetActive(armed);
            if (hud != null) hud.SetHitLabel(armed ? "DISPARAR" : "GOLPEAR");
        }

        string ShortName(int w)
        {
            if (w < 0 || w >= weapons.Count) return "Manos";
            string n = weapons.Library.weapons[w].displayName;
            // "American AssaultRifle" -> "AssaultRifle" (the class reads better in a 120 px slot)
            int sp = n.IndexOf(' ');
            return sp > 0 && n.Length > 12 ? n.Substring(sp + 1) : n;
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            for (int i = 0; i < SlotCount; i++)
                if (kb[Key.Digit1 + i].wasPressedThisFrame) { Select(i); return; }
        }

        // ---------- UI ----------

        void Build()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var cgo = new GameObject("HotbarCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            cgo.transform.SetParent(transform, false);
            var canvas = cgo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 2;
            var scaler = cgo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 0.5f;
            var root = (RectTransform)cgo.transform;

            // slots: 6 x 116 px with 10 px gaps, bottom centre between the joystick and the action buttons
            const float size = 116f, gap = 10f;
            float x0 = -(SlotCount * size + (SlotCount - 1) * gap) * 0.5f + size * 0.5f;
            for (int i = 0; i < SlotCount; i++)
            {
                int s = i;
                var border = Box(root, "Slot " + (i + 1), new Vector2(0.5f, 0f), new Vector2(x0 + i * (size + gap), 16f + size * 0.5f), new Vector2(size, size), IdleBorder);
                border.pivot = new Vector2(0.5f, 0.5f);
                borders[i] = border.GetComponent<Image>();
                var inner = Box(border, "Fill", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size - 8f, size - 8f), SlotColor);
                inner.GetComponent<Image>().raycastTarget = false;
                labels[i] = Label(border, 20, Color.white);
                border.gameObject.AddComponent<Button>().onClick.AddListener(() => Select(s));
            }

            // ARMAS (40): top right, under HORA
            var lib = Box(root, "ArmasBtn", new Vector2(1f, 1f), new Vector2(-470f, -170f), new Vector2(300f, 80f), new Color(0.45f, 0.30f, 0.20f, 0.85f));
            Label(lib, 26, Color.white).text = "ARMAS (" + weapons.Count + ")";
            lib.gameObject.AddComponent<Button>().onClick.AddListener(() => panel.SetActive(!panel.activeSelf));

            // crosshair: a 6 px dot with a dark rim, centre of the screen (the shot ray goes through it)
            var ch = Box(root, "Crosshair", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(12f, 12f), new Color(0f, 0f, 0f, 0.55f));
            ch.GetComponent<Image>().raycastTarget = false;
            var dot = Box(ch, "Dot", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(6f, 6f), Color.white);
            dot.GetComponent<Image>().raycastTarget = false;
            crosshair = ch.gameObject;

            BuildPanel(root);
        }

        void BuildPanel(RectTransform root)
        {
            const int cols = 5; const float w = 300f, h = 66f, gap = 8f;
            int rows = Mathf.CeilToInt(weapons.Count / (float)cols);
            var p = Box(root, "Armeria", new Vector2(0.5f, 0.5f), Vector2.zero,
                        new Vector2(cols * (w + gap) + 40f, rows * (h + gap) + 130f), new Color(0.05f, 0.06f, 0.06f, 0.92f));
            panel = p.gameObject;
            var title = Label(p, 30, new Color(1f, 0.86f, 0.35f));
            var tr = title.rectTransform; tr.anchorMin = new Vector2(0f, 1f); tr.anchorMax = new Vector2(1f, 1f);
            tr.sizeDelta = new Vector2(0f, 60f); tr.anchoredPosition = new Vector2(0f, -36f);
            title.text = "ARMERÍA: toca un arma para ponerla en la casilla activa";
            var close = Box(p, "Cerrar", new Vector2(1f, 1f), new Vector2(-90f, -36f), new Vector2(150f, 52f), new Color(0.55f, 0.20f, 0.18f, 0.9f));
            Label(close, 24, Color.white).text = "CERRAR";
            close.gameObject.AddComponent<Button>().onClick.AddListener(() => panel.SetActive(false));

            float left = -(cols * (w + gap) - gap) * 0.5f + w * 0.5f;
            float top = p.sizeDelta.y * 0.5f - 80f - h * 0.5f;
            for (int i = 0; i < weapons.Count; i++)
            {
                int wi = i;
                var b = Box(p, "W" + i, new Vector2(0.5f, 0.5f), new Vector2(left + (i % cols) * (w + gap), top - (i / cols) * (h + gap)),
                            new Vector2(w, h), new Color(0.22f, 0.23f, 0.21f, 0.95f));
                Label(b, 22, Color.white).text = weapons.Library.weapons[i].displayName;
                b.gameObject.AddComponent<Button>().onClick.AddListener(() => { Assign(wi); panel.SetActive(false); });
            }
            panel.SetActive(false);
        }

        RectTransform Box(RectTransform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color c)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var r = (RectTransform)go.transform; r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = anchor; r.anchoredPosition = pos; r.sizeDelta = size;
            go.GetComponent<Image>().color = c;
            return r;
        }

        Text Label(RectTransform parent, int size, Color c)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(Text));
            var r = (RectTransform)go.transform; r.SetParent(parent, false);
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
            var t = go.GetComponent<Text>(); t.font = font; t.fontSize = size; t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleCenter; t.color = c; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }
    }
}
