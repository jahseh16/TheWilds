Shader "Wilds/SeaLife"
{
    // Fish and sea animals (FishField): one static mesh per species, GPU instanced, no skeleton and no shadows. The swimming is
    // done here, in the vertex shader: a wave that runs from the head to the tail and grows towards it.
    //
    // Drawn AFTER the water (Transparent-9, the water is Transparent-10) and blended over it with what the water lets through:
    // the water shaders have no scene depth and their opacity is that of the river bed, so a fish drawn before them would be
    // hidden by a pool that is 1 m deep although it swims 20 cm under the surface. In the transparent queue nothing of this goes
    // through URP's depth prepass, so with Depth Priming forced there is no second pass whose vertices would have to match.
    Properties
    {
        [NoScaleOffset] _BaseMap("Albedo", 2D) = "white" {}
        _BaseColor("Tint", Color) = (1, 1, 1, 1)
        _WaterColor("Colour of the water over it", Color) = (0.1, 0.12, 0.09, 1)
        _Murk("Murkiness (1/m)", Float) = 1.6
        _Sway("Sway of the tail (fraction of the length)", Float) = 0.09
        _Waves("Waves along the body", Float) = 0.9
        [Toggle] _Vertical("Tail moves up and down (whales, dolphins)", Float) = 0
        _Flap("Wing beat (fraction of the span)", Float) = 0
        _HalfLength("Half length of the mesh (m)", Float) = 0.21
        _HalfSpan("Half width of the mesh (m)", Float) = 0.05
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-9" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "WildsGrade.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            half _WildsUnderwater;                     // 1 while the main camera is under water (WildsWater)

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _WaterColor;
                float _Murk, _Sway, _Waves, _Vertical, _Flap, _HalfLength, _HalfSpan;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(PerFish)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Swim)      // x = phase of the stroke (rad), y = strength, z = water level (m), w = fade 0..1
            UNITY_INSTANCING_BUFFER_END(PerFish)

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; half3 normalWS : TEXCOORD2;
                half4 color : TEXCOORD3; half4 fog : TEXCOORD4;          // fog, height fog, metres under the surface, fade
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                float4 swim = UNITY_ACCESS_INSTANCED_PROP(PerFish, _Swim);
                float3 p = i.positionOS.xyz; float3 n = i.normalOS;
                float along = saturate(0.5 - p.z / (2.0 * _HalfLength));          // 0 at the snout, 1 at the tip of the tail
                float mask = along * along;                                       // the head hardly moves
                float w = swim.x - along * _Waves * 6.2832;
                float amp = _Sway * 2.0 * _HalfLength * swim.y;
                float bend = sin(w) * mask * amp;
                float slope = (2.0 * along * sin(w) - mask * _Waves * 6.2832 * cos(w)) * amp / (2.0 * _HalfLength);   // d bend / d along, in m per m
                if (_Vertical > 0.5) { p.y += bend; n.z += slope * n.y; }
                else { p.x += bend; n.z += slope * n.x; }
                float side = abs(p.x) / _HalfSpan;
                p.y += sin(swim.x - side * 1.1) * side * side * _Flap * _HalfSpan * swim.y;

                o.positionWS = TransformObjectToWorld(p);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(n);
                o.uv = i.uv; o.color = i.color;
                o.fog = half4(ComputeFogFactor(o.positionCS.z), WildsHeightFog(o.positionWS), swim.z - o.positionWS.y, swim.w);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * i.color.rgb * _BaseColor.rgb;
                half3 n = normalize(i.normalWS);
                half3 V = normalize(GetCameraPositionWS() - i.positionWS);
                Light l = GetMainLight();
                half3 ambient = WildsAmbient(n);
                half3 lit = albedo * (l.color * saturate(dot(n, l.direction) * 0.8h + 0.2h) + ambient);
                float deep = max(i.fog.z, 0.0);
                half wet = saturate(i.fog.z * 12.0);                             // 0 in the air (a fin, a leap), 1 under the surface
                half gloss = pow(saturate(dot(n, normalize(l.direction + V))), 48.0h) * (1.0h - wet);
                lit += l.color * gloss * 0.35h;

                half alpha = 1.0h;
                if (_WildsUnderwater < 0.5h)
                {
                    // seen from the air: the light loses colour on its way down and up, and at a low angle the surface mirrors the sky
                    half up = max(V.y, 0.12h);
                    half through = exp(-deep * _Murk * (0.5h + 0.5h / up));
                    half mirror = pow(1.0h - up, 4.0h);
                    half3 water = _WaterColor.rgb * (ambient + l.color * 0.5h);
                    lit = lerp(lit, water, wet * (1.0h - through) * 0.7h);
                    alpha = lerp(1.0h, through * (1.0h - mirror * 0.9h), wet);
                }
                half3 col = WildsGrade(MixFog(lit, i.fog.x), i.fog.y);
                return half4(col, alpha * i.fog.w);
            }
            ENDHLSL
        }
    }
}
