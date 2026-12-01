using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Wilds
{
    /// <summary>
    /// Distance bands (metres from the camera to the tree's root) where two LODs are drawn at once and dither-cross-fade
    /// in the Wilds/Vegetation shader. The materials of each LOD carry the same numbers (_LodIn / _LodOut).
    /// </summary>
    public static class LodBands
    {
        // LOD0 (real object) -> LOD1, an OVERLAPPING dither: LOD1 fades in from NearStart to NearMid while LOD0 is still whole,
        // then LOD0 fades out from NearMid to NearEnd over a whole LOD1. One LOD is always complete, so a tree is never half
        // see-through (a complementary dither of two different alpha-card sets is).
        public const float NearStart = 31f, NearMid = 32.5f, NearEnd = 34f;
        // LOD1 -> LOD2: a hard switch. Two alpha-tested foliage LODs dithered against each other read as see-through ghosts,
        // and Unity's mobile guidance is to avoid LOD cross-fade on low-end GPUs anyway. Measured on an Adreno 610: the
        // ~1000-triangle LOD1 out to 96 m was a quarter of the frame; at 55 m a tree is a few dozen pixels wide.
        public const float FarStart = 55f, FarEnd = 55f;
        public const float SaplingFade = 6f;                   // saplings and bushes fade out over the last 6 m of their range
    }

    /// <summary>
    /// Draws thousands of trees, saplings and bushes with GPU instancing, in three real-3D levels of detail:
    ///  - near the camera each tree is a pooled GameObject (LOD0 mesh, collider, ResourceNode: it can be felled). The pool is
    ///    filled before the first frame and objects are only re-activated, never instantiated while walking; at most a few are
    ///    switched on per frame (the nearest first; the urgent ones are never delayed);
    ///  - to lod1Radius the ~600-1000-triangle mesh, to farRadius the ~150-triangle crown masses.
    /// The LOD classification of each 64 m chunk is cached and refreshed for one chunk in sliceFrames per frame (time slicing),
    /// together with a terrain line-of-sight test (a chunk hidden behind a hill is not drawn). The frustum test runs every
    /// frame and per tree (a bounding sphere against the six planes), so nothing behind the camera is drawn and turning the
    /// camera never shows a late tree. Nothing is allocated per frame.
    /// Shadows: a near tree casts its shadow from a cheaper mesh (its LOD1, a child renderer in "shadows only" mode) and only
    /// when that shadow can reach the view; trees from NearStart to the end of LOD1 (within the shadow distance) cast shadows
    /// from their LOD2 masses, again only when the shadow can reach the view. Far (LOD2) trees cast none.
    /// </summary>
    // Runs after the camera rig (default order 0) in LateUpdate: the LOD lists, the proxies and the frustum test all use the
    // camera position of THIS frame, the same one the shader's dither bands see - never last frame's.
    [DefaultExecutionOrder(1000)]
    public class TreeField : MonoBehaviour
    {
        [Serializable]
        public class Kind
        {
            public string name;
            public Mesh lod1;                 // medium mesh (or the only mesh of a sapling)
            public Material[] lod1Materials;  // one per submesh
            public Mesh lod2;                 // far mesh (null = not drawn beyond lod1Radius / maxDistance)
            public Material[] lod2Materials;  // one per submesh
            public GameObject nearPrefab;     // pooled, choppable stand-in (null = never proxied)
            public float maxDistance = 0;     // >0 overrides the medium radius for this kind (saplings)
        }

        public TreeFieldData data;
        public Kind[] kinds;
        public Transform player;
        public Camera viewCamera;
        public float nearRadius = LodBands.NearEnd;   // proxies must exist before LOD0 starts to show (fade-out band end)
        public float lod1Radius = LodBands.FarEnd;
        public float farRadius = 450f;
        public float chunkSize = 64f;
        public float proxyHysteresis = 6f;            // a proxy is made at nearRadius and only released past nearRadius + this
        public int prewarmPerKind = 32;               // near objects created up front per kind (the pool still grows if needed)
        public int activationsPerFrame = 4;           // non-urgent proxies switched on per frame
        public int sliceFrames = 4;                   // the LOD classification of every chunk is refreshed every N frames
        public bool mediumShadows = true;             // trees between NearStart and the end of LOD1 cast LOD2-mesh shadows
        public bool drawMedium = true, drawFar = true;   // measurement switches (PerfProbe): LOD1 / LOD2 on or off
        public bool terrainOcclusion = true;          // chunks behind hills (terrain line of sight) are not drawn
        public float occlusionFrom = 60f;             // only chunks farther than this are tested (near ones always draw)

        class Proxy { public GameObject go; public Renderer shadow; public int kind; }

        Matrix4x4[] matrices;
        bool[] felled;
        readonly Dictionary<int, Proxy> proxies = new Dictionary<int, Proxy>();
        Stack<Proxy>[] pools;
        List<int>[,] chunks;
        Bounds[,] chunkBounds;
        Bounds[] kindBounds;
        int cw, ch;
        Vector2 origin;
        // per chunk, per kind: cached LOD lists of tree indices (refreshed in time slices)
        List<int>[,][] c1, c2, cs;
        bool[,] hidden;                               // chunk behind the terrain (refreshed with its slice)
        Vector4[] spheres;                            // per tree: bounding sphere (xyz centre, w radius)
        float[] heights;                              // per tree: crown top above the root (shadow length)
        readonly Vector4[] fp = new Vector4[6];       // frustum planes as (normal, distance)
        float[] terrainH; int terrainRes; Vector3 terrainPos, terrainSize;
        List<Matrix4x4>[] l1, l2, ls;
        readonly Plane[] planes = new Plane[6];
        readonly List<int> release = new List<int>();
        readonly List<int> pending = new List<int>();
        readonly List<float> pendingD = new List<float>();
        int frame;
        bool started;
        static readonly Bounds WorldBounds = new Bounds(new Vector3(350, 100, 350), new Vector3(2000, 600, 2000));

        public int VisibleMedium { get; private set; }
        public int VisibleFar { get; private set; }
        public int MediumShadowCasters { get; private set; }
        public int NearShadowsOn { get; private set; }
        public int ProxyCount => proxies.Count;
        public int FelledCount { get; private set; }
        public bool IsFelled(int i) => felled != null && i >= 0 && i < felled.Length && felled[i];

        void Awake()
        {
            int n = data != null && data.positions != null ? data.positions.Length : 0;
            matrices = new Matrix4x4[n];
            felled = new bool[n];
            Vector2 min = n > 0 ? new Vector2(float.MaxValue, float.MaxValue) : Vector2.zero, max = n > 0 ? -min : Vector2.zero;
            for (int i = 0; i < n; i++)
            {
                var p = data.positions[i];
                matrices[i] = Matrix4x4.TRS(p, Quaternion.Euler(0, data.yaw[i], 0), Vector3.one * data.scale[i]);
                min = Vector2.Min(min, new Vector2(p.x, p.z)); max = Vector2.Max(max, new Vector2(p.x, p.z));
            }
            origin = min;
            cw = Mathf.Max(1, Mathf.CeilToInt((max.x - min.x) / chunkSize) + 1);
            ch = Mathf.Max(1, Mathf.CeilToInt((max.y - min.y) / chunkSize) + 1);
            chunks = new List<int>[cw, ch];
            chunkBounds = new Bounds[cw, ch];
            c1 = new List<int>[cw, ch][]; c2 = new List<int>[cw, ch][]; cs = new List<int>[cw, ch][];
            hidden = new bool[cw, ch];
            for (int x = 0; x < cw; x++)
                for (int z = 0; z < ch; z++)
                {
                    chunks[x, z] = new List<int>();
                    c1[x, z] = new List<int>[kinds.Length]; c2[x, z] = new List<int>[kinds.Length]; cs[x, z] = new List<int>[kinds.Length];
                    for (int k = 0; k < kinds.Length; k++) { c1[x, z][k] = new List<int>(); c2[x, z][k] = new List<int>(); cs[x, z][k] = new List<int>(); }
                }
            var hasBounds = new bool[cw, ch];
            kindBounds = new Bounds[kinds.Length];
            for (int k = 0; k < kinds.Length; k++) kindBounds[k] = KindBounds(kinds[k]);
            spheres = new Vector4[n]; heights = new float[n];
            for (int i = 0; i < n; i++)
            {
                var tb = TreeBounds(i, 0.5f);
                spheres[i] = new Vector4(tb.center.x, tb.center.y, tb.center.z, tb.extents.magnitude);
                heights[i] = tb.max.y - data.positions[i].y;
            }
            CacheTerrain();
            for (int i = 0; i < n; i++)
            {
                var p = data.positions[i];
                int cx = (int)((p.x - origin.x) / chunkSize), cz = (int)((p.z - origin.y) / chunkSize);
                chunks[cx, cz].Add(i);
                var b = TreeBounds(i, 2f);
                if (hasBounds[cx, cz]) chunkBounds[cx, cz].Encapsulate(b); else { chunkBounds[cx, cz] = b; hasBounds[cx, cz] = true; }
            }
            pools = new Stack<Proxy>[kinds.Length];
            l1 = new List<Matrix4x4>[kinds.Length]; l2 = new List<Matrix4x4>[kinds.Length]; ls = new List<Matrix4x4>[kinds.Length];
            for (int k = 0; k < kinds.Length; k++) { pools[k] = new Stack<Proxy>(); l1[k] = new List<Matrix4x4>(1024); l2[k] = new List<Matrix4x4>(2048); ls[k] = new List<Matrix4x4>(512); }
            if (viewCamera == null) viewCamera = Camera.main;

            for (int k = 0; k < kinds.Length; k++)
            {
                var kd = kinds[k];
                if (kd.nearPrefab == null) continue;
                // a near object without a mesh renders nothing while its LOD1 is already faded out: a hole in the forest
                var mf = kd.nearPrefab.GetComponentInChildren<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) Debug.LogError("Wilds: TreeField near prefab " + kd.nearPrefab.name + " has no mesh - trees of kind " + kd.name + " will be invisible within " + LodBands.NearEnd + " m. Re-run Wilds/Phase 3B.");
                // pre-warm: the near objects a walk needs exist before the first frame (no Instantiate while playing)
                for (int j = 0; j < prewarmPerKind; j++) pools[k].Push(NewProxy(k));
            }
        }

        /// <summary>Copy of the terrain heights (read only: the heightmap is never written) for the line-of-sight test.</summary>
        void CacheTerrain()
        {
            var t = Terrain.activeTerrain;
            if (t == null || t.terrainData == null) return;
            var td = t.terrainData;
            terrainRes = td.heightmapResolution;
            var h = td.GetHeights(0, 0, terrainRes, terrainRes);
            terrainH = new float[terrainRes * terrainRes];
            for (int z = 0; z < terrainRes; z++)
                for (int x = 0; x < terrainRes; x++) terrainH[x + z * terrainRes] = h[z, x] * td.size.y;
            terrainPos = t.transform.position; terrainSize = td.size;
        }

        float TerrainHeight(float wx, float wz)
        {
            float fx = (wx - terrainPos.x) / terrainSize.x * (terrainRes - 1), fz = (wz - terrainPos.z) / terrainSize.z * (terrainRes - 1);
            int x = Mathf.Clamp((int)(fx + 0.5f), 0, terrainRes - 1), z = Mathf.Clamp((int)(fz + 0.5f), 0, terrainRes - 1);
            return terrainH[x + z * terrainRes] + terrainPos.y;
        }

        /// <summary>True when the ground blocks every line from the eye to the top of the chunk (its centre and four corners).
        /// Conservative: the lines aim at the top of the tallest crown and the ground must rise 1 m above a line to block it.</summary>
        bool BehindTerrain(Vector3 eye, Bounds b)
        {
            if (terrainH == null) return false;
            float top = b.max.y;
            for (int t = 0; t < 5; t++)
            {
                Vector3 target = t == 0 ? new Vector3(b.center.x, top, b.center.z)
                    : new Vector3((t & 1) == 0 ? b.min.x : b.max.x, top, (t & 2) == 0 ? b.min.z : b.max.z);
                Vector3 d = target - eye;
                float len = Mathf.Sqrt(d.x * d.x + d.z * d.z);
                int steps = Mathf.Clamp((int)(len / 6f), 4, 80);
                bool blocked = false;
                for (int s = 1; s < steps; s++)
                {
                    float f = (float)s / steps;
                    if (f * len < 3f) continue;                       // the ground under the camera
                    Vector3 p = eye + d * f;
                    if (TerrainHeight(p.x, p.z) > p.y + 1f) { blocked = true; break; }
                }
                if (!blocked) return false;
            }
            return true;
        }

        bool InView(int i)
        {
            var c = spheres[i];
            for (int p = 0; p < 6; p++)
            {
                var pl = fp[p];
                if (pl.x * c.x + pl.y * c.y + pl.z * c.z + pl.w < -c.w) return false;
            }
            return true;
        }

        /// <summary>Can the tree or the shadow it throws (sun direction L, horizontal shadow reach per metre of height k) be seen?</summary>
        bool ShadowInView(int i, Vector3 L, float k)
        {
            var c = spheres[i];
            float len = heights[i] * k * 0.5f;
            float cx = c.x + L.x * len, cz = c.z + L.z * len, r = c.w + len;
            for (int p = 0; p < 6; p++)
            {
                var pl = fp[p];
                if (pl.x * cx + pl.y * c.y + pl.z * cz + pl.w < -r) return false;
            }
            return true;
        }

        Proxy NewProxy(int k)
        {
            var go = Instantiate(kinds[k].nearPrefab, transform);
            go.SetActive(false);
            var sh = go.transform.Find("Shadow");
            return new Proxy { go = go, kind = k, shadow = sh != null ? sh.GetComponent<Renderer>() : null };
        }

        /// <summary>The real extent of a kind (all of its LOD meshes), as a box around the root: crown width and height included.</summary>
        static Bounds KindBounds(Kind k)
        {
            var b = new Bounds(Vector3.up * 10f, Vector3.one);
            bool any = false;
            void Add(Mesh m) { if (m == null) return; if (any) b.Encapsulate(m.bounds); else { b = m.bounds; any = true; } }
            Add(k.lod1); Add(k.lod2);
            if (k.nearPrefab != null) { var mf = k.nearPrefab.GetComponentInChildren<MeshFilter>(); if (mf != null) Add(mf.sharedMesh); }
            // trees are yawed: use the widest horizontal reach on both axes
            float r = Mathf.Max(Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x)), Mathf.Max(Mathf.Abs(b.min.z), Mathf.Abs(b.max.z)));
            return new Bounds(new Vector3(0, b.center.y, 0), new Vector3(2f * r, b.size.y, 2f * r));
        }

        Bounds TreeBounds(int i, float margin)
        {
            int k = data.kind[i];
            var kb = k < kindBounds.Length ? kindBounds[k] : new Bounds(Vector3.up * 15f, new Vector3(20, 32, 20));
            float s = data.scale[i];
            return new Bounds(data.positions[i] + kb.center * s, kb.size * s + Vector3.one * (2f * margin));
        }

        /// <summary>Box that holds a tree AND the shadow it throws on the ground for the current sun (light direction L).</summary>
        static Bounds WithShadow(Bounds b, Vector3 L)
        {
            if (L.y > -0.05f) return b;
            float len = b.size.y / Mathf.Max(0.25f, -L.y);
            var moved = b; moved.center += new Vector3(L.x, 0f, L.z) * len;
            b.Encapsulate(moved);
            return b;
        }

        void LateUpdate()
        {
            if (viewCamera == null || matrices == null) return;
            GeometryUtility.CalculateFrustumPlanes(viewCamera, planes);
            for (int p = 0; p < 6; p++) fp[p] = new Vector4(planes[p].normal.x, planes[p].normal.y, planes[p].normal.z, planes[p].distance);
            UpdateProxies();
            RefreshSlices();
            BuildLists();
            Draw();
            frame++;
            started = true;
        }

        // ------------------------------------------------------------------ near objects

        void UpdateProxies()
        {
            Vector3 pp = viewCamera.transform.position;
            float keep = (nearRadius + proxyHysteresis) * (nearRadius + proxyHysteresis), want = nearRadius * nearRadius;
            float urgent = LodBands.NearMid * LodBands.NearMid;

            release.Clear();
            foreach (var kv in proxies)
            {
                if (kv.Value.go == null) { felled[kv.Key] = true; FelledCount++; release.Add(kv.Key); continue; }   // chopped down
                if ((data.positions[kv.Key] - pp).sqrMagnitude > keep)
                {
                    kv.Value.go.SetActive(false);
                    pools[kv.Value.kind].Push(kv.Value);
                    release.Add(kv.Key);
                }
            }
            for (int r = 0; r < release.Count; r++) proxies.Remove(release[r]);

            // candidates, nearest first (plain loops: no closures, no allocation)
            pending.Clear(); pendingD.Clear();
            int x0 = Mathf.Clamp((int)((pp.x - nearRadius - origin.x) / chunkSize), 0, cw - 1), x1 = Mathf.Clamp((int)((pp.x + nearRadius - origin.x) / chunkSize), 0, cw - 1);
            int z0 = Mathf.Clamp((int)((pp.z - nearRadius - origin.y) / chunkSize), 0, ch - 1), z1 = Mathf.Clamp((int)((pp.z + nearRadius - origin.y) / chunkSize), 0, ch - 1);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    var list = chunks[x, z];
                    for (int j = 0; j < list.Count; j++)
                    {
                        int i = list[j];
                        if (felled[i] || kinds[data.kind[i]].nearPrefab == null || proxies.ContainsKey(i)) continue;
                        float d2 = (data.positions[i] - pp).sqrMagnitude;
                        if (d2 > want) continue;
                        int at = pendingD.Count;
                        while (at > 0 && pendingD[at - 1] > d2) at--;
                        pending.Insert(at, i); pendingD.Insert(at, d2);
                    }
                }
            // a budget per frame (no burst of activations in one frame); anything already inside the LOD1 fade-in is
            // activated at once, else it would be a hole
            int budget = started ? activationsPerFrame : int.MaxValue;
            for (int j = 0; j < pending.Count; j++)
            {
                if (budget <= 0 && pendingD[j] > urgent) break;
                Activate(pending[j]);
                budget--;
            }

            // near shadows: only from trees whose shadow can fall inside the view
            var sun = RenderSettings.sun;
            Vector3 L = sun != null ? sun.transform.forward : Vector3.down;
            bool sunUp = sun != null && sun.intensity > 0.01f && sun.shadows != LightShadows.None;
            int on = 0;
            foreach (var kv in proxies)
            {
                var px = kv.Value;
                if (px.shadow == null || px.go == null) continue;
                bool cast = sunUp && GeometryUtility.TestPlanesAABB(planes, WithShadow(TreeBounds(kv.Key, 0.5f), L));
                if (px.shadow.enabled != cast) px.shadow.enabled = cast;
                if (cast) on++;
            }
            NearShadowsOn = on;
        }

        void Activate(int i)
        {
            int k = data.kind[i];
            var pool = pools[k];
            var px = pool.Count > 0 ? pool.Pop() : NewProxy(k);
            px.go.transform.SetPositionAndRotation(data.positions[i], Quaternion.Euler(0, data.yaw[i], 0));
            px.go.transform.localScale = Vector3.one * data.scale[i];
            px.go.SetActive(true);
            proxies[i] = px;
        }

        // ------------------------------------------------------------------ medium / far

        /// <summary>Re-classifies the chunks of this time slice (each chunk every sliceFrames frames; all of them on the first frame).</summary>
        void RefreshSlices()
        {
            Vector3 c = viewCamera.transform.position;
            float far2 = farRadius * farRadius, mid2 = lod1Radius * lod1Radius, far0 = lod1Radius * lod1Radius;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            float sd = Mathf.Min(urp != null ? urp.shadowDistance : 60f, lod1Radius);     // far (LOD2) trees cast no shadow
            float sh2 = mediumShadows ? sd * sd : 0f, near2 = LodBands.NearStart * LodBands.NearStart;
            float occ2 = occlusionFrom * occlusionFrom;
            int slice = Mathf.Max(1, sliceFrames);
            for (int x = 0; x < cw; x++)
                for (int z = 0; z < ch; z++)
                {
                    if (started && ((x + z * cw) % slice) != (frame % slice)) continue;
                    var a1 = c1[x, z]; var a2 = c2[x, z]; var a3 = cs[x, z];
                    for (int k = 0; k < kinds.Length; k++) { a1[k].Clear(); a2[k].Clear(); a3[k].Clear(); }
                    var list = chunks[x, z];
                    hidden[x, z] = false;
                    if (list.Count == 0 || chunkBounds[x, z].SqrDistance(c) > far2) continue;
                    hidden[x, z] = terrainOcclusion && chunkBounds[x, z].SqrDistance(c) > occ2 && BehindTerrain(c, chunkBounds[x, z]);
                    for (int j = 0; j < list.Count; j++)
                    {
                        int i = list[j];
                        if (felled[i]) continue;
                        int kind = data.kind[i];
                        var k = kinds[kind];
                        float d2 = (data.positions[i] - c).sqrMagnitude;
                        // medium LOD: from where the real object starts to fade out (even while its proxy is still alive) ...
                        float m2 = k.maxDistance > 0 ? k.maxDistance * k.maxDistance : mid2;
                        float in2 = k.nearPrefab != null ? near2 : 0f;
                        if (d2 >= in2 && d2 < m2) a1[kind].Add(i);
                        // ... far LOD: from the start of the far band
                        if (k.lod2 != null && d2 >= far0 && d2 < far2) a2[kind].Add(i);
                        // medium-distance shadows (the near objects cast their own)
                        if (k.nearPrefab != null && k.lod2 != null && d2 >= near2 && d2 < sh2) a3[kind].Add(i);
                    }
                }
        }

        void BuildLists()
        {
            for (int k = 0; k < kinds.Length; k++) { l1[k].Clear(); l2[k].Clear(); ls[k].Clear(); }
            var sun = RenderSettings.sun;
            Vector3 L = sun != null ? sun.transform.forward : Vector3.down;
            bool shadows = mediumShadows && sun != null && sun.intensity > 0.01f && sun.shadows != LightShadows.None;
            float reach = L.y < -0.05f ? 1f / Mathf.Max(0.25f, -L.y) : 0f;       // horizontal shadow length per metre of height
            Vector3 Lh = new Vector3(L.x, 0f, L.z);
            for (int x = 0; x < cw; x++)
                for (int z = 0; z < ch; z++)
                {
                    if (chunks[x, z].Count == 0) continue;
                    var b = chunkBounds[x, z];
                    bool visible = !hidden[x, z] && GeometryUtility.TestPlanesAABB(planes, b);
                    if (visible)
                    {
                        // per tree: a chunk straddling the view edge does not draw its trees behind the camera
                        var a1 = c1[x, z]; var a2 = c2[x, z];
                        for (int k = 0; k < kinds.Length; k++)
                        {
                            var s1 = a1[k]; var d1 = l1[k];
                            for (int j = 0; j < s1.Count; j++) { int i = s1[j]; if (InView(i)) d1.Add(matrices[i]); }
                            var s2 = a2[k]; var d2 = l2[k];
                            for (int j = 0; j < s2.Count; j++) { int i = s2[j]; if (InView(i)) d2.Add(matrices[i]); }
                        }
                    }
                    // a tree outside the view can still throw its shadow into it; one whose shadow cannot reach the view casts none
                    if (shadows && (visible || GeometryUtility.TestPlanesAABB(planes, WithShadow(b, L))))
                    {
                        var a3 = cs[x, z];
                        for (int k = 0; k < kinds.Length; k++)
                        {
                            var s3 = a3[k]; var d3 = ls[k];
                            for (int j = 0; j < s3.Count; j++) { int i = s3[j]; if (ShadowInView(i, Lh, reach)) d3.Add(matrices[i]); }
                        }
                    }
                }
        }

        void Draw()
        {
            int mid = 0, far = 0, shadowCasters = 0;
            for (int k = 0; k < kinds.Length; k++)
            {
                var kind = kinds[k];
                if (kind.lod1 != null && l1[k].Count > 0 && drawMedium)
                    for (int s = 0; s < kind.lod1.subMeshCount && s < kind.lod1Materials.Length; s++)
                        DrawBatched(kind.lod1, s, kind.lod1Materials[s], l1[k], ShadowCastingMode.Off);
                if (kind.lod2 != null && l2[k].Count > 0 && drawFar)
                    for (int s = 0; s < kind.lod2.subMeshCount && s < kind.lod2Materials.Length; s++)
                        DrawBatched(kind.lod2, s, kind.lod2Materials[s], l2[k], ShadowCastingMode.Off);
                if (kind.lod2 != null && ls[k].Count > 0)
                    for (int s = 0; s < kind.lod2.subMeshCount && s < kind.lod2Materials.Length; s++)
                        DrawBatched(kind.lod2, s, kind.lod2Materials[s], ls[k], ShadowCastingMode.ShadowsOnly);
                mid += l1[k].Count; far += l2[k].Count; shadowCasters += ls[k].Count;
            }
            VisibleMedium = mid; VisibleFar = far; MediumShadowCasters = shadowCasters;
        }

        static void DrawBatched(Mesh mesh, int submesh, Material mat, List<Matrix4x4> list, ShadowCastingMode shadows)
        {
            var rp = new RenderParams(mat) { worldBounds = WorldBounds, shadowCastingMode = shadows, receiveShadows = true };
            for (int start = 0; start < list.Count; start += 1023)
                Graphics.RenderMeshInstanced(rp, mesh, submesh, list, Mathf.Min(1023, list.Count - start), start);
        }
    }
}
