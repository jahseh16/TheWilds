using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Phase 3C - atmosphere and performance, always at High quality, WITHOUT touching the heightmap (hash compared):
    ///  - one quality level: the High URP asset everywhere (48 m shadows, 1 cascade at 1024, hard shadows filtered by the
    ///    hardware, no MSAA, depth priming, full render scale with automatic dynamic resolution on slow GPUs), applied by the
    ///    HighQuality component; the Low/Medium presets and their HUD button are gone;
    ///  - culling: trees and ground cover per object against the view (TreeField/CoverField), chunks behind hills skipped,
    ///    baked occlusion culling with the terrain as occluder for the scene objects;
    ///  - the GLES sampler budget of Terrain Lit (Phase3A.MobileTerrainSamplerBudget);
    ///  - GPU instancing on every material drawn by the game;
    ///  - sun shafts between the crowns (LightShafts + Wilds/LightShaft);
    ///  - the trees again (Phase 3B: their near objects now cast shadows from a cheap LOD1 shadow mesh) and the floor again
    ///    (Phase 3A: rock strata on the mountain, the cover re-scattered);
    ///  - the scene saved in the forest day (sun at 35 degrees, lower ambient, denser haze: TimeOfDay).
    /// Menu: Wilds/Phase 3C - Atmosphere and performance (keeps heightmap).
    /// </summary>
    public static class Phase3C
    {
        /// <summary>
        /// Baked occlusion culling (Umbra): the terrain is the occluder (hills hide what is behind them); fixed scene objects
        /// are occludees; the pooled near trees and the survivor are culled against it at runtime (dynamic occlusion).
        /// The instanced trees and ground cover are not renderers, so TreeField does its own terrain line-of-sight test.
        /// </summary>
        [MenuItem("Wilds/Bake occlusion culling (terrain occluder)")]
        public static void BakeOcclusion()
        {
            var terrain = Object.FindFirstObjectByType<Terrain>();
            if (terrain == null) return;
            var tflags = GameObjectUtility.GetStaticEditorFlags(terrain.gameObject);
            GameObjectUtility.SetStaticEditorFlags(terrain.gameObject, tflags | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            int occludees = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var go = r.gameObject;
                if (go.GetComponentInParent<TreeField>(true) != null || go.GetComponentInParent<LightShafts>(true) != null) continue;
                if (go.GetComponentInParent<Rigidbody>(true) != null || go.GetComponentInParent<CharacterController>(true) != null) continue;
                var f = GameObjectUtility.GetStaticEditorFlags(go);
                if ((f & StaticEditorFlags.OccludeeStatic) == 0 && (f & StaticEditorFlags.BatchingStatic) != 0)
                { GameObjectUtility.SetStaticEditorFlags(go, f | StaticEditorFlags.OccludeeStatic); occludees++; }
            }
            StaticOcclusionCulling.smallestOccluder = 8f;
            StaticOcclusionCulling.smallestHole = 0.5f;
            StaticOcclusionCulling.backfaceThreshold = 100f;
            var t0 = System.DateTime.Now;
            bool ok = StaticOcclusionCulling.Compute();
            Debug.Log("Wilds: occlusion culling baked=" + ok + " in " + (System.DateTime.Now - t0).TotalSeconds.ToString("F0") + " s, extra occludees " + occludees + ", data size " + StaticOcclusionCulling.umbraDataSize + " bytes");
        }

        /// <summary>
        /// Real gaps in the canopy for the sun shafts: points of the forest floor (3 m grid) with no trunk within 4.5 m but at
        /// least 6 trees within 15 m (an opening inside the forest, not a meadow), dry and not too steep; the widest openings
        /// win, at least 11 m apart. Saplings and bushes do not count as trees. Stored in LightShafts.gaps (xyz, w = radius).
        /// </summary>
        [MenuItem("Wilds/Bake canopy gaps (light shafts)")]
        public static void BakeCanopyGaps()
        {
            var shafts = Object.FindFirstObjectByType<LightShafts>();
            var tf = Object.FindFirstObjectByType<TreeField>();
            var terrain = Object.FindFirstObjectByType<Terrain>();
            if (shafts == null || tf == null || tf.data == null || terrain == null) { Debug.LogError("Wilds: canopy gaps need LightShafts, TreeField and the terrain"); return; }
            var d = tf.data;
            var big = new System.Collections.Generic.List<Vector3>();
            for (int i = 0; i < d.positions.Length; i++)
            {
                var k = tf.kinds[d.kind[i]];
                var m = k.lod2 != null ? k.lod2 : k.lod1;
                if (m != null && m.bounds.max.y * d.scale[i] >= 6f) big.Add(d.positions[i]);
            }
            const float Cell = 15f;
            var grid = new System.Collections.Generic.Dictionary<Vector2Int, System.Collections.Generic.List<Vector3>>();
            foreach (var p in big)
            {
                var key = new Vector2Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell));
                if (!grid.TryGetValue(key, out var l)) grid[key] = l = new System.Collections.Generic.List<Vector3>();
                l.Add(p);
            }
            var wet = new System.Collections.Generic.List<Bounds>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.sharedMaterial != null && r.sharedMaterial.shader != null && r.sharedMaterial.shader.name.Contains("Water")) wet.Add(r.bounds);
            var td = terrain.terrainData; var tp = terrain.transform.position;
            var cand = new System.Collections.Generic.List<Vector4>();
            for (float x = tp.x + 4f; x < tp.x + td.size.x - 4f; x += 3f)
                for (float z = tp.z + 4f; z < tp.z + td.size.z - 4f; z += 3f)
                {
                    var key = new Vector2Int(Mathf.FloorToInt(x / Cell), Mathf.FloorToInt(z / Cell));
                    float dmin = float.MaxValue; int around = 0;
                    for (int gz = key.y - 1; gz <= key.y + 1; gz++)
                        for (int gx = key.x - 1; gx <= key.x + 1; gx++)
                        {
                            if (!grid.TryGetValue(new Vector2Int(gx, gz), out var l)) continue;
                            foreach (var p in l)
                            {
                                float dx = p.x - x, dz = p.z - z, d2 = dx * dx + dz * dz;
                                if (d2 < dmin) dmin = d2;
                                if (d2 < 225f) around++;
                            }
                        }
                    dmin = Mathf.Sqrt(dmin);
                    if (dmin < 4.5f || around < 6) continue;
                    float y = terrain.SampleHeight(new Vector3(x, 0, z)) + tp.y;
                    if (y < 1.5f) continue;
                    var nrm = td.GetInterpolatedNormal((x - tp.x) / td.size.x, (z - tp.z) / td.size.z);
                    if (nrm.y < 0.8f) continue;
                    bool inWater = false;
                    foreach (var b in wet) if (x > b.min.x && x < b.max.x && z > b.min.z && z < b.max.z && y < b.max.y + 0.4f) { inWater = true; break; }
                    if (inWater) continue;
                    cand.Add(new Vector4(x, y, z, Mathf.Min(dmin, 9f) + around * 0.01f));
                }
            cand.Sort((a, b) => b.w.CompareTo(a.w));
            var picked = new System.Collections.Generic.List<Vector4>();
            foreach (var c in cand)
            {
                bool ok = true;
                foreach (var p in picked) { float dx = p.x - c.x, dz = p.z - c.z; if (dx * dx + dz * dz < 121f) { ok = false; break; } }
                if (ok) picked.Add(new Vector4(c.x, c.y, c.z, Mathf.Floor(c.w * 10f) / 10f));
            }
            shafts.gaps = picked.ToArray();
            shafts.trees = tf;
            shafts.clock = Object.FindFirstObjectByType<TimeOfDay>();
            shafts.count = 8;
            EditorUtility.SetDirty(shafts);
            EditorSceneManager.MarkSceneDirty(shafts.gameObject.scene);
            Debug.Log("Wilds: canopy gaps baked: " + picked.Count + " (from " + cand.Count + " open points, " + big.Count + " trees)");
        }

        const string ScenePath = "Assets/Scenes/Main.unity";
        const string Mats = "Assets/Art/Materials";

        [MenuItem("Wilds/Phase 3C - Atmosphere and performance (keeps heightmap)")]
        public static void Apply()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var terrain = Object.FindFirstObjectByType<Terrain>();
            string before = Phase3A.HeightHash(terrain.terrainData);

            // ---- one quality level: High ----
            var high = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/WildsURP_High.asset");
            if (high == null) throw new System.Exception("Wilds: Assets/Settings/WildsURP_High.asset is missing (run Wilds/Setup Phase 2)");
            var so = new SerializedObject(high);
            so.FindProperty("m_ShadowDistance").floatValue = 30f;   // 1024 texels over 30 m: ~3 cm per texel on the ground
            so.FindProperty("m_ShadowCascadeCount").intValue = 1;
            so.FindProperty("m_MainLightShadowmapResolution").intValue = 1024;
            so.FindProperty("m_ShadowDepthBias").floatValue = Phase2Setup.ShadowDepthBias;
            so.FindProperty("m_ShadowNormalBias").floatValue = Phase2Setup.ShadowNormalBias;
            // hard shadows: one hardware-filtered (bilinear PCF) tap per pixel, the cheapest filter for the Adreno 610 inside the
            // forest. (If soft ones come back: URP picks the filter per pixel with a dynamic branch on Android, so the terrain
            // shaders pin it statically to Low - see _SHADOWS_SOFT_LOW in Assets/Shaders/Terrain.)
            so.FindProperty("m_SoftShadowsSupported").boolValue = false;
            so.FindProperty("m_SoftShadowQuality").intValue = (int)SoftShadowQuality.Low;
            so.FindProperty("m_MSAA").intValue = 1;                 // depth priming needs it off
            so.FindProperty("m_RenderScale").floatValue = 1f;
            so.FindProperty("m_UpscalingFilter").intValue = 0;      // Auto (bilinear) when dynamic resolution scales below 1
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(high);
            Phase2Setup.UseEverywhere(high);
            // depth priming: a depth prepass first, then the colour pass with ZTest Equal - overlapping leaves and blades are
            // shaded once per pixel. URP leaves it off on mobile in Auto, so it is forced (every opaque shader has DepthOnly).
            foreach (var rd in high.rendererDataList)
            {
                if (rd is UniversalRendererData urd)
                {
                    urd.depthPrimingMode = DepthPrimingMode.Forced;
                    EditorUtility.SetDirty(urd);
                }
            }
            Phase3A.MobileTerrainSamplerBudget();

            var atm = GameObject.Find("Atmosphere");
            if (atm != null)
            {
                GameObjectUtility.RemoveMonoBehavioursWithMissingScript(atm);          // the old QualityPresets component
                var hq = atm.GetComponent<HighQuality>() ?? atm.AddComponent<HighQuality>();
                hq.asset = high; hq.targetFrameRate = 60;
                var dr = atm.GetComponent<DynamicResolution>() ?? atm.AddComponent<DynamicResolution>();
                dr.asset = high;
                EditorUtility.SetDirty(atm);
            }
            var sun = RenderSettings.sun;
            if (sun != null) { sun.shadows = LightShadows.Hard; sun.shadowStrength = 1f; sun.shadowBias = 0.05f; sun.shadowNormalBias = 0.4f; EditorUtility.SetDirty(sun); }

            // ---- sun shafts ----
            var shaftMat = AssetDatabase.LoadAssetAtPath<Material>(Mats + "/LightShafts.mat");
            if (shaftMat == null) { shaftMat = new Material(Shader.Find("Wilds/LightShaft")); AssetDatabase.CreateAsset(shaftMat, Mats + "/LightShafts.mat"); }
            shaftMat.SetColor("_Color", new Color(1.0f, 0.86f, 0.62f)); shaftMat.SetFloat("_Intensity", 0.30f);
            EditorUtility.SetDirty(shaftMat);
            var shaftsGo = GameObject.Find("LightShafts") ?? new GameObject("LightShafts", typeof(MeshFilter), typeof(MeshRenderer));
            var shafts = shaftsGo.GetComponent<LightShafts>() ?? shaftsGo.AddComponent<LightShafts>();
            shafts.material = shaftMat; shafts.trees = Object.FindFirstObjectByType<TreeField>(); shafts.viewCamera = Camera.main;
            shaftsGo.GetComponent<MeshRenderer>().sharedMaterial = shaftMat;
            EditorUtility.SetDirty(shaftsGo);
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene);

            // ---- trees (cheap shadow meshes) and floor (strata) ----
            Phase3B.Apply();
            Phase3A.Apply();
            scene = EditorSceneManager.GetActiveScene();

            // ---- GPU instancing everywhere it applies ----
            int inst = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Art/Materials" }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m == null || m.shader == null || m.shader.name.Contains("Terrain") || m.shader.name.Contains("Sky") || m.shader.name == "Wilds/LightShaft") continue;
                if (!m.enableInstancing) { m.enableInstancing = true; EditorUtility.SetDirty(m); inst++; }
            }

            // ---- culling ----
            var tf = Object.FindFirstObjectByType<TreeField>();
            if (tf != null) { tf.nearRadius = LodBands.PhysicsRadius; tf.lod0Radius = LodBands.Lod0End; tf.lod1Radius = LodBands.Lod1End; tf.terrainOcclusion = true; EditorUtility.SetDirty(tf); }
            var cf = Object.FindFirstObjectByType<CoverField>();
            if (cf != null) { cf.chunkSize = 16f; EditorUtility.SetDirty(cf); }
            BakeOcclusion();
            BakeCanopyGaps();

            // ---- the scene opens in the forest day ----
            var tod = Object.FindFirstObjectByType<TimeOfDay>();
            if (tod != null) { tod.Preview(TimeOfDay.MomentTimes[1]); EditorUtility.SetDirty(tod); }
            if (tod != null && tod.skyMaterial != null) EditorUtility.SetDirty(tod.skyMaterial);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            string after = Phase3A.HeightHash(Object.FindFirstObjectByType<Terrain>().terrainData);
            if (before != after) Debug.LogError("Wilds: Phase 3C CHANGED the heightmap! " + before + " -> " + after);
            else Debug.Log("Wilds: Phase 3C applied. Heightmap hash unchanged: " + after + ". Instancing switched on for " + inst + " materials.");
        }
    }
}
