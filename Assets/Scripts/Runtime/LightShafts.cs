using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// Sun shafts falling between the crowns (refs: shafts through the beech canopy). A dozen long additive quads stand in
    /// front of the camera, each one along the sun direction from a point on the ground up into the canopy, turned around its
    /// own axis to face the camera. They show only in the forest (many trees around), only with the sun between ~8 and ~60
    /// degrees, and are strongest when looking towards the sun. Each shaft lives a few seconds, fades in and out and is
    /// placed again ahead of the player. One dynamic mesh, one draw, no allocation per frame.
    /// </summary>
    [DefaultExecutionOrder(1000)]                 // after the camera rig
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class LightShafts : MonoBehaviour
    {
        public Material material;
        public TreeField trees;
        public Camera viewCamera;
        public int count = 12;
        public float minDistance = 5f, maxDistance = 30f, spreadDeg = 55f;

        struct Shaft { public Vector3 ground; public float length, width, phase, age, life; }
        Shaft[] shafts;
        Mesh mesh;
        Vector3[] verts; Color[] cols;
        public float Strength { get; private set; }

        void Awake()
        {
            if (viewCamera == null) viewCamera = Camera.main;
            shafts = new Shaft[count];
            verts = new Vector3[count * 4]; cols = new Color[count * 4];
            var uvs = new Vector2[count * 4]; var tris = new int[count * 6];
            for (int s = 0; s < count; s++)
            {
                int v = s * 4;
                uvs[v] = new Vector2(0, 0); uvs[v + 1] = new Vector2(1, 0); uvs[v + 2] = new Vector2(1, 1); uvs[v + 3] = new Vector2(0, 1);
                int t = s * 6; tris[t] = v; tris[t + 1] = v + 2; tris[t + 2] = v + 1; tris[t + 3] = v; tris[t + 4] = v + 3; tris[t + 5] = v + 2;
                shafts[s].life = 0f;
            }
            mesh = new Mesh { name = "LightShafts" };
            mesh.MarkDynamic();
            mesh.vertices = verts; mesh.uv = uvs; mesh.colors = cols; mesh.triangles = tris;
            mesh.bounds = new Bounds(new Vector3(350, 100, 350), new Vector3(4000, 2000, 4000));   // world-space vertices
            GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = GetComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); transform.localScale = Vector3.one;
        }

        void Place(ref Shaft s, Vector3 cam, Vector3 fwd)
        {
            float a = Random.Range(-spreadDeg, spreadDeg) * Mathf.Deg2Rad;
            var dir = new Vector3(fwd.x * Mathf.Cos(a) - fwd.z * Mathf.Sin(a), 0f, fwd.x * Mathf.Sin(a) + fwd.z * Mathf.Cos(a));
            var p = cam + dir * Random.Range(minDistance, maxDistance);
            var ter = Terrain.activeTerrain;
            p.y = ter != null ? ter.SampleHeight(p) + ter.transform.position.y - 0.3f : cam.y - 1.7f;
            s.ground = p; s.length = Random.Range(14f, 24f); s.width = Random.Range(1.0f, 2.6f);
            s.phase = Random.value; s.age = 0f; s.life = Random.Range(6f, 13f);
        }

        void LateUpdate()
        {
            var sun = RenderSettings.sun;
            if (viewCamera == null || sun == null || shafts == null) return;
            Vector3 toSun = -sun.transform.forward;
            float elev = Mathf.Asin(Mathf.Clamp(toSun.y, -1f, 1f)) * Mathf.Rad2Deg;
            float elevK = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(6f, 14f, elev)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(55f, 70f, elev)));
            float forest = trees != null ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8f, 30f, trees.ProxyCount)) : 1f;
            var ct = viewCamera.transform; Vector3 cam = ct.position, fwd = ct.forward; fwd.y = 0f;
            fwd = fwd.sqrMagnitude < 1e-4f ? Vector3.forward : fwd.normalized;
            var sunFlat = new Vector3(toSun.x, 0f, toSun.z); sunFlat = sunFlat.sqrMagnitude < 1e-4f ? fwd : sunFlat.normalized;
            float look = 0.35f + 0.65f * Mathf.Pow(Mathf.Clamp01(Vector3.Dot(fwd, sunFlat)), 2f);
            Strength = elevK * forest * look * Mathf.Clamp01(sun.intensity);
            float dt = Time.deltaTime, t = Time.time;

            for (int i = 0; i < shafts.Length; i++)
            {
                ref var s = ref shafts[i];
                s.age += dt;
                var flat = new Vector3(s.ground.x - cam.x, 0f, s.ground.z - cam.z);
                bool behind = Vector3.Dot(flat, fwd) < 0f, far = flat.sqrMagnitude > maxDistance * maxDistance * 1.6f;
                if (s.age >= s.life || behind || far) Place(ref s, cam, fwd);

                Vector3 top = s.ground + toSun * s.length;
                Vector3 axis = top - s.ground, mid = (s.ground + top) * 0.5f;
                Vector3 side = Vector3.Cross(axis, cam - mid);
                side = side.sqrMagnitude < 1e-6f ? ct.right : side.normalized;
                int v = i * 4;
                verts[v] = s.ground - side * (s.width * 0.5f); verts[v + 1] = s.ground + side * (s.width * 0.5f);
                verts[v + 2] = top + side * (s.width * 0.75f); verts[v + 3] = top - side * (s.width * 0.75f);
                float fade = Mathf.SmoothStep(0f, 1f, s.age / 1.5f) * Mathf.SmoothStep(0f, 1f, (s.life - s.age) / 1.5f);
                float near = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2f, 6f, flat.magnitude));
                float a = Strength * fade * near * (0.6f + 0.4f * Mathf.Sin(t * 0.5f + s.phase * 6.283f));
                var c = new Color(0f, s.phase, 0f, a);
                cols[v] = c; cols[v + 1] = c; cols[v + 2] = c; cols[v + 3] = c;
            }
            mesh.vertices = verts;
            mesh.colors = cols;
        }
    }
}
