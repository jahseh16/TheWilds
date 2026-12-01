Shader "Wilds/Water"
{
    // Sea and lake water for low-end mobile GPUs (Adreno 610): no depth texture, no opaque texture, flat mesh.
    // Depth below the surface comes from a shore map baked once from the terrain (R = depth / range + 0.5).
    //  - six travelling waves (normal only, analytic), small ones fade with distance to avoid shimmer
    //  - turquoise shallows -> deep blue, Beer-Lambert transparency (the sea bed shows near the shore)
    //  - Fresnel reflection of the sky, sun glints, animated swash foam broken up by noise
    //  - far water fades into the fog colour, which is also the sky's horizon colour: the sea meets the sky seamlessly
    //  - _Calm = 1 turns it into peaty, darker lake water without surf
    Properties
    {
        _ShoreMap("Shore depth map (R)", 2D) = "gray" {}
        _ShoreRect("Shore rect (min x, min z, 1/size x, 1/size z)", Vector) = (0, 0, 0.001, 0.001)
        _DepthRange("Depth range (m)", Float) = 16
        _ShallowColor("Shallow", Color) = (0.09, 0.50, 0.52, 1)
        _DeepColor("Deep", Color) = (0.012, 0.085, 0.165, 1)
        _LakeShallow("Lake shallow", Color) = (0.14, 0.17, 0.11, 1)
        _LakeDeep("Lake deep", Color) = (0.02, 0.035, 0.03, 1)
        _FoamColor("Foam", Color) = (0.86, 0.90, 0.91, 1)
        _SkyColor("Sky colour (reflection)", Color) = (0.45, 0.65, 0.85, 1)
        _Absorption("Absorption", Float) = 0.62
        _Calm("Calm (lake)", Range(0, 1)) = 0
        _Detail("Small waves (0 = cheap)", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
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
            CBUFFER_START(UnityPerMaterial)
                float4 _ShoreRect;
                float _DepthRange;
                half4 _ShallowColor, _DeepColor, _LakeShallow, _LakeDeep, _FoamColor, _SkyColor;
                half _Absorption, _Calm, _Detail;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            float Hash21(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            half ValueNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                half a = Hash21(i), b = Hash21(i + float2(1, 0)), c = Hash21(i + float2(0, 1)), d = Hash21(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            // Slope (dh/dx, dh/dz) of six travelling waves; the domain is warped first so crests are never straight lines.
            float2 WaveSlope(float2 p0, float t, half detail)
            {
                float2 p = p0 + 1.8 * float2(sin(p0.y * 0.17 + t * 0.52), sin(p0.x * 0.13 - t * 0.45));
                float2 g = 0;
                g += float2(0.92, 0.39) * cos(dot(p, float2(0.92, 0.39)) * 0.55 + t * 0.90) * 0.165;
                g += float2(-0.45, 0.89) * cos(dot(p, float2(-0.45, 0.89)) * 0.93 + t * 1.30) * 0.140;
                g += float2(0.62, -0.78) * cos(dot(p, float2(0.62, -0.78)) * 1.35 + t * 1.58) * 0.100;
                g += float2(0.25, -0.97) * cos(dot(p, float2(0.25, -0.97)) * 1.90 + t * 1.90) * 0.133 * detail;
                g += float2(-0.99, 0.12) * cos(dot(p, float2(-0.99, 0.12)) * 2.50 + t * 2.17) * 0.090 * detail;
                g += float2(-0.87, -0.49) * cos(dot(p, float2(-0.87, -0.49)) * 3.40 + t * 2.60) * 0.119 * detail;
                return g;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 suv = (i.positionWS.xz - _ShoreRect.xy) * _ShoreRect.zw;
                half depth = (SAMPLE_TEXTURE2D(_ShoreMap, sampler_ShoreMap, suv).r - 0.5) * _DepthRange;
                // no water sheet over dry land (the map says the ground is above this surface)
                clip(depth + 0.04);

                float3 toCam = GetCameraPositionWS() - i.positionWS;
                float dist = length(toCam);
                half3 V = toCam / max(dist, 1e-4);
                float t = _Time.y;

                half detail = (1.0 - smoothstep(15.0, 80.0, dist)) * _Detail;
                half flatten = 0.85 / (1.0 + dist * 0.025);
                float2 slope = WaveSlope(i.positionWS.xz, t, detail) * flatten * (1.0 - 0.72 * _Calm);
                half3 N = normalize(float3(-slope.x, 1.0, -slope.y));

                Light l = GetMainLight();
                half ndl = saturate(dot(N, l.direction));
                half3 ambient = _WildsAmbSky.rgb;
                half3 lightScale = min(ambient + l.color * (0.30 + 0.55 * ndl), 1.1);

                half depthMix = smoothstep(0.3, 5.5, depth);
                half3 deep = _DeepColor.rgb + unity_FogColor.rgb * 0.055;
                half3 water = lerp(_ShallowColor.rgb, deep, depthMix);
                water = lerp(water, lerp(_LakeShallow.rgb, _LakeDeep.rgb, depthMix), _Calm);
                half3 body = water * lightScale;

                // Fresnel from a flattened normal: the full slope at grazing angles turns into stripes
                half3 Nf = normalize(float3(-slope.x * 0.3, 1.0, -slope.y * 0.3));
                half nv = saturate(dot(Nf, V));
                half fresnel = min(0.02 + 0.98 * pow(1.0 - nv, 5.0), 0.62);
                half luma = dot(_SkyColor.rgb, half3(0.30, 0.59, 0.11));
                half3 skyRefl = lerp(lerp(luma.xxx, _SkyColor.rgb, 0.65), unity_FogColor.rgb, 0.3) * 0.78;
                // towards the horizon the sea turns into a pure mirror of the horizon/fog colour: no darker band between the near
                // water and the fogged far water, at any time of day (the fog colour is the sky's horizon colour)
                half farK = smoothstep(25.0, 240.0, dist);
                fresnel = lerp(fresnel, 0.96, farK);
                skyRefl = lerp(skyRefl, unity_FogColor.rgb, farK);
                half3 col = lerp(body, skyRefl, fresnel);

                half3 H = normalize(l.direction + V);
                half nh = saturate(dot(N, H));
                half spec = pow(nh, 140.0) * 0.55 + pow(nh, 22.0) * 0.07;

                // swash breathing in and out every ~6 s, a crest line travelling out from it, broken up by noise
                half swash = 0.5 + 0.5 * sin(t * 1.047);
                half wobble = 0.16 * sin(i.positionWS.x * 1.7 + i.positionWS.z * 0.6 + t * 1.26)
                            + 0.11 * sin(i.positionWS.z * 1.3 - i.positionWS.x * 0.5 - t * 1.0);
                half edge = (depth + wobble) * 3.2;
                half band = 1.0 - smoothstep(0.0, 0.55 + 0.9 * swash, edge);
                band *= band;
                half crest = (1.0 - smoothstep(0.0, 0.34, abs(edge - (1.1 + swash)))) * 0.4;
                half lacy = lerp(ValueNoise(i.positionWS.xz * 1.1 + float2(t * 0.42, -t * 0.31)),
                                 ValueNoise(i.positionWS.xz * 3.7 - float2(t * 0.58, t * 0.21)), 0.4);
                half foam = saturate(band + crest * (1.0 - _Calm)) * smoothstep(0.22, 0.78, lacy + band * 0.30);
                foam *= 1.0 - 0.80 * _Calm;

                col += l.color * spec * (1.0 - foam);
                col = lerp(col, _FoamColor.rgb * min(ambient + l.color * 0.85, 1.0), foam * 0.68);

                half alpha = lerp(0.05, 0.97, 1.0 - exp(-depth * _Absorption));
                alpha = max(alpha, fresnel);
                alpha = lerp(alpha, 0.85, foam * 0.7);
                alpha *= smoothstep(-0.04, 0.10, depth);

                // far water fades fully into the fog / sky horizon colour, then is opaque so the horizon is a clean line
                // fog per pixel: the sea quad is kilometres wide with vertices behind the camera, so a per-vertex
                // fog factor cannot be interpolated across it
                half fog = ComputeFogFactor(TransformWorldToHClip(i.positionWS).z);
                half fogVis = ComputeFogIntensity(fog);   // 1 = no fog
                col = MixFog(col, fog);
                // the camera's far plane clips the sea at ~650 m, where exponential fog still leaves a few % of the water colour:
                // finish the blend to the exact fog colour before that, so the sea ends in the sky with no visible edge
                col = lerp(col, unity_FogColor.rgb, smoothstep(330.0, 540.0, dist));
                half hfog = WildsHeightFog(i.positionWS);
                alpha = lerp(1.0, alpha, fogVis * (1.0 - hfog));
                return half4(WildsGrade(col, hfog), alpha);
            }
            ENDHLSL
        }
    }
}
