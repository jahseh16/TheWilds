using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Phase 3D - the active bubble, felling on demand and the mountain from afar, WITHOUT touching the heightmap (hash compared):
    ///  - trees: LOD0 to 48 m, LOD1 to 100 m, LOD2 beyond (overlapping dither bands, LodBands), all instanced; the near prefab
    ///    is only an invisible hit object within 12 m (tree meshes and materials rebuilt in place: Phase3B.RebuildMeshes);
    ///  - shadows from the LOD1 mesh for every tree in range, casters chosen by distance with hysteresis (TreeField);
    ///  - felling: a real-bark stump (CC0 tree_stump scans) and cut logs (the CC0 dead_tree_trunk scan, scaled to a log) instead
    ///    of the orange primitive cylinder; bark chips on every hit; no wobble;
    ///  - mountain: altitude fog and far rock detail in Wilds/Terrain Lit (HighQuality pushes the texture), far plane 900 m.
    /// Menu: Wilds/Phase 3D - Bubble, felling and mountain (keeps heightmap).
    /// </summary>
    public static class Phase3D
    {
        const string ScenePath = "Assets/Scenes/Main.unity";
        const string Floor = "Assets/Art/Generated/Floor";
        const string Mats = "Assets/Art/Materials";
        const string CC0 = "Assets/Art/Imported/CC0";

        [MenuItem("Wilds/Phase 3D - Bubble, felling and mountain (keeps heightmap)")]
        public static void Apply()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var terrain = Object.FindFirstObjectByType<Terrain>();
            string before = Phase3A.HeightHash(terrain.terrainData);

            // ---- tree meshes and the material dither bands of the new LOD ranges (placements kept) ----
            Phase3B.RebuildMeshes();
            scene = EditorSceneManager.GetActiveScene();

            // ---- the cut log (as in The Forest): a straight thick cylinder with brown bark on the sides and two flat light-wood
            // caps with tree rings at both ends. Bark = CC0 pine bark scan, caps = CC0 ambientCG Tree End 004 ----
            var barkMat = LogMaterial("LogBark", Tex(CC0 + "/Trees/pine_bark2_diff.jpg", false), Tex(CC0 + "/Trees/pine_bark2_nor.jpg", true), new Color(0.82f, 0.74f, 0.68f));
            var endMat = LogMaterial("LogEnd", Tex(CC0 + "/Debris/log_end_diff.jpg", false), Tex(CC0 + "/Debris/log_end_nor.jpg", true), new Color(0.96f, 0.93f, 0.86f));
            foreach (var n in new[] { "Debris_dead_tree_trunk", "Debris_dead_tree_trunk_02", "Debris_tree_stump_01", "Debris_tree_stump_02" })
            {
                var dm = AssetDatabase.LoadAssetAtPath<Material>(Mats + "/" + n + ".mat");
                if (dm != null) { dm.SetFloat("_NoReceive", 1f); dm.EnableKeyword("_RECEIVE_SHADOWS_OFF"); EditorUtility.SetDirty(dm); }
            }
            const float logLen = 1.7f, logRadius = 0.32f;          // a real trunk section, not a branch
            var logMesh = BuildLog(logLen, logRadius);
            AssetDatabase.DeleteAsset(Floor + "/LogCut.asset");
            AssetDatabase.CreateAsset(logMesh, Floor + "/LogCut.asset");
            logMesh = AssetDatabase.LoadAssetAtPath<Mesh>(Floor + "/LogCut.asset");
            const string logPath = "Assets/Prefabs/LogDrop.prefab";
            var root = PrefabUtility.LoadPrefabContents(logPath);
            var vis = root.transform.Find("Cylinder") ?? root.transform.Find("Log");
            if (vis != null)
            {
                vis.name = "Log";
                vis.localPosition = new Vector3(0f, logRadius - 0.12f - 0.015f, 0f);    // the drop is placed 0.12 m above the ground: the log rests on it
                vis.localRotation = Quaternion.identity; vis.localScale = Vector3.one;
                vis.GetComponent<MeshFilter>().sharedMesh = logMesh;
                var mr = vis.GetComponent<MeshRenderer>(); mr.sharedMaterials = new[] { barkMat, endMat };
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                var col = vis.GetComponent<Collider>(); if (col != null) Object.DestroyImmediate(col, true);
                var pick = root.GetComponent<SphereCollider>();
                if (pick != null) { pick.radius = 0.7f; pick.center = new Vector3(0f, 0.3f, 0f); }
                PrefabUtility.SaveAsPrefabAsset(root, logPath);
            }
            else Debug.LogWarning("Wilds: LogDrop prefab has no visual child");
            PrefabUtility.UnloadPrefabContents(root);

            // ---- TreeField: radii, stumps, chips ----
            var tf = Object.FindFirstObjectByType<TreeField>();
            if (tf != null)
            {
                tf.nearRadius = LodBands.PhysicsRadius; tf.lod0Radius = LodBands.Lod0End; tf.lod1Radius = LodBands.Lod1End;
                tf.proxyHysteresis = 4f; tf.prewarmPerKind = 8; tf.farRadius = 290f;
                var m1 = AssetDatabase.LoadAssetAtPath<Mesh>(Floor + "/Debris_tree_stump_01.asset");
                var m2 = AssetDatabase.LoadAssetAtPath<Mesh>(Floor + "/Debris_tree_stump_02.asset");
                tf.stumpMeshes = new[] { m1, m2 };
                tf.stumpMaterials = new[] { AssetDatabase.LoadAssetAtPath<Material>(Mats + "/Debris_tree_stump_01.mat"), AssetDatabase.LoadAssetAtPath<Material>(Mats + "/Debris_tree_stump_02.mat") };
                tf.stumpMeshWidth = m1 != null ? Mathf.Max(m1.bounds.size.x, m1.bounds.size.z) : 1.5f;
                tf.chipMaterial = barkMat;
                EditorUtility.SetDirty(tf);
            }

            // ---- mountain: far rock detail + altitude fog (HighQuality pushes them), far plane ----
            var hq = Object.FindFirstObjectByType<HighQuality>();
            if (hq != null)
            {
                var rock = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Imported/CC0/Terrain/aerial_rocks_02_diff.png");
                hq.farRock = rock;
                if (rock != null) hq.farRockMeanLuma = MeanLuma(rock);
                EditorUtility.SetDirty(hq);
            }
            var dyn = Object.FindFirstObjectByType<DynamicResolution>();
            if (dyn != null) { dyn.minScale = 0.78f; EditorUtility.SetDirty(dyn); }
            var cam = Camera.main;
            if (cam != null) { cam.farClipPlane = 900f; EditorUtility.SetDirty(cam); }

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            string after = Phase3A.HeightHash(Object.FindFirstObjectByType<Terrain>().terrainData);
            if (before != after) Debug.LogError("Wilds: Phase 3D CHANGED the heightmap! " + before + " -> " + after);
            else Debug.Log("Wilds: Phase 3D applied. Heightmap hash unchanged: " + after);
        }

        static Texture2D Tex(string path, bool normal)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null && normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (t == null) throw new System.Exception("Missing texture " + path);
            return t;
        }

        static Material LogMaterial(string name, Texture2D diff, Texture2D nor, Color tint)
        {
            string p = Mats + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(Shader.Find("Wilds/Vegetation")); AssetDatabase.CreateAsset(m, p); }
            m.shader = Shader.Find("Wilds/Vegetation");
            m.SetTexture("_BaseMap", diff); m.SetColor("_BaseColor", tint);
            m.SetFloat("_Cutoff", 0f); m.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Back);
            m.SetFloat("_Wind", 0f); m.SetFloat("_FlipBackNormals", 1f); m.SetFloat("_AOStrength", 1f);
            m.SetFloat("_TransStrength", 0f); m.SetFloat("_TintVar", 0f);
            m.SetVector("_LodIn", Vector4.zero); m.SetVector("_LodOut", Vector4.zero); m.SetFloat("_FadeStart", 0f); m.SetFloat("_FadeEnd", 0f);
            m.SetTexture("_BumpMap", nor); m.SetFloat("_UseNormalMap", 1f); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP");
            m.SetFloat("_NoReceive", 1f); m.EnableKeyword("_RECEIVE_SHADOWS_OFF");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A log lying along x: a straight cylinder (submesh 0, bark UVs in metres) and two flat caps (submesh 1, the end-grain disc
        /// mapped inside the photo's circle). Vertex colour: AO 1, no wind sway. Tangents for the normal maps.</summary>
        static Mesh BuildLog(float length, float radius)
        {
            const int N = 20; const float tile = 0.9f, discRadiusUV = 0.40f;
            var g = new MeshGeo(2);
            float hx = length * 0.5f, circ = 2f * Mathf.PI * radius;
            for (int k = 0; k <= N; k++)
            {
                float a = 2f * Mathf.PI * k / N, c = Mathf.Cos(a), s = Mathf.Sin(a);
                var nrm = new Vector3(0, c, s); var tan = new Vector4(0, -s, c, 1);
                g.Vtx(new Vector3(-hx, radius * c, radius * s), nrm, new Vector2(circ * k / N / tile, 0f), 1f, 0f, tan);
                g.Vtx(new Vector3(hx, radius * c, radius * s), nrm, new Vector2(circ * k / N / tile, length / tile), 1f, 0f, tan);
            }
            for (int k = 0; k < N; k++)
            {
                int a = k * 2, b = a + 1, c2 = a + 2, d = a + 3;
                g.Tri(0, a, c2, b); g.Tri(0, b, c2, d);
            }
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? -hx : hx; var nrm = new Vector3(side == 0 ? -1 : 1, 0, 0);
                var tan = new Vector4(0, 0, 1, side == 0 ? 1 : -1);
                int centre = g.Vtx(new Vector3(x, 0, 0), nrm, new Vector2(0.5f, 0.5f), 1f, 0f, tan);
                int first = g.Count;
                for (int k = 0; k <= N; k++)
                {
                    float a = 2f * Mathf.PI * k / N, c = Mathf.Cos(a), s = Mathf.Sin(a);
                    g.Vtx(new Vector3(x, radius * c, radius * s), nrm, new Vector2(0.5f + discRadiusUV * s, 0.5f + discRadiusUV * c), 1f, 0f, tan);
                }
                for (int k = 0; k < N; k++)
                {
                    if (side == 1) g.Tri(1, centre, first + k, first + k + 1);     // winding so that each cap faces outward (+x / -x)
                    else g.Tri(1, centre, first + k + 1, first + k);
                }
            }
            var m = g.ToMesh("LogCut");
            return m;
        }

        /// <summary>Mean luminance of a texture (read from the source file: the imported one may be compressed / not readable).</summary>
        static float MeanLuma(Texture2D t)
        {
            var path = AssetDatabase.GetAssetPath(t);
            var tmp = new Texture2D(2, 2);
            if (!tmp.LoadImage(System.IO.File.ReadAllBytes(path))) { Object.DestroyImmediate(tmp); return 0.42f; }
            var px = tmp.GetPixels32(); double sum = 0;
            for (int i = 0; i < px.Length; i += 7)
            {
                // the texture is sRGB; the shader reads it linear
                float r = Mathf.GammaToLinearSpace(px[i].r / 255f), g = Mathf.GammaToLinearSpace(px[i].g / 255f), b = Mathf.GammaToLinearSpace(px[i].b / 255f);
                sum += 0.30 * r + 0.59 * g + 0.11 * b;
            }
            Object.DestroyImmediate(tmp);
            return Mathf.Clamp((float)(sum / (px.Length / 7.0)), 0.05f, 1f);
        }
    }
}
