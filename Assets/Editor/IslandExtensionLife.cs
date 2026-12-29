using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Wilds -> Vida de Island_Extension: the spruces (AlpineSpruce), alpine rocks and, through AlpineGround, the soil paint, logs, grass and
    /// flowers of the valley, placed by rules read from the terrain (heights are never written).
    /// Idempotent: of the trees only what is west of x = 0 is replaced, and the rocks and ground cover live in their own
    /// CoverFields, so Island's data is not changed. It re-scatters the rocks: run Wilds/Tierra húmeda del valle after it.
    /// Phase 3B rewrites TreeField.asset with the island alone: run this again after it.
    /// </summary>
    public static class IslandExtensionLife
    {
        const string ScenePath = "Assets/Scenes/Main.unity";
        const string RockDataPath = "Assets/Art/Generated/RocksExtension.asset";
        const string Rocks = "Assets/Art/Imported/Alpine/Rocks";
        const string RockFieldName = "Rocks_Extension";

        internal static readonly Vector2 PoolCentre = new Vector2(-614f, 408f);
        internal const float SnowFreeTop = 82f;              // the shader's snow starts at 98 m: no tree comes near it

        // ------------------------------------------------------------------ what the rules read
        internal class Ground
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
            /// <summary>Paint weight: 0 pebbles, 1 meadow, 2 rock, 3 wet gravel and soil.</summary>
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

        internal class Scatter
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
            AlpineSpruce.Plant(g, report);
            PlaceRocks(g, path, report);
            AlpineGround.Populate(terrain, report);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return report.ToString();
        }

        [System.Serializable] class ValleyPath { public float[] x, z; }
        internal static Vector2[] ReadPath()
        {
            var p = JsonUtility.FromJson<ValleyPath>(File.ReadAllText("Assets/Art/Generated/Island_Extension_RiverPath.json"));
            var v = new Vector2[p.x.Length];
            for (int i = 0; i < v.Length; i++) v[i] = new Vector2(p.x[i], p.z[i]);
            return v;
        }

        // ------------------------------------------------------------------ rocks
        static void PlaceRocks(Ground g, Vector2[] path, StringBuilder report)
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
        }

        // ------------------------------------------------------------------ assets and scene objects
        internal static CoverFieldData LoadOrCreate(string path)
        {
            var d = AssetDatabase.LoadAssetAtPath<CoverFieldData>(path);
            if (d == null) { d = ScriptableObject.CreateInstance<CoverFieldData>(); AssetDatabase.CreateAsset(d, path); }
            return d;
        }

        internal static CoverField Field(string name)
        {
            var go = GameObject.Find(name);
            if (go == null) go = new GameObject(name);
            return go.TryGetComponent(out CoverField f) ? f : go.AddComponent<CoverField>();
        }
    }
}
