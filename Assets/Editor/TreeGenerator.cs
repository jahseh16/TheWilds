using System.Collections.Generic;
using UnityEngine;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Branching tree generator (replaces the old whorl-of-cards PineGenerator). A tree is first grown as a skeleton of limbs
    /// (trunk, major limbs, branches, twigs, surface roots), each limb a polyline bent by gravity, phototropism and noise; the
    /// foliage is a set of leaf-cluster cards (real CC0 leaves / fir sprays assembled on twigs, see prep3b.py) placed along the
    /// outer branches. Forms:
    ///  - Broadleaf (beech/oak, refs): a tall, slightly curved trunk that splits at ~45 % into 3-4 thick limbs, open crown made of
    ///    separate branch clouds with sky between them, buttress flare and exposed roots at the base;
    ///  - Pine: tall, slender, bare trunk to ~60 %, a few irregular upturned branches ending in needle tufts, crown leaning
    ///    with the trunk, dead stubs below;
    ///  - Spruce: whorls with +-30 % spacing, noisy lengths, missing branches and skipped whorls, dead lower branches, drooping
    ///    branches with hanging sprays, optional double or broken top - no clean cone;
    ///  - Bush: several arching stems from the ground.
    /// Meshes: submesh 0 = bark, 1 = leaves. Vertex colour r = AO, g = per-cluster tint variation, a = wind weight.
    /// Leaf normals are "volume" normals (crown ellipsoid blended with the cluster's own centre) so the crown shades as masses.
    ///  LOD0 (~2.5-4.5k tris): every limb with 3-10 sides, every cluster (some as crossed pairs).
    ///  LOD1 (~600-1000): trunk, thick limbs, clusters merged on a ~2 m grid into bigger cards (crossed pairs).
    ///  LOD2 (~50-100): trunk and a few crossed "mass" cards on a ~4 m grid: irregular masses, never a cone.
    ///  Build(.., 3): saplings and bushes (one mesh): trunk and thick limbs only, every cluster as a single card.
    /// </summary>
    public static class TreeGenerator
    {
        public enum Form { Broadleaf, Pine, Spruce, Bush }

        public class Spec
        {
            public string name; public Form form; public int seed;
            public float height, baseRadius;
            public float leafSize = 1.3f;          // leaf-cluster card size, m
            public int[] twigCells = { 0, 1, 2 };  // atlas cells (2x2, 0 = top left) used for twig clusters
            public int massCell = 3;               // dense clump cell for LOD1/LOD2
            public int tuftCell = -1;              // pine tip tufts
            public float barkTile = 1.6f;          // metres per bark texture repeat
            public float density = 1f;             // >1: clusters closer together
            public bool doubleTop, brokenTop;
            public float flare = 0.5f;             // buttress strength
        }

        public const float Bury = 0.7f;                   // the trunk starts this far under the origin (the terrain height at the tree)
        const bool NoRoots = true;

        // leaf card scale per LOD: the near cards grow and the merged ones shrink a little, so the crown keeps the same fullness
        // from 5 m to 300 m (before: 1.0 / 1.25 / 1.25 - full far away, bare up close). Card count is unchanged.
        public const float Lod0Grow = 1.12f, Lod1Grow = 1.18f, Lod2Grow = 1.10f;            // the trunk starts this far under the ground (slopes)

        class Limb
        {
            public readonly List<Vector3> p = new List<Vector3>();
            public readonly List<float> r = new List<float>();
            public int level; public bool trunk, root;
        }

        struct Cluster { public Vector3 pos, dir; public float size, roll, tint; public int cell; public bool cross, primary; }

        class Skel
        {
            public readonly List<Limb> limbs = new List<Limb>();
            public readonly List<Cluster> clusters = new List<Cluster>();
            public Vector3 center, radii = Vector3.one;
            public float[] buttAngle, buttStrength; public float flare;
        }

        // ------------------------------------------------------------------ helpers

        static Vector3 Sph(float az, float elev) { return new Vector3(Mathf.Cos(az) * Mathf.Cos(elev), Mathf.Sin(elev), Mathf.Sin(az) * Mathf.Cos(elev)); }
        static Vector3 RandUnit(Rng r) { return new Vector3(r.Next() - 0.5f, r.Next() - 0.5f, r.Next() - 0.5f) * 2f; }

        static void At(Limb l, float t, out Vector3 pos, out Vector3 dir, out float rad)
        {
            float f = Mathf.Clamp01(t) * (l.p.Count - 1); int i = Mathf.Min((int)f, l.p.Count - 2); float k = f - i;
            pos = Vector3.Lerp(l.p[i], l.p[i + 1], k); dir = (l.p[i + 1] - l.p[i]).normalized; rad = Mathf.Lerp(l.r[i], l.r[i + 1], k);
        }

        static float Len(Limb l) { float s = 0; for (int i = 0; i < l.p.Count - 1; i++) s += Vector3.Distance(l.p[i], l.p[i + 1]); return s; }

        /// <summary>Grows a limb: each step bends from "gravity" (down, strongest near the base) to "photo" (up, strongest at the tip) plus noise.</summary>
        static Limb Grow(Rng rnd, Vector3 start, Vector3 dir, float length, float r0, float r1, int segs, float gravity, float photo, float wander, int level, float taper = 1f)
        {
            var l = new Limb { level = level };
            var d = dir.normalized; var p = start; float step = length / segs;
            for (int i = 0; i <= segs; i++)
            {
                float f = i / (float)segs;
                l.p.Add(p); l.r.Add(Mathf.Lerp(r0, r1, Mathf.Pow(f, taper)));
                float bend = Mathf.Lerp(-gravity, photo, f);
                d = (d + Vector3.up * (bend / segs) * 1.6f + RandUnit(rnd) * (wander / segs) * 1.6f).normalized;
                p += d * step;
            }
            return l;
        }

        /// <summary>Trunk polyline: dense rings at the base (buttress flare), a curved lean and a slow double wobble.</summary>
        static Limb Trunk(Rng rnd, float H, float lean, float wobble, int upperSegs, float topFrac)
        {
            var l = new Limb { level = 0, trunk = true };
            var ys = new List<float> { -Bury, 0f, 0.3f, 0.7f, 1.3f, 2.1f };
            float top = H * topFrac;
            for (int i = 1; i <= upperSegs; i++) ys.Add(2.1f + (top - 2.1f) * i / upperSegs);
            float az = rnd.Next() * 6.283f, ph1 = rnd.Next() * 6.283f, ph2 = rnd.Next() * 6.283f;
            var la = new Vector3(Mathf.Cos(az), 0, Mathf.Sin(az)); var lb = new Vector3(-la.z, 0, la.x);
            foreach (var y in ys)
            {
                float yy = Mathf.Max(0f, y);
                var off = la * (lean * yy * yy / H) + (la * Mathf.Sin(yy * 0.33f + ph1) + lb * Mathf.Sin(yy * 0.21f + ph2)) * wobble * Mathf.Clamp01(yy / 5f);
                l.p.Add(new Vector3(off.x, y, off.z)); l.r.Add(1f);
            }
            return l;
        }

        static Vector3 LeanDir(Limb trunk) { var top = trunk.p[trunk.p.Count - 1]; var d = new Vector3(top.x, 0, top.z); return d.sqrMagnitude < 1e-4f ? Vector3.right : d.normalized; }

        static int PickCell(Rng rnd, int[] cells) { return cells[Mathf.Min(cells.Length - 1, (int)(rnd.Next() * cells.Length))]; }

        /// <summary>Leaf clusters along the outer part of a limb (from t0), and one at its tip.</summary>
        static void Leaves(Skel sk, Rng rnd, Spec s, Limb l, float t0, float size, float upBias, float crossChance, int[] cells, bool terminal = true)
        {
            float spacing = s.leafSize * 0.55f / s.density;
            int n = Mathf.Max(1, Mathf.RoundToInt(Len(l) * (1f - t0) / spacing));
            for (int i = 0; i < n; i++)
            {
                float t = t0 + (1f - t0) * (i + rnd.Range(0.1f, 0.7f)) / n;
                At(l, t, out var p, out var d, out _);
                var side = Vector3.Cross(d, Vector3.up); side = side.sqrMagnitude < 1e-4f ? Vector3.right : side.normalized;
                var dir = (d * 0.55f + side * (rnd.Next() < 0.5f ? -0.75f : 0.75f) + Vector3.up * upBias + RandUnit(rnd) * 0.35f).normalized;
                sk.clusters.Add(new Cluster { pos = p, dir = dir, size = size * rnd.Range(0.80f, 1.20f), roll = rnd.Range(-0.7f, 0.7f), tint = rnd.Next(), cell = PickCell(rnd, cells), cross = rnd.Next() < crossChance });
            }
            if (!terminal) return;
            At(l, 1f, out var tp, out var td, out _);
            sk.clusters.Add(new Cluster { pos = tp - td * 0.15f, dir = (td + Vector3.up * upBias * 0.6f + RandUnit(rnd) * 0.2f).normalized, size = size * rnd.Range(0.9f, 1.25f), roll = rnd.Range(-0.7f, 0.7f), tint = rnd.Next(), cell = PickCell(rnd, cells), cross = rnd.Next() < crossChance });
        }

        static void Roots(Skel sk, Rng rnd, float R, int count, float flare, float reach)
        {
            sk.flare = flare; sk.buttAngle = new float[count]; sk.buttStrength = new float[count];
            float a0 = rnd.Next() * 6.283f;
            for (int k = 0; k < count; k++)
            {
                float a = a0 + 6.283f * k / count + rnd.Range(-0.35f, 0.35f), st = rnd.Range(0.45f, 1.0f);
                sk.buttAngle[k] = a; sk.buttStrength[k] = st;
                if (reach <= 0 || NoRoots) continue;       // exposed 3D roots are gone: straight trunk into the ground
                var outward = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var start = outward * R * 0.50f + Vector3.up * (0.22f + 0.18f * st);
                var root = Grow(rnd, start, (outward + Vector3.down * 0.42f).normalized, R * reach * rnd.Range(0.75f, 1.2f) * (0.55f + 0.45f * st), R * 0.55f * st + 0.05f, 0.05f, 3, 0.9f, 0f, 0.2f, 1, 0.55f);
                root.root = true; sk.limbs.Add(root);
            }
        }

        static void Stubs(Skel sk, Rng rnd, Limb trunk, int count, float y0, float y1)
        {
            float len = Len(trunk);
            for (int i = 0; i < count; i++)
            {
                float y = rnd.Range(y0, y1);
                At(trunk, (y + Bury) / len, out var p, out _, out var r);
                float az = rnd.Next() * 6.283f;
                // dead stubs are no longer built (they stuck out of the trunks as loose bark pieces); the random numbers are
                // still drawn so every other limb, root and leaf cluster of the tree keeps exactly its shape
                Grow(rnd, p, Sph(az, Mathf.Deg2Rad * rnd.Range(-20f, 25f)), rnd.Range(0.25f, 1.1f), Mathf.Min(0.07f, r * 0.22f), 0.012f, 1, 0.3f, 0f, 0.2f, 2);
            }
        }

        static void Finish(Skel sk, Spec s)
        {
            if (sk.clusters.Count == 0) { sk.center = new Vector3(0, s.height * 0.7f, 0); sk.radii = Vector3.one * Mathf.Max(1f, s.height * 0.2f); return; }
            var b = new Bounds(sk.clusters[0].pos, Vector3.zero);
            foreach (var c in sk.clusters) { b.Encapsulate(c.pos); b.Encapsulate(c.pos + c.dir * c.size); }
            sk.center = b.center;
            sk.radii = new Vector3(Mathf.Max(0.8f, b.extents.x * 1.05f), Mathf.Max(0.8f, b.extents.y * 1.05f), Mathf.Max(0.8f, b.extents.z * 1.05f));
        }

        // ------------------------------------------------------------------ forms

        static Skel Broadleaf(Spec s)
        {
            var rnd = new Rng(s.seed); var sk = new Skel();
            float H = s.height, R = s.baseRadius, k = H / 17f;
            var trunk = Trunk(rnd, H, rnd.Range(0.03f, 0.07f), 0.35f * k, 10, 0.86f);
            float split = H * rnd.Range(0.50f, 0.60f), top = trunk.p[trunk.p.Count - 1].y;
            for (int i = 0; i < trunk.p.Count; i++)
            {
                float y = trunk.p[i].y;
                trunk.r[i] = y < split ? R * (1f - 0.30f * Mathf.Max(0f, y) / split) : Mathf.Lerp(R * 0.60f, R * 0.12f, Mathf.Clamp01((y - split) / (top - split)));
            }
            sk.limbs.Add(trunk);
            float tl = Len(trunk), tSplit = (split + Bury) / tl;
            // the thick limbs: 3-4 from around the split, opening up and out (refs: tall trunk dividing into several thick branches)
            int majors = 3 + (rnd.Next() < 0.55f ? 1 : 0); float az0 = rnd.Next() * 6.283f;
            for (int m = 0; m < majors; m++)
            {
                At(trunk, tSplit + rnd.Range(-0.04f, 0.10f), out var p, out _, out var r);
                float az = az0 + 6.283f * m / majors + rnd.Range(-0.45f, 0.45f);
                var d = Sph(az, Mathf.Deg2Rad * rnd.Range(60f, 76f));                     // steep limbs: beech crowns rise, they do not fork into a Y
                var limb = Grow(rnd, p - d * r * 0.4f, d, H * rnd.Range(0.30f, 0.40f), r * 0.72f, 0.035f, 6, 0.30f, 0.10f, 0.22f, 1, 0.85f);
                sk.limbs.Add(limb);
                Branches(sk, rnd, s, limb, 4 + (int)(rnd.Next() * 3), 0.22f, 1.9f * k, 3.6f * k);
            }
            // the leader continues with its own branches
            Branches(sk, rnd, s, trunk, 4, tSplit + 0.08f, 1.6f * k, 3.0f * k);
            Stubs(sk, rnd, trunk, 2 + (int)(rnd.Next() * 3), 2.2f * k, split * 0.85f);
            Roots(sk, rnd, R, 5 + (int)(rnd.Next() * 3), s.flare, 2.8f);
            Finish(sk, s);
            return sk;
        }

        /// <summary>Broadleaf branches off a limb: outward from the trunk axis, drooping a little, each with 2-3 leafy twigs.</summary>
        static void Branches(Skel sk, Rng rnd, Spec s, Limb parent, int count, float t0, float lenMin, float lenMax)
        {
            for (int i = 0; i < count; i++)
            {
                if (rnd.Next() < 0.12f) continue;                                        // gaps: light between the branches
                float t = t0 + (1f - t0) * (i + rnd.Range(0.1f, 0.9f)) / count;
                At(parent, t, out var p, out var d, out var r);
                var outward = new Vector3(p.x, 0, p.z); outward = outward.sqrMagnitude < 0.04f ? Sph(rnd.Next() * 6.283f, 0) : outward.normalized;
                float az = Mathf.Atan2(outward.z, outward.x) + rnd.Range(-1.3f, 1.3f);
                var dir = (Sph(az, Mathf.Deg2Rad * rnd.Range(0f, 42f)) * 0.75f + d * 0.35f).normalized;
                float len = rnd.Range(lenMin, lenMax) * (1.1f - 0.45f * t);
                var b = Grow(rnd, p, dir, len, Mathf.Min(r * 0.6f, 0.10f), 0.014f, 3, 0.35f, 0.18f, 0.28f, 2, 0.9f);
                sk.limbs.Add(b);
                int tw = 2 + (int)(rnd.Next() * 2);
                for (int j = 0; j < tw; j++)
                {
                    At(b, rnd.Range(0.30f, 0.85f), out var p2, out var d2, out var r2);
                    var dd = (d2 + RandUnit(rnd) * 0.9f + Vector3.up * 0.15f).normalized;
                    var twig = Grow(rnd, p2, dd, rnd.Range(0.8f, 1.6f) * Mathf.Max(0.5f, s.height / 17f), r2 * 0.6f, 0.008f, 2, 0.45f, 0.10f, 0.3f, 3);
                    sk.limbs.Add(twig);
                    Leaves(sk, rnd, s, twig, 0.25f, s.leafSize, 0.25f, 0.35f, s.twigCells);
                }
                Leaves(sk, rnd, s, b, 0.35f, s.leafSize, 0.25f, 0.35f, s.twigCells);
            }
        }

        static Skel Pine(Spec s)
        {
            var rnd = new Rng(s.seed); var sk = new Skel();
            float H = s.height, R = s.baseRadius;
            var trunk = Trunk(rnd, H, rnd.Range(0.05f, 0.10f), 0.30f, 10, 0.985f);
            for (int i = 0; i < trunk.p.Count; i++) trunk.r[i] = R * Mathf.Pow(1f - Mathf.Clamp01(trunk.p[i].y / H), 0.9f) + 0.02f;
            sk.limbs.Add(trunk);
            float tl = Len(trunk), crownBase = H * rnd.Range(0.58f, 0.66f), lmax = H * rnd.Range(0.14f, 0.18f);
            var lean = LeanDir(trunk);
            Stubs(sk, rnd, trunk, 4 + (int)(rnd.Next() * 4), 1.8f, crownBase - 0.5f);
            int n = 15 + (int)(rnd.Next() * 6); float az = rnd.Next() * 6.283f;
            for (int i = 0; i < n; i++)
            {
                float y = crownBase + (H * 0.95f - crownBase) * (i + rnd.Range(0f, 0.8f)) / n;
                float t = (y - crownBase) / (H - crownBase);
                az += 2.4f + rnd.Range(-0.7f, 0.7f);                                   // golden-angle spiral, jittered
                if (rnd.Next() < 0.08f) continue;
                At(trunk, (y + Bury) / tl, out var p, out _, out var r);
                var hd = Sph(az, 0);
                float shape = Mathf.Clamp(1f - Mathf.Abs(t - 0.35f) * 1.15f, 0.30f, 1f);
                float len = lmax * shape * rnd.Range(0.60f, 1.25f) * (1f + 0.40f * Vector3.Dot(hd, lean));   // the crown leans with the trunk
                var limb = Grow(rnd, p, Sph(az, Mathf.Deg2Rad * rnd.Range(-6f, 22f)), len, Mathf.Max(0.04f, r * 0.45f), 0.025f, 4, 0.18f, 0.65f, 0.25f, 1, 0.8f);
                sk.limbs.Add(limb);
                int subs = 2 + (int)(rnd.Next() * 3);
                for (int j = 0; j < subs; j++)
                {
                    At(limb, rnd.Range(0.35f, 0.85f), out var p2, out var d2, out var r2);
                    var sd = (d2 + Sph(az + (rnd.Next() < 0.5f ? 1 : -1) * rnd.Range(0.6f, 1.2f), 0.4f) * 0.9f).normalized;
                    var sub = Grow(rnd, p2, sd, len * rnd.Range(0.30f, 0.50f), r2 * 0.6f, 0.012f, 2, 0.1f, 0.6f, 0.3f, 2);
                    sk.limbs.Add(sub);
                    Tufts(sk, rnd, s, sub, 2);
                    Leaves(sk, rnd, s, sub, 0.2f, s.leafSize * 0.9f, 0.6f, 0.3f, s.twigCells, false);
                }
                Tufts(sk, rnd, s, limb, 3);
                Leaves(sk, rnd, s, limb, 0.25f, s.leafSize, 0.6f, 0.35f, s.twigCells, false);
            }
            var topL = new Limb(); At(trunk, 1f, out var tp, out _, out _); topL.p.Add(tp - Vector3.up * 0.8f); topL.p.Add(tp); topL.r.Add(0.05f); topL.r.Add(0.02f);
            Tufts(sk, rnd, s, topL, 3);
            Roots(sk, rnd, R, 4 + (int)(rnd.Next() * 2), s.flare, 2.2f);
            Finish(sk, s);
            return sk;
        }

        /// <summary>Needle tufts at a branch tip, fanning up and out.</summary>
        static void Tufts(Skel sk, Rng rnd, Spec s, Limb l, int count)
        {
            At(l, 1f, out var p, out var d, out _);
            int cell = s.tuftCell >= 0 ? s.tuftCell : s.twigCells[0];
            for (int i = 0; i < count; i++)
            {
                var dir = (d * 0.45f + Vector3.up * 0.85f + RandUnit(rnd) * 0.45f).normalized;
                sk.clusters.Add(new Cluster { pos = p - d * 0.25f, dir = dir, size = s.leafSize * rnd.Range(1.0f, 1.35f), roll = rnd.Range(-1.5f, 1.5f), tint = rnd.Next(), cell = cell, cross = false });
            }
        }

        static Skel Spruce(Spec s)
        {
            var rnd = new Rng(s.seed); var sk = new Skel();
            float H = s.height, R = s.baseRadius;
            var trunk = Trunk(rnd, H, rnd.Range(0f, 0.03f), 0.10f, 10, s.brokenTop ? 0.90f : 0.99f);
            for (int i = 0; i < trunk.p.Count; i++) trunk.r[i] = R * Mathf.Max(0f, 1f - Mathf.Clamp01(trunk.p[i].y / H)) * 0.97f + 0.03f;
            sk.limbs.Add(trunk);
            float tl = Len(trunk), topY = trunk.p[trunk.p.Count - 1].y;
            float rmax = H * rnd.Range(0.21f, 0.26f), spacing = Mathf.Max(0.32f, 0.58f * H / 18f);
            float deadY = H * rnd.Range(0.16f, 0.26f), skew = rnd.Next() * 6.283f, noiseSeed = rnd.Next() * 50f;
            float y = H * rnd.Range(0.07f, 0.12f);
            while (y < topY - 0.6f)
            {
                float t = y / H;
                bool gap = rnd.Next() < 0.09f;
                if (!gap)
                {
                    // length profile: a broad base narrowing upwards, broken by slow noise (bulges and pinches) - not a clean cone
                    float noise = 0.62f + 0.76f * Mathf.PerlinNoise(noiseSeed, t * 5.5f);
                    float profile = rmax * Mathf.Pow(1f - t, 0.85f) * noise;
                    int n = 4 + (int)(rnd.Next() * 3); float az0 = rnd.Next() * 6.283f;
                    At(trunk, (y + Bury) / tl, out var p, out _, out var r);
                    bool dead = y < deadY;
                    for (int j = 0; j < n; j++)
                    {
                        if (rnd.Next() < (dead ? 0.35f : 0.14f)) continue;
                        float az = az0 + 6.283f * j / n + rnd.Range(-0.5f, 0.5f);
                        float len = Mathf.Max(0.35f, profile * rnd.Range(0.72f, 1.15f) * (1f + 0.25f * Mathf.Sin(az + skew))) * (dead ? 0.55f : 1f);
                        float elev = Mathf.Lerp(-22f, 12f, t) + rnd.Range(-8f, 8f);
                        var limb = Grow(rnd, p, Sph(az, elev * Mathf.Deg2Rad), len, Mathf.Clamp(r * 0.33f, 0.02f, 0.08f), 0.012f, dead ? 1 : 2, 0.35f, dead ? 0f : 0.35f, 0.15f, 1);
                        sk.limbs.Add(limb);
                        if (dead) continue;
                        SprayCards(sk, rnd, s, limb, len);
                    }
                }
                y += spacing * rnd.Range(0.70f, 1.30f);
            }
            // leader: crossed sprays on the top; a double or broken top grows a second, bent leader
            At(trunk, 1f, out var tp, out _, out _);
            for (int k = 0; k < 2; k++)
                sk.clusters.Add(new Cluster { pos = tp - Vector3.up * s.leafSize * 0.6f, dir = (Vector3.up + RandUnit(rnd) * 0.12f).normalized, size = s.leafSize * 1.1f, roll = k * 1.57f + rnd.Range(-0.3f, 0.3f), tint = rnd.Next(), cell = s.twigCells[0], primary = true });
            if (s.doubleTop || s.brokenTop)
            {
                At(trunk, s.brokenTop ? 0.97f : 0.86f, out var lp, out _, out var lr);
                var d = (Sph(rnd.Next() * 6.283f, 0) * 0.35f + Vector3.up).normalized;
                var lead = Grow(rnd, lp, d, H * 0.16f, lr * 0.8f, 0.03f, 3, 0f, 0.5f, 0.1f, 1);
                sk.limbs.Add(lead);
                for (int i = 1; i <= 3; i++)
                {
                    At(lead, i / 3.5f, out var q, out _, out _);
                    for (int j = 0; j < 4; j++)
                    {
                        float a = rnd.Next() * 6.283f, len = rmax * 0.25f * (1.2f - i / 3.5f);
                        var lb = Grow(rnd, q, Sph(a, -0.2f), len, 0.03f, 0.01f, 1, 0.3f, 0.3f, 0.1f, 2);
                        sk.limbs.Add(lb); SprayCards(sk, rnd, s, lb, len);
                    }
                }
                At(lead, 1f, out var lt, out _, out _);
                sk.clusters.Add(new Cluster { pos = lt - Vector3.up * s.leafSize * 0.5f, dir = Vector3.up, size = s.leafSize, roll = rnd.Next() * 3f, tint = rnd.Next(), cell = s.twigCells[0] });
            }
            Roots(sk, rnd, R, 5 + (int)(rnd.Next() * 2), s.flare, 2.0f);
            Finish(sk, s);
            return sk;
        }

        /// <summary>Spruce foliage: two fir-spray cards lying along the branch (one flat, one tilted) and, often, a hanging spray.</summary>
        static void SprayCards(Skel sk, Rng rnd, Spec s, Limb limb, float len)
        {
            At(limb, 0.04f, out var b, out _, out _);
            var tip = limb.p[limb.p.Count - 1];
            var d = (tip - b).normalized;
            float size = len * 1.02f + 0.25f;
            sk.clusters.Add(new Cluster { pos = b, dir = d, size = size, roll = rnd.Range(-0.25f, 0.25f), tint = rnd.Next(), cell = PickCell(rnd, s.twigCells), primary = true });
            At(limb, 0.30f, out var b2, out _, out _);
            sk.clusters.Add(new Cluster { pos = b2, dir = (d + Vector3.up * 0.15f).normalized, size = size * 0.78f, roll = (rnd.Next() < 0.5f ? -1f : 1f) * rnd.Range(0.5f, 0.9f), tint = rnd.Next(), cell = PickCell(rnd, s.twigCells) });
            if (rnd.Next() < 0.5f && len > 0.8f)
            {
                At(limb, rnd.Range(0.35f, 0.65f), out var b3, out _, out _);
                sk.clusters.Add(new Cluster { pos = b3, dir = (d * 0.35f + Vector3.down).normalized, size = size * rnd.Range(0.40f, 0.55f), roll = rnd.Range(-1.5f, 1.5f), tint = rnd.Next(), cell = PickCell(rnd, s.twigCells) });
            }
        }

        static Skel Bush(Spec s)
        {
            var rnd = new Rng(s.seed); var sk = new Skel();
            int stems = 5 + (int)(rnd.Next() * 4);
            for (int i = 0; i < stems; i++)
            {
                float az = rnd.Next() * 6.283f;
                var start = Sph(az, 0) * rnd.Range(0f, 0.25f) - Vector3.up * 0.1f;
                var stem = Grow(rnd, start, Sph(az + rnd.Range(-0.4f, 0.4f), Mathf.Deg2Rad * rnd.Range(48f, 80f)), s.height * rnd.Range(0.75f, 1.15f), 0.028f, 0.006f, 3, 0.45f, 0.08f, 0.3f, 2);
                sk.limbs.Add(stem);
                Leaves(sk, rnd, s, stem, 0.25f, s.leafSize, 0.3f, 0.3f, s.twigCells);
                if (rnd.Next() < 0.6f)
                {
                    At(stem, rnd.Range(0.35f, 0.7f), out var p, out var d, out _);
                    var tw = Grow(rnd, p, (d + RandUnit(rnd)).normalized, s.height * 0.45f, 0.012f, 0.005f, 2, 0.4f, 0.1f, 0.3f, 3);
                    sk.limbs.Add(tw); Leaves(sk, rnd, s, tw, 0.2f, s.leafSize * 0.9f, 0.3f, 0.3f, s.twigCells);
                }
            }
            Finish(sk, s);
            return sk;
        }

        static Skel Skeleton(Spec s)
        {
            switch (s.form)
            {
                case Form.Pine: return Pine(s);
                case Form.Spruce: return Spruce(s);
                case Form.Bush: return Bush(s);
                default: return Broadleaf(s);
            }
        }

        // ------------------------------------------------------------------ shading terms

        static float Ellipse(Skel sk, Vector3 p)
        {
            var q = p - sk.center; var r = sk.radii;
            return Mathf.Sqrt(q.x * q.x / (r.x * r.x) + q.y * q.y / (r.y * r.y) + q.z * q.z / (r.z * r.z));   // 0 centre .. 1 surface
        }

        static float Ao(Skel sk, Vector3 p)
        {
            float shell = Mathf.SmoothStep(0.15f, 1.0f, Ellipse(sk, p));
            float vertical = Mathf.Clamp01((p.y - (sk.center.y - sk.radii.y)) / (2f * sk.radii.y));
            return Mathf.Clamp(Mathf.Lerp(0.36f, 1f, shell) * Mathf.Lerp(0.78f, 1.04f, vertical), 0.25f, 1f);
        }

        static float BarkAo(Skel sk, Vector3 p)
        {
            float ground = Mathf.Lerp(0.50f, 1f, Mathf.Clamp01((p.y + 0.2f) / 2.4f));
            float crown = Ellipse(sk, p) < 1.05f ? Mathf.Lerp(0.55f, 1f, Ao(sk, p)) : 1f;
            return ground * crown;
        }

        static float Sway(Skel sk, Spec s, Vector3 p)
        {
            float h = Mathf.Clamp01(p.y / Mathf.Max(1f, s.height));
            float horiz = new Vector2(p.x, p.z).magnitude / Mathf.Max(1f, Mathf.Max(sk.radii.x, sk.radii.z));
            return Mathf.Clamp01(0.30f * h * h + 0.70f * Mathf.Clamp01(horiz) * h);
        }

        static Vector3 VolumeNormal(Skel sk, Vector3 p, Vector3 clusterMid)
        {
            var q = p - sk.center; var r = sk.radii;
            var nv = new Vector3(q.x / (r.x * r.x), q.y / (r.y * r.y), q.z / (r.z * r.z));
            nv = nv.sqrMagnitude < 1e-8f ? Vector3.up : nv.normalized;
            var nl = p - clusterMid; nl = nl.sqrMagnitude < 1e-6f ? nv : nl.normalized;
            return (nv * 0.72f + nl * 0.28f + Vector3.up * 0.18f).normalized;
        }

        // ------------------------------------------------------------------ geometry

        static float Flare(Skel sk, float az, float y)
        {
            return 1f;      // no buttress: the trunk goes down straight and cylindrical, buried by Bury (the base is never seen)
            #pragma warning disable CS0162
            if (sk.buttAngle == null) return 1f;
            float f = y <= 0f ? 1f : Mathf.Exp(-y / 0.75f);
            if (f < 0.01f) return 1f;
            float b = 0f;
            for (int k = 0; k < sk.buttAngle.Length; k++) b += sk.buttStrength[k] * Mathf.Pow(Mathf.Max(0f, Mathf.Cos(az - sk.buttAngle[k])), 10f);
            return 1f + f * (sk.flare * b + 0.16f);
            #pragma warning restore CS0162
        }

        /// <summary>A bark tube along a limb (parallel-transport frames, normals from the surface itself, bark UVs in metres).</summary>
        static void Tube(MeshGeo g, Spec s, Skel sk, Limb l, int sides, int stride)
        {
            var idx = new List<int>();
            for (int i = 0; i < l.p.Count - 1; i += stride) idx.Add(i);
            idx.Add(l.p.Count - 1);
            int n = idx.Count;
            var T = new Vector3[n]; var N = new Vector3[n]; var B = new Vector3[n];
            for (int k = 0; k < n; k++) T[k] = (l.p[idx[Mathf.Min(k + 1, n - 1)]] - l.p[idx[Mathf.Max(k - 1, 0)]]).normalized;
            N[0] = Vector3.ProjectOnPlane(Vector3.right, T[0]);
            if (N[0].sqrMagnitude < 1e-4f) N[0] = Vector3.ProjectOnPlane(Vector3.forward, T[0]);
            N[0].Normalize();
            for (int k = 1; k < n; k++) { N[k] = Vector3.ProjectOnPlane(N[k - 1], T[k]); N[k] = N[k].sqrMagnitude < 1e-6f ? N[k - 1] : N[k].normalized; }
            for (int k = 0; k < n; k++) B[k] = Vector3.Cross(T[k], N[k]);

            float uRep = Mathf.Max(1f, Mathf.Round(2f * Mathf.PI * l.r[0] * (l.trunk ? 1.15f : 1f) / s.barkTile));
            var pos = new Vector3[n, sides + 1]; var radial = new Vector3[n, sides + 1];
            for (int k = 0; k < n; k++)
                for (int j = 0; j <= sides; j++)
                {
                    float th = 2f * Mathf.PI * j / sides;
                    var dv = N[k] * Mathf.Cos(th) + B[k] * Mathf.Sin(th);
                    float rr = l.r[idx[k]];
                    if (l.trunk) rr *= Flare(sk, Mathf.Atan2(dv.z, dv.x), l.p[idx[k]].y);
                    pos[k, j] = l.p[idx[k]] + dv * rr; radial[k, j] = dv;
                }
            int start = g.Count; float arc = 0f;
            for (int k = 0; k < n; k++)
            {
                if (k > 0) arc += Vector3.Distance(l.p[idx[k]], l.p[idx[k - 1]]);
                for (int j = 0; j <= sides; j++)
                {
                    int jp = j == sides ? 1 : j + 1, jm = j == 0 ? sides - 1 : j - 1;
                    var dTh = pos[k, jp] - pos[k, jm];
                    var dL = pos[Mathf.Min(k + 1, n - 1), j] - pos[Mathf.Max(k - 1, 0), j];
                    var nrm = Vector3.Cross(dTh, dL);
                    if (nrm.sqrMagnitude < 1e-10f || Vector3.Dot(nrm, radial[k, j]) < 0.2f * nrm.magnitude) nrm = radial[k, j];
                    var p = pos[k, j];
                    g.Vtx(p, nrm.normalized, new Vector2(uRep * j / sides, arc / s.barkTile), BarkAo(sk, p), l.root ? 0f : Sway(sk, s, p), 0.5f);
                }
            }
            int row = sides + 1;
            for (int k = 0; k < n - 1; k++)
                for (int j = 0; j < sides; j++)
                {
                    int a = start + k * row + j, b = a + 1, c = a + row, d = c + 1;
                    g.Tri(0, a, b, c); g.Tri(0, b, d, c);      // outward-facing (was inverted: with Cull Back the outer wall was hidden)
                }
            if (l.trunk)
            {
                // a flat fan closing the bottom ring of the trunk (buried, but never an open tube on a steep slope)
                var down = -T[0];
                int centre = g.Vtx(l.p[idx[0]], down, new Vector2(0f, 0f), 0.4f, 0f, 0.5f);
                int first = g.Count;
                for (int j = 0; j <= sides; j++) g.Vtx(pos[0, j], down, new Vector2(uRep * j / sides, 0f), 0.4f, 0f, 0.5f);
                for (int j = 0; j < sides; j++) g.Tri(0, centre, first + j + 1, first + j);
            }
        }

        static Rect CellRect(int cell)
        {
            const float pad = 0.004f;
            float u0 = (cell % 2) * 0.5f, v0 = 0.5f - (cell / 2) * 0.5f;     // row 0 = top half of the texture
            return Rect.MinMaxRect(u0 + pad, v0 + pad, u0 + 0.5f - pad, v0 + 0.5f - pad);
        }

        /// <summary>One leaf-cluster card: its bottom edge centre on the branch, extending along dir, rolled around dir.</summary>
        static void Card(MeshGeo g, Spec s, Skel sk, Vector3 b, Vector3 d, float size, float roll, int cell, float tint, float swayAdd = 0.15f)
        {
            var refUp = Mathf.Abs(d.y) > 0.92f ? Vector3.forward : Vector3.up;
            var w = Vector3.Cross(d, refUp).normalized;
            w = Quaternion.AngleAxis(roll * Mathf.Rad2Deg, d) * w;
            var cr = CellRect(cell);
            var h = w * size * 0.5f; var top = d * size;
            var P = new[] { b - h, b + h, b + top + h * 1.05f, b + top - h * 1.05f };
            var U = new[] { new Vector2(cr.xMin, cr.yMin), new Vector2(cr.xMax, cr.yMin), new Vector2(cr.xMax, cr.yMax), new Vector2(cr.xMin, cr.yMax) };
            var mid = b + top * 0.5f;
            var id = new int[4];
            for (int i = 0; i < 4; i++)
                id[i] = g.Vtx(P[i], VolumeNormal(sk, P[i], mid), U[i], Ao(sk, P[i]), Mathf.Clamp01(Sway(sk, s, P[i]) + swayAdd * (i >= 2 ? 1f : 0.4f)), tint);
            g.Tri(1, id[0], id[2], id[1]); g.Tri(1, id[0], id[3], id[2]);
        }

        /// <summary>Clusters merged on a grid: one bigger card (crossed when the cell is full) per occupied grid cell.</summary>
        static void MergedCards(MeshGeo g, Spec s, Skel sk, float cellSize, float grow, bool forceMass, bool vertical)
        {
            var groups = new Dictionary<Vector3Int, List<Cluster>>();
            foreach (var c in sk.clusters)
            {
                var mid = c.pos + c.dir * c.size * 0.5f;
                var key = new Vector3Int(Mathf.FloorToInt(mid.x / cellSize), Mathf.FloorToInt(mid.y / cellSize), Mathf.FloorToInt(mid.z / cellSize));
                if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<Cluster>();
                list.Add(c);
            }
            var rnd = new Rng(s.seed + 7);
            foreach (var kv in groups)
            {
                var list = kv.Value;
                Vector3 mid = Vector3.zero, dir = Vector3.zero; float tint = 0f, maxSize = 0f; int tufts = 0;
                foreach (var c in list) { mid += c.pos + c.dir * c.size * 0.5f; dir += c.dir; tint += c.tint; maxSize = Mathf.Max(maxSize, c.size); if (c.cell == s.tuftCell) tufts++; }
                mid /= list.Count; tint /= list.Count;
                // conifer branch sprays keep their (near horizontal) direction: tilting them up turns a spruce into a cypress
                float upBias = s.form == Form.Broadleaf || s.form == Form.Bush ? 0.25f : 0f;
                dir = vertical ? (Vector3.up * 2f + dir.normalized * 0.4f).normalized : (dir.sqrMagnitude < 1e-4f ? Vector3.up : (dir.normalized + Vector3.up * upBias).normalized);
                float size = Mathf.Min(Mathf.Max(maxSize, cellSize), cellSize * 1.6f) * grow * (list.Count >= 5 ? 1.12f : 1f);
                int cell = forceMass || list.Count >= 5 ? s.massCell : (tufts * 2 > list.Count && s.tuftCell >= 0 ? s.tuftCell : list[0].cell);
                var b = mid - dir * size * 0.5f;
                float roll = rnd.Next() * 3.14f;
                Card(g, s, sk, b, dir, size, roll, cell, tint, 0.1f);
                if (list.Count >= 2 || vertical) Card(g, s, sk, b, dir, size, roll + 1.5708f, cell, tint, 0.1f);
            }
        }

        public static Mesh Build(Spec s, int lod, string name)
        {
            var sk = Skeleton(s);
            var g = new MeshGeo(2);
            foreach (var l in sk.limbs)
            {
                int sides, stride = 1;
                float r0 = l.r[0];
                if (lod == 0)
                {
                    if (l.trunk) sides = 10;
                    else if (l.root) sides = 5;
                    else if (l.level == 1) sides = r0 > 0.12f ? 7 : r0 > 0.05f ? 5 : 3;
                    else if (l.level == 2) sides = r0 > 0.045f ? 4 : 3;
                    else { if (r0 < 0.006f) continue; sides = 3; }
                }
                else if (lod == 1)
                {
                    if (l.root || l.level >= 3 || (!l.trunk && r0 < 0.05f)) continue;
                    sides = l.trunk ? 6 : l.level == 1 && r0 > 0.12f ? 4 : 3;
                    stride = l.trunk ? 2 : Mathf.Max(1, (l.p.Count - 1) / 2);
                }
                else if (lod == 3)
                {
                    if (l.root || (!l.trunk && r0 < 0.025f)) continue;
                    sides = l.trunk ? 5 : 3; stride = l.trunk ? 2 : Mathf.Max(1, (l.p.Count - 1) / 2);
                }
                else
                {
                    if (!l.trunk && !(l.level == 1 && !l.root && r0 > 0.12f)) continue;
                    sides = 3; stride = l.trunk ? 3 : Mathf.Max(1, l.p.Count - 1);
                }
                Tube(g, s, sk, l, sides, stride);
            }
            if (lod == 3)
                foreach (var c in sk.clusters) Card(g, s, sk, c.pos, c.dir, c.size, c.roll, c.cell, c.tint);
            else if (lod == 0)
                foreach (var c in sk.clusters)
                {
                    // LOD0 cards a little bigger (more overlap): the near crown no longer looks bare next to the merged far LODs
                    Card(g, s, sk, c.pos, c.dir, c.size * Lod0Grow, c.roll, c.cell, c.tint);
                    if (c.cross) Card(g, s, sk, c.pos, c.dir, c.size * 0.92f * Lod0Grow, c.roll + 1.4f, c.cell, Mathf.Repeat(c.tint + 0.3f, 1f));
                }
            else if (lod == 1 && s.form == Form.Spruce)
            {
                // spruce: one spray per branch, a little bigger, plus a tilted one on the long branches - keeps the layered,
                // drooping silhouette (merging sprays into round masses turns a spruce into a stack of balls)
                var rnd = new Rng(s.seed + 3);
                foreach (var c in sk.clusters)
                {
                    if (!c.primary) continue;
                    Card(g, s, sk, c.pos, c.dir, c.size * 1.12f, c.roll, c.cell, c.tint, 0.1f);
                    if (c.size > 1.6f) Card(g, s, sk, c.pos, (c.dir + Vector3.down * 0.15f).normalized, c.size * 0.9f, c.roll + (rnd.Next() < 0.5f ? 0.9f : -0.9f), c.cell, Mathf.Repeat(c.tint + 0.4f, 1f), 0.1f);
                }
            }
            else if (lod == 1) MergedCards(g, s, sk, s.leafSize * 1.55f, Lod1Grow, false, false);
            else MergedCards(g, s, sk, Mathf.Max(3.2f, Mathf.Max(sk.radii.x, sk.radii.z) * 0.75f), Lod2Grow, true, true);   // bigger cells: fewer, larger far cards (less overdraw)
            var m = g.ToMesh(name);
            if (lod == 0) m.RecalculateTangents();
            return m;
        }
    }
}
