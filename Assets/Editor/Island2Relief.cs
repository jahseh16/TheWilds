using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Island 2 "Pines": the base relief sculpted by code from the design plan (NO trees, rocks, flowers or props are placed):
    /// sea + soft beach, a ~290 m mountain in the north with a zig-zag path and a spring cave, a raised central lake with a small
    /// island, three carved rivers (left winding, right around the hills, centre short ending in a waterfall), a hill chain on the
    /// right flank, soft trails, slope / height ground paint, two modular cave interiors (terrain holes) and the water ribbons.
    /// Everything is deterministic (fixed noise seeds): running Build() again gives the same island.
    /// </summary>
    public static class Island2Relief
    {
        const string DataPath = "Assets/Terrain/Island2_TerrainData.asset";
        const string GenDir = "Assets/Art/Generated/Island2";
        const string PrefabDir = "Assets/Prefabs/Island2";
        const int N = 1025;
        const float Size = 1100f, Hgt = 320f, Y0 = -20f;
        const float Cell = Size / (N - 1);
        const float LakeY = 30f;
        static readonly Vector2 LakeC = new Vector2(550f, 450f);
        const float LakeA = 190f, LakeB = 112f;
        static readonly Vector2 MtnC = new Vector2(500f, 790f);
        const float MtnRx = 330f, MtnRz = 280f, PeakY = 292f;

        // working arrays, [z, x] like TerrainData.SetHeights
        static float[,] H, B, U, WaterDist, PathDist, TrailDist, Cover;

        // ------------------------------------------------------------------ noise helpers
        static float Fbm(float x, float z, int oct, float freq, float seed)
        {
            float a = 1f, s = 0f, n = 0f;
            for (int i = 0; i < oct; i++)
            {
                s += a * Mathf.PerlinNoise(x * freq + seed + i * 17.3f + 500f, z * freq + seed * 1.7f + i * 9.1f + 500f);
                n += a; a *= 0.5f; freq *= 2.03f;
            }
            return s / n;
        }
        static float Ridge(float x, float z, int oct, float freq, float seed)
        {
            float a = 1f, s = 0f, n = 0f;
            for (int i = 0; i < oct; i++)
            {
                float p = Mathf.PerlinNoise(x * freq + seed + i * 13.7f + 500f, z * freq + seed * 1.3f + i * 7.9f + 500f);
                s += a * (1f - Mathf.Abs(2f * p - 1f)); n += a; a *= 0.5f; freq *= 2.1f;
            }
            return s / n;
        }
        static float SS(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        static float Hs(float[,] a, float x, float z)
        {
            float fx = Mathf.Clamp(x / Cell, 0, N - 1.001f), fz = Mathf.Clamp(z / Cell, 0, N - 1.001f);
            int ix = (int)fx, iz = (int)fz; float tx = fx - ix, tz = fz - iz;
            return Mathf.Lerp(Mathf.Lerp(a[iz, ix], a[iz, ix + 1], tx), Mathf.Lerp(a[iz + 1, ix], a[iz + 1, ix + 1], tx), tz);
        }

        // ------------------------------------------------------------------ base land
        static float CoastU(float x, float z)
        {
            float dx = x - 550f, dz = z - 550f;
            float m = Mathf.Pow(Mathf.Pow(Mathf.Abs(dx), 4f) + Mathf.Pow(Mathf.Abs(dz), 4f), 0.25f);
            float a = Mathf.Atan2(dz, dx);
            float R = 440f + 76f * (Fbm(x, z, 3, 0.0045f, 11f) - 0.5f) + 16f * Mathf.Sin(3f * a + 0.7f);
            return R - m;
        }

        static float LandBase(float x, float z, float u)
        {
            if (u < 0f)
            {
                float n = -u;
                return Mathf.Max(-(n < 40f ? n * 0.11f : 4.4f + (n - 40f) * 0.05f), -14f);
            }
            float P = 33.6f + 15f * Mathf.Clamp01((Fbm(x, z, 4, 0.005f, 3f) - 0.38f) * 2.2f);
            float h = 2.2f * SS(0f, 50f, u) + (P - 2.2f) * SS(50f, 270f, u);
            h += (Fbm(x, z, 3, 0.02f, 5f) - 0.5f) * 1.6f * SS(20f, 100f, u);
            return h;
        }

        static readonly Vector4[] Hills = // x, z, radius, height
        {
            new Vector4(850, 540, 120, 70), new Vector4(910, 430, 100, 56), new Vector4(845, 330, 85, 44), new Vector4(880, 650, 90, 46),
        };

        static float LakeRho(float x, float z)
        {
            float dx = (x - LakeC.x) / LakeA, dz = (z - LakeC.y) / LakeB, th = Mathf.Atan2(dz, dx);
            return Mathf.Sqrt(dx * dx + dz * dz) / (1f + 0.09f * Mathf.Sin(3f * th + 1f) + 0.06f * Mathf.Sin(5f * th + 0.3f));
        }

        // ------------------------------------------------------------------ polylines
        static List<Vector2> Spline(Vector2[] w, float step)
        {
            var dense = new List<Vector2>();
            for (int i = 0; i < w.Length - 1; i++)
            {
                Vector2 p0 = w[Mathf.Max(i - 1, 0)], p1 = w[i], p2 = w[i + 1], p3 = w[Mathf.Min(i + 2, w.Length - 1)];
                for (int k = 0; k < 40; k++)
                {
                    float t = k / 40f, t2 = t * t, t3 = t2 * t;
                    dense.Add(0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
                }
            }
            dense.Add(w[w.Length - 1]);
            return Resample(dense, step);
        }

        static List<Vector2> Resample(List<Vector2> pts, float step)
        {
            var o = new List<Vector2> { pts[0] };
            float acc = 0f; Vector2 last = pts[0];
            for (int i = 1; i < pts.Count; i++)
            {
                Vector2 cur = pts[i];
                float seg = Vector2.Distance(last, cur);
                while (acc + seg >= step)
                {
                    float t = (step - acc) / seg;
                    last = Vector2.Lerp(last, cur, t); o.Add(last);
                    seg = Vector2.Distance(last, cur); acc = 0f;
                }
                acc += seg; last = cur;
            }
            return o;
        }

        /// <summary>Per cell: distance to the polyline (m) and the fractional sample index of the closest point.</summary>
        static void Stamp(List<Vector2> pts, float reach, out float[,] dist, out float[,] idx)
        {
            dist = new float[N, N]; idx = new float[N, N];
            for (int i = 0; i < N; i++) for (int j = 0; j < N; j++) dist[i, j] = 1e9f;
            for (int k = 0; k < pts.Count - 1; k++)
            {
                Vector2 a = pts[k], b = pts[k + 1], ab = b - a; float l2 = Mathf.Max(ab.sqrMagnitude, 1e-6f);
                int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - reach) / Cell)), x1 = Mathf.Min(N - 1, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + reach) / Cell));
                int z0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.y, b.y) - reach) / Cell)), z1 = Mathf.Min(N - 1, Mathf.CeilToInt((Mathf.Max(a.y, b.y) + reach) / Cell));
                for (int i = z0; i <= z1; i++)
                    for (int j = x0; j <= x1; j++)
                    {
                        Vector2 p = new Vector2(j * Cell, i * Cell);
                        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2);
                        float d = Vector2.Distance(p, a + ab * t);
                        if (d < dist[i, j]) { dist[i, j] = d; idx[i, j] = k + t; }
                    }
            }
        }

        static float Lerp(float[] a, float f) { int i = Mathf.Clamp((int)f, 0, a.Length - 2); return Mathf.Lerp(a[i], a[i + 1], Mathf.Clamp01(f - i)); }

        // ------------------------------------------------------------------ rivers
        class Ribbon
        {
            public string name; public List<Vector2> p; public float[] S, W; public float slope = 0.55f, depth = 1.8f;
            public float Length => (p.Count - 1) * Step;
        }
        const float Step = 1.5f;

        /// <summary>Water-surface profile: never above the cap (land - margin), never rising downstream, never dropping faster than gmax
        /// (so the river starts descending upstream of an obstacle instead of leaving a step), except where gmax is large (a fall).</summary>
        static float[] SolveS(float[] raw, float[] cap, float[] gmax)
        {
            int n = raw.Length; var s = new float[n];
            s[0] = Mathf.Min(raw[0], cap[0]);
            for (int i = 1; i < n; i++) s[i] = Mathf.Min(Mathf.Min(raw[i], cap[i]), s[i - 1]);
            for (int i = n - 1; i > 0; i--) s[i - 1] = Mathf.Min(s[i - 1], s[i] + gmax[i - 1] * Step);
            return s;
        }

        static Ribbon MakeRiver(string name, Vector2[] way, float baseW, float slope, System.Func<float, float> width = null)
        {
            var r = new Ribbon { name = name, p = Spline(way, Step), slope = slope };
            int n = r.p.Count; var raw = new float[n]; var cap = new float[n]; var g = new float[n];
            for (int i = 0; i < n; i++) { raw[i] = LakeY - 0.2f - 0.012f * i * Step; cap[i] = Hs(B, r.p[i].x, r.p[i].y) - 0.7f; g[i] = 0.10f; }
            r.S = SolveS(raw, cap, g);
            r.W = new float[n];
            for (int i = 0; i < n; i++) r.W[i] = width != null ? width(i * Step) : baseW;
            return r;
        }

        static void Carve(Ribbon r, float reach)
        {
            Stamp(r.p, reach, out var dist, out var idx);
            for (int i = 0; i < N; i++)
                for (int j = 0; j < N; j++)
                {
                    float d = dist[i, j]; if (d > reach) continue;
                    float f = idx[i, j]; float S = Lerp(r.S, f), W = Lerp(r.W, f), half = W * 0.5f;
                    float bed = S - r.depth, hn;
                    if (d <= half) hn = bed + (r.depth + 0.25f) * SS(0.35f, 1f, d / half);
                    else hn = S + 0.25f + (d - half) * r.slope;
                    if (hn < H[i, j]) H[i, j] = hn;
                    WaterDist[i, j] = Mathf.Min(WaterDist[i, j], d - half);
                }
        }

        // ------------------------------------------------------------------ build
        public static string Build()
        {
            var log = new StringBuilder("Island 2 relief:\n");
            var td = AssetDatabase.LoadAssetAtPath<TerrainData>(DataPath);
            if (td == null || td.heightmapResolution != N) return "TerrainData not found / wrong resolution";

            H = new float[N, N]; B = null; U = new float[N, N]; Cover = new float[N, N];
            WaterDist = new float[N, N]; PathDist = new float[N, N]; TrailDist = new float[N, N];
            for (int i = 0; i < N; i++) for (int j = 0; j < N; j++) { WaterDist[i, j] = PathDist[i, j] = TrailDist[i, j] = 1e9f; }

            // 1. sea floor, beach, plateau, hills
            for (int i = 0; i < N; i++)
                for (int j = 0; j < N; j++)
                {
                    float x = j * Cell, z = i * Cell, u = CoastU(x, z); U[i, j] = u;
                    float h = LandBase(x, z, u);
                    float mask = SS(30f, 120f, u);
                    foreach (var hl in Hills)
                    {
                        float d = Vector2.Distance(new Vector2(x, z), new Vector2(hl.x, hl.y)) / hl.z;
                        if (d > 2.6f) continue;
                        float rid = Ridge(x, z, 4, 0.012f, 7f);
                        h += hl.w * Mathf.Exp(-d * d * 1.7f) * (0.70f + 0.55f * rid) * mask;
                    }
                    H[i, j] = h;
                }

            // 2. the mountain (separate layer, scaled so the summit lands on PeakY)
            var M = new float[N, N]; float maxM = 0f;
            for (int i = 0; i < N; i++)
                for (int j = 0; j < N; j++)
                {
                    float x = j * Cell, z = i * Cell;
                    float wx = x + 55f * (Fbm(x, z, 2, 0.004f, 31f) - 0.5f), wz = z + 55f * (Fbm(x, z, 2, 0.004f, 47f) - 0.5f);
                    float dx = (wx - MtnC.x) / MtnRx, dz = (wz - MtnC.y) / MtnRz, r = Mathf.Sqrt(dx * dx + dz * dz);
                    if (r >= 1f) continue;
                    float u2 = 1f - r, f = Mathf.Pow(u2, 1.95f);
                    float rid = Ridge(x, z, 5, 0.0038f, 21f);
                    float m = f * (0.50f + 0.95f * rid * (1f - 0.35f * f)) + 0.05f * (Fbm(x, z, 3, 0.02f, 9f) - 0.5f) * f;
                    m *= SS(-20f, 80f, U[i, j]);
                    M[i, j] = m; if (m > maxM) maxM = m;
                }
            float k = (PeakY - 37f) / maxM;
            for (int i = 0; i < N; i++) for (int j = 0; j < N; j++) H[i, j] += M[i, j] * k;
            B = (float[,])H.Clone();
            log.AppendLine($"  mountain raw max {maxM:F3}, scale {k:F1}");

            // 3. zig-zag path up the mountain
            var path = BuildPath(log);

            // 4. lake bowl + island
            for (int i = 0; i < N; i++)
                for (int j = 0; j < N; j++)
                {
                    float x = j * Cell, z = i * Cell, rho = LakeRho(x, z);
                    if (rho > 2.2f) continue;
                    float hn = rho <= 1f ? 22f + 9.5f * Mathf.Pow(rho, 2.2f) : 31.5f + (rho - 1f) * 150f * 0.2f;
                    float wb = rho <= 1f ? 1f : 1f - SS(1.25f, 2.1f, rho);
                    if (hn < H[i, j]) H[i, j] -= (H[i, j] - hn) * wb;
                    float d = Vector2.Distance(new Vector2(x, z), new Vector2(545f, 462f));
                    if (d < 46f) { float ih = 29.2f + 7f * (1f - SS(0f, 1f, d / 42f)); if (ih > H[i, j]) H[i, j] = ih; }
                }

            // 5. rivers: left (long, winding), right (around the hills), centre (short, ends in the waterfall)
            var left = MakeRiver("River_Left", new[]
            {
                new Vector2(430, 450), new Vector2(360, 470), new Vector2(295, 535), new Vector2(235, 572), new Vector2(188, 520), new Vector2(195, 450),
                new Vector2(250, 395), new Vector2(282, 330), new Vector2(242, 270), new Vector2(190, 232), new Vector2(190, 180), new Vector2(250, 148),
                new Vector2(292, 115), new Vector2(300, 60),
            }, 9f, 0.55f, s => 9f + 1.5f * Mathf.Sin(s * 0.03f));
            var right = MakeRiver("River_Right", new[]
            {
                new Vector2(670, 460), new Vector2(745, 455), new Vector2(765, 390), new Vector2(738, 330), new Vector2(742, 265), new Vector2(792, 215),
                new Vector2(862, 187), new Vector2(935, 173), new Vector2(1000, 168), new Vector2(1050, 165),
            }, 9f, 0.55f, s => 9.5f + 1.5f * Mathf.Sin(s * 0.025f + 1f));
            // centre: lake -> lip (z 292) -> 11 m fall -> pool -> sea
            var centre = BuildCentre(log, out int iLip, out int iFoot);

            foreach (var r in new[] { left, right, centre }) Carve(r, r.slope > 0.8f ? 70f : 45f);
            // pool: a basin under the fall
            log.AppendLine($"  rivers: left {left.Length:F0} m, right {right.Length:F0} m, centre {centre.Length:F0} m (lip {iLip * Step:F0} m, foot {iFoot * Step:F0} m)");

            // 6. spring cave platform + torrent
            var cave1 = SpringCave(path, log, out var torrent);
            if (torrent != null) Carve(torrent, 18f);

            // 7. trails: soft dents (paint later)
            var trails = new[]
            {
                Spline(new[] { new Vector2(480, 140), new Vector2(470, 215), new Vector2(430, 290), new Vector2(392, 360), new Vector2(380, 420), new Vector2(395, 480) }, 2f),
                Spline(new[] { new Vector2(760, 295), new Vector2(805, 365), new Vector2(852, 432), new Vector2(868, 520), new Vector2(884, 600) }, 2f),
                Spline(new[] { new Vector2(560, 560), new Vector2(580, 560), new Vector2(650, 575), new Vector2(715, 565) }, 2f),
            };
            foreach (var tp in trails)
            {
                Stamp(tp, 5f, out var dist, out _);
                for (int i = 0; i < N; i++) for (int j = 0; j < N; j++)
                    {
                        float d = dist[i, j]; if (d > 5f) continue;
                        TrailDist[i, j] = Mathf.Min(TrailDist[i, j], d);
                        if (H[i, j] > 3f) H[i, j] -= 0.32f * (1f - SS(0.7f, 2.0f, d));
                    }
            }

            // 8. cave 2 (hills) platform
            var cave2 = HillCave(log);

            // 8b. rock cover over each tunnel (no part of the shell may stand outside the ground), then the holes
            FitCave(cave1, log); FitCave(cave2, log);
            RaiseCover(cave1); RaiseCover(cave2);

            // 9. holes (before heights are written: just arrays)
            var holes = new bool[1024, 1024];
            for (int i = 0; i < 1024; i++) for (int j = 0; j < 1024; j++) holes[i, j] = true;
            int h1 = CutHoles(holes, cave1), h2 = CutHoles(holes, cave2);
            log.AppendLine($"  holes: spring cave {h1} cells, hills cave {h2} cells");

            // 10. write heights
            var hn2 = new float[N, N]; float mn = 1e9f, mx = -1e9f;
            for (int i = 0; i < N; i++) for (int j = 0; j < N; j++)
                {
                    float y = H[i, j]; if (y < mn) mn = y; if (y > mx) mx = y;
                    hn2[i, j] = Mathf.Clamp((y - Y0) / Hgt, 0.0005f, 0.9995f);
                }
            td.SetHeights(0, 0, hn2);
            td.SetHoles(0, 0, holes);
            td.SetTreeInstances(new TreeInstance[0], true);
            log.AppendLine($"  heights: min {mn:F1} m, max {mx:F1} m, hash {Hash(hn2)}");

            // 11. paint
            Paint(td);

            EditorUtility.SetDirty(td);
            AssetDatabase.SaveAssets();
            log.AppendLine("  heightmap, holes and paint written");

            SessionState.SetString("Island2.Ribbons", "x");
            _left = left; _right = right; _centre = centre; _iLip = iLip; _iFoot = iFoot; _torrent = torrent; _cave1 = cave1; _cave2 = cave2;
            return log.ToString();
        }

        static Ribbon _left, _right, _centre, _torrent, _torrentIn; static int _iLip, _iFoot; static CaveSpec _cave1, _cave2;

        static string Hash(float[,] a)
        {
            double s = 0; for (int i = 0; i < N; i += 7) for (int j = 0; j < N; j += 5) s += a[i, j] * (1 + (i * 31 + j) % 17);
            return s.ToString("F4");
        }

        // ------------------------------------------------------------------ centre river with the fall
        static Ribbon BuildCentre(StringBuilder log, out int iLip, out int iFoot)
        {
            var way = new[] { new Vector2(550, 375), new Vector2(550, 335), new Vector2(551, 300), new Vector2(552, 288), new Vector2(552, 252), new Vector2(549, 200), new Vector2(556, 150), new Vector2(550, 105), new Vector2(550, 55) };
            var r = new Ribbon { name = "River_Centre", p = Spline(way, Step), slope = 0.95f };
            int n = r.p.Count;
            iLip = 0; for (int i = 0; i < n; i++) if (r.p[i].y <= 293f) { iLip = i; break; }
            iFoot = iLip + 8;                                      // 8 x 1.5 m: the fall is ~12 m long
            var raw = new float[n]; var cap = new float[n]; var g = new float[n]; r.W = new float[n];
            for (int i = 0; i < n; i++)
            {
                float fall = SS(iLip, iFoot, i);
                raw[i] = Mathf.Lerp(29.7f, 6.6f, fall);
                cap[i] = Hs(B, r.p[i].x, r.p[i].y) - 0.7f;
                g[i] = (i >= iLip - 1 && i <= iFoot) ? 99f : 0.10f;
                float sf = (i - iFoot) * Step;
                r.W[i] = i < iLip ? 8f : (i <= iFoot ? 9f : 10f + 15f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(sf / 45f)));
            }
            cap[0] = 99f;
            for (int i = 0; i < n; i++) if (i < iLip) cap[i] = 99f;   // the lake outlet: the lip is cut from the plateau
            r.S = SolveS(raw, cap, g);
            return r;
        }

        // ------------------------------------------------------------------ zig-zag path
        static List<Vector2> BuildPath(StringBuilder log)
        {
            var dense = new List<Vector2>();
            const int K = 8000; const float legs = 3.5f;
            for (int k = 0; k <= K; k++)
            {
                float t = k / (float)K;
                float r = Mathf.Lerp(0.93f, 0.08f, Mathf.Pow(t, 0.9f));
                // triangle wave of the bearing: switchbacks across the south face, the legs get shorter towards the top
                float tri = (2f / Mathf.PI) * Mathf.Asin(Mathf.Sin(t * Mathf.PI * 2f * legs - Mathf.PI * 0.5f));
                float th = (-78f + 62f * tri * Mathf.Lerp(1f, 0.75f, t)) * Mathf.Deg2Rad;
                dense.Add(new Vector2(MtnC.x + Mathf.Cos(th) * MtnRx * r, MtnC.y + Mathf.Sin(th) * MtnRz * r));
            }
            for (int pass = 0; pass < 2; pass++)
            {
                var c = new List<Vector2>(dense);
                for (int i = 0; i < dense.Count; i++) { Vector2 sum = Vector2.zero; int cnt = 0; for (int d = -60; d <= 60; d++) { int q = i + d; if (q < 0 || q >= dense.Count) continue; sum += c[q]; cnt++; } dense[i] = sum / cnt; }
            }
            var pts = Resample(dense, 2f);
            int n = pts.Count; var hp = new float[n];
            for (int i = 0; i < n; i++) hp[i] = Hs(B, pts[i].x, pts[i].y);
            for (int pass = 0; pass < 3; pass++)
            {
                var c = (float[])hp.Clone();
                for (int i = 0; i < n; i++) { float s = 0; int cnt = 0; for (int d = -12; d <= 12; d++) { int q = i + d; if (q < 0 || q >= n) continue; s += c[q]; cnt++; } hp[i] = s / cnt; }
            }
            for (int i = 1; i < n; i++) hp[i] = Mathf.Clamp(hp[i], hp[i - 1], hp[i - 1] + 0.54f);   // never descends, max 27 % grade
            Stamp(pts, 11f, out var dist, out var idx);
            for (int i = 0; i < N; i++)
                for (int j = 0; j < N; j++)
                {
                    float d = dist[i, j]; if (d > 11f) continue;
                    PathDist[i, j] = d;
                    float target = Lerp(hp, idx[i, j]);
                    float w = 1f - SS(2.3f, 9.5f, d);
                    H[i, j] = Mathf.Lerp(H[i, j], target, w);
                }
            _path = pts; _pathDist = dist;
            log.AppendLine($"  path: {pts.Count * 2f:F0} m long, {hp[0]:F0} -> {hp[n - 1]:F0} m");
            return pts;
        }
        static List<Vector2> _path; static float[,] _pathDist;

        // ------------------------------------------------------------------ caves
        class CaveSpec { public string name; public Vector2 mouth; public Vector2 fwd; public float floorY; public float length, width, height, chamber, bend; public int seed; public Rect hole; }

        static Vector2 Grad(float[,] a, Vector2 p, float e)
        {
            return new Vector2(Hs(a, p.x + e, p.y) - Hs(a, p.x - e, p.y), Hs(a, p.x, p.y + e) - Hs(a, p.x, p.y - e)) / (2f * e);
        }

        static CaveSpec SpringCave(List<Vector2> path, StringBuilder log, out Ribbon torrent)
        {
            torrent = null;
            Vector2 p0 = Vector2.zero; bool found = false;
            for (float deg = -125f; deg <= -20f && !found; deg += 2f)
            {
                float th = deg * Mathf.Deg2Rad; Vector2 dir = new Vector2(Mathf.Cos(th) * MtnRx, Mathf.Sin(th) * MtnRz);
                for (float r = 0.97f; r > 0.2f; r -= 0.004f)
                {
                    Vector2 p = MtnC + dir * r;
                    if (Hs(B, p.x, p.y) >= 150f)
                    {
                        // keep 18 m away from the path and from the torrent corridor of nothing else
                        float dp = Mathf.Min(1e9f, DistToPath(p));
                        if (dp > 18f) { p0 = p; found = true; }
                        break;
                    }
                }
            }
            if (!found) { log.AppendLine("  WARNING: no spring-cave site found"); return null; }
            Vector2 g = Grad(B, p0, 5f); Vector2 f = g.normalized;            // uphill = into the mountain
            float floorY = Hs(H, p0.x, p0.y);
            // platform in front of the mouth (cut into the slope, fill below)
            Vector2 c = p0 - f * 1.5f;
            for (int i = 0; i < N; i++)
                for (int j = 0; j < N; j++)
                {
                    float d = Vector2.Distance(new Vector2(j * Cell, i * Cell), c); if (d > 9f) continue;
                    H[i, j] = Mathf.Lerp(H[i, j], floorY, 1f - SS(4.2f, 9f, d));
                }
            // torrent: steepest descent from the platform to the lake
            var pts = new List<Vector2>(); Vector2 pos = p0, dirv = -f;   // the water leaves from the mouth itself
            for (int s = 0; s < 900; s++)
            {
                pts.Add(pos);
                if (LakeRho(pos.x, pos.y) < 1.0f) break;
                Vector2 gd = -Grad(H, pos, 4f); if (gd.sqrMagnitude < 1e-6f) gd = dirv;
                dirv = (dirv * 0.75f + gd.normalized * 0.25f).normalized;
                pos += dirv * 2f;
            }
            var res = Resample(pts, Step);
            // keep it clear of the path crossing: it just cuts through the bench
            int n = res.Count; var S = new float[n]; var hs = new float[n];
            for (int i = 0; i < n; i++) hs[i] = Hs(H, res[i].x, res[i].y);
            for (int pass = 0; pass < 2; pass++)
            {
                var cc = (float[])hs.Clone();
                for (int i = 0; i < n; i++) { float sum = 0; int cnt = 0; for (int d = -4; d <= 4; d++) { int q = i + d; if (q < 0 || q >= n) continue; sum += cc[q]; cnt++; } hs[i] = sum / cnt; }
            }
            S[0] = floorY + 0.02f;
            for (int i = 1; i < n; i++) S[i] = Mathf.Min(S[i - 1] - 0.02f, hs[i] - 0.3f);
            float lastS = S[n - 1];
            torrent = new Ribbon { name = "Torrent", p = res, S = S, W = new float[n], slope = 1.1f, depth = 1.2f };
            for (int i = 0; i < n; i++) torrent.W[i] = 4.6f;
            log.AppendLine($"  spring cave at ({p0.x:F0},{p0.y:F0}) y={floorY:F0}, torrent {torrent.Length:F0} m, {S[0]:F0} -> {lastS:F0} m");
            return new CaveSpec { name = "I2_Cave_Spring", mouth = p0, fwd = f, floorY = floorY, length = 24f, width = 6.6f, height = 4.4f, chamber = 11f, bend = 2.5f, seed = 4 };
        }

        static float DistToPath(Vector2 p)
        {
            float best = 1e9f;
            foreach (var q in _path) { float d = Vector2.Distance(p, q); if (d < best) best = d; }
            return best;
        }

        static CaveSpec HillCave(StringBuilder log)
        {
            var hc = new Vector2(850, 540);
            Vector2 p0 = Vector2.zero; bool found = false;
            for (float deg = 160f; deg < 260f && !found; deg += 4f)
            {
                float th = deg * Mathf.Deg2Rad; Vector2 dir = new Vector2(Mathf.Cos(th), Mathf.Sin(th));
                for (float r = 0f; r < 200f; r += 1f)
                {
                    Vector2 p = hc + dir * r;
                    if (Hs(H, p.x, p.y) < 60f)
                    {
                        if (WaterDistAt(p) > 25f && TrailAt(p) > 8f) { p0 = p; found = true; }
                        break;
                    }
                }
            }
            if (!found) { log.AppendLine("  WARNING: no hills-cave site found"); return null; }
            Vector2 f = Grad(H, p0, 5f).normalized;
            float floorY = Hs(H, p0.x, p0.y);
            Vector2 c = p0 - f * 1.5f;
            for (int i = 0; i < N; i++)
                for (int j = 0; j < N; j++)
                {
                    float d = Vector2.Distance(new Vector2(j * Cell, i * Cell), c); if (d > 9f) continue;
                    H[i, j] = Mathf.Lerp(H[i, j], floorY, 1f - SS(4.2f, 9f, d));
                }
            log.AppendLine($"  hills cave at ({p0.x:F0},{p0.y:F0}) y={floorY:F0}");
            return new CaveSpec { name = "I2_Cave_Hills", mouth = p0, fwd = f, floorY = floorY, length = 36f, width = 5.6f, height = 4.0f, chamber = 13f, bend = 6f, seed = 9 };
        }
        static float WaterDistAt(Vector2 p) => WaterDist[Mathf.Clamp(Mathf.RoundToInt(p.y / Cell), 0, N - 1), Mathf.Clamp(Mathf.RoundToInt(p.x / Cell), 0, N - 1)];
        static float TrailAt(Vector2 p) => TrailDist[Mathf.Clamp(Mathf.RoundToInt(p.y / Cell), 0, N - 1), Mathf.Clamp(Mathf.RoundToInt(p.x / Cell), 0, N - 1)];

        /// <summary>Open the terrain where the cave mouth is: cells inside the tunnel footprint whose surface is below the ceiling.</summary>
        static int CutHoles(bool[,] holes, CaveSpec c)
        {
            if (c == null) return 0;
            int cnt = 0; Vector2 right = new Vector2(c.fwd.y, -c.fwd.x);
            float hc = 1024f / Size;
            for (int i = 0; i < 1024; i++)
                for (int j = 0; j < 1024; j++)
                {
                    Vector2 p = new Vector2((j + 0.5f) / hc, (i + 0.5f) / hc) - c.mouth;
                    float along = Vector2.Dot(p, c.fwd), lat = Vector2.Dot(p, right);
                    if (along < 0.3f || along > 4.8f) continue;
                    // the whole opening under the rock frame goes (the ramp of the cover mound would show through as slivers); the frame hides the edge
                    if (Mathf.Abs(lat - CaveCx(c, along)) > RingAt(c, along).w * 0.5f + 0.2f) continue;
                    holes[i, j] = false; cnt++;
                }
            return cnt;
        }

        // ------------------------------------------------------------------ paint
        static void Paint(TerrainData td)
        {
            const int R = 1024; var a = new float[R, R, 4];
            for (int i = 0; i < R; i++)
                for (int j = 0; j < R; j++)
                {
                    int hi = Mathf.Min(i, N - 2), hj = Mathf.Min(j, N - 2);
                    float x = (j + 0.5f) / R * Size, z = (i + 0.5f) / R * Size;
                    float h = H[hi, hj];
                    float gx = (H[hi, hj + 1] - H[hi, Mathf.Max(hj - 1, 0)]) / (2f * Cell), gz = (H[hi + 1, hj] - H[Mathf.Max(hi - 1, 0), hj]) / (2f * Cell);
                    float slope = Mathf.Atan(Mathf.Sqrt(gx * gx + gz * gz)) * Mathf.Rad2Deg;
                    float grass = 1f, dirt = 0f, sand = 0f, rock = 0f;
                    // dirt: pine-needle patches and the mountain foot
                    float n = Fbm(x, z, 3, 0.011f, 61f);
                    float mr = Mathf.Sqrt(Mathf.Pow((x - MtnC.x) / MtnRx, 2f) + Mathf.Pow((z - MtnC.y) / MtnRz, 2f));
                    float dirtW = Mathf.Max(SS(0.54f, 0.70f, n) * 0.85f, 0.55f * SS(1.02f, 0.80f, mr) * SS(0.25f, 0.55f, n + 0.2f));
                    // rock: steep faces and the summit
                    float rockW = Mathf.Max(SS(28f, 40f, slope), 0.55f * SS(150f, 230f, h));
                    rockW = Mathf.Max(rockW, 0.95f * Cover[hi, hj]);              // the mound over a cave is bare rock
                    if (h > 215f) rockW = Mathf.Max(rockW, SS(215f, 250f, h) * 0.9f);
                    // sand: beach, lake shore, river banks
                    float sandW = 1f - SS(2.4f, 5.0f, h);
                    float rho = LakeRho(x, z);
                    if (rho < 1.15f) sandW = Mathf.Max(sandW, (1f - SS(0.6f, 1.8f, h - LakeY)) * (1f - SS(1.04f, 1.15f, rho)));
                    float wd = WaterDist[hi, hj];
                    if (wd < 3.5f) sandW = Mathf.Max(sandW, 0.9f * (1f - SS(0.5f, 3.5f, wd)));
                    // under the fall and in the torrent the bed is rock
                    float rockBed = wd < 2f && slope > 18f ? 0.8f : 0f;
                    rockW = Mathf.Max(rockW, rockBed);
                    float pathW = 1f - SS(2.4f, 4.4f, PathDist[hi, hj]);
                    float trailW = (1f - SS(1.0f, 2.2f, TrailDist[hi, hj])) * 0.9f;
                    // compose
                    float wG = 1f, wD = 0f, wS = 0f, wR = 0f;
                    wD = dirtW; wG = 1f - wD;
                    wR = rockW; wD *= 1f - wR; wG *= 1f - wR;
                    wS = sandW; wD *= 1f - wS; wG *= 1f - wS; wR *= 1f - wS;
                    float pt = Mathf.Max(pathW, trailW) * (1f - wS);
                    wD = Mathf.Lerp(wD, 1f, pt); wG *= 1f - pt; wR *= 1f - pt; wS *= 1f - pt;
                    float tot = wG + wD + wS + wR; if (tot < 1e-4f) { wG = 1; tot = 1; }
                    grass = wG / tot; dirt = wD / tot; sand = wS / tot; rock = wR / tot;
                    a[i, j, 0] = grass; a[i, j, 1] = dirt; a[i, j, 2] = sand; a[i, j, 3] = rock;
                }
            td.SetAlphamaps(0, 0, a);
        }

        // ================================================================== scene objects (water, caves)
        static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            Folder(parent); AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // The Forest-style water palette (#1A4B5C near the shore -> #0B2536 deep). NOTE: the river / torrent / waterfall ribbon meshes were post-processed in
        // place (widened so the banks bury the edges, hovering ends trimmed and faded, UV2 = inset / fade distances); re-running Scene() regenerates them plain.
        static readonly Color ForestShallow = new Color(0.102f, 0.294f, 0.361f), ForestDeep = new Color(0.043f, 0.145f, 0.212f);

        static Material WaterMat(string path, Material from, System.Action<Material> tweak)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(from); AssetDatabase.CreateAsset(m, path); }
            m.shader = from.shader; m.CopyPropertiesFromMaterial(from);
            tweak(m);
            m.renderQueue = (int)RenderQueue.Transparent - 10;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Mesh RibbonMesh(string name, Ribbon r, int i0, int i1)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var uv1 = new List<Vector2>(); var nrm = new List<Vector3>(); var tri = new List<int>();
            float total = r.Length;
            for (int i = i0; i <= i1; i++)
            {
                Vector2 pr = r.p[Mathf.Max(i - 1, 0)], nx = r.p[Mathf.Min(i + 1, r.p.Count - 1)];
                Vector2 t = (nx - pr).normalized; Vector2 rt = new Vector2(t.y, -t.x);
                float half = r.W[i] * 0.5f * 0.99f, y = r.S[i];
                Vector2 c = r.p[i];
                v.Add(new Vector3(c.x - rt.x * half, y, c.y - rt.y * half)); v.Add(new Vector3(c.x + rt.x * half, y, c.y + rt.y * half));
                float vv = i * Step / total;
                uv.Add(new Vector2(0, vv)); uv.Add(new Vector2(1, vv));
                uv1.Add(new Vector2(r.W[i], total)); uv1.Add(new Vector2(r.W[i], total));
                nrm.Add(Vector3.up); nrm.Add(Vector3.up);
                if (i < i1) { int b = (i - i0) * 2; tri.AddRange(new[] { b, b + 2, b + 1, b + 1, b + 2, b + 3 }); }
            }
            string p = GenDir + "/Water/" + name + ".asset";
            Folder(GenDir + "/Water");
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(p);
            if (m == null) { m = new Mesh { name = name }; AssetDatabase.CreateAsset(m, p); } else m.Clear();
            m.SetVertices(v); m.SetUVs(0, uv); m.SetUVs(1, uv1); m.SetNormals(nrm); m.SetTriangles(tri, 0);
            m.RecalculateBounds(); EditorUtility.SetDirty(m);
            return m;
        }

        static GameObject WaterObj(Transform parent, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go;
        }

        /// <summary>Depth map for one water surface (R = depth / 16 m + 0.5), same convention as the sea shore map.</summary>
        static Texture2D BakeDepth(string path, float surfaceY, Vector2 min, float span, int res, float outside)
        {
            var img = new Texture2D(res, res, TextureFormat.RGBA32, false, true);
            for (int zi = 0; zi < res; zi++)
                for (int xi = 0; xi < res; xi++)
                {
                    float x = min.x + (xi + 0.5f) / res * span, z = min.y + (zi + 0.5f) / res * span;
                    bool inside = x >= 0 && z >= 0 && x <= Size && z <= Size;
                    float depth = inside ? surfaceY - Hs(H, x, z) : outside;
                    float v = Mathf.Clamp01(depth / 16f + 0.5f);
                    img.SetPixel(xi, zi, new Color(v, v, v, 1));
                }
            img.Apply();
            File.WriteAllBytes(path, img.EncodeToPNG()); Object.DestroyImmediate(img);
            AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.sRGBTexture = false; ti.mipmapEnabled = false; ti.wrapMode = TextureWrapMode.Clamp; ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.npotScale = TextureImporterNPOTScale.None; ti.maxTextureSize = Mathf.Max(res, 256);
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Needs Build() to have run in this editor session (it keeps the height field in memory). Re-run Build() otherwise.</summary>
        public static string Scene()
        {
            if (H == null || _left == null) return "Run Build() first (the height field is in memory).";
            var log = new StringBuilder("Scene objects:\n");
            var seaGo = GameObject.Find("Sea");
            var seaMat = AssetDatabase.LoadAssetAtPath<Material>(GenDir + "/Island2_Sea.mat");
            Folder(GenDir + "/Water");

            // sea shore map
            const float margin = 150f; float span = Size + 2f * margin;
            var seaTex = BakeDepth(GenDir + "/Island2_SeaDepthMap.png", 0f, new Vector2(-margin, -margin), span, 512, 7f);
            seaMat.SetTexture("_ShoreMap", seaTex); seaMat.SetVector("_ShoreRect", new Vector4(-margin, -margin, 1f / span, 1f / span));
            EditorUtility.SetDirty(seaMat);

            // lake
            var lakeBox = new Vector2(LakeC.x - LakeA * 1.2f, LakeC.y - LakeB * 1.3f); float lspan = LakeA * 2.4f;
            var lakeTex = BakeDepth(GenDir + "/Island2_LakeDepthMap.png", LakeY, lakeBox, lspan, 256, -4f);
            var lakeMat = WaterMat(GenDir + "/Island2_Lake.mat", seaMat, m =>
            {
                m.SetTexture("_ShoreMap", lakeTex); m.SetVector("_ShoreRect", new Vector4(lakeBox.x, lakeBox.y, 1f / lspan, 1f / lspan));
                m.SetFloat("_River", 0f); m.DisableKeyword("_RIVER");
                m.SetColor("_ShallowColor", ForestShallow); m.SetColor("_DeepColor", ForestDeep);   // The Forest style: dark blue, no foam
                m.SetFloat("_WaveStrength", 0.35f); m.SetFloat("_WaveScale", 2f); m.SetFloat("_ShoreFoam", 0f);
            });
            Material riverMat = AssetDatabase.LoadAssetAtPath<Material>(PrefabDir + "/Island2_River.mat");
            var torrentMat = WaterMat(GenDir + "/Island2_Torrent.mat", riverMat, m => { m.SetFloat("_FlowSpeed", 4.2f); m.SetFloat("_FoamBoost", 0f); m.SetFloat("_WaveStrength", 0.6f); });
            var fallMat = WaterMat(GenDir + "/Island2_Waterfall.mat", riverMat, m =>
            {
                m.SetFloat("_FlowSpeed", 7.5f); m.SetFloat("_FoamBoost", 0.85f); m.SetFloat("_WaveStrength", 1.0f); m.SetFloat("_Absorption", 1.0f);
                m.SetColor("_ShallowColor", new Color(0.12f, 0.33f, 0.42f));
            });

            var old = GameObject.Find("Island2_Water"); if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("Island2_Water").transform;
            // lake polygon
            {
                var v = new List<Vector3> { new Vector3(LakeC.x, LakeY, LakeC.y) }; var tri = new List<int>(); var uv = new List<Vector2> { Vector2.zero }; var nrm = new List<Vector3> { Vector3.up };
                int seg = 96;
                for (int i = 0; i < seg; i++)
                {
                    float th = i / (float)seg * Mathf.PI * 2f; float f = 1f + 0.09f * Mathf.Sin(3f * th + 1f) + 0.06f * Mathf.Sin(5f * th + 0.3f);
                    v.Add(new Vector3(LakeC.x + Mathf.Cos(th) * LakeA * f * 1.02f, LakeY, LakeC.y + Mathf.Sin(th) * LakeB * f * 1.02f)); uv.Add(Vector2.zero); nrm.Add(Vector3.up);
                    tri.AddRange(new[] { 0, 1 + i, 1 + (i + 1) % seg });
                }
                string lp = GenDir + "/Water/Island2_Lake.asset";
                var lm = AssetDatabase.LoadAssetAtPath<Mesh>(lp);
                if (lm == null) { lm = new Mesh { name = "Island2_Lake" }; AssetDatabase.CreateAsset(lm, lp); } else lm.Clear();
                lm.SetVertices(v); lm.SetUVs(0, uv); lm.SetNormals(nrm); lm.SetTriangles(tri, 0); lm.RecalculateBounds(); EditorUtility.SetDirty(lm);
                WaterObj(root, "Lake", lm, lakeMat);
            }
            WaterObj(root, "River_Left", RibbonMesh("River_Left", _left, 0, _left.p.Count - 1), AssetDatabase.LoadAssetAtPath<Material>(PrefabDir + "/Island2_River.mat"));
            WaterObj(root, "River_Right", RibbonMesh("River_Right", _right, 0, _right.p.Count - 1), AssetDatabase.LoadAssetAtPath<Material>(PrefabDir + "/Island2_River.mat"));
            var cMat = AssetDatabase.LoadAssetAtPath<Material>(PrefabDir + "/Island2_River.mat");
            WaterObj(root, "River_Centre_Upper", RibbonMesh("River_Centre_Upper", _centre, 0, _iLip), cMat);
            WaterObj(root, "Waterfall", RibbonMesh("Waterfall", _centre, _iLip, _iFoot + 1), fallMat);
            WaterObj(root, "River_Centre_Pool", RibbonMesh("River_Centre_Pool", _centre, _iFoot, _centre.p.Count - 1), cMat);
            if (_torrent != null) WaterObj(root, "Torrent", RibbonMesh("Torrent", _torrent, 0, _torrent.p.Count - 1), torrentMat);

            // caves
            var oldc = GameObject.Find("Island2_Caves"); if (oldc != null) Object.DestroyImmediate(oldc);
            var croot = new GameObject("Island2_Caves").transform;
            foreach (var c in new[] { _cave1, _cave2 })
            {
                if (c == null) continue;
                var prefab = BuildCave(c);
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, croot);
                inst.transform.position = new Vector3(c.mouth.x, c.floorY, c.mouth.y);
                inst.transform.rotation = Quaternion.LookRotation(new Vector3(c.fwd.x, 0, c.fwd.y), Vector3.up);
                log.AppendLine($"  {c.name} placed at {inst.transform.position}, length {c.length:F1} m");
            }
            // the spring: the water starts inside the cave, on the floor trough, and runs out through the mouth into the torrent
            if (_cave1 != null && _torrent != null)
            {
                var c = _cave1; Vector2 rt = new Vector2(c.fwd.y, -c.fwd.x);
                float zin = Mathf.Min(12f, Mathf.Floor((c.length - 4f) / Step) * Step);
                var pts = new List<Vector2>();
                for (float z = zin; z > -0.01f; z -= Step) pts.Add(c.mouth + c.fwd * z + rt * CaveCx(c, z));
                int n = pts.Count; var sIn = new float[n]; var wIn = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float z = zin - i * Step;
                    sIn[i] = c.floorY + 0.03f + 0.07f * Mathf.Clamp01(z / zin); wIn[i] = Mathf.Lerp(4.4f, 3.2f, SS(0f, 5f, z));
                }
                _torrentIn = new Ribbon { name = "Torrent_Cave", p = pts, S = sIn, W = wIn };
                WaterObj(root, "Torrent_Cave", RibbonMesh("Torrent_Cave", _torrentIn, 0, n - 1), torrentMat);
            }

            // spawn the player on the south beach (the old spot is now inside the lake)
            var player = GameObject.Find("Player");
            if (player != null)
            {
                float px = 560f, pz = 150f; float gy = Hs(H, px, pz);
                player.transform.position = new Vector3(px, gy + 1.6f, pz);
                var cam = GameObject.Find("Main Camera"); if (cam != null) cam.transform.position = new Vector3(px, gy + 4.5f, pz - 5f);
                log.AppendLine($"  player moved to the south beach ({px}, {gy:F1}, {pz})");
            }
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        // ------------------------------------------------------------------ cave geometry
        struct Ring { public float z, cx, w, h; }
        const int RV = 18;           // vertices per ring (a closed loop, first == last)
        const int AK = 10;           // ring vertices k = 0..9 form the arch seen from the mouth

        static float CaveCx(CaveSpec c, float z)
        {
            float t = z / c.length;
            return c.bend * Mathf.Sin(t * Mathf.PI * 1.3f) * SS(0f, 0.3f, t);
        }

        static Ring RingAt(CaveSpec c, float z)
        {
            float t = Mathf.Clamp01(z / c.length), ch = SS(0.72f, 0.95f, t);
            return new Ring
            {
                z = z, cx = CaveCx(c, z),
                w = Mathf.Lerp(c.width, c.chamber, ch) * (1f + 0.12f * Mathf.Sin(z * 0.9f + c.seed)),
                h = Mathf.Lerp(c.height, c.height * 1.35f, ch) * (1f + 0.10f * Mathf.Sin(z * 0.6f + c.seed * 2f)),
            };
        }

        static Vector3 RingVert(CaveSpec c, Ring r, int k)
        {
            float a = k / (float)(RV - 1) * Mathf.PI * 2f, ca = Mathf.Cos(a), sa = Mathf.Sin(a);
            float x = ca * r.w * 0.5f, y = sa > 0 ? sa * r.h : sa * 0.12f * r.h;
            float nz = Mathf.PerlinNoise(r.z * 0.35f + 40f + c.seed, a * 1.7f + 10f) - 0.5f;
            float nx = Mathf.PerlinNoise(r.z * 0.9f + 90f + c.seed, a * 3.1f + 70f) - 0.5f;
            float bump = 1f + 0.22f * nz + 0.08f * nx;
            if (sa <= 0f) bump = 1f + 0.05f * nz;                          // keep the floor walkable
            x *= bump; y = sa > 0 ? y * bump : y;
            return new Vector3(r.cx + x, y + 0.12f * r.h, r.z);
        }

        /// <summary>Height of the highest point of the tube above the floor at z (noise included), and half of its widest span.</summary>
        static void CaveExtent(CaveSpec c, float z, out float top, out float halfW)
        {
            var r = RingAt(c, Mathf.Min(z, c.length)); top = 1.42f * r.h; halfW = r.w * 0.62f;
        }

        /// <summary>Shorten the tunnel where the ground above it is too low to cover it (it would stick out of the hill).</summary>
        static void FitCave(CaveSpec c, StringBuilder log)
        {
            if (c == null) return;
            Vector2 right = new Vector2(c.fwd.y, -c.fwd.x); float L = c.length;
            for (float z = 5f; z <= c.length; z += 1.5f)
            {
                CaveExtent(c, z, out float top, out float hw);
                float need = c.floorY + top + 2.0f, minSurf = 1e9f;
                for (int s = -2; s <= 2; s++)
                {
                    Vector2 p = c.mouth + c.fwd * z + right * (CaveCx(c, z) + s * hw * 0.5f);
                    minSurf = Mathf.Min(minSurf, Hs(H, p.x, p.y));
                }
                if (need - minSurf > 4.5f && z > 14f) { L = z - 3f; break; }
            }
            if (L < c.length) { log.AppendLine($"  {c.name}: tunnel shortened {c.length:F0} -> {L:F0} m (ground too low above it)"); c.length = L; c.chamber = Mathf.Min(c.chamber, 11f); }
        }

        /// <summary>Raise the ground over the tunnel so the whole shell (roof, walls, dome) is buried, with a steep rock face at the mouth.</summary>
        static void RaiseCover(CaveSpec c)
        {
            if (c == null) return;
            Vector2 right = new Vector2(c.fwd.y, -c.fwd.x);
            float L = c.length, end = L + RingAt(c, L).w * 0.5f + 1.5f, reach = L + 30f;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((c.mouth.x - reach) / Cell)), x1 = Mathf.Min(N - 1, Mathf.CeilToInt((c.mouth.x + reach) / Cell));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((c.mouth.y - reach) / Cell)), z1 = Mathf.Min(N - 1, Mathf.CeilToInt((c.mouth.y + reach) / Cell));
            for (int i = z0; i <= z1; i++)
                for (int j = x0; j <= x1; j++)
                {
                    Vector2 p = new Vector2(j * Cell, i * Cell) - c.mouth;
                    float z = Vector2.Dot(p, c.fwd), lat = Vector2.Dot(p, right);
                    if (z < 0.4f || z > end) continue;
                    float H0 = H[i, j];
                    CaveExtent(c, z, out float top, out float hw);
                    float ramp = SS(0.6f, 3.8f, z) * (1f - SS(end - 3f, end, z));
                    float d = Mathf.Abs(lat - CaveCx(c, z));
                    float lw = 1f - SS(hw + 3.2f, hw + 6.5f, d);
                    float target = c.floorY + (top + 2.0f) * ramp * lw;
                    if (target > H[i, j]) { H[i, j] = target; Cover[i, j] = Mathf.Max(Cover[i, j], Mathf.Clamp01((target - H0) * 1f)); }
                }
        }

        // ------------------------------------------------------------------ cave interior mesh + rock portal
        static Mesh WriteMesh(Mesh mesh, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) { EditorUtility.CopySerialized(mesh, existing); Object.DestroyImmediate(mesh); EditorUtility.SetDirty(existing); return existing; }
            AssetDatabase.CreateAsset(mesh, path); return mesh;
        }

        static GameObject BuildCave(CaveSpec c)
        {
            Folder(PrefabDir + "/Caves"); Folder(GenDir + "/Caves");
            var rings = CaveRings(c);
            var tube = WriteMesh(CaveMesh(c, rings), GenDir + "/Caves/" + c.name + "_Mesh.asset");
            var portal = WriteMesh(PortalMesh(c, rings), GenDir + "/Caves/" + c.name + "_Portal.asset");
            AssetDatabase.SaveAssets();

            string matPath = GenDir + "/Caves/Island2_CaveRock.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, matPath); }
            string rd = "Assets/Terrain/Island2_Layers/RocaGris_MontanaRio/";
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(rd + "roca_gris_albedo.jpg"));
            var nm = AssetDatabase.LoadAssetAtPath<Texture2D>(rd + "roca_gris_normal.jpg");
            mat.SetTexture("_BumpMap", nm); mat.EnableKeyword("_NORMALMAP");
            mat.SetColor("_BaseColor", new Color(0.62f, 0.60f, 0.58f)); mat.SetFloat("_Smoothness", 0.08f); mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Cull", 0f); mat.enableInstancing = true;   // double sided: the inside is what you see
            EditorUtility.SetDirty(mat);

            // interior: same rock + a faint self-glow from its own albedo, so the walls read in any phone even where the (per-vertex) point lights don't reach
            string inPath = GenDir + "/Caves/Island2_CaveInterior.mat";
            var inMat = AssetDatabase.LoadAssetAtPath<Material>(inPath);
            if (inMat == null) { inMat = new Material(mat); AssetDatabase.CreateAsset(inMat, inPath); }
            inMat.CopyPropertiesFromMaterial(mat);
            inMat.shaderKeywords = new[] { "_NORMALMAP", "_EMISSION" }; inMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            inMat.SetTexture("_EmissionMap", mat.GetTexture("_BaseMap")); inMat.SetColor("_EmissionColor", new Color(0.15f, 0.15f, 0.17f));
            EditorUtility.SetDirty(inMat);

            var go = new GameObject(c.name);
            go.AddComponent<MeshFilter>().sharedMesh = tube;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = inMat; mr.shadowCastingMode = ShadowCastingMode.Off;
            go.AddComponent<MeshCollider>().sharedMesh = tube;

            var pg = new GameObject("Portal"); pg.transform.SetParent(go.transform, false);
            pg.AddComponent<MeshFilter>().sharedMesh = portal;
            var pr = pg.AddComponent<MeshRenderer>(); pr.sharedMaterial = mat; pr.shadowCastingMode = ShadowCastingMode.Off;
            pg.AddComponent<MeshCollider>().sharedMesh = portal;

            // soft interior light: two point lights, no shadows (cheap on mobile), so the walls read instead of a black box
            float zl1 = Mathf.Min(5f, c.length * 0.25f), zl2 = c.length * 0.78f;
            MakeLight(go.transform, "Light_Entrance", new Vector3(CaveCx(c, zl1), 2.4f, zl1), 18f, 90f, new Color(0.86f, 0.90f, 1f));
            MakeLight(go.transform, "Light_Chamber", new Vector3(CaveCx(c, zl2), 2.6f, zl2), 20f, 110f, new Color(0.95f, 0.88f, 0.78f));

            string pp = PrefabDir + "/Caves/" + c.name + ".prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, pp);
            Object.DestroyImmediate(go);
            return prefab;
        }

        static void MakeLight(Transform parent, string name, Vector3 pos, float range, float intensity, Color col)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.localPosition = pos;
            var l = g.AddComponent<Light>(); l.type = LightType.Point; l.range = range; l.intensity = intensity; l.color = col;
            l.shadows = LightShadows.None; l.renderMode = LightRenderMode.Auto;
        }

        static List<Ring> CaveRings(CaveSpec c)
        {
            var rings = new List<Ring>();
            int rn = Mathf.CeilToInt(c.length / 1.5f); float dz = c.length / rn;
            var mouth = RingAt(c, 0f); mouth.z = -0.9f; mouth.w = c.width * 1.25f; mouth.h = c.height * 1.2f;     // flared mouth
            rings.Add(mouth);
            for (int i = 0; i <= rn; i++) rings.Add(RingAt(c, i * dz));
            var last = rings[rings.Count - 1];
            for (int k = 1; k <= 4; k++)                                          // dome cap
            {
                float a = k / 4f, s = Mathf.Cos(a * Mathf.PI * 0.5f);
                rings.Add(new Ring { z = last.z + Mathf.Sin(a * Mathf.PI * 0.5f) * last.w * 0.5f, cx = last.cx, w = last.w * s, h = last.h * s });
            }
            return rings;
        }

        /// <summary>A closed rock tube: a "D" cross-section (flat floor) swept along +Z with a small meander, a wider chamber at the end and a
        /// domed cap. Triangles face INWARD. Origin = floor centre of the mouth, +Z = into the mountain.</summary>
        static Mesh CaveMesh(CaveSpec c, List<Ring> rings)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int i = 0; i < rings.Count; i++)
                for (int k = 0; k < RV; k++)
                {
                    v.Add(RingVert(c, rings[i], k));
                    uv.Add(new Vector2(k / (float)(RV - 1) * (rings[i].w + rings[i].h) * 0.16f, rings[i].z * 0.16f));
                }
            for (int i = 0; i < rings.Count - 1; i++)
                for (int k = 0; k < RV - 1; k++)
                {
                    int a0 = i * RV + k, a1 = a0 + 1, b0 = a0 + RV, b1 = b0 + 1;
                    // inward facing: expected normal points at the tube axis
                    AddTri(v, tri, a0, a1, b0, AxisDir(v, rings, i, a0, a1, b0)); AddTri(v, tri, a1, b1, b0, AxisDir(v, rings, i, a1, b1, b0));
                }
            var m = new Mesh { name = c.name + "_Mesh" };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateNormals(); m.RecalculateBounds(); m.RecalculateTangents();
            return m;
        }

        static Vector3 AxisDir(List<Vector3> v, List<Ring> rings, int ri, int a, int b, int d)
        {
            Vector3 cen = (v[a] + v[b] + v[d]) / 3f; var r = rings[ri];
            return new Vector3(r.cx, 0.12f * r.h + 0.4f * r.h, cen.z) - cen;
        }

        /// <summary>Add a triangle whose normal faces the 'expect' direction.</summary>
        static void AddTri(List<Vector3> v, List<int> tri, int a, int b, int c, Vector3 expect)
        {
            Vector3 n = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            if (Vector3.Dot(n, expect) >= 0f) tri.AddRange(new[] { a, b, c }); else tri.AddRange(new[] { a, c, b });
        }

        /// <summary>Thick rock frame around the mouth: an outer shell (front chamfer, sides, lintel, back) welded to the first and a later ring of
        /// the tunnel, buried below the floor, plus boulders on top. It covers the edges of the SetHoles cut and merges with the cover mound.</summary>
        static Mesh PortalMesh(CaveSpec c, List<Ring> rings)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            int mBack = 1; while (mBack < rings.Count - 1 && rings[mBack].z < 4.2f) mBack++;
            float[] zs = { -1.5f, -0.4f, 0.8f, 2.0f, 3.2f, rings[mBack].z };
            const int P = AK + 2;                                                  // foot, arch k=0..9, foot
            int[] first = new int[zs.Length];
            var archIn = new Vector3[zs.Length][];
            for (int j = 0; j < zs.Length; j++)
            {
                Ring b = j == 0 ? new Ring { z = zs[0], cx = 0f, w = rings[0].w, h = rings[0].h } : (j == zs.Length - 1 ? rings[mBack] : RingAt(c, zs[j]));
                float yc = 0.12f * b.h + 0.35f * b.h; first[j] = v.Count; archIn[j] = new Vector3[AK];
                var o = new Vector3[AK];
                for (int k = 0; k < AK; k++)
                {
                    Vector3 pk = RingVert(c, b, k); archIn[j][k] = pk;
                    Vector2 dir = new Vector2(pk.x - b.cx, pk.y - yc).normalized;
                    float T = 1.9f + 1.1f * (Mathf.PerlinNoise(k * 0.5f + c.seed * 3f, zs[j] * 0.45f + 7f) - 0.5f) * 2f;
                    if (j == 0) T *= 0.9f;
                    T = Mathf.Max(T, 1.5f);
                    o[k] = new Vector3(pk.x + dir.x * T, pk.y + dir.y * T, pk.z);
                }
                v.Add(new Vector3(o[0].x, -1.1f, b.z));
                for (int k = 0; k < AK; k++) v.Add(o[k]);
                v.Add(new Vector3(o[AK - 1].x, -1.1f, b.z));
                for (int p = 0; p < P; p++) uv.Add(Vector2.zero);
            }
            // outer tube between consecutive shell rings
            for (int j = 0; j < zs.Length - 1; j++)
                for (int p = 0; p < P - 1; p++)
                {
                    int a0 = first[j] + p, a1 = a0 + 1, b0 = first[j + 1] + p, b1 = b0 + 1;
                    Vector3 cen = (v[a0] + v[a1] + v[b0] + v[b1]) * 0.25f; var rg = rings[1];
                    Vector3 ex = new Vector3(cen.x - rg.cx, cen.y - (0.12f * rg.h + 0.35f * rg.h), 0f);
                    AddTri(v, tri, a0, a1, b0, ex); AddTri(v, tri, a1, b1, b0, ex);
                }
            // front and back annuli: tunnel ring arch <-> shell arch
            for (int end = 0; end < 2; end++)
            {
                int j = end == 0 ? 0 : zs.Length - 1; int ringIdx = end == 0 ? 0 : mBack;
                int[] inner = new int[AK];
                for (int k = 0; k < AK; k++) { inner[k] = v.Count; v.Add(RingVert(c, rings[ringIdx], k)); uv.Add(Vector2.zero); }
                Vector3 ex = end == 0 ? Vector3.back : Vector3.forward;
                for (int k = 0; k < AK - 1; k++)
                {
                    int o0 = first[j] + 1 + k, o1 = o0 + 1;
                    AddTri(v, tri, inner[k], inner[k + 1], o0, ex); AddTri(v, tri, inner[k + 1], o1, o0, ex);
                }
                // close the feet: outer arch end -> low foot
                AddTri(v, tri, first[j], first[j] + 1, inner[0], ex); AddTri(v, tri, first[j] + P - 1, first[j] + P - 2, inner[AK - 1], ex);
            }
            // boulders: the lumpy "peñascos" that hide the hole edge and the lintel
            Ring m0 = rings[1]; float hw = rings[0].w * 0.5f, top = 0.12f * rings[0].h + 1.15f * rings[0].h;
            var boulders = new (Vector3 pos, float r, int seed)[]
            {
                (new Vector3(-(hw + 2.3f), 0.5f, -0.2f), 1.9f, 1), (new Vector3(hw + 2.5f, 0.4f, 0.9f), 2.1f, 2),
                (new Vector3(-(hw + 1.6f), 2.6f, 1.6f), 1.8f, 3), (new Vector3(hw + 1.8f, 2.8f, 0.2f), 1.7f, 4),
                (new Vector3(-hw * 0.55f, top + 1.9f, 0.4f), 1.8f, 5), (new Vector3(hw * 0.5f, top + 2.0f, 1.2f), 1.9f, 6),
                (new Vector3(0f, top + 2.7f, 2.2f), 2.3f, 7), (new Vector3(-hw * 0.9f, top + 1.8f, 3.4f), 2.2f, 8), (new Vector3(hw * 0.9f, top + 1.9f, 3.6f), 2.2f, 9),
            };
            foreach (var bd in boulders) AddBoulder(v, uv, tri, bd.pos, bd.r, bd.seed + c.seed * 11);
            for (int i = 0; i < v.Count; i++) uv[i] = new Vector2(v[i].x + v[i].z * 0.8f, v[i].y + v[i].z * 0.5f) * 0.2f;
            var m = new Mesh { name = c.name + "_Portal" };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateNormals(); m.RecalculateBounds(); m.RecalculateTangents();
            return m;
        }

        static void AddBoulder(List<Vector3> v, List<Vector2> uv, List<int> tri, Vector3 cen, float r, int seed)
        {
            const int SEG = 22, ST = 14; int b0 = v.Count;
            var sc = new Vector3(1f + 0.25f * Mathf.PerlinNoise(seed * 1.7f, 3f), 0.8f + 0.2f * Mathf.PerlinNoise(seed * 2.3f, 9f), 1f + 0.25f * Mathf.PerlinNoise(seed * 3.1f, 5f));
            for (int s = 0; s <= ST; s++)
                for (int k = 0; k < SEG; k++)
                {
                    float th = s / (float)ST * Mathf.PI, ph = k / (float)SEG * Mathf.PI * 2f;
                    var d = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    float lump = 1f + 0.30f * (Mathf.PerlinNoise(seed * 5.3f + d.x * 1.6f + 20f, seed * 2.9f + d.y * 1.6f + d.z * 1.3f + 20f) - 0.5f) * 2f;
                    v.Add(cen + Vector3.Scale(d, sc) * (r * lump)); uv.Add(Vector2.zero);
                }
            for (int s = 0; s < ST; s++)
                for (int k = 0; k < SEG; k++)
                {
                    int a0 = b0 + s * SEG + k, a1 = b0 + s * SEG + (k + 1) % SEG, c0 = a0 + SEG, c1 = a1 + SEG;
                    Vector3 cc = (v[a0] + v[a1] + v[c0] + v[c1]) * 0.25f - cen;
                    AddTri(v, tri, a0, a1, c0, cc); AddTri(v, tri, a1, c1, c0, cc);
                }
        }


        /// <summary>Shaded relief + ground paint map of the saved TerrainData (verification only; reads the asset, not the statics).</summary>
        public static string Map(string path, int px)
        {
            var td = AssetDatabase.LoadAssetAtPath<TerrainData>(DataPath);
            var h = td.GetHeights(0, 0, N, N); var al = td.GetAlphamaps(0, 0, 1024, 1024);
            var img = new Texture2D(px, px, TextureFormat.RGB24, false);
            Vector3 L = new Vector3(-0.6f, 0.7f, 0.5f).normalized;
            for (int yi = 0; yi < px; yi++)
                for (int xi = 0; xi < px; xi++)
                {
                    float fx = xi / (float)(px - 1) * (N - 2), fz = yi / (float)(px - 1) * (N - 2);
                    int ix = (int)fx, iz = (int)fz;
                    float y = h[iz, ix] * Hgt + Y0;
                    float gx = (h[iz, ix + 1] - h[iz, Mathf.Max(ix - 1, 0)]) * Hgt / (2f * Cell), gz = (h[iz + 1, ix] - h[Mathf.Max(iz - 1, 0), ix]) * Hgt / (2f * Cell);
                    Vector3 nrm = new Vector3(-gx, 1f, -gz).normalized; float sh = Mathf.Clamp01(Vector3.Dot(nrm, L)) * 0.8f + 0.25f;
                    int ax = Mathf.Min(ix, 1023), az = Mathf.Min(iz, 1023);
                    Color c = al[az, ax, 0] * new Color(0.30f, 0.50f, 0.22f) + al[az, ax, 1] * new Color(0.45f, 0.30f, 0.18f) + al[az, ax, 2] * new Color(0.85f, 0.78f, 0.55f) + al[az, ax, 3] * new Color(0.45f, 0.45f, 0.47f);
                    c *= sh;
                    float x = ix * Cell, z = iz * Cell;
                    if (y < 0.05f) c = Color.Lerp(c, new Color(0.1f, 0.4f, 0.8f), Mathf.Clamp01(0.5f - y * 0.1f));
                    if (LakeRho(x, z) < 0.93f && y < LakeY) c = Color.Lerp(c, new Color(0.1f, 0.5f, 0.85f), 0.8f);
                    img.SetPixel(xi, yi, c);
                }
            img.Apply(); File.WriteAllBytes(path, img.EncodeToPNG()); Object.DestroyImmediate(img);
            return "map " + path;
        }


        /// <summary>Scene-view render to PNG (verification only).</summary>
        public static string SceneShot(string path, float px, float py, float pz, float rx, float ry, int w, int h)
        {
            var sv = SceneView.lastActiveSceneView; if (sv == null) return "no scene view";
            sv.orthographic = false; sv.LookAt(new Vector3(px, py, pz), Quaternion.Euler(rx, ry, 0), 0.01f, false, true);
            var cam = sv.camera; cam.farClipPlane = 4000f; cam.nearClipPlane = 0.5f; cam.fieldOfView = 55f;
            cam.transform.position = new Vector3(px, py, pz); cam.transform.rotation = Quaternion.Euler(rx, ry, 0);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32); var old = cam.targetTexture; cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG()); RenderTexture.active = null; cam.targetTexture = old; Object.DestroyImmediate(tex); Object.DestroyImmediate(rt);
            return "saved " + path;
        }


        /// <summary>Software ray-march of the saved heightmap (verification only): perspective view with paint colours, sea and lake.</summary>
        public static string March(string path, float px, float py, float pz, float yawDeg, float pitchDeg, float fovDeg, int w, int h)
        {
            var td = AssetDatabase.LoadAssetAtPath<TerrainData>(DataPath);
            var hh = td.GetHeights(0, 0, N, N); var al = td.GetAlphamaps(0, 0, 1024, 1024);
            float Hm(float x, float z)
            {
                float fx = Mathf.Clamp(x / Cell, 0, N - 1.001f), fz = Mathf.Clamp(z / Cell, 0, N - 1.001f); int ix = (int)fx, iz = (int)fz; float tx = fx - ix, tz = fz - iz;
                float v = Mathf.Lerp(Mathf.Lerp(hh[iz, ix], hh[iz, ix + 1], tx), Mathf.Lerp(hh[iz + 1, ix], hh[iz + 1, ix + 1], tx), tz);
                return v * Hgt + Y0;
            }
            var img = new Texture2D(w, h, TextureFormat.RGB24, false);
            Quaternion rot = Quaternion.Euler(pitchDeg, yawDeg, 0); float tf = Mathf.Tan(fovDeg * 0.5f * Mathf.Deg2Rad);
            Vector3 L = new Vector3(-0.5f, 0.75f, -0.45f).normalized; Vector3 o = new Vector3(px, py, pz);
            for (int yi = 0; yi < h; yi++)
                for (int xi = 0; xi < w; xi++)
                {
                    float u = ((xi + 0.5f) / w * 2f - 1f) * tf * w / h, v = ((yi + 0.5f) / h * 2f - 1f) * tf;
                    Vector3 d = (rot * new Vector3(u, v, 1f)).normalized;
                    float t = 1f, prev = 0f; bool hit = false; bool water = false; float wy = 0f;
                    for (int it = 0; it < 2600 && t < 4200f; it++)
                    {
                        Vector3 p = o + d * t;
                        if (p.x < -400 || p.x > Size + 400 || p.z < -400 || p.z > Size + 400) { if (d.y >= 0) break; }
                        float ter = Hm(p.x, p.z);
                        float wl = 0f; if (LakeRho(p.x, p.z) < 0.97f) wl = LakeY;
                        float surf = Mathf.Max(ter, wl);
                        if (p.y < surf)
                        {
                            float a = prev, b = t; for (int k = 0; k < 6; k++) { float m = (a + b) * 0.5f; Vector3 q = o + d * m; float sq = Mathf.Max(Hm(q.x, q.z), LakeRho(q.x, q.z) < 0.97f ? LakeY : 0f); if (q.y < sq) b = m; else a = m; }
                            t = b; hit = true; water = wl > ter - 0.05f || (ter < 0.05f); wy = wl; break;
                        }
                        prev = t; t += Mathf.Max(1.2f, (p.y - surf) * 0.25f, t * 0.003f);
                    }
                    Color c;
                    if (!hit) c = Color.Lerp(new Color(0.75f, 0.84f, 0.93f), new Color(0.35f, 0.55f, 0.85f), Mathf.Clamp01(d.y * 3f));
                    else
                    {
                        Vector3 p = o + d * t; float ter = Hm(p.x, p.z);
                        float gx = (Hm(p.x + 2, p.z) - Hm(p.x - 2, p.z)) / 4f, gz = (Hm(p.x, p.z + 2) - Hm(p.x, p.z - 2)) / 4f;
                        Vector3 n = new Vector3(-gx, 1f, -gz).normalized; float sh = Mathf.Clamp01(Vector3.Dot(n, L)) * 0.75f + 0.3f;
                        int ax = Mathf.Clamp((int)(p.x / Size * 1024), 0, 1023), az = Mathf.Clamp((int)(p.z / Size * 1024), 0, 1023);
                        c = al[az, ax, 0] * new Color(0.30f, 0.50f, 0.22f) + al[az, ax, 1] * new Color(0.45f, 0.30f, 0.18f) + al[az, ax, 2] * new Color(0.85f, 0.78f, 0.55f) + al[az, ax, 3] * new Color(0.50f, 0.50f, 0.52f);
                        c *= sh;
                        if (water) { float dep = Mathf.Clamp01((wy > 0 ? wy : 0f) - ter + 0.0f); c = Color.Lerp(new Color(0.12f, 0.62f, 0.72f), new Color(0.02f, 0.25f, 0.5f), 0.4f); c *= 0.85f + 0.3f * Mathf.Clamp01(Vector3.Dot(Vector3.up, L)); }
                        float fog = 1f - Mathf.Exp(-t * 0.0006f); c = Color.Lerp(c, new Color(0.72f, 0.82f, 0.92f), fog);
                    }
                    img.SetPixel(xi, yi, c);
                }
            img.Apply(); File.WriteAllBytes(path, img.EncodeToPNG()); Object.DestroyImmediate(img);
            return "march " + path;
        }

        // ------------------------------------------------------------------ one-shot
        public static string All()
        {
            var s = Build();
            s += "\n" + Scene();
            return s;
        }

        /// <summary>Render a camera shot of the edit-mode scene to a PNG (verification only).</summary>
        public static string Shot(string path, float px, float py, float pz, float rx, float ry, float fov, int w, int h, bool ortho, float orthoSize)
        {
            var go = new GameObject("__shotcam"); var cam = go.AddComponent<Camera>();
            cam.transform.position = new Vector3(px, py, pz); cam.transform.rotation = Quaternion.Euler(rx, ry, 0);
            cam.fieldOfView = fov; cam.nearClipPlane = 0.5f; cam.farClipPlane = 4000f; cam.orthographic = ortho; cam.orthographicSize = orthoSize;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.7f, 0.9f);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            RenderTexture.active = null; Object.DestroyImmediate(tex); Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
            return "saved " + path;
        }
    }
}
