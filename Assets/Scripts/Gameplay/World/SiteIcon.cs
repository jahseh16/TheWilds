using UnityEngine;
using UnityEngine.UI;

namespace Wilds.Gameplay
{
    // White line drawings on a 24-unit grid, using the default UI material.
    internal sealed class SiteIcon : MaskableGraphic
    {
        internal enum Symbol { Stick, Leaf, Stone, Log, Fire, Plus, Remove, Check, Bag, Sap, Cord, Axe, Spear, Reinforced, Drop, Lighter, Crouch, Torch }
        static readonly int[][] paths =
        {
            new[] { 3,19, 11,11, 12,5, 14,4, 14,9, 19,3, 21,5, 6,21, 3,19 },
            new[] { 3,21, 15,9, -1, 6,18, 5,14, 6,10, 10,6, 20,3, 19,13, 16,17, 12,19, 6,18 },
            new[] { 2,16, 5,9, 13,5, 19,8, 22,16, 18,19, 5,19, 2,16, -1, 5,9, 12,12, 19,8, -1, 12,12, 10,19 },
            new[] { 3,14, 13,4, 17,4, 21,8, 21,12, 11,21, 6,20, 3,17, 3,14, 7,12, 11,14, 12,18, 11,21 },
            new[] { 12,22, 7,20, 4,16, 4,11, 7,7, 8,12, 11,8, 11,2, 16,6, 20,12, 20,16, 17,20, 12,22,
                -1, 9,20, 9,17, 13,12, 15,17, 14,21 },
            new[] { 5,12, 19,12, -1, 12,5, 12,19 },
            new[] { 6,6, 18,18, -1, 6,18, 18,6 },
            new[] { 4,12, 10,18, 21,6 },
            new[] { 4,20, 4,9, 7,5, 17,5, 20,9, 20,20, 18,22, 6,22, 4,20, -1, 9,5, 9,2, 15,2, 15,5,
                -1, 7,21, 7,14, 17,14, 17,21, -1, 9,9, 15,9 },
            new[] { 12,2, 5,13, 5,17, 8,21, 16,21, 19,17, 19,13, 12,2, -1, 9,14, 9,16, 11,18 },
            new[] { 4,21, 4,9, 7,4, 12,3, 18,5, 20,10, 18,15, 14,17, 9,16, 7,11, 9,7, 14,7,
                16,10, 14,13, 11,13, 11,10, -1, 19,13, 19,20, 22,21 },
            new[] { 3,20, 16,4, 18,6, 6,22, 3,20, -1, 10,6, 14,2, 22,9, 19,13, 10,6 },
            new[] { 3,21, 15,9, -1, 13,8, 21,3, 17,11, 13,8, -1, 10,10, 14,14 },
            new[] { 3,20, 16,4, 18,6, 6,22, 3,20, -1, 10,6, 14,2, 22,9, 19,13, 10,6,
                -1, 6,14, 11,17, -1, 8,11, 13,14 },
            new[] { 12,3, 12,16, -1, 6,10, 12,16, 18,10, -1, 4,21, 20,21 },
            new[] { 8,12, 19,12, 19,22, 8,22, 8,12, 3,10, 4,5, 8,6, 8,12, -1, 11,12, 11,9, 17,9, 17,12,
                -1, 14,9, 12,6, 15,2, 17,6, 14,9 },
            new[] { 16,7, 14,5, 14,3, 16,1, 19,2, 20,5, 18,7, 16,7, -1, 14,7, 10,8, 5,15, 14,14, 17,21, 21,21,
                -1, 5,15, 10,18, 6,21, 2,21, -1, 11,9, 14,12, 21,12 },
            new[] { 6,22, 11,11, 15,13, 8,22, 6,22, -1, 10,10, 17,13, -1, 11,9, 11,6, 16,2, 16,6, 21,4, 20,9, 17,11 }
        };
        Symbol symbol;
        public void Show(Symbol value)
        {
            if (symbol == value) return;
            symbol = value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var path = paths[(int)symbol];
            var rect = rectTransform.rect;
            float unit = rect.width / 24f;
            Vector2 previous = default;
            bool connected = false;
            for (int i = 0; i < path.Length;)
            {
                if (path[i] < 0) { connected = false; i++; continue; }
                var p = rect.center + new Vector2(path[i++] - 12, 12 - path[i++]) * unit;
                if (connected)
                {
                    var along = (p - previous).normalized * unit * 0.92f;
                    var side = new Vector2(-along.y, along.x);
                    int n = mesh.currentVertCount;
                    mesh.AddVert(previous - along + side, color, Vector2.zero);
                    mesh.AddVert(p + along + side, color, Vector2.zero);
                    mesh.AddVert(p + along - side, color, Vector2.zero);
                    mesh.AddVert(previous - along - side, color, Vector2.zero);
                    mesh.AddTriangle(n, n + 1, n + 2);
                    mesh.AddTriangle(n, n + 2, n + 3);
                }
                previous = p;
                connected = true;
            }
        }
    }
}
