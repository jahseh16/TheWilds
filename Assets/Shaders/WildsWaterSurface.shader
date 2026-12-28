Shader "Wilds/Water Surface"
{
    // Stylised / semi-realistic water for mobile (Adreno 610 class): one transparent draw, flat mesh, 5 texture reads.
    // No Camera Depth Texture, no Opaque Texture, no planar reflection.
    //  - depth and distance to the shore come from a map baked from the terrain and the rocks (Wilds -> Agua -> Rehornear orillas):
    //    vertical depth, so the colours do not slide when the camera turns, and a real distance, so the foam has an even width;
    //  - depth gradient in three stops (shore, mid, deep) with Beer-Lambert transparency;
    //  - one wave map sampled twice (two scales, two directions) = the double animated normal map; its mips flatten far waves;
    //  - reflection of the actual sky (same gradient, twilight band and sun as Wilds/GradientSky), so sunsets land on the water;
    //  - foam: a solid rim at the contact line that breaks up into lace, plus thin wave lines that roll in to the shore;
    //  - caustics over the shallow bed; far water melts into the fog colour (= the sky's horizon);
    //  - seen from below (UnderwaterPass / WildsWater.cs) it shows a bright window overhead and dark water around it.
    Properties
    {
        [Header(Color)]
        _ShoreColor("Orilla (aguas bajas)", Color) = (0.32, 0.80, 0.74, 1)
        _MidColor("Media profundidad", Color) = (0.05, 0.47, 0.53, 1)
        _DeepColor("Profundo", Color) = (0.02, 0.17, 0.27, 1)
        _DepthMid("Metros hasta el color medio", Range(0.2, 6)) = 1.3
        _DepthDeep("Metros hasta el color profundo", Range(1, 16)) = 5.5
        _Clarity("Transparencia (m que se ve el fondo)", Range(0.2, 10)) = 1.9

        [Header(Olas)]
        [NoScaleOffset] _WaveMap("Mapa de olas (RG pendiente, B altura)", 2D) = "gray" {}
        _WaveScaleA("Tamano olas grandes (m)", Range(2, 60)) = 21
        _WaveScaleB("Tamano olas finas (m)", Range(1, 30)) = 6.5
        _WaveStrength("Fuerza de las olas", Range(0, 1)) = 0.34
        _WaveSpeed("Velocidad de las olas", Range(0, 3)) = 1

        [Header(Espuma)]
        [NoScaleOffset] _FoamMap("Mapa de espuma (R encaje, G causticas, B ruido)", 2D) = "black" {}
        _FoamColor("Color de la espuma", Color) = (0.95, 0.98, 0.98, 1)
        _FoamAmount("Cantidad de espuma", Range(0, 1)) = 0.85
        _FoamWidth("Ancho de la orilla (m)", Range(0.2, 8)) = 2.4
        _FoamScale("Tamano del dibujo (m)", Range(1, 20)) = 5.5
        _FoamSoftness("Suavidad del borde", Range(0.02, 0.6)) = 0.16
        _FoamLines("Lineas de ola hacia la orilla", Range(0, 1)) = 0.6
        _FoamLineGap("Separacion entre lineas (m)", Range(1, 10)) = 3.6
        _FoamSpeed("Velocidad de la espuma", Range(0, 2)) = 0.55

        [Header(Reflejo y sol)]
        _Reflection("Reflejo del cielo", Range(0, 1)) = 0.8
        _SunGlint("Brillo del sol", Range(0, 4)) = 0.9
        _SunSharp("Nitidez del brillo", Range(16, 600)) = 220
        _Translucency("Luz a traves de las crestas", Range(0, 1)) = 0.35
        _Caustics("Causticas del fondo", Range(0, 1)) = 0.3

        [Header(Generado por Rehornear orillas)]
        [NoScaleOffset] _ShoreMap("Mapa de orillas (R prof, G distancia)", 2D) = "white" {}
        _ShoreRect("Zona del mapa (min x, min z, 1/ancho, 1/largo)", Vector) = (0, 0, 0.001, 0.001)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha          // premultiplied: glints and caustics add light even where the water is clear
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "WildsGrade.hlsl"

            TEXTURE2D(_ShoreMap); SAMPLER(sampler_ShoreMap);
            TEXTURE2D(_WaveMap);  SAMPLER(sampler_WaveMap);
            TEXTURE2D(_FoamMap);  SAMPLER(sampler_FoamMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _ShoreRect;
                half4 _ShoreColor, _MidColor, _DeepColor, _FoamColor;
                half _DepthMid, _DepthDeep, _Clarity;
                float _WaveScaleA, _WaveScaleB, _WaveSpeed, _FoamScale, _FoamSpeed, _FoamLineGap;
                half _WaveStrength, _FoamAmount, _FoamWidth, _FoamSoftness, _FoamLines;
                half _Reflection, _SunGlint, _SunSharp, _Translucency, _Caustics;
            CBUFFER_END

            // set by WildsWater.cs from the sky material that TimeOfDay animates
            half4 _WildsSkyZenith, _WildsSkyGlow;      // glow: rgb colour, a strength
            float4 _WildsSkySun;                       // xyz towards the true sun, w = 1 / horizon sharpness
            float _WildsUnderwater;                    // 1 while the camera is below the surface

            #define DEPTH_RANGE 16.0
            #define SHORE_RANGE 16.0

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            half3 SkyColor(half3 d)
            {
                half up = saturate(d.y);
                half3 col = lerp((half3)unity_FogColor.rgb, _WildsSkyZenith.rgb, pow(max(up, 1e-3h), (half)_WildsSkySun.w));
                half2 hs = normalize((half2)_WildsSkySun.xz + 1e-4h), hd = normalize(d.xz + 1e-4h);
                half side = saturate(dot(hd, hs) * 0.5h + 0.5h);
                half band = smoothstep(0.0h, 0.07h, up) * (1.0h - smoothstep(0.07h, 0.5h, up));
                return col + _WildsSkyGlow.rgb * (_WildsSkyGlow.a * band * side * side * side);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 P = i.positionWS;
                float3 toCam = GetCameraPositionWS() - P;
                float dist = length(toCam);
                half3 V = (half3)(toCam / max(dist, 1e-4));
                float t = _Time.y;

                // ---------- double wave map ----------
                float ts = t * _WaveSpeed;
                float2 uvA = P.xz / _WaveScaleA + ts * float2(0.021, 0.013);
                float2 uvB = float2(P.x * 0.82 - P.z * 0.57, P.x * 0.57 + P.z * 0.82) / _WaveScaleB + ts * float2(-0.034, 0.047);
                half3 wA = SAMPLE_TEXTURE2D(_WaveMap, sampler_WaveMap, uvA).rgb;
                half3 wB = SAMPLE_TEXTURE2D(_WaveMap, sampler_WaveMap, uvB).rgb;
                half2 sB = wB.rg * 2.0h - 1.0h;
                sB = half2(sB.x * 0.82h + sB.y * 0.57h, -sB.x * 0.57h + sB.y * 0.82h);     // back from the rotated layer
                half2 slope = ((wA.rg * 2.0h - 1.0h) + sB * 0.75h) * _WaveStrength;
                half crest = wA.b * 0.6h + wB.b * 0.4h;

                Light sun = GetMainLight();
                half3 ambient = _WildsAmbSky.rgb;
                half day = smoothstep(0.008h, 0.06h, dot(ambient, half3(0.2126h, 0.7152h, 0.0722h)));   // 0 = deep night: the moon is softer
                float fog = ComputeFogFactor(TransformWorldToHClip(P).z);     // per pixel: the sheet is kilometres wide

                // ---------- from below ----------
                UNITY_BRANCH
                if (_WildsUnderwater > 0.5)
                {
                    half3 nd = normalize(half3(slope.x, -1.0h, slope.y));
                    half c = saturate(dot(nd, V));
                    half window = smoothstep(0.52h, 0.86h, c);                            // Snell's window, softened
                    half3 up = normalize(half3(-V.x, -V.y, -V.z));
                    half glow = pow(saturate(dot(normalize(up + half3(slope.x, 0, slope.y) * 0.8h), sun.direction)), 24.0h);
                    half3 inside = (half3)unity_FogColor.rgb * (1.1h + 0.9h * crest);
                    half3 sky = lerp(_WildsSkyZenith.rgb, _ShoreColor.rgb, 0.45h) * (ambient + sun.color * 0.55h) * (1.05h + 0.75h * crest);
                    half3 cu = lerp(inside, sky, window) + sun.color * glow * window * lerp(0.35h, 1.2h, day);
                    cu = MixFog(cu, fog);
                    return half4(WildsTonemap(cu), 1.0h);
                }

                // ---------- depth and shore ----------
                half2 map = SAMPLE_TEXTURE2D(_ShoreMap, sampler_ShoreMap, (P.xz - _ShoreRect.xy) * _ShoreRect.zw).rg;
                half s = map.r * 2.0h - 1.0h;
                half depth = s * abs(s) * DEPTH_RANGE;                                    // square-root encoded: fine near the shore
                half shore = map.g * SHORE_RANGE;
                half swell = 0.5h + 0.5h * (half)sin(t * 0.85 + P.x * 0.045 + P.z * 0.06);  // the water breathes in and out
                half d = max(depth + (swell - 0.5h) * 0.10h, 0.0h);

                // ---------- body ----------
                half kMid = 1.0h - exp(-d * 1.6h / _DepthMid), kDeep = smoothstep(_DepthMid * 0.6h, _DepthDeep, d);
                half3 water = lerp(lerp(_ShoreColor.rgb, _MidColor.rgb, kMid), _DeepColor.rgb, kDeep);
                half3 N = normalize(half3(-slope.x, 1.0h, -slope.y));
                half ndl = saturate(dot(N, sun.direction));
                half3 light = min(ambient * 0.9h + sun.color * (0.22h + 0.55h * ndl), 1.15h);
                half3 body = water * light;
                // sunlight shining through the crests, looking towards the sun
                half through = saturate(dot(V, -sun.direction) * 0.5h + 0.5h);
                body += _ShoreColor.rgb * sun.color * (_Translucency * crest * crest * (0.25h + 0.75h * through * through) * (1.0h - 0.6h * kDeep) * 0.5h);
                half aBody = 1.0h - exp(-d * 1.35h / _Clarity);

                // ---------- sky reflection ----------
                half farK = (half)smoothstep(25.0, 260.0, dist);
                half3 Nr = normalize(half3(N.x * 0.55h, 1.0h, N.z * 0.55h));              // calmer: no black stripes at grazing angles
                half nv = saturate(dot(Nr, V));
                half f5 = 1.0h - nv; half f2 = f5 * f5; f5 = f2 * f2 * f5;
                half fresnel = min(0.03h + 0.97h * f5, 0.85h) * _Reflection;
                half3 R = reflect(-V, Nr); R.y = abs(R.y);
                half3 refl = SkyColor(R);
                fresnel = lerp(fresnel, 0.96h, farK);                                     // the horizon is a mirror of the horizon
                refl = lerp(refl, (half3)unity_FogColor.rgb, farK);

                // ---------- sun glints ----------
                half3 H = normalize(sun.direction + V);
                half nh = saturate(dot(N, H));
                half sharp = lerp(_SunSharp, _SunSharp * 0.18h, saturate(dist * 0.012h));  // far waves are averaged by the mips: wider lobe
                half spec = pow(nh, sharp) * _SunGlint + pow(nh, 18.0h) * 0.05h * _SunGlint;
                spec *= lerp(0.45h, 1.0h, day);

                // ---------- foam ----------
                float2 uvF = P.xz / _FoamScale + slope * 0.06 + float2(0.011, -0.008) * (t * _FoamSpeed);
                half3 fm = SAMPLE_TEXTURE2D(_FoamMap, sampler_FoamMap, uvF).rgb;
                half breath = _FoamWidth * (0.75h + 0.5h * swell);
                half rim = saturate(1.0h - shore / max(breath, 0.05h));
                // the pattern is cut by a threshold that grows with the distance: solid at the contact, lace further out
                half cutR = 1.0h - rim * rim * 0.95h - rim * 0.22h;      // below 0 at the contact line: no holes there
                half foam = smoothstep(cutR, cutR + _FoamSoftness, fm.r) * step(0.001h, rim);
                // thin lines that travel in to the shore, broken by the soft noise and fading out at sea
                half reach = _FoamWidth + _FoamLineGap * 1.6h;
                float ph = frac((shore + fm.b * 1.5) / _FoamLineGap + t * _FoamSpeed * 0.22);
                half ln = smoothstep(0.80h, 0.96h, (half)ph) * (1.0h - smoothstep(0.96h, 1.0h, (half)ph));
                half lineFade = saturate(1.0h - shore / reach) * smoothstep(0.42h, 0.66h, fm.b);
                foam = max(foam, ln * lineFade * smoothstep(0.35h, 0.75h, fm.r) * _FoamLines);
                foam *= _FoamAmount * (1.0h - 0.75h * farK);

                // ---------- caustics over the shallow bed ----------
                half ca = min(fm.g, SAMPLE_TEXTURE2D(_FoamMap, sampler_FoamMap, uvF.yx * 1.31 + float2(-0.013, 0.017) * t).g);
                half3 caustic = sun.color * (ca * _Caustics * saturate(d * 2.5h) * exp(-d * 0.9h) * saturate(sun.direction.y * 2.0h) * (1.0h - farK));

                // ---------- compose (premultiplied) ----------
                half a = 1.0h - (1.0h - aBody) * (1.0h - fresnel);
                half3 col = (body * aBody * (1.0h - fresnel) + refl * fresnel) / max(a, 1e-3h);
                half3 foamCol = _FoamColor.rgb * (0.80h + 0.20h * fm.r) * lerp(0.55h, 1.0h, day) * min(ambient * 1.05h + sun.color * (0.45h + 0.4h * ndl), 1.1h);
                col = lerp(col, foamCol, foam * 0.92h);
                a = lerp(a, 1.0h, foam * 0.92h);

                fog *= WildsAltitudeFog(P.y);                                             // thinner air up high, as on land
                half vis = ComputeFogIntensity(fog);                                      // 1 = no fog
                col = MixFog(col, fog);
                half end = (half)smoothstep(330.0, 540.0, dist);                          // finish in the sky colour before the far plane
                col = lerp(col, (half3)unity_FogColor.rgb, end);
                half hf = WildsHeightFog(P);
                a = lerp(1.0h, a, vis * (1.0h - hf));
                // the sheet fades in over the last centimetres of depth, so the waterline is never a hard cut
                half edge = saturate(d * 14.0h + foam);
                half3 add = (sun.color * spec * (1.0h - foam) + caustic * (1.0h - a)) * (vis * (1.0h - hf) * (1.0h - end));
                half3 outc = WildsGrade(col, hf) * a + WildsTonemap(add);
                return half4(outc * edge, a * edge);
            }
            ENDHLSL
        }
    }
}
