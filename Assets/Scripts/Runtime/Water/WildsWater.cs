using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Wilds
{
    /// <summary>
    /// The water of the scene (on the "Sea" object):
    ///  - hands the current sky (zenith, twilight band, sun) to the water shaders, which reflects it. It reads them
    ///    from the sky material that TimeOfDay animates, so sunrise and sunset reach the water with no extra wiring;
    ///  - while the game camera is below a water surface (the sea or one of the lakes) it turns the fog into a dense blue-green
    ///    one, hides the sky behind it and enqueues UnderwaterPass (light blur, sway, tint).
    /// Runs after TimeOfDay, which rewrites the fog every LateUpdate: surfacing restores the normal fog by itself.
    /// The colour, waves and foam of the surface are in the materials (Assets/Art/Water).
    /// </summary>
    [ExecuteAlways, DefaultExecutionOrder(10000)]
    public class WildsWater : MonoBehaviour
    {
        [Header("Superficies")]
        [Tooltip("Altura del mar (m).")]
        public float seaLevel = 0f;
        [Tooltip("Lagos: mallas planas con el material de agua. Su altura se lee de la malla.")]
        public MeshFilter[] lakes = new MeshFilter[0];

        [Header("Bajo el agua")]
        [Tooltip("Color de la niebla submarina a pleno día (de noche se oscurece sola).")]
        public Color fogColor = new Color(0.07f, 0.40f, 0.44f);
        [Tooltip("Densidad: 0.06 = se ve a ~30 m, 0.12 = ~15 m, 0.2 = ~9 m.")]
        [Range(0.02f, 0.3f)] public float fogDensity = 0.12f;
        [Tooltip("Cuánto se oscurece el agua por cada metro de profundidad de la cámara.")]
        [Range(0f, 0.3f)] public float darkenPerMetre = 0.06f;
        [Tooltip("Desenfoque de la imagen (0 = casi nítido).")]
        [Range(0f, 4f)] public float blur = 1.4f;
        [Tooltip("Ondulación de la imagen, como refracción.")]
        [Range(0f, 0.01f)] public float sway = 0.0022f;
        public Color tint = new Color(0.45f, 0.95f, 0.92f);
        [Range(0f, 1f)] public float tintAmount = 0.5f;
        [Range(0f, 1f)] public float vignette = 0.35f;
        [SerializeField] Shader screenShader;                     // Hidden/Wilds/Underwater Screen (referenced so it ships in the build)

        /// <summary>True while the game camera is below a water surface.</summary>
        public bool Submerged { get; private set; }

        static readonly int ZenithId = Shader.PropertyToID("_WildsSkyZenith"), GlowId = Shader.PropertyToID("_WildsSkyGlow"),
            SunId = Shader.PropertyToID("_WildsSkySun"), UnderId = Shader.PropertyToID("_WildsUnderwater"), HeightFogId = Shader.PropertyToID("_WildsHeightFog"),
            MatZenith = Shader.PropertyToID("_Zenith"), MatGlow = Shader.PropertyToID("_GlowColor"), MatSun = Shader.PropertyToID("_SunDir"),
            MatSharp = Shader.PropertyToID("_HorizonSharp"), TintId = Shader.PropertyToID("_UwTint"), ParamsId = Shader.PropertyToID("_UwParams"), TonemapId = Shader.PropertyToID("_WildsTonemap");

        static readonly int WaterLightId = Shader.PropertyToID("_WildsWaterLight"), MatMoon = Shader.PropertyToID("_MoonDir");

        struct Lake { public Bounds bounds; public Vector2[] xz; public int[] tris; public float level; }
        Lake[] lakeData;
        Camera cam;
        CameraClearFlags savedClear; Color savedBackground;
        Material screen; UnderwaterPass pass;
        float fade;

        void OnEnable()
        {
            if (!Application.isPlaying) return;
            BuildLakes();
            RenderPipelineManager.beginCameraRendering += BeginCamera;
        }

        void OnDisable()
        {
            if (!Application.isPlaying) return;
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            SetSubmerged(false);
            if (screen != null) Destroy(screen);
            screen = null; pass = null;
        }

        void BuildLakes()
        {
            lakeData = new Lake[lakes.Length];
            for (int i = 0; i < lakes.Length; i++)
            {
                var mesh = lakes[i] != null ? lakes[i].sharedMesh : null;
                if (mesh == null || !mesh.isReadable) continue;
                var v = mesh.vertices; var xz = new Vector2[v.Length]; var b = new Bounds();
                for (int k = 0; k < v.Length; k++)
                {
                    var w = lakes[i].transform.TransformPoint(v[k]);
                    xz[k] = new Vector2(w.x, w.z);
                    if (k == 0) b = new Bounds(w, Vector3.zero); else b.Encapsulate(w);
                }
                lakeData[i] = new Lake { bounds = b, xz = xz, tris = mesh.triangles, level = b.max.y };
            }
        }

        /// <summary>Height of the water surface above or below this point; -infinity where there is no water.</summary>
        public float LevelAt(Vector3 p)
        {
            if (lakeData != null)
                foreach (var l in lakeData)
                {
                    if (l.xz == null || p.y > l.level + 1f || p.x < l.bounds.min.x || p.x > l.bounds.max.x || p.z < l.bounds.min.z || p.z > l.bounds.max.z) continue;
                    if (Inside(l, new Vector2(p.x, p.z))) return l.level;
                }
            var t = WildsTerrain.At(p);
            if (t != null && t.SampleHeight(p) + t.transform.position.y > seaLevel) return float.NegativeInfinity;
            return seaLevel;
        }

        static bool Inside(in Lake l, Vector2 p)
        {
            for (int i = 0; i < l.tris.Length; i += 3)
            {
                Vector2 a = l.xz[l.tris[i]], b = l.xz[l.tris[i + 1]], c = l.xz[l.tris[i + 2]];
                float d1 = Cross(b - a, p - a), d2 = Cross(c - b, p - b), d3 = Cross(a - c, p - c);
                if ((d1 >= 0f && d2 >= 0f && d3 >= 0f) || (d1 <= 0f && d2 <= 0f && d3 <= 0f)) return true;
            }
            return false;
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        void LateUpdate()
        {
            PushSky();
            if (!Application.isPlaying) return;

            var main = Camera.main;
            if (main != cam) { SetSubmerged(false); cam = main; }
            if (cam == null) return;
            Vector3 p = cam.transform.position;
            float level = p.y < seaLevel || lakes.Length > 0 ? LevelAt(p) : float.NegativeInfinity;
            SetSubmerged(p.y < level);
            if (!Submerged) return;

            fade = Mathf.MoveTowards(fade, 1f, Time.unscaledDeltaTime / 0.35f);
            // the water is lit by what comes in from above: the day's ambient and sun, less with every metre
            float lum = Mathf.Clamp01(RenderSettings.ambientSkyColor.grayscale * 1.5f + (RenderSettings.sun != null ? RenderSettings.sun.intensity * 0.15f : 0f));
            Color fog = fogColor * (Mathf.Max(lum, 0.06f) * Mathf.Exp(-darkenPerMetre * (level - p.y))); fog.a = 1f;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = fog; RenderSettings.fogDensity = fogDensity;
            Shader.SetGlobalVector(HeightFogId, Vector4.zero);            // the valley mist stays above the water
            cam.backgroundColor = Graded(fog);
        }

        /// <summary>WildsTonemap (WildsGrade.hlsl) for the camera background, which no shader grades: same colour as the fogged ground.</summary>
        static Color Graded(Color c)
        {
            Vector4 g = Shader.GetGlobalVector(TonemapId);
            if (g.y < 0.5f) return c;
            c = c.linear;
            float l = 0f; var x = new Vector3();
            for (int i = 0; i < 3; i++)
            {
                x[i] = 0.18f * Mathf.Pow(Mathf.Max(c[i] * g.x / 0.18f, 1e-4f), g.z > 0f ? g.z : 1f);
                l += x[i] * (i == 0 ? 0.2126f : i == 1 ? 0.7152f : 0.0722f);
            }
            var o = new Color(0f, 0f, 0f, 1f);
            for (int i = 0; i < 3; i++)
            {
                float v = Mathf.Max(Mathf.LerpUnclamped(l, x[i], g.w > 0f ? g.w : 1f), 0f);
                o[i] = Mathf.Clamp01(v * (2.51f * v + 0.03f) / (v * (2.43f * v + 0.59f) + 0.14f));
            }
            return o.gamma;
        }

        void PushSky()
        {
            var sky = RenderSettings.skybox;
            if (sky == null || !sky.HasColor(MatZenith)) return;
            Shader.SetGlobalColor(ZenithId, sky.GetColor(MatZenith).linear);
            Color g = sky.GetColor(MatGlow); float amount = g.a; g = g.linear; g.a = amount;
            Shader.SetGlobalColor(GlowId, g);
            Vector4 s = sky.GetVector(MatSun); s.w = 1f / Mathf.Max(0.1f, sky.GetFloat(MatSharp));
            Shader.SetGlobalVector(SunId, s);
            // TimeOfDay raises the directional light for terrain shadows. Track the actual sky disc instead.
            Vector4 disc = s.y < 0f && sky.HasVector(MatMoon) ? sky.GetVector(MatMoon) : s;
            disc.w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.19f, 0.32f, s.y));
            Shader.SetGlobalVector(WaterLightId, disc);
        }

        void SetSubmerged(bool on)
        {
            if (on == Submerged) return;
            Submerged = on; fade = 0f;
            Shader.SetGlobalFloat(UnderId, on ? 1f : 0f);
            if (cam == null) return;
            // the sky is not fogged: below the surface the background is the colour of the water
            if (on) { savedClear = cam.clearFlags; savedBackground = cam.backgroundColor; cam.clearFlags = CameraClearFlags.SolidColor; }
            else { cam.clearFlags = savedClear; cam.backgroundColor = savedBackground; }
        }

        void BeginCamera(ScriptableRenderContext ctx, Camera c)
        {
            if (!Submerged || c != cam) return;
            if (pass == null)
            {
                if (screenShader == null) return;
                screen = CoreUtils.CreateEngineMaterial(screenShader);
                pass = new UnderwaterPass(screen);
            }
            Color tl = tint.linear; tl.a = tintAmount;
            screen.SetVector(TintId, tl);
            screen.SetVector(ParamsId, new Vector4(blur, sway, vignette, fade));
            c.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
        }
    }
}
