using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Wilds
{
    /// <summary>
    /// The one look of every HUD button: a dark translucent circle or pill with a thin translucent white rim. The shapes are
    /// 9-sliced, so the same sprite is a circle in a square rect and a pill in a wide one. Built once and shared.
    /// </summary>
    public static class HudStyle
    {
        // Designed as rgba(15, 18, 22, 0.45). The project blends in linear space, where a dark layer covers less than in a design
        // tool (sRGB blending): alpha 0.68 gives the look of 0.45 there and keeps the white icons readable over sky and snow.
        public static readonly Color Fill = new Color(15f / 255f, 18f / 255f, 22f / 255f, 0.68f);
        public static readonly Color Rim = new Color(1f, 1f, 1f, 0.25f);
        static readonly Color Pressed = new Color(1f, 1f, 1f, 0.30f);
        const float RimWidth = 1.5f;
        const int FillSize = 256;

        static Sprite fill, holdRing;
        internal static Sprite HoldRing => holdRing ? holdRing : holdRing = Shape(112, 5);
        static readonly Dictionary<int, Sprite> rims = new Dictionary<int, Sprite>();   // one per height: the rim keeps its width

        /// <summary>Paints a non-interactive shape. Call it once the rect has its final size.</summary>
        public static void Paint(Image im, Color color)
        {
            var r = im.rectTransform;
            int h = Mathf.RoundToInt(Mathf.Min(r.sizeDelta.x, r.sizeDelta.y) * 0.5f) * 2;
            if (!fill) fill = Shape(FillSize, 0f);
            im.sprite = fill; im.type = Image.Type.Sliced; im.pixelsPerUnitMultiplier = FillSize / (float)h; im.color = color;

            if (!rims.TryGetValue(h, out var rim) || !rim) rims[h] = rim = Shape(h, RimWidth);
            var go = new GameObject("Rim", typeof(RectTransform), typeof(Image));
            var rr = (RectTransform)go.transform; rr.SetParent(r, false); rr.SetAsFirstSibling();
            rr.anchorMin = Vector2.zero; rr.anchorMax = Vector2.one; rr.offsetMin = rr.offsetMax = Vector2.zero;
            var ri = go.GetComponent<Image>(); ri.sprite = rim; ri.type = Image.Type.Sliced; ri.color = Rim; ri.raycastTarget = false;
        }

        /// <summary>Paints a button; it lights up while pressed.</summary>
        public static void Paint(Button b)
        {
            Paint((Image)b.targetGraphic, Color.white);                          // the tint below carries the colour
            var c = b.colors;
            c.normalColor = c.highlightedColor = c.selectedColor = Fill; c.pressedColor = Pressed;
            c.disabledColor = new Color(Fill.r, Fill.g, Fill.b, Fill.a * 0.5f); c.fadeDuration = 0.06f;
            b.colors = c;
        }

        /// <summary>White antialiased disc (stroke 0) or ring of n pixels, sliced through its centre.</summary>
        static Sprite Shape(int n, float stroke)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            float c = (n - 1) * 0.5f, edge = n * 0.5f - 0.5f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    float a = stroke > 0f ? stroke * 0.5f + 0.5f - Mathf.Abs(d - (edge - stroke * 0.5f)) : edge - d + 0.5f;
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
                }
            tex.SetPixels32(px); tex.Apply(true, true);                                   // mipmaps: the big disc is also drawn as small pills
            float b = n / 2 - 1;
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }
    }
}
