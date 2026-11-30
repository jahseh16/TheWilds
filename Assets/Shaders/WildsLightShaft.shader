Shader "Wilds/LightShaft"
{
    // Sun shafts between the crowns: additive quads (built by LightShafts.cs), soft across their width, fading out where they
    // meet the ground and up into the canopy, with faint streaks. Vertex colour: g = per-shaft phase, a = per-shaft strength.
    // Fog fades them to nothing with distance. ALU only, no textures, no depth texture needed.
    Properties
    {
        _Color("Light colour", Color) = (1.0, 0.86, 0.62, 1)
        _Intensity("Intensity", Float) = 0.30
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Shafts"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Intensity;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; half fog : TEXCOORD1; };

            V vert(A i)
            {
                V o;
                float3 ws = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(ws);
                o.uv = i.uv; o.color = i.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                half across = 1.0h - abs(i.uv.x * 2.0h - 1.0h);
                across = across * across * (3.0h - 2.0h * across);
                half along = smoothstep(0.0h, 0.22h, i.uv.y) * (1.0h - smoothstep(0.55h, 1.0h, i.uv.y));
                half streak = 0.72h + 0.28h * sin(i.uv.x * 17.0h + i.color.g * 40.0h);
                half a = across * along * streak * i.color.a * _Intensity;
                half3 col = MixFogColor(_Color.rgb * a, half3(0, 0, 0), i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
