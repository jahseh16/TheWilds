using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// The clouds of the sky dome (WildsClouds.hlsl, drawn by Wilds/GradientSky). Lives next to TimeOfDay and follows its clock:
    ///  - moves the layers. The drift is accumulated here and wrapped to one repeat of the map, so it never loses precision on
    ///    mobile and changing the speed does not make the clouds jump;
    ///  - blends amount and colours between day, sunrise, sunset and night with the height of the sun.
    /// Everything goes out as global shader values: no material is modified, and the sliders work live, in and out of Play.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(50)]           // after TimeOfDay
    public class SkyClouds : MonoBehaviour
    {
        [SerializeField] TimeOfDay clock;
        [SerializeField] Texture2D cloudMap;

        [Header("Movimiento")]
        [Tooltip("Velocidad de las nubes. 1 = brisa visible, 3 = tormenta, 0 = quietas.")]
        [Range(0f, 6f)] public float speed = 1.5f;
        [Tooltip("Hacia dónde van, en grados (0 = norte, 90 = este).")]
        [Range(0f, 360f)] public float windDirection = 65f;
        [Tooltip("Cuánto cambian de forma mientras avanzan (se juntan y se deshacen).")]
        [Range(0f, 3f)] public float evolution = 1f;

        [Header("Densidad (0 = despejado, 1 = cubierto)")]
        [Range(0f, 1f)] public float dayDensity = 0.42f;
        [Range(0f, 1f)] public float sunsetDensity = 0.66f;
        [Range(0f, 1f)] public float nightDensity = 0.40f;
        [Tooltip("Cuánto sube y baja sola la densidad con el tiempo.")]
        [Range(0f, 0.4f)] public float densityDrift = 0.08f;

        [Header("Forma")]
        [Tooltip("Tamaño de las nubes. Más alto = más grandes.")]
        [Range(0.5f, 3f)] public float size = 1.25f;
        [Tooltip("Bordes: bajo = recortados, alto = vaporosos.")]
        [Range(0.05f, 0.6f)] public float softness = 0.27f;
        [Tooltip("Grumos pequeños en los bordes.")]
        [Range(0f, 0.6f)] public float detail = 0.26f;
        [Range(0f, 1f)] public float opacity = 0.96f;
        [Tooltip("Velos finos y altos detrás de las nubes.")]
        [Range(0f, 1f)] public float highWisps = 0.35f;
        [Tooltip("Oscuridad del lado contrario al sol.")]
        [Range(0f, 1f)] public float selfShadow = 0.75f;

        [Header("Colores del día")]
        public Color dayLight = new Color(0.98f, 0.97f, 0.95f);
        public Color dayShade = new Color(0.56f, 0.63f, 0.72f);

        [Header("Colores del atardecer")]
        [Tooltip("Lado iluminado de las nubes.")]
        public Color sunsetLight = new Color(0.72f, 0.565f, 0.45f);
        [Tooltip("Centro oscuro de las nubes.")]
        public Color sunsetShade = new Color(0.365f, 0.335f, 0.335f);
        [Tooltip("Luz dorada que atraviesa los bordes cerca del sol.")]
        public Color sunsetGlow = new Color(1.0f, 0.80f, 0.50f);
        [Range(0f, 4f)] public float sunsetGlowStrength = 1.6f;
        [Tooltip("Color cálido que toma el cielo detrás de las nubes.")]
        public Color sunsetSky = new Color(0.43f, 0.41f, 0.385f);
        [Range(0f, 1f)] public float sunsetSkyAmount = 0.9f;
        [Tooltip("Bruma dorada sobre el horizonte, del lado del sol.")]
        public Color sunsetHaze = new Color(0.70f, 0.52f, 0.42f);
        [Range(0f, 1f)] public float sunsetHazeAmount = 1f;

        [Header("Colores del amanecer")]
        public Color dawnLight = new Color(0.97f, 0.74f, 0.64f);
        public Color dawnShade = new Color(0.45f, 0.43f, 0.52f);
        public Color dawnGlow = new Color(1.0f, 0.76f, 0.58f);

        [Header("Colores de la noche")]
        public Color nightLight = new Color(0.12f, 0.135f, 0.18f);
        public Color nightShade = new Color(0.032f, 0.038f, 0.058f);

        /// <summary>PerfProbe: measure the cost of the clouds.</summary>
        public static bool Off;
        static SkyClouds active;

        Vector2 driftA, driftDetail, driftBanks;
        double lastTime;

        static readonly int MapId = Shader.PropertyToID("_WildsCloudMap"), WindAId = Shader.PropertyToID("_WildsCloudWindA"), WindBId = Shader.PropertyToID("_WildsCloudWindB"),
            ShapeId = Shader.PropertyToID("_WildsCloudShape"), SunId = Shader.PropertyToID("_WildsCloudSun"), LightId = Shader.PropertyToID("_WildsCloudLight"),
            ShadeId = Shader.PropertyToID("_WildsCloudShade"), GlowId = Shader.PropertyToID("_WildsCloudGlow"), HazeId = Shader.PropertyToID("_WildsCloudHaze");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Off = false; active = null; }

        void OnEnable() { active = this; lastTime = Time.realtimeSinceStartupAsDouble; Push(); }

        void OnDisable()
        {
            if (active == this) active = null;
            Shader.SetGlobalColor(LightId, Color.clear);          // opacity 0: the shader skips the clouds
            Shader.SetGlobalColor(HazeId, Color.clear);
        }

        void LateUpdate()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            float dt = Application.isPlaying ? Time.deltaTime : Mathf.Min((float)(now - lastTime), 0.1f);
            lastTime = now;
            Drift(dt);
            Push();
        }

        void Drift(float dt)
        {
            float a = windDirection * Mathf.Deg2Rad;
            var along = new Vector2(Mathf.Sin(a), Mathf.Cos(a)); var across = new Vector2(along.y, -along.x);
            float step = speed * dt * 0.0060f;
            // the clouds move with the wind when the map moves against it; each layer is turned by the same angle as in the shader
            driftA = Wrap(driftA - along * step);
            Vector2 d = along * (1f + 0.35f * evolution) + across * (0.22f * evolution);
            driftDetail = Wrap(driftDetail - new Vector2(d.x * 1.57f + d.y * 1.21f, d.y * 1.57f - d.x * 1.21f) * step);
            Vector2 b = along * (1f - 0.55f * evolution) - across * (0.30f * evolution);
            driftBanks = Wrap(driftBanks - new Vector2(b.x * 0.47f - b.y * 0.31f, b.x * 0.31f + b.y * 0.47f) * step);
        }

        static Vector2 Wrap(Vector2 v) { return new Vector2(Mathf.Repeat(v.x, 1f), Mathf.Repeat(v.y, 1f)); }

        /// <summary>How much of the sunset (or sunrise) palette is on for a sun elevation: 1 from -3 to 9 degrees.</summary>
        static float Twilight(float elev)
        {
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-11f, -3f, elev)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(9f, 24f, elev)));
        }

        /// <summary>TimeOfDay asks for the zenith colour here, so the sky behind the clouds (and its reflection in the water) turns warm at sunset.</summary>
        public static Color WarmZenith(Color zenith, float elev)
        {
            var c = active;
            if (c == null || c.clock == null || c.clock.time < 0.5f) return zenith;
            return Color.Lerp(zenith, c.sunsetSky, Twilight(elev) * c.sunsetSkyAmount * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-9f, 0f, elev)));
        }

        void Push()
        {
            if (clock == null || cloudMap == null) { Shader.SetGlobalColor(LightId, Color.clear); return; }
            float elev = clock.SunElevationDeg; bool dawn = clock.time < 0.5f;
            float twilight = Twilight(elev), night = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-11f, -3f, elev));

            Color light = Color.Lerp(Color.Lerp(dayLight, dawn ? dawnLight : sunsetLight, twilight), nightLight, night);
            Color shade = Color.Lerp(Color.Lerp(dayShade, dawn ? dawnShade : sunsetShade, twilight), nightShade, night);
            float sunk = Mathf.Lerp(0.20f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-9f, 1f, elev)));     // the sun no longer reaches them once it has set
            float density = Mathf.Lerp(Mathf.Lerp(dayDensity, dawn ? Mathf.Lerp(dayDensity, sunsetDensity, 0.5f) : sunsetDensity, twilight), nightDensity, night);
            float t = Application.isPlaying ? Time.time : 0f;
            density = Mathf.Clamp01(density + densityDrift * Mathf.Sin(t * 0.021f) * Mathf.Sin(t * 0.0083f + 1.3f));

            // light through the clouds: the sun until it is well under the horizon, then a faint moon; each is 0 when they swap
            Vector3 dir = TimeOfDay.SunDirection(clock.time);
            Color glow; float strength;
            if (elev > -11f) { glow = Color.Lerp(dayLight, dawn ? dawnGlow : sunsetGlow, twilight); strength = Mathf.Lerp(0.40f, sunsetGlowStrength, twilight) * (1f - night) * sunk; }
            else { dir = -dir; glow = nightLight; strength = 1.2f * Mathf.InverseLerp(-11f, -16f, elev); }

            Shader.SetGlobalTexture(MapId, cloudMap);
            Shader.SetGlobalVector(WindAId, new Vector4(driftA.x, driftA.y, driftDetail.x, driftDetail.y));
            Shader.SetGlobalVector(WindBId, new Vector4(driftBanks.x, driftBanks.y, 0f, 0f));
            Shader.SetGlobalVector(ShapeId, new Vector4(Mathf.Lerp(0.86f, 0.16f, density), 1f / Mathf.Max(softness, 0.01f), 0.62f / Mathf.Max(size, 0.1f), detail));
            Shader.SetGlobalVector(SunId, new Vector4(dir.x, dir.y, dir.z, selfShadow));
            Color l = light.linear * Mathf.Lerp(sunk, 1f, night); l.a = Off ? 0f : opacity; Shader.SetGlobalColor(LightId, l);
            Color s = shade.linear * Mathf.Lerp(sunk, 1f, night); s.a = highWisps; Shader.SetGlobalColor(ShadeId, s);
            Shader.SetGlobalColor(GlowId, glow.linear * strength);
            Color h = sunsetHaze.linear; h.a = dawn ? 0f : sunsetHazeAmount * twilight * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-9f, 0f, elev)); Shader.SetGlobalColor(HazeId, h);
        }

#if UNITY_EDITOR
        void Reset() { clock = GetComponent<TimeOfDay>(); }
        void OnValidate() { if (isActiveAndEnabled) Push(); }
#endif
    }
}
