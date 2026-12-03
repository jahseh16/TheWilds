Shader "Wilds/WaterLite"
{
    // Stylised sea / river water for low-end Android GPUs (Adreno 610 and below): NO Camera Depth Texture, NO Opaque Texture,
    // no noise textures, one texture tap (the baked shore map) or none (river mode). Everything else is arithmetic:
    //  - turquoise shallows -> deep blue gradient from the depth below the surface
    //  - three travelling waves for the normal (analytic, they fade with distance so far water never shimmers)
    //  - animated white foam on the shore, broken up by a sine "lace" pattern: swash that breathes in and out
    //  - sky Fresnel + sun glint, then the game's fog / height fog / grade (WildsGrade), so it matches the sky and the props
    //
    // SEA: depth comes from the shore map baked from the terrain (R = depth / range + 0.5) - "relative height", no depth texture.
    //      Wilds / Island 2 - Rebake sea shore map (after sculpting) refreshes it. A river carved below sea level is covered
    //      by the sea sheet and the shore map: its banks get foam for free.
    // RIVER (keyword _RIVER, I2_River_Water prefab): a flat ribbon whose UV.x runs bank to bank and UV.y downstream. Foam and
    //      colour come from the distance to the nearest bank, the ripples flow downstream. Scale the prefab for width / length.
    Properties
    {
        _ShoreMap("Shore depth map (R)", 2D) = "gray" {}
        _ShoreRect("Shore rect (min x, min z, 1/size x, 1/size z)", Vector) = (0, 0, 0.001, 0.001)
        _DepthRange("Depth range (m)", Float) = 16
        _ShallowColor("Shallow (turquoise)", Color) = (0.16, 0.80, 0.74, 1)
        _DeepColor("Deep", Color) = (0.015, 0.20, 0.45, 1)
        _FoamColor("Foam", Color) = (0.95, 0.98, 0.98, 1)
        _SkyColor("Sky colour (reflection)", Color) = (0.45, 0.65, 0.85, 1)
        _Absorption("Absorption (opacity per metre of depth)", Float) = 0.7
        _WaveStrength("Wave strength", Range(0, 1.5)) = 0.7
        _FoamWidth("Foam width (m)", Range(0.1, 3)) = 0.9
        [Toggle(_RIVER)] _River("River mode (banks from UV, no shore map)", Float) = 0
        _FlowSpeed("River flow speed (m/s)", Float) = 1.3
        _FoamBoost("Foam streaks over the whole ribbon (waterfall 1, rivers 0)", Range(0, 1)) = 0
        _ShoreFoam("Foam on the shore / banks (lake and rivers 0, sea 0.3, waterfall 1)", Range(0, 1)) = 1
        _WaveScale("Ripple frequency (1 = old, 2 = twice as fine)", Range(0.5, 3)) = 1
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
            #pragma shader_feature_local _RIVER
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "WildsGrade.hlsl"

            TEXTURE2D(_ShoreMap); SAMPLER(sampler_ShoreMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _ShoreRect;
                float _DepthRange;
                half4 _ShallowColor, _DeepColor, _FoamColor, _SkyColor;
                half _Absorption, _WaveStrength, _FoamWidth, _FlowSpeed, _FoamBoost, _ShoreFoam, _WaveScale;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float2 uv1 : TEXCOORD1; float4 uv2 : TEXCOORD2; };   // river ribbons: x = metres of this cross-section buried under the banks, y / z = distance along the ribbon (m) where the alpha reaches 0 at the start / end (-1e4 / 1e5 = no fade)
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float4 uvScale : TEXCOORD1; float3 ends : TEXCOORD2; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                // river: the ribbon's width and length in metres, to turn UV into metres. Curved ribbons carry them per vertex in
                // UV1 (width here, total length); a plain scaled quad (no UV1) takes them from the object scale.
                float2 wl = i.uv1.x > 0.0 ? i.uv1 : float2(length(unity_ObjectToWorld._m00_m10_m20), length(unity_ObjectToWorld._m02_m12_m22));
                o.uvScale = float4(i.uv, wl);
                o.ends = i.uv2.x != 0.0 || i.uv2.y != 0.0 || i.uv2.z != 0.0 ? i.uv2.xyz : float3(0.0, -1e4, 1e5);   // a mesh without UV2 (sea, lake): no inset, no fade
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y;
                float3 toCam = GetCameraPositionWS() - i.positionWS;
                float dist = length(toCam);
                half3 V = toCam / max(dist, 1e-4);

                // ---- depth below the surface (m) and the 2D coordinate the waves and foam run on
                #if defined(_RIVER)
                    float2 wp = float2(i.uvScale.x * i.uvScale.z, i.uvScale.y * i.uvScale.w - t * _FlowSpeed);   // metres, scrolling downstream
                    half bank = max(min(i.uvScale.x, 1.0 - i.uvScale.x) * i.uvScale.z - i.ends.x, 0.0);               // metres to the visible water line (the ribbon is wider than the water: its edges are buried)
                    half depth = min(bank * 0.9, 3.0);
                    half swash = 0.35 + 0.15 * sin(t * 0.9);
                #else
                    float2 wp = i.positionWS.xz;
                    float2 suv = (i.positionWS.xz - _ShoreRect.xy) * _ShoreRect.zw;
                    half depth = (SAMPLE_TEXTURE2D(_ShoreMap, sampler_ShoreMap, suv).r - 0.5) * _DepthRange;
                    half swash = 0.5 + 0.5 * sin(t * 1.047);                                                       // breathes in and out every ~6 s
                #endif

                // ---- soft waves: slope of three travelling waves, the small one fades out with distance
                half detail = 1.0 - smoothstep(15.0, 70.0, dist);
                // slow, fine ripples (frequency x _WaveScale, speed lowered): subtle normal detail, no big swells
                float2 p = wp + 1.6 * float2(sin(wp.y * 0.17 + t * 0.35), sin(wp.x * 0.13 - t * 0.30));
                float ws = _WaveScale;
                float2 g = float2(0.92, 0.39) * cos(dot(p, float2(0.92, 0.39)) * 0.55 * ws + t * 0.55) * 0.150
                         + float2(-0.45, 0.89) * cos(dot(p, float2(-0.45, 0.89)) * 0.93 * ws + t * 0.80) * 0.130
                         + float2(0.25, -0.97) * cos(dot(p, float2(0.25, -0.97)) * 1.90 * ws + t * 1.10) * 0.120 * detail;
                half flatten = 0.85 / (1.0 + dist * 0.025);
                float2 slope = g * (flatten * _WaveStrength);
                half3 N = normalize(float3(-slope.x, 1.0, -slope.y));

                Light l = GetMainLight();
                half ndl = saturate(dot(N, l.direction));
                half3 lightScale = min(_WildsAmbSky.rgb + l.color * (0.34 + 0.55 * ndl), 1.1);

                // ---- body colour: turquoise at the shore -> deep blue
                half depthMix = smoothstep(0.2, 5.0, depth);
                half3 deep = _DeepColor.rgb + unity_FogColor.rgb * 0.05;
                half3 body = lerp(_ShallowColor.rgb, deep, depthMix) * lightScale;

                // ---- sky reflection (Fresnel from a flattened normal) and the sun glint
                half3 Nf = normalize(float3(-slope.x * 0.3, 1.0, -slope.y * 0.3));
                half nv = saturate(dot(Nf, V));
                half fresnel = min(0.02 + 0.98 * pow(1.0 - nv, 5.0), 0.62);
                half luma = dot(_SkyColor.rgb, half3(0.30, 0.59, 0.11));
                half3 skyRefl = lerp(lerp(luma.xxx, _SkyColor.rgb, 0.65), unity_FogColor.rgb, 0.3) * 0.8;
                half farK = smoothstep(25.0, 240.0, dist);                  // towards the horizon the water mirrors the fog / sky colour
                fresnel = lerp(fresnel, 0.96, farK);
                skyRefl = lerp(skyRefl, unity_FogColor.rgb, farK);
                half3 col = lerp(body, skyRefl, fresnel);
                half3 H = normalize(l.direction + V);
                half nh = saturate(dot(N, H));
                half spec = pow(nh, 260.0) * 0.85 + pow(nh, 36.0) * 0.05;                   // sharp sun glint, a faint broad sheen

                // ---- animated shore foam: a band on the edge that breathes (swash) + a crest line behind it, broken up by a sine lace
                half wobble = 0.16 * sin(wp.x * 1.7 + wp.y * 0.6 + t * 1.26) + 0.11 * sin(wp.y * 1.3 - wp.x * 0.5 - t);
                half edge = (depth + wobble) / _FoamWidth;
                half band = 1.0 - smoothstep(0.0, 0.35 + 0.45 * swash, edge);
                band *= band;
                half crest = (1.0 - smoothstep(0.0, 0.25, abs(edge - (0.75 + 0.6 * swash)))) * 0.45;
                half lace = 0.5 + 0.25 * sin(wp.x * 2.3 + t * 0.7) * sin(wp.y * 2.9 - t * 0.5 + wp.x * 0.7)
                                + 0.25 * sin(wp.x * 5.1 - t * 0.9 + wp.y * 1.3) * sin(wp.y * 6.3 + t * 0.6);
                half foam = saturate(band + crest) * smoothstep(0.26, 0.74, lace + band * 0.32) * _ShoreFoam;
                #if defined(_RIVER)
                    // torrent / waterfall: white streaks that run down the ribbon with the flow, over the whole width
                    half streak = smoothstep(0.30, 0.80, 0.5 + 0.5 * sin(wp.x * 2.9 + 1.6 * sin(wp.y * 0.45)) * sin(wp.y * 1.35 + wp.x * 0.7));
                    foam = saturate(foam + _FoamBoost * (streak * 0.85 + 0.22));
                #endif

                col += l.color * spec * (1.0 - foam);
                col = lerp(col, _FoamColor.rgb * min(_WildsAmbSky.rgb + l.color * 0.85, 1.0), foam * 0.72);

                // ---- opacity: clear in the shallows (the sand shows), solid in the deep; no hard edge on the land side
                half alpha = lerp(0.05, 0.97, 1.0 - exp(-max(depth, 0.0) * _Absorption));
                alpha = max(alpha, fresnel);
                alpha = lerp(alpha, 0.88, foam * 0.7);
                alpha *= smoothstep(-0.04, 0.10, depth);
                #if defined(_RIVER)
                    // ribbon ends that meet the lake / sea / another ribbon fade out over 6 m instead of ending in a straight cut
                    float along = i.uvScale.y * i.uvScale.w;
                    alpha *= smoothstep(i.ends.y, i.ends.y + 6.0, along) * (1.0 - smoothstep(i.ends.z - 6.0, i.ends.z, along));
                #endif

                // ---- fog per pixel (the sea quad is kilometres wide: per-vertex fog cannot be interpolated), then the horizon blend
                half fog = ComputeFogFactor(TransformWorldToHClip(i.positionWS).z);
                half fogVis = ComputeFogIntensity(fog);
                col = MixFog(col, fog);
                col = lerp(col, unity_FogColor.rgb, smoothstep(330.0, 540.0, dist));
                half hfog = WildsHeightFog(i.positionWS);
                alpha = lerp(1.0, alpha, fogVis * (1.0 - hfog));
                return half4(WildsGrade(col, hfog), alpha);
            }
            ENDHLSL
        }
    }
}
