using System.Collections.Generic;
using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// The clock of the island: a 20-minute day/night cycle that drives ONE directional light (the sun by day, the moon by
    /// night), the trilight ambient, the exponential fog, the procedural sky (Wilds/GradientSky) and the sea reflection colour.
    /// The fog colour is the sky's horizon colour (and the sky below the horizon), so sea, far trees and sky never show a seam.
    /// Look per moment is a table of keyframes over the SUN ELEVATION, one table for the morning and one for the evening.
    /// </summary>
    public class TimeOfDay : MonoBehaviour
    {
        public Light sun;                       // the scene's directional light
        public Material skyMaterial;            // Wilds/GradientSky (copied at runtime: the asset is never modified)
        public Renderer[] water;                // sea and lake quads (Wilds/Water), their materials are copied at runtime
        [Range(0f, 1f)] public float time = 0.40f;
        public float dayLengthSeconds = 1200f;
        public bool running = true;

        [Header("Final look (WildsGrade.hlsl, inside every Wilds shader)")]
        public bool tonemap = true;                 // ACES filmic
        public float dayExposure = 1.0f, nightExposure = 2.0f;
        public float dayContrast = 1.2f, nightContrast = 1.05f;          // around mid grey, before ACES: deeper shadows, less milky
        public float daySaturation = 1.15f, nightSaturation = 1.0f;     // livelier greens and earth by day
        public float dayAmbient = 0.85f;                                 // sky fill in the shaded side by day (1 = as the table)
        public float heightFogBase = 2f, heightFogFalloff = 12f, heightFogMax = 0.45f;
        public float dayMist = 0.0030f, dawnMist = 0.0075f, duskMist = 0.0045f, nightMist = 0.0035f;
        public static bool GradeOff;                // PerfProbe: measure the cost of the final look
        public static LightShadows SunShadows = LightShadows.Hard;   // 1 hardware-filtered tap on the Adreno 610 (PerfProbe "soft" measures the 4-tap cost)

        public static readonly string[] MomentNames = { "Amanecer", "Día", "Atardecer", "Anochecer", "Noche" };
        // clock position of each quick-jump moment, in ascending order: dawn, humid forest day, sunset, dusk, deep night
        public static readonly float[] MomentTimes = { 0.2433f, 0.3643f, 0.7606f, 0.8078f, 0.95f };   // "Día": sun at 35 deg, long shadows on the trails

        // sun path: sin(elevation) = 0.72 * sin(2 pi (t - 0.25)) + 0.10  ->  sunrise at t = 0.228, noon peak 55 deg, sunset at 0.772
        const float SunriseTime = 0.2278f;
        const float Pivot = 0.10f, Amp = 0.72f;

        Material sky;
        readonly List<Material> seas = new List<Material>();

        // ---------- public API ----------

        public float SunElevationDeg => Mathf.Asin(SunSin(time)) * Mathf.Rad2Deg;

        /// <summary>The named moment the clock is currently in (index into MomentNames).</summary>
        public int Moment
        {
            get
            {
                float e = SunElevationDeg; bool dawn = time < 0.5f;
                if (e >= 18f) return 1;
                if (e >= -4f) return dawn ? 0 : 2;
                if (e >= -14f) return dawn ? 0 : 3;
                return 4;
            }
        }
        public string MomentName => MomentNames[Moment];

        /// <summary>Jumps to the next quick moment (Amanecer, Día, Atardecer, Anochecer, Noche, and round again); the clock keeps running from there.</summary>
        public void NextMoment()
        {
            float next = MomentTimes[0];
            for (int i = 0; i < MomentTimes.Length; i++) if (MomentTimes[i] > time + 0.004f) { next = MomentTimes[i]; break; }
            time = next;
            Apply();
        }

        public void SetMoment(int index) { time = MomentTimes[Mathf.Clamp(index, 0, MomentTimes.Length - 1)]; Apply(); }

        /// <summary>Edit-mode helper: bakes the look of a clock position into the scene and the shared materials.</summary>
        public void Preview(float t)
        {
            Init(false); time = t; Apply();
        }

        // ---------- lifecycle ----------

        void Awake() { Init(true); Apply(); }

        void Init(bool instantiate)
        {
            seas.Clear();
            sky = skyMaterial;
            if (instantiate && skyMaterial != null) { sky = new Material(skyMaterial) { name = skyMaterial.name + " (runtime)" }; }
            if (sky != null) RenderSettings.skybox = sky;
            if (water != null)
                foreach (var r in water)
                {
                    if (r == null) continue;
                    seas.Add(instantiate ? r.material : r.sharedMaterial);   // renderer.material clones the shared one
                }
        }

        void Update()
        {
            if (running && dayLengthSeconds > 1f) time = Mathf.Repeat(time + Time.deltaTime / dayLengthSeconds, 1f);
        }

        void LateUpdate()
        {
            Apply();
            var cam = Camera.main;
            FireFlicker.PushGlobals(cam != null ? cam.transform.position : transform.position);
        }

        // ---------- the sky ----------

        static float SunSin(float t) { return Mathf.Clamp(Mathf.Sin(2f * Mathf.PI * (t - 0.25f)) * Amp + Pivot, -1f, 1f); }

        public static Vector3 SunDirection(float t)
        {
            float sinE = SunSin(t), cosE = Mathf.Sqrt(1f - sinE * sinE);
            float az = (80f + 360f * (t - SunriseTime)) * Mathf.Deg2Rad;      // east at sunrise, south at noon, west at sunset
            return new Vector3(Mathf.Sin(az) * cosE, sinE, Mathf.Cos(az) * cosE);
        }

        struct Env
        {
            public Color sun, zenith, horizon, ambSky, ambEq, ambGnd, glow;
            public float sunInt, fogDensity;
            public static Env Lerp(Env a, Env b, float k)
            {
                return new Env
                {
                    sun = Color.Lerp(a.sun, b.sun, k), zenith = Color.Lerp(a.zenith, b.zenith, k), horizon = Color.Lerp(a.horizon, b.horizon, k),
                    ambSky = Color.Lerp(a.ambSky, b.ambSky, k), ambEq = Color.Lerp(a.ambEq, b.ambEq, k), ambGnd = Color.Lerp(a.ambGnd, b.ambGnd, k),
                    glow = Color.Lerp(a.glow, b.glow, k), sunInt = Mathf.Lerp(a.sunInt, b.sunInt, k), fogDensity = Mathf.Lerp(a.fogDensity, b.fogDensity, k)
                };
            }
        }

        static Env E(Color sun, float sunInt, Color zenith, Color horizon, Color ambSky, Color ambEq, Color ambGnd, float fog, Color glow)
        {
            return new Env { sun = sun, sunInt = sunInt, zenith = zenith, horizon = horizon, ambSky = ambSky, ambEq = ambEq, ambGnd = ambGnd, fogDensity = fog, glow = glow };
        }
        static Color C(float r, float g, float b, float a = 1f) { return new Color(r, g, b, a); }

        // keyframes over sun elevation (degrees): deep night, blue hour, just under the horizon, just above it, golden, day, high noon
        static readonly float[] Stops = { -20f, -8f, -3f, 3f, 10f, 25f, 55f };

        static readonly Env[] Dusk =
        {
            E(C(.10f,.10f,.20f), 0f,    C(.012f,.020f,.055f), C(.035f,.050f,.095f), C(.050f,.070f,.140f), C(.040f,.050f,.085f), C(.020f,.022f,.035f), 0.0034f, C(0,0,0,0)),
            E(C(.40f,.20f,.30f), 0f,    C(.050f,.080f,.220f), C(.420f,.300f,.400f), C(.130f,.150f,.300f), C(.120f,.120f,.220f), C(.050f,.050f,.090f), 0.0031f, C(.9f,.35f,.25f,.50f)),
            E(C(1.0f,.42f,.20f), .15f,  C(.120f,.160f,.360f), C(.780f,.360f,.300f), C(.240f,.240f,.400f), C(.350f,.220f,.220f), C(.140f,.100f,.100f), 0.0029f, C(1f,.38f,.12f,.90f)),
            E(C(1.0f,.50f,.20f), .85f,  C(.200f,.300f,.550f), C(.980f,.520f,.240f), C(.380f,.380f,.520f), C(.560f,.340f,.220f), C(.260f,.170f,.110f), 0.0026f, C(1f,.45f,.10f,1.0f)),
            E(C(1.0f,.74f,.46f), 1.15f, C(.270f,.450f,.720f), C(.880f,.720f,.580f), C(.480f,.490f,.530f), C(.520f,.450f,.370f), C(.300f,.250f,.180f), 0.0030f, C(1f,.60f,.30f,.50f)),
            E(C(1.0f,.87f,.70f), 1.38f, C(.300f,.520f,.800f), C(.700f,.775f,.800f), C(.540f,.570f,.560f), C(.480f,.480f,.420f), C(.320f,.290f,.230f), 0.0032f, C(0,0,0,0)),
            E(C(1.0f,.92f,.80f), 1.42f, C(.280f,.500f,.800f), C(.640f,.740f,.740f), C(.560f,.590f,.580f), C(.490f,.490f,.430f), C(.330f,.300f,.240f), 0.0034f, C(0,0,0,0)),   // humid forest noon: denser, greener haze
        };
        static readonly Env[] Dawn =
        {
            E(C(.10f,.10f,.20f), 0f,    C(.012f,.020f,.055f), C(.035f,.050f,.095f), C(.050f,.070f,.140f), C(.040f,.050f,.085f), C(.020f,.022f,.035f), 0.0034f, C(0,0,0,0)),
            E(C(.40f,.25f,.35f), 0f,    C(.060f,.090f,.240f), C(.360f,.360f,.550f), C(.140f,.160f,.300f), C(.120f,.120f,.220f), C(.050f,.050f,.090f), 0.0036f, C(.8f,.45f,.5f,.40f)),
            E(C(1.0f,.55f,.45f), .12f,  C(.160f,.200f,.420f), C(.900f,.520f,.560f), C(.260f,.260f,.420f), C(.400f,.280f,.300f), C(.150f,.120f,.120f), 0.0036f, C(1f,.55f,.50f,.90f)),
            E(C(1.0f,.74f,.48f), .80f,  C(.300f,.380f,.620f), C(.980f,.700f,.580f), C(.420f,.440f,.580f), C(.580f,.450f,.380f), C(.280f,.220f,.170f), 0.0034f, C(1f,.72f,.40f,1.0f)),
            E(C(1.0f,.84f,.62f), 1.15f, C(.280f,.480f,.760f), C(.860f,.800f,.720f), C(.490f,.520f,.560f), C(.510f,.480f,.410f), C(.300f,.270f,.200f), 0.0032f, C(1f,.80f,.50f,.40f)),
            E(C(1.0f,.87f,.70f), 1.38f, C(.300f,.520f,.800f), C(.700f,.775f,.800f), C(.540f,.570f,.560f), C(.480f,.480f,.420f), C(.320f,.290f,.230f), 0.0032f, C(0,0,0,0)),
            E(C(1.0f,.92f,.80f), 1.42f, C(.280f,.500f,.800f), C(.640f,.740f,.740f), C(.560f,.590f,.580f), C(.490f,.490f,.430f), C(.330f,.300f,.240f), 0.0034f, C(0,0,0,0)),
        };

        static Env Evaluate(float elevDeg, bool dawn)
        {
            var table = dawn ? Dawn : Dusk;
            if (elevDeg <= Stops[0]) return table[0];
            for (int i = 1; i < Stops.Length; i++)
                if (elevDeg <= Stops[i])
                {
                    float k = Mathf.InverseLerp(Stops[i - 1], Stops[i], elevDeg);
                    return Env.Lerp(table[i - 1], table[i], k * k * (3f - 2f * k));
                }
            return table[table.Length - 1];
        }

        static readonly Color MoonLight = new Color(0.55f, 0.66f, 1.0f);
        static readonly int AmbSkyId = Shader.PropertyToID("_WildsAmbSky"), AmbEqId = Shader.PropertyToID("_WildsAmbEq"), AmbGndId = Shader.PropertyToID("_WildsAmbGnd");
        static readonly int TonemapId = Shader.PropertyToID("_WildsTonemap"), HeightFogId = Shader.PropertyToID("_WildsHeightFog");

        /// <summary>The same azimuth, at least minDeg above the horizon.</summary>
        static Vector3 Raised(Vector3 dir, float minDeg)
        {
            float minSin = Mathf.Sin(minDeg * Mathf.Deg2Rad);
            if (dir.y >= minSin) return dir;
            var flat = new Vector3(dir.x, 0f, dir.z);
            flat = flat.sqrMagnitude < 1e-6f ? Vector3.forward : flat.normalized;
            return flat * Mathf.Sqrt(1f - minSin * minSin) + Vector3.up * minSin;
        }

        /// <summary>Turns the light only once it has moved more than 0.05 deg: the shadow map keeps the same texel grid in
        /// between, so the shadow edges on the ground do not crawl every frame as the sun moves.</summary>
        void SetLightRotation(Quaternion q)
        {
            if (Quaternion.Angle(sun.transform.rotation, q) > 0.05f) sun.transform.rotation = q;
        }

        public void Apply()
        {
            if (sun == null) return;
            float sinE = SunSin(time);
            float elev = Mathf.Asin(sinE) * Mathf.Rad2Deg;
            Vector3 sunDir = SunDirection(time), moonDir = -sunDir;
            var env = Evaluate(elev, time < 0.5f);

            // One directional light: the sun while it is up, then the moon. The light never comes from under the terrain or
            // along it (grazing light gave black, cut-off shadow bands on the trunks): the sun's LIGHT direction is held at
            // least 6 deg up (the sky keeps the true sun) and fades out as the sun sets; its shadows fade out between 9 and
            // 3 deg and are switched off once invisible (no shadow pass at night). The moon lights softly from high up
            // (50 deg, azimuth opposite the sun), without shadows.
            if (elev > -4f)
            {
                float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-4f, 2f, elev));
                sun.color = env.sun; sun.intensity = env.sunInt * fade;
                SetLightRotation(Quaternion.LookRotation(-Raised(sunDir, 6f)));
                float sh = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3f, 9f, elev));
                sun.shadowStrength = sh;
                var mode = sh > 0.02f ? SunShadows : LightShadows.None;
                if (sun.shadows != mode) sun.shadows = mode;
            }
            else
            {
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-3f, -12f, elev));
                sun.color = MoonLight; sun.intensity = 0.34f * k;
                SetLightRotation(Quaternion.LookRotation(-Raised(moonDir, 50f)));
                if (sun.shadows != LightShadows.None) sun.shadows = LightShadows.None;
            }

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = env.ambSky; RenderSettings.ambientEquatorColor = env.ambEq; RenderSettings.ambientGroundColor = env.ambGnd;
            // sky reflections on the ground and bark: weak (a forest floor under a canopy does not mirror the open sky; at
            // grazing angles it turned the shaded trails navy blue)
            RenderSettings.reflectionIntensity = 0.45f;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = env.horizon; RenderSettings.fogDensity = env.fogDensity;

            float night = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-2f, -14f, elev));
            if (sky != null)
            {
                sky.SetColor("_Zenith", SkyClouds.WarmZenith(env.zenith, elev)); sky.SetColor("_Horizon", env.horizon); sky.SetColor("_Ground", env.horizon);
                sky.SetVector("_SunDir", sunDir); sky.SetColor("_SunColor", Color.Lerp(env.sun, Color.white, 0.25f));
                sky.SetColor("_GlowColor", env.glow);
                sky.SetVector("_MoonDir", moonDir); sky.SetColor("_MoonColor", new Color(0.80f, 0.86f, 1.0f)); sky.SetFloat("_NightAmount", night);
            }
            // final look: ACES exposure (brighter at night so the moonlit forest is not crushed by the filmic toe) and the
            // height fog (morning mist in the valleys at dawn, lighter by day)
            float dayK = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-10f, 5f, elev));
            float lowSun = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(5f, 30f, elev));
            float mist = Mathf.Lerp(nightMist, Mathf.Lerp(dayMist, time < 0.5f ? dawnMist : duskMist, lowSun), dayK);
            Shader.SetGlobalVector(TonemapId, new Vector4(Mathf.Lerp(nightExposure, dayExposure, dayK), tonemap && !GradeOff ? 1f : 0f,
                                                          Mathf.Lerp(nightContrast, dayContrast, dayK), Mathf.Lerp(nightSaturation, daySaturation, dayK)));
            // the trilight ambient for the hand-written shaders (WildsAmbient): same colours as RenderSettings, in linear space
            // (a little less fill by day: the shaded side of trunks and the ground under the canopy stay rich, not grey)
            float amb = Mathf.Lerp(1f, dayAmbient, dayK);
            Shader.SetGlobalColor(AmbSkyId, env.ambSky.linear * amb); Shader.SetGlobalColor(AmbEqId, env.ambEq.linear * amb); Shader.SetGlobalColor(AmbGndId, env.ambGnd.linear * amb);
            Shader.SetGlobalVector(HeightFogId, new Vector4(mist, heightFogBase, heightFogFalloff, GradeOff ? 0f : heightFogMax));

            var refl = Color.Lerp(env.horizon, env.zenith, 0.35f);
            foreach (var m in seas) if (m != null) m.SetColor("_SkyColor", refl);
        }
    }
}
