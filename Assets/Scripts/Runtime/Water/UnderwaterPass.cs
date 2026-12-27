using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Wilds
{
    /// <summary>
    /// Blur, sway and tint of the image while the camera is under water. WildsWater enqueues it from script on the game camera
    /// only in the frames it is submerged, so no renderer asset carries a feature and it costs nothing above the water.
    /// It reads only the colour of the frame (half resolution copy): no Camera Depth Texture, no Opaque Texture.
    /// </summary>
    public class UnderwaterPass : ScriptableRenderPass
    {
        readonly Material material;

        public UnderwaterPass(Material material)
        {
            this.material = material;
            renderPassEvent = RenderPassEvent.AfterRenderingTransparents;
            requiresIntermediateTexture = true;          // the backbuffer cannot be read
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var data = frame.Get<UniversalResourceData>();
            if (material == null || data.isActiveTargetBackBuffer) return;
            var colour = data.activeColorTexture;
            var desc = graph.GetTextureDesc(colour);
            desc.name = "_WildsUnderwaterHalf";
            desc.width = Mathf.Max(1, desc.width / 2); desc.height = Mathf.Max(1, desc.height / 2);
            desc.clearBuffer = false; desc.msaaSamples = MSAASamples.None; desc.filterMode = FilterMode.Bilinear;
            var half = graph.CreateTexture(desc);
            graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(colour, half, material, 0), "Underwater downsample");
            graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(half, colour, material, 1), "Underwater blur");
        }
    }
}
