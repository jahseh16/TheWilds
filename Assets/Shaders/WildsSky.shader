Shader "Wilds/GradientSky"
{
    // Analytic sky dome: zenith -> horizon gradient whose horizon IS the fog colour (the sea and the far terrain melt into it),
    // a darker band below the horizon and a soft sun glow. One ALU-only pass.
    Properties
    {
        _Zenith("Zenith", Color) = (0.30, 0.52, 0.80, 1)
        _Horizon("Horizon (= fog colour)", Color) = (0.70, 0.79, 0.84, 1)
        _Ground("Below horizon", Color) = (0.52, 0.60, 0.64, 1)
        _SunDir("Sun direction (towards the sun)", Vector) = (0.4, 0.6, 0.5, 0)
        _SunColor("Sun glow", Color) = (1.0, 0.93, 0.78, 1)
        _HorizonSharp("Horizon sharpness", Float) = 2.2
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Zenith, _Horizon, _Ground, _SunColor;
                float4 _SunDir;
                float _HorizonSharp;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; };
            struct V { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };
            V vert(A i) { V o; o.positionCS = TransformObjectToHClip(i.positionOS.xyz); o.dir = i.positionOS.xyz; return o; }
            half4 frag(V i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float up = saturate(d.y);
                half3 col = lerp(_Horizon.rgb, _Zenith.rgb, pow(up, 1.0 / _HorizonSharp));
                col = d.y < 0 ? lerp(_Horizon.rgb, _Ground.rgb, saturate(-d.y * 6.0)) : col;
                float s = saturate(dot(d, normalize(_SunDir.xyz)));
                col += _SunColor.rgb * (pow(s, 900.0) * 3.0 + pow(s, 24.0) * 0.18 + pow(s, 4.0) * 0.06);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
