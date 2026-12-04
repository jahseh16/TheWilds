using UnityEngine;
using UnityEngine.UI;

namespace Wilds
{
    /// <summary>
    /// Cheap underwater look for mobile (no post-processing, no depth texture): when the main camera is below the water surface
    /// at its position (water-level map baked by the water bucket generator; the sea outside it), the fog turns into a short,
    /// dense deep-teal fog, a translucent tint covers the screen (behind the HUD) and a few slow motes drift around the camera.
    /// Runs after TimeOfDay, which rewrites the fog every LateUpdate, so surfacing restores the normal fog by itself.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public class UnderwaterEffect : MonoBehaviour
    {
        [Header("Water level map (generated)")]
        public TextAsset levelMap;                 // ushort per cell: 0 = no water, else (level + 100) * 100
        public Vector3 origin;                     // world position of cell (0, 0)
        public float cellSize = 2f;
        public int gridSize;
        public float seaLevel;

        [Header("Look")]
        public Color fogColor = new Color(0.035f, 0.13f, 0.16f);
        public float fogDensity = 0.11f;
        public Image tint;                         // full-screen image on an overlay canvas below the HUD
        public ParticleSystem motes;
        [Tooltip("Camera this far below the surface counts as underwater (m).")]
        public float margin = 0.05f;

        ushort[] levels;
        bool under;
        Transform cam;
        Camera camC;
        CameraClearFlags savedClear;
        Color savedBg;

        void Awake()
        {
            if (levelMap != null && gridSize > 0)
            {
                var b = levelMap.bytes;
                int n = Mathf.Min(gridSize * gridSize, b.Length / 2);
                levels = new ushort[gridSize * gridSize];
                for (int i = 0; i < n; i++) levels[i] = (ushort)(b[2 * i] | (b[2 * i + 1] << 8));
            }
            SetUnder(false);
        }

        /// <summary>Water surface height at a world position, or -infinity where there is no water.</summary>
        public float LevelAt(Vector3 p)
        {
            if (levels == null || gridSize <= 0) return seaLevel;
            int x = Mathf.RoundToInt((p.x - origin.x) / cellSize), z = Mathf.RoundToInt((p.z - origin.z) / cellSize);
            if (x < 0 || z < 0 || x >= gridSize || z >= gridSize) return seaLevel;   // open sea around the island
            ushort v = levels[z * gridSize + x];
            return v == 0 ? float.NegativeInfinity : v * 0.01f - 100f;
        }

        void LateUpdate()
        {
            if (cam == null) { var c = Camera.main; if (c == null) return; cam = c.transform; }
            if (camC == null || camC.transform != cam) { if (under) SetUnder(false); camC = cam.GetComponent<Camera>(); }
            Vector3 p = cam.position;
            bool now = p.y < LevelAt(p) - margin;
            if (now != under) SetUnder(now);
            if (!under) return;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogDensity = fogDensity;
            if (motes != null) motes.transform.position = p;
            if (camC != null) camC.backgroundColor = fogColor;
        }

        static readonly int UnderwaterId = Shader.PropertyToID("_WildsUnderwater");

        void OnDisable() { if (under) SetUnder(false); Shader.SetGlobalFloat(UnderwaterId, 0f); }

        void SetUnder(bool on)
        {
            under = on;
            Shader.SetGlobalFloat(UnderwaterId, on ? 1f : 0f);    // the water shader shows its underside only from below the surface
            if (camC != null)
            {
                // the sky is not fogged: under water the background is the water colour (past the terrain's edge, the open sea)
                if (on) { savedClear = camC.clearFlags; savedBg = camC.backgroundColor; camC.clearFlags = CameraClearFlags.SolidColor; camC.backgroundColor = fogColor; }
                else { camC.clearFlags = savedClear; camC.backgroundColor = savedBg; }
            }
            if (tint != null) tint.enabled = on;
            if (motes != null)
            {
                if (on) motes.Play();
                else motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }
    }
}
