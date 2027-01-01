using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Wilds
{
    /// <summary>
    /// The forest behind the entry menus, blurred while it keeps moving: 1/2, 1/4 and 1/8 of the screen and back (see
    /// WildsMenuBlur.shader). NetworkMenu enqueues it from script only while such a menu is open, so no renderer asset carries a
    /// feature and in the game it does not exist: no pass, no textures, no intermediate target because of it.
    /// </summary>
    public class MenuBlurPass : ScriptableRenderPass
    {
        readonly Material material;
        static readonly string[] Names = { "_MenuBlur2", "_MenuBlur4", "_MenuBlur8", "_MenuBlurBack4" };

        public MenuBlurPass(Material material)
        {
            this.material = material;
            renderPassEvent = RenderPassEvent.AfterRenderingTransparents + 1;      // after UnderwaterPass
            requiresIntermediateTexture = true;                                    // the backbuffer cannot be read
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var data = frame.Get<UniversalResourceData>();
            if (material == null || data.isActiveTargetBackBuffer) return;
            var colour = data.activeColorTexture;
            var full = graph.GetTextureDesc(colour);
            TextureHandle Small(int n, int part)
            {
                var d = full;
                d.name = Names[n]; d.width = Mathf.Max(1, full.width / part); d.height = Mathf.Max(1, full.height / part);
                d.clearBuffer = false; d.msaaSamples = MSAASamples.None; d.filterMode = FilterMode.Bilinear;
                return graph.CreateTexture(d);
            }
            void Blit(TextureHandle from, TextureHandle to, int pass, string name) => graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(from, to, material, pass), name);
            TextureHandle half = Small(0, 2), quarter = Small(1, 4), eighth = Small(2, 8), back = Small(3, 4);
            Blit(colour, half, 0, "Menu blur 1/2"); Blit(half, quarter, 0, "Menu blur 1/4"); Blit(quarter, eighth, 0, "Menu blur 1/8");
            // straight from 1/4 to the screen: the 1/2 step on the way up would cost more than it shows
            Blit(eighth, back, 1, "Menu blur up 1/4"); Blit(back, colour, 1, "Menu blur up");
        }
    }
}
