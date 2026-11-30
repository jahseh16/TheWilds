using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Phase 2 (atmosphere, day/night, shadows, quality) applied ON TOP of the existing scene. It never touches the terrain
    /// (heightmap, alphamaps, layers): it only adds the Atmosphere object (TimeOfDay + QualityPresets), creates the three
    /// URP quality assets, and updates the campfire prefab. Safe to run again. Menu: Wilds/Setup Phase 2 (keeps terrain).
    /// </summary>
    public static class Phase2Setup
    {
        const string ScenePath = "Assets/Scenes/Main.unity";
        const string Settings = "Assets/Settings";
        const string Source = Settings + "/Mobile_RPAsset.asset";

        struct Preset { public string name; public float distance; public int resolution; public int cascades; public bool soft; public int softQuality; public float renderScale; public int msaa; public int perObjectLights; }

        // Shadow budget per level. Medium is the Adreno 610 target: ONE cascade over ~40 m at 1024, hard edges (Unity warns that
        // soft shadows are costly on tile-based GPUs). High adds a second cascade and low-quality soft shadows, Low shrinks everything.
        static readonly Preset[] Presets =
        {
            new Preset { name = "Low",    distance = 25f, resolution = 512,  cascades = 1, soft = false, softQuality = 1, renderScale = 0.70f, msaa = 1, perObjectLights = 1 },
            new Preset { name = "Medium", distance = 40f, resolution = 1024, cascades = 1, soft = false, softQuality = 1, renderScale = 0.85f, msaa = 1, perObjectLights = 2 },
            new Preset { name = "High",   distance = 60f, resolution = 2048, cascades = 2, soft = true,  softQuality = 1, renderScale = 1.00f, msaa = 2, perObjectLights = 4 },
        };

        [MenuItem("Wilds/Setup Phase 2 (keeps terrain)")]
        public static void Apply()
        {
            var urp = CreateUrpAssets();
            PatchCampfire();
            ApplyToScene(urp);
            Debug.Log("Wilds: Phase 2 applied (TimeOfDay, QualityPresets, 3 URP assets, campfire light). Terrain untouched.");
        }

        static UniversalRenderPipelineAsset[] CreateUrpAssets()
        {
            var result = new UniversalRenderPipelineAsset[Presets.Length];
            for (int i = 0; i < Presets.Length; i++)
            {
                var p = Presets[i];
                string path = Settings + "/WildsURP_" + p.name + ".asset";
                if (AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path) == null) AssetDatabase.CopyAsset(Source, path);
                var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
                var so = new SerializedObject(asset);
                so.FindProperty("m_ShadowDistance").floatValue = p.distance;
                so.FindProperty("m_ShadowCascadeCount").intValue = p.cascades;
                so.FindProperty("m_MainLightShadowmapResolution").intValue = p.resolution;
                so.FindProperty("m_SoftShadowsSupported").boolValue = p.soft;
                so.FindProperty("m_SoftShadowQuality").intValue = p.softQuality;
                so.FindProperty("m_RenderScale").floatValue = p.renderScale;
                so.FindProperty("m_MSAA").intValue = p.msaa;
                so.FindProperty("m_AdditionalLightsPerObjectLimit").intValue = p.perObjectLights;
                so.FindProperty("m_Cascade2Split").floatValue = 0.28f;          // the near cascade covers the first 28 % of the distance
                so.FindProperty("m_ShadowDepthBias").floatValue = 1f;
                so.FindProperty("m_ShadowNormalBias").floatValue = 1f;
                so.FindProperty("m_SupportsHDR").boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(asset);
                result[i] = asset;
            }
            AssetDatabase.SaveAssets();
            return result;
        }

        /// <summary>The campfire light: warm, wide enough to show the trunks around the camp, no shadow, flickering.</summary>
        public static void PatchCampfire()
        {
            const string path = "Assets/Prefabs/Campfire.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) return;
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var lamp = root.GetComponentInChildren<Light>(true);
                if (lamp != null)
                {
                    lamp.type = LightType.Point; lamp.color = new Color(1f, 0.55f, 0.22f); lamp.intensity = 3.2f; lamp.range = 14f;
                    lamp.shadows = LightShadows.None; lamp.renderMode = LightRenderMode.ForcePixel;
                    if (lamp.GetComponent<Wilds.FireFlicker>() == null) lamp.gameObject.AddComponent<Wilds.FireFlicker>();
                }
                // the flame: unlit, glowing orange with a pale core (a lit brown ball looked like a log at night)
                var flameMat = UnlitMat("FireFlame", new Color(1f, 0.55f, 0.12f)); var coreMat = UnlitMat("FireCore", new Color(1f, 0.88f, 0.45f));
                foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr.name == "Core") continue;
                    var mf = mr.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null && mf.sharedMesh.name == "Sphere") { mr.sharedMaterial = flameMat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false; }
                }
                if (root.transform.Find("Core") == null)
                {
                    var core = GameObject.CreatePrimitive(PrimitiveType.Sphere); core.name = "Core";
                    Object.DestroyImmediate(core.GetComponent<Collider>());
                    core.transform.SetParent(root.transform, false); core.transform.localPosition = new Vector3(0, 0.42f, 0); core.transform.localScale = new Vector3(0.20f, 0.42f, 0.20f);
                    var cmr = core.GetComponent<MeshRenderer>(); cmr.sharedMaterial = coreMat; cmr.shadowCastingMode = ShadowCastingMode.Off; cmr.receiveShadows = false;
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static Material UnlitMat(string name, Color c)
        {
            string p = "Assets/Art/Materials/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(m, p); }
            m.SetColor("_BaseColor", c); EditorUtility.SetDirty(m);
            return m;
        }

        public static void ApplyToScene(UniversalRenderPipelineAsset[] urp)
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            var sun = RenderSettings.sun != null ? RenderSettings.sun : Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            var skyMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Sky.mat");
            var water = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                              .Where(r => r.sharedMaterial != null && r.sharedMaterial.shader != null && r.sharedMaterial.shader.name == "Wilds/Water").Cast<Renderer>().ToArray();

            var go = GameObject.Find("Atmosphere");
            if (go == null) go = new GameObject("Atmosphere");
            var tod = go.GetComponent<TimeOfDay>() ?? go.AddComponent<TimeOfDay>();
            tod.sun = sun; tod.skyMaterial = skyMat; tod.water = water; tod.dayLengthSeconds = 1200f; tod.running = true;
            var qp = go.GetComponent<QualityPresets>() ?? go.AddComponent<QualityPresets>();
            qp.assets = urp;

            if (sun != null) { sun.shadows = LightShadows.Hard; sun.shadowStrength = 1f; }
            tod.Preview(0.40f);                          // the scene opens in the humid-forest day
            foreach (var r in water) if (r.sharedMaterial != null) EditorUtility.SetDirty(r.sharedMaterial);
            if (skyMat != null) EditorUtility.SetDirty(skyMat);
            EditorUtility.SetDirty(go);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
