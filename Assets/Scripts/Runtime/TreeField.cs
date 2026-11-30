using System;
using System.Collections.Generic;
using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// Draws thousands of trees, saplings and bushes with GPU instancing, in three real-3D levels of detail:
    /// near the player each tree is a pooled GameObject (full LOD0 mesh, collider, ResourceNode: it can be felled);
    /// to lod1Radius the ~800-triangle mesh; to farRadius the ~80-triangle crown masses. Chunks outside the view frustum are skipped.
    /// </summary>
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
        // and Unity's mobile guidance is to avoid LOD cross-fade on low-end GPUs anyway.
        public const float FarStart = 96f, FarEnd = 96f;
        public const float SaplingFade = 6f;                   // saplings and bushes fade out over the last 6 m of their range
    }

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

        Matrix4x4[] matrices;
        bool[] felled;
        readonly Dictionary<int, GameObject> proxies = new Dictionary<int, GameObject>();
        Stack<GameObject>[] pools;
        List<int>[,] chunks;
        Bounds[,] chunkBounds;
        int cw, ch;
        Vector2 origin;
        List<Matrix4x4>[] l1, l2;
        readonly Plane[] planes = new Plane[6];
        readonly List<int> release = new List<int>();
        static readonly Bounds WorldBounds = new Bounds(new Vector3(350, 100, 350), new Vector3(2000, 600, 2000));

        public int VisibleMedium { get; private set; }
        public int VisibleFar { get; private set; }
        public int ProxyCount => proxies.Count;
        public int FelledCount { get; private set; }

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
            for (int x = 0; x < cw; x++) for (int z = 0; z < ch; z++) chunks[x, z] = new List<int>();
            var hasBounds = new bool[cw, ch];
            var kb = new Bounds[kinds.Length];
            for (int k = 0; k < kinds.Length; k++) kb[k] = KindBounds(kinds[k]);
            for (int i = 0; i < n; i++)
            {
                var p = data.positions[i];
                int cx = (int)((p.x - origin.x) / chunkSize), cz = (int)((p.z - origin.y) / chunkSize);
                chunks[cx, cz].Add(i);
                // the whole crown of this tree (real mesh bounds x its scale), plus a 2 m margin
                var k0 = data.kind[i] < kb.Length ? kb[data.kind[i]] : new Bounds(Vector3.up * 15f, new Vector3(20, 32, 20));
                var b = new Bounds(p + k0.center * data.scale[i], k0.size * data.scale[i] + Vector3.one * 4f);
                if (hasBounds[cx, cz]) chunkBounds[cx, cz].Encapsulate(b); else { chunkBounds[cx, cz] = b; hasBounds[cx, cz] = true; }
            }
            pools = new Stack<GameObject>[kinds.Length];
            l1 = new List<Matrix4x4>[kinds.Length];
            l2 = new List<Matrix4x4>[kinds.Length];
            for (int k = 0; k < kinds.Length; k++) { pools[k] = new Stack<GameObject>(); l1[k] = new List<Matrix4x4>(512); l2[k] = new List<Matrix4x4>(1024); }
            if (viewCamera == null) viewCamera = Camera.main;
            // a near object without a mesh renders nothing while its LOD1 is already faded out: a hole in the forest
            foreach (var k in kinds)
            {
                if (k.nearPrefab == null) continue;
                var mf = k.nearPrefab.GetComponentInChildren<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) Debug.LogError("Wilds: TreeField near prefab " + k.nearPrefab.name + " has no mesh - trees of kind " + k.name + " will be invisible within " + LodBands.NearEnd + " m. Re-run Wilds/Phase 3B.");
            }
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

        void LateUpdate()
        {
            UpdateProxies();
            BuildLists();
            Draw();
        }

        void UpdateProxies()
        {
            if (player == null && viewCamera == null) return;
            // proxies follow the camera, the same point the LOD bands are measured from, so no tree is ever half-faded without its object
            Vector3 pp = viewCamera != null ? viewCamera.transform.position : player.position;
            float keep = (nearRadius + proxyHysteresis) * (nearRadius + proxyHysteresis), want = nearRadius * nearRadius;

            release.Clear();
            foreach (var kv in proxies)
            {
                if (kv.Value == null) { felled[kv.Key] = true; FelledCount++; release.Add(kv.Key); continue; } // chopped down
                if ((data.positions[kv.Key] - pp).sqrMagnitude > keep)
                {
                    kv.Value.SetActive(false);
                    pools[data.kind[kv.Key]].Push(kv.Value);
                    release.Add(kv.Key);
                }
            }
            foreach (var i in release) proxies.Remove(i);

            ForChunksAround(pp, nearRadius, i =>
            {
                var k = kinds[data.kind[i]];
                if (k.nearPrefab == null || felled[i] || proxies.ContainsKey(i)) return;
                if ((data.positions[i] - pp).sqrMagnitude > want) return;
                var pool = pools[data.kind[i]];
                GameObject go = pool.Count > 0 ? pool.Pop() : null;
                if (go == null) { go = Instantiate(k.nearPrefab, transform); go.SetActive(false); }
                go.transform.SetPositionAndRotation(data.positions[i], Quaternion.Euler(0, data.yaw[i], 0));
                go.transform.localScale = Vector3.one * data.scale[i];
                go.SetActive(true);
                proxies[i] = go;
            });
        }

        void ForChunksAround(Vector3 p, float r, Action<int> f)
        {
            int x0 = Mathf.Clamp((int)((p.x - r - origin.x) / chunkSize), 0, cw - 1), x1 = Mathf.Clamp((int)((p.x + r - origin.x) / chunkSize), 0, cw - 1);
            int z0 = Mathf.Clamp((int)((p.z - r - origin.y) / chunkSize), 0, ch - 1), z1 = Mathf.Clamp((int)((p.z + r - origin.y) / chunkSize), 0, ch - 1);
            for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) foreach (var i in chunks[x, z]) f(i);
        }

        void BuildLists()
        {
            for (int k = 0; k < kinds.Length; k++) { l1[k].Clear(); l2[k].Clear(); }
            if (viewCamera == null) return;
            Vector3 c = viewCamera.transform.position;
            GeometryUtility.CalculateFrustumPlanes(viewCamera, planes);
            float far2 = farRadius * farRadius, mid2 = lod1Radius * lod1Radius, far0 = LodBands.FarStart * LodBands.FarStart;
            for (int x = 0; x < cw; x++)
                for (int z = 0; z < ch; z++)
                {
                    var list = chunks[x, z];
                    if (list.Count == 0) continue;
                    var b = chunkBounds[x, z];
                    if (b.SqrDistance(c) > far2 || !GeometryUtility.TestPlanesAABB(planes, b)) continue;
                    foreach (var i in list)
                    {
                        if (felled[i]) continue;
                        int kind = data.kind[i];
                        var k = kinds[kind];
                        float d2 = (data.positions[i] - c).sqrMagnitude;
                        // medium LOD: from where the real object starts to fade out (even while its proxy is still alive) ...
                        float m2 = k.maxDistance > 0 ? k.maxDistance * k.maxDistance : mid2;
                        float in2 = k.nearPrefab != null ? LodBands.NearStart * LodBands.NearStart : 0f;
                        if (d2 >= in2 && d2 < m2) l1[kind].Add(matrices[i]);
                        // ... far LOD: from the start of the far band
                        if (k.lod2 != null && d2 >= far0 && d2 < far2) l2[kind].Add(matrices[i]);
                    }
                }
        }

        void Draw()
        {
            int mid = 0, far = 0;
            for (int k = 0; k < kinds.Length; k++)
            {
                var kind = kinds[k];
                if (kind.lod1 != null && l1[k].Count > 0)
                    for (int s = 0; s < kind.lod1.subMeshCount && s < kind.lod1Materials.Length; s++)
                        DrawBatched(kind.lod1, s, kind.lod1Materials[s], l1[k]);
                if (kind.lod2 != null && l2[k].Count > 0)
                    for (int s = 0; s < kind.lod2.subMeshCount && s < kind.lod2Materials.Length; s++)
                        DrawBatched(kind.lod2, s, kind.lod2Materials[s], l2[k]);
                mid += l1[k].Count; far += l2[k].Count;
            }
            VisibleMedium = mid; VisibleFar = far;
        }

        static void DrawBatched(Mesh mesh, int submesh, Material mat, List<Matrix4x4> list)
        {
            var rp = new RenderParams(mat) { worldBounds = WorldBounds, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = true };
            for (int start = 0; start < list.Count; start += 1023)
                Graphics.RenderMeshInstanced(rp, mesh, submesh, list, Mathf.Min(1023, list.Count - start), start);
        }
    }
}
