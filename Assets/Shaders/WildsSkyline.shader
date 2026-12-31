Shader "Wilds/Skyline"
{
    // Distant snowy mountains: photo cards beyond the camera's far plane (URP-safe, one texture sample, no Camera Depth Texture).
    //  - the vertex shader pins the depth to the far plane, so the cards are never clipped by it and never cover anything that is
    //    in the world (own mountain, trees, terrain): they sit between the sky and everything else;
    //  - alpha clipping with a one-pixel antialiased edge. They draw after the opaques and the sky and before the water
    //    (Transparent-450), so depth priming does not need a prepass for them and hidden pixels are rejected early;
    //  - the photo is multiplied by the CURRENT light: the main light (sun or moon, partly desaturated) plus the sky ambient, both
    //    set by TimeOfDay. White by day, warm at sunrise and sunset, a navy silhouette at night. Nothing else has to drive it;
    //  - valley haze: the foot melts into unity_FogColor (= the sky's horizon colour), so the straight base is never visible.
    Properties
    {
        [NoScaleOffset] _BaseMap("Mountain (alpha = cut-out)", 2D) = "white" {}
        _Cutoff("Alpha cutoff", Range(0.05, 0.95)) = 0.5
        _SunAmount("Sun / moon light", Range(0, 2)) = 0.62
        _SunTint("How much of the sun's colour", Range(0, 1)) = 0.4
        _AmbientAmount("Sky ambient", Range(0, 2)) = 0.5
        _MoonAmount("Moonlight kept at night", Range(0, 1)) = 0.3
        _HazeBottom("Full haze below (m)", Float) = 0
        _HazeTop("Haze thins out up to (m)", Float) = 420
        _HazeMin("Haze left at the top", Range(0, 1)) = 0.2
    }
    SubShader
    {
        Tags { "Queue" = "Transparent-450" "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha, Zero One
            ZWrite Off ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half _Cutoff, _SunAmount, _SunTint, _AmbientAmount, _MoonAmount, _HazeMin;
                float _HazeBottom, _HazeTop;
            CBUFFER_END
            #include "WildsGrade.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            float _WildsUnderwater;                          // UnderwaterEffect: 1 while the camera is under the surface

            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float haze : TEXCOORD1; half3 light : TEXCOORD2; float3 dir : TEXCOORD3; };

            V vert(A i)
            {
                V o;
                float3 ws = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(ws);
                #if UNITY_REVERSED_Z
                    o.positionCS.z = 0.0;
                #else
                    o.positionCS.z = o.positionCS.w * 0.999999;
                #endif
                if (_WildsUnderwater > 0.5) o.positionCS = float4(0, 0, -10, 1);    // no mountains through the water
                o.uv = i.uv;
                o.dir = ws - GetCameraPositionWS();
                o.haze = (ws.y - _HazeBottom) / max(_HazeTop - _HazeBottom, 1.0);

                half3 sun = _MainLightColor.rgb, amb = unity_AmbientSky.rgb;
                sun = lerp(dot(sun, half3(0.2126, 0.7152, 0.0722)).xxx, sun, _SunTint);
                half day = smoothstep(0.008, 0.05, dot(amb, half3(0.2126, 0.7152, 0.0722)));   // 0 in deep night
                o.light = sun * (_SunAmount * lerp(_MoonAmount, 1.0, day)) + amb * _AmbientAmount;
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half a = saturate((t.a - _Cutoff) / max(fwidth(t.a), 0.02) + 0.5);
                clip(a - 0.01);
                half h = saturate(i.haze);
                half haze = lerp(1.0, _HazeMin, h * h * (3.0 - 2.0 * h));
                half3 col = lerp(t.rgb * i.light, (half3)unity_FogColor.rgb, haze);
                col = lerp(col, _WildsMist.rgb, WildsSkyMist(normalize(i.dir).y));
                return half4(WildsTonemap(col), a);
            }
            ENDHLSL
        }
    }
}
