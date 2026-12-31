using System;
using System.Collections.Generic;
using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// Ground cover drawn with GPU instancing around the camera: one instanced draw per plant kind, whatever the number of
    /// tufts. Instances are bucketed in 16 m chunks; only chunks within each kind's radius and inside the view frustum are
    /// considered, and inside a chunk that straddles the edge of the view each tuft is tested on its own (nothing behind the
    /// camera is drawn). Ground cover never casts shadows. Like the trees (LodBands), each kind thins out with the dithered
    /// fade of the vegetation shader over the outer ditherFraction of its radius (tufts drop out one by one, pixel-stable),
    /// and also shrinks over the last shrinkFraction, so the edge of the cover is never a line where plants pop or grow out
    /// of the ground. Both bands come from the radius (one MaterialPropertyBlock per kind): changing a radius keeps them in
    /// step. Nothing is allocated per frame.
    /// </summary>
    [DefaultExecutionOrder(1000)]        // after the camera rig: culls and fades with this frame's camera
    public class CoverField : MonoBehaviour
    {
        [Serializable]
        public class Kind
        {
            public string name; public Mesh mesh; public Material material; public float radius = 40f;
            public Mesh farMesh;              // optional lighter mesh, used beyond farFrom (rocks)
            public float farFrom;
            public float farBlend;            // metres over which both meshes cross-fade (same dither as the trees); 0 = hard switch
        }

        public CoverFieldData data;
        public Kind[] kinds;
        public Camera viewCamera;
        public float chunkSize = 16f;
        [Range(0.5f, 1.5f)] public float radiusScale = 1f;      // every kind's radius (measurement switch "covr" in PerfProbe)
        [Range(0f, 0.8f)] public float ditherFraction = 0.4f;   // outer part of the radius where tufts thin out (dither)
        [Range(0f, 0.5f)] public float shrinkFraction = 0.15f;  // outer part where they also shrink towards their root

        [Header("Far grass")]
        public float distantRadius = 120f;                      // m; 0 = off (PerfProbe "covdist"). Past its own radius the green grass goes on as light, low tufts
        [Range(0.05f, 1f)] public float distantKeep = 0.45f;    // how many of the tufts go on
        public float distantWiden = 1.25f, distantTall = 0.85f;
        public Color distantTint = new Color(1.01f, 0.97f, 2.22f, 1f), distantTintAlpine = new Color(1.12f, 1.03f, 1.2f, 1f);     // fitted to the ground behind the tufts (screenshots, pixel by pixel): Island grass, Extension grass

        class Distant { public Bounds bounds; public Matrix4x4[][] tufts; public int[][] ids; }   // [kind][tuft]
        Distant[] distant;
        List<Matrix4x4>[] farLists;
        MaterialPropertyBlock[] farBlocks;
        float appliedDistant = -1f;

        Matrix4x4[] matrices;
        MaterialPropertyBlock[] blocks;                   // per list: near mesh, then far mesh
        float appliedScale = -1f, appliedDither = -1f, appliedShrink = -1f;
        static readonly int LodInId = Shader.PropertyToID("_LodIn"), LodOutId = Shader.PropertyToID("_LodOut"), BaseColorId = Shader.PropertyToID("_BaseColor"), AOStrengthId = Shader.PropertyToID("_AOStrength"), WrapId = Shader.PropertyToID("_Wrap"), TransId = Shader.PropertyToID("_TransStrength");
        static readonly int FadeStartId = Shader.PropertyToID("_FadeStart"), FadeEndId = Shader.PropertyToID("_FadeEnd");
        float[] radius;                                   // per tuft: bounding sphere radius around its root + 0.6 m
        int[][] chunkItems;
        Bounds[] chunkBounds;
        int cw, ch;
        Vector2 origin;
        List<Matrix4x4>[] lists;
        readonly Plane[] planes = new Plane[6];
        float maxRadius;
        static readonly Bounds WorldBounds = new Bounds(new Vector3(0, 100, 350), new Vector3(2800, 600, 2000));   // both tiles: x -700 .. 700

        /// <summary>The island's ground cover: the scene also has the fields of Island_Extension.</summary>
        public static CoverField Island()
        {
            var go = GameObject.Find("GroundCover");
            return go != null && go.TryGetComponent(out CoverField f) ? f : FindFirstObjectByType<CoverField>();
        }

        // Remove only from this run's spatial index. The baked placement asset stays intact.
        internal void RemoveResource(int i)
        {
            var p = data.positions[i];
            var items = chunkItems[(int)((p.x - origin.x) / chunkSize) + (int)((p.z - origin.y) / chunkSize) * cw];
            int index = Array.IndexOf(items, i);
            if (index < 0) return;
            items[index] = -1;
            for (int d = 0; d < distant.Length; d++)
            {
                var ids = distant[d].ids[data.kind[i]];
                int at = ids == null ? -1 : Array.IndexOf(ids, i);
                if (at >= 0) { distant[d].tufts[data.kind[i]][at] = Matrix4x4.Scale(Vector3.zero); break; }
            }
        }

        public int Visible { get; private set; }

        /// <summary>Recomputes the fade bands on the next frame (after a kind's far mesh was switched by PerfProbe).</summary>
        public void RefreshBands() => appliedScale = -1f;

        void Awake()
        {
            int n = data.positions.Length;
            matrices = new Matrix4x4[n];
            radius = new float[n];
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
            for (int i = 0; i < n; i++)
            {
                var p = data.positions[i];
                var q = data.rotation != null && data.rotation.Length == n ? data.rotation[i] : Quaternion.Euler(0, data.yaw[i], 0);
                matrices[i] = Matrix4x4.TRS(p, q, Vector3.one * data.scale[i]);
                float over = Mathf.Max(0f, kinds[data.kind[i]].mesh.bounds.max.y * data.scale[i] - 1.5f);      // reeds stand taller than the box below
                radius[i] = 1.6f * Mathf.Max(1f, data.scale[i]) + over;
                min = Vector2.Min(min, new Vector2(p.x, p.z)); max = Vector2.Max(max, new Vector2(p.x, p.z));
            }
            if (n == 0) { min = max = Vector2.zero; }
            origin = min;
            cw = Mathf.CeilToInt((max.x - min.x) / chunkSize) + 1;
            ch = Mathf.CeilToInt((max.y - min.y) / chunkSize) + 1;
            var tmp = new List<int>[cw * ch];
            for (int i = 0; i < tmp.Length; i++) tmp[i] = new List<int>();
            chunkBounds = new Bounds[cw * ch];
            var has = new bool[cw * ch];
            for (int i = 0; i < n; i++)
            {
                var p = data.positions[i];
                int c = (int)((p.x - origin.x) / chunkSize) + (int)((p.z - origin.y) / chunkSize) * cw;
                tmp[c].Add(i);
                float over = Mathf.Max(0f, kinds[data.kind[i]].mesh.bounds.max.y * data.scale[i] - 1.5f);
                var b = new Bounds(p + Vector3.up * (0.6f + over * 0.5f), new Vector3(2.5f, 1.8f + over, 2.5f));
                if (has[c]) chunkBounds[c].Encapsulate(b); else { chunkBounds[c] = b; has[c] = true; }
            }
            chunkItems = new int[tmp.Length][];
            for (int i = 0; i < tmp.Length; i++) chunkItems[i] = tmp[i].ToArray();
            lists = new List<Matrix4x4>[kinds.Length * 2];               // near mesh, then far mesh
            blocks = new MaterialPropertyBlock[kinds.Length * 2];
            for (int k = 0; k < kinds.Length; k++)
            {
                lists[k] = new List<Matrix4x4>(2048); lists[kinds.Length + k] = new List<Matrix4x4>(kinds[k].farBlend > 0f ? 2048 : 256);
                blocks[k] = new MaterialPropertyBlock(); blocks[kinds.Length + k] = new MaterialPropertyBlock();
            }
            if (viewCamera == null) viewCamera = Camera.main;
            BuildDistant();
        }

        const float DistantChunk = 32f;

        /// <summary>Green grass with a far mesh goes on past its radius; the dry one does not (its gold read as dots on the hills).</summary>
        static bool GoesOn(Kind k) => k.farMesh != null && (k.name.StartsWith("GrassOlive") || k.name.StartsWith("pasto_oliva"));

        /// <summary>The far tufts, picked once and stored ready to draw in 32 m squares: per frame only whole squares are tested.</summary>
        void BuildDistant()
        {
            var squares = new Dictionary<Vector2Int, List<int>[]>();
            for (int i = 0; i < data.positions.Length; i++)
            {
                int k = data.kind[i];
                if (!GoesOn(kinds[k])) continue;
                var p = data.positions[i];
                float h = Mathf.Repeat(p.x * 12.9898f + p.z * 78.233f, 1f);       // the same tufts every time
                if (h > distantKeep) continue;
                var key = new Vector2Int(Mathf.FloorToInt(p.x / DistantChunk), Mathf.FloorToInt(p.z / DistantChunk));
                if (!squares.TryGetValue(key, out var per)) squares[key] = per = new List<int>[kinds.Length];
                (per[k] ??= new List<int>()).Add(i);
            }
            distant = new Distant[squares.Count];
            int d = 0;
            var wide = Matrix4x4.Scale(new Vector3(distantWiden, distantTall, distantWiden));
            foreach (var per in squares.Values)
            {
                var s = new Distant { tufts = new Matrix4x4[kinds.Length][], ids = new int[kinds.Length][] };
                bool any = false;
                for (int k = 0; k < kinds.Length; k++)
                {
                    if (per[k] == null) continue;
                    s.ids[k] = per[k].ToArray(); s.tufts[k] = new Matrix4x4[per[k].Count];
                    for (int j = 0; j < s.ids[k].Length; j++)
                    {
                        s.tufts[k][j] = OnSlope(data.positions[s.ids[k][j]]) * matrices[s.ids[k][j]] * wide;
                        var b = new Bounds(data.positions[s.ids[k][j]] + Vector3.up * 0.6f, new Vector3(3f, 2f, 3f));
                        if (any) s.bounds.Encapsulate(b); else { s.bounds = b; any = true; }
                    }
                }
                distant[d++] = s;
            }
            farLists = new List<Matrix4x4>[kinds.Length]; farBlocks = new MaterialPropertyBlock[kinds.Length];
            for (int k = 0; k < kinds.Length; k++)
                if (GoesOn(kinds[k])) { farLists[k] = new List<Matrix4x4>(4096); farBlocks[k] = new MaterialPropertyBlock(); }
        }

        /// <summary>Leans a far tuft with the ground, so it takes the light of the slope under it and not that of flat ground (light dots on a shaded hill).</summary>
        static Matrix4x4 OnSlope(Vector3 p)
        {
            foreach (var t in Terrain.activeTerrains)
            {
                Vector3 o = t.transform.position, size = t.terrainData.size;
                float u = (p.x - o.x) / size.x, v = (p.z - o.z) / size.z;
                if (u < 0f || u >= 1f || v < 0f || v >= 1f) continue;
                var lean = Quaternion.FromToRotation(Vector3.up, t.terrainData.GetInterpolatedNormal(u, v));
                return Matrix4x4.Translate(p) * Matrix4x4.Rotate(lean) * Matrix4x4.Translate(-p);
            }
            return Matrix4x4.identity;
        }

        /// <summary>Fades in over the band where the near tufts thin out (same dither, the other half of the pixels) and out before distantRadius.</summary>
        void ApplyDistantBands()
        {
            appliedDistant = distantRadius;
            for (int k = 0; k < kinds.Length; k++)
            {
                if (farBlocks[k] == null) continue;
                float r = Radius(k);
                farBlocks[k].SetVector(LodInId, new Vector4(r * (1f - Mathf.Max(0.05f, ditherFraction)), r, 0f, 0f));
                farBlocks[k].SetVector(LodOutId, new Vector4(distantRadius * 0.65f, distantRadius, 0f, 0f));
                farBlocks[k].SetFloat(FadeStartId, distantRadius * 0.7f);
                farBlocks[k].SetFloat(FadeEndId, distantRadius);
                farBlocks[k].SetFloat(AOStrengthId, 0.3f);               // no dark foot: at this size it made every tuft a dark dot
                farBlocks[k].SetFloat(WrapId, 0f);                        // lit like the ground: no light wrapped round or shining through
                farBlocks[k].SetFloat(TransId, 0f);
                farBlocks[k].SetColor(BaseColorId, kinds[k].material.GetColor(BaseColorId) * (kinds[k].name.StartsWith("pasto_") ? distantTintAlpine : distantTint));
            }
        }

        int DrawDistant(Vector3 c)
        {
            if (distantRadius <= 0f) return 0;
            if (appliedDistant != distantRadius) ApplyDistantBands();
            for (int k = 0; k < farLists.Length; k++) farLists[k]?.Clear();
            for (int d = 0; d < distant.Length; d++)
            {
                var s = distant[d];
                if (s.bounds.SqrDistance(c) > distantRadius * distantRadius) continue;
                Vector3 e = s.bounds.extents, v = s.bounds.center - c;
                float reach = new Vector3(Mathf.Abs(v.x) + e.x, Mathf.Abs(v.y) + e.y, Mathf.Abs(v.z) + e.z).sqrMagnitude;     // its farthest corner
                bool seen = false;
                for (int k = 0; k < s.tufts.Length; k++)
                {
                    if (s.tufts[k] == null) continue;
                    float start = Radius(k) * (1f - ditherFraction);
                    if (reach < start * start) continue;                      // all of it inside the near grass
                    if (!seen) { if (!GeometryUtility.TestPlanesAABB(planes, s.bounds)) break; seen = true; }
                    farLists[k].AddRange(s.tufts[k]);
                }
            }
            int n = 0;
            for (int k = 0; k < farLists.Length; k++)
            {
                var list = farLists[k];
                if (list == null || list.Count == 0) continue;
                n += list.Count;
                var rp = new RenderParams(kinds[k].material) { worldBounds = WorldBounds, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false, matProps = farBlocks[k] };
                for (int start = 0; start < list.Count; start += 1023)
                    Graphics.RenderMeshInstanced(rp, kinds[k].farMesh, 0, list, Mathf.Min(1023, list.Count - start), start);
            }
            return n;
        }

        /// <summary>How much of the wanted kinds (feel[kind] == what) grows round p: the summed height (m) of the tufts whose root
        /// is within reach. Only the chunks it touches are read; no allocation.</summary>
        public float Growth(Vector3 p, float reach, byte[] feel, byte what)
        {
            if (chunkItems == null) return 0f;
            int x0 = Mathf.Max(0, (int)((p.x - reach - origin.x) / chunkSize)), x1 = Mathf.Min(cw - 1, (int)((p.x + reach - origin.x) / chunkSize));
            int z0 = Mathf.Max(0, (int)((p.z - reach - origin.y) / chunkSize)), z1 = Mathf.Min(ch - 1, (int)((p.z + reach - origin.y) / chunkSize));
            float sum = 0f;
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    var items = chunkItems[x + z * cw];
                    for (int j = 0; j < items.Length; j++)
                    {
                        int i = items[j];
                        if (i < 0) continue;
                        int k = data.kind[i];
                        if (feel[k] != what) continue;
                        var q = data.positions[i]; float dx = q.x - p.x, dz = q.z - p.z;
                        if (dx * dx + dz * dz < reach * reach) sum += kinds[k].mesh.bounds.max.y * data.scale[i];
                    }
                }
            return sum;
        }

        float Radius(int k) => kinds[k].radius * radiusScale;
        bool Blends(int k) => kinds[k].farMesh != null && kinds[k].farBlend > 0f;

        /// <summary>The fade bands of every kind, from its radius: dither over the outer ditherFraction, shrink over the outer
        /// shrinkFraction (both end exactly at the radius, where the tuft is gone - nothing is cut off while still visible).</summary>
        void ApplyBands()
        {
            appliedDistant = -1f;               // its fade-in follows the near bands
            appliedScale = radiusScale; appliedDither = ditherFraction; appliedShrink = shrinkFraction;
            maxRadius = 0f;
            for (int k = 0; k < kinds.Length; k++)
            {
                float r = Radius(k);
                maxRadius = Mathf.Max(maxRadius, r);
                // the cross-fade of the two meshes scales with the radius, so it always ends before the outer dither starts
                var swap = Blends(k) ? new Vector4(kinds[k].farFrom * radiusScale, (kinds[k].farFrom + kinds[k].farBlend) * radiusScale, 0f, 0f) : Vector4.zero;
                var edge = ditherFraction > 0f ? new Vector4(r * (1f - ditherFraction), r, 0f, 0f) : Vector4.zero;
                for (int far = 0; far < 2; far++)
                {
                    var b = blocks[k + far * kinds.Length];
                    b.SetVector(LodInId, far == 1 ? swap : Vector4.zero);
                    b.SetVector(LodOutId, far == 0 && Blends(k) ? swap : edge);
                    b.SetFloat(FadeStartId, shrinkFraction > 0f ? r * (1f - shrinkFraction) : 0f);
                    b.SetFloat(FadeEndId, shrinkFraction > 0f ? r : 0f);
                }
            }
        }

        Vector4 P(int i) => new Vector4(planes[i].normal.x, planes[i].normal.y, planes[i].normal.z, planes[i].distance);

        // the box corner farthest behind the plane is still in front of it
        static bool Inside(Vector4 p, Bounds b)
        {
            Vector3 c = b.center, e = b.extents;
            return p.x * c.x + p.y * c.y + p.z * c.z + p.w - (Mathf.Abs(p.x) * e.x + Mathf.Abs(p.y) * e.y + Mathf.Abs(p.z) * e.z) >= 0f;
        }

        void LateUpdate()
        {
            if (viewCamera == null) return;
            if (appliedScale != radiusScale || appliedDither != ditherFraction || appliedShrink != shrinkFraction) ApplyBands();
            for (int k = 0; k < lists.Length; k++) lists[k].Clear();
            Vector3 c = viewCamera.transform.position;
            GeometryUtility.CalculateFrustumPlanes(viewCamera, planes);
            int x0 = Mathf.Max(0, (int)((c.x - maxRadius - origin.x) / chunkSize)), x1 = Mathf.Min(cw - 1, (int)((c.x + maxRadius - origin.x) / chunkSize));
            int z0 = Mathf.Max(0, (int)((c.z - maxRadius - origin.y) / chunkSize)), z1 = Mathf.Min(ch - 1, (int)((c.z + maxRadius - origin.y) / chunkSize));
            Vector4 p0 = P(0), p1 = P(1), p2 = P(2), p3 = P(3), p4 = P(4), p5 = P(5);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    int ci = x + z * cw;
                    var items = chunkItems[ci];
                    if (items.Length == 0) continue;
                    var b = chunkBounds[ci];
                    if (b.SqrDistance(c) > maxRadius * maxRadius || !GeometryUtility.TestPlanesAABB(planes, b)) continue;
                    // whole chunk inside the view (its box in front of every plane): no per-tuft test
                    bool inside = Inside(p0, b) && Inside(p1, b) && Inside(p2, b) && Inside(p3, b) && Inside(p4, b) && Inside(p5, b);
                    for (int j = 0; j < items.Length; j++)
                    {
                        int i = items[j];
                        if (i < 0) continue;
                        int k = data.kind[i];
                        float r = kinds[k].radius * radiusScale;
                        var pos = data.positions[i];
                        float d2 = (pos - c).sqrMagnitude;
                        if (d2 >= r * r) continue;
                        if (!inside)
                        {
                            float cy = pos.y + 0.6f, rr = -radius[i];
                            if (p0.x * pos.x + p0.y * cy + p0.z * pos.z + p0.w < rr || p1.x * pos.x + p1.y * cy + p1.z * pos.z + p1.w < rr ||
                                p2.x * pos.x + p2.y * cy + p2.z * pos.z + p2.w < rr || p3.x * pos.x + p3.y * cy + p3.z * pos.z + p3.w < rr ||
                                p4.x * pos.x + p4.y * cy + p4.z * pos.z + p4.w < rr || p5.x * pos.x + p5.y * cy + p5.z * pos.z + p5.w < rr) continue;
                        }
                        if (kinds[k].farBlend > 0f && kinds[k].farMesh != null)
                        {
                            float from = kinds[k].farFrom * radiusScale, to = from + kinds[k].farBlend * radiusScale;
                            if (d2 < to * to) lists[k].Add(matrices[i]);
                            if (d2 > from * from) lists[kinds.Length + k].Add(matrices[i]);
                            continue;
                        }
                        bool far = kinds[k].farMesh != null && d2 > kinds[k].farFrom * kinds[k].farFrom;
                        lists[far ? kinds.Length + k : k].Add(matrices[i]);
                    }
                }
            int vis = 0;
            for (int l = 0; l < lists.Length; l++)
            {
                var list = lists[l];
                if (list.Count == 0) continue;
                vis += list.Count;
                int k = l % kinds.Length;
                var mesh = l < kinds.Length ? kinds[k].mesh : kinds[k].farMesh;
                // never a shadow caster: no shadow-pass draw for thousands of blades on the Adreno 610
                var rp = new RenderParams(kinds[k].material) { worldBounds = WorldBounds, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = true, matProps = blocks[l] };
                for (int start = 0; start < list.Count; start += 1023)
                    Graphics.RenderMeshInstanced(rp, mesh, 0, list, Mathf.Min(1023, list.Count - start), start);
            }
            Visible = vis + DrawDistant(c);
        }
    }
}
