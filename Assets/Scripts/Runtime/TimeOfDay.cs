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
        public bool tonemap = true;                 // ACES filmic; exposure, contrast, saturation, fill and mist per moment: the Look tables below
        public float heightFogBase = 2f, heightFogFalloff = 12f, heightFogMax = 0.45f;
        public static bool AtmosphereOff, MistOff;  // PerfProbe "atmos0", "mist0": the light and the mist as they were before 2026-12-31
        public static bool GradeOff;                // PerfProbe: measure the cost of the final look
        public static LightShadows SunShadows = LightShadows.Hard;   // 1 hardware-filtered tap on the Adreno 610 (PerfProbe "soft" measures the 4-tap cost)

        public static readonly string[] MomentNames = { "Amanecer", "Día", "Atardecer", "Anochecer", "Noche" };
        // clock position of each quick-jump moment, in ascending order: dawn, humid forest day, sunset, dusk, deep night
        public static readonly float[] MomentTimes = { 0.2433f, 0.3643f, 0.7606f, 0.8078f, 0.95f };   // "Día": sun at 35 deg, long shadows on the trails

        // sun path: sin(elevation) = 0.72 * sin(2 pi (t - 0.25)) + 0.10  ->  sunrise at t = 0.228, noon peak 55 deg, sunset at 0.772
        const float SunriseTime = 0.2278f;
        const float Pivot = 0.10f, Amp = 0.72f;
        // turns the whole sun path so the day-time sun comes from the south: side light on an east-west valley
        const float SunAzimuthOffset = 50f;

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

        ForestMist place;                       // under the trees or on a hill: null in edit mode (Preview)

        void Awake() { place = gameObject.AddComponent<ForestMist>(); Init(true); Apply(); }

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
            float az = (80f + SunAzimuthOffset + 360f * (t - SunriseTime)) * Mathf.Deg2Rad;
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
            E(C(.10f,.10f,.20f), 0f,    C(.010f,.015f,.032f), C(.022f,.029f,.048f), C(.046f,.054f,.076f), C(.029f,.034f,.048f), C(.014f,.015f,.021f), 0.0025f, C(0,0,0,0)),
            E(C(.40f,.20f,.30f), 0f,    C(.050f,.080f,.220f), C(.420f,.300f,.400f), C(.175f,.185f,.280f), C(.120f,.120f,.220f), C(.050f,.050f,.090f), 0.0028f, C(.9f,.35f,.25f,.50f)),
            E(C(1.0f,.50f,.28f), .15f,  C(.120f,.160f,.360f), C(.720f,.500f,.470f), C(.380f,.370f,.470f), C(.420f,.340f,.340f), C(.200f,.160f,.150f), 0.0025f, C(1f,.38f,.12f,.90f)),
            E(C(1.0f,.64f,.37f), 1.05f, C(.200f,.300f,.550f), C(.900f,.620f,.460f), C(.520f,.510f,.580f), C(.580f,.470f,.390f), C(.320f,.240f,.180f), 0.0022f, C(1f,.45f,.10f,1.0f)),
            E(C(1.0f,.74f,.46f), 1.15f, C(.270f,.450f,.720f), C(.880f,.720f,.580f), C(.480f,.490f,.530f), C(.520f,.450f,.370f), C(.300f,.250f,.180f), 0.0022f, C(1f,.60f,.30f,.50f)),
            E(C(1.0f,.87f,.70f), 1.55f, C(.300f,.520f,.800f), C(.640f,.715f,.785f), C(.680f,.695f,.730f), C(.640f,.625f,.590f), C(.390f,.330f,.240f), 0.0020f, C(0,0,0,0)),
            E(C(1.0f,.92f,.80f), 1.60f, C(.280f,.500f,.800f), C(.640f,.715f,.785f), C(.700f,.710f,.740f), C(.650f,.635f,.600f), C(.400f,.340f,.250f), 0.0020f, C(0,0,0,0)),   // clear mountain noon: thin air, near-neutral fill (a bluer one turned the shaded rock walls blue)
        };
        static readonly Env[] Dawn =
        {
            E(C(.10f,.10f,.20f), 0f,    C(.010f,.015f,.032f), C(.022f,.029f,.048f), C(.046f,.054f,.076f), C(.029f,.034f,.048f), C(.014f,.015f,.021f), 0.0025f, C(0,0,0,0)),
            E(C(.40f,.25f,.35f), 0f,    C(.060f,.090f,.240f), C(.360f,.360f,.550f), C(.175f,.190f,.285f), C(.120f,.120f,.220f), C(.050f,.050f,.090f), 0.0028f, C(.8f,.45f,.5f,.40f)),
            E(C(1.0f,.55f,.45f), .12f,  C(.160f,.200f,.420f), C(.850f,.580f,.580f), C(.380f,.380f,.480f), C(.430f,.350f,.360f), C(.200f,.160f,.150f), 0.0028f, C(1f,.55f,.50f,.90f)),
            E(C(1.0f,.74f,.48f), 1.0f,  C(.300f,.380f,.620f), C(.900f,.720f,.660f), C(.480f,.490f,.620f), C(.580f,.480f,.430f), C(.300f,.240f,.190f), 0.0026f, C(1f,.72f,.40f,1.0f)),
            E(C(1.0f,.84f,.62f), 1.15f, C(.280f,.480f,.760f), C(.860f,.800f,.720f), C(.490f,.520f,.560f), C(.510f,.480f,.410f), C(.300f,.270f,.200f), 0.0024f, C(1f,.80f,.50f,.40f)),
            E(C(1.0f,.87f,.70f), 1.55f, C(.300f,.520f,.800f), C(.640f,.715f,.785f), C(.680f,.695f,.730f), C(.640f,.625f,.590f), C(.390f,.330f,.240f), 0.0020f, C(0,0,0,0)),
            E(C(1.0f,.92f,.80f), 1.60f, C(.280f,.500f,.800f), C(.640f,.715f,.785f), C(.700f,.710f,.740f), C(.650f,.635f,.600f), C(.400f,.340f,.250f), 0.0020f, C(0,0,0,0)),
        };

        /// <summary>The grade of a moment: exposure and contrast (around mid grey) before ACES, saturation, sky fill of the shaded
        /// side (multiplies the ambient of the Wilds shaders) and density of the low mist.</summary>
        struct Look
        {
            public float exposure, contrast, saturation, fill, mist;
            public Look(float exposure, float contrast, float saturation, float fill, float mist)
            {
                this.exposure = exposure; this.contrast = contrast; this.saturation = saturation; this.fill = fill; this.mist = mist;
            }
            public static Look Lerp(Look a, Look b, float k)
            {
                return new Look(Mathf.Lerp(a.exposure, b.exposure, k), Mathf.Lerp(a.contrast, b.contrast, k), Mathf.Lerp(a.saturation, b.saturation, k),
                                Mathf.Lerp(a.fill, b.fill, k), Mathf.Lerp(a.mist, b.mist, k));
            }
        }

        // same stops as the colours. A low sun barely lights flat ground, so twilight opens the exposure and the fill and lowers
        // the contrast; with the day's grade the foreground went black. Deep night is really dark (as in The Forest): the
        // moon barely gives shape and a campfire is the only real light. Its saturation stays high because the grade also
        // covers what the fire lights (at 0.60 the fire turned white): the colours of the night above are already pale.
        static readonly Look[] DuskLook =
        {
            new Look(1.60f, 1.05f, 0.82f, 1.35f, 0.0030f),
            new Look(1.60f, 1.07f, 0.80f, 1.05f, 0.0030f),
            new Look(1.75f, 1.07f, 1.00f, 1.25f, 0.0028f),
            new Look(1.25f, 1.10f, 1.02f, 1.05f, 0.0025f),
            new Look(1.08f, 1.16f, 1.05f, 0.90f, 0.0022f),
            new Look(1.00f, 1.22f, 1.05f, 0.70f, 0.0015f),
            new Look(1.00f, 1.22f, 1.05f, 0.70f, 0.0015f),
        };
        static readonly Look[] DawnLook =
        {
            new Look(1.60f, 1.05f, 0.82f, 1.35f, 0.0030f),
            new Look(1.60f, 1.07f, 0.80f, 1.05f, 0.0038f),
            new Look(1.70f, 1.07f, 1.00f, 1.25f, 0.0050f),
            new Look(1.20f, 1.10f, 1.02f, 1.00f, 0.0055f),
            new Look(1.08f, 1.16f, 1.05f, 0.90f, 0.0038f),
            new Look(1.00f, 1.22f, 1.05f, 0.70f, 0.0015f),
            new Look(1.00f, 1.22f, 1.05f, 0.70f, 0.0015f),
        };

        static void Evaluate(float elevDeg, bool dawn, out Env env, out Look look)
        {
            var colours = dawn ? Dawn : Dusk; var looks = dawn ? DawnLook : DuskLook;
            int i = 1;
            while (i < Stops.Length - 1 && elevDeg > Stops[i]) i++;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Stops[i - 1], Stops[i], elevDeg));
            env = Env.Lerp(colours[i - 1], colours[i], k);
            look = Look.Lerp(looks[i - 1], looks[i], k);
        }

        // ---------- the atmosphere of The Forest ----------
        // Measured on its official Steam screenshots (daylight): mean luminance 57-94 of 255 and saturation 0.19-0.36, against
        // 108-119 and 0.53-0.57 here. So by day: less exposure and saturation, a cool blue-green fill in the shade against a warm
        // sun (contrast of colour, not only of brightness), pale teal mist between the trunks and a milky sky seen from under
        // the trees. Nothing here costs GPU time: only the numbers of the same shaders change.
        static readonly Color ShadeSky = new Color(0.54f, 0.61f, 0.70f), ShadeEq = new Color(0.46f, 0.51f, 0.54f), ShadeGnd = new Color(0.23f, 0.24f, 0.22f);
        static readonly Color DayMist = new Color(0.66f, 0.76f, 0.77f);

        static void Atmosphere(ref Env env, ref Look look, float elev, float forest)
        {
            float day = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 20f, elev));     // dawn and dusk keep most of their own colours, the night all of them
            if (day <= 0f) return;
            env.ambSky = Color.Lerp(env.ambSky, ShadeSky, day); env.ambEq = Color.Lerp(env.ambEq, ShadeEq, day); env.ambGnd = Color.Lerp(env.ambGnd, ShadeGnd, day);
            env.horizon = Color.Lerp(env.horizon, DayMist, 0.5f * day);
            env.sunInt *= Mathf.Lerp(1f, 1.08f, day);
            look.exposure *= Mathf.Lerp(1f, 0.80f - 0.02f * forest, day);
            look.saturation *= Mathf.Lerp(1f, 0.74f - 0.04f * forest, day);
            look.fill *= Mathf.Lerp(1f, 0.94f + 0.06f * forest, day);
        }

        // the mist (WildsHeightFog): density per metre, falloff in height and thickest amount, in the open valley / under the
        // trees / on a hill. Under the trees it closes to about half at 80 m and hides the end of the forest; on a hill it
        // stays down in the valley and the distance fog thins too, so the trees at 450 m can be seen.
        const float ForestDensity = 0.0090f, ForestFalloff = 38f, ForestMax = 0.88f, HillDistanceFog = 0.60f;

        static readonly Color MoonLight = new Color(0.60f, 0.67f, 0.89f);     // pale: the night's cold grey comes from its lights, not from the grade
        const float MoonIntensity = 0.21f;
        static readonly int AmbSkyId = Shader.PropertyToID("_WildsAmbSky"), AmbEqId = Shader.PropertyToID("_WildsAmbEq"), AmbGndId = Shader.PropertyToID("_WildsAmbGnd");
        static readonly int TonemapId = Shader.PropertyToID("_WildsTonemap"), HeightFogId = Shader.PropertyToID("_WildsHeightFog"), MoonId = Shader.PropertyToID("_WildsMoon"), MistId = Shader.PropertyToID("_WildsMist");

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
            Evaluate(elev, time < 0.5f, out Env env, out Look look);
            float forest = place != null && !MistOff ? place.Forest : 0f, high = place != null && !MistOff ? place.High : 0f;
            if (!AtmosphereOff) Atmosphere(ref env, ref look, elev, forest);

            // One directional light: the sun while it is up, then the moon. The light never comes from under the terrain or
            // along it (grazing light gave black, cut-off shadow bands on the trunks): the sun's LIGHT direction is held at
            // least 12 deg up (the sky keeps the true sun) and fades out as the sun sets; its shadows are lighter at sunrise and
            // sunset (60 %), go with the light and are switched off once invisible (no shadow pass at night). The moon lights softly from high up
            // (50 deg, azimuth opposite the sun), without shadows.
            if (elev > -4f)
            {
                float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-4f, 2f, elev));
                sun.color = env.sun; sun.intensity = env.sunInt * fade;
                Shader.SetGlobalFloat(MoonId, 0f);
                SetLightRotation(Quaternion.LookRotation(-Raised(sunDir, 12f)));
                float sh = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-3f, 2f, elev)) * Mathf.Lerp(0.6f, 1f, Mathf.InverseLerp(4f, 14f, elev));
                sun.shadowStrength = sh;
                var mode = sh > 0.02f ? SunShadows : LightShadows.None;
                if (sun.shadows != mode) sun.shadows = mode;
            }
            else
            {
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-3f, -12f, elev));
                Shader.SetGlobalFloat(MoonId, 1f);      // leaves stop letting the light through (Wilds/Vegetation)
                sun.color = MoonLight; sun.intensity = MoonIntensity * k;
                SetLightRotation(Quaternion.LookRotation(-Raised(moonDir, 50f)));
                if (sun.shadows != LightShadows.None) sun.shadows = LightShadows.None;
            }

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = env.ambSky; RenderSettings.ambientEquatorColor = env.ambEq; RenderSettings.ambientGroundColor = env.ambGnd;
            // sky reflections on the ground and bark: weak (a forest floor under a canopy does not mirror the open sky; at
            // grazing angles it turned the shaded trails navy blue)
            RenderSettings.reflectionIntensity = AtmosphereOff ? 0.45f : 0.28f;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = env.horizon; RenderSettings.fogDensity = env.fogDensity * Mathf.Lerp(1f, HillDistanceFog, high);

            float night = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-2f, -14f, elev));
            if (sky != null)
            {
                sky.SetColor("_Zenith", SkyClouds.WarmZenith(env.zenith, elev)); sky.SetColor("_Horizon", env.horizon); sky.SetColor("_Ground", env.horizon);
                sky.SetVector("_SunDir", sunDir); sky.SetColor("_SunColor", Color.Lerp(env.sun, Color.white, 0.25f));
                sky.SetColor("_GlowColor", env.glow);
                sky.SetVector("_MoonDir", moonDir); sky.SetColor("_MoonColor", new Color(0.80f, 0.86f, 1.0f)); sky.SetFloat("_NightAmount", night);
            }
            // final look of the moment (Look tables): ACES exposure, contrast and saturation, and the low mist in the valleys
            Shader.SetGlobalVector(TonemapId, new Vector4(look.exposure, tonemap && !GradeOff ? 1f : 0f, look.contrast, look.saturation));
            // the trilight ambient for the hand-written shaders (WildsAmbient): same colours as RenderSettings, in linear space
            // (less fill by day: the shaded side of trunks and the ground under the canopy stay rich, not grey)
            float amb = look.fill;
            Shader.SetGlobalColor(AmbSkyId, env.ambSky.linear * amb); Shader.SetGlobalColor(AmbEqId, env.ambEq.linear * amb); Shader.SetGlobalColor(AmbGndId, env.ambGnd.linear * amb);
            float mist = Mathf.Lerp(look.mist * Mathf.Lerp(1f, 0.6f, high), Mathf.Max(ForestDensity, look.mist * 1.5f), forest);
            float mistBase = place != null ? Mathf.Lerp(heightFogBase, place.GroundY, forest) : heightFogBase;
            Shader.SetGlobalVector(HeightFogId, new Vector4(mist, mistBase, Mathf.Lerp(heightFogFalloff, ForestFalloff, forest), GradeOff ? 0f : Mathf.Lerp(heightFogMax, ForestMax, forest)));
            // white-blue by day; at dawn, dusk and night the colour of the horizon, so the dark night stays dark
            float dayMist = AtmosphereOff ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 20f, elev));
            Shader.SetGlobalColor(MistId, Color.Lerp(env.horizon, DayMist, dayMist).linear);

            var refl = Color.Lerp(env.horizon, env.zenith, 0.35f);
            foreach (var m in seas) if (m != null) m.SetColor("_SkyColor", refl);
        }
    }
}
