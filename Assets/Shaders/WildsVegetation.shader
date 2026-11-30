Shader "Wilds/Vegetation"
{
    // Pines, saplings and ground cover. Vertex colour: r = baked ambient occlusion, a = wind sway weight.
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
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Cutoff;
            float _Wind;
            half _AOStrength;
            float _Cull;
            float _FadeStart;
            float _FadeEnd;
        CBUFFER_END

        // ground cover shrinks towards its root before it reaches the end of its draw radius: no popping
        float3 DistanceFade(float3 ws, float3 origin)
        {
            if (_FadeEnd <= 0) return ws;
            float k = 1.0 - smoothstep(_FadeStart, _FadeEnd, distance(origin, GetCameraPositionWS()));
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
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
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
                half2 aoFog : TEXCOORD3;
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
                o.positionCS = TransformWorldToHClip(ws);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.aoFog = half2(lerp(1.0h, i.color.r, _AOStrength), ComputeFogFactor(o.positionCS.z));
                return o;
            }

            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                clip(tex.a - _Cutoff);
                half3 n = normalize(i.normalWS) * (front ? 1.0h : -1.0h);
                Light l = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                // wrapped diffuse: foliage cards light softly through, never flat black on the shadow side
                half ndl = saturate(dot(n, l.direction) * 0.6h + 0.4h);
                half3 light = l.color * ndl * l.shadowAttenuation + SampleSH(n) * 0.9h;
                half3 col = tex.rgb * light * i.aoFog.x;
                col = MixFog(col, i.aoFog.y);
                return half4(col, 1);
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
