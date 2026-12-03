using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Island 2 ("Pines"): a clean, hand-built scene. Island 1 (Main.unity and its terrain) is NOT modified: the scene starts as a
    /// copy of Main.unity (player, camera rig, touch UI, day/night, depth priming, dynamic resolution, sea) with every Island-1
    /// object removed, plus a new flat Terrain (its own TerrainData) on the standard URP Terrain/Lit material with four paint
    /// layers, and opaque low-poly prefabs (Kenney Nature Kit, CC0) registered in the Paint Trees / Paint Details palettes.
    /// Nothing is generated on the terrain: no mountains, no forest. The author sculpts, paints and plants it by hand.
    ///
    /// Prefabs: every model is merged into ONE mesh + ONE material (Wilds/PaletteLit, opaque, GPU instancing): its flat colours
    /// become texels of a small palette texture (the model's own material colours, nothing painted). No clip()/discard anywhere,
    /// so the Adreno 610's LRZ / early-Z keeps working (alpha test turns LRZ writes off - see the sources in the commit).
    /// </summary>
    public static class Island2Setup
    {
        public const string ScenePath = "Assets/Scenes/Island2_Pines.unity";
        const string MainScene = "Assets/Scenes/Main.unity";
        const string TerrainDir = "Assets/Terrain";
        const string DataPath = TerrainDir + "/Island2_TerrainData.asset";
        const string LayerDir = TerrainDir + "/Island2_Layers";
        const string ModelDir = "Assets/Art/Imported/Island2/KenneyNatureKit";
        const string GenDir = "Assets/Art/Generated/Island2";
        const string MeshDir = GenDir + "/Meshes";
        const string PrefabDir = "Assets/Prefabs/Island2";

        public const float Size = 1100f;          // m, square
        public const float Bottom = -20f;         // terrain base (sea floor reachable by lowering the terrain), sea level is 0
        public const float Height = 320f;         // height range: up to +300 m above the sea
        public const float Flat = 1.5f;           // the start: flat ground 1.5 m above the sea

        enum Use { Tree, Rock, Detail }
        struct Item
        {
            public string model, prefab; public float height; public Use use;
            public Item(string m, string p, float h, Use u) { model = m; prefab = p; height = h; use = u; }
        }

        static readonly Item[] Items =
        {
            new Item("tree_pineTallA_detailed", "I2_Pine_TallA", 16f, Use.Tree),
            new Item("tree_pineTallB_detailed", "I2_Pine_TallB", 18f, Use.Tree),
            new Item("tree_pineTallC_detailed", "I2_Pine_TallC", 14f, Use.Tree),
            new Item("tree_pineRoundC", "I2_Pine_Round", 11f, Use.Tree),
            new Item("tree_pineDefaultA", "I2_Pine_Default", 12f, Use.Tree),
            new Item("tree_pineSmallA", "I2_Pine_Young", 4.5f, Use.Tree),
            new Item("tree_oak", "I2_Tree_Oak", 10f, Use.Tree),
            new Item("tree_detailed", "I2_Tree_Broadleaf", 9f, Use.Tree),
            new Item("tree_default", "I2_Tree_Round", 8f, Use.Tree),
            new Item("tree_tall", "I2_Tree_Tall", 13f, Use.Tree),
            new Item("rock_largeA", "I2_Rock_LargeA", 1.8f, Use.Rock),
            new Item("rock_largeD", "I2_Rock_LargeB", 2.4f, Use.Rock),
            new Item("rock_tallA", "I2_Rock_Tall", 4.5f, Use.Rock),
            new Item("rock_smallA", "I2_Stone_SmallA", 0.45f, Use.Detail),
            new Item("rock_smallC", "I2_Stone_SmallB", 0.35f, Use.Detail),
            new Item("stone_smallFlatA", "I2_Stone_Flat", 0.2f, Use.Detail),
            new Item("plant_bush", "I2_Plant_Bush", 0.8f, Use.Detail),
            new Item("plant_bushLarge", "I2_Plant_BushLarge", 1.3f, Use.Detail),
            new Item("plant_bushDetailed", "I2_Plant_BushDetailed", 1.0f, Use.Detail),
            new Item("grass", "I2_Plant_Grass", 0.35f, Use.Detail),
            new Item("grass_large", "I2_Plant_GrassLarge", 0.6f, Use.Detail),
            new Item("grass_leafs", "I2_Plant_GrassLeafs", 0.4f, Use.Detail),
            new Item("flower_redA", "I2_Plant_FlowerRed", 0.35f, Use.Detail),
            new Item("flower_yellowA", "I2_Plant_FlowerYellow", 0.35f, Use.Detail),
            new Item("flower_purpleA", "I2_Plant_FlowerPurple", 0.4f, Use.Detail),
            new Item("mushroom_red", "I2_Plant_Mushroom", 0.18f, Use.Detail),
        };

        // Island-1 objects that do not belong in Island 2 (Main.unity itself keeps them)
        static readonly string[] Island1Objects = { "Island", "Lake", "GroundCover", "Forest", "LightShafts", "ForestDebris", "Wildlife" };

        [MenuItem("Wilds/Island 2 - Create clean scene (Island 1 untouched)")]
        public static void CreateMenu() { Debug.Log(Create()); }

        public static string Create()
        {
            var log = new System.Text.StringBuilder();
            // ---- Island 1 guard: its heightmap hash before and after
            var main = EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
            var t1 = Terrain.activeTerrain;
            string t1Path = AssetDatabase.GetAssetPath(t1.terrainData);
            string hashBefore = Phase3A.HeightHash(t1.terrainData);

            Folder(TerrainDir); Folder(LayerDir); Folder(GenDir); Folder(MeshDir); Folder(PrefabDir);

            // ---- prefabs (opaque, one mesh + one material each)
            var prefabs = BuildPrefabs(log);

            // ---- terrain data + layers + palettes
            var data = BuildTerrainData(prefabs, log);
            var terrainMat = TerrainMaterial();

            // ---- the scene: a copy of Main.unity without Island 1
            if (!EditorSceneManager.SaveScene(main, ScenePath, true)) return "Island 2: could not copy Main.unity";
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            foreach (var root in scene.GetRootGameObjects())
                if (System.Array.IndexOf(Island1Objects, root.name) >= 0) Object.DestroyImmediate(root);
            Lightmapping.lightingDataAsset = null;            // Island 1's baked lighting data is not this scene's

            var tgo = Terrain.CreateTerrainGameObject(data);
            tgo.name = "Island2_Terrain";
            tgo.transform.position = new Vector3(0f, Bottom, 0f);
            var ter = tgo.GetComponent<Terrain>();
            ter.materialTemplate = terrainMat;
            ter.heightmapPixelError = 8f;
            ter.basemapDistance = 200f;
            ter.treeDistance = 280f;
            ter.treeBillboardDistance = 280f;                 // mesh trees have no billboard: drawn as meshes up to treeDistance
            ter.treeCrossFadeLength = 0f;
            ter.detailObjectDistance = 25f;
            ter.detailObjectDensity = 1f;
            ter.drawInstanced = true;                         // GPU-instanced heightmap patches
            ter.shadowCastingMode = ShadowCastingMode.On;     // hills shade the valleys
            var tc = tgo.GetComponent<TerrainCollider>();
            // trunks and big rocks painted as trees collide (capsules); serialized only, on by default
            var tso = new SerializedObject(tc); var etc = tso.FindProperty("m_EnableTreeColliders");
            if (etc != null) { etc.boolValue = true; tso.ApplyModifiedPropertiesWithoutUndo(); }
            GameObjectUtility.SetStaticEditorFlags(tgo, StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic);

            // ---- sea: its own material and shore map (Island 1's shore map describes Island 1)
            var sea = GameObject.Find("Sea");
            if (sea != null)
            {
                var mr = sea.GetComponent<MeshRenderer>();
                string seaMatPath = GenDir + "/Island2_Sea.mat";
                var seaMat = AssetDatabase.LoadAssetAtPath<Material>(seaMatPath);
                if (seaMat == null) { seaMat = new Material(mr.sharedMaterial) { name = "Island2_Sea" }; AssetDatabase.CreateAsset(seaMat, seaMatPath); }
                mr.sharedMaterial = seaMat;
                BakeShore(ter, seaMat);
            }
            else log.AppendLine("WARNING: no Sea object");

            // ---- player at the centre, on the flat ground
            var player = Object.FindFirstObjectByType<PlayerController>();
            if (player != null) player.transform.position = new Vector3(Size * 0.5f, Flat + 0.05f, Size * 0.5f);
            var cam = Camera.main;
            if (cam != null) cam.transform.position = new Vector3(Size * 0.5f, Flat + 3f, Size * 0.5f - 5f);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            string hashAfter = Phase3A.HeightHash(AssetDatabase.LoadAssetAtPath<TerrainData>(t1Path));
            log.AppendLine($"Island 1 heightmap {t1Path}: {hashBefore} -> {hashAfter} {(hashBefore == hashAfter ? "UNCHANGED" : "CHANGED!")}");
            log.AppendLine($"Island 2: {ScenePath}, terrain {Size}x{Size} m res {data.heightmapResolution}, flat at +{Flat} m, {data.treePrototypes.Length} tree / {data.detailPrototypes.Length} detail prototypes");
            return log.ToString();
        }

        // ------------------------------------------------------------------ prefabs

        static Dictionary<string, GameObject> BuildPrefabs(System.Text.StringBuilder log)
        {
            // model import: the FBX only feeds the generated meshes (they are not referenced by the game)
            foreach (var it in Items)
            {
                string p = ModelDir + "/" + it.model + ".fbx";
                var mi = (ModelImporter)AssetImporter.GetAtPath(p);
                if (mi == null) throw new System.Exception("Island 2: missing model " + p);
                mi.globalScale = 1f; mi.bakeAxisConversion = true; mi.importAnimation = false; mi.importCameras = false; mi.importLights = false;
                mi.isReadable = true; mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                mi.SaveAndReimport();
            }

            // pass 1: every flat colour of every model -> palette
            var colours = new List<Color32>();
            var parts = new Dictionary<string, List<(Mesh mesh, int sub, Matrix4x4 m, Color32 c)>>();
            foreach (var it in Items)
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelDir + "/" + it.model + ".fbx");
                var list = new List<(Mesh, int, Matrix4x4, Color32)>();
                foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
                {
                    var r = mf.GetComponent<MeshRenderer>(); var mesh = mf.sharedMesh;
                    if (r == null || mesh == null) continue;
                    var rel = model.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                    for (int s = 0; s < mesh.subMeshCount; s++)
                    {
                        var mat = s < r.sharedMaterials.Length ? r.sharedMaterials[s] : null;
                        Color c = mat == null ? Color.magenta : mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : mat.color;
                        Color32 c32 = c; c32.a = 255;
                        if (!colours.Contains(c32)) colours.Add(c32);
                        list.Add((mesh, s, rel, c32));
                    }
                }
                parts[it.model] = list;
            }
            var palette = BuildPalette(colours, out var uvOf);
            var material = NatureMaterial(palette);
            log.AppendLine($"palette: {colours.Count} colours");

            // pass 2: one welded mesh per model, scaled to its real height, base on y = 0
            var result = new Dictionary<string, GameObject>();
            foreach (var it in Items)
            {
                var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
                var weld = new Dictionary<(Vector3, Vector3, Vector2), int>();
                foreach (var (mesh, sub, m, c) in parts[it.model])
                {
                    var v = mesh.vertices; var n = mesh.normals; var idx = mesh.GetTriangles(sub);
                    var uv = uvOf[c];
                    var nm = m.inverse.transpose;
                    foreach (int i in idx)
                    {
                        var pv = m.MultiplyPoint3x4(v[i]);
                        var pn = (n != null && n.Length == v.Length ? nm.MultiplyVector(n[i]) : Vector3.up).normalized;
                        var key = (Round(pv), Round(pn), uv);
                        if (!weld.TryGetValue(key, out int at)) { at = verts.Count; weld[key] = at; verts.Add(pv); norms.Add(pn); uvs.Add(uv); }
                        tris.Add(at);
                    }
                }
                // scale to the real-world height, base on the ground
                var b = new Bounds(verts[0], Vector3.zero); foreach (var p in verts) b.Encapsulate(p);
                float k = it.height / Mathf.Max(0.001f, b.size.y);
                for (int i = 0; i < verts.Count; i++) { var p = verts[i]; verts[i] = new Vector3(p.x * k, (p.y - b.min.y) * k, p.z * k); }
                var outMesh = new Mesh { name = it.prefab };
                outMesh.SetVertices(verts); outMesh.SetNormals(norms); outMesh.SetUVs(0, uvs); outMesh.SetTriangles(tris, 0);
                outMesh.RecalculateBounds(); outMesh.RecalculateTangents();
                outMesh.Optimize();
                string meshPath = MeshDir + "/" + it.prefab + ".asset";
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if (existing != null) { EditorUtility.CopySerialized(outMesh, existing); outMesh = existing; }
                else AssetDatabase.CreateAsset(outMesh, meshPath);

                var go = new GameObject(it.prefab);
                go.AddComponent<MeshFilter>().sharedMesh = outMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = material;
                mr.receiveShadows = true;
                mr.shadowCastingMode = it.use == Use.Detail ? ShadowCastingMode.Off : ShadowCastingMode.On;   // low plants and stones: no shadow pass
                mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                var bb = outMesh.bounds;
                if (it.use == Use.Tree)
                {
                    // the trunk: radius from the lowest 12 % of the mesh
                    float r = 0f;
                    foreach (var p in verts) if (p.y < bb.size.y * 0.12f) r = Mathf.Max(r, new Vector2(p.x, p.z).magnitude);
                    var cc = go.AddComponent<CapsuleCollider>();
                    cc.radius = Mathf.Clamp(r * 0.8f, 0.12f, 0.7f); cc.height = Mathf.Min(bb.size.y, 6f); cc.center = new Vector3(0f, cc.height * 0.5f, 0f);
                }
                else if (it.use == Use.Rock)
                {
                    // terrain tree colliders are capsules: one around the rock's body
                    var cc = go.AddComponent<CapsuleCollider>();
                    cc.radius = 0.42f * Mathf.Min(bb.size.x, bb.size.z); cc.height = Mathf.Max(bb.size.y, cc.radius * 2f); cc.center = new Vector3(bb.center.x, bb.size.y * 0.5f, bb.center.z);
                }
                if (it.use != Use.Detail)
                {
                    // Terrain trees without an LODGroup are treated as Tree-Editor trees (Soft Occlusion shaders, which URP lacks).
                    // One LOD, culled once it covers less than 1.5 % of the screen height: a far pebble-sized tree is not drawn.
                    var lg = go.AddComponent<LODGroup>();
                    lg.SetLODs(new[] { new LOD(0.015f, new Renderer[] { mr }) });
                    lg.RecalculateBounds();
                }
                var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + "/" + it.prefab + ".prefab");
                Object.DestroyImmediate(go);
                result[it.model] = prefab;
                log.AppendLine($"{it.prefab}: {tris.Count / 3} tris, {verts.Count} verts, {bb.size.x:F1}x{bb.size.y:F1}x{bb.size.z:F1} m, shadows {(it.use == Use.Detail ? "off" : "on")}");
            }
            return result;
        }

        static Vector3 Round(Vector3 v) => new Vector3(Mathf.Round(v.x * 1e4f), Mathf.Round(v.y * 1e4f), Mathf.Round(v.z * 1e4f));

        /// <summary>The models' own flat colours as 4x4-texel blocks (point filtered, no mipmaps: no bleeding between colours).</summary>
        static Texture2D BuildPalette(List<Color32> colours, out Dictionary<Color32, Vector2> uvOf)
        {
            const int block = 4, perRow = 16, size = block * perRow;   // up to 256 colours
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color32[size * size];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 0, 255, 255);
            uvOf = new Dictionary<Color32, Vector2>();
            for (int c = 0; c < colours.Count && c < perRow * perRow; c++)
            {
                int bx = (c % perRow) * block, by = (c / perRow) * block;
                for (int y = 0; y < block; y++) for (int x = 0; x < block; x++) px[(by + y) * size + bx + x] = colours[c];
                uvOf[colours[c]] = new Vector2((bx + block * 0.5f) / size, (by + block * 0.5f) / size);
            }
            tex.SetPixels32(px); tex.Apply();
            string p = GenDir + "/Island2_Palette.png";
            File.WriteAllBytes(p, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(p);
            var ti = (TextureImporter)AssetImporter.GetAtPath(p);
            ti.sRGBTexture = true; ti.mipmapEnabled = false; ti.filterMode = FilterMode.Point; ti.wrapMode = TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.Uncompressed; ti.npotScale = TextureImporterNPOTScale.None; ti.maxTextureSize = 64;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }

        /// <summary>One shared material for every Island-2 prefab: Wilds/PaletteLit - opaque (no clip/discard in any pass), GPU
        /// instancing, and the game's final look (exposure + ACES), like the survivor and the sea. URP Simple Lit was tried
        /// first: without the grade the flat Kenney colours clipped to pastel under the day sun (no post-processing here).</summary>
        static Material NatureMaterial(Texture2D palette)
        {
            string p = GenDir + "/Island2_Nature.mat";
            var sh = Shader.Find("Wilds/PaletteLit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, p); }
            m.shader = sh;
            m.shaderKeywords = new string[0];
            m.SetTexture("_BaseMap", palette); m.SetColor("_Tint", Color.white); m.SetFloat("_Wrap", 0.25f);
            m.renderQueue = (int)RenderQueue.Geometry;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------------------------ terrain

        static TerrainData BuildTerrainData(Dictionary<string, GameObject> prefabs, System.Text.StringBuilder log)
        {
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(DataPath);
            if (data == null) { data = new TerrainData(); AssetDatabase.CreateAsset(data, DataPath); }
            data.heightmapResolution = 1025;
            data.size = new Vector3(Size, Height, Size);
            data.alphamapResolution = 1024;                  // ~1.07 m per paint texel
            data.baseMapResolution = 1024;
            data.SetDetailResolution(512, 16);               // ~2.15 m detail cells, detail distance is only 25 m

            // flat, Flat metres above the sea
            int res = data.heightmapResolution;
            var h = new float[res, res];
            float v = (Flat - Bottom) / Height;
            for (int z = 0; z < res; z++) for (int x = 0; x < res; x++) h[z, x] = v;
            data.SetHeights(0, 0, h);

            data.terrainLayers = new[]
            {
                Layer("Pasto", "Assets/Art/Imported/CC0/Terrain/grass004_diff.jpg", "Assets/Art/Imported/CC0/Terrain/grass004_nor.jpg", 4f, log),
                Layer("Tierra", "Assets/Art/Imported/Terrain/forest_ground_diff.jpg", "Assets/Art/Imported/Terrain/forest_ground_nor.jpg", 4f, log),
                Layer("Arena", "Assets/Art/Imported/CC0/Terrain/forrest_sand_01_diff.png", "Assets/Art/Imported/CC0/Terrain/forrest_sand_01_nor.jpg", 5f, log),
                Layer("Roca", "Assets/Art/Imported/CC0/Terrain/aerial_rocks_02_diff.png", "Assets/Art/Imported/CC0/Terrain/aerial_rocks_02_nor.jpg", 8f, log),
            };
            int ar = data.alphamapResolution;
            var a = new float[ar, ar, 4];
            for (int z = 0; z < ar; z++) for (int x = 0; x < ar; x++) a[z, x, 0] = 1f;   // all grass to start
            data.SetAlphamaps(0, 0, a);

            var trees = new List<TreePrototype>(); var details = new List<DetailPrototype>();
            foreach (var it in Items)
            {
                var pf = prefabs[it.model];
                if (it.use == Use.Detail)
                {
                    var d = new DetailPrototype
                    {
                        prototype = pf, usePrototypeMesh = true, useInstancing = true, renderMode = DetailRenderMode.VertexLit,
                        minWidth = 0.8f, maxWidth = 1.25f, minHeight = 0.8f, maxHeight = 1.25f, noiseSpread = 0.3f, density = 1f, alignToGround = 0f,
                    };
                    if (!d.Validate(out string err)) log.AppendLine("detail " + it.prefab + ": " + err);
                    details.Add(d);
                }
                else trees.Add(new TreePrototype { prefab = pf, bendFactor = 0f });
            }
            data.treePrototypes = trees.ToArray();
            data.detailPrototypes = details.ToArray();
            data.treeInstances = new TreeInstance[0];         // nothing planted: the author plants by hand
            EditorUtility.SetDirty(data);
            return data;
        }

        static TerrainLayer Layer(string name, string diffuse, string normal, float tile, System.Text.StringBuilder log)
        {
            var d = AssetDatabase.LoadAssetAtPath<Texture2D>(diffuse);
            var n = AssetDatabase.LoadAssetAtPath<Texture2D>(normal);
            if (d == null) throw new System.Exception("Island 2: missing texture " + diffuse);
            // the newly downloaded grass: compressed for Android, 1024 px (the others are Island-1 textures: left as they are)
            if (diffuse.Contains("grass004"))
            {
                Compress(diffuse, false); Compress(normal, true);
                d = AssetDatabase.LoadAssetAtPath<Texture2D>(diffuse); n = AssetDatabase.LoadAssetAtPath<Texture2D>(normal);
            }
            var ni = n != null ? (TextureImporter)AssetImporter.GetAtPath(normal) : null;
            if (ni != null && ni.textureType != TextureImporterType.NormalMap) { log.AppendLine($"layer {name}: {normal} is not imported as a normal map - not used"); n = null; }
            string p = LayerDir + "/Island2_" + name + ".terrainlayer";
            var l = AssetDatabase.LoadAssetAtPath<TerrainLayer>(p);
            if (l == null) { l = new TerrainLayer(); AssetDatabase.CreateAsset(l, p); }
            l.diffuseTexture = d; l.normalMapTexture = n; l.normalScale = 1f; l.tileSize = new Vector2(tile, tile); l.tileOffset = Vector2.zero;
            l.smoothness = 0f; l.metallic = 0f;
            EditorUtility.SetDirty(l);
            return l;
        }

        static void Compress(string path, bool normal)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti == null) return;
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !normal; ti.mipmapEnabled = true; ti.maxTextureSize = 1024;
            ti.textureCompression = TextureImporterCompression.Compressed;
            var android = ti.GetPlatformTextureSettings("Android");
            android.overridden = true; android.maxTextureSize = 1024; android.format = TextureImporterFormat.Automatic; android.textureCompression = TextureImporterCompression.Compressed;
            ti.SetPlatformTextureSettings(android);
            ti.SaveAndReimport();
        }

        static Material TerrainMaterial()
        {
            string p = TerrainDir + "/Island2_TerrainLit.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            var sh = Shader.Find("Wilds/Island 2 Terrain Lit (holes)") ?? Shader.Find("Universal Render Pipeline/Terrain/Lit");   // the copy clips cave holes in the depth pre-pass
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, p); }
            m.shader = sh;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------------------------ sea shore map

        [MenuItem("Wilds/Island 2 - Rebake sea shore map (after sculpting)")]
        public static void RebakeShoreMenu()
        {
            var ter = Terrain.activeTerrain;
            var sea = GameObject.Find("Sea");
            if (ter == null || sea == null || ter.terrainData == null || AssetDatabase.GetAssetPath(ter.terrainData) != DataPath) { Debug.LogError("Open Island2_Pines.unity first."); return; }
            BakeShore(ter, sea.GetComponent<MeshRenderer>().sharedMaterial);
            Debug.Log("Island 2: sea shore map rebaked.");
        }

        /// <summary>Same convention as Island 1's water (IslandTerrain.BakeDepthMap): R = depth / 16 m + 0.5, the water sheet is
        /// clipped where the ground is above it. The map reaches 150 m beyond the terrain, where the sea is open and deep.</summary>
        static void BakeShore(Terrain t, Material sea)
        {
            const float margin = 150f; const int res = 512;
            float span = Size + 2f * margin; var min = new Vector2(-margin, -margin);
            var img = new Texture2D(res, res, TextureFormat.RGBA32, false, true);
            for (int zi = 0; zi < res; zi++)
                for (int xi = 0; xi < res; xi++)
                {
                    float x = min.x + (xi + 0.5f) / res * span, z = min.y + (zi + 0.5f) / res * span;
                    bool inside = x >= 0 && z >= 0 && x <= Size && z <= Size;
                    float depth = inside ? 0f - (t.SampleHeight(new Vector3(x, 0, z)) + t.transform.position.y) : 7f;
                    float v = Mathf.Clamp01(depth / 16f + 0.5f);
                    img.SetPixel(xi, zi, new Color(v, v, v, 1));
                }
            img.Apply();
            string p = GenDir + "/Island2_SeaDepthMap.png";
            File.WriteAllBytes(p, img.EncodeToPNG());
            Object.DestroyImmediate(img);
            AssetDatabase.ImportAsset(p);
            var ti = (TextureImporter)AssetImporter.GetAtPath(p);
            ti.sRGBTexture = false; ti.mipmapEnabled = false; ti.wrapMode = TextureWrapMode.Clamp; ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.npotScale = TextureImporterNPOTScale.None; ti.maxTextureSize = 512;
            ti.SaveAndReimport();
            sea.SetTexture("_ShoreMap", AssetDatabase.LoadAssetAtPath<Texture2D>(p));
            sea.SetVector("_ShoreRect", new Vector4(min.x, min.y, 1f / span, 1f / span));
            EditorUtility.SetDirty(sea);
            AssetDatabase.SaveAssetIfDirty(sea);
        }

        static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/'), leaf = Path.GetFileName(path);
            Folder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
