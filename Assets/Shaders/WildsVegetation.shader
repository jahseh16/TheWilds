Shader "Wilds/Vegetation"
{
    // Trees, saplings and ground cover. Vertex colour: r = baked ambient occlusion, g = per-cluster tint variation (used when
    // _TintVar > 0), a = wind sway weight. Optional bark normal map (_NORMALMAP, needs mesh tangents).
    // Alpha-clipped, double sided, GPU-instancing ready, main-light shadows, fog. Cheap Lambert lighting for mobile.
    Properties
    {
        _BaseMap("Albedo (RGBA)", 2D) = "white" {}
        _BaseColor("Tint", Color) = (1, 1, 1, 1)
        _Cutoff("Alpha cutoff (0 = opaque)", Range(0, 1)) = 0.5
        _Wind("Wind strength (m)", Float) = 0.12
        _AOStrength("AO strength", Range(0, 1)) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 0
        _FadeStart("Shrink from (m, 0 = off)", Float) = 0
        _FadeEnd("Gone at (m)", Float) = 0
        _FlipBackNormals("Flip normal on back faces (0 for baked volume normals)", Float) = 1
        _TransStrength("Translucency (light through the leaf)", Range(0, 3)) = 0
        _TransPower("Translucency focus", Range(1, 12)) = 4
        _TransColor("Translucency colour", Color) = (0.78, 0.95, 0.35, 1)
        _LodIn("LOD dither fade-in band (start m, end m)", Vector) = (0, 0, 0, 0)
        _LodOut("LOD dither fade-out band (start m, end m)", Vector) = (0, 0, 0, 0)
        [Toggle(_NORMALMAP)] _UseNormalMap("Use normal map", Float) = 0
        [NoScaleOffset] _BumpMap("Normal map", 2D) = "bump" {}
        _BumpScale("Normal strength", Float) = 1
        _TintVar("Tint variation (vertex G)", Range(0, 1)) = 0
        _TintDark("Tint variation: dark/cool end", Color) = (0.80, 0.90, 0.78, 1)
        _TintLight("Tint variation: light/warm end", Color) = (1.12, 1.08, 0.80, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "WildsFire.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Cutoff;
            float _Wind;
            half _AOStrength;
            float _Cull;
            float _FadeStart;
            float _FadeEnd;
            half _FlipBackNormals;
            half _TransStrength;
            half _TransPower;
            half4 _TransColor;
            float4 _LodIn;
            float4 _LodOut;
            half _BumpScale;
            half _TintVar;
            half4 _TintDark;
            half4 _TintLight;
        CBUFFER_END

        // ground cover shrinks towards its root before it reaches the end of its draw radius: no popping
        float3 DistanceFade(float3 ws, float3 origin)
        {
            if (_FadeEnd <= 0) return ws;
            float sc = _WildsFadeScale > 0.0 ? _WildsFadeScale : 1.0;
            float k = 1.0 - smoothstep(_FadeStart * sc, _FadeEnd * sc, distance(origin, GetCameraPositionWS()));
            return origin + (ws - origin) * k;
        }

        // Slow trunk sway plus a faster flutter, phase-shifted by the instance position so a forest never moves in lockstep.
        float3 WindOffset(float3 positionWS, float3 originWS, float weight)
        {
            float t = _Time.y;
            float ph = dot(originWS.xz, float2(0.071, 0.053));
            float sway = sin(t * 0.9 + ph) * 0.7 + sin(t * 2.3 + ph * 1.7) * 0.3;
            float flutter = sin(t * 5.1 + dot(positionWS.xz, float2(0.9, 1.3))) * 0.15;
            return float3(sway + flutter, 0, (sway * 0.6 - flutter)) * (_Wind * weight);
        }

        // Dithered LOD cross-fade. A tree is drawn by two LODs at once inside a distance band; each keeps a complementary
        // subset of the pixels (same screen-space noise, thresholds 1-k and 1-k), so together they cover every pixel once.
        // The distance is measured to the tree's origin: the whole tree fades as one.
        float LodKeep(float dist, float2 pixel)
        {
            float fin = _LodIn.y > _LodIn.x ? saturate((dist - _LodIn.x) / (_LodIn.y - _LodIn.x)) : 1.0;
            float fout = _LodOut.y > _LodOut.x ? saturate((dist - _LodOut.x) / (_LodOut.y - _LodOut.x)) : 0.0;
            float n = frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));   // interleaved gradient noise
            return min(n - (1.0 - fin), (1.0 - fout) - n);      // < 0 : discard
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            // alpha to coverage (the game always runs with MSAA 2x): leaf and blade edges get partial sample coverage instead
            // of a hard stair-stepped cut; where a driver ignores it, the clip below is a plain alpha test
            AlphaToMask On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma shader_feature_local _NORMALMAP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half3 aoFog : TEXCOORD3;          // ao, fog, tint variation
                float lodDist : TEXCOORD4;
            #if defined(_NORMALMAP)
                half4 tangentWS : TEXCOORD5;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                float3 origin = TransformObjectToWorld(float3(0, 0, 0));
                float3 ws = DistanceFade(TransformObjectToWorld(i.positionOS.xyz), origin);
                ws += WindOffset(ws, origin, i.color.a);
                o.positionWS = ws;
                o.lodDist = distance(origin, GetCameraPositionWS());
                o.positionCS = TransformWorldToHClip(ws);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.aoFog = half3(lerp(1.0h, i.color.r, _AOStrength), ComputeFogFactor(o.positionCS.z), i.color.g);
            #if defined(_NORMALMAP)
                o.tangentWS = half4(TransformObjectToWorldDir(i.tangentOS.xyz), i.tangentOS.w * GetOddNegativeScale());
            #endif
                return o;
            }

            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                // alpha sharpened to the pixel footprint around the cutoff: 0.5 exactly on the cutoff edge, 0..1 over ~1 pixel
                half cover = _Cutoff > 0.001h ? saturate((tex.a - _Cutoff) / max(fwidth(tex.a), 0.0001h) + 0.5h) : 1.0h;
                clip(cover - 0.25h);
                clip(LodKeep(i.lodDist, i.positionCS.xy));
                tex.rgb *= lerp(half3(1, 1, 1), lerp(_TintDark.rgb, _TintLight.rgb, i.aoFog.z), _TintVar);   // no two leaf clusters the same green
                half3 n = normalize(i.normalWS) * ((front || _FlipBackNormals < 0.5h) ? 1.0h : -1.0h);
            #if defined(_NORMALMAP)
                half3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BaseMap, i.uv), _BumpScale);
                half3 t = normalize(i.tangentWS.xyz); half3 b = cross(n, t) * i.tangentWS.w;
                n = normalize(nTS.x * t + nTS.y * b + nTS.z * n);
            #endif
                Light l = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                // wrapped diffuse: foliage cards light softly through, never flat black on the shadow side
                half ndl = saturate(dot(n, l.direction) * 0.6h + 0.4h);
                half ao = i.aoFog.x;
                half3 light = l.color * ndl * l.shadowAttenuation + SampleSH(n) * 0.9h;
                half3 col = tex.rgb * light * ao;
                if (_TransStrength > 0.001h)
                {
                    // light through the leaf: strongest when the sun is behind it as seen from the camera (ref: backlit canopy)
                    half3 toCam = normalize(GetCameraPositionWS() - i.positionWS);
                    half back = pow(saturate(dot(l.direction, -toCam)), _TransPower);
                    half lit = lerp(0.30h, 1.0h, l.shadowAttenuation);
                    half3 transCol = lerp(tex.rgb, _TransColor.rgb * tex.rgb * 2.2h, 0.45h);      // light through a leaf is paler and more yellow-green than the leaf itself
                    col += transCol * l.color * (back * lit * _TransStrength * ao * ao);
                }
                col += tex.rgb * WildsFire(i.positionWS, n) * lerp(1.0h, ao, 0.6h);     // campfire
                col = MixFog(col, i.aoFog.y);
                return half4(col, cover);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                float3 origin = TransformObjectToWorld(float3(0, 0, 0));
                float3 ws = TransformObjectToWorld(i.positionOS.xyz);
                ws += WindOffset(ws, origin, i.color.a);
                float3 nws = TransformObjectToWorldNormal(i.normalOS);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, nws, _LightDirection));
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = cs;
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }
    }
}
