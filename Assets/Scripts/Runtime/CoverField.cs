using System;
using System.Collections.Generic;
using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// Ground cover drawn with GPU instancing around the camera: one instanced draw per plant kind, whatever the number of
    /// tufts. Instances are bucketed in 32 m chunks; only chunks within each kind's radius and inside the view frustum are
    /// considered. The vegetation shader shrinks every tuft to nothing over its last metres, so nothing pops.
    /// </summary>
    [DefaultExecutionOrder(1000)]        // after the camera rig: culls and fades with this frame's camera
    public class CoverField : MonoBehaviour
    {
        [Serializable]
        public class Kind { public string name; public Mesh mesh; public Material material; public float radius = 40f; }

        public CoverFieldData data;
        public Kind[] kinds;
        public Camera viewCamera;
        public float chunkSize = 32f;
        public float radiusScale = 1f;      // quality preset: shrinks every plant's draw radius (the shader fade follows _WildsFadeScale)
        [Range(0f, 1f)] public float densityKeep = 1f;   // quality preset: share of the tufts drawn (a stable random subset)

        Matrix4x4[] matrices;
        float[] rank;                       // stable random 0..1 per tuft: drawn when rank < densityKeep
        int[][] chunkItems;
        Bounds[] chunkBounds;
        int cw, ch;
        Vector2 origin;
        List<Matrix4x4>[] lists;
        readonly Plane[] planes = new Plane[6];
        float maxRadius;
        static readonly Bounds WorldBounds = new Bounds(new Vector3(350, 100, 350), new Vector3(2000, 600, 2000));

        public int Visible { get; private set; }

        void Awake()
        {
            int n = data.positions.Length;
            matrices = new Matrix4x4[n];
            rank = new float[n];
            for (int i = 0; i < n; i++) rank[i] = ((uint)(i * 2654435761u) >> 8) / 16777216f;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
            for (int i = 0; i < n; i++)
            {
                var p = data.positions[i];
                var q = data.rotation != null && data.rotation.Length == n ? data.rotation[i] : Quaternion.Euler(0, data.yaw[i], 0);
                matrices[i] = Matrix4x4.TRS(p, q, Vector3.one * data.scale[i]);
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
                var b = new Bounds(p + Vector3.up * 0.6f, new Vector3(2.5f, 1.8f, 2.5f));
                if (has[c]) chunkBounds[c].Encapsulate(b); else { chunkBounds[c] = b; has[c] = true; }
            }
            chunkItems = new int[tmp.Length][];
            for (int i = 0; i < tmp.Length; i++) chunkItems[i] = tmp[i].ToArray();
            lists = new List<Matrix4x4>[kinds.Length];
            for (int k = 0; k < kinds.Length; k++) { lists[k] = new List<Matrix4x4>(2048); maxRadius = Mathf.Max(maxRadius, kinds[k].radius); }
            if (viewCamera == null) viewCamera = Camera.main;
        }

        void LateUpdate()
        {
            if (viewCamera == null) return;
            for (int k = 0; k < kinds.Length; k++) lists[k].Clear();
            Vector3 c = viewCamera.transform.position;
            GeometryUtility.CalculateFrustumPlanes(viewCamera, planes);
            int x0 = Mathf.Max(0, (int)((c.x - maxRadius - origin.x) / chunkSize)), x1 = Mathf.Min(cw - 1, (int)((c.x + maxRadius - origin.x) / chunkSize));
            int z0 = Mathf.Max(0, (int)((c.z - maxRadius - origin.y) / chunkSize)), z1 = Mathf.Min(ch - 1, (int)((c.z + maxRadius - origin.y) / chunkSize));
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    int ci = x + z * cw;
                    var items = chunkItems[ci];
                    if (items.Length == 0) continue;
                    var b = chunkBounds[ci];
                    if (b.SqrDistance(c) > maxRadius * maxRadius || !GeometryUtility.TestPlanesAABB(planes, b)) continue;
                    foreach (var i in items)
                    {
                        int k = data.kind[i];
                        float r = kinds[k].radius * radiusScale;
                        if (rank[i] < densityKeep && (data.positions[i] - c).sqrMagnitude < r * r) lists[k].Add(matrices[i]);
                    }
                }
            int vis = 0;
            for (int k = 0; k < kinds.Length; k++)
            {
                var list = lists[k];
                if (list.Count == 0) continue;
                vis += list.Count;
                var rp = new RenderParams(kinds[k].material) { worldBounds = WorldBounds, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = true };
                for (int start = 0; start < list.Count; start += 1023)
                    Graphics.RenderMeshInstanced(rp, kinds[k].mesh, 0, list, Mathf.Min(1023, list.Count - start), start);
            }
            Visible = vis;
        }
    }
}
