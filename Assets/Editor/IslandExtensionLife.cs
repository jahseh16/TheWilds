using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Wilds -> Vida de Island_Extension: the conifers, alpine rocks, grass and flowers of the valley, placed by rules read
    /// from the terrain (read only: heights and painting are never written).
    /// Idempotent: trees are appended to TreeField.asset after the island's (only what is west of x = 0 is replaced), and the
    /// rocks and ground cover live in their own CoverFields, so Island's data is not changed.
    /// Phase 3B rewrites TreeField.asset with the island alone: run this again after it.
    /// </summary>
    public static class IslandExtensionLife
    {
        const string ScenePath = "Assets/Scenes/Main.unity";
        const string TreeDataPath = "Assets/Art/Generated/TreeField.asset";
        const string RockDataPath = "Assets/Art/Generated/RocksExtension.asset";
        const string CoverDataPath = "Assets/Art/Generated/CoverExtension.asset";
        const string Mats = "Assets/Art/Materials";
        const string Rocks = "Assets/Art/Imported/Alpine/Rocks";
        const string Flowers = "Assets/Art/Imported/Alpine/Flowers";
        const string RockFieldName = "Rocks_Extension", CoverFieldName = "GroundCover_Extension";

        // TreeField kinds (Phase3B order)
        const int Pine0 = 2, Pine1 = 3, Spruce0 = 4, Spruce1 = 5, SapBeech = 8, SapSpruce = 9;

        static readonly Vector2 PoolCentre = new Vector2(-614f, 408f);
        const float SnowFreeTop = 82f;              // the shader's snow starts at 98 m: no tree comes near it

        // ------------------------------------------------------------------ what the rules read
        class Ground
        {
            public Terrain t; public TerrainData td; public Vector3 o; public float[,,] alpha; public int aw, ah;
            const float Cell = 2f;
            const int N = 351;                       // 700 m / 2 m + 1
            readonly float[] river = new float[N * N], cliff = new float[N * N];

            public Ground(Terrain terrain, Vector2[] path)
            {
                t = terrain; td = t.terrainData; o = t.transform.position;
                aw = td.alphamapWidth; ah = td.alphamapHeight; alpha = td.GetAlphamaps(0, 0, aw, ah);
                for (int i = 0; i < N * N; i++) { river[i] = 1e4f; cliff[i] = 1e4f; }
                for (int z = 0; z < N; z++)
                    for (int x = 0; x < N; x++)
                    {
                        var p = new Vector2(o.x + x * Cell, o.z + z * Cell);
                        float best = 1e8f;
                        for (int i = 0; i < path.Length; i += 2) best = Mathf.Min(best, (path[i] - p).sqrMagnitude);
                        river[z * N + x] = Mathf.Sqrt(best);
                        if (Slope(p.x, p.y) > 48f && Height(p.x, p.y) > 2f) cliff[z * N + x] = 0f;
                    }
                // chamfer distance to the nearest rock face
                const float S = Cell, D = Cell * 1.414f;
                for (int z = 1; z < N; z++)
                    for (int x = 1; x < N - 1; x++)
                        cliff[z * N + x] = Mathf.Min(cliff[z * N + x], Mathf.Min(Mathf.Min(cliff[z * N + x - 1] + S, cliff[(z - 1) * N + x] + S), Mathf.Min(cliff[(z - 1) * N + x - 1] + D, cliff[(z - 1) * N + x + 1] + D)));
                for (int z = N - 2; z >= 0; z--)
                    for (int x = N - 2; x > 0; x--)
                        cliff[z * N + x] = Mathf.Min(cliff[z * N + x], Mathf.Min(Mathf.Min(cliff[z * N + x + 1] + S, cliff[(z + 1) * N + x] + S), Mathf.Min(cliff[(z + 1) * N + x + 1] + D, cliff[(z + 1) * N + x - 1] + D)));
            }

            int Index(float x, float z) => Mathf.Clamp(Mathf.RoundToInt((z - o.z) / Cell), 0, N - 1) * N + Mathf.Clamp(Mathf.RoundToInt((x - o.x) / Cell), 0, N - 1);
            public float River(float x, float z) => river[Index(x, z)];
            public float Cliff(float x, float z) => cliff[Index(x, z)];
            public float Height(float x, float z) => t.SampleHeight(new Vector3(x, 0f, z)) + o.y;
            public Vector3 Normal(float x, float z) => td.GetInterpolatedNormal((x - o.x) / td.size.x, (z - o.z) / td.size.z);
            public float Slope(float x, float z) => Vector3.Angle(Normal(x, z), Vector3.up);
            /// <summary>Paint weight: 0 pebbles, 1 alpine grass, 2 rock, 3 scree.</summary>
            public float Paint(float x, float z, int layer) =>
                alpha[Mathf.Clamp((int)((z - o.z) / td.size.z * ah), 0, ah - 1), Mathf.Clamp((int)((x - o.x) / td.size.x * aw), 0, aw - 1), layer];

            /// <summary>The valley's middle line (the relief was drawn around it).</summary>
            public static float Axis(float x)
            {
                float[] xs = { -700, -560, -400, -250, -100, 0 }, zs = { 370, 362, 338, 356, 348, 345 };
                for (int i = 1; i < xs.Length; i++) if (x <= xs[i]) return Mathf.Lerp(zs[i - 1], zs[i], Mathf.InverseLerp(xs[i - 1], xs[i], x));
                return zs[zs.Length - 1];
            }

            /// <summary>True on the slopes that look into the valley: no ridge between the point and the valley floor.</summary>
            public bool FacesValley(float x, float z)
            {
                float ax = Mathf.Max(x, -520f);        // at the head of the valley, look down it rather than across the corner
                var from = new Vector2(x, z); var to = new Vector2(ax, Axis(ax));
                float len = Vector2.Distance(from, to), top = Height(x, z) + 10f;
                for (float d = 6f; d < len; d += 6f) { var p = Vector2.Lerp(from, to, d / len); if (Height(p.x, p.y) > top) return false; }
                return true;
            }
        }

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
        static float Noise(float x, float z, float scale, float seed) => Mathf.PerlinNoise(x / scale + seed, z / scale + seed * 1.7f);

        class Scatter
        {
            public readonly List<Vector3> pos = new List<Vector3>(); public readonly List<float> yaw = new List<float>(), scale = new List<float>();
            public readonly List<byte> kind = new List<byte>(); public readonly List<Quaternion> rot = new List<Quaternion>();
            public void Add(Vector3 p, float y, float s, int k, Quaternion q) { pos.Add(p); yaw.Add(y); scale.Add(s); kind.Add((byte)k); rot.Add(q); }
            public void Fill(CoverFieldData d) { d.positions = pos.ToArray(); d.yaw = yaw.ToArray(); d.scale = scale.ToArray(); d.kind = kind.ToArray(); d.rotation = rot.ToArray(); }
        }

        [MenuItem("Wilds/Vida de Island_Extension (árboles, rocas, pasto)")]
        public static void Menu() => Debug.Log(Apply());

        public static string Apply()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var terrain = RiverSplineBuilder.ValleyTerrain();
            if (terrain == null) return "Vida: no Island_Extension in the scene.";
            var path = ReadPath();
            var g = new Ground(terrain, path);
            var report = new StringBuilder();
            var trees = PlaceTrees(g, report);
            var rocks = PlaceRocks(g, path, report);
            PlaceCover(g, trees, rocks, report);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return report.ToString();
        }

        [System.Serializable] class ValleyPath { public float[] x, z; }
        static Vector2[] ReadPath()
        {
            var p = JsonUtility.FromJson<ValleyPath>(File.ReadAllText("Assets/Art/Generated/Island_Extension_RiverPath.json"));
            var v = new Vector2[p.x.Length];
            for (int i = 0; i < v.Length; i++) v[i] = new Vector2(p.x[i], p.z[i]);
            return v;
        }

        // ------------------------------------------------------------------ trees
        static List<Vector3> PlaceTrees(Ground g, StringBuilder report)
        {
            var data = AssetDatabase.LoadAssetAtPath<TreeFieldData>(TreeDataPath);
            var rnd = new System.Random(7710);
            float R() => (float)rnd.NextDouble();

            var pos = new List<Vector3>(); var yaw = new List<float>(); var scale = new List<float>(); var kind = new List<byte>();
            for (int i = 0; i < data.positions.Length; i++)
                if (data.positions[i].x >= 0f) { pos.Add(data.positions[i]); yaw.Add(data.yaw[i]); scale.Add(data.scale[i]); kind.Add(data.kind[i]); }
            int island = pos.Count;

            var placed = new List<Vector3>(); var radius = new List<float>();
            var grid = new Dictionary<long, List<int>>();
            long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
            bool Clear(float x, float z, float r)
            {
                int gx = Mathf.FloorToInt(x / 4f), gz = Mathf.FloorToInt(z / 4f);
                for (int ox = -2; ox <= 2; ox++) for (int oz = -2; oz <= 2; oz++)
                    if (grid.TryGetValue(Key(gx + ox, gz + oz), out var list))
                        foreach (var i in list)
                        {
                            float need = (r + radius[i]) * 0.5f, dx = placed[i].x - x, dz = placed[i].z - z;
                            if (dx * dx + dz * dz < need * need) return false;
                        }
                return true;
            }
            void Add(float x, float z, int k, float s, float r)
            {
                // the lowest ground around the trunk: no root in the air on a slope
                float y = g.Height(x, z), d = 0.4f * s;
                y = Mathf.Min(y, Mathf.Min(Mathf.Min(g.Height(x + d, z), g.Height(x - d, z)), Mathf.Min(g.Height(x, z + d), g.Height(x, z - d))));
                var p = new Vector3(x, y - 0.05f, z);
                pos.Add(p); yaw.Add(R() * 360f); scale.Add(s); kind.Add((byte)k);
                placed.Add(p); radius.Add(r * s);
                long key = Key(Mathf.FloorToInt(x / 4f), Mathf.FloorToInt(z / 4f));
                if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<int>();
                list.Add(placed.Count - 1);
            }
            bool Ok(float x, float z, float h, float bank)
            {
                if (h < 1.5f || h > SnowFreeTop || g.Slope(x, z) > 37f) return false;
                if (g.River(x, z) < bank || Vector2.Distance(new Vector2(x, z), PoolCentre) < 19f) return false;
                if (g.Paint(x, z, 2) > 0.4f || g.Paint(x, z, 0) > 0.25f) return false;
                return g.FacesValley(x, z);
            }
            // 0..1: how wooded this spot is
            float Density(float x, float z, float h)
            {
                float slope = g.Slope(x, z), river = g.River(x, z);
                float wall = 1f - Smooth(12f, 42f, g.Cliff(x, z));                       // the foot of the walls: hides the grass-to-rock edge
                float flank = Smooth(7f, 15f, slope) * 0.8f;                             // lower and middle slopes
                float clumps = Mathf.Lerp(0.15f, 1f, Smooth(0.34f, 0.56f, Noise(x, z, 55f, 41f) * 0.7f + Noise(x, z, 19f, 7f) * 0.3f));
                float forest = Mathf.Max(wall, flank) * clumps;
                float grove = Smooth(0.60f, 0.70f, Noise(x, z, 38f, 13f)) * 0.55f;       // copses on the meadow, open ground between
                float d = Mathf.Max(forest, grove);
                d *= 1f - Smooth(58f, SnowFreeTop, h);                                   // the forest thins out below the snow
                if (river < 34f) d *= Mathf.Lerp(0.08f, 1f, Smooth(11f, 34f, river));    // clear banks to walk along
                if (slope < 11f && Mathf.Abs(z - Ground.Axis(x)) < 34f) d *= 0.3f;       // the line of sight up the valley
                if (g.Paint(x, z, 3) > 0.5f) d *= 0.35f;                                 // few on the debris cones
                return d;
            }

            int[] per = new int[12];
            const int MaxBig = 1900;
            for (int c = 0, n = 0; c < 260000 && n < MaxBig; c++)
            {
                float x = -696f + R() * 690f, z = 4f + R() * 692f;
                float h = g.Height(x, z);
                if (h < 1.5f || h > SnowFreeTop) continue;
                if (R() > Density(x, z, h) || !Ok(x, z, h, 11f)) continue;
                bool spruce = R() < 0.55f;                                              // spruce-led, pines in between
                int k = spruce ? (R() < 0.6f ? Spruce0 : Spruce1) : (R() < 0.55f ? Pine0 : Pine1);
                float s = (0.80f + 0.36f * R()) * Mathf.Lerp(1f, 0.65f, Smooth(48f, SnowFreeTop, h));
                float spacing = spruce ? 4.8f : 5.6f;
                if (!Clear(x, z, spacing * s)) continue;
                Add(x, z, k, s, spacing); per[k]++; n++;
            }
            // young trees: the rims of the groves and of the forest, and a few on the open banks
            for (int c = 0, n = 0; c < 200000 && n < 420; c++)
            {
                float x = -696f + R() * 690f, z = 4f + R() * 692f;
                float h = g.Height(x, z), d = Density(x, z, h);
                bool bankTree = g.River(x, z) < 24f && R() < 0.04f;
                if (!bankTree && (d < 0.06f || R() > 0.6f - 0.4f * d)) continue;
                if (!Ok(x, z, h, 9f)) continue;
                int k = R() < (bankTree ? 0.5f : 0.9f) ? SapSpruce : SapBeech;
                float s = 0.65f + 0.6f * R();
                if (!Clear(x, z, 2.6f * s)) continue;
                Add(x, z, k, s, 2.6f); per[k]++; n++;
            }

            data.positions = pos.ToArray(); data.yaw = yaw.ToArray(); data.scale = scale.ToArray(); data.kind = kind.ToArray();
            EditorUtility.SetDirty(data);
            report.AppendLine($"Árboles: isla {island} (sin cambios), extensión {placed.Count} = pino {per[Pine0] + per[Pine1]}, abeto {per[Spruce0] + per[Spruce1]}, abeto joven {per[SapSpruce]}, haya joven {per[SapBeech]}.");
            return placed;
        }

        // ------------------------------------------------------------------ rocks
        static List<Vector3> PlaceRocks(Ground g, Vector2[] path, StringBuilder report)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Rocks + "/Rock_Alpine.mat");
            var kinds = new CoverField.Kind[7];
            for (int i = 0; i < 7; i++)
                kinds[i] = new CoverField.Kind
                {
                    name = "Rock_Alpine_" + (i + 1), material = mat, radius = 170f, farFrom = 28f,
                    mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Rocks + "/Meshes/Rock_Alpine_" + (i + 1) + "_LOD0.asset"),
                    farMesh = AssetDatabase.LoadAssetAtPath<Mesh>(Rocks + "/Meshes/Rock_Alpine_" + (i + 1) + "_LOD1.asset"),
                };

            var rnd = new System.Random(4021);
            float R() => (float)rnd.NextDouble();
            var sc = new Scatter();
            var boxes = new List<(Vector3 p, Quaternion q, Vector3 size, Vector3 centre, float s)>();
            void Rock(float x, float z, float s, float sink)
            {
                int k = rnd.Next(7);
                var b = kinds[k].mesh.bounds;
                var n = g.Normal(x, z);
                float turn = R() * 360f;
                var q = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, n), 0.75f) * Quaternion.Euler(0f, turn, 0f);
                var p = new Vector3(x, g.Height(x, z) - (b.min.y + b.size.y * sink) * s, z);
                sc.Add(p, turn, s, k, q);
                if (b.size.y * (1f - sink) * s > 0.6f) boxes.Add((p, q, b.size * 0.8f, b.center, s));
            }
            float Size() { float r = R(); return r < 0.68f ? 0.22f + 0.38f * R() : r < 0.94f ? 0.65f + 0.45f * R() : 1.2f + 0.6f * R(); }

            // the banks: loose clusters on both sides, now and then a boulder in the current
            float walked = 0f, stream = 0f;
            for (int i = 1; i < path.Length; i++)
            {
                float step = Vector2.Distance(path[i], path[i - 1]); walked += step; stream += step;
                if (walked < 5f) continue;
                walked = 0f;
                if (g.Height(path[i].x, path[i].y) < 0.6f) continue;
                var d = (path[Mathf.Min(i + 4, path.Length - 1)] - path[Mathf.Max(i - 4, 0)]).normalized;
                var across = new Vector2(d.y, -d.x);
                for (int side = -1; side <= 1; side += 2)
                {
                    if (R() > 0.7f) continue;
                    int many = 1 + rnd.Next(4);
                    for (int m = 0; m < many; m++)
                    {
                        var p = path[i] + across * (side * (5.4f + R() * 2.8f)) + d * (R() * 5f - 2.5f);
                        if (Vector2.Distance(p, PoolCentre) > 13f) Rock(p.x, p.y, Size(), 0.22f);
                    }
                }
                if (stream > 28f && Vector2.Distance(path[i], PoolCentre) > 16f)
                {
                    stream = 0f;
                    var p = path[i] + across * (R() * 7f - 3.5f);
                    Rock(p.x, p.y, 0.7f + 0.6f * R(), 0.2f);
                }
            }
            int banks = sc.pos.Count;
            // the pool's rim (the lip it spills over, to the east, stays open)
            for (int i = 0; i < 60; i++)
            {
                float a = R() * Mathf.PI * 2f;
                if (Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, 0f)) < 35f) continue;
                float r = 10.2f + R() * 3.2f;
                Rock(PoolCentre.x + Mathf.Cos(a) * r, PoolCentre.y + Mathf.Sin(a) * r, i % 9 == 0 ? 1.2f + 0.6f * R() : Size(), 0.25f);
            }
            int rim = sc.pos.Count - banks;
            // the debris cones: rock fall sorts itself, the big blocks come to rest at the foot
            for (int c = 0, n = 0; c < 200000 && n < 260; c++)
            {
                float x = -690f + R() * 680f, z = 30f + R() * 640f;
                if (g.Paint(x, z, 3) < 0.55f || !g.FacesValley(x, z)) continue;
                float slope = g.Slope(x, z), h = g.Height(x, z);
                if (slope > 33f || h < 2f || h > 70f || g.River(x, z) < 9f) continue;
                float foot = 1f - Smooth(8f, 26f, slope);
                if (R() > 0.25f + 0.75f * foot) continue;
                Rock(x, z, R() < foot * 0.45f ? 1.0f + 0.9f * R() : 0.3f + 0.6f * R(), 0.28f);
                n++;
            }
            int cones = sc.pos.Count - banks - rim;
            // a few erratic blocks on the meadows
            for (int c = 0, n = 0; c < 20000 && n < 28; c++)
            {
                float x = -560f + R() * 520f, z = 230f + R() * 240f;
                if (g.Slope(x, z) > 9f || g.Paint(x, z, 1) < 0.6f || g.River(x, z) < 14f) continue;
                Rock(x, z, 1.0f + 1.0f * R(), 0.35f);
                if (R() < 0.6f) Rock(x + 1.4f + R(), z + R() * 2f - 1f, 0.3f + 0.3f * R(), 0.25f);
                n++;
            }

            var data = LoadOrCreate(RockDataPath);
            sc.Fill(data); EditorUtility.SetDirty(data);
            var field = Field(RockFieldName);
            field.data = data; field.kinds = kinds; field.viewCamera = Camera.main;
            field.chunkSize = 32f; field.radiusScale = 1f; field.ditherFraction = 0.12f; field.shrinkFraction = 0.06f;
            EditorUtility.SetDirty(field);

            // only the blocks you cannot step over are solid
            var old = field.transform.Find("Colliders");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var root = new GameObject("Colliders"); root.transform.SetParent(field.transform, false);
            foreach (var b in boxes)
            {
                var go = new GameObject("RockCollider"); go.transform.SetParent(root.transform, false);
                go.transform.SetPositionAndRotation(b.p, b.q); go.transform.localScale = Vector3.one * b.s;
                var col = go.AddComponent<BoxCollider>(); col.center = b.centre; col.size = b.size;
                go.isStatic = true;
            }
            report.AppendLine($"Rocas: {sc.pos.Count} = orillas y cauce {banks}, poza {rim}, conos {cones}, pradera {sc.pos.Count - banks - rim - cones}; {boxes.Count} con colisión.");
            return sc.pos;
        }

        // ------------------------------------------------------------------ grass, flowers, ferns
        static void PlaceCover(Ground g, List<Vector3> trees, List<Vector3> rocks, StringBuilder report)
        {
            Mesh Card(string path) => AssetDatabase.LoadAssetAtPath<Mesh>(path);
            CoverField.Kind Kind(string name, string mesh, Material m, float radius) => new CoverField.Kind { name = name, mesh = Card(mesh), material = m, radius = radius };
            var olive = new Color(0.90f, 0.93f, 0.72f);
            var kinds = new[]
            {
                Kind("grass_01", "Assets/Art/Generated/Card_grass_01.asset", GrassMaterial("grass_01", olive), 44f),
                Kind("grass_02", "Assets/Art/Generated/Card_grass_02.asset", GrassMaterial("grass_02", olive), 38f),
                Kind("grass_03", "Assets/Art/Generated/Card_grass_03.asset", GrassMaterial("grass_03", new Color(0.92f, 0.90f, 0.76f)), 44f),
                Kind("genciana", Flowers + "/Card_genciana.asset", AssetDatabase.LoadAssetAtPath<Material>(Flowers + "/genciana.mat"), 32f),
                Kind("edelweiss", Flowers + "/Card_edelweiss.asset", AssetDatabase.LoadAssetAtPath<Material>(Flowers + "/edelweiss.mat"), 30f),
                Kind("flor_amarilla", Flowers + "/Card_flor_amarilla.asset", AssetDatabase.LoadAssetAtPath<Material>(Flowers + "/flor_amarilla.mat"), 38f),
                Kind("helecho", Flowers + "/Card_helecho_montana.asset", AssetDatabase.LoadAssetAtPath<Material>(Flowers + "/helecho_montana.mat"), 46f),
            };

            var rnd = new System.Random(5150);
            float R() => (float)rnd.NextDouble();
            var sc = new Scatter();
            int[] per = new int[kinds.Length];
            bool Plant(float x, float z, int k, float s, float bank)
            {
                if (x < -698f || x > -2f || z < 2f || z > 698f) return false;
                float h = g.Height(x, z);
                if (h < 1.0f || h > 80f || g.River(x, z) < bank || Vector2.Distance(new Vector2(x, z), PoolCentre) < 13f) return false;
                var n = g.Normal(x, z);
                if (n.y < 0.80f) return false;
                float turn = R() * 360f;
                var q = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, n), 0.6f) * Quaternion.Euler(0f, turn, 0f);
                sc.Add(new Vector3(x, h - 0.03f, z), turn, s, k, q); per[k]++;
                return true;
            }

            // grass: a jittered grid over the painted meadow, in patches
            const float Cell = 1.3f;
            for (float cz = 2f; cz < 698f; cz += Cell)
                for (float cx = -698f; cx < -2f; cx += Cell)
                {
                    float x = cx + R() * Cell, z = cz + R() * Cell;
                    if (g.Paint(x, z, 1) < 0.45f) continue;
                    float patch = Smooth(0.34f, 0.60f, Noise(x, z, 11f, 3f));
                    if (R() > Mathf.Lerp(0.06f, 0.75f, patch) || !g.FacesValley(x, z)) continue;
                    float dry = Noise(x, z, 27f, 19f);
                    int k = dry > 0.62f && R() < 0.7f ? 2 : R() < 0.14f ? 1 : 0;
                    Plant(x, z, k, k == 0 ? 1.5f + R() * 1.1f : k == 1 ? 1.0f + R() * 0.7f : 0.9f + R() * 0.7f, 6.2f);
                }

            // clumps of one flower: centres chosen by the ground, plants gathered round them
            void Clumps(int k, int clumps, int least, int most, float spread, System.Func<float, float, bool> where)
            {
                for (int c = 0, n = 0; c < 200000 && n < clumps; c++)
                {
                    float x = -660f + R() * 650f, z = 100f + R() * 500f;
                    if (!where(x, z) || !g.FacesValley(x, z)) continue;
                    int many = least + rnd.Next(most - least + 1), done = 0;
                    for (int m = 0; m < many; m++)
                    {
                        float a = R() * 6.283f, d = Mathf.Sqrt(R()) * spread;
                        if (Plant(x + Mathf.Cos(a) * d, z + Mathf.Sin(a) * d, k, 0.85f + 0.5f * R(), 6.0f)) done++;
                    }
                    if (done > 0) n++;
                }
            }
            bool Meadow(float x, float z) => g.Paint(x, z, 1) > 0.6f && g.Slope(x, z) < 24f;
            Clumps(5, 190, 6, 16, 3.0f, (x, z) => Meadow(x, z) && Noise(x, z, 31f, 5f) > 0.45f);                 // globeflower: damp meadow
            Clumps(3, 130, 5, 14, 2.2f, (x, z) => Meadow(x, z) && (g.River(x, z) < 30f || g.Cliff(x, z) < 40f));    // gentian: banks and slopes
            Clumps(4, 90, 4, 10, 1.8f, (x, z) => g.Slope(x, z) < 34f && g.Height(x, z) > 9f && (g.Paint(x, z, 3) > 0.3f || g.Paint(x, z, 2) > 0.15f));   // edelweiss: stony ground

            // some flowers gathered against the rocks by the water and on the meadows
            foreach (var r in rocks)
                if (R() < 0.16f)
                {
                    int k = R() < 0.5f ? 3 : 5;
                    for (int m = 0; m < 3; m++) Plant(r.x + R() * 2.4f - 1.2f, r.z + R() * 2.4f - 1.2f, k, 0.8f + 0.4f * R(), 5.8f);
                }

            // ferns: in the shade round the trees at the forest's edge
            foreach (var t in trees)
            {
                if (R() > 0.55f || g.Paint(t.x, t.z, 1) < 0.35f) continue;
                int many = 1 + rnd.Next(3);
                for (int m = 0; m < many; m++)
                {
                    float a = R() * 6.283f, d = 1.4f + R() * 2.8f;
                    Plant(t.x + Mathf.Cos(a) * d, t.z + Mathf.Sin(a) * d, 6, 0.6f + 0.6f * R(), 7f);
                }
            }

            var data = LoadOrCreate(CoverDataPath);
            sc.Fill(data); EditorUtility.SetDirty(data);
            var field = Field(CoverFieldName);
            field.data = data; field.kinds = kinds; field.viewCamera = Camera.main;
            field.chunkSize = 16f; field.radiusScale = 1f; field.ditherFraction = 0.4f; field.shrinkFraction = 0.15f;
            EditorUtility.SetDirty(field);
            var sb = new StringBuilder();
            for (int i = 0; i < kinds.Length; i++) sb.Append(kinds[i].name).Append(' ').Append(per[i]).Append(", ");
            report.AppendLine($"Cobertura: {sc.pos.Count} = {sb.ToString().TrimEnd(' ', ',')}.");
        }

        // ------------------------------------------------------------------ assets and scene objects
        static Material GrassMaterial(string card, Color tint)
        {
            string path = Mats + "/Alpine_" + card + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(AssetDatabase.LoadAssetAtPath<Material>(Mats + "/Cover_" + card + ".mat"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", tint);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static CoverFieldData LoadOrCreate(string path)
        {
            var d = AssetDatabase.LoadAssetAtPath<CoverFieldData>(path);
            if (d == null) { d = ScriptableObject.CreateInstance<CoverFieldData>(); AssetDatabase.CreateAsset(d, path); }
            return d;
        }

        static CoverField Field(string name)
        {
            var go = GameObject.Find(name);
            if (go == null) go = new GameObject(name);
            return go.TryGetComponent(out CoverField f) ? f : go.AddComponent<CoverField>();
        }
    }
}
