using System.IO;
using UnityEditor;
using System.Collections.Generic;
using UnityEngine;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Procedural forest-floor plants of the first build (hosta, longleaf, fireweed, lavender, white flower; Phase 3A replaces
    /// them with CC0 plants). Every leaf is an arched strip rooted on its stem, folded in a shallow V. One submesh.
    /// (The saplings moved to TreeGenerator in Phase 3B, with real CC0 leaves.)
    /// </summary>
    public static class FloraGenerator
    {
        public static readonly string[] PlantNames = { "Hosta", "Longleaf", "Fireweed", "Lavender", "WhiteFlower" };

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
            return SaveTexture(path, S, cv.px);
        }

        public static Texture2D SaveTexture(string path, int size, Color[] px)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.SetPixels(px); tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.alphaIsTransparency = true; ti.mipmapEnabled = true; ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = 0.5f;
            ti.wrapMode = TextureWrapMode.Clamp; ti.maxTextureSize = size;
            ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = size, format = TextureImporterFormat.ASTC_6x6 });
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
