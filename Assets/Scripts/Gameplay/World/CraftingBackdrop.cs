using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Wilds.Gameplay
{
    [RequireComponent(typeof(RawImage))]
    internal sealed class CraftingBackdrop : MonoBehaviour
    {
        static readonly int quarter = Shader.PropertyToID("_WildsCraftQuarter");
        static readonly int scratch = Shader.PropertyToID("_WildsCraftScratch");
        RawImage glass;
        RenderTexture still;
        Camera pending;
        bool recorded;

        void Awake()
        {
            glass = GetComponent<RawImage>();
            glass.raycastTarget = false;
            glass.color = new Color(1, 1, 1, QualitySettings.activeColorSpace == ColorSpace.Linear ? .32f : .59f);
            glass.enabled = false;
        }

        internal void Capture(Camera camera)
        {
            // URP can skip the intermediate color buffer for offscreen cameras.
            if (still != null || !isActiveAndEnabled || camera == null || camera.targetTexture != null ||
                !camera.isActiveAndEnabled || !CameraCaptureBridge.enabled) return;

            still = RenderTexture.GetTemporary(Mathf.Max(1, camera.pixelWidth / 8),
                Mathf.Max(1, camera.pixelHeight / 8), 0, RenderTextureFormat.ARGB32);
            still.filterMode = FilterMode.Bilinear;
            still.wrapMode = TextureWrapMode.Clamp;
            pending = camera;
            CameraCaptureBridge.AddCaptureAction(camera, Copy);
            StartCoroutine(ShowAfterRender());
        }

        IEnumerator ShowAfterRender()
        {
            // URP enumerates capture callbacks during rendering. Remove ours outside that loop.
            yield return null;
            Unsubscribe();
            if (!recorded)
            {
                Release();
                yield break;
            }
            glass.texture = still;
            glass.enabled = true;
        }

        void Copy(RenderTargetIdentifier source, CommandBuffer cmd)
        {
            if (recorded || still == null) return;
            var material = Blitter.GetBlitMaterial(TextureDimension.Tex2D);
            int pass = material.FindPass("Bilinear");
            if (pass < 0) return;

            int w = still.width, h = still.height;
            cmd.GetTemporaryRT(quarter, w * 2, h * 2, 0, FilterMode.Bilinear, RenderTextureFormat.ARGB32);
            Blit(cmd, source, quarter, material, pass, Vector2.zero);
            Blit(cmd, quarter, still, material, pass, Vector2.zero);
            cmd.ReleaseTemporaryRT(quarter);

            // Opposite half-texel shifts give a centered 3x3 tent filter at 1/8 resolution.
            var offset = new Vector2(.5f / w, .5f / h);
            cmd.GetTemporaryRT(scratch, w, h, 0, FilterMode.Bilinear, RenderTextureFormat.ARGB32);
            Blit(cmd, still, scratch, material, pass, offset);
            Blit(cmd, scratch, still, material, pass, -offset);
            cmd.ReleaseTemporaryRT(scratch);
            recorded = true;
        }

        static void Blit(CommandBuffer cmd, RenderTargetIdentifier source, RenderTargetIdentifier target,
            Material material, int pass, Vector2 offset)
        {
            cmd.SetRenderTarget(target, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store);
            Blitter.BlitTexture(cmd, source, new Vector4(1, 1, offset.x, offset.y), material, pass);
        }

        void Unsubscribe()
        {
            if (pending != null) CameraCaptureBridge.RemoveCaptureAction(pending, Copy);
            pending = null;
        }

        void OnDisable()
        {
            StopAllCoroutines();
            Unsubscribe();
            glass.enabled = false;
            glass.texture = null;
            Release();
        }

        void Release()
        {
            if (still != null) RenderTexture.ReleaseTemporary(still);
            still = null;
            recorded = false;
        }
    }
}
