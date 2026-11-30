using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Wilds
{
    /// <summary>
    /// The game always runs at High quality on every Android device (no Low/Medium presets): the High URP asset (2048
    /// shadow map, 2 cascades, soft shadows, MSAA 2x, full render scale), full ground-cover radius and density, LOD bias 1.4,
    /// full-resolution textures, 60 fps target. Performance comes from the renderers (pooling, culling, cheap shadow meshes),
    /// never from cutting what is on screen.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class HighQuality : MonoBehaviour
    {
        public UniversalRenderPipelineAsset asset;
        public int targetFrameRate = 60;

        RenderPipelineAsset original;
        float originalLodBias; int originalTextureLimit;

        void Awake()
        {
            original = QualitySettings.renderPipeline; originalLodBias = QualitySettings.lodBias; originalTextureLimit = QualitySettings.globalTextureMipmapLimit;
            if (asset != null) QualitySettings.renderPipeline = asset;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = targetFrameRate;
            QualitySettings.lodBias = 1.4f;                       // LODGroups (logs, stumps) keep their detail far away
            QualitySettings.globalTextureMipmapLimit = 0;         // full-resolution textures
            Shader.SetGlobalFloat("_WildsFadeScale", 1f);         // ground cover at its full draw radius
        }

        void OnDestroy()
        {
            // in the Editor, QualitySettings edits made in Play mode would otherwise stay in ProjectSettings
            if (Application.isEditor) { QualitySettings.renderPipeline = original; QualitySettings.lodBias = originalLodBias; QualitySettings.globalTextureMipmapLimit = originalTextureLimit; }
        }
    }
}
