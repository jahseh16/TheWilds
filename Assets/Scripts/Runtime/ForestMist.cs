using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// Where the camera is, for the mist of TimeOfDay: Forest = 0 in the open .. 1 deep among the trees (trees standing within
    /// 30 m), High = 0 in the valley .. 1 on a hill (height over the ground around it). Read four times a second and eased over
    /// a few seconds, so the mist closes in while walking under the trees and opens on the way up. TimeOfDay adds it at start.
    /// </summary>
    public class ForestMist : MonoBehaviour
    {
        public const float TreeRadius = 30f;
        public int openTrees = 8, denseTrees = 30;              // trees within TreeRadius: no forest / full forest
        public float lowRise = 5f, highRise = 16f;              // metres over the ground around: valley / hill top
        public float easeSeconds = 2.5f;

        public float Forest { get; private set; }
        public float High { get; private set; }
        /// <summary>Ground height under the camera, eased: the mist lies on it.</summary>
        public float GroundY { get; private set; }
        public int Trees { get; private set; }
        public float Rise { get; private set; }

        TreeField trees;
        Camera cam;
        Vector3 last;
        float next, wantForest, wantHigh, wantGround;
        bool started;

        void Update()
        {
            if (cam == null) cam = Camera.main;
            if (trees == null) trees = FindFirstObjectByType<TreeField>();
            if (cam == null || trees == null) return;
            Vector3 p = cam.transform.position;
            bool jump = !started || (p - last).sqrMagnitude > 400f;         // start, respawn, teleport: no easing
            last = p;
            if (jump || Time.unscaledTime >= next) { next = Time.unscaledTime + 0.25f; Sample(p); }
            float k = jump ? 1f : 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.05f, easeSeconds));
            Forest = Mathf.Lerp(Forest, wantForest, k); High = Mathf.Lerp(High, wantHigh, k); GroundY = Mathf.Lerp(GroundY, wantGround, k);
            started = true;
        }

        void Sample(Vector3 p)
        {
            Trees = trees.TreesWithin(p, TreeRadius);
            wantGround = Ground(p, p.y);
            float sum = 0f;
            for (int i = 0; i < 16; i++)
            {
                float a = i * Mathf.PI / 8f, r = (i & 1) == 0 ? 50f : 100f;
                sum += Ground(new Vector3(p.x + Mathf.Cos(a) * r, 0f, p.z + Mathf.Sin(a) * r), wantGround);
            }
            Rise = p.y - sum / 16f;
            wantHigh = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(lowRise, highRise, Rise));
            wantForest = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(openTrees, denseTrees, Trees)) * (1f - wantHigh);
        }

        /// <summary>Terrain height at p, never under the sea; off every tile, the fallback.</summary>
        static float Ground(Vector3 p, float outside)
        {
            var t = WildsTerrain.At(p);
            if (t == null) return outside;
            Vector3 o = t.transform.position, s = t.terrainData.size;
            if (p.x < o.x || p.z < o.z || p.x > o.x + s.x || p.z > o.z + s.z) return outside;
            return Mathf.Max(0f, t.SampleHeight(p) + o.y);
        }
    }
}
