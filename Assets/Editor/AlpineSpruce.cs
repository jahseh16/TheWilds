using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Ground = Wilds.EditorTools.IslandExtensionLife.Ground;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Wilds -> Abetos alpinos de Island_Extension: the three spruces built by Tools/abetos/make.py (one 1024 atlas, one
    /// material per LOD) and their planting. Every tree west of x = 0 in TreeField.asset is replaced; the island's are kept
    /// as they are. Only trees change: no terrain heights or paint, no rocks, no ground cover, no sky.
    /// Phase 3B rewrites TreeField.asset and the TreeField kinds with the island alone: run this again after it.
    /// </summary>
    public static class AlpineSpruce
    {
        const string ScenePath = "Assets/Scenes/Main.unity";
        const string TreeDataPath = "Assets/Art/Generated/TreeField.asset";
        const string AtlasPath = "Assets/Art/Imported/Alpine/Spruce/Abeto_Atlas.png";
        const string MeshSource = "ASSETS_DESCARGADOS_REVISION/ABETOS_CC0/mallas";     // only needed to rebuild the meshes
        const string MeshDir = "Assets/Art/Generated/Trees/Alpine";
        const string Mats = "Assets/Art/Materials";
        const string PrefabDir = "Assets/Prefabs";
        const string Sapling = "Abeto_Brote";
        const float Cutoff = 0.45f, SaplingRange = 70f;

        static readonly string[] Names = { "Abeto_A", "Abeto_B", "Abeto_C" };
        static readonly float[] Heights = { 19f, 14f, 8f };
        static readonly float[] Spacing = { 3.6f, 3.4f, 2.5f };       // metres between trunks at scale 1

        static readonly Vector2 SightFrom = new Vector2(-520f, 368f);   // the view from the valley into the pool stays open

        [MenuItem("Wilds/Abetos alpinos de Island_Extension")]
        public static void Menu() => Debug.Log(Apply());

        public static string Apply()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var terrain = RiverSplineBuilder.ValleyTerrain();
            if (terrain == null) return "Abetos: no Island_Extension in the scene.";
            var report = new StringBuilder();
            report.AppendLine(BuildKinds());
            Plant(new Ground(terrain, IslandExtensionLife.ReadPath()), report);
            AssetDatabase.SaveAssets();
            ForestMaskBaker.Bake(terrain);            // the island's mask is left as it is
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return report.ToString();
        }

        // ------------------------------------------------------------------ assets: atlas, meshes, materials, prefabs
        static void ImportAtlas()
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(AtlasPath);
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = true;
            ti.mipMapsPreserveCoverage = true;               // without it the needles thin out to nothing in the small mips
            ti.alphaTestReferenceValue = Cutoff;             // must match the materials' _Cutoff
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Bilinear;
            ti.anisoLevel = 2;
            ti.maxTextureSize = 1024;
            var android = ti.GetPlatformTextureSettings("Android");
            android.overridden = true; android.maxTextureSize = 1024; android.format = TextureImporterFormat.ASTC_6x6;
            ti.SetPlatformTextureSettings(android);
            ti.SaveAndReimport();
        }

        static Mesh LoadMesh(string name)
        {
            string asset = MeshDir + "/" + name + ".asset", source = MeshSource + "/" + name + ".mesh";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(asset);
            if (!File.Exists(source))
                return existing != null ? existing : throw new System.Exception("Abetos: missing " + source + " (run Tools/abetos/make.py)");
            var mesh = new Mesh { name = name };
            using (var r = new BinaryReader(File.OpenRead(source)))
            {
                int nv = r.ReadInt32(), ni = r.ReadInt32();
                Vector3 V3() => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                var p = new Vector3[nv]; for (int i = 0; i < nv; i++) p[i] = V3();
                var n = new Vector3[nv]; for (int i = 0; i < nv; i++) n[i] = V3();
                var uv = new Vector2[nv]; for (int i = 0; i < nv; i++) uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                var c = new Color32[nv]; for (int i = 0; i < nv; i++) c[i] = new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                var t = new int[ni]; for (int i = 0; i < ni; i++) t[i] = r.ReadInt32();
                mesh.vertices = p; mesh.normals = n; mesh.uv = uv; mesh.colors32 = c; mesh.triangles = t;
            }
            mesh.RecalculateBounds();
            if (existing == null) { AssetDatabase.CreateAsset(mesh, asset); return mesh; }
            existing.Clear();
            EditorUtility.CopySerialized(mesh, existing);       // same GUID: prefab and scene references stay valid
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        static Material Mat(string name, Texture atlas, Vector2 lodIn, Vector2 lodOut)
        {
            string path = Mats + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Wilds/Vegetation")); AssetDatabase.CreateAsset(m, path); }
            m.shader = Shader.Find("Wilds/Vegetation");
            m.SetTexture("_BaseMap", atlas);
            m.SetColor("_BaseColor", Color.white);                  // the dark green is already in the atlas
            m.SetFloat("_Cutoff", Cutoff); m.SetFloat("_Cull", (float)CullMode.Off);
            m.SetFloat("_Wind", 0f);
            m.SetFloat("_FlipBackNormals", 0f);                     // volume normals baked in the mesh
            m.SetFloat("_AOStrength", 1f);
            m.SetFloat("_SunScale", 0.85f); m.SetFloat("_Wrap", 0.35f);
            m.SetFloat("_TransStrength", 0.35f); m.SetFloat("_TransPower", 3.5f);
            m.SetColor("_TransColor", new Color(0.70f, 0.86f, 0.36f));
            m.SetFloat("_TintVar", 0.4f); m.SetColor("_TintLight", new Color(1.10f, 1.08f, 0.92f));
            m.SetVector("_LodIn", new Vector4(lodIn.x, lodIn.y, 0, 0)); m.SetVector("_LodOut", new Vector4(lodOut.x, lodOut.y, 0, 0));
            m.SetFloat("_NoReceive", 1f); m.EnableKeyword("_RECEIVE_SHADOWS_OFF");
            m.renderQueue = (int)RenderQueue.AlphaTest;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Appends the spruce kinds to the TreeField after the island's (their indices never move).</summary>
        static string BuildKinds()
        {
            var field = Object.FindAnyObjectByType<TreeField>();
            if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder("Assets/Art/Generated/Trees", "Alpine");
            ImportAtlas();
            var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath);
            var l0 = Mat("Abeto_L0", atlas, Vector2.zero, new Vector2(LodBands.NearMid, LodBands.NearEnd));
            var l1 = Mat("Abeto_L1", atlas, new Vector2(LodBands.NearStart, LodBands.NearMid), new Vector2(LodBands.FarMid, LodBands.FarEnd));
            var l2 = Mat("Abeto_L2", atlas, new Vector2(LodBands.FarStart, LodBands.FarMid), Vector2.zero);
            var young = Mat(Sapling, atlas, Vector2.zero, new Vector2(SaplingRange - LodBands.SaplingFade, SaplingRange));
            var logDrop = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/LogDrop.prefab");

            var kinds = new List<TreeField.Kind>();
            foreach (var k in field.kinds) if (!k.name.StartsWith("Abeto")) kinds.Add(k);
            int island = kinds.Count;
            var tris = new StringBuilder();
            Mesh youngMesh = null;
            for (int i = 0; i < Names.Length; i++)
            {
                Mesh lod0 = LoadMesh(Names[i] + "_LOD0"), lod1 = LoadMesh(Names[i] + "_LOD1"), lod2 = LoadMesh(Names[i] + "_LOD2");
                if (i == 2) youngMesh = lod1;
                var go = new GameObject("TreeNear_" + Names[i]);
                var model = new GameObject("Model"); model.transform.SetParent(go.transform, false);
                model.AddComponent<MeshFilter>().sharedMesh = lod0;
                var mr = model.AddComponent<MeshRenderer>(); mr.sharedMaterial = l0; mr.shadowCastingMode = ShadowCastingMode.Off;
                var shadow = new GameObject("Shadow"); shadow.transform.SetParent(go.transform, false);
                shadow.AddComponent<MeshFilter>().sharedMesh = lod1;
                var smr = shadow.AddComponent<MeshRenderer>(); smr.sharedMaterial = l1; smr.shadowCastingMode = ShadowCastingMode.ShadowsOnly; smr.receiveShadows = false;
                var cc = go.AddComponent<CapsuleCollider>(); cc.center = new Vector3(0, 3f, 0); cc.radius = Heights[i] * 0.02f; cc.height = 6f;
                var rn = go.AddComponent<ResourceNode>(); rn.drop = ItemType.Log; rn.hitsToBreak = 6; rn.dropCount = 4; rn.dropPrefab = logDrop;
                var near = PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + "/TreeNear_" + Names[i] + ".prefab");
                Object.DestroyImmediate(go);
                kinds.Add(new TreeField.Kind { name = Names[i], lod1 = lod1, lod1Materials = new[] { l1 }, lod2 = lod2, lod2Materials = new[] { l2 }, nearPrefab = near });
                tris.Append($" {Names[i]} {lod0.triangles.Length / 3}/{lod1.triangles.Length / 3}/{lod2.triangles.Length / 3};");
            }
            kinds.Add(new TreeField.Kind { name = Sapling, lod1 = youngMesh, lod1Materials = new[] { young }, maxDistance = SaplingRange });
            field.kinds = kinds.ToArray();
            EditorUtility.SetDirty(field);
            return $"Tipos: {island} de la isla + {kinds.Count - island} abetos. Triángulos LOD0/1/2:{tris}";
        }

        // ------------------------------------------------------------------ planting
        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
        static float Noise(float x, float z, float scale, float seed) => Mathf.PerlinNoise(x / scale + seed, z / scale + seed * 1.7f);

        static float ToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            return Vector2.Distance(p, a + ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude));
        }

        /// <summary>Circles on the ground (trunks and boulders) in a 4 m hash.</summary>
        internal class Circles
        {
            readonly Dictionary<long, List<Vector3>> cells = new Dictionary<long, List<Vector3>>();     // x, z, radius
            static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
            public void Add(float x, float z, float r)
            {
                long key = Key(Mathf.FloorToInt(x / 4f), Mathf.FloorToInt(z / 4f));
                if (!cells.TryGetValue(key, out var list)) cells[key] = list = new List<Vector3>();
                list.Add(new Vector3(x, z, r));
            }
            /// <summary>True when no circle is closer than the two radii times "share".</summary>
            public bool Free(float x, float z, float r, float share)
            {
                int gx = Mathf.FloorToInt(x / 4f), gz = Mathf.FloorToInt(z / 4f);
                for (int ox = -2; ox <= 2; ox++)
                    for (int oz = -2; oz <= 2; oz++)
                        if (cells.TryGetValue(Key(gx + ox, gz + oz), out var list))
                            foreach (var c in list)
                            {
                                float need = (r + c.z) * share, dx = c.x - x, dz = c.y - z;
                                if (dx * dx + dz * dz < need * need) return false;
                            }
                return true;
            }
        }

        internal static Circles Boulders()
        {
            var circles = new Circles();
            var go = GameObject.Find("Rocks_Extension");
            var field = go != null ? go.GetComponent<CoverField>() : null;
            if (field == null) return circles;
            var d = field.data;
            for (int i = 0; i < d.positions.Length; i++)
            {
                var e = field.kinds[d.kind[i]].mesh.bounds.extents;
                circles.Add(d.positions[i].x, d.positions[i].z, Mathf.Max(e.x, e.z) * d.scale[i]);
            }
            return circles;
        }

        /// <summary>Replaces the trees of Island_Extension (x &lt; 0); returns the new ones.</summary>
        internal static List<Vector3> Plant(Ground g, StringBuilder report)
        {
            var data = AssetDatabase.LoadAssetAtPath<TreeFieldData>(TreeDataPath);
            var field = Object.FindAnyObjectByType<TreeField>();
            int First(string name) => System.Array.FindIndex(field.kinds, k => k.name == name);
            int a = First(Names[0]), young = First(Sapling);
            if (a < 0 || young < 0) throw new System.Exception("Abetos: the TreeField has no spruce kinds; run Wilds/Abetos alpinos first.");

            var rnd = new System.Random(9127);
            float R() => (float)rnd.NextDouble();

            var pos = new List<Vector3>(); var yaw = new List<float>(); var scale = new List<float>(); var kind = new List<byte>();
            for (int i = 0; i < data.positions.Length; i++)
                if (data.positions[i].x >= 0f) { pos.Add(data.positions[i]); yaw.Add(data.yaw[i]); scale.Add(data.scale[i]); kind.Add(data.kind[i]); }
            int island = pos.Count, removed = data.positions.Length - island;

            var placed = new List<Vector3>();
            var trunks = new Circles();
            var boulders = Boulders();
            var pool = IslandExtensionLife.PoolCentre;

            bool Ok(float x, float z, float h)
            {
                if (x > -2f || h < 1.5f || h > IslandExtensionLife.SnowFreeTop) return false;
                bool foot = g.Cliff(x, z) < 9f;                       // right under a wall the trees climb a little onto it
                if (g.Slope(x, z) > (foot ? 40f : 37f) || g.Paint(x, z, 2) > (foot ? 0.65f : 0.45f)) return false;
                float river = g.River(x, z);
                if (river < 16f || (river < 34f && g.Paint(x, z, 0) > 0.45f)) return false;
                var p = new Vector2(x, z);
                if (Vector2.Distance(p, pool) < 24f || ToSegment(p, SightFrom, pool) < 16f) return false;
                return boulders.Free(x, z, 0.6f, 1f) && g.FacesValley(x, z);
            }

            // 0..1: how wooded this spot is
            float Density(float x, float z, float h)
            {
                float slope = g.Slope(x, z), river = g.River(x, z), cliff = g.Cliff(x, z);
                float clumps = Mathf.Lerp(0.2f, 1f, Smooth(0.32f, 0.54f, Noise(x, z, 55f, 41f) * 0.7f + Noise(x, z, 19f, 7f) * 0.3f));
                float wall = 1f - Smooth(16f, 40f, cliff);                                   // a continuous belt at the foot of the walls
                wall *= Mathf.Lerp(clumps, 1f, 1f - Smooth(6f, 18f, cliff));
                float flank = Smooth(8f, 16f, slope) * 0.85f * clumps;                       // lower and middle slopes
                float grove = Smooth(0.60f, 0.70f, Noise(x, z, 38f, 13f)) * 0.5f;            // copses on the meadow
                float d = Mathf.Max(Mathf.Max(wall, flank), grove);
                d *= Mathf.Lerp(1f, 0.3f, Smooth(28f, 52f, h));                             // the high ledges stay thin
                d *= 1f - Smooth(58f, IslandExtensionLife.SnowFreeTop, h);
                if (river < 34f) d *= Smooth(16f, 34f, river);                               // open banks
                if (slope < 12f && Mathf.Abs(z - Ground.Axis(x)) < 30f) d *= 0.05f;          // the line of sight up the valley
                if (cliff > 10f && g.Paint(x, z, 0) + g.Paint(x, z, 3) > 0.6f) d *= 0.6f;    // thinner on the stony fans
                return d;
            }

            int[] per = new int[field.kinds.Length];
            void Add(float x, float z, int k, float s, float spacing)
            {
                // the lowest ground around the trunk: no root in the air on a slope
                float y = g.Height(x, z), d = 0.45f * s;
                y = Mathf.Min(y, Mathf.Min(Mathf.Min(g.Height(x + d, z), g.Height(x - d, z)), Mathf.Min(g.Height(x, z + d), g.Height(x, z - d))));
                var p = new Vector3(x, y - 0.05f, z);
                pos.Add(p); yaw.Add(R() * 360f); scale.Add(s); kind.Add((byte)k);
                placed.Add(p); trunks.Add(x, z, spacing); per[k]++;
            }

            // two passes: the low belt under the walls first (it hides the meadow-to-rock seam), then slopes, groves and ledges
            void Fill(int most, System.Func<float, float, float, bool> where)
            {
                for (int c = 0, n = 0; c < 400000 && n < most; c++)
                {
                    float x = -696f + R() * 692f, z = 4f + R() * 692f;
                    float h = g.Height(x, z);
                    if (h < 1.5f || h > IslandExtensionLife.SnowFreeTop || !where(x, z, h)) continue;
                    float d = Density(x, z, h);
                    if (R() > d || !Ok(x, z, h)) continue;
                    // young ones along the thin edges of the forest, tall ones inside it
                    int v = R() < (d < 0.45f ? 0.5f : 0.12f) ? 2 : R() < 0.52f ? 0 : 1;
                    float s = (0.75f + 0.45f * R()) * Mathf.Lerp(1f, 0.65f, Smooth(48f, IslandExtensionLife.SnowFreeTop, h));
                    float spacing = Spacing[v] * s;
                    if (!trunks.Free(x, z, spacing, 0.5f)) continue;
                    Add(x, z, a + v, s, spacing); n++;
                }
            }
            Fill(1450, (x, z, h) => g.Cliff(x, z) < 22f && h < 30f);
            Fill(650, (x, z, h) => g.Cliff(x, z) >= 22f || h >= 30f);
            int big = placed.Count;

            // saplings round the rims of the forest
            for (int c = 0, n = 0; c < 200000 && n < 400; c++)
            {
                float x = -696f + R() * 692f, z = 4f + R() * 692f;
                float h = g.Height(x, z), d = Density(x, z, h);
                if (d < 0.05f || R() > 0.65f - 0.45f * d || !Ok(x, z, h)) continue;
                float s = 0.35f + 0.20f * R();
                if (!trunks.Free(x, z, 2.2f, 0.5f)) continue;
                Add(x, z, young, s, 2.2f); n++;
            }

            data.positions = pos.ToArray(); data.yaw = yaw.ToArray(); data.scale = scale.ToArray(); data.kind = kind.ToArray();
            EditorUtility.SetDirty(data);
            report.AppendLine($"Árboles: isla {island} (sin cambios); extensión: quitados {removed}, plantados {placed.Count} = " +
                              $"A {per[a]}, B {per[a + 1]}, C {per[a + 2]} (grandes {big}), brotes {per[young]}.");
            return placed;
        }
    }
}
