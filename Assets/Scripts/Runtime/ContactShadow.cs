using UnityEngine;
using UnityEngine.Rendering;

namespace Wilds
{
    /// <summary>
    /// The dark of contact under a character: a soft patch under the body and a small one under each shoe, which fades as the
    /// shoe lifts. The sun's shadow still falls where it has to; this one is there in the shade of the forest and at night
    /// too, where nothing else ties the feet to the path. One small mesh laid on the terrain, one draw call, no decals (those
    /// need a renderer feature and a depth copy, dear on the Adreno 610).
    /// </summary>
    [DefaultExecutionOrder(110)]                     // after FootGrounding has put the shoes down
    public class ContactShadow : MonoBehaviour
    {
        [SerializeField] FootGrounding feet;
        [SerializeField] Material material;
        [SerializeField, Range(0f, 1f)] float bodyStrength = 0.8f, footStrength = 0.95f;
        [SerializeField] float bodyRadius = 0.7f;
        [SerializeField] Vector2 footSize = new Vector2(0.42f, 0.64f);   // wider than the shoe, or the shoe hides it
        [SerializeField] float lift = 0.02f;         // m over the ground: the terrain is drawn a little off its heights
        [SerializeField] float maxDistance = 30f;

        const int N = 5;                             // body patch: N x N points that follow the terrain
        readonly Vector3[] points = new Vector3[N * N + 8];
        readonly Color32[] colors = new Color32[N * N + 8];
        Mesh mesh;
        Camera cam;

        void OnEnable()
        {
            if (mesh != null) return;
            mesh = new Mesh { name = "ContactShadow", hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            var uv = new Vector2[points.Length];
            var tri = new int[(N - 1) * (N - 1) * 6 + 12];
            int k = 0;
            for (int z = 0; z < N; z++)
                for (int x = 0; x < N; x++)
                {
                    int i = z * N + x;
                    uv[i] = new Vector2(x / (N - 1f), z / (N - 1f));
                    if (x == N - 1 || z == N - 1) continue;
                    tri[k++] = i; tri[k++] = i + N; tri[k++] = i + 1; tri[k++] = i + 1; tri[k++] = i + N; tri[k++] = i + N + 1;
                }
            for (int f = 0; f < 2; f++)
            {
                int i = N * N + f * 4;
                uv[i] = Vector2.zero; uv[i + 1] = Vector2.right; uv[i + 2] = Vector2.up; uv[i + 3] = Vector2.one;
                tri[k++] = i; tri[k++] = i + 2; tri[k++] = i + 1; tri[k++] = i + 1; tri[k++] = i + 2; tri[k++] = i + 3;
            }
            mesh.vertices = points; mesh.uv = uv; mesh.triangles = tri;
        }

        void OnDestroy() { if (mesh != null) Destroy(mesh); }

        void LateUpdate()
        {
            if (feet == null || !feet.Ready || material == null) return;
            if (cam == null) cam = Camera.main;
            Vector3 p = transform.position;
            if (cam == null || (cam.transform.position - p).sqrMagnitude > maxDistance * maxDistance) return;

            feet.GetContact(true, out var gl, out var nl, out float hl);
            feet.GetContact(false, out var gr, out var nr, out float hr);
            float near = 1f - Mathf.Clamp01(Mathf.Min(hl, hr) / 0.9f);       // jumping: it fades out
            if (near <= 0f) return;

            // on the terrain every point takes its own height; on a floor or a log, the plane through both feet
            Vector3 mid = (gl + gr) * 0.5f, n = (nl + nr).normalized;
            var ter = WildsTerrain.At(mid);
            float ty = ter != null ? ter.transform.position.y : 0f;
            bool onTerrain = ter != null && Mathf.Abs(ter.SampleHeight(mid) + ty - mid.y) < 0.12f;
            var bodyColor = new Color32(0, 0, 0, (byte)(bodyStrength * near * 255f));
            float r = bodyRadius * (1f + 0.5f * (1f - near));
            for (int z = 0; z < N; z++)
                for (int x = 0; x < N; x++)
                {
                    var q = new Vector3(mid.x + (x / (N - 1f) * 2f - 1f) * r, mid.y, mid.z + (z / (N - 1f) * 2f - 1f) * r);
                    q.y = (onTerrain ? ter.SampleHeight(q) + ty : mid.y - ((q.x - mid.x) * n.x + (q.z - mid.z) * n.z) / Mathf.Max(0.3f, n.y)) + lift;
                    points[z * N + x] = q; colors[z * N + x] = bodyColor;
                }
            bool hidden = feet.Body != null && feet.Body.shadowCastingMode == ShadowCastingMode.ShadowsOnly;      // first person: no shoes to see
            Shoe(N * N, gl, nl, hidden ? 1f : hl);
            Shoe(N * N + 4, gr, nr, hidden ? 1f : hr);
            mesh.SetVertices(points); mesh.SetColors(colors);
            mesh.bounds = new Bounds(mid, Vector3.one * 3f);
            Graphics.RenderMesh(new RenderParams(material) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, worldBounds = mesh.bounds, layer = gameObject.layer }, mesh, 0, Matrix4x4.identity);
        }

        void Shoe(int i, Vector3 ground, Vector3 normal, float height)
        {
            float a = footStrength * (1f - Mathf.Clamp01(height / 0.16f));
            Vector3 f = Vector3.ProjectOnPlane(transform.forward, normal).normalized, s = Vector3.Cross(normal, f);
            Vector3 o = ground + normal * (lift + 0.004f);
            f *= footSize.y * 0.5f; s *= footSize.x * 0.5f;
            points[i] = o - s - f; points[i + 1] = o + s - f; points[i + 2] = o - s + f; points[i + 3] = o + s + f;
            colors[i] = colors[i + 1] = colors[i + 2] = colors[i + 3] = new Color32(0, 0, 0, (byte)(a * 255f));
        }

#if UNITY_EDITOR
        public void Configure(FootGrounding f, Material m) { feet = f; material = m; }
#endif
    }
}
