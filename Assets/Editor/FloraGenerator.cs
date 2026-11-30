using System.Collections.Generic;
using UnityEngine;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Procedural young trees (saplings: cedar, maple, fig, azalea; 1.2-3 m) and forest-floor plants (hosta, longleaf,
    /// fireweed, lavender, white flower). Every leaf/spray is an arched strip rooted on its stem (nothing floats), folded in
    /// a shallow V, painted with a cell of a procedural atlas. Saplings: submesh 0 stem (bark), 1 foliage. Plants: 1 submesh.
    /// </summary>
    public static class FloraGenerator
    {
        public const int Cedar = 0, Maple = 1, Fig = 2, Azalea = 3;
        public static readonly string[] SaplingNames = { "Cedar", "Maple", "Fig", "Azalea" };
        public static readonly string[] PlantNames = { "Hosta", "Longleaf", "Fireweed", "Lavender", "WhiteFlower" };

        static Rect SapCell(int i) { return new Rect((i % 2) * 0.5f, (i / 2) * 0.5f, 0.5f, 0.5f); }
        static Rect FloraCell(int i) { return new Rect((i % 4) * 0.25f, (i / 4) * 0.25f, 0.25f, 0.25f); }

        // ---------- geometry ----------

        static void Frond(MeshGeo g, int sub, Vector3 root, float azimuth, float length, float rise, float bend, float width, Rect cell,
                          float height, float sway, float aoRoot = 0.45f, float aoTip = 1f, int segs = 4, float fold = 0.25f, bool leafShape = true)
        {
            var d = new Vector3(Mathf.Cos(azimuth), 0, Mathf.Sin(azimuth));
            var s = new Vector3(-d.z, 0, d.x);
            var p = root; float elev = rise, step = length / segs;
            int start = g.Count;
            for (int k = 0; k <= segs; k++)
            {
                float f = k / (float)segs;
                float w = width * (leafShape ? Mathf.Max(0.15f, Mathf.Sin(Mathf.PI * (0.12f + 0.88f * f)) * (1f - 0.25f * f)) : 1f);
                var t = d * Mathf.Cos(elev) + Vector3.up * Mathf.Sin(elev);
                var up = Vector3.Cross(t, s).normalized; if (up.y < 0) up = -up;
                float ao = Mathf.Lerp(aoRoot, aoTip, f);
                float sw = sway * Mathf.Pow(Mathf.Clamp01(p.y / Mathf.Max(0.1f, height)), 2f) + sway * 0.4f * f;
                float u = cell.x + cell.width * (0.02f + 0.96f * f);
                for (int side = -1; side <= 1; side++)
                {
                    var pos = p + s * (side * w * 0.5f) - up * (Mathf.Abs(side) * fold * w * 0.5f);
                    var nrm = (up * 0.8f + s * side * 0.3f + t * 0.1f).normalized;
                    g.Vtx(pos, nrm, new Vector2(u, cell.y + cell.height * (0.04f + 0.92f * (side + 1) * 0.5f)), ao, sw);
                }
                p += t * step; elev -= bend / segs;
            }
            for (int k = 0; k < segs; k++)
            {
                int a = start + k * 3, b = a + 3;
                g.Tri(sub, a, b, a + 1); g.Tri(sub, a + 1, b, b + 1); g.Tri(sub, a + 1, b + 1, a + 2); g.Tri(sub, a + 2, b + 1, b + 2);
            }
        }

        static void Stem(MeshGeo g, Vector3[] pts, float r0, float r1, int sides = 5)
        {
            int start = g.Count;
            for (int i = 0; i < pts.Length; i++)
            {
                float f = i / (pts.Length - 1f), r = Mathf.Lerp(r0, r1, f);
                for (int k = 0; k <= sides; k++)
                {
                    float a = 2f * Mathf.PI * k / sides;
                    var o = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    g.Vtx(pts[i] + o * r, o, new Vector2(k / (float)sides, pts[i].y * 1.5f), Mathf.Lerp(0.5f, 0.9f, f), 0.3f * f * f);
                }
            }
            int row = sides + 1;
            for (int i = 0; i < pts.Length - 1; i++)
                for (int k = 0; k < sides; k++)
                {
                    int a = start + i * row + k, b = a + 1, c = a + row, d = c + 1;
                    g.Tri(0, a, c, b); g.Tri(0, b, c, d);
                }
        }

        static Vector3 Along(Vector3[] pts, float f)
        {
            float x = f * (pts.Length - 1); int i = Mathf.Min((int)x, pts.Length - 2);
            return Vector3.Lerp(pts[i], pts[i + 1], x - i);
        }

        public static Mesh Sapling(int variant, string name)
        {
            var g = new MeshGeo(2);
            var rnd = new Rng(100 + variant);
            switch (variant)
            {
                case Cedar:
                {
                    var stem = new[] { Vector3.zero, new Vector3(0.02f, 1.1f, 0.01f), new Vector3(0.03f, 2.2f, 0.02f) };
                    Stem(g, stem, 0.04f, 0.008f);
                    for (int i = 0; i < 6; i++)
                    {
                        float y = 0.45f + i * 0.28f, len = 0.75f * (1f - i / 7f) + 0.15f;
                        for (int j = 0; j < 5; j++)
                            Frond(g, 1, Along(stem, y / 2.2f), i * 0.7f + j * 1.2566f + rnd.Range(-0.2f, 0.2f), len, -0.12f, 0.35f, 0.26f * len / 0.75f + 0.1f,
                                  SapCell(Cedar), 2.2f, 0.12f, 0.4f + 0.1f * i, 1f, 2, 0.15f, false);
                    }
                    for (int j = 0; j < 3; j++) Frond(g, 1, stem[2] - Vector3.up * 0.1f, j * 2.09f, 0.35f, 1.2f, 0.3f, 0.14f, SapCell(Cedar), 2.2f, 0.15f, 0.8f, 1f, 2, 0.1f, false);
                    break;
                }
                case Maple:
                {
                    var stem = new[] { Vector3.zero, new Vector3(0.05f, 0.8f, 0), new Vector3(0.12f, 1.6f, 0.04f), new Vector3(0.10f, 2.5f, 0.06f) };
                    Stem(g, stem, 0.035f, 0.01f);
                    int k = 0;
                    for (float y = 0.9f; y < 2.35f; y += 0.27f, k++)
                        Frond(g, 1, Along(stem, y / 2.5f), (k % 2 == 0 ? 0f : Mathf.PI) + k * 0.45f, 0.55f, 0.35f, 0.75f, 0.38f, SapCell(Maple), 2.5f, 0.14f, 0.5f, 1f, 3, 0.2f, false);
                    for (int j = 0; j < 4; j++) Frond(g, 1, stem[3], j * 1.57f + 0.3f, 0.42f, 1.0f, 0.6f, 0.34f, SapCell(Maple), 2.5f, 0.16f, 0.8f, 1f, 3, 0.2f, false);
                    break;
                }
                case Fig:
                {
                    for (int sIdx = 0; sIdx < 3; sIdx++)
                    {
                        float az = sIdx * 2.094f + 0.3f, lean = 0.35f;
                        var dir = new Vector3(Mathf.Cos(az) * Mathf.Sin(lean), Mathf.Cos(lean), Mathf.Sin(az) * Mathf.Sin(lean));
                        var stem = new[] { Vector3.zero, dir * 0.8f + Vector3.up * 0.05f, dir * 1.6f };
                        Stem(g, stem, 0.03f, 0.01f, 4);
                        for (int j = 0; j < 4; j++)
                            Frond(g, 1, Along(stem, 0.6f + 0.13f * j), az + j * 1.6f, 0.5f, 0.5f, 0.9f, 0.46f, SapCell(Fig), 1.6f, 0.13f, 0.55f, 1f, 3, 0.25f, false);
                    }
                    break;
                }
                default:
                {
                    var stem = new[] { Vector3.zero, new Vector3(0.08f, 0.4f, 0), new Vector3(-0.04f, 0.85f, 0.05f), new Vector3(0.05f, 1.4f, 0.02f) };
                    Stem(g, stem, 0.025f, 0.008f, 4);
                    for (int j = 0; j < 9; j++)
                        Frond(g, 1, Along(stem, 0.3f + 0.08f * j), j * 2.4f, 0.32f, 0.4f, 0.6f, 0.28f, SapCell(Azalea), 1.4f, 0.12f, 0.55f, 1f, 2, 0.15f, false);
                    break;
                }
            }
            return g.ToMesh(name);
        }

        public static Mesh Plant(int variant, string name)
        {
            var g = new MeshGeo(1);
            var rnd = new Rng(300 + variant);
            int n; float len, rise, bend, width, fold; bool leaf = true;
            switch (variant)
            {
                case 0: n = 8; len = 0.50f; rise = 1.15f; bend = 2.0f; width = 0.24f; fold = 0.30f; break;    // hosta
                case 1: n = 11; len = 0.75f; rise = 1.30f; bend = 2.3f; width = 0.09f; fold = 0.20f; break;   // longleaf
                case 2: n = 4; len = 1.10f; rise = 1.45f; bend = 0.25f; width = 0.20f; fold = 0f; leaf = false; break; // fireweed
                case 3: n = 10; len = 0.50f; rise = 1.30f; bend = 0.40f; width = 0.08f; fold = 0f; leaf = false; break; // lavender
                default: n = 6; len = 0.38f; rise = 1.30f; bend = 0.50f; width = 0.14f; fold = 0f; leaf = false; break; // white flower
            }
            float height = len * Mathf.Sin(rise) + 0.1f;
            for (int i = 0; i < n; i++)
            {
                float az = i * (6.283f / n) + rnd.Range(-0.3f, 0.3f);
                float l = len * rnd.Range(0.8f, 1.15f);
                Frond(g, 0, new Vector3(rnd.Range(-0.04f, 0.04f), 0, rnd.Range(-0.04f, 0.04f)), az, l, rise + rnd.Range(-0.12f, 0.08f), bend * rnd.Range(0.85f, 1.15f),
                      width, FloraCell(variant), height, 0.10f, 0.4f, 1f, leaf ? 4 : 3, fold, leaf);
            }
            return g.ToMesh(name);
        }

        // ---------- textures ----------

        class Canvas
        {
            public readonly Color[] px; public readonly int size;
            public Canvas(int size, Color bleed) { this.size = size; px = new Color[size * size]; for (int i = 0; i < px.Length; i++) px[i] = bleed; }
            public void Plot(int x, int y, Color c) { if (x >= 0 && y >= 0 && x < size && y < size) px[y * size + x] = c; }
            public void Line(float x0, float y0, float x1, float y1, Color c, float thick)
            {
                int steps = (int)(Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0)) * 1.5f) + 1;
                for (int k = 0; k <= steps; k++)
                {
                    float f = k / (float)steps, x = x0 + (x1 - x0) * f, y = y0 + (y1 - y0) * f;
                    Disc(x, y, thick * 0.5f, c);
                }
            }
            public void Disc(float cx, float cy, float r, Color c) { Ellipse(cx, cy, r, r, 0, c, 0); }
            public void Ellipse(float cx, float cy, float rx, float ry, float ang, Color c, float shade = 0.25f)
            {
                float ca = Mathf.Cos(ang), sa = Mathf.Sin(ang), m = Mathf.Max(rx, ry) + 1;
                for (int y = (int)(cy - m); y <= (int)(cy + m); y++)
                    for (int x = (int)(cx - m); x <= (int)(cx + m); x++)
                    {
                        float dx = x - cx, dy = y - cy, u = (dx * ca + dy * sa) / Mathf.Max(0.5f, rx), v = (-dx * sa + dy * ca) / Mathf.Max(0.5f, ry);
                        float d = u * u + v * v;
                        if (d > 1f) continue;
                        float k = 1f - shade * d;
                        Plot(x, y, new Color(c.r * k, c.g * k, c.b * k, 1f));
                    }
            }
        }

        static Color Vary(Rng r, Color a, Color b) { return Color.Lerp(a, b, r.Next()); }

        public static Texture2D SaplingAtlas(string path)
        {
            const int S = 512, C = 256;
            var cv = new Canvas(S, new Color(0.16f, 0.26f, 0.10f, 0f));
            var r = new Rng(9);
            // cell 0: cedar needle spray
            for (float x = 4; x < C - 6; x += 1.5f)
                for (int side = -1; side <= 1; side += 2)
                {
                    float u = x / C, len = 60f * (1f - 0.5f * u) * r.Range(0.75f, 1f), a = Mathf.Deg2Rad * r.Range(35f, 60f);
                    cv.Line(x, C * 0.5f, x + Mathf.Cos(a) * len, C * 0.5f + side * Mathf.Sin(a) * len, Vary(r, new Color(0.16f, 0.32f, 0.14f), new Color(0.30f, 0.46f, 0.20f)), 1.2f);
                }
            cv.Line(0, C * 0.5f, C - 8, C * 0.5f, new Color(0.35f, 0.24f, 0.14f), 3);
            // cell 1: maple twig with five-lobed leaves
            cv.Line(C + 2, C * 0.5f, 2 * C - 10, C * 0.5f, new Color(0.38f, 0.25f, 0.15f), 3);
            for (int i = 0; i < 6; i++)
            {
                float x = C + 30 + i * 37, side = i % 2 == 0 ? 1 : -1, cy = C * 0.5f + side * 50;
                var col = Vary(r, new Color(0.25f, 0.45f, 0.15f), new Color(0.50f, 0.52f, 0.16f));
                cv.Line(x - 10, C * 0.5f, x, cy, new Color(0.35f, 0.28f, 0.15f), 2);
                for (int l = 0; l < 5; l++) { float a = -1.2f + l * 0.6f + (side < 0 ? Mathf.PI : 0); cv.Ellipse(x + Mathf.Cos(a) * 16, cy + Mathf.Sin(a) * 16 * side, 18, 9, a, col); }
                cv.Disc(x, cy, 10, col);
            }
            // cell 2: fig - broad oval leaves
            cv.Line(2, C + C * 0.5f, C - 10, C + C * 0.5f, new Color(0.36f, 0.26f, 0.16f), 3);
            for (int i = 0; i < 5; i++)
            {
                float x = 34 + i * 44, side = i % 2 == 0 ? 1 : -1, cy = C + C * 0.5f + side * 52;
                var col = Vary(r, new Color(0.14f, 0.34f, 0.12f), new Color(0.22f, 0.42f, 0.16f));
                float a = side * 1.1f;
                cv.Ellipse(x, cy, 56, 30, a, col);
                cv.Line(x - Mathf.Cos(a) * 50, cy - Mathf.Sin(a) * 50, x + Mathf.Cos(a) * 50, cy + Mathf.Sin(a) * 50, col * 1.35f, 1.5f);
            }
            // cell 3: azalea - small leaves and pink-magenta flower clusters
            float bx = C, by = C;
            cv.Line(bx + 2, by + C * 0.5f, bx + C - 10, by + C * 0.5f, new Color(0.34f, 0.24f, 0.14f), 2.5f);
            for (int i = 0; i < 10; i++)
            {
                float x = bx + 18 + i * 22, side = i % 2 == 0 ? 1 : -1;
                cv.Ellipse(x, by + C * 0.5f + side * 30, 22, 11, side * 0.9f, Vary(r, new Color(0.18f, 0.38f, 0.14f), new Color(0.28f, 0.46f, 0.18f)));
            }
            for (int f = 0; f < 4; f++)
            {
                float cx = bx + 60 + f * 50, cy = by + C * 0.5f + (f % 2 == 0 ? 60 : -60);
                for (int p = 0; p < 6; p++) { float a = p * 1.047f; cv.Ellipse(cx + Mathf.Cos(a) * 14, cy + Mathf.Sin(a) * 14, 14, 9, a, Vary(r, new Color(0.88f, 0.30f, 0.62f), new Color(0.95f, 0.50f, 0.75f)), 0.15f); }
                cv.Disc(cx, cy, 6, new Color(0.95f, 0.85f, 0.40f));
            }
            return PineGenerator.SaveTexture(path, S, cv.px);
        }

        public static Texture2D FloraAtlas(string path)
        {
            const int S = 512, C = 128;
            var cv = new Canvas(S, new Color(0.20f, 0.32f, 0.12f, 0f));
            var r = new Rng(21);
            // 0 hosta: one broad leaf base -> tip with a pale midrib and veins
            {
                var col = new Color(0.24f, 0.44f, 0.16f);
                cv.Ellipse(C * 0.52f, C * 0.5f, C * 0.46f, C * 0.40f, 0, col, 0.35f);
                cv.Line(4, C * 0.5f, C - 6, C * 0.5f, new Color(0.55f, 0.65f, 0.35f), 2);
                for (int v = 1; v < 7; v++) { float x = v * 16; cv.Line(x, C * 0.5f, x + 14, C * 0.5f + 34, col * 1.25f, 1); cv.Line(x, C * 0.5f, x + 14, C * 0.5f - 34, col * 1.25f, 1); }
            }
            // 1 longleaf: long narrow leaf
            cv.Ellipse(C + C * 0.5f, C * 0.5f, C * 0.49f, C * 0.30f, 0, new Color(0.20f, 0.40f, 0.14f), 0.3f);
            cv.Line(C + 2, C * 0.5f, 2 * C - 4, C * 0.5f, new Color(0.40f, 0.55f, 0.25f), 1.5f);
            // 2 fireweed: stem, narrow leaves below, pink flowers on the upper 40 %
            {
                float ox = 2 * C;
                cv.Line(ox, C * 0.5f, ox + C - 4, C * 0.5f, new Color(0.30f, 0.38f, 0.16f), 3);
                for (int i = 0; i < 6; i++) { float x = ox + 8 + i * 11; cv.Ellipse(x + 6, C * 0.5f + (i % 2 == 0 ? 14 : -14), 14, 4, i % 2 == 0 ? 0.6f : -0.6f, new Color(0.22f, 0.40f, 0.15f)); }
                for (int i = 0; i < 14; i++) cv.Disc(ox + 76 + i * 3.4f, C * 0.5f + r.Range(-14, 14) * (1f - i / 16f), r.Range(4, 7), Vary(r, new Color(0.82f, 0.25f, 0.55f), new Color(0.92f, 0.45f, 0.70f)));
            }
            // 3 lavender: grey-green stem, purple tip
            {
                float ox = 3 * C;
                cv.Line(ox, C * 0.5f, ox + C - 4, C * 0.5f, new Color(0.42f, 0.50f, 0.36f), 3);
                for (int i = 0; i < 26; i++) cv.Disc(ox + 82 + i * 1.6f, C * 0.5f + r.Range(-9, 9), r.Range(3, 5), Vary(r, new Color(0.45f, 0.30f, 0.70f), new Color(0.60f, 0.45f, 0.85f)));
            }
            // 4 white flower: stem, two leaves, blossom at the tip
            {
                float oy = C;
                cv.Line(0, oy + C * 0.5f, C - 24, oy + C * 0.5f, new Color(0.30f, 0.45f, 0.18f), 3);
                cv.Ellipse(36, oy + C * 0.5f + 14, 18, 6, 0.5f, new Color(0.24f, 0.44f, 0.16f));
                cv.Ellipse(56, oy + C * 0.5f - 14, 18, 6, -0.5f, new Color(0.24f, 0.44f, 0.16f));
                for (int p = 0; p < 5; p++) { float a = p * 1.2566f; cv.Ellipse(C - 26 + Mathf.Cos(a) * 12, oy + C * 0.5f + Mathf.Sin(a) * 12, 12, 7, a, new Color(0.96f, 0.96f, 0.92f), 0.1f); }
                cv.Disc(C - 26, oy + C * 0.5f, 6, new Color(0.98f, 0.82f, 0.25f));
            }
            return PineGenerator.SaveTexture(path, S, cv.px);
        }
    }
}
