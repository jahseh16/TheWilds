using System.Collections.Generic;
using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// A campfire light: warm, flickering (two octaves of noise on intensity, range and colour; the light never moves and casts
    /// no shadow, so there is nothing to flicker in the shadow map). The nearest lit fire is also published to the Wilds shaders
    /// (_WildsFirePos / _WildsFireColor) because instanced trees and grass do not receive URP additional lights.
    /// </summary>
    [RequireComponent(typeof(Light))]
    public class FireFlicker : MonoBehaviour
    {
        public float flickerAmount = 0.30f;
        public float shaderGain = 0.50f;        // how strongly the Wilds shaders light their surfaces with this fire
        [Tooltip("A flame carried in the hand: it counts as the nearest fire only when no fixed fire is near.")]
        public bool portable;
        [Tooltip("Too small to be heard: a candle.")] public bool silent;
        const float FixedReach = 25f;           // m: inside this a campfire keeps its glow and sound, however close the torch

        static readonly List<FireFlicker> all = new List<FireFlicker>();
        static readonly int FirePos = Shader.PropertyToID("_WildsFirePos"), FireColor = Shader.PropertyToID("_WildsFireColor");

        Light lamp;
        float baseIntensity, baseRange, seed;
        Color baseColor;
        Color current;

        void Awake()
        {
            lamp = GetComponent<Light>();
            baseIntensity = lamp.intensity; baseRange = lamp.range; baseColor = lamp.color; current = baseColor;
            seed = Random.value * 100f;
        }

        void OnEnable() { all.Add(this); }
        void OnDisable() { all.Remove(this); }

        void Update()
        {
            float t = Time.time;
            float n = Mathf.PerlinNoise(seed + t * 7.5f, 0.31f) * 0.6f + Mathf.PerlinNoise(seed * 1.7f + t * 21f, 1.73f) * 0.4f;   // 0..1
            float k = 1f - flickerAmount + flickerAmount * 2f * n;
            lamp.intensity = baseIntensity * k;
            lamp.range = baseRange * (0.94f + 0.12f * n);
            current = Color.Lerp(new Color(1f, 0.46f, 0.12f), baseColor, Mathf.Clamp01(0.35f + n));      // redder dips, amber peaks
            lamp.color = current;
        }

        /// <summary>The lit fire nearest to a point, null when there is none. A campfire within reach wins over any torch.
        /// heard: only the ones that crackle.</summary>
        public static FireFlicker Nearest(Vector3 from, bool heard = false)
        {
            FireFlicker fixedFire = null, carried = null; float fd = float.MaxValue, cd = float.MaxValue;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] == null || !all[i].isActiveAndEnabled || (heard && all[i].silent)) continue;
                float d = (all[i].transform.position - from).sqrMagnitude;
                if (all[i].portable) { if (d < cd) { cd = d; carried = all[i]; } }
                else if (d < fd) { fd = d; fixedFire = all[i]; }
            }
            if (fixedFire != null && (fd <= FixedReach * FixedReach || fd <= cd)) return fixedFire;
            return carried != null ? carried : fixedFire;
        }

        /// <summary>Publishes the fire nearest to <paramref name="from"/> to every Wilds shader (black when there is none).</summary>
        public static void PushGlobals(Vector3 from)
        {
            var best = Nearest(from);
            if (best == null) { Shader.SetGlobalVector(FirePos, new Vector4(0, -1000, 0, 1)); Shader.SetGlobalColor(FireColor, Color.black); return; }
            var p = best.transform.position; float r = Mathf.Max(0.1f, best.lamp.range);
            Shader.SetGlobalVector(FirePos, new Vector4(p.x, p.y, p.z, 1f / (r * r)));
            // SetGlobalColor does no sRGB conversion (Material.SetColor does): without .linear the amber reached the shaders almost white
            var c = best.current.linear * (best.lamp.intensity * best.shaderGain);
            Shader.SetGlobalVector(FireColor, new Vector4(c.r, c.g, c.b, 1f));
        }
    }
}
