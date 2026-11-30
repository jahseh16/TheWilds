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
    ///  - one quality level: the High URP asset everywhere (70 m shadows, 2 cascades at 2048, soft shadows, MSAA 2x, full
    ///    render scale), applied by the HighQuality component; the Low/Medium presets and their HUD button are gone;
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
            so.FindProperty("m_ShadowDistance").floatValue = 70f;
            so.FindProperty("m_ShadowCascadeCount").intValue = 2;
            so.FindProperty("m_Cascade2Split").floatValue = 0.25f;
            so.FindProperty("m_MainLightShadowmapResolution").intValue = 2048;
            so.FindProperty("m_SoftShadowsSupported").boolValue = true;
            so.FindProperty("m_MSAA").intValue = 2;
            so.FindProperty("m_RenderScale").floatValue = 1f;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(high);
            Phase2Setup.UseEverywhere(high);
            Phase3A.MobileTerrainSamplerBudget();

            var atm = GameObject.Find("Atmosphere");
            if (atm != null)
            {
                GameObjectUtility.RemoveMonoBehavioursWithMissingScript(atm);          // the old QualityPresets component
                var hq = atm.GetComponent<HighQuality>() ?? atm.AddComponent<HighQuality>();
                hq.asset = high; hq.targetFrameRate = 60;
                EditorUtility.SetDirty(atm);
            }
            var sun = RenderSettings.sun;
            if (sun != null) { sun.shadows = LightShadows.Soft; sun.shadowStrength = 1f; sun.shadowBias = 0.05f; sun.shadowNormalBias = 0.4f; EditorUtility.SetDirty(sun); }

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
