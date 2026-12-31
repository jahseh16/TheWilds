using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Wilds.Gameplay;

namespace Wilds
{
    public enum TreeSound { Hit, Crack, Landed }

    /// <summary>
    /// Distance bands (metres from the camera to the tree's root). Each LOD change is an OVERLAPPING dither in the
    /// Wilds/Vegetation shader: the next LOD fades in over the first half of the band while the current one is still whole,
    /// then the current one fades out over the second half above a whole next LOD - one LOD is always complete, so a tree is
    /// never half see-through. The materials of each LOD carry the same numbers (_LodIn / _LodOut, set by Phase 3B).
    /// </summary>
    public static class LodBands
    {
        // the active bubble: real LOD0 trees to 48 m, LOD1 to 100 m, the LOD2 crown masses beyond (to TreeField.farRadius)
        public const float Lod0End = 40f, Lod1End = 80f;
        public const float NearFade = 4f, FarFade = 6f;
        public const float NearStart = Lod0End - 2f * NearFade, NearMid = Lod0End - NearFade, NearEnd = Lod0End;   // 32 / 36 / 40
        public const float FarStart = Lod1End - 2f * FarFade, FarMid = Lod1End - FarFade, FarEnd = Lod1End;       // 68 / 74 / 80
        public const float SaplingFade = 18f;                  // saplings and bushes thin out (dither) over the last 18 m of their range
        public const float PhysicsRadius = 12f;                // invisible collider/hit objects only this close to the player
    }

    /// <summary>
    /// Draws thousands of trees, saplings and bushes with GPU instancing, as an active bubble around the camera:
    ///  - LOD0 (the full tree) to 48 m, LOD1 to 100 m, the ~150-triangle LOD2 crown masses to farRadius; all instanced
    ///    (Graphics.RenderMeshInstanced), with overlapping dither bands between them;
    ///  - every tree is static and inert. Only within PhysicsRadius of the camera does a tree get an invisible pooled object
    ///    (collider + ResourceNode) so it can be hit; its health exists only once it has been hit (HitTree). At 0 health the
    ///    tree leaves the instanced lists at once and a real-bark stump and cut logs (CC0 scans) take its place.
    /// The LOD classification of each 64 m chunk is cached and refreshed for one chunk in sliceFrames per frame (time slicing),
    /// together with a terrain line-of-sight test (a chunk hidden behind a hill is not drawn). The frustum test runs every
    /// frame and per tree (a bounding sphere against the six planes). Nothing is allocated per frame.
    /// Shadows: every tree within the shadow distance (+ margin) casts from its LOD1 mesh - one shape at every distance - and
    /// the set of casters is chosen by DISTANCE with hysteresis, never by the view: turning the camera never switches a shadow
    /// on or off. Trees beyond cast none.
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
            public GameObject nearPrefab;     // full tree (its "Model" holds the LOD0 mesh) + the collider used for hitting it
            public float maxDistance = 0;     // >0 overrides the medium radius for this kind (saplings)
            [NonSerialized] public Mesh lod0;
            [NonSerialized] public Material[] lod0Materials;
            [NonSerialized] public float trunkRadius;   // collider radius of the near prefab at scale 1
        }

        public TreeFieldData data;
        public Kind[] kinds;
        public Transform player;
        public Camera viewCamera;
        public float nearRadius = LodBands.PhysicsRadius;   // invisible hit/collider objects only this close
        public float lod0Radius = LodBands.Lod0End;
        public float lod1Radius = LodBands.Lod1End;
        public float farRadius = 290f;
        public float chunkSize = 64f;
        public float proxyHysteresis = 4f;            // a hit object is made at nearRadius and only released past nearRadius + this
        public int prewarmPerKind = 8;                // hit objects created up front per kind (the pool still grows if needed)
        public int activationsPerFrame = 4;           // non-urgent hit objects switched on per frame
        public int sliceFrames = 4;                   // the LOD classification of every chunk is refreshed every N frames
        public bool mediumShadows = true;             // trees within the shadow distance cast LOD1-mesh shadows
        public bool drawNear = true, drawMedium = true, drawFar = true;   // measurement switches (PerfProbe)
        public bool farImpostors = true;              // far band as 2-triangle impostors where one is baked (-2.5 ms on the Redmi 15)
        public float shadowMargin = 4f;               // casters start this far beyond the shadow distance ...
        public float shadowHysteresis = 6f;           // ... and stop this much farther still (never inside the shadow range)
        public bool terrainOcclusion = true;          // chunks behind hills (terrain line of sight) are not drawn
        public float occlusionFrom = 60f;             // only chunks farther than this are tested (near ones always draw)

        [Header("Felling (real-bark CC0 scans)")]
        public Mesh[] stumpMeshes;
        public Material[] stumpMaterials;             // one per stump mesh
        public float stumpMeshWidth = 1.5f;           // the stump scans' diameter at scale 1
        public Material chipMaterial;                 // bark chips flying off on every hit

        /// <summary>Scope magnification: every LOD band reaches this many times farther (the shader's dither uses the same number).</summary>
        public float Zoom { get; private set; } = 1f;
        static readonly int ZoomId = Shader.PropertyToID("_WildsZoom");

        public void SetZoom(float zoom)
        {
            Zoom = Mathf.Max(1f, zoom);
            Shader.SetGlobalFloat(ZoomId, Zoom);
            if (viewCamera == null || chunks == null) return;
            var c = viewCamera.transform.position;                  // all chunks at once: no half-zoomed frames
            for (int x = 0; x < cw; x++)
                for (int z = 0; z < ch; z++) RefreshChunk(x, z, c);
        }

        class Proxy { public GameObject go; public ResourceNode node; public int kind; }

        Mesh[] crownMeshes;                           // each kind's own far mesh, kept while its impostor is in use
        Material[][] crownMaterials;

        /// <summary>Draws the far band from the impostors in Resources/Impostors (Wilds/Impostores bakes them) or from the
        /// kinds' own crown meshes. A kind without an impostor keeps its mesh.</summary>
        public void SetFarImpostors(bool on, bool oldSet = false)
        {
            if (crownMeshes == null)
            {
                crownMeshes = new Mesh[kinds.Length]; crownMaterials = new Material[kinds.Length][];
                for (int k = 0; k < kinds.Length; k++) { crownMeshes[k] = kinds[k].lod2; crownMaterials[k] = kinds[k].lod2Materials; }
            }
            farImpostors = on;
            for (int k = 0; k < kinds.Length; k++)
            {
                if (crownMeshes[k] == null) continue;
                var mesh = on ? Resources.Load<Mesh>((oldSet ? "Impostors/Imp_" : "Impostors/ImpLit_") + kinds[k].name) : null;
                var mat = on ? Resources.Load<Material>((oldSet ? "Impostors/ImpMat_" : "Impostors/ImpLitMat_") + kinds[k].name) : null;
                bool swap = mesh != null && mat != null;      // the spruces of Island_Extension are 24 triangles already
                kinds[k].lod2 = swap ? mesh : crownMeshes[k];
                kinds[k].lod2Materials = swap ? new[] { mat } : crownMaterials[k];
            }
        }

        Matrix4x4[] matrices;
        bool[] felled, casting;
        internal ForageField Forage { get; set; }
        readonly Dictionary<int, TreeHarvest> health = new Dictionary<int, TreeHarvest>();   // only the trees that have been hit
        readonly Dictionary<int, Proxy> proxies = new Dictionary<int, Proxy>();
        Stack<Proxy>[] pools;
        List<int>[,] chunks;
        Bounds[,] chunkBounds;
        Bounds[] kindBounds;
        int cw, ch;
        Vector2 origin;
        // per chunk, per kind: cached LOD lists of tree indices (refreshed in time slices)
        List<int>[,][] c0, c1, c2, cs;
        bool[,] hidden;                               // chunk behind the terrain (refreshed with its slice)
        Vector4[] spheres;                            // per tree: bounding sphere (xyz centre, w radius)
        readonly Vector4[] fp = new Vector4[6];       // frustum planes as (normal, distance)
        struct HeightTile { public float[] h; public int res; public Vector3 pos, size; }
        HeightTile[] tiles;                           // one per terrain tile (Island and Island_Extension)
        List<Matrix4x4>[] l0, l1, l2, ls;
        readonly Plane[] planes = new Plane[6];
        readonly List<int> release = new List<int>();
        readonly List<int> pending = new List<int>();
        readonly List<float> pendingD = new List<float>();
        WoodChips chips;
        int frame;
        bool started;
        static readonly Bounds WorldBounds = new Bounds(new Vector3(0, 100, 350), new Vector3(2800, 600, 2000));   // both tiles: x -700 .. 700

        public int VisibleNear { get; private set; }
        public int VisibleMedium { get; private set; }
        public int VisibleFar { get; private set; }
        public int MediumShadowCasters { get; private set; }
        public int NearShadowsOn => 0;                // kept for the probe log: near objects no longer render
        public int ProxyCount => proxies.Count;
        public int FelledCount { get; private set; }
        /// <summary>A trunk was hit, gives way or reached the ground (GameAudio plays it).</summary>
        public event Action<TreeSound, Vector3, float> Sounded;      // what, where, radius of the trunk (m)
        public bool IsFelled(int i) => felled != null && i >= 0 && i < felled.Length && felled[i];

        /// <summary>The standing tree, sapling or bush nearest to p (horizontal distance) within radius, from the chunk index:
        /// for animals steering round trunks without colliders (trees only get colliders close to the player). No allocation.</summary>
        public bool NearestTrunk(Vector3 p, float radius, out Vector3 trunk) => Nearest(p, radius, false, out trunk);
        /// <summary>The same, only saplings and bushes: what a survivor pushes through.</summary>
        public bool NearestShrub(Vector3 p, float radius, out Vector3 root) => Nearest(p, radius, true, out root);

        bool Nearest(Vector3 p, float radius, bool shrubs, out Vector3 trunk)
        {
            trunk = default;
            if (chunks == null) return false;
            float best = radius * radius; bool found = false;
            int x0 = Mathf.Clamp((int)((p.x - radius - origin.x) / chunkSize), 0, cw - 1), x1 = Mathf.Clamp((int)((p.x + radius - origin.x) / chunkSize), 0, cw - 1);
            int z0 = Mathf.Clamp((int)((p.z - radius - origin.y) / chunkSize), 0, ch - 1), z1 = Mathf.Clamp((int)((p.z + radius - origin.y) / chunkSize), 0, ch - 1);
            var pos = data.positions;
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    var list = chunks[x, z];
                    for (int j = 0; j < list.Count; j++)
                    {
                        int i = list[j];
                        if (felled[i] || (shrubs && kinds[data.kind[i]].maxDistance <= 0f)) continue;
                        float dx = pos[i].x - p.x, dz = pos[i].z - p.z, d2 = dx * dx + dz * dz;
                        if (d2 < best) { best = d2; trunk = pos[i]; found = true; }
                    }
                }
            return found;
        }

        /// <summary>How many standing trees (no saplings, no bushes) grow within radius of p: how deep in the forest it is. No allocation.</summary>
        public int TreesWithin(Vector3 p, float radius)
        {
            if (chunks == null) return 0;
            int x0 = Mathf.Clamp((int)((p.x - radius - origin.x) / chunkSize), 0, cw - 1), x1 = Mathf.Clamp((int)((p.x + radius - origin.x) / chunkSize), 0, cw - 1);
            int z0 = Mathf.Clamp((int)((p.z - radius - origin.y) / chunkSize), 0, ch - 1), z1 = Mathf.Clamp((int)((p.z + radius - origin.y) / chunkSize), 0, ch - 1);
            int count = 0;
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    var list = chunks[x, z];
                    for (int j = 0; j < list.Count; j++)
                    {
                        int i = list[j];
                        if (felled[i] || kinds[data.kind[i]].maxDistance > 0f) continue;
                        float dx = data.positions[i].x - p.x, dz = data.positions[i].z - p.z;
                        if (dx * dx + dz * dz < radius * radius) count++;
                    }
                }
            return count;
        }

        // Hand-gathered bushes have no hit proxy, stump or falling trunk.
        internal void RemoveBush(int i)
        {
            if (felled[i] || kinds[data.kind[i]].nearPrefab != null) return;
            felled[i] = true;
            var p = data.positions[i];
            RefreshChunk((int)((p.x - origin.x) / chunkSize), (int)((p.z - origin.y) / chunkSize),
                viewCamera != null ? viewCamera.transform.position : p);
        }

        void Awake()
        {
            int n = data != null && data.positions != null ? data.positions.Length : 0;
            Shader.SetGlobalFloat(ZoomId, 1f);
            matrices = new Matrix4x4[n];
            felled = new bool[n]; casting = new bool[n];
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
            c0 = new List<int>[cw, ch][]; c1 = new List<int>[cw, ch][]; c2 = new List<int>[cw, ch][]; cs = new List<int>[cw, ch][];
            hidden = new bool[cw, ch];
            for (int x = 0; x < cw; x++)
                for (int z = 0; z < ch; z++)
                {
                    chunks[x, z] = new List<int>();
                    c0[x, z] = new List<int>[kinds.Length]; c1[x, z] = new List<int>[kinds.Length]; c2[x, z] = new List<int>[kinds.Length]; cs[x, z] = new List<int>[kinds.Length];
                    for (int k = 0; k < kinds.Length; k++) { c0[x, z][k] = new List<int>(); c1[x, z][k] = new List<int>(); c2[x, z][k] = new List<int>(); cs[x, z][k] = new List<int>(); }
                }
            var hasBounds = new bool[cw, ch];
            // LOD0 of each kind: the mesh and materials of its near prefab's "Model"
            for (int k = 0; k < kinds.Length; k++)
            {
                var kd = kinds[k];
                if (kd.nearPrefab == null) continue;
                var model = kd.nearPrefab.transform.Find("Model");
                var mf = model != null ? model.GetComponent<MeshFilter>() : null; var mr = model != null ? model.GetComponent<MeshRenderer>() : null;
                if (mf == null || mf.sharedMesh == null || mr == null) { Debug.LogError("Wilds: TreeField near prefab " + kd.nearPrefab.name + " has no Model mesh - re-run Wilds/Phase 3B."); continue; }
                kd.lod0 = mf.sharedMesh; kd.lod0Materials = mr.sharedMaterials;
                var cc = kd.nearPrefab.GetComponent<CapsuleCollider>();
                kd.trunkRadius = cc != null ? cc.radius : 0.4f;
            }
            kindBounds = new Bounds[kinds.Length];
            for (int k = 0; k < kinds.Length; k++) kindBounds[k] = KindBounds(kinds[k]);
            spheres = new Vector4[n];
            for (int i = 0; i < n; i++)
            {
                var tb = TreeBounds(i, 0.5f);
                spheres[i] = new Vector4(tb.center.x, tb.center.y, tb.center.z, tb.extents.magnitude);
            }
            if (farImpostors) SetFarImpostors(true);       // after the bounds: culling keeps the crown meshes' size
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
            l0 = new List<Matrix4x4>[kinds.Length]; l1 = new List<Matrix4x4>[kinds.Length]; l2 = new List<Matrix4x4>[kinds.Length]; ls = new List<Matrix4x4>[kinds.Length];
            for (int k = 0; k < kinds.Length; k++) { pools[k] = new Stack<Proxy>(); l0[k] = new List<Matrix4x4>(256); l1[k] = new List<Matrix4x4>(1024); l2[k] = new List<Matrix4x4>(2048); ls[k] = new List<Matrix4x4>(512); }
            if (viewCamera == null) viewCamera = Camera.main;
            for (int k = 0; k < kinds.Length; k++)
                if (kinds[k].nearPrefab != null)
                    for (int j = 0; j < prewarmPerKind; j++) pools[k].Push(NewProxy(k));   // no Instantiate while walking
            chips = gameObject.AddComponent<WoodChips>();
            chips.material = chipMaterial;
        }

        /// <summary>Copy of every tile's heights (read only: the heightmaps are never written) for the line-of-sight test.</summary>
        void CacheTerrain()
        {
            var list = new List<HeightTile>();
            foreach (var t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                var td = t.terrainData;
                int res = td.heightmapResolution;
                var h = td.GetHeights(0, 0, res, res);
                var flat = new float[res * res];
                for (int z = 0; z < res; z++)
                    for (int x = 0; x < res; x++) flat[x + z * res] = h[z, x] * td.size.y;
                list.Add(new HeightTile { h = flat, res = res, pos = t.transform.position, size = td.size });
            }
            tiles = list.ToArray();
        }

        /// <summary>Ground height at a point; outside every tile, far below (open sea blocks no line of sight).</summary>
        float TerrainHeight(float wx, float wz)
        {
            for (int i = 0; i < tiles.Length; i++)
            {
                ref var t = ref tiles[i];
                float fx = (wx - t.pos.x) / t.size.x, fz = (wz - t.pos.z) / t.size.z;
                if (fx < 0f || fx > 1f || fz < 0f || fz > 1f) continue;
                int x = (int)(fx * (t.res - 1) + 0.5f), z = (int)(fz * (t.res - 1) + 0.5f);
                return t.h[x + z * t.res] + t.pos.y;
            }
            return -1000f;
        }

        /// <summary>True when the ground blocks every line from the eye to the top of the chunk (its centre and four corners).
        /// Conservative: the lines aim at the top of the tallest crown and the ground must rise 1 m above a line to block it.</summary>
        bool BehindTerrain(Vector3 eye, Bounds b)
        {
            if (tiles == null || tiles.Length == 0) return false;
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

        /// <summary>An invisible hit object: the near prefab with every renderer switched off (the tree itself is instanced).</summary>
        Proxy NewProxy(int k)
        {
            var go = Instantiate(kinds[k].nearPrefab, transform);
            go.SetActive(false);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            var node = go.GetComponent<ResourceNode>();
            if (node != null) node.field = this;
            return new Proxy { go = go, node = node, kind = k };
        }

        /// <summary>The real extent of a kind (all of its LOD meshes), as a box around the root: crown width and height included.</summary>
        static Bounds KindBounds(Kind k)
        {
            var b = new Bounds(Vector3.up * 10f, Vector3.one);
            bool any = false;
            void Add(Mesh m) { if (m == null) return; if (any) b.Encapsulate(m.bounds); else { b = m.bounds; any = true; } }
            Add(k.lod0); Add(k.lod1); Add(k.lod2);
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

        // ------------------------------------------------------------------ hit objects (physics only)

        void UpdateProxies()
        {
            Vector3 pp = viewCamera.transform.position;
            float keep = (nearRadius + proxyHysteresis) * (nearRadius + proxyHysteresis), want = nearRadius * nearRadius;
            float urgent = nearRadius * nearRadius * 0.25f;     // within half the radius a collider is needed at once

            release.Clear();
            foreach (var kv in proxies)
            {
                if (kv.Value.go == null) { release.Add(kv.Key); continue; }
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
            int budget = started ? activationsPerFrame : int.MaxValue;
            for (int j = 0; j < pending.Count; j++)
            {
                if (budget <= 0 && pendingD[j] > urgent) break;
                Activate(pending[j]);
                budget--;
            }
        }

        void Activate(int i)
        {
            int k = data.kind[i];
            var pool = pools[k];
            var px = pool.Count > 0 ? pool.Pop() : NewProxy(k);
            px.go.transform.SetPositionAndRotation(data.positions[i], Quaternion.Euler(0, data.yaw[i], 0));
            px.go.transform.localScale = Vector3.one * data.scale[i];
            if (px.node != null) px.node.treeIndex = i;
            px.go.SetActive(true);
            proxies[i] = px;
        }

        // ------------------------------------------------------------------ felling (on demand, one tree at a time)

        /// <summary>
        /// A hit on tree i (from its ResourceNode). Its health is created on the first hit only; the tree never moves or
        /// deforms - bark chips fly from the hit point. At 0 it is felled.
        /// </summary>
        public void HitTree(int i, ResourceNode node, Vector3 from)
        {
            if (i < 0 || i >= felled.Length || felled[i]) return;
            if (Forage == null || !Forage.Pack.CanChop || node == null || node.treeIndex != i) return;
            if (!health.TryGetValue(i, out var harvest)) harvest = new TreeHarvest(TrunkRadius(i));
            if (!harvest.Strike(Forage.Pack)) return;
            var root = data.positions[i];
            var dir = new Vector3(from.x - root.x, 0f, from.z - root.z);
            dir = dir.sqrMagnitude < 1e-4f ? Vector3.forward : dir.normalized;
            float r = TrunkRadius(i);
            chips.Burst(root + dir * r + Vector3.up * 1.1f, dir);
            Sounded?.Invoke(TreeSound.Hit, root + dir * r + Vector3.up * 1.1f, r);
            if (harvest.HitsLeft > 0) { health[i] = harvest; return; }
            health.Remove(i);
            Fell(i, harvest, -dir);
        }

        float TrunkRadius(int i)
        {
            var k = kinds[data.kind[i]];
            return (k.trunkRadius > 0f ? k.trunkRadius : 0.4f) * data.scale[i];
        }

        /// <summary>The tree leaves every list at once: a static stump takes its place and a rigid copy of the tree falls away from the player.</summary>
        void Fell(int i, TreeHarvest harvest, Vector3 away)
        {
            felled[i] = true; casting[i] = false; FelledCount++;
            Sounded?.Invoke(TreeSound.Crack, data.positions[i] + Vector3.up, TrunkRadius(i));
            if (proxies.TryGetValue(i, out var px))
            {
                px.go.SetActive(false); pools[px.kind].Push(px); proxies.Remove(i);
            }
            var p = data.positions[i];
            int cx = (int)((p.x - origin.x) / chunkSize), cz = (int)((p.z - origin.y) / chunkSize);
            RefreshChunk(cx, cz, viewCamera != null ? viewCamera.transform.position : p);     // gone this very frame
            float r = TrunkRadius(i);
            var ter = WildsTerrain.At(p);
            float Ground(Vector3 q) => ter != null ? ter.SampleHeight(q) + ter.transform.position.y : q.y;
            // stump
            if (stumpMeshes != null && stumpMeshes.Length > 0)
            {
                int s = i % stumpMeshes.Length;
                var go = new GameObject("Stump");
                go.transform.SetParent(transform, false);
                float sc = 2.4f * r / Mathf.Max(0.1f, stumpMeshWidth);
                go.transform.SetPositionAndRotation(new Vector3(p.x, Ground(p) - 0.06f, p.z), Quaternion.Euler(0, data.yaw[i], 0));
                go.transform.localScale = new Vector3(sc, Mathf.Clamp(sc, 0.6f, 1.2f), sc);
                go.AddComponent<MeshFilter>().sharedMesh = stumpMeshes[s];
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = stumpMaterials != null && s < stumpMaterials.Length ? stumpMaterials[s] : null;
                mr.shadowCastingMode = ShadowCastingMode.On;
                var col = go.AddComponent<CapsuleCollider>(); col.radius = 0.45f; col.height = 0.6f; col.center = new Vector3(0, 0.3f, 0);
            }
            // the tree goes down as one rigid body; where it lands it becomes chips and cut logs
            var kind = kinds[data.kind[i]];
            var mesh = kind.lod0 != null ? kind.lod0 : kind.lod1;
            var mats = kind.lod0 != null ? kind.lod0Materials : kind.lod1Materials;
            var foot = new Vector3(p.x, Ground(p), p.z);
            if (mesh != null && mats != null)
                FallingTree.Spawn(mesh, mats, foot, Quaternion.Euler(0, data.yaw[i], 0), data.scale[i], kind.trunkRadius > 0f ? kind.trunkRadius : 0.4f,
                                  away, (f, dir) => Landed(f, dir, mesh.bounds.max.y * data.scale[i], r, harvest));
            else Landed(foot, away, 10f, r, harvest);
        }

        /// <summary>The fallen trunk hit the ground: chips along it and the cut logs in a row where it lies.</summary>
        void Landed(Vector3 foot, Vector3 dir, float height, float trunk, TreeHarvest harvest)
        {
            var ter = WildsTerrain.At(foot);
            float Ground(Vector3 q) => ter != null ? ter.SampleHeight(q) + ter.transform.position.y : q.y;
            var side = new Vector3(-dir.z, 0f, dir.x);
            Sounded?.Invoke(TreeSound.Landed, foot + dir * (height * 0.4f), trunk);
            for (int b = 1; b <= 3; b++)
            {
                var at = foot + dir * (height * 0.22f * b); at.y = Ground(at) + 0.3f;
                chips.Burst(at, Vector3.up * 0.6f + side * (b % 2 == 0 ? 1f : -1f));
            }
            Forage.LandTree(harvest, foot, dir);
        }

        // ------------------------------------------------------------------ LOD lists

        /// <summary>Re-classifies the chunks of this time slice (each chunk every sliceFrames frames; all of them on the first frame).</summary>
        void RefreshSlices()
        {
            Vector3 c = viewCamera.transform.position;
            int slice = Mathf.Max(1, sliceFrames);
            for (int x = 0; x < cw; x++)
                for (int z = 0; z < ch; z++)
                {
                    if (started && ((x + z * cw) % slice) != (frame % slice)) continue;
                    RefreshChunk(x, z, c);
                }
        }

        void RefreshChunk(int x, int z, Vector3 c)
        {
            if (x < 0 || z < 0 || x >= cw || z >= ch) return;
            float zz = Zoom * Zoom;
            float far2 = farRadius * farRadius * zz, mid2 = lod1Radius * lod1Radius * zz, near0 = lod0Radius * lod0Radius * zz;
            float in1 = (lod0Radius - 2f * LodBands.NearFade) * (lod0Radius - 2f * LodBands.NearFade) * zz;
            float in2 = (lod1Radius - 2f * LodBands.FarFade) * (lod1Radius - 2f * LodBands.FarFade) * zz;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            float sd = urp != null ? urp.shadowDistance : 50f;
            float enter = sd + shadowMargin, leave = enter + shadowHysteresis;
            float enter2 = mediumShadows ? enter * enter : -1f, leave2 = leave * leave;
            var a0 = c0[x, z]; var a1 = c1[x, z]; var a2 = c2[x, z]; var a3 = cs[x, z];
            for (int k = 0; k < kinds.Length; k++) { a0[k].Clear(); a1[k].Clear(); a2[k].Clear(); a3[k].Clear(); }
            var list = chunks[x, z];
            hidden[x, z] = false;
            if (list.Count == 0 || chunkBounds[x, z].SqrDistance(c) > far2) { for (int j = 0; j < list.Count; j++) casting[list[j]] = false; return; }
            hidden[x, z] = terrainOcclusion && chunkBounds[x, z].SqrDistance(c) > occlusionFrom * occlusionFrom && BehindTerrain(c, chunkBounds[x, z]);
            for (int j = 0; j < list.Count; j++)
            {
                int i = list[j];
                if (felled[i]) continue;
                int kind = data.kind[i];
                var k = kinds[kind];
                float d2 = (data.positions[i] - c).sqrMagnitude;
                if (k.lod0 != null)
                {
                    if (d2 < near0) a0[kind].Add(i);
                    if (d2 >= in1 && d2 < mid2) a1[kind].Add(i);
                    if (k.lod2 != null && d2 >= in2 && d2 < far2) a2[kind].Add(i);
                    // shadow casters by distance with hysteresis (switching happens beyond the shadow distance: unseen)
                    if (casting[i] ? d2 < leave2 : d2 < enter2) { casting[i] = true; a3[kind].Add(i); }
                    else casting[i] = false;
                }
                else
                {
                    // saplings and bushes: one mesh to their own range (their materials fade them out)
                    float m2 = k.maxDistance > 0 ? k.maxDistance * k.maxDistance * zz : mid2;
                    if (d2 < m2) a1[kind].Add(i);
                }
            }
        }

        void BuildLists()
        {
            for (int k = 0; k < kinds.Length; k++) { l0[k].Clear(); l1[k].Clear(); l2[k].Clear(); ls[k].Clear(); }
            var sun = RenderSettings.sun;
            bool shadows = mediumShadows && sun != null && sun.intensity > 0.01f && sun.shadows != LightShadows.None;
            for (int x = 0; x < cw; x++)
                for (int z = 0; z < ch; z++)
                {
                    if (chunks[x, z].Count == 0) continue;
                    if (!hidden[x, z] && GeometryUtility.TestPlanesAABB(planes, chunkBounds[x, z]))
                    {
                        // per tree: a chunk straddling the view edge does not draw its trees behind the camera
                        var a0 = c0[x, z]; var a1 = c1[x, z]; var a2 = c2[x, z];
                        for (int k = 0; k < kinds.Length; k++)
                        {
                            var s0 = a0[k]; var d0 = l0[k];
                            for (int j = 0; j < s0.Count; j++) { int i = s0[j]; if (InView(i)) d0.Add(matrices[i]); }
                            var s1 = a1[k]; var d1 = l1[k];
                            for (int j = 0; j < s1.Count; j++) { int i = s1[j]; if (InView(i)) d1.Add(matrices[i]); }
                            var s2 = a2[k]; var d2 = l2[k];
                            for (int j = 0; j < s2.Count; j++) { int i = s2[j]; if (InView(i)) d2.Add(matrices[i]); }
                        }
                    }
                    // shadow casters: every one in range, in every direction - never chosen by the view
                    if (shadows)
                    {
                        var a3 = cs[x, z];
                        for (int k = 0; k < kinds.Length; k++)
                        {
                            var s3 = a3[k]; var d3 = ls[k];
                            for (int j = 0; j < s3.Count; j++) d3.Add(matrices[s3[j]]);
                        }
                    }
                }
        }

        void Draw()
        {
            int near = 0, mid = 0, far = 0, shadowCasters = 0;
            for (int k = 0; k < kinds.Length; k++)
            {
                var kind = kinds[k];
                if (kind.lod0 != null && l0[k].Count > 0 && drawNear)
                    for (int s = 0; s < kind.lod0.subMeshCount && s < kind.lod0Materials.Length; s++)
                        DrawBatched(kind.lod0, s, kind.lod0Materials[s], l0[k], ShadowCastingMode.Off);
                if (kind.lod1 != null && l1[k].Count > 0 && drawMedium)
                    for (int s = 0; s < kind.lod1.subMeshCount && s < kind.lod1Materials.Length; s++)
                        DrawBatched(kind.lod1, s, kind.lod1Materials[s], l1[k], ShadowCastingMode.Off);
                if (kind.lod2 != null && l2[k].Count > 0 && drawFar)
                    for (int s = 0; s < kind.lod2.subMeshCount && s < kind.lod2Materials.Length; s++)
                        DrawBatched(kind.lod2, s, kind.lod2Materials[s], l2[k], ShadowCastingMode.Off);
                // every shadow from the LOD1 mesh: one shape at every distance
                if (kind.lod1 != null && ls[k].Count > 0)
                    for (int s = 0; s < kind.lod1.subMeshCount && s < kind.lod1Materials.Length; s++)
                        DrawBatched(kind.lod1, s, kind.lod1Materials[s], ls[k], ShadowCastingMode.ShadowsOnly);
                near += l0[k].Count; mid += l1[k].Count; far += l2[k].Count; shadowCasters += ls[k].Count;
            }
            VisibleNear = near; VisibleMedium = mid; VisibleFar = far; MediumShadowCasters = shadowCasters;
        }

        static void DrawBatched(Mesh mesh, int submesh, Material mat, List<Matrix4x4> list, ShadowCastingMode shadows)
        {
            var rp = new RenderParams(mat) { worldBounds = WorldBounds, shadowCastingMode = shadows, receiveShadows = true };
            for (int start = 0; start < list.Count; start += 1023)
                Graphics.RenderMeshInstanced(rp, mesh, submesh, list, Mathf.Min(1023, list.Count - start), start);
        }
    }
}
