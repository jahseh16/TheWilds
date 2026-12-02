using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Wilds
{
    /// <summary>
    /// Automatic dynamic resolution, invisible to the player (no setting, no button): the 3D image is rendered between
    /// minScale and 100 % of the screen resolution so the game holds at least minFps. A fast phone that already runs at 30+
    /// fps never leaves 100 %; a slow GPU (Adreno 610 class) drops a few steps. Every effect stays on - only the number of
    /// 3D pixels changes, and the HUD (a screen-space overlay canvas) is always drawn at the full screen resolution.
    /// The frame time is averaged over one second; the scale drops at once when the average is too slow and climbs back
    /// only after several seconds with clear headroom, so it does not oscillate.
    /// </summary>
    [DefaultExecutionOrder(-190)]
    public class DynamicResolution : MonoBehaviour
    {
        public UniversalRenderPipelineAsset asset;
        public float minFps = 30f;
        [Range(0.5f, 1f)] public float minScale = 0.65f;
        public float maxScale = 1f;
        public float step = 0.05f;
        public float raiseHeadroom = 0.80f;     // climb only when frames take < 80 % of the budget at the current scale ...
        public int raiseAfter = 4;              // ... for this many consecutive seconds

        public static float Current { get; private set; } = 1f;

        float original, acc, wait = 3f; int frames, good;

        void Awake()
        {
            if (asset == null) asset = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            if (asset == null) { enabled = false; return; }
            original = asset.renderScale;
            Set(maxScale);
        }

        void OnDisable() { if (asset != null) { asset.renderScale = Application.isEditor ? original : maxScale; Current = asset.renderScale; } }

        void Set(float s)
        {
            s = Mathf.Clamp(Mathf.Round(s / 0.05f) * 0.05f, minScale, maxScale);
            Current = s;
            if (!Mathf.Approximately(asset.renderScale, s)) asset.renderScale = s;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (wait > 0f) { wait -= dt; return; }              // loading, pool warm-up, resume from background
            if (dt > 0.25f) return;                             // a hitch is not the GPU load
            acc += dt; frames++;
            if (acc < 1f) return;
            float ms = acc / frames * 1000f, budget = 1000f / minFps;
            acc = 0f; frames = 0;
            if (ms > budget * 1.03f && Current > minScale)
            {
                // GPU time scales with the pixel count: aim straight at the budget, at least one step
                float s = Current * Mathf.Sqrt(budget / ms);
                Set(Mathf.Min(s, Current - step));
                good = 0; wait = 1f;                            // let the new size settle before measuring again
            }
            else if (ms < budget * raiseHeadroom * (Current * Current) / ((Current + step) * (Current + step)) && Current < maxScale)
            {
                if (++good >= raiseAfter) { Set(Current + step); good = 0; wait = 1f; }
            }
            else good = 0;
        }
    }
}
