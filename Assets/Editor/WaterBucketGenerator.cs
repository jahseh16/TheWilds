using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Wilds.EditorTools
{
    [CustomEditor(typeof(WaterSource))]
    public class WaterSourceEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space();
            var src = (WaterSource)target;
            if (GUILayout.Button("Derramar / Generar Agua", GUILayout.Height(32)))
            {
                string r = WaterBucketGenerator.Generate(src, true);
                Debug.Log(r);
            }
            if (GUILayout.Button("Borrar Agua"))
                Debug.Log(WaterBucketGenerator.ClearWater(src));
            if (GUILayout.Button("Solo simular (informe, sin tocar la escena)"))
                Debug.Log(WaterBucketGenerator.Generate(src, false));
            if (src.visual == null && GUILayout.Button("Crear balde visible"))
                WaterBucketGenerator.EnsureVisual(src);
        }
    }

    /// <summary>
    /// The "water bucket". From every WaterSource in the scene (the one whose button was pressed gives the settings):
    ///  1. Priority-Flood (Barnes, Lehman &amp; Mulla 2014) over the terrain heights (TerrainData.GetHeights): F0 = height with every
    ///     closed basin filled to its spill level, rcv = the lowest neighbour each cell drains to (flats inside basins drain towards
    ///     their outlet, FIFO order). Nothing else steers the water: dig a channel with the terrain brush and it follows it.
    ///  2. From the bucket the water runs down rcv. A basin deeper than minLakeDepth is filled to its spill (+ lakeLevel) and becomes a
    ///     lake; every place where it overflows starts a new river, down to the sea.
    ///  3. Rivers are ONE continuous ribbon each: the gravity path is smoothed into a curve, resampled every 1.5 m, the surface sits
    ///     riverDepth (0.15 - 0.35 m) over the channel bed and never rises downstream; the ribbon is as wide as the channel at that
    ///     height plus a margin, so its sides end buried inside the earth walls. Steep stretches turn white (falls / rapids).
    ///  4. Lakes are a flat height grid that runs on under their banks (exact shoreline = terrain contour).
    ///  5. Vertex colour: r = depth / 16 m, g = white water, a = fade; UV0 = flow velocity (m/s) for the flow-map ripples.
    ///     A water-level map (for the underwater effect) is saved next to the meshes.
    /// </summary>
    public static class WaterBucketGenerator
    {
        const string OutDir = "Assets/Art/Generated/Island2/Water/Bucket";
        const string MatPath = "Assets/Art/Generated/Island2/Island2_WaterBucket.mat";
        const string GizmoMatPath = "Assets/Art/Generated/Island2/WaterBucket_Gizmo.mat";

        // ---------------------------------------------------------------- state of one run
        static int R;                 // heightmap resolution (cells per side)
        static float cell;            // metres between samples
        static Vector3 org;           // terrain position
        static float[] H, F0;         // terrain height, filled height (world m)
        static int[] rcv;             // receiver (D8) or -1 at the border
        static int[] lakeOf;          // full-res lake id (-1 = none)
        static WaterSource S;

        class Body
        {
            public string name; public bool lake; public float level; public int pts; public float len; public int falls;
            public List<int> path; public bool fromLake; public int lakeHit = -1; public bool toSea, confluence;
        }
        class PathPt { public int c; public float foam; }

        static List<Body> bodies;
        static List<PathPt> seeds;    // all river path points of all rivers
        static HashSet<int> riverCells;   // cells already carrying a river (a second stream joins it there)
        static List<int> lakeCells;   // full-res cells per lake (concatenated with lake ids in lakeOf)
        static List<float> lakeLevels;
        static StringBuilder log;
        static HashSet<int> rejected;
        public static bool Verbose;
        public static bool MergeDeep = true;

        [MenuItem("Wilds/Island 2/Water bucket - generate from all WaterSources")]
        static void MenuGenerate()
        {
            var all = Object.FindObjectsByType<WaterSource>(FindObjectsSortMode.None);
            if (all.Length > 0) Debug.Log(Generate(all[0], true));
        }

        /// <summary>Wilds -> Crear Balde de Agua: a new bucket where the Scene view is looking, standing on the terrain.</summary>
        [MenuItem("Wilds/Crear Balde de Agua")]
        static void MenuCreateBucket()
        {
            var terrain = GameObject.Find("Island2_Terrain")?.GetComponent<Terrain>();
            if (terrain == null) terrain = Terrain.activeTerrain;
            Vector3 p = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
            if (terrain != null) p.y = terrain.SampleHeight(p) + terrain.transform.position.y + 0.3f;
            var go = new GameObject("WaterSource_" + (Object.FindObjectsByType<WaterSource>(FindObjectsSortMode.None).Length + 1));
            go.transform.position = p;
            var ws = go.AddComponent<WaterSource>(); ws.terrain = terrain;
            var other = Object.FindObjectsByType<WaterSource>(FindObjectsSortMode.None);
            foreach (var o in other) if (o != ws && o.material != null) { ws.material = o.material; ws.output = o.output; break; }
            if (ws.output == null) ws.output = GameObject.Find("Island2_Water")?.transform;
            EnsureVisual(ws);
            Undo.RegisterCreatedObjectUndo(go, "Crear Balde de Agua");
            Selection.activeGameObject = go;
        }

        /// <summary>The bucket's Scene-view body: a tilted bright blue bucket and a water ball (tagged EditorOnly: not in builds,
        /// hidden in Play by WaterSource.Awake). Clicking it selects the bucket itself ([SelectionBase]).</summary>
        public static void EnsureVisual(WaterSource ws)
        {
            if (ws.visual != null) return;
            var mat = AssetDatabase.LoadAssetAtPath<Material>(GizmoMatPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                mat.SetColor("_BaseColor", new Color(0.10f, 0.55f, 1.00f));
                AssetDatabase.CreateAsset(mat, GizmoMatPath);
            }
            var root = new GameObject("Balde (visual)"); root.tag = "EditorOnly";
            root.transform.SetParent(ws.transform, false);
            GameObject Part(PrimitiveType t, Vector3 pos, Vector3 rot, Vector3 scale)
            {
                var g = GameObject.CreatePrimitive(t); Object.DestroyImmediate(g.GetComponent<Collider>());
                g.tag = "EditorOnly"; g.transform.SetParent(root.transform, false);
                g.transform.localPosition = pos; g.transform.localEulerAngles = rot; g.transform.localScale = scale;
                var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                return g;
            }
            Part(PrimitiveType.Cylinder, new Vector3(0f, 1.6f, -0.3f), new Vector3(35f, 0f, 0f), new Vector3(1.4f, 0.7f, 1.4f)).name = "Balde";
            Part(PrimitiveType.Sphere, new Vector3(0f, 0.5f, 0.6f), Vector3.zero, new Vector3(0.9f, 0.9f, 0.9f)).name = "Chorro";
            ws.visual = root;
            EditorUtility.SetDirty(ws);
        }

        public static string Generate(WaterSource src, bool apply)
        {
            S = src; log = new StringBuilder("Water bucket from '" + src.name + "':\n");
            var terrain = src.terrain != null ? src.terrain : Terrain.activeTerrain;
            if (terrain == null) return "No terrain.";
            var t0 = System.DateTime.Now;
            ReadTerrain(terrain);
            PriorityFlood();
            bodies = new List<Body>(); seeds = new List<PathPt>(); riverCells = new HashSet<int>(); lakeLevels = new List<float>();
            rejected = new HashSet<int>(); lakeOf = new int[R * R]; for (int i = 0; i < lakeOf.Length; i++) lakeOf[i] = -1;

            // ---- pour every bucket (this one first), then every lake overflow, all by gravity only
            var work = new Queue<(int cell, float startW, string name)>();
            var sources = new List<WaterSource> { src };
            foreach (var o in Object.FindObjectsByType<WaterSource>(FindObjectsSortMode.None)) if (o != src && o.isActiveAndEnabled) sources.Add(o);
            for (int i = 0; i < sources.Count; i++)
            {
                int sc = LowestNear(sources[i].transform.position, 3f);      // the bucket pours into the lowest ground under it
                var sp = Pos(sc, H[sc]);
                log.AppendLine($"  bucket '{sources[i].name}' pours at ({sp.x:F0}, {sp.y:F1}, {sp.z:F0})");
                RunRiver(sc, "Torrent" + (i == 0 ? "" : "_" + (i + 1)), work, false);
            }
            int guard = 0;
            while (work.Count > 0 && guard++ < 40)
            {
                var job = work.Dequeue();
                RunRiver(job.cell, job.name, work, true);
            }
            log.AppendLine($"  simulated in {(System.DateTime.Now - t0).TotalSeconds:F1} s");
            foreach (var b in bodies)
                log.AppendLine(b.lake ? $"  {b.name}: lake level {b.level:F2} m, {b.pts} cells"
                                      : $"  {b.name}: {b.len:F0} m by gravity, ends in {(b.lakeHit >= 0 ? "a lake" : b.toSea ? "the sea" : b.confluence ? "another stream" : "a dead end")}");
            if (!apply) return log.ToString();

            BuildMeshes(terrain);
            return log.ToString();
        }

        /// <summary>Debug: top view of the last simulation (terrain shade, lakes blue, river paths yellow / falls red, extra polylines green).</summary>
        public static void DebugMap(string file, Vector3[][] extra = null)
        {
            int D = 1024; var img = new Texture2D(D, D, TextureFormat.RGB24, false);
            float sc = (float)(R - 1) / (D - 1);
            for (int y = 0; y < D; y++) for (int x = 0; x < D; x++)
            {
                int c = Mathf.RoundToInt(y * sc) * R + Mathf.RoundToInt(x * sc);
                float h = H[c]; Color col = h < S.seaLevel ? new Color(0.1f, 0.15f, 0.3f) : Color.Lerp(new Color(0.25f, 0.3f, 0.2f), Color.white, Mathf.Clamp01(h / 200f));
                if (lakeOf[c] >= 0) col = new Color(0.1f, 0.35f, 0.9f);
                else if (F0[c] - H[c] > 0.3f) col = Color.Lerp(col, new Color(0.6f, 0.2f, 0.8f), 0.5f);
                img.SetPixel(x, y, col);
            }
            foreach (var p in seeds) { int x = Mathf.RoundToInt((p.c % R) / sc), y = Mathf.RoundToInt((p.c / R) / sc); img.SetPixel(x, y, Color.yellow); }
            if (extra != null) foreach (var line in extra) foreach (var q in line) { int x = Mathf.RoundToInt((q.x - org.x) / cell / sc), y = Mathf.RoundToInt((q.z - org.z) / cell / sc); if (x >= 0 && y >= 0 && x < D && y < D) img.SetPixel(x, y, Color.green); }
            img.Apply(); File.WriteAllBytes(file, img.EncodeToPNG()); Object.DestroyImmediate(img);
        }

        // ---------------------------------------------------------------- terrain
        static void ReadTerrain(Terrain t)
        {
            var td = t.terrainData; R = td.heightmapResolution; org = t.transform.position;
            cell = td.size.x / (R - 1);
            var hm = td.GetHeights(0, 0, R, R);
            H = new float[R * R];
            for (int z = 0; z < R; z++) for (int x = 0; x < R; x++) H[z * R + x] = org.y + hm[z, x] * td.size.y;
        }
        static int Cell(Vector3 p)
        {
            int x = Mathf.Clamp(Mathf.RoundToInt((p.x - org.x) / cell), 0, R - 1), z = Mathf.Clamp(Mathf.RoundToInt((p.z - org.z) / cell), 0, R - 1);
            return z * R + x;
        }
        static Vector3 Pos(int c, float y) => new Vector3(org.x + (c % R) * cell, y, org.z + (c / R) * cell);
        static float HAt(float wx, float wz)
        {
            int x = Mathf.Clamp(Mathf.RoundToInt((wx - org.x) / cell), 0, R - 1), z = Mathf.Clamp(Mathf.RoundToInt((wz - org.z) / cell), 0, R - 1);
            return H[z * R + x];
        }
        static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 }, DZ = { 0, 0, 1, -1, 1, -1, 1, -1 };

        // ---------------------------------------------------------------- Priority-Flood with flow directions
        static void PriorityFlood()
        {
            int n = R * R; F0 = new float[n]; rcv = new int[n]; var closed = new bool[n];
            var heap = new MinHeap(4 * R); var pit = new Queue<int>();
            for (int i = 0; i < R; i++)
                foreach (int c in new[] { i, (R - 1) * R + i, i * R, i * R + R - 1 })
                    if (!closed[c]) { closed[c] = true; F0[c] = H[c]; rcv[c] = -1; heap.Push(F0[c], c); }
            while (pit.Count > 0 || heap.Count > 0)
            {
                int c = pit.Count > 0 ? pit.Dequeue() : heap.Pop();
                int cx = c % R, cz = c / R;
                for (int k = 0; k < 8; k++)
                {
                    int x = cx + DX[k], z = cz + DZ[k];
                    if (x < 0 || z < 0 || x >= R || z >= R) continue;
                    int m = z * R + x; if (closed[m]) continue;
                    closed[m] = true; rcv[m] = c;
                    if (H[m] <= F0[c]) { F0[m] = F0[c]; pit.Enqueue(m); }
                    else { F0[m] = H[m]; heap.Push(F0[m], m); }
                }
            }
        }

        class MinHeap
        {
            float[] k; int[] v; public int Count;
            public MinHeap(int cap) { k = new float[cap]; v = new int[cap]; }
            public void Push(float key, int val)
            {
                if (Count == k.Length) { System.Array.Resize(ref k, Count * 2); System.Array.Resize(ref v, Count * 2); }
                int i = Count++;
                while (i > 0) { int p = (i - 1) >> 1; if (k[p] <= key) break; k[i] = k[p]; v[i] = v[p]; i = p; }
                k[i] = key; v[i] = val;
            }
            public int Pop()
            {
                int top = v[0]; Count--;
                if (Count > 0)
                {
                    float key = k[Count]; int val = v[Count]; int i = 0;
                    while (true)
                    {
                        int l = 2 * i + 1; if (l >= Count) break;
                        int r = l + 1; int m = (r < Count && k[r] < k[l]) ? r : l;
                        if (k[m] >= key) break;
                        k[i] = k[m]; v[i] = v[m]; i = m;
                    }
                    k[i] = key; v[i] = val;
                }
                return top;
            }
        }

        // ---------------------------------------------------------------- rivers (gravity only)
        static int LowestNear(Vector3 p, float radius)
        {
            int c0 = Cell(p), cx = c0 % R, cz = c0 / R, r = Mathf.CeilToInt(radius / cell), best = c0;
            for (int dz = -r; dz <= r; dz++) for (int dx = -r; dx <= r; dx++)
            {
                int x = cx + dx, z = cz + dz; if (x < 0 || z < 0 || x >= R || z >= R || dx * dx + dz * dz > r * r) continue;
                int c = z * R + x; if (H[c] < H[best]) best = c;
            }
            return best;
        }

        static void RunRiver(int start, string name, Queue<(int, float, string)> work, bool fromLake)
        {
            // the path: always to the lowest neighbour (Priority-Flood receivers), into a lake (new or known), the sea or another stream
            var path = new List<int>(); int c = start; int lakeHit = -1; bool newLake = false, toSea = false, confluence = false;
            var seen = new HashSet<int>();
            while (c >= 0 && seen.Add(c))
            {
                if (lakeOf[c] >= 0) { lakeHit = lakeOf[c]; break; }
                if (H[c] < S.seaLevel - 0.3f && F0[c] <= S.seaLevel + 0.01f) { toSea = true; break; }
                if (path.Count > 2 && riverCells.Contains(c)) { confluence = true; path.Add(c); break; }
                if (F0[c] - H[c] > S.minLakeDepth && path.Count > 0 && !rejected.Contains(c))
                {
                    // walk through the filled basin(s) to where the water really leaves them: a shore pit drains into the main bowl,
                    // the lake level is the bowl's spill, not the pit's
                    int inside = c, e = c; var seenB = new HashSet<int>();
                    while (e >= 0 && seenB.Add(e) && F0[e] - H[e] > 0.005f) { inside = e; e = rcv[e]; }
                    int id = MakeLake(inside, work);
                    if (id >= 0) { lakeHit = id; newLake = true; break; }
                }
                path.Add(c); c = rcv[c];
            }
            if (c < 0) toSea = true;
            if (path.Count < 3) { log.AppendLine($"  ({name}: too short, skipped)"); return; }
            var body = new Body { name = Unique(name), path = path, fromLake = fromLake, lakeHit = lakeHit, toSea = toSea, confluence = confluence };
            bodies.Add(body);
            for (int k = 0; k < path.Count; k++)
            {
                if (k > 0) body.len += Vector3.Distance(Pos(path[k], 0), Pos(path[k - 1], 0));
                riverCells.Add(path[k]); seeds.Add(new PathPt { c = path[k] });
            }
            body.pts = path.Count;
            if (Verbose)
            {
                var sbv = new StringBuilder("    path:");
                for (int k = 0; k < path.Count; k += Mathf.Max(1, path.Count / 12)) { var pp = Pos(path[k], 0); sbv.Append($" ({pp.x:F0},{pp.z:F0} bed {H[path[k]]:F1})"); }
                log.AppendLine(sbv.ToString());
            }
            if (newLake) log.AppendLine($"  {body.name} fills lake #{lakeHit}");
        }

        // terrain height between samples (bilinear), world metres
        static float HBil(float wx, float wz)
        {
            float fx = Mathf.Clamp((wx - org.x) / cell, 0f, R - 1.001f), fz = Mathf.Clamp((wz - org.z) / cell, 0f, R - 1.001f);
            int x = (int)fx, z = (int)fz; float tx = fx - x, tz = fz - z; int c = z * R + x;
            return Mathf.Lerp(Mathf.Lerp(H[c], H[c + 1], tx), Mathf.Lerp(H[c + R], H[c + R + 1], tx), tz);
        }

        /// <summary>One continuous ribbon for a river: smoothed gravity path, flat cross-sections riverDepth over the bed, sides buried
        /// in the channel walls. Returns the triangle count; 'floating' counts side vertices left above the ground (should be 0).</summary>
        static int BuildRibbon(Body b, System.Func<int, MeshBuild> MBf, int bodyIndex, List<(Vector3 p, float g)> wetPts, ref int floating)
        {
            // 1. smooth the D8 zig-zag into a curve (Laplacian, ends fixed), then resample every 1.5 m
            var pts = new List<Vector2>(); foreach (int pc in b.path) { var q = Pos(pc, 0); pts.Add(new Vector2(q.x, q.z)); }
            for (int it = 0; it < 8; it++)
            {
                var sm = new List<Vector2>(pts);
                for (int k = 1; k < pts.Count - 1; k++) sm[k] = pts[k - 1] * 0.25f + pts[k] * 0.5f + pts[k + 1] * 0.25f;
                pts = sm;
            }
            const float Step = 1.5f;
            var cs = new List<Vector2> { pts[0] }; float carry = 0f;
            for (int k = 1; k < pts.Count; k++)
            {
                Vector2 a = pts[k - 1], d = pts[k] - a; float L = d.magnitude; if (L < 1e-4f) continue;
                float t = Step - carry;
                while (t <= L) { cs.Add(a + d * (t / L)); t += Step; }
                carry = L - (t - Step);
            }
            if ((cs[cs.Count - 1] - pts[pts.Count - 1]).sqrMagnitude > 0.25f) cs.Add(pts[pts.Count - 1]);
            int n = cs.Count; if (n < 2) return 0;
            var tan = new Vector2[n]; var bed = new float[n]; var W = new float[n];
            for (int k = 0; k < n; k++)
            {
                var d = cs[Mathf.Min(k + 1, n - 1)] - cs[Mathf.Max(k - 1, 0)]; tan[k] = d.sqrMagnitude > 1e-8f ? d.normalized : Vector2.up;
                var rt = new Vector2(tan[k].y, -tan[k].x);
                float lo = float.MaxValue;                          // channel bottom: lowest ground within 1.2 m across
                for (float o = -1.2f; o <= 1.21f; o += 0.4f) lo = Mathf.Min(lo, HBil(cs[k].x + rt.x * o, cs[k].y + rt.y * o));
                bed[k] = lo;
            }
            // 2. surface riverDepth (0.15 - 0.35) over the bed, never rising downstream (but never under the bed + 0.15), smoothed
            float depth = Mathf.Clamp(S.riverDepth, 0.15f, 0.35f);
            for (int k = 0; k < n; k++) W[k] = bed[k] + depth;
            for (int k = 1; k < n; k++) W[k] = Mathf.Min(W[k], W[k - 1]);
            for (int it = 0; it < 2; it++)
            {
                var sm = (float[])W.Clone();
                for (int k = 1; k < n - 1; k++) sm[k] = W[k - 1] * 0.25f + W[k] * 0.5f + W[k + 1] * 0.25f;
                W = sm;
            }
            for (int k = 0; k < n; k++) W[k] = Mathf.Clamp(W[k], bed[k] + 0.15f, bed[k] + 0.35f);
            // 3. half-widths per side: out to where the wall rises over the water, plus 0.6 m buried in it (max-then-mean smoothing)
            float maxHalf = S.riverWidth * 0.5f;
            var hw = new float[2, n]; var wall = new bool[2, n];
            for (int k = 0; k < n; k++)
                for (int s = 0; s < 2; s++)
                {
                    var side = s == 0 ? new Vector2(tan[k].y, -tan[k].x) : new Vector2(-tan[k].y, tan[k].x);
                    float d = 0.5f; bool found = false;
                    for (; d <= maxHalf; d += 0.25f) if (HBil(cs[k].x + side.x * d, cs[k].y + side.y * d) >= W[k] + 0.05f) { found = true; break; }
                    hw[s, k] = found ? Mathf.Max(d + 0.6f, 0.9f) : maxHalf; wall[s, k] = found;
                }
            for (int s = 0; s < 2; s++)
            {
                var mx = new float[n];
                for (int k = 0; k < n; k++) { float m = 0; for (int j = Mathf.Max(0, k - 2); j <= Mathf.Min(n - 1, k + 2); j++) m = Mathf.Max(m, hw[s, j]); mx[k] = m; }
                for (int k = 0; k < n; k++) { float m = 0; int c = 0; for (int j = Mathf.Max(0, k - 2); j <= Mathf.Min(n - 1, k + 2); j++) { m += mx[j]; c++; } hw[s, k] = Mathf.Min(m / c, maxHalf + 0.6f); }
            }
            // 4. along-stream distance; a segment is a waterfall only where the surface truly drops (>= fallSlope m per m, a rock
            // face), not on an ordinary mountain slope. Only those segments go to the separate white "Waterfall" object.
            float along = 0f; var alongK = new float[n]; var isFall = new bool[n];
            for (int k = 0; k < n; k++)
            {
                if (k > 0) along += Vector2.Distance(cs[k], cs[k - 1]); alongK[k] = along;
                isFall[k] = k > 0 && (W[k - 1] - W[k]) / Step >= S.fallSlope;
                if (isFall[k]) b.falls++;
            }
            float total = along;
            // 5. cross-sections of 5 vertices. y = min(W, ground + depth * (1 - t)): flat where the channel holds it, hugging the
            // ground towards a side without a wall; the outer vertex always ends under the ground. Colour r = a "visual" depth
            // (at least 1.2 m in the middle, 0 at the sides) so the stream reads as clear forest blue, not as wet ground.
            float[] ts = { -1f, -0.5f, 0f, 0.5f, 1f };
            var vp = new Vector3[n * 5]; var vc = new Color[n * 5]; var vu = new Vector2[n * 5];
            for (int k = 0; k < n; k++)
            {
                var rt = new Vector2(tan[k].y, -tan[k].x);
                float fade = 1f;
                if (b.fromLake) fade *= Mathf.Clamp01(alongK[k] / 4f);
                if (b.lakeHit >= 0 || b.confluence) fade *= Mathf.Clamp01((total - alongK[k]) / 4f);
                if (b.toSea) fade *= Mathf.Clamp01((W[k] - S.seaLevel) / 0.5f);
                float slope = k > 0 ? Mathf.Max((W[k - 1] - W[k]) / Step, 0f) : 0f;
                var flow = tan[k] * Mathf.Clamp(0.5f + 1.5f * slope, 0.5f, 2.5f);
                for (int j2 = 0; j2 < 5; j2++)
                {
                    float t = ts[j2]; int s = t < 0 ? 1 : 0;
                    float off = t * (t < 0 ? hw[1, k] : hw[0, k]);
                    float px = cs[k].x + rt.x * off, pz = cs[k].y + rt.y * off, g = HBil(px, pz);
                    float a = Mathf.Abs(t);
                    float y = Mathf.Min(W[k], g + (W[k] - bed[k]) * (1f - a));
                    if (a > 0.99f && y > g - 0.1f) y = g - 0.1f;               // the side always ends inside the earth
                    float vfade = fade * (a > 0.99f && !wall[s, k] ? 0f : 1f);
                    if (a > 0.99f && y > g + 0.15f) floating++;
                    float visDepth = Mathf.Max(y - g, 1.2f * (1f - a));
                    vp[k * 5 + j2] = new Vector3(px, y, pz);
                    vc[k * 5 + j2] = new Color(Mathf.Clamp01(visDepth / 16f), 0f, 0f, vfade);
                    vu[k * 5 + j2] = flow;
                    if (y > g) wetPts.Add((new Vector3(px, y, pz), g));
                }
            }
            // 6. segments into the river mesh or the waterfall mesh; each mesh shares its own vertices between neighbouring segments
            int fallBody = -1, tris = 0;
            var baseIn = new Dictionary<(int mesh, int k), int>();
            int Section(MeshBuild m, int meshId, int k, bool fall)
            {
                if (baseIn.TryGetValue((meshId, k), out int bi)) return bi;
                bi = m.pos.Count; baseIn[(meshId, k)] = bi;
                for (int j2 = 0; j2 < 5; j2++)
                {
                    var c = vc[k * 5 + j2]; if (fall) { c.g = 1f; c.r = Mathf.Max(c.r, 0.15f); }
                    m.pos.Add(vp[k * 5 + j2]); m.col.Add(c); m.uv.Add(vu[k * 5 + j2] * (fall ? 2f : 1f)); m.nrm.Add(Vector3.up);
                }
                return bi;
            }
            for (int k = 1; k < n; k++)
            {
                int meshId = bodyIndex;
                if (isFall[k])
                {
                    if (fallBody < 0) { fallBody = bodies.Count; bodies.Add(new Body { name = Unique("Waterfall") }); }
                    meshId = fallBody;
                }
                var m = MBf(meshId);
                int a0 = Section(m, meshId, k - 1, isFall[k]), a1 = Section(m, meshId, k, isFall[k]);
                for (int j2 = 0; j2 < 4; j2++) { m.tri.AddRange(new[] { a0 + j2, a1 + j2, a0 + j2 + 1, a0 + j2 + 1, a1 + j2, a1 + j2 + 1 }); tris += 2; }
            }
            if (fallBody >= 0) log.AppendLine($"  {b.name}: waterfall segments {b.falls} -> {bodies[fallBody].name}");
            return tris;
        }

        /// <summary>True if at least 6 of the 8 neighbours are also under the water level (not a 1-2 cell wide groove).</summary>
        static bool Broad(int m, float L)
        {
            int mx = m % R, mz = m / R, n = 0;
            for (int k = 0; k < 8; k++) { int x = mx + DX[k], z = mz + DZ[k]; if (x >= 0 && z >= 0 && x < R && z < R && H[z * R + x] < L) n++; }
            return n >= 6;
        }

        static string Unique(string n)
        {
            string u = n; int i = 2;
            while (bodies.Exists(b => b.name == u)) u = n + "_" + i++;
            return u;
        }

        // ---------------------------------------------------------------- lakes
        static int MakeLake(int c, Queue<(int, float, string)> work)
        {
            float spill = F0[c], L = spill + S.lakeLevel;
            // region: connected cells below the lake level that do not drain away below the spill (rivers start there)
            var region = new List<int>(); var mark = new HashSet<int> { c }; var q = new Queue<int>(); q.Enqueue(c);
            var outlets = new List<int>();
            var far = new Dictionary<int, int> { [c] = 0 }; int farMax = Mathf.CeilToInt(40f / cell);   // metres from the basin floor
            while (q.Count > 0)
            {
                int a = q.Dequeue(); region.Add(a);
                int ax = a % R, az = a / R;
                for (int k = 0; k < 8; k++)
                {
                    int x = ax + DX[k], z = az + DZ[k]; if (x < 0 || z < 0 || x >= R || z >= R) continue;
                    int m = z * R + x; if (!mark.Add(m)) continue;
                    if (H[m] >= L) continue;
                    if (!Broad(m, L)) continue;            // a groove one or two cells wide is not a way out for a lake
                    if (F0[m] < spill - 0.02f) { outlets.Add(m); continue; }
                    int fd = F0[m] - H[m] > 0.3f ? 0 : far[a] + 1;      // grooves running far away from the basin are not the lake
                    if (fd > farMax) continue;
                    far[m] = fd; q.Enqueue(m);
                }
            }
            float area = region.Count * cell * cell;
            if (area < S.minLakeArea) { foreach (int a in region) rejected.Add(a); return -1; }
            int id = lakeLevels.Count; lakeLevels.Add(L);
            foreach (int a in region) lakeOf[a] = id;
            string lname = Unique(id == 0 ? "Lake" : "Pool");
            bodies.Add(new Body { name = lname, lake = true, level = L, pts = region.Count });

            // outlets: group the leak cells, one river per group, from its lowest cell
            var used = new HashSet<int>(); var groups = new List<List<int>>();
            var oset = new HashSet<int>(outlets);
            foreach (int o in outlets)
            {
                if (used.Contains(o)) continue;
                var g = new List<int>(); var gq = new Queue<int>(); gq.Enqueue(o); used.Add(o);
                while (gq.Count > 0)
                {
                    int a = gq.Dequeue(); g.Add(a);
                    for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                    {
                        int x = a % R + dx, z = a / R + dz; if (x < 0 || z < 0 || x >= R || z >= R) continue;
                        int m = z * R + x; if (oset.Contains(m) && used.Add(m)) gq.Enqueue(m);
                    }
                }
                groups.Add(g);
            }
            Vector3 centre = Vector3.zero; foreach (int a in region) centre += Pos(a, 0); centre /= region.Count;
            log.AppendLine($"  lake #{id} '{lname}': spill {spill:F2} m, level {L:F2} m, area {area:F0} m2, {groups.Count} outlet(s)");
            foreach (var g in groups)
            {
                int low = g[0]; foreach (int a in g) if (F0[a] < F0[low]) low = a;
                // ignore a leak that is just a dent on the shore: its path must run at least 40 m before reaching another lake / the sea
                int len = 0, cc = low; var seen = new HashSet<int>();
                while (cc >= 0 && len < 60 && seen.Add(cc)) { if (H[cc] < S.seaLevel - 0.3f) break; cc = rcv[cc]; len++; }
                Vector3 op = Pos(low, 0);
                if (len < 30) { log.AppendLine($"    outlet at ({op.x:F0},{op.z:F0}) ignored (runs {len} cells)"); continue; }
                string side = id == 0 ? (op.x < centre.x - 40f ? "River_Left" : op.x > centre.x + 40f ? "River_Right" : "River_Centre") : "River_" + lname;
                log.AppendLine($"    outlet at ({op.x:F0},{op.z:F0}), sill {H[low]:F2} m -> {side}");
                work.Enqueue((low, L, side));
            }
            return id;
        }

        // ---------------------------------------------------------------- one water surface for everything
        static void BuildMeshes(Terrain terrain)
        {
            int st = Mathf.Clamp(S.meshStep, 1, 4);
            int G = (R - 1) / st + 1; float gs = cell * st;
            int GN = G * G;
            var Wv = new float[GN]; var owner = new int[GN]; var wet = new bool[GN];
            var foam = new float[GN]; var fade = new float[GN]; var flow = new Vector2[GN];
            for (int i = 0; i < GN; i++) { owner[i] = -1; fade[i] = 1f; }
            System.Func<int, float> HV = gi => H[(gi / G) * st * R + (gi % G) * st];
            System.Func<int, int> Full = gi => (gi / G) * st * R + (gi % G) * st;

            // lakes first
            var lakeBody = new Dictionary<int, int>();
            for (int b = 0, id = 0; b < bodies.Count; b++) if (bodies[b].lake) lakeBody[id++] = b;
            for (int gi = 0; gi < GN; gi++)
            {
                int l = lakeOf[Full(gi)]; if (l < 0) continue;
                Wv[gi] = lakeLevels[l]; owner[gi] = lakeBody[l]; wet[gi] = HV(gi) < Wv[gi];
            }
            // lake shore margin: the flat surface runs on under the bank (up to 3 rings, until the bank is 0.6 m above the water), so
            // the shoreline is the exact terrain contour (the terrain hides the rest) and the mesh edge never shows through the
            // terrain's own LOD simplification
            var ring = new List<int>();
            for (int gi = 0; gi < GN; gi++) if (owner[gi] >= 0 && bodies[owner[gi]].lake) ring.Add(gi);
            for (int pass = 0; pass < 3 && ring.Count > 0; pass++)
            {
                var next = new List<int>();
                foreach (int gi in ring)
                {
                    if (pass > 0 && HV(gi) >= Wv[gi] + 0.6f) continue;
                    int gx = gi % G, gz = gi / G;
                    for (int k = 0; k < 8; k++)
                    {
                        int x = gx + DX[k], z = gz + DZ[k]; if (x < 0 || z < 0 || x >= G || z >= G) continue;
                        int m = z * G + x; if (owner[m] >= 0) continue;
                        bool under = HV(m) < Wv[gi];
                        if (under && pass > 0) continue;              // the first ring also takes the low edges of grooves (holes otherwise); then only dry bank, never across a ridge
                        Wv[m] = Wv[gi]; owner[m] = owner[gi]; wet[m] = under; next.Add(m);
                    }
                }
                ring = next;
            }
            // ---- seal the edges: where the water region ends while still above the ground (a low bank, the spread limit), the edge
            // vertex is pulled just under the ground, so the surface dips into the soil instead of ending in the air
            int sealedN = 0;
            for (int gi = 0; gi < GN; gi++)
            {
                if (owner[gi] < 0) continue;
                int gx = gi % G, gz = gi / G; bool edge = false;
                for (int k = 0; k < 8 && !edge; k++) { int x = gx + DX[k], z = gz + DZ[k]; if (x < 0 || z < 0 || x >= G || z >= G || owner[z * G + x] < 0) edge = true; }
                if (!edge) continue;
                float hv = HV(gi);
                if (Wv[gi] > hv - 0.1f)
                {
                    Wv[gi] = hv - 0.1f; wet[gi] = false; sealedN++;
                }
            }
            log.AppendLine($"  edge vertices sealed under the ground: {sealedN}");

            // ---- quads -> one mesh per body (deep flat lake blocks merged into big quads)
            var builders = new Dictionary<int, MeshBuild>();
            MeshBuild MB(int b) { if (!builders.TryGetValue(b, out var mb)) builders[b] = mb = new MeshBuild(); return mb; }
            var done = new bool[GN];
            const int Blk = 8;
            for (int bz = 0; bz + Blk < G; bz += Blk)
                for (int bx = 0; bx + Blk < G; bx += Blk)
                {
                    int o = owner[bz * G + bx]; if (o < 0 || !bodies[o].lake || !MergeDeep) continue;
                    bool ok = true;
                    for (int z = bz; z <= bz + Blk && ok; z++) for (int x = bx; x <= bx + Blk && ok; x++)
                    { int gi = z * G + x; ok = owner[gi] == o && wet[gi] && Wv[gi] - HV(gi) > 5f; }
                    if (!ok) continue;
                    var mb = MB(o);
                    int a = mb.V(bz * G + bx, G, gs, Wv, HV, foam, fade, flow), b = mb.V(bz * G + bx + Blk, G, gs, Wv, HV, foam, fade, flow);
                    int c = mb.V((bz + Blk) * G + bx, G, gs, Wv, HV, foam, fade, flow), d = mb.V((bz + Blk) * G + bx + Blk, G, gs, Wv, HV, foam, fade, flow);
                    mb.tri.AddRange(new[] { a, c, b, b, c, d });
                    for (int z = bz; z < bz + Blk; z++) for (int x = bx; x < bx + Blk; x++) done[z * G + x] = true;
                }
            int floating = 0, edgeVerts = 0;
            for (int z = 0; z < G - 1; z++)
                for (int x = 0; x < G - 1; x++)
                {
                    int i0 = z * G + x; if (done[i0]) continue;
                    int i1 = i0 + 1, i2 = i0 + G, i3 = i0 + G + 1;
                    if (owner[i0] < 0 || owner[i1] < 0 || owner[i2] < 0 || owner[i3] < 0) continue;
                    if (!(wet[i0] || wet[i1] || wet[i2] || wet[i3])) continue;
                    int o = wet[i0] ? owner[i0] : wet[i1] ? owner[i1] : wet[i2] ? owner[i2] : owner[i3];
                    var mb = MB(o);
                    int a = mb.V(i0, G, gs, Wv, HV, foam, fade, flow), b = mb.V(i1, G, gs, Wv, HV, foam, fade, flow), c = mb.V(i2, G, gs, Wv, HV, foam, fade, flow), d = mb.V(i3, G, gs, Wv, HV, foam, fade, flow);
                    mb.tri.AddRange(new[] { a, c, b, b, c, d });
                }
            // ---- rivers: one continuous ribbon each
            var ribbonWet = new List<(Vector3 p, float g)>(); int ribbonFloating = 0;
            for (int bi = 0; bi < bodies.Count; bi++)
            {
                if (bodies[bi].lake || bodies[bi].path == null) continue;
                int tr = BuildRibbon(bodies[bi], MB, bi, ribbonWet, ref ribbonFloating);
                log.AppendLine($"  {bodies[bi].name}: ribbon {tr} triangles");
            }
            log.AppendLine($"  ribbon side vertices above the ground by > 15 cm: {ribbonFloating}");

            // edge check: a vertex on the border of the water (some neighbour quad missing) must lie under the ground
            for (int gi = 0; gi < GN; gi++)
            {
                if (owner[gi] < 0) continue;
                int gx = gi % G, gz = gi / G; bool edge = false;
                for (int k = 0; k < 4 && !edge; k++) { int x = gx + DX[k], z = gz + DZ[k]; if (x < 0 || z < 0 || x >= G || z >= G || owner[z * G + x] < 0) edge = true; }
                if (!edge) continue;
                edgeVerts++;
                if (Wv[gi] - HV(gi) > 0.15f && fade[gi] > 0.5f)
                {
                    if (floating < 10) log.AppendLine($"    floating edge: {bodies[owner[gi]].name} at ({org.x + gx * gs:F0},{org.z + gz * gs:F0}) water {Wv[gi]:F2} ground {HV(gi):F2}");
                    floating++;
                }
            }
            log.AppendLine($"  lake grid {G}x{G} at {gs:F2} m; lake edge vertices {edgeVerts}, of them above the ground by > 15 cm: {floating}");

            // ---- write assets and scene objects
            Directory.CreateDirectory(OutDir);
            var mat = EnsureMaterial();
            var root = S.output != null ? S.output : (GameObject.Find("Island2_Water") ?? new GameObject("Island2_Water")).transform;
            foreach (var old in new[] { "Lake", "River_Left", "River_Right", "River_Centre_Upper", "Waterfall", "River_Centre_Pool", "Torrent", "River_Centre" })
            {
                var tr = root.Find(old); if (tr != null) Object.DestroyImmediate(tr.gameObject);
            }
            for (int i = root.childCount - 1; i >= 0; i--) if (root.GetChild(i).name.StartsWith("Water_")) Object.DestroyImmediate(root.GetChild(i).gameObject);
            int totalTris = 0; var renderers = new List<Renderer>();
            foreach (var kv in builders)
            {
                var b = bodies[kv.Key]; var mb = kv.Value;
                if (mb.tri.Count == 0) continue;
                string mp = OutDir + "/" + b.name + ".asset";
                var m = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
                bool isNew = m == null || m.vertexCount == 0;
                if (isNew) { if (m != null) AssetDatabase.DeleteAsset(mp); m = new Mesh { name = b.name }; } else m.Clear();
                m.indexFormat = mb.pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                m.SetVertices(mb.pos); m.SetColors(mb.col); m.SetUVs(0, mb.uv); m.SetNormals(mb.nrm); m.SetTriangles(mb.tri, 0);
                if (!b.lake) m.RecalculateNormals();          // rivers / falls: smooth normals over the shared vertices
                m.RecalculateBounds();
                if (isNew) AssetDatabase.CreateAsset(m, mp);   // the data first, then the asset (an empty asset filled later may not save)
                EditorUtility.SetDirty(m);
                var go = new GameObject("Water_" + b.name); go.transform.SetParent(root, false);
                go.transform.position = Vector3.zero;
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false; mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderers.Add(mr);
                totalTris += mb.tri.Count / 3;
                log.AppendLine($"  Water_{b.name}: {mb.pos.Count} vertices, {mb.tri.Count / 3} triangles");
            }
            log.AppendLine($"  total {totalTris} triangles");
            // meshes of bodies that no longer exist (an earlier run) go away
            var keep = new HashSet<string>(); foreach (var kv in builders) keep.Add(bodies[kv.Key].name + ".asset");
            foreach (var f in Directory.GetFiles(OutDir, "*.asset"))
                if (!keep.Contains(Path.GetFileName(f))) AssetDatabase.DeleteAsset(OutDir + "/" + Path.GetFileName(f));
            // remove the old ribbon meshes that this replaces (the cave stream Torrent_Cave stays)
            foreach (var old in new[] { "River_Left", "River_Right", "River_Centre_Upper", "River_Centre_Pool", "Waterfall", "Torrent", "Island2_Lake" })
                AssetDatabase.DeleteAsset("Assets/Art/Generated/Island2/Water/" + old + ".asset");

            // ---- water-level map for the underwater effect (0 = no water, else (level + 100) * 100)
            var bytes = new byte[GN * 2];
            for (int gi = 0; gi < GN; gi++)
            {
                float lvl = float.NaN;
                if (owner[gi] >= 0 && wet[gi]) lvl = Wv[gi];
                else if (HV(gi) < S.seaLevel) lvl = S.seaLevel;
                ushort v = float.IsNaN(lvl) ? (ushort)0 : (ushort)Mathf.Clamp(Mathf.RoundToInt((lvl + 100f) * 100f), 1, 65535);
                bytes[2 * gi] = (byte)(v & 255); bytes[2 * gi + 1] = (byte)(v >> 8);
            }
            foreach (var wp in ribbonWet)
            {
                int gx = Mathf.RoundToInt((wp.p.x - org.x) / gs), gz = Mathf.RoundToInt((wp.p.z - org.z) / gs);
                if (gx < 0 || gz < 0 || gx >= G || gz >= G) continue;
                int gi = gz * G + gx; ushort v = (ushort)Mathf.Clamp(Mathf.RoundToInt((wp.p.y + 100f) * 100f), 1, 65535);
                ushort old = (ushort)(bytes[2 * gi] | (bytes[2 * gi + 1] << 8));
                if (v > old) { bytes[2 * gi] = (byte)(v & 255); bytes[2 * gi + 1] = (byte)(v >> 8); }
            }
            string lp = OutDir + "/Island2_WaterLevels.bytes";
            File.WriteAllBytes(lp, bytes); AssetDatabase.ImportAsset(lp);
            SetupUnderwater(AssetDatabase.LoadAssetAtPath<TextAsset>(lp), G, gs);
            RiverSplineBuilder.UpdateLevelMap();                 // + the hand-placed rivers (Ríos por Puntos)
            // the day cycle tints the sky reflection of these materials
            var tod = Object.FindAnyObjectByType<TimeOfDay>();
            if (tod != null)
            {
                var list = new List<Renderer>();
                if (tod.water != null) foreach (var r in tod.water) if (r != null && !list.Contains(r)) list.Add(r);
                foreach (var r in renderers) list.Add(r);
                Undo.RecordObject(tod, "water list"); tod.water = list.ToArray(); EditorUtility.SetDirty(tod);
            }
            S.lastReport = log.ToString(); EditorUtility.SetDirty(S);
            AssetDatabase.SaveAssets();
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(S.gameObject.scene);
        }

        class MeshBuild
        {
            public List<Vector3> pos = new List<Vector3>(); public List<Color> col = new List<Color>(); public List<Vector2> uv = new List<Vector2>();
            public List<Vector3> nrm = new List<Vector3>(); public List<int> tri = new List<int>();
            readonly Dictionary<int, int> map = new Dictionary<int, int>();
            public int V(int gi, int G, float gs, float[] Wv, System.Func<int, float> HV, float[] foam, float[] fade, Vector2[] flow)
            {
                if (map.TryGetValue(gi, out int i)) return i;
                i = pos.Count; map[gi] = i;
                float w = Wv[gi], depth = w - HV(gi);
                pos.Add(new Vector3(org.x + (gi % G) * gs, w, org.z + (gi / G) * gs));
                col.Add(new Color(Mathf.Clamp01(depth / 16f), foam[gi], 0f, fade[gi]));
                uv.Add(flow[gi]); nrm.Add(Vector3.up);
                return i;
            }
        }

        static Material EnsureMaterial()
        {
            if (S.material != null) return S.material;
            var m = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (m == null)
            {
                var from = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Generated/Island2/Island2_Lake.mat");
                m = new Material(from); AssetDatabase.CreateAsset(m, MatPath);
            }
            m.SetFloat("_River", 0f); m.DisableKeyword("_RIVER");
            m.SetFloat("_VertexWater", 1f); m.EnableKeyword("_VERTEXWATER");
            m.SetFloat("_ShoreFoam", 0f); m.SetFloat("_FoamBoost", 0f); m.SetFloat("_WaveScale", 2f); m.SetFloat("_WaveStrength", 0.4f); m.SetFloat("_Absorption", 0.55f);
            m.renderQueue = (int)RenderQueue.Transparent - 10;
            EditorUtility.SetDirty(m);
            S.material = m;
            return m;
        }

        /// <summary>"Borrar Agua": removes every generated water object and mesh (the buckets stay) and the underwater level map.</summary>
        public static string ClearWater(WaterSource src)
        {
            S = src;
            var root = src != null && src.output != null ? src.output : GameObject.Find("Island2_Water")?.transform;
            int n = 0;
            if (root != null)
                for (int i = root.childCount - 1; i >= 0; i--)
                    if (root.GetChild(i).name.StartsWith("Water_")) { Undo.DestroyObjectImmediate(root.GetChild(i).gameObject); n++; }
            if (Directory.Exists(OutDir))
                foreach (var f in Directory.GetFiles(OutDir, "*.asset")) AssetDatabase.DeleteAsset(OutDir + "/" + Path.GetFileName(f));
            var fx = Object.FindAnyObjectByType<UnderwaterEffect>();
            if (fx != null) { fx.levelMap = null; fx.gridSize = 0; EditorUtility.SetDirty(fx); }    // only the sea is left
            var tod = Object.FindAnyObjectByType<TimeOfDay>();
            if (tod != null && tod.water != null)
            {
                var list = new List<Renderer>(); foreach (var r in tod.water) if (r != null) list.Add(r);
                tod.water = list.ToArray(); EditorUtility.SetDirty(tod);
            }
            RiverSplineBuilder.UpdateLevelMap();                 // the hand-placed rivers stay
            AssetDatabase.SaveAssets();
            if (src != null) { src.lastReport = $"Agua borrada ({n} objetos)."; EditorUtility.SetDirty(src); UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(src.gameObject.scene); }
            return $"Water cleared: {n} objects removed.";
        }

        // ---------------------------------------------------------------- underwater effect object
        static void SetupUnderwater(TextAsset map, int G, float gs)
        {
            var go = GameObject.Find("Island2_Underwater") ?? new GameObject("Island2_Underwater");
            var fx = go.GetComponent<UnderwaterEffect>(); if (fx == null) fx = go.AddComponent<UnderwaterEffect>();
            fx.levelMap = map; fx.origin = org; fx.cellSize = gs; fx.gridSize = G; fx.seaLevel = S.seaLevel;
            if (fx.tint == null)
            {
                var cgo = new GameObject("UnderwaterTint", typeof(Canvas), typeof(CanvasScaler));
                cgo.transform.SetParent(go.transform, false);
                var canvas = cgo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = -10;   // below the HUD
                var igo = new GameObject("Tint", typeof(RectTransform), typeof(Image)); igo.transform.SetParent(cgo.transform, false);
                var rt = (RectTransform)igo.transform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
                var img = igo.GetComponent<Image>(); img.color = new Color(0.03f, 0.16f, 0.20f, 0.38f); img.raycastTarget = false; img.enabled = false;
                fx.tint = img;
            }
            if (fx.motes == null)
            {
                var pgo = new GameObject("UnderwaterMotes"); pgo.transform.SetParent(go.transform, false);
                var ps = pgo.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main; main.playOnAwake = false; main.loop = true; main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = 5f; main.startSpeed = 0.08f; main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f); main.maxParticles = 60;
                main.startColor = new Color(0.75f, 0.9f, 0.88f, 0.35f);
                var em = ps.emission; em.rateOverTime = 10f;
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 6f;
                var pr = pgo.GetComponent<ParticleSystemRenderer>(); pr.sharedMaterial = MoteMaterial(); pr.shadowCastingMode = ShadowCastingMode.Off; pr.receiveShadows = false;
                fx.motes = ps;
            }
            EditorUtility.SetDirty(fx);
        }

        static Material MoteMaterial()
        {
            string tp = OutDir + "/UnderwaterMote.png", mp = OutDir + "/UnderwaterMote.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(mp);
            if (mat != null) return mat;
            var tex = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(16, 16)) / 16f;
                tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d)));
            }
            File.WriteAllBytes(tp, tex.EncodeToPNG()); Object.DestroyImmediate(tex); AssetDatabase.ImportAsset(tp);
            var ti = (TextureImporter)AssetImporter.GetAtPath(tp); ti.alphaIsTransparency = true; ti.mipmapEnabled = false; ti.wrapMode = TextureWrapMode.Clamp; ti.SaveAndReimport();
            mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tp));
            mat.SetFloat("_Surface", 1f); mat.SetFloat("_Blend", 0f);
            mat.SetOverrideTag("RenderType", "Transparent"); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); mat.SetFloat("_ZWrite", 0f);
            mat.renderQueue = (int)RenderQueue.Transparent;
            AssetDatabase.CreateAsset(mat, mp);
            return mat;
        }
    }
}
