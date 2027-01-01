using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Wilds
{
    /// <summary>
    /// The look of the menus: near-black translucent plates over the forest, bone-white letters, stone-grey notes, moss green
    /// for what is ready and dark blood red only for the main action and errors. Thin rims, no rounded corners. The two fonts
    /// are those of the crafting mat (Saira Stencil for titles and numbers, Barlow Condensed for the rest).
    /// </summary>
    public static class MenuStyle
    {
        public static readonly Color Bone = new Color32(232, 226, 208, 255);
        public static readonly Color Stone = new Color32(158, 160, 148, 255);
        public static readonly Color Moss = new Color32(134, 156, 104, 255);
        public static readonly Color Blood = new Color32(106, 26, 20, 235), BloodLit = new Color32(146, 38, 28, 250), BloodDown = new Color32(74, 16, 12, 255);
        public static readonly Color Alarm = new Color32(226, 110, 88, 255);
        public static readonly Color Plate = new Color32(9, 12, 10, 205), PlateLit = new Color32(38, 47, 37, 220), PlateDown = new Color32(4, 6, 5, 235);
        public static readonly Color Rim = new Color32(214, 208, 182, 46), RimLit = new Color32(232, 226, 200, 150);

        static Font stencil, condensed;
        static Sprite frame;
        static Texture2D shade;

        public static Font Stencil => stencil ? stencil : stencil = Load("SairaStencilOne-Regular");
        public static Font Condensed => condensed ? condensed : condensed = Load("BarlowCondensed-SemiBold");
        static Font Load(string n) { var f = Resources.Load<Font>("Crafting/" + n); return f ? f : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }

        /// <summary>A square outline two units thick, sliced: the same for every size.</summary>
        static Sprite Frame
        {
            get
            {
                if (frame) return frame;
                const int n = 16;
                var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                        px[y * n + x] = new Color32(255, 255, 255, (byte)(x < 2 || y < 2 || x >= n - 2 || y >= n - 2 ? 255 : 0));
                t.SetPixels32(px); t.Apply(false, true);
                return frame = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, Vector4.one * 6f);
            }
        }

        /// <summary>The dark over the forest: nearly black on the side of the buttons, open to the other side, closed at the corners.
        /// One small texture, drawn once.</summary>
        public static Texture2D Shade
        {
            get
            {
                if (shade) return shade;
                const int w = 128, h = 64;
                shade = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float u = x / (w - 1f), v = y / (h - 1f) * 2f - 1f;
                        float left = 0.96f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 0.72f, u)));
                        float edge = 0.62f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Sqrt(Mathf.Pow(Mathf.Max(0f, u * 2f - 1f), 2f) + v * v) - 0.45f));
                        float a = 1f - (1f - left) * (1f - edge) * 0.74f;
                        px[y * w + x] = new Color32(5, 8, 7, (byte)(a * 255f));
                    }
                shade.SetPixels32(px); shade.Apply(false, true);
                return shade;
            }
        }

        // ---------- pieces; positions are from the left middle of the parent unless an anchor is given ----------

        static readonly Vector2 LeftMiddle = new Vector2(0f, 0.5f);

        public static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h, Vector2? anchor = null, Vector2? pivot = null)
        {
            var r = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = anchor ?? LeftMiddle; r.pivot = pivot ?? anchor ?? LeftMiddle;
            r.anchoredPosition = new Vector2(x, y); r.sizeDelta = new Vector2(w, h);
            return r;
        }

        public static RectTransform Fill(Transform parent, string name)
        {
            var r = Rect(parent, name, 0, 0, 0, 0);
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
            return r;
        }

        public static Image Bar(Transform parent, float x, float y, float w, float h, Color c)
        {
            var im = Rect(parent, "Bar", x, y, w, h).gameObject.AddComponent<Image>();
            im.color = c; im.raycastTarget = false;
            return im;
        }

        public static Text Label(Transform parent, string text, float x, float y, float w, float h, int size, Color color, bool title = false, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var t = Rect(parent, "Text", x, y, w, h).gameObject.AddComponent<Text>();
            t.font = title ? Stencil : Condensed; t.fontSize = size; t.color = color; t.alignment = align; t.text = text;
            t.raycastTarget = false; t.supportRichText = false; t.alignByGeometry = title;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        /// <summary>A screen title over a thin line that starts in blood red.</summary>
        public static Text Heading(Transform parent, string text, float y, float w, int size)
        {
            var t = Label(parent, text, 0, y, w + 200, size * 1.2f, size, Bone, true);
            float line = y - size * 0.78f;
            Bar(parent, 0, line, w, 2, Rim); Bar(parent, 0, line, 96, 5, BloodLit);
            return t;
        }

        static Image Outline(Transform parent)
        {
            var im = Fill(parent, "Rim").gameObject.AddComponent<Image>();
            im.sprite = Frame; im.type = Image.Type.Sliced; im.fillCenter = false; im.color = Rim; im.raycastTarget = false;
            return im;
        }

        public static Image Box(Transform parent, string name, float x, float y, float w, float h, Color color, Vector2? anchor = null)
        {
            var im = Rect(parent, name, x, y, w, h, anchor).gameObject.AddComponent<Image>();
            im.color = color; im.raycastTarget = false;
            Outline(im.transform);
            return im;
        }

        /// <summary>A button. With a note it reads from the left ("CREAR SALA ... Mismo Wi-Fi"), without one it is centred.</summary>
        public static Button Button(Transform parent, string text, string note, float x, float y, float w, float h, int size, bool main, UnityAction click, Vector2? anchor = null, bool numeric = false)
        {
            var r = Rect(parent, text, x, y, w, h, anchor);
            // press scales from the middle, wherever the button is anchored
            r.anchoredPosition += new Vector2((0.5f - r.pivot.x) * w, (0.5f - r.pivot.y) * h); r.pivot = new Vector2(0.5f, 0.5f);
            var plate = r.gameObject.AddComponent<Image>(); plate.color = main ? Blood : Plate;
            var b = r.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.targetGraphic = plate;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(click);
            var feel = r.gameObject.AddComponent<MenuButton>();
            feel.button = b; feel.plate = plate; feel.rim = Outline(r);
            feel.idle = plate.color; feel.lit = main ? BloodLit : PlateLit; feel.down = main ? BloodDown : PlateDown;
            bool left = note != null;
            var t = Label(r, text, left ? 34 : 0, 0, left ? w * 0.6f : w, h, size, Bone, numeric, left ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
            feel.label = t.rectTransform; if (!left) feel.lean = 0f;
            if (!string.IsNullOrEmpty(note)) Label(r, note, w - 334, 0, 300, h, 27, main ? new Color(Bone.r, Bone.g, Bone.b, 0.72f) : Stone, false, TextAnchor.MiddleRight);
            return b;
        }

        public static InputField Field(Transform parent, string placeholder, float x, float y, float w, float h, int limit)
        {
            var box = Box(parent, "Campo", x, y, w, h, Plate); box.raycastTarget = true;
            var f = box.gameObject.AddComponent<InputField>();
            f.transition = Selectable.Transition.None; f.navigation = new Navigation { mode = Navigation.Mode.None };
            var hint = Label(box.transform, placeholder, 24, 0, w - 48, h, 32, new Color(Stone.r, Stone.g, Stone.b, 0.7f));
            var text = Label(box.transform, "", 24, 0, w - 48, h, 32, Bone);
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            f.textComponent = text; f.placeholder = hint; f.characterLimit = limit; f.lineType = InputField.LineType.SingleLine;
            f.customCaretColor = true; f.caretColor = Bone; f.selectionColor = new Color(Moss.r, Moss.g, Moss.b, 0.45f);
            return f;
        }
    }
}
