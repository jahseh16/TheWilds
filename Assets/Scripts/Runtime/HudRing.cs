using UnityEngine;
using UnityEngine.UI;

namespace Wilds
{
    /// <summary>
    /// The rim of a HUD button as geometry, so only the pixels of the line are blended (a sprite blends the whole square,
    /// almost all of it transparent). A circle in a square rect, a pill in a wide one; both edges fade over one unit.
    /// </summary>
    internal sealed class HudRing : MaskableGraphic
    {
        // units inwards from the outer edge, and the opacity there: the profile of the 1.5 unit ring sprite it replaces
        static readonly float[] Inset = { 0f, 1f, 1.5f, 2.5f };
        static readonly float[] Opacity = { 0f, 1f, 1f, 0f };

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            float radius = Mathf.Min(rect.width, rect.height) * 0.5f;
            if (radius <= Inset[Inset.Length - 1]) return;
            var half = new Vector2(rect.width * 0.5f - radius, rect.height * 0.5f - radius);    // the straight part of a pill
            int quarter = Mathf.Clamp(Mathf.CeilToInt(radius / 8f), 6, 18);                     // segments per quarter circle
            int points = 4 * (quarter + 1), rings = Inset.Length;

            for (int q = 0; q < 4; q++)
            {
                var centre = rect.center + new Vector2(q == 0 || q == 3 ? half.x : -half.x, q < 2 ? half.y : -half.y);
                for (int i = 0; i <= quarter; i++)
                {
                    float a = (q + (float)i / quarter) * Mathf.PI * 0.5f;
                    var direction = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    for (int k = 0; k < rings; k++)
                    {
                        var tint = color;
                        tint.a *= Opacity[k];
                        mesh.AddVert(centre + direction * (radius - Inset[k]), tint, Vector2.zero);
                    }
                }
            }
            for (int p = 0; p < points; p++)
            {
                int here = p * rings, next = (p + 1) % points * rings;
                for (int k = 0; k < rings - 1; k++)
                {
                    mesh.AddTriangle(here + k, next + k, next + k + 1);
                    mesh.AddTriangle(here + k, next + k + 1, here + k + 1);
                }
            }
        }
    }
}
