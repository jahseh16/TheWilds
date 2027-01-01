Shader "Wilds/Water Natural"
{
    Properties
    {
        [KeywordEnum(Lake, Sea, River, Fall)] _Water("Surface", Float) = 0
        [NoScaleOffset] _Fields("Slopes RG, bubbles B, breakup A", 2D) = "gray" {}
        [NoScaleOffset] _ShoreMap("Depth and shore distance", 2D) = "white" {}
        [NoScaleOffset] _BeachMap("Allowed breakers", 2D) = "black" {}
        _ShoreRect("World origin and inverse size", Vector) = (0,0,1,1)
        _Shallow("Shallows", Color) = (0.19,0.32,0.26,1)
        _Deep("Deep water", Color) = (0.045,0.13,0.105,1)
        _Absorption("Absorption per metre", Range(0.2,6)) = 2
        _Ripples("Normal strength", Range(0,0.5)) = 0.12
        _Reflection("Sky visibility", Range(0,1)) = 0.26
        _Glint("Specular energy", Range(0,1)) = 0.35
        [HideInInspector] _SkyColor("TimeOfDay", Color) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent" }
        Pass
        {
            Name "NaturalWater"
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex WaterVertex
            #pragma fragment WaterFragment
            #pragma shader_feature_local _WATER_LAKE _WATER_SEA _WATER_RIVER _WATER_FALL
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "WildsGrade.hlsl"

            TEXTURE2D(_Fields); SAMPLER(sampler_Fields);
            TEXTURE2D(_ShoreMap); SAMPLER(sampler_ShoreMap);
            TEXTURE2D(_BeachMap); SAMPLER(sampler_BeachMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _ShoreRect;
                half4 _Shallow, _Deep, _SkyColor;
                half _Absorption, _Ripples, _Reflection, _Glint, _Water;
            CBUFFER_END
            half4 _WildsSkyZenith;
            float4 _WildsWaterLight; // true sky disc direction, w = day fraction
            half _WildsUnderwater;

            struct Input
            {
                float3 position : POSITION;
                #if defined(_WATER_RIVER) || defined(_WATER_FALL)
                    half4 color : COLOR;
                    float2 flow : TEXCOORD0;
                #endif
                #if defined(_WATER_FALL)
                    float3 normal : NORMAL;
                    float2 curtain : TEXCOORD1;
                    float2 spray : TEXCOORD2;
                #endif
            };
            struct Surface
            {
                float4 clipPos : SV_POSITION;
                float3 world : TEXCOORD0;
                half4 normalMist : TEXCOORD1;
                float2 fogHeight : TEXCOORD2;
                #if defined(_WATER_RIVER) || defined(_WATER_FALL)
                    half4 data : TEXCOORD3;
                    float2 flow : TEXCOORD4;
                #endif
                #if defined(_WATER_FALL)
                    float4 curtain : TEXCOORD5;
                #endif
            };

            float2 MapUV(float2 p) { return (p - _ShoreRect.xy) * _ShoreRect.zw; }
            float DecodeDepth(float r) { float d = 2.0 * r - 1.0; return d * abs(d) * 16.0; }

            // Deep-water dispersion, Q = 0.72. All three waves use the same undisplaced origin.
            void Swell(float2 p, float2 dir, float wavelength, float amplitude, float phase,
                       inout float3 delta, inout float3 normal)
            {
                float k = TWO_PI / wavelength;
                float s, c;
                sincos(k * dot(dir, p) - sqrt(9.81 * k) * _Time.y + phase, s, c);
                delta.xz += dir * (0.72 * amplitude * c);
                delta.y += amplitude * s;
                normal.xz -= dir * (k * amplitude * c);
                normal.y -= 0.72 * k * amplitude * s;
            }

            Surface WaterVertex(Input v)
            {
                Surface o;
                float3 w = TransformObjectToWorld(v.position);
                float3 n = float3(0,1,0);
                float3 delta = 0;
                #if defined(_WATER_SEA)
                    float2 coast = SAMPLE_TEXTURE2D_LOD(_ShoreMap, sampler_ShoreMap, MapUV(w.xz), 0).rg;
                    float range = distance(GetCameraPositionWS().xz, w.xz);
                    float gain = smoothstep(0.12, 1.85, DecodeDepth(coast.x)) * smoothstep(0.5, 5.0, coast.y * 16);
                    // The camera crosses the same mean sea level used by WildsWater.LevelAt.
                    gain *= max(smoothstep(0.0, 0.55, abs(GetCameraPositionWS().y - w.y)), smoothstep(3.5, 8.0, range));
                    Swell(w.xz, float2(0.6,0.8), 16, 0.055 * gain * (1 - smoothstep(38,60,range)), 0.3, delta, n);
                    Swell(w.xz, float2(-0.28,0.96), 28, 0.095 * gain * (1 - smoothstep(48,78,range)), 2.1, delta, n);
                    Swell(w.xz, float2(0.8,0.6), 48, 0.080 * gain * (1 - smoothstep(65,107,range)), 4.8, delta, n);
                    w += delta;
                #elif defined(_WATER_RIVER) || defined(_WATER_FALL)
                    o.data = v.color;
                    o.flow = v.flow;
                    #if defined(_WATER_FALL)
                        o.curtain = float4(v.curtain, v.spray);
                        n = TransformObjectToWorldNormal(v.normal);
                    #endif
                #endif
                o.world = w;
                o.clipPos = TransformWorldToHClip(w);
                o.fogHeight = float2(ComputeFogFactor(o.clipPos.z) * WildsAltitudeFog(w.y), delta.y);
                o.normalMist = half4(n, WildsHeightFog(w));
                return o;
            }

            half4 Field(float2 uv) { return SAMPLE_TEXTURE2D(_Fields, sampler_Fields, uv); }

            half4 WaterFragment(Surface i) : SV_Target
            {
                float2 p = i.world.xz;
                float t = _Time.y;
                float3 eye = GetCameraPositionWS() - i.world;
                float range = max(length(eye), 0.001);
                half3 V = half3(eye / range);
                half fade = 1, foam = 0;
                float depth = 0;
                half2 slope = 0;
                #if defined(_WATER_RIVER) || defined(_WATER_FALL)
                    depth = i.data.r * 16.0;
                    fade = i.data.a;
                    // Two advection phases. Reset each one only at zero weight so bends never shear indefinitely.
                    float2 velocity = i.flow;
                    #if defined(_WATER_FALL)
                        // Project the steep face on across-metres and height, never on elapsed fall time.
                        if (abs(i.normalMist.y) < 0.68h || i.data.b > 0.5h)
                        {
                            p = float2(i.curtain.x, -i.world.y);
                            velocity = float2(0, i.data.b > 0.5h ? -0.65 : 3.8);
                        }
                        depth = i.curtain.z;
                    #endif
                    float2 phase = frac(t * 0.5 + float2(0,0.5));
                    half weight = abs(phase.x * 2 - 1);
                    float2 a = p - velocity * (phase.x - 0.5) * 2;
                    float2 b = p - velocity * (phase.y - 0.5) * 2;
                    half4 waves = lerp(Field(a / 5.3), Field(b / 5.3 + 0.37), weight);
                    half4 fine = lerp(Field(a / 2.15 + t * 0.024), Field(b / 2.15 + 0.73 + t * 0.024), weight);
                    slope = (waves.rg - 0.5h) * 2 + (fine.rg - 0.5h);
                    half aeration = smoothstep(0.23h,0.80h,waves.a * 0.7h + fine.a * 0.3h);
                    foam = saturate(i.data.g * 1.45h) * aeration
                         * smoothstep(0.19h,0.96h, waves.b + fine.b * 0.36h + waves.a * 0.18h);
                    #if defined(_WATER_FALL)
                        if (i.data.b > 0.5h)
                        {
                            fade *= foam * (1 - smoothstep(0.05, 0.97, i.curtain.w)) * 0.7h;
                            foam = 1;
                        }
                    #endif
                #else
                    float2 uv = MapUV(p);
                    float2 coast = SAMPLE_TEXTURE2D(_ShoreMap, sampler_ShoreMap, uv).rg;
                    depth = DecodeDepth(coast.x) + i.fogHeight.y;
                    #if defined(_WATER_SEA)
                        float wind = t;
                    #else
                        float wind = t * 0.37;
                    #endif
                    half4 swell = Field(p / 9.2 - wind * float2(0.019,0.047));
                    float2 rotated = float2(0.8*p.x - 0.6*p.y, 0.6*p.x + 0.8*p.y);
                    half2 fine = Field(rotated / 2.7 - wind * float2(-0.033,0.068)).rg - 0.5h;
                    slope = 2 * (swell.rg - 0.5h) + half2(dot(fine,half2(0.8,0.6)),dot(fine,half2(-0.6,0.8)));
                    #if defined(_WATER_SEA)
                        half allowed = SAMPLE_TEXTURE2D(_BeachMap, sampler_BeachMap, uv).r;
                        half4 bubbles = Field(p / 3.1 - t * float2(0.009,0.045) + slope * 0.025);
                        float distanceIn = 16 * coast.y;
                        // Pulses advance towards land. Only the envelope uses shore distance.
                        float cycle = frac(t * 0.195 + distanceIn * 0.23 + 0.42 * swell.a);
                        half pulse = smoothstep(0,0.22,cycle) * (1 - smoothstep(0.25,0.77,cycle));
                        half lace = smoothstep(0.12h,0.75h,bubbles.b + 0.48h * bubbles.a - 0.14h);
                        half patches = smoothstep(0.27h,0.57h,swell.a * 0.6h + bubbles.a * 0.4h);
                        foam = allowed * pulse * patches * lace * (1 - smoothstep(1.2,3.7,distanceIn))
                             * (1 - smoothstep(0.28,0.78,depth));
                    #endif
                #endif

                half3 N = normalize(i.normalMist.xyz + half3(slope.x,0,slope.y) * _Ripples);
                half day = _WildsWaterLight.w;
                // At night the zenith is almost black. The ambient sky includes the light
                // from the cloud deck, even when the moon is outside the specular path.
                half3 sky = lerp(_WildsAmbSky.rgb * 2.4h, _WildsSkyZenith.rgb, day);
                half ambiance = lerp(0.085h,1.0h,day);
                half3 color = 0;
                half alpha = 1;
                UNITY_BRANCH if (_WildsUnderwater > 0.5h)
                {
                    half window = smoothstep(0.56h,0.84h,-dot(N,V));
                    color = lerp(_Deep.rgb * ambiance, sky, window);
                }
                else
                {
                    // Optical thickness controls both the bed contribution and the colour of scattered light.
                    half mu = saturate(dot(N,V));
                    half optical = max(depth,0) * _Absorption * (1.36h - 0.36h * mu);
                    half transmission = exp2(-1.4427h * optical);
                    half3 body = lerp(_Deep.rgb, _Shallow.rgb, transmission) * ambiance;
                    half grazing = 1 - mu;
                    half g2 = grazing * grazing;
                    half fresnel = (0.021h + 0.979h * g2 * g2 * grazing) * _Reflection;
                    // Reflection directions that dip below the horizon see dark water or
                    // the banks. A small change in wave slope should reveal a patch of sky.
                    half up = 2 * mu * N.y - V.y;
                    #if defined(_WATER_SEA)
                        half visibleSky = smoothstep(-0.055h,0.13h,up);
                    #else
                        half visibleSky = smoothstep(0.045h,0.28h,up);
                    #endif
                    half3 skyBand = lerp(unity_FogColor.rgb * 0.8h, sky, saturate(up * 1.6h + 1 - day));
                    half3 reflected = lerp(body * 0.48h, skyBand, visibleSky);
                    // A narrow broken path of glints. Broaden and dim subpixel highlights at range.
                    float3 H = SafeNormalize(float3(V) + _WildsWaterLight.xyz);
                    float alignment = saturate(dot(float3(N), H));
                    half farWeight = smoothstep(12,90,range);
                    half glint = exp2((alignment - 1) * lerp(940.0,290.0,farWeight));
                    glint *= _Glint * (1 - 0.84h * farWeight) * saturate(_WildsWaterLight.y * 10);
                    half3 radiance = _MainLightColor.rgb * (glint * lerp(0.65h,1.0h,day));
                    // Premultiply only after grading. Bed colour already passed through the scene grade.
                    half opacity = 1 - transmission * (1 - fresnel);
                    half3 energy = body * ((1 - transmission) * (1 - fresnel)) + reflected * fresnel + radiance;
                    half white = foam * 0.84h;
                    energy = lerp(energy, half3(0.56h,0.62h,0.61h) * ambiance, white);
                    opacity = lerp(opacity, 1.0h, white);
                    color = energy / max(opacity, 0.025h);
                    alpha = opacity * fade * smoothstep(0.0,0.075,depth);
                }
                color = WildsGrade(MixFog(color,i.fogHeight.x), i.normalMist.w);
                return half4(color * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
