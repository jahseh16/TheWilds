using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Island 2 content pass (Island 1 and the sculpted relief are NOT touched; the heightmap, the paint and any planted
    /// tree are left alone):
    ///   Textures()  the four Poly Haven ground sets -> the four TerrainLayers (1024 px, ASTC on Android, normal maps)
    ///   Audio()     the 29 CC0 sounds (Vorbis, mono; short = Decompress On Load, long loops = Streaming)
    ///   Props()     Kenney survival props + boats -> opaque prefabs (Wilds/PaletteLit, box colliders)
    ///   Grass()     the 4 Quaternius grass clumps -> opaque detail prefabs registered in Paint Details
    ///   Trees()     Island 1's own tree meshes -> single-piece Terrain tree prefabs registered in Paint Trees
    ///   Water()     Wilds/WaterLite for the sea + a river ribbon prefab
    /// </summary>
    public static class Island2Content
    {
        const string DataPath = "Assets/Terrain/Island2_TerrainData.asset";
        const string LayerDir = "Assets/Terrain/Island2_Layers";
        const string PropModels = "Assets/Art/Imported/Island2/Props";
        const string GrassDir = "Assets/Art/Island2_Grass";
        const string PrefabDir = "Assets/Prefabs/Island2";
        const string GenDir = "Assets/Art/Generated/Island2";

        static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            Folder(Path.GetDirectoryName(path).Replace('\\', '/'));
            AssetDatabase.CreateFolder(Path.GetDirectoryName(path).Replace('\\', '/'), Path.GetFileName(path));
        }

        // ------------------------------------------------------------------ 1. ground textures

        static void Tex(string path, bool normal, StringBuilder log)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti == null) throw new System.Exception("missing texture " + path);
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !normal; ti.mipmapEnabled = true; ti.wrapMode = TextureWrapMode.Repeat;
            ti.maxTextureSize = 1024; ti.textureCompression = TextureImporterCompression.Compressed;
            var a = ti.GetPlatformTextureSettings("Android");
            a.overridden = true; a.maxTextureSize = 1024; a.textureCompression = TextureImporterCompression.Compressed;
            a.format = normal ? TextureImporterFormat.ASTC_5x5 : TextureImporterFormat.ASTC_6x6;
            ti.SetPlatformTextureSettings(a);
            ti.SaveAndReimport();
            log.AppendLine($"  {path}: {(normal ? "Normal map" : "Default sRGB")}, max 1024, Android ASTC {(normal ? "5x5" : "6x6")}");
        }

        public static string Textures()
        {
            var log = new StringBuilder("Textures:\n");
            var sets = new[]
            {
                (layer: "Pasto", dir: "PastoVerdeMontana", d: "pasto_verde_albedo.jpg", n: "pasto_verde_normal.jpg", tile: 8f),
                (layer: "Tierra", dir: "AgujasPino_TierraBosque", d: "agujas_pino_tierra_albedo.jpg", n: "agujas_pino_tierra_normal.jpg", tile: 8f),
                (layer: "Arena", dir: "ArenaPlaya", d: "arena_playa_albedo.jpg", n: "arena_playa_normal.jpg", tile: 10f),
                (layer: "Roca", dir: "RocaGris_MontanaRio", d: "roca_gris_albedo.jpg", n: "roca_gris_normal.jpg", tile: 10f),
            };
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var s in sets) { Tex(LayerDir + "/" + s.dir + "/" + s.d, false, log); Tex(LayerDir + "/" + s.dir + "/" + s.n, true, log); }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            AssetDatabase.Refresh();
            foreach (var s in sets)
            {
                var l = AssetDatabase.LoadAssetAtPath<TerrainLayer>(LayerDir + "/Island2_" + s.layer + ".terrainlayer");
                l.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(LayerDir + "/" + s.dir + "/" + s.d);
                l.normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(LayerDir + "/" + s.dir + "/" + s.n);
                l.normalScale = 1f; l.tileSize = new Vector2(s.tile, s.tile); l.tileOffset = Vector2.zero; l.smoothness = 0f; l.metallic = 0f;
                EditorUtility.SetDirty(l);
                log.AppendLine($"  layer Island2_{s.layer}: {l.diffuseTexture.name} + {l.normalMapTexture.name}, tile {s.tile}x{s.tile}");
            }
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        // ------------------------------------------------------------------ 2. audio

        public static string Audio()
        {
            var log = new StringBuilder("Audio:\n");
            var files = Directory.GetFiles("Assets/Audio/Island2", "*.ogg", SearchOption.AllDirectories).Select(f => f.Replace('\\', '/')).OrderBy(f => f).ToArray();
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var p in files)
                {
                    var ai = (AudioImporter)AssetImporter.GetAtPath(p);
                    // all the sources are already mono 32 kHz Vorbis: keep them that way
                    ai.forceToMono = true; ai.loadInBackground = true; ai.ambisonic = false;   // load types are set below, once the length is known
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            AssetDatabase.Refresh();
            int dec = 0, str = 0;
            foreach (var p in files)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(p);
                float len = clip != null ? clip.length : 0f;
                bool longLoop = len > 10f;     // Unity: short effects decompressed on load; streaming only for the few long loops
                var s = new AudioImporterSampleSettings
                {
                    loadType = longLoop ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad,
                    compressionFormat = AudioCompressionFormat.Vorbis, quality = 0.5f, sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate,
                };
                var ai = (AudioImporter)AssetImporter.GetAtPath(p);
                ai.forceToMono = true; ai.loadInBackground = true;
                ai.defaultSampleSettings = s;
                ai.SetOverrideSampleSettings("Android", s);
                ai.SaveAndReimport();
                if (longLoop) str++; else dec++;
                log.AppendLine($"  {p.Substring("Assets/Audio/Island2/".Length)}: {len:F1} s -> {s.loadType}");
            }
            log.AppendLine($"  {files.Length} clips: {dec} DecompressOnLoad, {str} Streaming");
            return log.ToString();
        }

        // ------------------------------------------------------------------ 3. survival props

        static Texture2D PaletteTex(string path)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.sRGBTexture = true; ti.mipmapEnabled = false; ti.filterMode = FilterMode.Point; ti.wrapMode = TextureWrapMode.Clamp; ti.alphaSource = TextureImporterAlphaSource.None;
            ti.textureCompression = TextureImporterCompression.Compressed; ti.maxTextureSize = 512;
            var a = ti.GetPlatformTextureSettings("Android");
            a.overridden = true; a.maxTextureSize = 512; a.format = TextureImporterFormat.ASTC_4x4; a.textureCompression = TextureImporterCompression.Compressed;
            ti.SetPlatformTextureSettings(a);
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material PaletteMat(string path, Texture2D tex, float wrap)
        {
            var sh = Shader.Find("Wilds/PaletteLit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh; m.SetTexture("_BaseMap", tex); m.SetColor("_Tint", Color.white); m.SetFloat("_Wrap", wrap);
            m.renderQueue = (int)RenderQueue.Geometry; m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static void ModelNoMaterials(string path, bool readable = false, bool fileScale = true)
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            if (mi == null) throw new System.Exception("missing model " + path);
            mi.globalScale = 1f; mi.useFileScale = fileScale; mi.bakeAxisConversion = !fileScale;   // (Blender Z-up exports: bake the axis conversion so the clump stands on Y) mi.importAnimation = false; mi.importCameras = false; mi.importLights = false; mi.isReadable = readable;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.SaveAndReimport();
        }

        static Bounds RenderBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        public static string Props()
        {
            var log = new StringBuilder("Props:\n");
            string outDir = PrefabDir + "/Props"; Folder(outDir);
            var surv = PaletteTex(PropModels + "/colormap_survival.png");
            var boat = PaletteTex(PropModels + "/colormap_watercraft.png");
            var mSurv = PaletteMat(outDir + "/Island2_Props_Survival.mat", surv, 0.25f); mSurv.SetColor("_Tint", new Color(0.58f, 0.54f, 0.50f));   // the Kenney wood is pale: darker, like the island's bark
            var mBoat = PaletteMat(outDir + "/Island2_Props_Watercraft.mat", boat, 0.25f); mBoat.SetColor("_Tint", new Color(0.62f, 0.60f, 0.56f));
            // name, material, target size of the longest side in metres (the kits are modelled tiny: scaled to real-world size), casts shadows
            var items = new[]
            {
                ("campfire-pit", "I2_Prop_CampfirePit", mSurv, 1.1f, true),
                ("tool-axe", "I2_Prop_Axe", mSurv, 0.9f, false),
                ("tree-log", "I2_Prop_TreeLog", mSurv, 3.0f, true),
                ("tree-log-small", "I2_Prop_TreeLogSmall", mSurv, 1.95f, true),
                ("boat-row-small", "I2_Prop_BoatRowSmall", mBoat, 3.6f, true),
                ("boat-row-large", "I2_Prop_BoatRowLarge", mBoat, 4.8f, true),
            };
            foreach (var (model, prefab, mat, longest, shadow) in items) ModelNoMaterials(PropModels + "/" + model + ".fbx");
            foreach (var (model, prefab, mat, longest, shadow) in items)
            {
                var src = AssetDatabase.LoadAssetAtPath<GameObject>(PropModels + "/" + model + ".fbx");
                var go = (GameObject)Object.Instantiate(src); go.name = prefab;
                go.transform.position = Vector3.zero; go.transform.rotation = Quaternion.identity; go.transform.localScale = Vector3.one;
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
                {
                    r.sharedMaterials = Enumerable.Repeat((Material)mat, r.sharedMaterials.Length).ToArray();
                    r.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off; r.receiveShadows = true;
                    r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }
                if (longest > 0f) { var nb = RenderBounds(go); go.transform.localScale = Vector3.one * (longest / Mathf.Max(nb.size.x, nb.size.y, nb.size.z)); }
                var b = RenderBounds(go);
                var bc = go.AddComponent<BoxCollider>(); bc.center = b.center; bc.size = b.size;     // one cheap box
                int tris = go.GetComponentsInChildren<MeshFilter>().Sum(f => f.sharedMesh.triangles.Length / 3);
                PrefabUtility.SaveAsPrefabAsset(go, outDir + "/" + prefab + ".prefab");
                Object.DestroyImmediate(go);
                log.AppendLine($"  {prefab}: {tris} tris, {b.size.x:F2}x{b.size.y:F2}x{b.size.z:F2} m, box collider, shadows {(shadow ? "on" : "off")}");
            }
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        // ------------------------------------------------------------------ 4. grass (Paint Details)

        public static string Grass()
        {
            var log = new StringBuilder("Grass:\n");
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(DataPath);
            // painted details of the old prototypes would be orphaned: refuse to replace them if the author already painted any
            int painted = 0;
            for (int i = 0; i < data.detailPrototypes.Length; i++)
            {
                var layer = data.GetDetailLayer(0, 0, data.detailWidth, data.detailHeight, i);
                foreach (int v in layer) if (v > 0) { painted++; break; }
            }
            if (painted > 0) return $"Grass: ABORTED - {painted} old detail layers already have painted cells; not replacing the prototypes.";

            string outDir = PrefabDir + "/Grass"; Folder(outDir);
            var ti = (TextureImporter)AssetImporter.GetAtPath(GrassDir + "/Grass.png");
            ti.sRGBTexture = true; ti.mipmapEnabled = false; ti.filterMode = FilterMode.Bilinear; ti.wrapMode = TextureWrapMode.Clamp; ti.alphaSource = TextureImporterAlphaSource.None;
            ti.textureCompression = TextureImporterCompression.Compressed; ti.maxTextureSize = 256;
            var a = ti.GetPlatformTextureSettings("Android"); a.overridden = true; a.maxTextureSize = 256; a.format = TextureImporterFormat.ASTC_6x6; a.textureCompression = TextureImporterCompression.Compressed;
            ti.SetPlatformTextureSettings(a); ti.SaveAndReimport();
            var mat = PaletteMat(GrassDir + "/Mat_Island2_Grass_URP.mat", AssetDatabase.LoadAssetAtPath<Texture2D>(GrassDir + "/Grass.png"), 0.5f);
            mat.SetColor("_Tint", new Color(1.45f, 1.45f, 1.25f));      // the gradient's dark end reads near-black under the grade: lift it a little

            var clumps = new[] { ("pasto_corto", "I2_Grass_Short"), ("pasto_alto", "I2_Grass_Tall"), ("pasto_fino_corto", "I2_Grass_FineShort"), ("pasto_fino_alto", "I2_Grass_FineTall") };
            var protos = new List<DetailPrototype>();
            foreach (var (model, prefab) in clumps) ModelNoMaterials(GrassDir + "/" + model + ".fbx", true, false);   // the Quaternius FBX declare centimetres but are modelled in metres
            foreach (var (model, prefab) in clumps)
            {
                var src = AssetDatabase.LoadAssetAtPath<GameObject>(GrassDir + "/" + model + ".fbx");
                var go = (GameObject)Object.Instantiate(src); go.name = prefab;
                go.transform.position = Vector3.zero; go.transform.rotation = Quaternion.identity; go.transform.localScale = Vector3.one;
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
                {
                    r.sharedMaterials = Enumerable.Repeat(mat, r.sharedMaterials.Length).ToArray();
                    r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = true;       // plants cast nothing (cheap), they do receive the trees' shade
                    r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                {
                    // the Quaternius meshes stand along +Z (Blender Z-up, no axis metadata): bake a Y-up copy. A Terrain detail draws the mesh
                    // itself and ignores the prefab's transforms, so the rotation has to live in the vertices.
                    var m = mf.sharedMesh;
                    var rot = Quaternion.Euler(90f, 0f, 0f);
                    var v = m.vertices; var nr = m.normals;
                    for (int i = 0; i < v.Length; i++) v[i] = rot * v[i];
                    for (int i = 0; i < nr.Length; i++) nr[i] = Vector3.up;       // grass is lit like the ground under it (thin blades facing every way would go black)
                    var fixedMesh = new Mesh { name = prefab + "_Mesh" };
                    fixedMesh.SetVertices(v); if (nr.Length == v.Length) fixedMesh.SetNormals(nr); fixedMesh.SetUVs(0, new List<Vector2>(m.uv));
                    fixedMesh.SetTriangles(m.triangles, 0); fixedMesh.RecalculateBounds(); fixedMesh.UploadMeshData(false);
                    string mp = GrassDir + "/" + prefab + "_Mesh.asset";
                    var ex = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
                    if (ex != null) { EditorUtility.CopySerialized(fixedMesh, ex); fixedMesh = ex; } else AssetDatabase.CreateAsset(fixedMesh, mp);
                    mf.sharedMesh = fixedMesh;
                }
                var b = RenderBounds(go);
                int tris = go.GetComponentsInChildren<MeshFilter>().Sum(f => f.sharedMesh.triangles.Length / 3);
                var pf = PrefabUtility.SaveAsPrefabAsset(go, outDir + "/" + prefab + ".prefab");
                Object.DestroyImmediate(go);
                var d = new DetailPrototype
                {
                    prototype = pf, usePrototypeMesh = true, useInstancing = true, renderMode = DetailRenderMode.VertexLit,
                    minWidth = 0.3f, maxWidth = 0.5f, minHeight = 0.3f, maxHeight = 0.5f, noiseSpread = 0.35f, density = 1f, alignToGround = 0.3f,
                };
                if (!d.Validate(out string err)) log.AppendLine($"  {prefab}: INVALID {err}");
                protos.Add(d);
                log.AppendLine($"  {prefab}: {tris} tris, {b.size.x:F2}x{b.size.y:F2}x{b.size.z:F2} m, opaque, no collider, shadows cast off");
            }
            data.detailPrototypes = protos.ToArray();      // replaces the 13 Kenney prototypes: Paint Details now shows only these four
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            log.AppendLine($"  Paint Details: {data.detailPrototypes.Length} prototypes (GPU instancing, mesh)");
            return log.ToString();
        }

        // ------------------------------------------------------------------ 5. trees (Paint Trees)

        static Material CloneMat(string srcName, string dstPath, bool zeroLod)
        {
            var g = AssetDatabase.FindAssets(srcName + " t:Material").Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == srcName);
            if (g == null) throw new System.Exception("missing material " + srcName);
            var src = AssetDatabase.LoadAssetAtPath<Material>(g);
            var m = AssetDatabase.LoadAssetAtPath<Material>(dstPath);
            if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, dstPath); } else { m.CopyPropertiesFromMaterial(src); m.shader = src.shader; }
            if (zeroLod) { m.SetVector("_LodIn", Vector4.zero); m.SetVector("_LodOut", Vector4.zero); }   // Terrain does the distance culling: no per-material dither band
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Mesh TreeMesh(string name)
        {
            var p = AssetDatabase.FindAssets(name + " t:Mesh", new[] { "Assets/Art/Generated/Trees" }).Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault(x => Path.GetFileNameWithoutExtension(x) == name);
            if (p == null) throw new System.Exception("missing mesh " + name);
            return AssetDatabase.LoadAssetAtPath<Mesh>(p);
        }

        static GameObject MakeTreePrefab(string prefab, Mesh near, Material[] nearMats, Mesh far, Material[] farMats, float scale, float trunkR, float colH,
                                         GrowthStage stage, float lod0Cut, float cull, StringBuilder log)
        {
            var go = new GameObject(prefab);
            var cc = go.AddComponent<CapsuleCollider>();         // a thin capsule on the trunk only
            cc.radius = trunkR; cc.height = colH; cc.center = new Vector3(0, colH * 0.5f, 0);
            var st = go.AddComponent<TreeGrowthStage>(); st.stage = stage;
            var lods = new List<LOD>();
            GameObject Child(string n, Mesh mesh, Material[] mats, bool shadows)
            {
                var c = new GameObject(n); c.transform.SetParent(go.transform, false); c.transform.localScale = Vector3.one * scale;
                c.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = c.AddComponent<MeshRenderer>(); r.sharedMaterials = mats;
                r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off; r.receiveShadows = true;
                r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                return c;
            }
            var c0 = Child("LOD0", near, nearMats, true);
            lods.Add(new LOD(far != null ? lod0Cut : cull, new[] { c0.GetComponent<Renderer>() }));
            if (far != null)
            {
                var c1 = Child("LOD1", far, farMats, false);
                lods.Add(new LOD(cull, new[] { c1.GetComponent<Renderer>() }));
            }
            var lg = go.AddComponent<LODGroup>(); lg.SetLODs(lods.ToArray()); lg.RecalculateBounds();
            var pf = PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + "/TreesReady/" + prefab + ".prefab");
            Object.DestroyImmediate(go);
            int t0 = near.triangles.Length / 3, t1 = far != null ? far.triangles.Length / 3 : 0;
            log.AppendLine($"  {prefab}: {stage}, LOD0 {t0} tris{(far != null ? $", LOD1 {t1} tris" : "")}, capsule r {trunkR:F2} h {colH:F1}");
            return pf;
        }

        public static string Trees()
        {
            var log = new StringBuilder("Trees:\n");
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(DataPath);
            if (data.treeInstanceCount > 0) return $"Trees: ABORTED - {data.treeInstanceCount} trees are already planted; not replacing the prototypes.";
            Folder(PrefabDir + "/TreesReady"); Folder(GenDir + "/Trees");
            string md = GenDir + "/Trees/";
            // adults: Island 1's own meshes. LOD0 = Island 1's LOD1 mesh (the 2300-triangle LOD0 is only for the 12 m around the player
            // and is not worth it on a Redmi), LOD1 = the crown cluster. Materials: the same shaders and textures, no dither band.
            Material[] Mats(string sp, int lod)
            {
                string sfx = lod == 1 ? "L1" : "L2";
                return new[] { CloneMat($"Tree_{sp}Bark_{sfx}", md + $"Island2_{sp}Bark_{sfx}.mat", true), CloneMat($"Tree_{sp}Leaves_{sfx}", md + $"Island2_{sp}Leaves_{sfx}.mat", true) };
            }
            var adults = new[]
            {
                (name: "Pine0", sp: "Pine", r: 0.36f, h: 24f),
                (name: "Pine1", sp: "Pine", r: 0.42f, h: 27.5f),
                (name: "Spruce0", sp: "Spruce", r: 0.33f, h: 16.5f),
                (name: "Beech0", sp: "Beech", r: 0.42f, h: 17.5f),
            };
            var made = new Dictionary<string, GameObject>();
            foreach (var t in adults)
            {
                // LOD0 -> LOD1 at 7 % of the screen height (~ 100 m for a 24 m pine at 60 deg), cull at 0.3 % (never before the 280 m tree distance)
                made[t.name] = MakeTreePrefab("I2_Tree_" + t.name, TreeMesh($"Tree_{t.name}_LOD1"), Mats(t.sp, 1), TreeMesh($"Tree_{t.name}_LOD2"), Mats(t.sp, 2),
                                              1f, t.r * 1.15f, 6f, GrowthStage.Adult, 0.07f, 0.003f, log);
            }
            // young trees / saplings: Island 1's sapling meshes (their materials keep the 52-70 m dither fade) + a young pine = Pine0 at 30 %
            var young = new List<GameObject>();
            Material[] SapMats(string bark, string leaf) => new[]
            {
                AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.FindAssets(bark + " t:Material").Select(AssetDatabase.GUIDToAssetPath).First(p => Path.GetFileNameWithoutExtension(p) == bark)),
                AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.FindAssets(leaf + " t:Material").Select(AssetDatabase.GUIDToAssetPath).First(p => Path.GetFileNameWithoutExtension(p) == leaf)),
            };
            var yPine = MakeTreePrefab("I2_Young_Pine", TreeMesh("Tree_Pine0_LOD1"), Mats("Pine", 1), TreeMesh("Tree_Pine0_LOD2"), Mats("Pine", 2), 0.3f, 0.1f, 2.5f, GrowthStage.Young, 0.07f, 0.01f, log);
            var ySpruce = MakeTreePrefab("I2_Sapling_Spruce", TreeMesh("Tree_SapSpruce"), SapMats("Tree_SapBarkSpruce", "Tree_SapLeavesConifer"), null, null, 1f, 0.08f, 2.2f, GrowthStage.Sapling, 0f, 0.05f, log);
            var yBeech = MakeTreePrefab("I2_Sapling_Beech", TreeMesh("Tree_SapBeech"), SapMats("Tree_SapBarkBeech", "Tree_SapLeavesBeech"), null, null, 1f, 0.09f, 2.6f, GrowthStage.Sapling, 0f, 0.05f, log);
            yPine.GetComponent<TreeGrowthStage>().nextStagePrefab = made["Pine0"];
            ySpruce.GetComponent<TreeGrowthStage>().nextStagePrefab = made["Spruce0"];
            yBeech.GetComponent<TreeGrowthStage>().nextStagePrefab = made["Beech0"];
            foreach (var g in new[] { yPine, ySpruce, yBeech }) EditorUtility.SetDirty(g);
            young.AddRange(new[] { yPine, ySpruce, yBeech });

            // Paint Trees: the new trees first; the old Kenney pines / broadleaf trees / bushes are removed, the five rocks stay (same material kit, not vegetation)
            var old = data.treePrototypes;
            var rocks = old.Where(p => p.prefab != null && (p.prefab.name.StartsWith("I2_Rock") || p.prefab.name.StartsWith("I2_Stone"))).Select(p => p.prefab).ToList();
            var protos = new List<TreePrototype>();
            foreach (var t in adults) protos.Add(new TreePrototype { prefab = made[t.name], bendFactor = 0f });
            foreach (var g in young) protos.Add(new TreePrototype { prefab = g, bendFactor = 0f });
            foreach (var r in rocks) protos.Add(new TreePrototype { prefab = r, bendFactor = 0f });
            data.treePrototypes = protos.ToArray();
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            log.AppendLine($"  Paint Trees: {adults.Length} adults + {young.Count} young + {rocks.Count} rocks = {protos.Count} prototypes (was {old.Length})");
            return log.ToString();
        }

        // ------------------------------------------------------------------ 6. water

        public static string Water()
        {
            var log = new StringBuilder("Water:\n");
            var sh = Shader.Find("Wilds/WaterLite");
            if (sh == null) return "Water: shader Wilds/WaterLite not found (compile error?)";
            var sea = AssetDatabase.LoadAssetAtPath<Material>(GenDir + "/Island2_Sea.mat");
            sea.shader = sh;
            void Look(Material m)
            {
                m.SetColor("_ShallowColor", new Color(0.16f, 0.80f, 0.74f)); m.SetColor("_DeepColor", new Color(0.015f, 0.20f, 0.45f));
                m.SetColor("_FoamColor", new Color(0.95f, 0.98f, 0.98f));
                m.SetFloat("_Absorption", 0.7f); m.SetFloat("_WaveStrength", 0.7f); m.SetFloat("_FoamWidth", 0.9f);
            }
            Look(sea); sea.DisableKeyword("_RIVER"); sea.SetFloat("_River", 0f);
            EditorUtility.SetDirty(sea);

            string riverPath = PrefabDir + "/Island2_River.mat";
            var river = AssetDatabase.LoadAssetAtPath<Material>(riverPath);
            if (river == null) { river = new Material(sh); AssetDatabase.CreateAsset(river, riverPath); }
            river.shader = sh; Look(river);
            river.SetColor("_ShallowColor", new Color(0.20f, 0.78f, 0.70f)); river.SetColor("_DeepColor", new Color(0.03f, 0.30f, 0.46f));
            river.SetFloat("_River", 1f); river.EnableKeyword("_RIVER"); river.SetFloat("_FlowSpeed", 1.3f); river.SetFloat("_DepthRange", 16f);
            river.SetColor("_SkyColor", new Color(0.55f, 0.68f, 0.79f));
            river.renderQueue = (int)RenderQueue.Transparent - 10;
            EditorUtility.SetDirty(river);

            // a flat ribbon, 1 x 1 m: UV.x bank to bank, UV.y downstream; the prefab is scaled 8 x 40 m, rotate / stretch it along the river
            string meshPath = GenDir + "/Island2_RiverStrip.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (mesh == null) { mesh = new Mesh { name = "Island2_RiverStrip" }; AssetDatabase.CreateAsset(mesh, meshPath); }
            int seg = 16;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var n = new List<Vector3>(); var tri = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float z = (float)i / seg;
                v.Add(new Vector3(-0.5f, 0, z - 0.5f)); uv.Add(new Vector2(0, z)); n.Add(Vector3.up);
                v.Add(new Vector3(0.5f, 0, z - 0.5f)); uv.Add(new Vector2(1, z)); n.Add(Vector3.up);
                if (i < seg) { int a = i * 2; tri.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 }); }
            }
            mesh.Clear(); mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetNormals(n); mesh.SetTriangles(tri, 0); mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);

            var go = new GameObject("I2_River_Water");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = river;
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false; mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            go.transform.localScale = new Vector3(8f, 1f, 40f);
            PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + "/I2_River_Water.prefab");
            Object.DestroyImmediate(go);
            AssetDatabase.SaveAssets();
            log.AppendLine("  Island2_Sea.mat -> Wilds/WaterLite (shore map kept); Island2_River.mat + I2_River_Water.prefab (8 x 40 m ribbon, keyword _RIVER)");
            return log.ToString();
        }
    }
}
