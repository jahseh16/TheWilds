using System.IO;
using UnityEditor;
using UnityEngine;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Tall conifers in the style of The Forest (16-24 m): a straight tapered trunk on a flared stump and a crown of 7-9
    /// whorls of down-swept branches. Every branch is an inverted-V card of needles along a drooping axis rooted inside the
    /// trunk (nothing floats), with two side twigs. AO is baked per vertex (dark near the trunk and in the lower whorls),
    /// the wind weight grows towards the tips and the top. Submesh 0 = bark, 1 = needles.
    ///  LOD0 (~1.4k tris): full branches with twigs, gaps between the arms (sky shows through).
    ///  LOD1 (~350 tris): 7 single-segment branches per whorl over a dark opaque core cone.
    ///  LOD2 (~60 tris): real 3D tiers of ragged drooping cones and a thin trunk - never a flat billboard.
    /// </summary>
    public static class PineGenerator
    {
        public struct Spec
        {
            public float height, baseRadius, crownBase, crownRadius, droop; public int tiers, branches, seed;
            public float RadiusAt(float y)
            {
                if (y <= StumpTop) return baseRadius * 1.04f;
                float t = Mathf.Clamp01((y - StumpTop) / (height - StumpTop));
                return baseRadius * (1f - t) + 0.03f * t;
            }
        }

        public const float StumpTop = 0.45f, StumpBury = 0.35f;
        const float Tilt = 0.56f;                       // the two halves of a branch card droop ~32 degrees

        public static readonly Spec[] Specs =
        {
            new Spec { height = 17.6f, baseRadius = 0.44f, crownBase = 6.2f, tiers = 7, branches = 14, crownRadius = 3.7f, droop = 0.44f, seed = 11 },
            new Spec { height = 20.8f, baseRadius = 0.52f, crownBase = 7.6f, tiers = 8, branches = 13, crownRadius = 4.2f, droop = 0.50f, seed = 23 },
            new Spec { height = 24.0f, baseRadius = 0.60f, crownBase = 9.2f, tiers = 9, branches = 12, crownRadius = 4.7f, droop = 0.54f, seed = 37 },
        };

        // needle texture layout (v): branch card 0.04..0.70 (twig axis at 0.37), opaque needle mat 0.78..1.0
        const float CardV0 = 0.04f, CardV1 = 0.70f, MatV0 = 0.80f, MatV1 = 0.98f;

        public static Mesh Build(int variant, int lod, string name)
        {
            var s = Specs[variant];
            var g = new MeshGeo(2);
            int sides = lod == 0 ? 7 : lod == 1 ? 5 : 3;
            if (lod < 2) Stump(g, s, sides);
            Trunk(g, s, sides, lod == 0 ? 4 : lod == 1 ? 2 : 1, lod == 2);
            if (lod == 2) FarCrown(g, s); else Crown(g, s, lod == 1);
            return g.ToMesh(name);
        }

        // ---------- bark ----------

        static void Tube(MeshGeo g, Spec s, int sides, float[] ys, float[] radii, float aoBottom, float aoTop)
        {
            float vScale = 1f / (Mathf.PI * s.baseRadius * 1.6f);
            int start = g.Count;
            for (int ri = 0; ri < ys.Length; ri++)
            {
                float r = radii[ri], y = ys[ri];
                float slope = ri + 1 < ys.Length ? (radii[ri] - radii[ri + 1]) / (ys[ri + 1] - y) : (radii[ri - 1] - radii[ri]) / (y - ys[ri - 1]);
                float ao = Mathf.Lerp(aoBottom, aoTop, ri / (ys.Length - 1f));
                for (int k = 0; k <= sides; k++)
                {
                    float a = 2f * Mathf.PI * k / sides;
                    var nrm = new Vector3(Mathf.Cos(a), slope, Mathf.Sin(a));
                    g.Vtx(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r), nrm, new Vector2(2f * k / sides, y * vScale), ao, 0f);
                }
            }
            int row = sides + 1;
            for (int ri = 0; ri < ys.Length - 1; ri++)
                for (int k = 0; k < sides; k++)
                {
                    int a = start + ri * row + k, b = a + 1, c = a + row, d = c + 1;
                    g.Tri(0, a, c, b); g.Tri(0, b, c, d);
                }
        }

        static void Stump(MeshGeo g, Spec s, int sides)
        {
            float r = s.baseRadius;
            Tube(g, s, sides, new[] { -StumpBury, 0.06f, StumpTop }, new[] { r * 1.38f, r * 1.13f, r * 1.04f }, 0.55f, 0.85f);
        }

        static void Trunk(MeshGeo g, Spec s, int sides, int segments, bool far)
        {
            var ys = new float[segments + 1]; var radii = new float[segments + 1];
            float y0 = far ? 0f : StumpTop;
            for (int i = 0; i <= segments; i++)
            {
                ys[i] = y0 + (s.height - y0) * Mathf.Pow(i / (float)segments, 0.85f);
                radii[i] = Mathf.Max(0.03f, s.RadiusAt(ys[i]) * (far ? 1.15f : 1f));
            }
            Tube(g, s, sides, ys, radii, 0.85f, 0.6f);
        }

        // ---------- crown ----------

        static void Crown(MeshGeo g, Spec s, bool lod)
        {
            var rnd = new Rng(s.seed);
            float top = s.height * 0.95f;
            // two slow waves around the trunk: long arms on one side, short on the other (no perfect hexagon at every whorl)
            float p1 = rnd.Next() * 6.283f, p2 = rnd.Next() * 6.283f;
            for (int i = 0; i < s.tiers; i++)
            {
                float t = i / (s.tiers - 1f);
                float y = s.crownBase + (top - s.crownBase) * Mathf.Pow(t, 0.92f);
                float radius = s.crownRadius * Mathf.Pow(1f - t, 0.85f) * (0.90f + 0.20f * rnd.Next()) + 0.45f;
                float tierAo = 0.55f + 0.45f * t;
                int count = lod ? 9 : Mathf.Max(6, (int)(s.branches * (1f - 0.40f * t)));
                float offset = rnd.Next() * 6.283f;
                for (int j = 0; j < count; j++)
                {
                    float skip = rnd.Next();
                    float a = offset + 6.283f * j / count + (rnd.Next() - 0.5f) * (5f / count);
                    float lopsided = 1f + 0.16f * Mathf.Sin(2f * a + p1) + 0.10f * Mathf.Sin(3f * a + p2);
                    float len = radius * (0.72f + 0.42f * rnd.Next()) * lopsided;
                    float droop = s.droop * (0.60f + 0.65f * rnd.Next());
                    float lift = rnd.Next() < 0.35f ? 0.14f * (1f - 0.5f * t) : 0f;
                    float yRoot = y + 0.18f + (rnd.Next() - 0.5f) * 0.6f;
                    float width = 0.50f * Mathf.Min(len, 2.4f) + 0.30f;
                    float twigSide = rnd.Next() < 0.5f ? 1f : -1f, twigDev = 0.55f + 0.35f * rnd.Next(), twigLen = 0.38f + 0.18f * rnd.Next();
                    if (!lod && skip < 0.08f + 0.12f * t) continue;      // gaps in the whorls: sky between the arms
                    var main = Branch(g, s, a, yRoot, len, droop, lift, lod ? width * 1.25f : width, lod ? 2 : 3, tierAo);
                    if (!lod)
                    {
                        // four side twigs from a third and two thirds of the branch: a full, layered spray
                        Twig(g, main, 1, a + twigSide * twigDev, len * twigLen, droop, width * 0.62f, tierAo, yRoot, s);
                        Twig(g, main, 1, a - twigSide * (twigDev + 0.15f), len * (twigLen - 0.06f), droop, width * 0.55f, tierAo, yRoot, s);
                        Twig(g, main, 2, a + twigSide * (twigDev - 0.1f), len * (twigLen - 0.10f), droop, width * 0.50f, tierAo, yRoot, s);
                        Twig(g, main, 2, a - twigSide * twigDev, len * (twigLen - 0.12f), droop, width * 0.45f, tierAo, yRoot, s);
                    }
                }
            }
            Leader(g, s);
        }

        struct Strip { public int[] ids; public Vector3[] centre; }

        static Strip Branch(MeshGeo g, Spec s, float angle, float yRoot, float length, float droop, float lift, float width, int segments, float tierAo)
        {
            float dx = Mathf.Cos(angle), dz = Mathf.Sin(angle);
            float rootR = s.RadiusAt(yRoot) * 0.5f;                  // rooted inside the trunk
            int n = segments + 1;
            var centre = new Vector3[n]; var widths = new float[n]; var aos = new float[n]; var sways = new float[n];
            for (int k = 0; k < n; k++)
            {
                float f = k / (float)segments;
                float reach = rootR + (length - rootR) * f;
                float y = yRoot - droop * length * (0.15f * f + 0.85f * f * f) + lift * length * Mathf.Sin(Mathf.PI * f);
                centre[k] = new Vector3(dx * reach, y, dz * reach);
                widths[k] = 0.5f * width * (f < 0.5f ? 0.45f + 1.1f * f : 1f - 0.9f * (f - 0.5f));
                aos[k] = Mathf.Clamp(tierAo * (0.30f + 0.70f * f), 0.2f, 1f);
                sways[k] = f * (0.65f + 0.35f * (yRoot / s.height));
            }
            return CardStrip(g, centre, widths, aos, sways, dx, dz, -1);
        }

        static void Twig(MeshGeo g, Strip main, int row, float angle, float length, float droop, float width, float tierAo, float yRoot, Spec s)
        {
            float dx = Mathf.Cos(angle), dz = Mathf.Sin(angle);
            var o = main.centre[row];
            var centre = new[] { o, new Vector3(o.x + dx * length, o.y - droop * length * 0.55f, o.z + dz * length) };
            var widths = new[] { 0.12f * width, 0.5f * width };
            var aos = new[] { Mathf.Clamp(tierAo * 0.55f, 0.2f, 1f), Mathf.Clamp(tierAo * 0.95f, 0.2f, 1f) };
            var sways = new[] { 0.5f * (0.65f + 0.35f * (yRoot / s.height)), 0.95f };
            CardStrip(g, centre, widths, aos, sways, dx, dz, main.ids[row * 3 + 1]);
        }

        // Inverted-V card along the centre line: 3 vertices per row (left edge, axis, right edge).
        static Strip CardStrip(MeshGeo g, Vector3[] centre, float[] widths, float[] aos, float[] sways, float dx, float dz, int shared)
        {
            float sx = -dz, sz = dx, ct = Mathf.Cos(Tilt), st = Mathf.Sin(Tilt);
            int n = centre.Length;
            var ids = new int[n * 3];
            for (int k = 0; k < n; k++)
            {
                float u = 0.02f + 0.96f * k / (n - 1);
                for (int side = 0; side < 3; side++)
                {
                    if (k == 0 && side == 1 && shared >= 0) { ids[1] = shared; continue; }
                    float sgn = side - 1;
                    var nrm = new Vector3(dx * 0.55f + sx * sgn * 0.25f, 0.8f, dz * 0.55f + sz * sgn * 0.25f); // soft, volumetric
                    var p = centre[k] + new Vector3(sx * widths[k] * ct * sgn, -widths[k] * st * Mathf.Abs(sgn), sz * widths[k] * ct * sgn);
                    ids[k * 3 + side] = g.Vtx(p, nrm, new Vector2(u, Mathf.Lerp(CardV0, CardV1, (sgn + 1f) * 0.5f)), aos[k], sways[k]);
                }
            }
            for (int k = 0; k < n - 1; k++)
            {
                int a = ids[k * 3], a1 = ids[k * 3 + 1], a2 = ids[k * 3 + 2];
                int b = ids[(k + 1) * 3], b1 = ids[(k + 1) * 3 + 1], b2 = ids[(k + 1) * 3 + 2];
                g.Tri(1, a, b, a1); g.Tri(1, a1, b, b1); g.Tri(1, a1, b1, a2); g.Tri(1, a2, b1, b2);
            }
            return new Strip { ids = ids, centre = centre };
        }

        /// <summary>The leader: two crossed upright needle cards over the last metre and a half of the trunk.</summary>
        static void Leader(MeshGeo g, Spec s)
        {
            float y0 = s.height * 0.9f, y1 = s.height + 0.3f;
            for (int k = 0; k < 2; k++)
            {
                float a = k * Mathf.PI * 0.5f, w = 0.45f;
                var side = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * w;
                var nrm = new Vector3(-Mathf.Sin(a), 0.4f, Mathf.Cos(a));
                int b0 = g.Vtx(new Vector3(0, y0, 0) - side, nrm, new Vector2(0.02f, CardV0), 0.8f, 0.3f);
                int b1 = g.Vtx(new Vector3(0, y0, 0) + side, nrm, new Vector2(0.02f, CardV1), 0.8f, 0.3f);
                int t0 = g.Vtx(new Vector3(0, y1, 0) - side * 0.15f, nrm, new Vector2(0.98f, CardV0), 1f, 0.6f);
                int t1 = g.Vtx(new Vector3(0, y1, 0) + side * 0.15f, nrm, new Vector2(0.98f, CardV1), 1f, 0.6f);
                g.Tri(1, b0, t0, b1); g.Tri(1, b1, t0, t1);
            }
        }

        /// <summary>Opaque needle cone (apex up) that closes the crown in the medium LOD, and the leader.</summary>
        static void Core(MeshGeo g, Spec s, float apexY, float radius, float baseY, int sides, float ao)
        {
            int apex = g.Count;
            for (int k = 0; k <= sides; k++)
            {
                float a = 2f * Mathf.PI * k / sides;
                g.Vtx(new Vector3(0, apexY, 0), new Vector3(Mathf.Cos(a) * 0.3f, 0.95f, Mathf.Sin(a) * 0.3f), new Vector2(0.05f + 0.9f * k / sides, MatV0 + 0.02f), ao * 0.8f, 0.15f * apexY / s.height);
            }
            int rim = g.Count;
            for (int k = 0; k <= sides; k++)
            {
                float a = 2f * Mathf.PI * k / sides;
                g.Vtx(new Vector3(Mathf.Cos(a) * radius, baseY, Mathf.Sin(a) * radius), new Vector3(Mathf.Cos(a) * 0.8f, 0.6f, Mathf.Sin(a) * 0.8f),
                      new Vector2(0.05f + 0.9f * k / sides, MatV1), ao, 0.35f);
            }
            for (int k = 0; k < sides; k++) g.Tri(1, apex + k, rim + k + 1, rim + k);
        }

        /// <summary>The far LOD: ceil(tiers/2) real drooping tiers with ragged rims (10 points: tips and notches).</summary>
        static void FarCrown(MeshGeo g, Spec s)
        {
            var rnd = new Rng(s.seed + 5);
            int tiers = (s.tiers + 1) / 2;
            float top = s.height * 1.01f;
            for (int i = 0; i < tiers; i++)
            {
                float t = i / (float)tiers;
                float baseY = s.crownBase + (top - s.crownBase) * Mathf.Pow(t, 0.92f) - 0.6f;
                float nextY = i == tiers - 1 ? top : s.crownBase + (top - s.crownBase) * Mathf.Pow((i + 1.6f) / tiers, 0.92f);
                float radius = s.crownRadius * Mathf.Pow(1f - t, 0.85f) + 0.5f;
                float ao = 0.45f + 0.5f * t;
                const int k = 10;
                int apex = g.Vtx(new Vector3(0, nextY, 0), Vector3.up, new Vector2(0.5f, MatV0 + 0.02f), ao, 0.1f);
                int first = g.Count;
                float rot = rnd.Next() * 6.283f;
                for (int j = 0; j <= k; j++)
                {
                    float a = rot + 2f * Mathf.PI * j / k;
                    bool tip = j % 2 == 0;
                    float r = radius * (tip ? 1f : 0.72f) * (0.9f + 0.2f * rnd.Next());
                    float y = baseY - (tip ? s.droop * radius * 0.45f : 0f);
                    g.Vtx(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r), new Vector3(Mathf.Cos(a), 0.7f, Mathf.Sin(a)), new Vector2(j / (float)k, MatV1), ao * (tip ? 1f : 0.7f), 0.3f);
                }
                for (int j = 0; j < k; j++) g.Tri(1, apex, first + j + 1, first + j);
            }
        }

        // ---------- textures ----------

        /// <summary>
        /// The needle texture: a pine twig seen from above (brown stem along u, dense dark-green needles angled forward,
        /// alpha-cut, tapering at the tip) in the card band, and an opaque needle mat in the top band. Transparent texels
        /// carry the needle colour so mipmaps never fringe.
        /// </summary>
        public static Texture2D NeedleTexture(string path, int size = 512)
        {
            var px = new Color[size * size];
            var bleed = new Color(0.10f, 0.17f, 0.08f, 0f);
            for (int i = 0; i < px.Length; i++) px[i] = bleed;
            var rnd = new Rng(4242);
            void Plot(int x, int y, Color col) { if (x >= 0 && y >= 0 && x < size && y < size) px[y * size + x] = col; }
            void Line(float x0, float y0, float x1, float y1, Color col, int thick)
            {
                int steps = (int)(Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0)) * 1.5f) + 1;
                for (int k = 0; k <= steps; k++)
                {
                    float f = k / (float)steps; float sh = 0.85f + 0.3f * f;
                    var cc = new Color(col.r * sh, col.g * sh, col.b * sh, 1f);
                    for (int o = 0; o < thick; o++) Plot((int)(x0 + (x1 - x0) * f), (int)(y0 + (y1 - y0) * f) + o, cc);
                }
            }
            // card: a full twig - dense fine needles at 35-65 degrees under a feathery, tapered envelope, lighter tips
            float axis = 0.37f * size, half = (CardV1 - CardV0) * 0.5f * size;
            for (int pass = 0; pass < 2; pass++)
                for (float x = 3 + pass * 0.7f; x < size - 6; x += 1.4f)
                {
                    float u = x / size;
                    float envelope = (0.55f + 0.45f * Mathf.Sin(Mathf.PI * Mathf.Min(1f, u * 1.2f))) * (1f - 0.40f * u);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        if (rnd.Next() < 0.06f) continue;
                        float ang = Mathf.Deg2Rad * (35f + 30f * rnd.Next());
                        float len = half * envelope * (0.70f + 0.30f * rnd.Next());
                        var col = Color.Lerp(new Color(0.11f, 0.24f, 0.10f), new Color(0.24f, 0.40f, 0.16f), rnd.Next() * (0.4f + 0.6f * u));
                        float ex = x + Mathf.Cos(ang) * len, ey = axis + side * Mathf.Sin(ang) * len;
                        Line(x, axis, ex, ey, col, 1);
                        if (rnd.Next() < 0.25f) Line(ex - Mathf.Cos(ang) * 5f, ey - side * Mathf.Sin(ang) * 5f, ex, ey, new Color(0.30f, 0.46f, 0.18f), 1);
                    }
                }
            Line(0, axis - 1, size - 6, axis, new Color(0.32f, 0.22f, 0.13f), 3);
            // opaque mat band
            int m0 = (int)(MatV0 * size) - 4, m1 = size;
            for (int y = m0; y < m1; y++) for (int x = 0; x < size; x++) px[y * size + x] = new Color(0.08f, 0.15f, 0.07f, 1f);
            for (int k = 0; k < size * 18; k++)
            {
                float x = rnd.Next() * size, y = m0 + rnd.Next() * (m1 - m0);
                float ang = rnd.Range(-0.6f, 0.6f) + (rnd.Next() < 0.5f ? 0f : Mathf.PI);
                float len = rnd.Range(5f, 12f);
                var col = Color.Lerp(new Color(0.10f, 0.20f, 0.09f), new Color(0.20f, 0.33f, 0.15f), rnd.Next());
                Line(x, y, x + Mathf.Cos(ang) * len, Mathf.Clamp(y + Mathf.Sin(ang) * len, m0, m1 - 1), col, 1);
            }
            return SaveTexture(path, size, px);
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
