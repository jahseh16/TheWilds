using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wilds.EditorTools
{
    /// <summary>
    /// The island: 700 x 700 m, sea all around (sea level y = 0, sea bed -7 m), beaches and coves in the south, cliffs
    /// elsewhere, one dominant mountain in the north-east (~212 m) with a switchback trail cut into its south-west face,
    /// a flat dry meadow for the spawn in the south and a lake near it. North is +Z.
    /// </summary>
    public static class IslandTerrain
    {
        public const float Size = 700f, Bottom = -10f, Height = 230f, Summit = 212f;
        public static readonly Vector2 Centre = new Vector2(350, 350);
        public static readonly Vector2 Mountain = new Vector2(420, 525);
        public static readonly Vector2 Spawn = new Vector2(367, 190);
        public static readonly Vector2 Lake = new Vector2(300, 245);
        public const float LakeR = 24f;
        public static float LakeLevel { get; private set; }
        public static float SpawnHeight { get; private set; }

        const string Imp = "Assets/Art/Imported";
        const string Gen = "Assets/Art/Generated";

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
        static float P(float x, float z) { return Mathf.PerlinNoise(x, z); }

        // ---------------- shape ----------------

        public static float CoastRadius(float a)
        {
            float r = 285f * (1f + 0.06f * Mathf.Sin(3f * a + 1.0f) + 0.04f * Mathf.Sin(5f * a + 2.3f) + 0.03f * Mathf.Sin(11f * a + 0.7f));
            r += 18f * (P(Mathf.Cos(a) * 1.7f + 5f, Mathf.Sin(a) * 1.7f + 5f) - 0.5f);
            float south = Mathf.Max(0f, -Mathf.Sin(a));
            r -= 14f * south * Mathf.Max(0f, Mathf.Sin(7f * a + 0.5f));   // coves along the southern beaches
            return r;
        }

        /// <summary>Metres inland from the coastline (negative = at sea) and the beach weight (1 = gentle southern beach, 0 = cliff).</summary>
        public static float Inland(float x, float z, out float beach)
        {
            float dx = x - Centre.x, dz = z - Centre.y;
            float a = Mathf.Atan2(dz, dx);
            beach = Smooth(0.15f, 0.65f, -Mathf.Sin(a));
            return CoastRadius(a) - Mathf.Sqrt(dx * dx + dz * dz);
        }

        static float Rolling(float x, float z)
        {
            return 0.55f * P(x / 180f + 3.1f, z / 180f + 7.7f) + 0.30f * P(x / 70f + 11f, z / 70f + 2f) + 0.15f * P(x / 25f, z / 25f);
        }

        /// <summary>0 outside the mountain, rising to 1 at its summit (elliptic base: long southern slope, steep north face).</summary>
        public static float MountainS(float x, float z, out float angle)
        {
            float dx = x - Mountain.x, dz = z - Mountain.y;
            angle = Mathf.Atan2(dz, dx);
            float rz = dz > 0 ? 126f : 182f;
            float s = Mathf.Sqrt((dx / 161f) * (dx / 161f) + (dz / rz) * (dz / rz));
            // ridged spurs radiating from the summit
            return s * (1f + 0.10f * (Mathf.Abs(Mathf.Sin(3f * angle + 1.2f + 0.6f * P(x / 60f, z / 60f))) - 0.5f));
        }

        /// <summary>World height (y) before the trails are cut.</summary>
        public static float NaturalHeight(float x, float z)
        {
            float inland = Inland(x, z, out float b);
            float hl = 4f + 24f * Rolling(x, z) * Smooth(0f, 160f, inland);

            float hb = inland < 0 ? Mathf.Max(-7f, inland * 0.12f)
                     : inland < 55f ? inland * 0.0636f
                     : Mathf.Lerp(3.5f, hl, Smooth(55f, 130f, inland));
            float hc = inland < 0 ? Mathf.Max(-7f, inland * 0.5f)
                     : inland < 14f ? (hl + 5f) * Smooth(0f, 14f, inland)
                     : Mathf.Lerp(hl + 5f, hl, Smooth(14f, 60f, inland));
            float h = Mathf.Lerp(hc, hb, b);

            float s = MountainS(x, z, out _);
            if (s < 1f)
            {
                float hm = 232f * Mathf.Pow(1f - s, 1.5f);
                hm += 7f * (P(x / 18f + 40f, z / 18f + 40f) - 0.5f) * Mathf.Min(1f, hm / 40f);
                h = Mathf.Min(h + hm, Summit);                       // small flat summit
            }

            // flat dry meadow at the spawn
            float ds = Vector2.Distance(new Vector2(x, z), Spawn);
            if (ds < 60f) h = Mathf.Lerp(SpawnHeight, h, Smooth(22f, 50f, ds));

            // the lake: a bowl with gentle banks
            float d = LakeD(x, z);
            if (d < 2f)
            {
                if (d < 1f) h = Mathf.Lerp(LakeLevel - 3f * (1f - d * d), h, 0f);
                else h = Mathf.Lerp(LakeLevel + (d - 1f) * 1.6f, h, Smooth(1f, 2f, d));
            }
            return h;
        }

        public static float LakeD(float x, float z)
        {
            float dx = x - Lake.x, dz = z - Lake.y;
            float a = Mathf.Atan2(dz, dx);
            float shore = LakeR * (1f + 0.22f * Mathf.Sin(3f * a + 1.3f) + 0.10f * Mathf.Sin(5f * a + 0.4f));
            return Mathf.Sqrt(dx * dx + dz * dz) / shore;
        }

        // ---------------- trails ----------------

        public class Trail { public List<Vector3> pts = new List<Vector3>(); public float width; public bool bench; }
        public static List<Trail> Trails = new List<Trail>();
        static SegmentIndex trailIndex;

        static Vector2 MountainPoint(float s, float a)
        {
            float rz = Mathf.Sin(a) > 0 ? 126f : 182f;
            return Mountain + new Vector2(Mathf.Cos(a) * s * 161f, Mathf.Sin(a) * s * rz);
        }

        static void LayoutTrails()
        {
            Trails.Clear();
            float a0 = Mathf.Atan2(Spawn.y - Mountain.y, Spawn.x - Mountain.x);
            Vector2 foot = MountainPoint(0.93f, a0);

            // meadow -> mountain foot, meadow -> lake (gentle paths that follow the ground)
            Trails.Add(Path(new[] { Spawn, new Vector2(372, 230), new Vector2(385, 280), new Vector2(391, 322), foot }, 1.4f));
            Trails.Add(Path(new[] { Spawn, new Vector2(350, 205), new Vector2(332, 222), new Vector2(318, 232) }, 1.2f));

            // switchbacks up the south-west face: legs across a sector, each climbing at ~26 %
            var t = new Trail { width = 1.8f, bench = true };
            float s = 0.93f, a = a0, dir = 1f, w = 0.42f;
            Vector2 cur = MountainPoint(s, a);
            float hCur = NaturalHeight(cur.x, cur.y);
            t.pts.Add(new Vector3(cur.x, hCur, cur.y));
            for (int it = 0; it < 6000 && s > 0.06f && hCur < Summit - 2f; it++)
            {
                float r = Mathf.Max(6f, s * 165f);
                float na = a + dir * 3f / r;
                if (Mathf.Abs(na - a0) > w * Mathf.Clamp(s * 1.3f, 0.25f, 1f)) { dir = -dir; na = a + dir * 3f / r; }
                // pick the inward step that gives the wanted grade
                float lo = 0f, hi = 0.05f, ns = s; Vector2 np = cur; float nh = hCur;
                for (int k = 0; k < 18; k++)
                {
                    float mid = 0.5f * (lo + hi);
                    var p = MountainPoint(s - mid, na);
                    float h = NaturalHeight(p.x, p.y);
                    float grade = (h - hCur) / Mathf.Max(0.5f, Vector2.Distance(p, cur));
                    if (grade > 0.26f) hi = mid; else lo = mid;
                    ns = s - mid; np = p; nh = h;
                }
                s = ns; a = na; cur = np; hCur = Mathf.Max(hCur, nh);
                t.pts.Add(new Vector3(cur.x, hCur, cur.y));
            }
            // smooth the bench heights along the trail
            var sm = new List<Vector3>(t.pts);
            for (int i = 2; i < t.pts.Count - 2; i++)
            {
                float y = 0; for (int k = -2; k <= 2; k++) y += t.pts[i + k].y;
                sm[i] = new Vector3(t.pts[i].x, y / 5f, t.pts[i].z);
            }
            t.pts = sm;
            Trails.Add(t);

            trailIndex = new SegmentIndex(8f);
            for (int ti = 0; ti < Trails.Count; ti++)
                for (int i = 0; i < Trails[ti].pts.Count - 1; i++) trailIndex.Add(ti, i, Trails[ti].pts[i], Trails[ti].pts[i + 1]);
        }

        static Trail Path(Vector2[] way, float width)
        {
            var t = new Trail { width = width };
            for (int i = 0; i < way.Length - 1; i++)
                for (int k = 0; k < 20; k++)
                {
                    var p = Vector2.Lerp(way[i], way[i + 1], k / 20f);
                    var n = new Vector2(-(way[i + 1] - way[i]).y, (way[i + 1] - way[i]).x).normalized;
                    p += n * (Mathf.Sin(p.x * 0.07f + p.y * 0.05f) * 3f);            // a natural wander
                    t.pts.Add(new Vector3(p.x, NaturalHeight(p.x, p.y), p.y));
                }
            var e = way[way.Length - 1];
            t.pts.Add(new Vector3(e.x, NaturalHeight(e.x, e.y), e.y));
            return t;
        }

        /// <summary>Distance to the nearest trail centre line (metres), its height there and its width.</summary>
        public static float TrailDistance(float x, float z, out float height, out float width, out bool bench)
        {
            return trailIndex.Nearest(x, z, out height, out width, out bench);
        }

        class SegmentIndex
        {
            readonly float cell;
            readonly Dictionary<long, List<(int t, int i)>> map = new Dictionary<long, List<(int, int)>>();
            public SegmentIndex(float cell) { this.cell = cell; }
            long Key(int x, int z) { return ((long)x << 32) ^ (uint)z; }
            public void Add(int t, int i, Vector3 a, Vector3 b)
            {
                int x0 = Mathf.FloorToInt(Mathf.Min(a.x, b.x) / cell), x1 = Mathf.FloorToInt(Mathf.Max(a.x, b.x) / cell);
                int z0 = Mathf.FloorToInt(Mathf.Min(a.z, b.z) / cell), z1 = Mathf.FloorToInt(Mathf.Max(a.z, b.z) / cell);
                for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++)
                {
                    if (!map.TryGetValue(Key(x, z), out var l)) map[Key(x, z)] = l = new List<(int, int)>();
                    l.Add((t, i));
                }
            }
            public float Nearest(float x, float z, out float h, out float w, out bool bench)
            {
                float best = float.MaxValue; h = 0; w = 0; bench = false;
                int cx = Mathf.FloorToInt(x / cell), cz = Mathf.FloorToInt(z / cell);
                var p = new Vector2(x, z);
                for (int ox = -1; ox <= 1; ox++) for (int oz = -1; oz <= 1; oz++)
                {
                    if (!map.TryGetValue(Key(cx + ox, cz + oz), out var l)) continue;
                    foreach (var (t, i) in l)
                    {
                        var A = Trails[t].pts[i]; var B = Trails[t].pts[i + 1];
                        Vector2 a = new Vector2(A.x, A.z), ab = new Vector2(B.x, B.z) - a;
                        float k = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                        float d = Vector2.Distance(p, a + ab * k);
                        if (d < best) { best = d; h = Mathf.Lerp(A.y, B.y, k); w = Trails[t].width; bench = Trails[t].bench; }
                    }
                }
                return best;
            }
        }

        // ---------------- terrain ----------------

        /// <summary>Recomputes the analytic layout (meadow level, lake level, trails) without touching any terrain data.</summary>
        public static void PrepareAnalytic()
        {
            SpawnHeight = 0f; LakeLevel = 0f;
            SpawnHeight = NaturalHeightNoFeatures(Spawn.x, Spawn.y);
            LakeLevel = Mathf.Max(5f, NaturalHeightNoFeatures(Lake.x, Lake.y) - 1.6f);
            LayoutTrails();
        }

        public static float Noise(float x, float z) { return P(x, z); }

        public static Terrain Create()
        {
            Directory.CreateDirectory(Gen);
            matteMask = null;
            SpawnHeight = 0f; LakeLevel = 0f;
            // the meadow and the lake take their level from the ground around them
            SpawnHeight = NaturalHeightNoFeatures(Spawn.x, Spawn.y);
            LakeLevel = Mathf.Max(5f, NaturalHeightNoFeatures(Lake.x, Lake.y) - 1.6f);   // its bed must stay above the sea
            LayoutTrails();

            const int res = 1025;
            var data = new TerrainData { heightmapResolution = res, size = new Vector3(Size, Height, Size) };
            float cell = Size / (res - 1);
            var hm = new float[res, res];
            for (int zi = 0; zi < res; zi++)
                for (int xi = 0; xi < res; xi++)
                {
                    float x = xi * cell, z = zi * cell;
                    float h = NaturalHeight(x, z);
                    float d = TrailDistance(x, z, out float th, out float tw, out bool bench);
                    if (bench && d < 7f) h = Mathf.Lerp(h, th, 1f - Smooth(tw + 0.4f, 6.5f, d));          // cut the bench
                    else if (d < tw + 2f) h = Mathf.Lerp(h, th, 0.5f * (1f - Smooth(tw * 0.5f, tw + 2f, d)));  // soften paths
                    hm[zi, xi] = Mathf.Clamp01((h - Bottom) / Height);
                }
            data.SetHeights(0, 0, hm);
            // sanity check: nothing but the mountain may rise above 60 m
            for (int zi = 0; zi < res; zi += 4)
                for (int xi = 0; xi < res; xi += 4)
                {
                    float x = xi * cell, z = zi * cell, h = hm[zi, xi] * Height + Bottom;
                    if (h > 60f && MountainS(x, z, out _) > 1.05f) Debug.LogError("Wilds: terrain spike " + h.ToString("F0") + " m at (" + x + ", " + z + ")");
                }

            data.terrainLayers = new[] { Layer("forest_ground", 2.5f, GreenGround()), Layer("trail", 2.5f), Layer("rock", 6f), Layer("sand", 3f, LightSand()) };
            data.alphamapResolution = 1024;
            AssetDatabase.DeleteAsset(Gen + "/IslandTerrain.asset");
            AssetDatabase.CreateAsset(data, Gen + "/IslandTerrain.asset");

            var go = Terrain.CreateTerrainGameObject(data);
            go.name = "Island";
            go.transform.position = new Vector3(0, Bottom, 0);
            var t = go.GetComponent<Terrain>();
            t.heightmapPixelError = 10; t.basemapDistance = 150; t.drawInstanced = true;
            t.shadowCastingMode = ShadowCastingMode.Off;
            t.drawTreesAndFoliage = true; t.detailObjectDistance = 45f; t.detailObjectDensity = 1f;
            Paint(t);
            return t;
        }

        static float NaturalHeightNoFeatures(float x, float z)
        {
            float sh = SpawnHeight, ll = LakeLevel;
            SpawnHeight = float.NaN; LakeLevel = -999f;
            float inland = Inland(x, z, out float b);
            float hl = 4f + 24f * Rolling(x, z) * Smooth(0f, 160f, inland);
            float hb = inland < 55f ? inland * 0.0636f : Mathf.Lerp(3.5f, hl, Smooth(55f, 130f, inland));
            float hc = inland < 14f ? (hl + 5f) * Smooth(0f, 14f, inland) : Mathf.Lerp(hl + 5f, hl, Smooth(14f, 60f, inland));
            SpawnHeight = sh; LakeLevel = ll;
            return Mathf.Lerp(hc, hb, b);
        }

        static Texture2D matteMask;

        static Texture2D MatteMask()
        {
            if (matteMask != null) return matteMask;
            string p = Gen + "/TerrainMatteMask.png";
            var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false, true);
            var px = new Color[16];
            for (int i = 0; i < 16; i++) px[i] = new Color(0f, 1f, 0.5f, 0.06f);   // metallic 0, AO 1, height 0.5, smoothness 0.06
            tex.SetPixels(px); tex.Apply();
            File.WriteAllBytes(p, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(p);
            var ti = (TextureImporter)AssetImporter.GetAtPath(p);
            ti.sRGBTexture = false; ti.mipmapEnabled = false; ti.textureCompression = TextureImporterCompression.Uncompressed; ti.SaveAndReimport();
            return matteMask = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }

        /// <summary>
        /// A living forest floor made from the imported (brown) forest_ground texture: its own detail (needles, twigs, specks)
        /// is kept, but remapped from brown to a lush moss/grass green ramp. The original file is not touched.
        /// </summary>
        static Texture2D GreenGround()
        {
            string p = Gen + "/forest_ground_green_diff.png";
            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            src.LoadImage(File.ReadAllBytes(Imp + "/Terrain/forest_ground_diff.jpg"));
            var px = src.GetPixels(); double sum = 0;
            foreach (var c in px) sum += c.grayscale;
            float mean = Mathf.Max(0.02f, (float)(sum / px.Length));
            var dark = new Color(0.08f, 0.20f, 0.04f); var mid = new Color(0.20f, 0.40f, 0.08f); var light = new Color(0.40f, 0.58f, 0.14f);
            for (int i = 0; i < px.Length; i++)
            {
                float l = Mathf.Clamp(px[i].grayscale / mean, 0f, 2.2f) / 2.2f;                                // 0..1 detail
                var green = l < 0.45f ? Color.Lerp(dark, mid, l / 0.45f) : Color.Lerp(mid, light, (l - 0.45f) / 0.55f);
                px[i] = Color.Lerp(green, px[i] * 1.5f, 0.18f);                                                 // a little of the original brown litter
                px[i].a = 1f;
            }
            src.SetPixels(px); src.Apply();
            File.WriteAllBytes(p, src.EncodeToPNG());
            Object.DestroyImmediate(src);
            AssetDatabase.ImportAsset(p);
            var ti = (TextureImporter)AssetImporter.GetAtPath(p);
            ti.maxTextureSize = 512; ti.mipmapEnabled = true;
            ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 512, format = TextureImporterFormat.ASTC_6x6 });
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }

        /// <summary>The imported sand is a dark wet brown: a brighter, warmer copy (same detail) for sunny beaches.</summary>
        static Texture2D LightSand()
        {
            string p = Gen + "/sand_light_diff.png";
            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            src.LoadImage(File.ReadAllBytes(Imp + "/Terrain/sand_diff.jpg"));
            var px = src.GetPixels(); double sum = 0;
            foreach (var c in px) sum += c.grayscale;
            float k = 0.66f / Mathf.Max(0.02f, (float)(sum / px.Length));
            var tint = new Color(1.0f, 0.93f, 0.76f);
            for (int i = 0; i < px.Length; i++)
            {
                float g = Mathf.Clamp01(px[i].grayscale * k);
                var c = Color.Lerp(new Color(g, g, g), new Color(px[i].r * k, px[i].g * k, px[i].b * k), 0.35f);
                px[i] = new Color(Mathf.Clamp01(c.r * tint.r), Mathf.Clamp01(c.g * tint.g), Mathf.Clamp01(c.b * tint.b), 1f);
            }
            src.SetPixels(px); src.Apply();
            File.WriteAllBytes(p, src.EncodeToPNG());
            Object.DestroyImmediate(src);
            AssetDatabase.ImportAsset(p);
            var ti = (TextureImporter)AssetImporter.GetAtPath(p);
            ti.maxTextureSize = 512; ti.mipmapEnabled = true;
            ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 512, format = TextureImporterFormat.ASTC_6x6 });
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }

        static TerrainLayer Layer(string name, float tile, Texture2D diffuse = null)
        {
            string path = Gen + "/" + name + ".terrainlayer";
            AssetDatabase.DeleteAsset(path);
            var l = new TerrainLayer
            {
                diffuseTexture = diffuse != null ? diffuse : AssetDatabase.LoadAssetAtPath<Texture2D>(Imp + "/Terrain/" + name + "_diff.jpg"),
                normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Imp + "/Terrain/" + name + "_nor.jpg"),
                maskMapTexture = MatteMask(),
                tileSize = new Vector2(tile, tile), smoothness = 0f, metallic = 0f
            };
            AssetDatabase.CreateAsset(l, path);
            return l;
        }

        public static float WorldHeight(Terrain t, float x, float z) { return t.SampleHeight(new Vector3(x, 0, z)) + t.transform.position.y; }
        public static float NormalY(Terrain t, float x, float z) { return t.terrainData.GetInterpolatedNormal(x / Size, z / Size).y; }

        // Layers: 0 forest floor, 1 trail, 2 rock (slopes and the bare summit), 3 sand (beaches, sea bed, lake shores)
        static void Paint(Terrain t)
        {
            var d = t.terrainData; int n = d.alphamapResolution;
            var a = new float[n, n, 4];
            float cos35 = Mathf.Cos(35f * Mathf.Deg2Rad), cos25 = Mathf.Cos(25f * Mathf.Deg2Rad);
            for (int zi = 0; zi < n; zi++)
                for (int xi = 0; xi < n; xi++)
                {
                    float x = xi / (float)(n - 1) * Size, z = zi / (float)(n - 1) * Size;
                    float h = WorldHeight(t, x, z), ny = NormalY(t, x, z);
                    float bend = (P(x * 0.15f, z * 0.15f) - 0.5f) * 1.2f;
                    float rock = Mathf.Max(1f - Smooth(cos35, cos25, ny), Smooth(165f, 185f, h + bend * 6f));
                    float sand = (1f - Smooth(2.6f, 4.4f, h + bend)) * (1f - rock);
                    float lakeD = LakeD(x, z);
                    if (lakeD < 1.6f) sand = Mathf.Max(sand, (1f - Smooth(LakeLevel + 0.3f, LakeLevel + 1.1f, h + bend * 0.5f)) * (1f - rock));
                    float td = TrailDistance(x, z, out _, out float tw, out _);
                    float trail = (1f - Smooth(tw * 0.6f, tw + 1.2f, td + bend)) * (1f - rock) * (1f - sand);
                    // macro variation: big soft patches (~40 m) of bare dirt in the green floor, plus finer mottling (~12 m)
                    float patch = Smooth(0.58f, 0.82f, P(x * 0.024f + 31f, z * 0.024f + 7f) * 0.7f + P(x * 0.085f + 3f, z * 0.085f + 19f) * 0.3f);
                    float dirt = patch * 0.42f * (1f - rock) * (1f - sand);
                    float forest = Mathf.Max(0f, 1f - rock - sand - trail);
                    trail += forest * dirt; forest *= 1f - dirt;
                    float sum = forest + trail + rock + sand;
                    a[zi, xi, 0] = forest / sum; a[zi, xi, 1] = trail / sum; a[zi, xi, 2] = rock / sum; a[zi, xi, 3] = sand / sum;
                }
            d.SetAlphamaps(0, 0, a);
            EditorUtility.SetDirty(d);
        }

        /// <summary>Forest density 0..1: dense stands with open meadows between them.</summary>
        public static float ForestMask(float x, float z)
        {
            float m = P(x / 120f + 17f, z / 120f + 5f) * 0.75f + P(x / 40f + 3f, z / 40f + 9f) * 0.25f;
            float ds = Vector2.Distance(new Vector2(x, z), Spawn);
            return m * Smooth(24f, 40f, ds);   // the spawn meadow is open
        }

        // ---------------- ground cover ----------------

        public class CoverKind { public Mesh mesh; public Material material; public bool meadow; public float chance; public int maxCount = 1; public float clusterScale = 0.07f; public float radius = 40f; public float scaleMul = 1f; public float minHabitat = 0f; }

        /// <summary>Scatters the ground cover over the forest-floor layer (grass and flowers in the open, ferns and bushes under the pines).</summary>
        public static void PlaceCover(Terrain t, CoverKind[] kinds, Wilds.CoverFieldData data)
        {
            t.terrainData.detailPrototypes = new DetailPrototype[0];       // drawn by CoverField instead
            var d = t.terrainData;
            const int n = 512;
            float cell = Size / n;
            var al = d.GetAlphamaps(0, 0, d.alphamapResolution, d.alphamapResolution);
            int ar = d.alphamapResolution;
            var rnd = new System.Random(77);
            var pos = new List<Vector3>(); var yaw = new List<float>(); var scale = new List<float>(); var kind = new List<byte>();
            for (int zi = 0; zi < n; zi++)
                for (int xi = 0; xi < n; xi++)
                {
                    float cx = (xi + 0.5f) * cell, cz = (zi + 0.5f) * cell;
                    int ax = Mathf.Clamp((int)(cx / Size * (ar - 1)), 0, ar - 1), az = Mathf.Clamp((int)(cz / Size * (ar - 1)), 0, ar - 1);
                    if (al[az, ax, 0] < 0.55f) continue;
                    float h0 = WorldHeight(t, cx, cz);
                    if (h0 < 4.2f || h0 > 160f || NormalY(t, cx, cz) < 0.86f || LakeD(cx, cz) < 1.25f) continue;
                    float forest = ForestMask(cx, cz);
                    for (int p = 0; p < kinds.Length; p++)
                    {
                        var k = kinds[p];
                        float habitat = Mathf.Max(k.minHabitat, k.meadow ? 1f - Smooth(0.3f, 0.6f, forest) : Smooth(0.3f, 0.55f, forest));
                        float cluster = P(cx * k.clusterScale + p * 13.1f, cz * k.clusterScale + p * 7.3f);
                        if (cluster < 0.48f || rnd.NextDouble() > k.chance * habitat) continue;
                        int count = 1 + rnd.Next(k.maxCount);
                        for (int c = 0; c < count; c++)
                        {
                            float x = cx + ((float)rnd.NextDouble() - 0.5f) * cell, z = cz + ((float)rnd.NextDouble() - 0.5f) * cell;
                            pos.Add(new Vector3(x, WorldHeight(t, x, z) - 0.03f, z));
                            yaw.Add((float)rnd.NextDouble() * 360f);
                            scale.Add((0.8f + 0.5f * (float)rnd.NextDouble()) * k.scaleMul);
                            kind.Add((byte)p);
                        }
                    }
                }
            data.positions = pos.ToArray(); data.yaw = yaw.ToArray(); data.scale = scale.ToArray(); data.kind = kind.ToArray();
        }

        // ---------------- water ----------------

        static Texture2D BakeDepthMap(Terrain t, string name, Vector2 min, float span, int res, float level)
        {
            var img = new Texture2D(res, res, TextureFormat.RGBA32, false, true);
            for (int zi = 0; zi < res; zi++)
                for (int xi = 0; xi < res; xi++)
                {
                    float x = min.x + (xi + 0.5f) / res * span, z = min.y + (zi + 0.5f) / res * span;
                    float inside = x >= 0 && z >= 0 && x <= Size && z <= Size ? 1 : 0;
                    float depth = inside > 0 ? level - WorldHeight(t, x, z) : 7f;
                    float v = Mathf.Clamp01(depth / 16f + 0.5f);
                    img.SetPixel(xi, zi, new Color(v, v, v, 1));
                }
            img.Apply();
            string p = Gen + "/" + name + ".png";
            File.WriteAllBytes(p, img.EncodeToPNG());
            Object.DestroyImmediate(img);
            AssetDatabase.ImportAsset(p);
            var ti = (TextureImporter)AssetImporter.GetAtPath(p);
            ti.sRGBTexture = false; ti.mipmapEnabled = false; ti.wrapMode = TextureWrapMode.Clamp; ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.npotScale = TextureImporterNPOTScale.None; ti.maxTextureSize = 512;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }

        static GameObject Quad(string name, float half, Material mat)
        {
            var mesh = new Mesh { name = name };
            mesh.vertices = new[] { new Vector3(-half, 0, -half), new Vector3(half, 0, -half), new Vector3(-half, 0, half), new Vector3(half, 0, half) };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(half * 2, 1, half * 2));
            AssetDatabase.DeleteAsset(Gen + "/" + name + ".asset");
            AssetDatabase.CreateAsset(mesh, Gen + "/" + name + ".asset");
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            return go;
        }

        // Every water parameter set explicitly and saved at once: importing the next baked map reloads unsaved materials from disk.
        static void WaterDefaults(Material mat)
        {
            mat.SetFloat("_DepthRange", 16f); mat.SetFloat("_Absorption", 0.62f); mat.SetFloat("_Detail", 1f);
            mat.SetColor("_ShallowColor", new Color(0.09f, 0.50f, 0.52f)); mat.SetColor("_DeepColor", new Color(0.012f, 0.085f, 0.165f));
            mat.SetColor("_LakeShallow", new Color(0.14f, 0.17f, 0.11f)); mat.SetColor("_LakeDeep", new Color(0.02f, 0.035f, 0.03f));
            mat.SetColor("_FoamColor", new Color(0.86f, 0.90f, 0.91f)); mat.SetColor("_SkyColor", new Color(0.45f, 0.65f, 0.85f));
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssetIfDirty(mat);
        }

        public static GameObject Sea(Terrain t, Material mat)
        {
            // 2 m per texel over the island; beyond it the clamped border reads as open deep sea
            var map = BakeDepthMap(t, "SeaDepthMap", Vector2.zero, Size, 350, 0f);
            mat.SetTexture("_ShoreMap", map);
            mat.SetVector("_ShoreRect", new Vector4(0, 0, 1f / Size, 1f / Size));
            mat.SetFloat("_Calm", 0f);
            WaterDefaults(mat);
            var go = Quad("SeaQuad", 1400f, mat);
            go.name = "Sea";
            go.AddComponent<Wilds.OceanFollow>();
            return go;
        }

        public static GameObject LakeWater(Terrain t, Material mat)
        {
            const float ext = 40f;
            var min = Lake - new Vector2(ext, ext);
            var map = BakeDepthMap(t, "LakeDepthMap", min, ext * 2f, 128, LakeLevel);
            mat.SetTexture("_ShoreMap", map);
            mat.SetVector("_ShoreRect", new Vector4(min.x, min.y, 1f / (ext * 2f), 1f / (ext * 2f)));
            mat.SetFloat("_Calm", 1f);
            WaterDefaults(mat);
            var go = Quad("LakeQuad", ext, mat);
            go.name = "Lake";
            go.transform.position = new Vector3(Lake.x, LakeLevel, Lake.y);
            return go;
        }
    }
}
