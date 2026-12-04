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
            if (GUILayout.Button("Solo simular (informe, sin tocar la escena)"))
                Debug.Log(WaterBucketGenerator.Generate(src, false));
        }
    }

    /// <summary>
    /// The "water bucket". From a WaterSource:
    ///  1. Priority-Flood (Barnes, Lehman &amp; Mulla 2014) over the terrain heights: F0 = height with every closed basin filled to its
    ///     spill level, rcv = the D8 neighbour each cell drains to (flats inside basins drain towards their outlet, FIFO order).
    ///  2. The water runs from the source along rcv. Surface = bed + depth, never rising downstream, never higher than the land at
    ///     +-width/2 across the flow (so the edges always end inside the banks, nothing floats).
    ///  3. A basin deeper than minLakeDepth becomes a lake at spill + lakeLevel. Every place where water at that level leaks out of
    ///     the basin is an outlet: each one starts a new river (they may fill further basins, e.g. the pool under a waterfall).
    ///  4. All bodies are written into ONE height grid (each vertex owned by one body), so lake -> river -> waterfall -> pool join
    ///     without overlaps or gaps. Each quad with a wet corner becomes water; dry corners lie under the terrain (buried edges).
    ///  5. Vertex colour: r = depth / 16 m, g = white water (falls), a = fade; UV0 = flow velocity (m/s) for the flow-map ripples.
    ///     Deep flat lake blocks are merged into big quads. A water-level map (for the underwater effect) is saved next to the meshes.
    /// </summary>
    public static class WaterBucketGenerator
    {
        const string OutDir = "Assets/Art/Generated/Island2/Water/Bucket";
        const string MatPath = "Assets/Art/Generated/Island2/Island2_WaterBucket.mat";

        // ---------------------------------------------------------------- state of one run
        static int R;                 // heightmap resolution (cells per side)
        static float cell;            // metres between samples
        static Vector3 org;           // terrain position
        static float[] H, F0;         // terrain height, filled height (world m)
        static int[] rcv;             // receiver (D8) or -1 at the border
        static int[] lakeOf;          // full-res lake id (-1 = none)
        static WaterSource S;

        class Body { public string name; public bool lake; public float level; public int pts; public float len; public int falls; public int capped; }
        class PathPt { public int c; public float w, foam, fade; public Vector2 flow; public int body; }

        static List<Body> bodies;
        static List<PathPt> seeds;    // all river path points of all rivers
        static List<(int body, List<PathPt> pts)> fallRuns;   // each waterfall: its path points from the lip to the foot
        static List<int> lakeCells;   // full-res cells per lake (concatenated with lake ids in lakeOf)
        static List<float> lakeLevels;
        static StringBuilder log;
        static HashSet<int> rejected;
        public static bool Verbose;
        public static bool MergeDeep = true;

        [MenuItem("Wilds/Island 2/Water bucket - generate from all WaterSources")]
        static void MenuGenerate()
        {
            foreach (var s in Object.FindObjectsByType<WaterSource>(FindObjectsSortMode.None)) Debug.Log(Generate(s, true));
        }

        public static string Generate(WaterSource src, bool apply)
        {
            S = src; log = new StringBuilder("Water bucket from '" + src.name + "':\n");
            var terrain = src.terrain != null ? src.terrain : Terrain.activeTerrain;
            if (terrain == null) return "No terrain.";
            var t0 = System.DateTime.Now;
            ReadTerrain(terrain);
            PriorityFlood();
            bodies = new List<Body>(); seeds = new List<PathPt>(); fallRuns = new List<(int, List<PathPt>)>(); lakeLevels = new List<float>();
            rejected = new HashSet<int>(); lakeOf = new int[R * R]; for (int i = 0; i < lakeOf.Length; i++) lakeOf[i] = -1;

            // ---- run the water: a work list of river starts (from the source, then from every lake outlet)
            var work = new Queue<(int cell, float startW, string name)>();
            int sc = Cell(src.transform.position);
            float sw = Mathf.Max(H[sc], src.transform.position.y) + S.riverDepth * 0.5f;
            RunRiver(sc, sw, "Torrent", work, GuidePath(sc, src.guide));
            int guard = 0;
            while (work.Count > 0 && guard++ < 40)
            {
                var job = work.Dequeue();
                RunRiver(job.cell, job.startW, job.name, work, null);
            }
            if (src.rivers != null)
                foreach (var course in src.rivers)
                {
                    if (course == null || course.points == null || course.points.Length < 2) continue;
                    int c0 = Cell(course.points[0]);
                    float lw = NearLakeLevel(course.points[0]);
                    if (float.IsNaN(lw)) { log.AppendLine($"  ({course.name}: its first point is not near a lake, skipped)"); continue; }
                    RunRiver(c0, lw, course.name, work, GuidePath(c0, course.points));
                }
            log.AppendLine($"  simulated in {(System.DateTime.Now - t0).TotalSeconds:F1} s");
            foreach (var b in bodies)
                log.AppendLine(b.lake ? $"  {b.name}: lake level {b.level:F2} m, {b.pts} cells"
                                      : $"  {b.name}: {b.len:F0} m, {b.pts} points, falls {b.falls}, banks lower than water (capped) {b.capped}");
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
            foreach (var p in seeds) { int x = Mathf.RoundToInt((p.c % R) / sc), y = Mathf.RoundToInt((p.c / R) / sc); img.SetPixel(x, y, p.foam > 0.9f ? Color.red : Color.yellow); }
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

        // ---------------------------------------------------------------- rivers
        /// <summary>The source's guide line turned into a cell path along the lowest ground of the bed (thalweg), or null.</summary>
        static List<int> GuidePath(int start, Vector3[] g)
        {
            if (g == null || g.Length < 2) return null;
            var pts = new List<Vector3> { Pos(start, 0) }; foreach (var p in g) pts.Add(p);
            // samples every metre along the line, each snapped to the lowest cell across the bed
            var off = new List<float>(); var at = new List<Vector3>(); var side = new List<Vector2>();
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                Vector3 a = pts[i], b = pts[i + 1]; var d = new Vector2(b.x - a.x, b.z - a.z); float L = d.magnitude; if (L < 0.01f) continue; d /= L;
                var rt = new Vector2(d.y, -d.x);
                for (float s = 0; s < L; s += 1f)
                {
                    var p = Vector3.Lerp(a, b, s / L); float best = 0f, bh = float.MaxValue;
                    for (float o = -S.guideWidth * 0.5f; o <= S.guideWidth * 0.5f; o += cell * 0.5f)
                    { float h = HAt(p.x + rt.x * o, p.z + rt.y * o) + Mathf.Abs(o) * 0.02f; if (h < bh) { bh = h; best = o; } }
                    off.Add(best); at.Add(p); side.Add(rt);
                }
            }
            // smooth the offsets (no zig-zag), then rasterise into a connected cell path
            var path = new List<int>(); int last = -1;
            for (int i = 0; i < at.Count; i++)
            {
                float o = 0; int n = 0; for (int j = Mathf.Max(0, i - 4); j <= Mathf.Min(at.Count - 1, i + 4); j++) { o += off[j]; n++; } o /= n;
                if (i == 0) o = 0f;
                int c = Cell(new Vector3(at[i].x + side[i].x * o, 0, at[i].z + side[i].y * o));
                if (c == last) continue;
                if (last >= 0)
                {
                    int x0 = last % R, z0 = last / R, x1 = c % R, z1 = c / R;
                    int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(z1 - z0));
                    for (int k = 1; k < steps; k++) { int cc = Mathf.RoundToInt(Mathf.Lerp(z0, z1, k / (float)steps)) * R + Mathf.RoundToInt(Mathf.Lerp(x0, x1, k / (float)steps)); if (cc != path[path.Count - 1]) path.Add(cc); }
                }
                path.Add(c); last = c;
            }
            log.AppendLine($"  guide: {g.Length} points -> {path.Count} cells along the lowest ground of the bed");
            return path;
        }

        static void RunRiver(int start, float startW, string name, Queue<(int, float, string)> work, List<int> prefix)
        {
            // the path: (guided prefix, then) follow the receivers to the sea, stop in a lake (new or known)
            var path = new List<int>(); int c = start; int lakeHit = -1; bool newLake = false;
            var seen = new HashSet<int>();
            if (prefix != null && prefix.Count > 1) { bool lead = true; foreach (int pc in prefix) { if (lead && lakeOf[pc] >= 0) continue; lead = false; if (seen.Add(pc)) path.Add(pc); } if (path.Count > 0) c = rcv[path[path.Count - 1]]; }
            while (c >= 0 && seen.Add(c))
            {
                if (lakeOf[c] >= 0) { lakeHit = lakeOf[c]; break; }
                if (H[c] < S.seaLevel - 0.3f && F0[c] <= S.seaLevel + 0.01f) break;         // reached the sea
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
            if (path.Count < 2) { log.AppendLine($"  ({name}: too short, skipped)"); return; }

            var body = new Body { name = Unique(name) };
            int bodyId = bodies.Count; bodies.Add(body);
            int fallId = -1;
            int n = path.Count;
            var w = new float[n]; var bed = new float[n]; var dir = new Vector2[n];
            for (int k = 0; k < n; k++)
            {
                bed[k] = H[path[k]];
                Vector3 a = Pos(path[Mathf.Max(k - 3, 0)], 0), b = Pos(path[Mathf.Min(k + 3, n - 1)], 0);
                var d = new Vector2(b.x - a.x, b.z - a.z); dir[k] = d.sqrMagnitude > 1e-6f ? d.normalized : Vector2.up;
            }
            // surface: bed + depth, capped by the banks across the flow, never rising downstream
            float half = S.riverWidth * 0.5f;
            float endLevel = lakeHit >= 0 ? lakeLevels[lakeHit] : S.seaLevel;
            for (int k = 0; k < n; k++)
            {
                Vector3 p = Pos(path[k], 0); var rt = new Vector2(dir[k].y, -dir[k].x);
                float bankL = BankHeight(p, rt, half), bankR = BankHeight(p, -rt, half);
                float wk = bed[k] + S.riverDepth;
                float cap = Mathf.Min(bankL, bankR) - 0.05f;
                if (cap < wk) { wk = cap; body.capped++; }
                if (k == 0) wk = Mathf.Max(wk, Mathf.Min(startW, bed[k] + S.riverDepth));
                else wk = Mathf.Min(wk, w[k - 1]);
                wk = Mathf.Max(wk, bed[k] + 0.12f);
                wk = Mathf.Max(wk, endLevel);                      // a river never ends below the lake / sea it flows into
                w[k] = wk;
            }
            // the start of a lake outlet sits exactly at the lake level
            if (startW > -1e5f && name != "Torrent") w[0] = Mathf.Min(w[0], startW);
            float len = 0f;
            for (int k = 0; k < n; k++)
            {
                float step = k > 0 ? Vector3.Distance(Pos(path[k], 0), Pos(path[k - 1], 0)) : 0f; len += step;
                float drop = k > 0 ? (w[k - 1] - w[k]) / Mathf.Max(step, 0.01f) : 0f;
                var pt = new PathPt { c = path[k], w = w[k], body = bodyId, fade = 1f };
                float speed = Mathf.Clamp(0.6f + 4f * Mathf.Max(drop, 0f), 0.6f, 3.5f);
                pt.flow = dir[k] * speed;
                if (drop > S.fallSlope)
                {
                    if (fallId < 0) { fallId = bodies.Count; bodies.Add(new Body { name = Unique("Waterfall") }); }
                    pt.foam = 1f; pt.body = fallId; bodies[fallId].pts++; body.falls++;
                }
                // reaching the sea: fade out over the last half metre of height
                if (lakeHit < 0) pt.fade = Mathf.Clamp01((w[k] - S.seaLevel) / 0.5f);
                seeds.Add(pt); body.pts++;
            }
            // waterfall curtains: each run of fall points, with the lip point before it and the foot point after it
            for (int k = 0; k < n; k++)
            {
                if (seeds[seeds.Count - n + k].foam < 0.99f) continue;
                int a = k; while (k + 1 < n && seeds[seeds.Count - n + k + 1].foam > 0.99f) k++;
                var run = new List<PathPt>();
                for (int j = Mathf.Max(a - 1, 0); j <= Mathf.Min(k + 1, n - 1); j++) run.Add(seeds[seeds.Count - n + j]);
                if (run.Count >= 2) fallRuns.Add((fallId, run));
            }
            // plunge: white water for 6 m below each fall
            for (int k = 1; k < n; k++)
            {
                var pk = seeds[seeds.Count - n + k];
                if (pk.foam > 0.99f) continue;
                for (int j = k - 1; j >= 0 && j >= k - 6; j--)
                    if (seeds[seeds.Count - n + j].foam > 0.99f) { pk.foam = Mathf.Max(pk.foam, 1f - (k - j) / 6f); break; }
            }
            body.len = len;
            if (Verbose)
            {
                var sbv = new StringBuilder("    path:");
                for (int k = 0; k < n; k += Mathf.Max(1, n / 12)) { var pp = Pos(path[k], 0); sbv.Append($" ({pp.x:F0},{pp.z:F0} bed {bed[k]:F1} w {w[k]:F1} F0 {F0[path[k]]:F1})"); }
                var pe = Pos(path[n - 1], 0); int nx = rcv[path[n - 1]];
                sbv.Append($" END ({pe.x:F0},{pe.z:F0}) bed {bed[n - 1]:F1} next {(nx >= 0 ? H[nx].ToString("F1") : "border")} lakeHit {lakeHit}");
                log.AppendLine(sbv.ToString());
            }
            if (newLake) log.AppendLine($"  {name} fills lake #{lakeHit}");
        }

        /// <summary>Highest ground across the flow up to 'half' m away (the bank), sampled outward; the lowest of the outer samples.</summary>
        static float BankHeight(Vector3 p, Vector2 side, float half)
        {
            float best = float.MaxValue;
            for (float d = half * 0.7f; d <= half + 0.01f; d += half * 0.15f)
                best = Mathf.Min(best, Lakeish(p.x + side.x * d, p.z + side.y * d));
            return best;
        }
        // ground height, but a lake / the sea counts as a high bank (the river may open into it)
        static float Lakeish(float wx, float wz)
        {
            int x = Mathf.Clamp(Mathf.RoundToInt((wx - org.x) / cell), 0, R - 1), z = Mathf.Clamp(Mathf.RoundToInt((wz - org.z) / cell), 0, R - 1);
            int c = z * R + x;
            if (lakeOf[c] >= 0 || H[c] < S.seaLevel) return float.MaxValue;
            return H[c];
        }

        /// <summary>Level of the lake within 30 m of a point, NaN if none.</summary>
        static float NearLakeLevel(Vector3 p)
        {
            int c = Cell(p), cx = c % R, cz = c / R, r = Mathf.CeilToInt(30f / cell);
            for (int d = 0; d <= r; d++)
                for (int dz = -d; dz <= d; dz++) for (int dx = -d; dx <= d; dx++)
                {
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != d) continue;
                    int x = cx + dx, z = cz + dz; if (x < 0 || z < 0 || x >= R || z >= R) continue;
                    int l = lakeOf[z * R + x]; if (l >= 0) return lakeLevels[l];
                }
            return float.NaN;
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
            if (S.rivers != null && S.rivers.Length > 0) { log.AppendLine("    (rivers follow the WaterSource courses; free outlets not used)"); groups.Clear(); }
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
            // rivers: multi-source BFS from every path point (nearest point wins), flooding the channel up to its banks
            var q = new Queue<int>(); var src = new int[GN]; var dist = new int[GN];
            for (int i = 0; i < GN; i++) src[i] = -1;
            for (int s = 0; s < seeds.Count; s++)
            {
                var p = seeds[s]; int x = (p.c % R + st / 2) / st, z = (p.c / R + st / 2) / st; int gi = Mathf.Clamp(z, 0, G - 1) * G + Mathf.Clamp(x, 0, G - 1);
                if (owner[gi] >= 0 && bodies[owner[gi]].lake && wet[gi]) continue;    // inside a lake: the lake surface is there already
                if (src[gi] >= 0 && seeds[src[gi]].w >= p.w) continue;
                if (src[gi] < 0) q.Enqueue(gi);
                src[gi] = s; dist[gi] = 0;
            }
            int maxR = Mathf.CeilToInt(S.riverWidth * 0.5f / gs) + 1;
            while (q.Count > 0)
            {
                int gi = q.Dequeue(); var p = seeds[src[gi]];
                if (owner[gi] >= 0 && bodies[owner[gi]].lake) continue;
                // never more than the river depth over this vertex's own ground (a steep torrent: the vertex below a seed must
                // not inherit the seed's level and hang in the air)
                Wv[gi] = Mathf.Min(p.w, HV(gi) + S.riverDepth); owner[gi] = p.body; foam[gi] = p.foam; fade[gi] = p.fade; flow[gi] = p.flow;
                wet[gi] = HV(gi) < Wv[gi];
                // ground that falls away below the bed (the downhill side of a channel cut across a slope) is not flooded
                // (only sideways from the stream: straight downstream - a fall, a rapid - the ground is meant to drop)
                if (dist[gi] > 0 && HV(gi) < H[p.c] - 0.5f)
                {
                    Vector3 sp = Pos(p.c, 0), vp = new Vector3(org.x + (gi % G) * gs, 0f, org.z + (gi / G) * gs);
                    var off = new Vector2(vp.x - sp.x, vp.z - sp.z); var fd = p.flow.sqrMagnitude > 1e-6f ? p.flow.normalized : Vector2.zero;
                    float along = Vector2.Dot(off, fd), across = Mathf.Abs(off.x * fd.y - off.y * fd.x);
                    if (across > along) { wet[gi] = false; owner[gi] = -1; continue; }
                }
                if (!wet[gi] || dist[gi] >= maxR) continue;
                int gx = gi % G, gz = gi / G;
                for (int k = 0; k < 8; k++)
                {
                    int x = gx + DX[k], z = gz + DZ[k]; if (x < 0 || z < 0 || x >= G || z >= G) continue;
                    int m = z * G + x; if (src[m] >= 0) continue;
                    if (owner[m] >= 0 && bodies[owner[m]].lake) continue;
                    src[m] = src[gi]; dist[m] = dist[gi] + 1; q.Enqueue(m);
                }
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
                    if (!bodies[owner[gi]].lake) fade[gi] = 0f;        // the river fades out towards its sealed edge: a soft bank, not a 2 m saw-tooth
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
            // ---- waterfall curtains: a heightfield cannot hold a vertical sheet, so every fall gets its own ribbon down the rock face
            // (just in front of it, as wide as the stream, white water), the usual way games build falls
            int curtainTris = 0;
            foreach (var fr in fallRuns)
            {
                var mb = MB(fr.body); var run = fr.pts; float halfW = Mathf.Min(S.riverWidth * 0.3f, 3f);
                int baseV = mb.pos.Count;
                for (int k = 0; k < run.Count; k++)
                {
                    var pt = run[k]; Vector3 p = Pos(pt.c, 0f);
                    var fd = pt.flow.sqrMagnitude > 1e-6f ? pt.flow.normalized : Vector2.up; var rt = new Vector2(fd.y, -fd.x);
                    float y = Mathf.Max(pt.w, H[pt.c] + 0.25f);
                    // lift each point clear of the rock under it and of the rock just in front (the face)
                    for (float o = -halfW; o <= halfW; o += 1f) y = Mathf.Max(y, HAt(p.x + rt.x * o, p.z + rt.y * o) + 0.2f);
                    if (k == run.Count - 1) y = Mathf.Min(y, pt.w + 0.3f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        mb.pos.Add(new Vector3(p.x + rt.x * halfW * side + fd.x * 0.3f, y, p.z + rt.y * halfW * side + fd.y * 0.3f));
                        mb.col.Add(new Color(0.6f, 1f, 0f, 1f)); mb.uv.Add(fd * 3.5f); mb.nrm.Add(new Vector3(fd.x, 0.3f, fd.y).normalized);
                    }
                    if (k > 0) { int a = baseV + 2 * (k - 1); mb.tri.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 }); curtainTris += 2; }
                }
            }
            if (fallRuns.Count > 0) log.AppendLine($"  waterfall curtains: {fallRuns.Count}, {curtainTris} triangles");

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
            log.AppendLine($"  grid {G}x{G} at {gs:F2} m; water edge vertices {edgeVerts}, of them above the ground by > 15 cm: {floating}");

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
                if (m == null) { m = new Mesh { name = b.name }; AssetDatabase.CreateAsset(m, mp); } else m.Clear();
                m.indexFormat = mb.pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                m.SetVertices(mb.pos); m.SetColors(mb.col); m.SetUVs(0, mb.uv); m.SetNormals(mb.nrm); m.SetTriangles(mb.tri, 0);
                m.RecalculateBounds(); EditorUtility.SetDirty(m);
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
            string lp = OutDir + "/Island2_WaterLevels.bytes";
            File.WriteAllBytes(lp, bytes); AssetDatabase.ImportAsset(lp);
            SetupUnderwater(AssetDatabase.LoadAssetAtPath<TextAsset>(lp), G, gs);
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
