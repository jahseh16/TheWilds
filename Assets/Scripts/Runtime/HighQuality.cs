using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Wilds
{
    /// <summary>
    /// The game always runs at High quality on every Android device (no Low/Medium presets): the High URP asset (1024
    /// shadow map, 1 cascade over 48 m, hard shadows, no MSAA, depth priming, automatic dynamic resolution), full ground-cover radius and density, LOD bias 1.4,
    /// full-resolution textures, 60 fps target. Performance comes from the renderers (pooling, culling, cheap shadow meshes),
    /// never from cutting what is on screen.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class HighQuality : MonoBehaviour
    {
        public UniversalRenderPipelineAsset asset;
        public int targetFrameRate = 60;

        [Header("Terrain detail")]
        public bool flatGround = true;                  // ground normal maps off, only the rock keeps its own
        public float terrainBasemapDistance = 40f;      // past this each terrain patch is one baked texture

        [Header("Mountain from afar (Wilds terrain shader)")]
        public Texture2D farRock;                     // real rock scan for the far terrain (limestone, rock023)
        public float farRockTile = 14f, farRockStrength = 0.85f, farRockMeanLuma = 0.42f;
        public float altitudeFogStart = 20f, altitudeFogEnd = 140f, altitudeFogFactor = 0.5f;

        RenderPipelineAsset original;
        float originalLodBias; int originalTextureLimit;

        void Awake()
        {
            original = QualitySettings.renderPipeline; originalLodBias = QualitySettings.lodBias; originalTextureLimit = QualitySettings.globalTextureMipmapLimit;
            if (asset != null) QualitySettings.renderPipeline = asset;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = targetFrameRate;
            QualitySettings.lodBias = 0.5f;                       // only logs and stumps have LODGroups: gone past ~60 m and ~125 m
            QualitySettings.globalTextureMipmapLimit = 0;         // full-resolution textures
            Shader.SetGlobalFloat("_WildsFadeScale", 1f);         // ground cover at its full draw radius
            if (flatGround) Shader.EnableKeyword(FlatGroundKeyword);
            PerfProbe.StartIfRequested(gameObject);               // device cost breakdown, only with the launch extra
            Shader.SetGlobalVector("_WildsAltFog", new Vector4(altitudeFogStart, altitudeFogEnd, altitudeFogFactor, 0f));
            if (farRock != null)
            {
                Shader.SetGlobalTexture("_WildsFarRock", farRock);
                Shader.SetGlobalVector("_WildsFarRock_ST", new Vector4(1f / Mathf.Max(1f, farRockTile), farRockStrength, 1f / Mathf.Max(0.05f, farRockMeanLuma), 0f));
            }
            Primed = GlobalKeyword.Create("WILDS_DEPTH_PRIMED");
            RenderPipelineManager.beginCameraRendering += BeginCamera;
        }

        public const string FlatGroundKeyword = "WILDS_SPLAT_FLATGROUND";

        void Start()
        {
            foreach (var t in Terrain.activeTerrains) SetBasemapDistance(t, terrainBasemapDistance);
        }

        // Both islands share the same switch distance. Keep the shader's 28–39 m band in
        // proportion when PerfProbe changes the distance, including the 100 m scope.
        internal static void SetBasemapDistance(Terrain terrain, float distance)
        {
            terrain.basemapDistance = distance;
            Shader.SetGlobalFloat("_WildsTerrainFadeScale", 40f / Mathf.Max(1f, distance));
        }

        /// <summary>
        /// The game camera is depth primed (forced on the High renderer): its colour pass runs with ZTest Equal after an
        /// alpha-tested depth prepass, so the vegetation shader drops its own discard there (WILDS_DEPTH_PRIMED) and the GPU
        /// can reject hidden leaves before shading them. Every other camera (scene view, previews) keeps the alpha test.
        /// </summary>
        public static bool DepthPrimedShading = true;
        static GlobalKeyword Primed;            // created in Awake (not allowed in a static initializer)

        static void BeginCamera(ScriptableRenderContext ctx, Camera cam)
        {
            bool primed = DepthPrimedShading && cam.cameraType == CameraType.Game && IsPrimed(cam);
            if (Shader.IsKeywordEnabled(Primed) != primed) Shader.SetKeyword(Primed, primed);
        }

        static bool IsPrimed(Camera cam)
        {
            var urp = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            if (urp == null || urp.msaaSampleCount > 1) return false;
            return urp.scriptableRenderer is UniversalRenderer r && r.depthPrimingMode == DepthPrimingMode.Forced;
        }

        void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            Shader.SetKeyword(Primed, false);
            Shader.DisableKeyword(FlatGroundKeyword);
            // in the Editor, QualitySettings edits made in Play mode would otherwise stay in ProjectSettings
            if (Application.isEditor) { QualitySettings.renderPipeline = original; QualitySettings.lodBias = originalLodBias; QualitySettings.globalTextureMipmapLimit = originalTextureLimit; }
        }
    }
}
