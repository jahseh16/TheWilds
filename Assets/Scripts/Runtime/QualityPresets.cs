using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Wilds
{
    /// <summary>
    /// Bajo / Medio / Alto. Each level is a URP asset (shadow distance, shadow-map resolution, cascades, soft shadows, render
    /// scale, MSAA, additional lights) plus the vegetation budget (ground-cover radius, far tree radius, frame-rate target).
    /// The first launch picks a level from the device (RAM, CPU cores, GPU family); the player's choice is then remembered.
    /// URP assets are switched through QualitySettings.renderPipeline, as the Unity manual describes.
    /// </summary>
    public class QualityPresets : MonoBehaviour
    {
        public static readonly string[] Names = { "Baja", "Media", "Alta" };
        const string Key = "wilds_quality";

        public UniversalRenderPipelineAsset[] assets = new UniversalRenderPipelineAsset[3];
        public int Level { get; private set; } = 1;
        public string LevelName => Names[Level];
        public event Action<int> Changed;

        // vegetation budget per level
        static readonly float[] CoverScale = { 0.55f, 0.80f, 1.00f };      // ground cover draw radius and fade, x
        static readonly float[] TreeFar = { 300f, 380f, 450f };            // far tree radius, m
        static readonly int[] TargetFps = { 30, 60, 60 };
        static readonly float[] CoverDensity = { 0.55f, 0.80f, 1.00f };     // share of the ground-cover tufts drawn
        static readonly float[] LodBias = { 0.7f, 1.0f, 1.4f };             // LODGroups (logs, stumps): cull distance scale
        static readonly int[] TextureLimit = { 1, 0, 0 };                   // Low: half-resolution textures (memory, bandwidth)

        RenderPipelineAsset original;
        float originalLodBias; int originalTextureLimit;

        void Awake()
        {
            original = QualitySettings.renderPipeline; originalLodBias = QualitySettings.lodBias; originalTextureLimit = QualitySettings.globalTextureMipmapLimit;
            Level = PlayerPrefs.HasKey(Key) ? Mathf.Clamp(PlayerPrefs.GetInt(Key), 0, 2) : AutoDetect();
            Apply();
        }

        void OnDestroy()
        {
            // in the Editor, QualitySettings edits made in Play mode would otherwise stay in ProjectSettings
            if (Application.isEditor) { QualitySettings.renderPipeline = original; QualitySettings.lodBias = originalLodBias; QualitySettings.globalTextureMipmapLimit = originalTextureLimit; }
        }

        public void Cycle() { Set((Level + 1) % 3); }

        public void Set(int level)
        {
            Level = Mathf.Clamp(level, 0, 2);
            PlayerPrefs.SetInt(Key, Level); PlayerPrefs.Save();
            Apply();
        }

        void Apply()
        {
            if (assets != null && Level < assets.Length && assets[Level] != null) QualitySettings.renderPipeline = assets[Level];
            Application.targetFrameRate = TargetFps[Level];
            Shader.SetGlobalFloat("_WildsFadeScale", CoverScale[Level]);
            var cover = FindFirstObjectByType<CoverField>(); if (cover != null) { cover.radiusScale = CoverScale[Level]; cover.densityKeep = CoverDensity[Level]; }
            QualitySettings.lodBias = LodBias[Level];
            QualitySettings.globalTextureMipmapLimit = TextureLimit[Level];
            var trees = FindFirstObjectByType<TreeField>(); if (trees != null) trees.farRadius = TreeFar[Level];
            Changed?.Invoke(Level);
        }

        /// <summary>
        /// A heuristic first guess (not a benchmark): RAM buckets follow Google's Android guidance (low 2-4 GB, mid 4-8 GB,
        /// high 8 GB+), then old GPU families and few CPU cores cap the level. The player can always change it.
        /// </summary>
        public static int AutoDetect()
        {
            int ram = SystemInfo.systemMemorySize;                    // MB, a little under the marketed figure
            int tier = ram >= 7000 ? 2 : ram >= 3500 ? 1 : 0;
            int cores = SystemInfo.processorCount;
            if (cores <= 4) tier = 0; else if (cores <= 6) tier = Mathf.Min(tier, 1);
            string gpu = SystemInfo.graphicsDeviceName.ToLowerInvariant();
            if (gpu.Contains("adreno"))
            {
                int n = FirstNumber(gpu);
                if (n > 0 && n < 600) tier = 0;                       // Adreno 3xx / 4xx / 5xx
                else if (n > 0 && n < 640) tier = Mathf.Min(tier, 1); // Adreno 6xx entry and mid (610, 619, 620 ...)
            }
            else if (gpu.Contains("mali"))
            {
                if (gpu.Contains("mali-4") || gpu.Contains("mali-t") || gpu.Contains("g31") || gpu.Contains("g51")) tier = 0;
                else if (gpu.Contains("g52") || gpu.Contains("g57")) tier = Mathf.Min(tier, 1);
            }
            else if (gpu.Contains("powervr")) tier = Mathf.Min(tier, 1);
            return tier;
        }

        static int FirstNumber(string s)
        {
            int i = 0; while (i < s.Length && !char.IsDigit(s[i])) i++;
            int v = 0, digits = 0;
            while (i < s.Length && char.IsDigit(s[i]) && digits < 4) { v = v * 10 + (s[i] - '0'); i++; digits++; }
            return v;
        }
    }
}
