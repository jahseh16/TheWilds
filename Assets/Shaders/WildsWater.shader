Shader "Wilds/LightWater"
{
    // Cheap lake water for low-end mobile GPUs: no depth texture, no opaque texture, no vertex displacement.
    // Shore depth comes from a mask baked once from the terrain heightmap (R = 1 at the waterline, 0 in deep water).
    Properties
    {
        _ShallowColor("Shallow colour", Color) = (0.28, 0.78, 0.74, 0.45)
        _DeepColor("Deep colour", Color) = (0.04, 0.22, 0.42, 0.92)
        _FoamColor("Foam colour", Color) = (0.95, 0.98, 1.0, 1.0)
        _ShoreMask("Shore mask (R)", 2D) = "black" {}
        _MaskRect("Mask rect (origin xz, size xz)", Vector) = (0, 0, 1, 1)
        _WaveScale("Wave scale", Float) = 1.0
        _WaveSpeed("Wave speed", Float) = 0.7
        _SpecPower("Specular power", Float) = 80
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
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

            TEXTURE2D(_ShoreMask);
            SAMPLER(sampler_ShoreMask);

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _FoamColor;
                float4 _MaskRect;
                float _WaveScale;
                float _WaveSpeed;
                float _SpecPower;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half fogFactor : TEXCOORD1;
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            // Three travelling sine waves; analytic gradient gives the normal without any texture.
            float3 WaveNormal(float2 p, float t)
            {
                float2 g = 0;
                float2 d1 = float2(0.80, 0.60);  float f1 = 1.9;  g += d1 * f1 * 0.050 * cos(dot(d1, p) * f1 + t * 1.3);
                float2 d2 = float2(-0.55, 0.83); float f2 = 3.1;  g += d2 * f2 * 0.030 * cos(dot(d2, p) * f2 + t * 1.9 + 1.7);
                float2 d3 = float2(0.35, -0.94); float f3 = 5.3;  g += d3 * f3 * 0.015 * cos(dot(d3, p) * f3 + t * 2.7 + 4.1);
                return normalize(float3(-g.x, 1.0, -g.y));
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = (i.positionWS.xz - _MaskRect.xy) / _MaskRect.zw;
                float shallow = SAMPLE_TEXTURE2D(_ShoreMask, sampler_ShoreMask, uv).r;
                float t = _Time.y * _WaveSpeed;

                float3 n = WaveNormal(i.positionWS.xz * _WaveScale, t);
                float3 v = normalize(GetCameraPositionWS() - i.positionWS);
                float fresnel = pow(1.0 - saturate(dot(n, v)), 3.0);

                half3 body = lerp(_DeepColor.rgb, _ShallowColor.rgb, shallow);
                half3 col = lerp(body, unity_FogColor.rgb, fresnel * 0.65);

                Light l = GetMainLight();
                float3 h = normalize(l.direction + v);
                col += l.color * pow(saturate(dot(n, h)), _SpecPower) * 0.6;

                // Foam hugging the waterline, rippling outward.
                float band = smoothstep(0.72, 0.96, shallow);
                float ripple = 0.55 + 0.45 * sin(i.positionWS.x * 2.1 + i.positionWS.z * 1.7 + t * 2.0 + shallow * 14.0);
                float foam = saturate(band * ripple);
                col = lerp(col, _FoamColor.rgb, foam * 0.8);

                float alpha = lerp(_DeepColor.a, _ShallowColor.a, shallow);
                alpha = saturate(alpha + foam * 0.4 + fresnel * 0.15);
                col = MixFog(col, i.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
