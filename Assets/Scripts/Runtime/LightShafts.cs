using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// Sun shafts falling through real gaps in the canopy (refs: shafts through the beech canopy). The gaps are found in the
    /// Editor from the tree placements (Wilds/Bake canopy gaps: open spots in the forest, surrounded by trees) and stored in
    /// <see cref="gaps"/>. At run time up to <see cref="count"/> of them are lit: those in front of the camera, within
    /// <see cref="maxDistance"/>, whose ray towards the sun does not pass through a crown. Each shaft stands FIXED on its gap,
    /// along the true sun direction (TimeOfDay), turned around its own axis to face the camera; it fades in and out when the
    /// set changes, fades away when the camera comes within ~4 m of it (no quad ever crosses the camera) and beyond ~60 m.
    /// Off at night and with a low sun (dawn/dusk); strongest when looking towards the sun. One dynamic mesh, one draw, no
    /// allocation per frame.
    /// </summary>
    [DefaultExecutionOrder(1000)]                 // after the camera rig
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class LightShafts : MonoBehaviour
    {
        public Material material;
        public TreeField trees;
        public TimeOfDay clock;
        public Camera viewCamera;
        public int count = 8;
        public float nearFade = 4f, maxDistance = 60f;
        public float minElevation = 14f;              // below this sun elevation (dawn, dusk, night) there are no shafts
        [HideInInspector] public Vector4[] gaps = new Vector4[0];    // xyz = ground point of the gap, w = open radius (m)

        struct Slot { public int gap; public float alpha; public bool want; }
        Slot[] slots;
        int[] wanted; float[] wantedScore;
        Mesh mesh;
        Vector3[] verts; Color[] cols;
        float refresh;
        public float Strength { get; private set; }
        public int Lit { get; private set; }
        public int InRange { get; private set; }        // gaps ahead within range at the last choice ...
        public int ClearRays { get; private set; }      // ... and those with a clear sun ray

        // crowns of the trees, for the "is the sun ray through this gap clear" test: a flat grid of tree indices
        const float Cell = 8f;
        int gx, gz; Vector2 gmin;
        int[] cellStart, cellItems;
        float[] crownR, crownLo, crownHi;   // per kind, at scale 1 (0 radius = sapling, ignored)

        void Awake()
        {
            if (viewCamera == null) viewCamera = Camera.main;
            if (clock == null) clock = FindFirstObjectByType<TimeOfDay>();
            slots = new Slot[count]; wanted = new int[count]; wantedScore = new float[count];
            for (int s = 0; s < count; s++) slots[s].gap = -1;
            verts = new Vector3[count * 4]; cols = new Color[count * 4];
            var uvs = new Vector2[count * 4]; var tris = new int[count * 6];
            for (int s = 0; s < count; s++)
            {
                int v = s * 4;
                uvs[v] = new Vector2(0, 0); uvs[v + 1] = new Vector2(1, 0); uvs[v + 2] = new Vector2(1, 1); uvs[v + 3] = new Vector2(0, 1);
                int t = s * 6; tris[t] = v; tris[t + 1] = v + 2; tris[t + 2] = v + 1; tris[t + 3] = v; tris[t + 4] = v + 3; tris[t + 5] = v + 2;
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
            BuildCrownGrid();
        }

        void BuildCrownGrid()
        {
            var d = trees != null ? trees.data : null;
            if (d == null || d.positions == null || d.positions.Length == 0) return;
            int nk = trees.kinds != null ? trees.kinds.Length : 0;
            crownR = new float[nk]; crownLo = new float[nk]; crownHi = new float[nk];
            for (int k = 0; k < nk; k++)
            {
                var m = trees.kinds[k].lod2 != null ? trees.kinds[k].lod2 : trees.kinds[k].lod1;
                if (m == null) continue;
                var b = m.bounds;
                if (b.max.y < 6f) continue;                                 // saplings and bushes do not block the sun
                float r = Mathf.Max(Mathf.Max(Mathf.Abs(b.min.x), b.max.x), Mathf.Max(Mathf.Abs(b.min.z), b.max.z));
                crownR[k] = r * 0.6f; crownHi[k] = b.max.y; crownLo[k] = b.max.y * 0.35f;
            }
            var p = d.positions;
            Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < p.Length; i++) { lo = Vector2.Min(lo, new Vector2(p[i].x, p[i].z)); hi = Vector2.Max(hi, new Vector2(p[i].x, p[i].z)); }
            gmin = lo; gx = Mathf.Max(1, Mathf.CeilToInt((hi.x - lo.x) / Cell) + 1); gz = Mathf.Max(1, Mathf.CeilToInt((hi.y - lo.y) / Cell) + 1);
            cellStart = new int[gx * gz + 1]; cellItems = new int[p.Length];
            for (int i = 0; i < p.Length; i++) cellStart[CellOf(p[i]) + 1]++;
            for (int c = 0; c < gx * gz; c++) cellStart[c + 1] += cellStart[c];
            var fill = new int[gx * gz];
            for (int i = 0; i < p.Length; i++) { int c = CellOf(p[i]); cellItems[cellStart[c] + fill[c]++] = i; }
        }

        int CellOf(Vector3 w)
        {
            int x = Mathf.Clamp((int)((w.x - gmin.x) / Cell), 0, gx - 1), z = Mathf.Clamp((int)((w.z - gmin.y) / Cell), 0, gz - 1);
            return z * gx + x;
        }

        /// <summary>Does a crown stand at point q (world)? Checks the trees of the grid cells around q.</summary>
        bool InCrown(Vector3 q)
        {
            if (cellStart == null) return false;
            var d = trees.data;
            int cx = (int)((q.x - gmin.x) / Cell), cz = (int)((q.z - gmin.y) / Cell);
            for (int z = cz - 1; z <= cz + 1; z++)
            {
                if (z < 0 || z >= gz) continue;
                for (int x = cx - 1; x <= cx + 1; x++)
                {
                    if (x < 0 || x >= gx) continue;
                    int c = z * gx + x;
                    for (int j = cellStart[c]; j < cellStart[c + 1]; j++)
                    {
                        int i = cellItems[j];
                        int k = d.kind[i];
                        if (k >= crownR.Length || crownR[k] <= 0f || trees.IsFelled(i)) continue;
                        float s = d.scale[i];
                        Vector3 tp = d.positions[i];
                        float h = q.y - tp.y;
                        if (h < crownLo[k] * s || h > crownHi[k] * s) continue;
                        float dx = q.x - tp.x, dz = q.z - tp.z, r = crownR[k] * s;
                        if (dx * dx + dz * dz < r * r) return true;
                    }
                }
            }
            return false;
        }

        /// <summary>The sun ray from the gap's ground point, sampled at canopy heights: 1 = fully clear.</summary>
        float Clearance(Vector3 ground, Vector3 toSun)
        {
            int clear = 0;
            for (int s = 0; s < 4; s++)
            {
                float h = 6f + 4.5f * s;
                if (!InCrown(ground + toSun * (h / toSun.y))) clear++;
            }
            return clear / 4f;
        }

        /// <summary>Picks the gaps to light (at most count): in front of the camera, within range, sun ray clear.</summary>
        void Choose(Vector3 cam, Vector3 fwd, Vector3 toSun)
        {
            int n = 0, inRange = 0, clearRays = 0;
            float max2 = maxDistance * maxDistance;
            for (int g = 0; g < gaps.Length; g++)
            {
                var gp = gaps[g];
                float dx = gp.x - cam.x, dz = gp.z - cam.z, d2 = dx * dx + dz * dz;
                if (d2 > max2) continue;
                float d = Mathf.Sqrt(d2);
                // in front: the shaft (ground point or its top towards the sun) is ahead of the camera
                Vector3 mid = new Vector3(gp.x, gp.y, gp.z) + toSun * (8f / Mathf.Max(0.2f, toSun.y));
                float ahead = Mathf.Max(dx * fwd.x + dz * fwd.z, (mid.x - cam.x) * fwd.x + (mid.z - cam.z) * fwd.z);
                if (ahead < -2f) continue;
                inRange++;
                float score = (1f - d / maxDistance) + 0.5f * Mathf.Clamp01(ahead / Mathf.Max(d, 1f));
                float clear = Clearance(new Vector3(gp.x, gp.y, gp.z), toSun);
                if (clear < 0.49f) continue;              // at least half of the canopy along the ray is open
                clearRays++;
                if (n == count && score + clear <= wantedScore[n - 1]) continue;
                score += clear;
                // insert sorted (descending)
                int at = n < count ? n++ : count - 1;
                while (at > 0 && wantedScore[at - 1] < score) { wanted[at] = wanted[at - 1]; wantedScore[at] = wantedScore[at - 1]; at--; }
                wanted[at] = g; wantedScore[at] = score;
            }
            InRange = inRange; ClearRays = clearRays;
            for (int s = 0; s < count; s++)
            {
                bool keep = false;
                for (int w = 0; w < n; w++) if (wanted[w] == slots[s].gap) { keep = true; break; }
                slots[s].want = keep && slots[s].gap >= 0;
            }
            for (int w = 0; w < n; w++)
            {
                bool has = false;
                for (int s = 0; s < count; s++) if (slots[s].gap == wanted[w]) { has = true; break; }
                if (has) continue;
                for (int s = 0; s < count; s++)
                    if (slots[s].gap < 0) { slots[s].gap = wanted[w]; slots[s].alpha = 0f; slots[s].want = true; break; }
            }
        }

        static float Hash(int i) { return Mathf.Repeat(Mathf.Sin(i * 12.9898f) * 43758.5453f, 1f); }

        void LateUpdate()
        {
            if (viewCamera == null || slots == null) return;
            float elev; Vector3 toSun; float sunInt;
            if (clock != null) { elev = clock.SunElevationDeg; toSun = TimeOfDay.SunDirection(clock.time); }
            else
            {
                var l = RenderSettings.sun; if (l == null) return;
                toSun = -l.transform.forward; elev = Mathf.Asin(Mathf.Clamp(toSun.y, -1f, 1f)) * Mathf.Rad2Deg;
            }
            sunInt = RenderSettings.sun != null ? Mathf.Clamp01(RenderSettings.sun.intensity) : 1f;
            // the moon (night) and a low sun (dawn, dusk) give no shafts at all
            float elevK = elev <= minElevation ? 0f
                : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(minElevation, minElevation + 8f, elev)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(55f, 70f, elev)));
            var ct = viewCamera.transform; Vector3 cam = ct.position, fwd = ct.forward; fwd.y = 0f;
            fwd = fwd.sqrMagnitude < 1e-4f ? Vector3.forward : fwd.normalized;
            var sunFlat = new Vector3(toSun.x, 0f, toSun.z); sunFlat = sunFlat.sqrMagnitude < 1e-4f ? fwd : sunFlat.normalized;
            float look = 0.35f + 0.65f * Mathf.Pow(Mathf.Clamp01(Vector3.Dot(fwd, sunFlat)), 2f);
            Strength = elevK * look * sunInt;
            float dt = Time.deltaTime, t = Time.time;

            refresh -= dt;
            if (refresh <= 0f && elevK > 0f && gaps != null && gaps.Length > 0) { refresh = 0.4f; Choose(cam, fwd, toSun); }
            else if (elevK <= 0f) for (int s = 0; s < count; s++) slots[s].want = false;

            int lit = 0;
            for (int i = 0; i < count; i++)
            {
                ref var s = ref slots[i];
                s.alpha = Mathf.MoveTowards(s.alpha, s.want ? 1f : 0f, dt / 1.5f);
                if (!s.want && s.alpha <= 0f) s.gap = -1;
                int v = i * 4;
                if (s.gap < 0 || s.gap >= gaps.Length)
                {
                    verts[v] = verts[v + 1] = verts[v + 2] = verts[v + 3] = Vector3.zero;
                    cols[v] = cols[v + 1] = cols[v + 2] = cols[v + 3] = Color.clear;
                    continue;
                }
                var gp = gaps[s.gap];
                float hs = Hash(s.gap);
                Vector3 ground = new Vector3(gp.x, gp.y - 0.3f, gp.z);
                float length = 18f + 6f * hs, width = Mathf.Clamp(gp.w * 0.45f, 1.1f, 2.6f);
                Vector3 top = ground + toSun * length;
                Vector3 axis = top - ground, mid = (ground + top) * 0.5f;
                Vector3 side = Vector3.Cross(axis, cam - mid);
                side = side.sqrMagnitude < 1e-6f ? ct.right : side.normalized;
                verts[v] = ground - side * (width * 0.5f); verts[v + 1] = ground + side * (width * 0.5f);
                verts[v + 2] = top + side * (width * 0.75f); verts[v + 3] = top - side * (width * 0.75f);
                // distance from the camera to the shaft's axis: it fades out before the camera can enter it
                float along = Mathf.Clamp01(Vector3.Dot(cam - ground, axis) / axis.sqrMagnitude);
                float dAxis = Vector3.Distance(cam, ground + axis * along);
                float near = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(nearFade, nearFade + 4f, dAxis));
                float flat = new Vector2(gp.x - cam.x, gp.z - cam.z).magnitude;
                float far = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(maxDistance - 15f, maxDistance, flat));
                float a = Strength * s.alpha * near * far * (0.65f + 0.35f * Mathf.Sin(t * 0.45f + hs * 6.283f));
                if (a > 0.003f) lit++;
                var c = new Color(0f, hs, 0f, a);
                cols[v] = c; cols[v + 1] = c; cols[v + 2] = c; cols[v + 3] = c;
            }
            Lit = lit;
            mesh.vertices = verts;
            mesh.colors = cols;
        }
    }
}
