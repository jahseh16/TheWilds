Shader "Wilds/Vegetation"
{
    // Trees, saplings and ground cover. Vertex colour: r = baked ambient occlusion, g = per-cluster tint variation (used when
    // _TintVar > 0), a = wind sway weight. Optional bark normal map (_NORMALMAP, needs mesh tangents).
    // Alpha-clipped, double sided, GPU-instancing ready, main-light shadows, fog, depth prepass. Cheap Lambert lighting for mobile.
    Properties
    {
        _BaseMap("Albedo (RGBA)", 2D) = "white" {}
        _BaseColor("Tint", Color) = (1, 1, 1, 1)
        _SunScale("Direct sun on this material (bark < 1: it stands in the shade of the crowns)", Range(0, 1)) = 1
        _Wrap("Light wrap (0 = hard Lambert, more form)", Range(0, 0.6)) = 0.4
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
        _GrassWiden("Solid grass: blade widening per metre", Float) = 0
        [Toggle(_WILDS_SHADE_MASK)] _UseShadeMask("Darken under the trees (forest mask of the terrain)", Float) = 0
        [NoScaleOffset] _ShadeMask("Forest mask (R)", 2D) = "black" {}
        _ShadeRect("Forest mask area (x0, z0, 1 / size x, 1 / size z)", Vector) = (0, 0, 0, 0)
        [Toggle(_WILDS_BILLBOARD)] _Billboard("Impostor quad that turns to the camera", Float) = 0
        [Toggle(_RECEIVE_SHADOWS_OFF)] _NoReceive("Do not receive shadows (bark, wood and leaves stay evenly lit; shadows fall only on the ground)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "WildsGrade.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);
        TEXTURE2D(_ShadeMask); SAMPLER(sampler_ShadeMask);
        half _WildsMoon;                // TimeOfDay: 1 while the light is the moon (0 = sun, and wherever nobody sets it)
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
            float _GrassWiden;
            half _SunScale;
            half _Wrap;
            float4 _ShadeRect;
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

        float _WildsZoom;               // scope magnification (TreeField.SetZoom): LOD bands are measured that much closer
        float LodDistance(float3 origin) { return distance(origin, GetCameraPositionWS()) / max(_WildsZoom, 1.0); }

        // Axes of an impostor quad: it stands on its root and turns about the vertical towards the camera; half are mirrored.
        void BillboardAxes(float3 origin, out float3 right, out float3 toCam)
        {
            toCam = GetCameraPositionWS() - origin;
            toCam.y = 0;
            toCam = normalize(toCam + float3(0, 0, 1e-4));
            right = cross(float3(0, 1, 0), -toCam);
            if (frac(origin.x * 0.37 + origin.z * 0.71) > 0.5) right = -right;
        }

        // World position of a vertex: shared by the depth prepass and the colour pass, which must produce bit-identical depth
        // (URP depth priming draws the colour pass with ZTest Equal).
        // Solid grass (_WILDS_SOLID): a blade thinner than a pixel would shimmer without MSAA, so far blades are widened along
        // their side vector (tangent.xyz = half-width side, w = which edge, 0 at the tip).
        float3 VegetationPositionWS(float3 positionOS, float4 tangentOS, float windWeight, out float3 origin)
        {
            origin = TransformObjectToWorld(float3(0, 0, 0));
        #if defined(_WILDS_BILLBOARD)
            float3 right, toCam;
            BillboardAxes(origin, right, toCam);
            float size = length(TransformObjectToWorldDir(float3(0, 1, 0), false));     // uniform instance scale
            return origin + (right * positionOS.x + float3(0, positionOS.y, 0)) * size;
        #else
            float3 ws = TransformObjectToWorld(positionOS);
        #if defined(_WILDS_SOLID)
            float widen = distance(origin, GetCameraPositionWS()) * _GrassWiden;
            ws += TransformObjectToWorldDir(tangentOS.xyz, false) * (tangentOS.w * widen);
        #endif
            ws = DistanceFade(ws, origin);
            return ws + WindOffset(ws, origin, windWeight);
        #endif
        }

        // Alpha test sharpened to the pixel footprint: 0.5 exactly on the cutoff edge, 0..1 over ~1 pixel. Same in both passes.
        half AlphaCover(half a)
        {
            return _Cutoff > 0.001h ? saturate((a - _Cutoff) / max(fwidth(a), 0.0001h) + 0.5h) : 1.0h;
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
            #pragma instancing_options assumeuniformscaling      // one matrix per plant instead of two: twice as many per draw
            #pragma multi_compile_fog
            // hard shadows only: they are filtered by the hardware (bilinear PCF). URP's soft shadows on Android pick their
            // quality with a dynamic branch that compiles all three filters into every pixel shader (~100 ms/frame on Adreno 610)
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma shader_feature_local _NORMALMAP
            // with depth priming the colour pass runs with ZTest Equal after an alpha-tested depth prepass: the cut-out is
            // already in the depth buffer, and a discard here would only stop the GPU from rejecting hidden leaves early
            #pragma multi_compile _ WILDS_DEPTH_PRIMED
            #pragma shader_feature_local_vertex _WILDS_BILLBOARD
            #pragma shader_feature_local _WILDS_SOLID
            #pragma shader_feature_local_fragment _RECEIVE_SHADOWS_OFF
            #pragma shader_feature_local_vertex _WILDS_SHADE_MASK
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
                half4 aoFog : TEXCOORD3;          // ao, fog, tint variation, height fog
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
                float3 origin;
                float3 ws = VegetationPositionWS(i.positionOS.xyz, i.tangentOS, i.color.a, origin);
                o.positionWS = ws;
                o.lodDist = LodDistance(origin);
                precise float4 cs = TransformWorldToHClip(ws);      // same bits in the depth prepass and here, or ZTest Equal drops the tree
                o.positionCS = cs;
            #if defined(_WILDS_BILLBOARD)
                float3 right, toCam;
                BillboardAxes(origin, right, toCam);
            #if defined(_NORMALMAP)
                o.normalWS = toCam;             // the baked normals of the real tree (TreeImpostors) are in the quad's own frame
            #else
                o.normalWS = right * i.normalOS.x + float3(0, i.normalOS.y, 0) + toCam * i.normalOS.z;
            #endif
            #else
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
            #endif
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.aoFog = half4(lerp(1.0h, i.color.r, _AOStrength), ComputeFogFactor(o.positionCS.z) * WildsAltitudeFog(ws.y), i.color.g, WildsHeightFog(ws));
            #if defined(_WILDS_SHADE_MASK)
                // the ground is darkened by the same mask (WildsForest in the terrain shader): without it the grass glowed under the
                // spruces. Read once per vertex, at the root: the whole plant gets one value.
                o.aoFog.x *= 1.0h - 0.5h * SAMPLE_TEXTURE2D_LOD(_ShadeMask, sampler_ShadeMask, (origin.xz - _ShadeRect.xy) * _ShadeRect.zw, 0).r;
            #endif
            #if defined(_NORMALMAP)
            #if defined(_WILDS_BILLBOARD)
                o.tangentWS = half4(right, dot(cross(toCam, right), float3(0, 1, 0)) > 0.0 ? 1.0 : -1.0);     // mirrored trees keep "up" up
                o.aoFog.z = frac(dot(origin.xz, float2(0.137, 0.291)));                                          // no two far trees the same green
            #else
                o.tangentWS = half4(TransformObjectToWorldDir(i.tangentOS.xyz), i.tangentOS.w * GetOddNegativeScale());
            #endif
            #endif
                return o;
            }

            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
            #if !defined(WILDS_DEPTH_PRIMED) && !defined(_WILDS_SOLID)
                clip(AlphaCover(tex.a) - 0.25h);
                clip(LodKeep(i.lodDist, i.positionCS.xy));
            #endif
                tex.rgb *= lerp(half3(1, 1, 1), lerp(_TintDark.rgb, _TintLight.rgb, i.aoFog.z), _TintVar);   // no two leaf clusters the same green
                bool frontSide = front || _FlipBackNormals < 0.5h;
                half3 n = normalize(i.normalWS) * (frontSide ? 1.0h : -1.0h);
            #if defined(_NORMALMAP)
                half3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BaseMap, i.uv), _BumpScale);
                half3 t = normalize(i.tangentWS.xyz); half3 b = cross(n, t) * i.tangentWS.w;
                n = normalize(nTS.x * t + nTS.y * b + nTS.z * n);
            #endif
            #if defined(_RECEIVE_SHADOWS_OFF)
                Light l = GetMainLight();
            #else
                Light l = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
            #endif
                // wrapped diffuse: foliage cards light softly through, never flat black on the shadow side
                half ndl = saturate(dot(n, l.direction) * (1.0h - _Wrap) + _Wrap);
                half ao = i.aoFog.x;
                half3 light = l.color * (ndl * l.shadowAttenuation * _SunScale) + WildsAmbient(n) * 0.9h;
                half3 col = tex.rgb * light * ao;
                if (_TransStrength > 0.001h && _WildsMoon < 0.5h)      // moonlight is too weak to shine through a leaf
                {
                    // light through the leaf: strongest when the sun is behind it as seen from the camera (ref: backlit canopy)
                    half3 toCam = normalize(GetCameraPositionWS() - i.positionWS);
                    half back = pow(saturate(dot(l.direction, -toCam)), _TransPower);
                    half lit = lerp(0.30h, 1.0h, l.shadowAttenuation);
                    half3 transCol = lerp(tex.rgb, _TransColor.rgb * tex.rgb * 2.2h, 0.45h);      // light through a leaf is paler and more yellow-green than the leaf itself
                    col += transCol * l.color * (back * lit * _TransStrength * ao * ao);
                }
                col += tex.rgb * WildsFire(i.positionWS, n) * lerp(1.0h, ao, 0.6h);     // campfire
                col = WildsGrade(MixFog(col, i.aoFog.y), i.aoFog.w);
                return half4(col, 1.0h);
            }
            ENDHLSL
        }

        // Depth prepass (URP depth priming): leaves and blades are alpha-tested once here, so the colour pass shades each
        // pixel of overlapping foliage only once (it runs with ZTest Equal after this).
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling      // one matrix per plant instead of two: twice as many per draw
            #pragma shader_feature_local_vertex _WILDS_BILLBOARD
            #pragma shader_feature_local _WILDS_SOLID

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float lodDist : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                float3 origin;
                float3 ws = VegetationPositionWS(i.positionOS.xyz, i.tangentOS, i.color.a, origin);
                o.lodDist = LodDistance(origin);
                precise float4 cs = TransformWorldToHClip(ws);      // same bits in the depth prepass and here, or ZTest Equal drops the tree
                o.positionCS = cs;
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                return o;
            }

            half frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
            #if !defined(_WILDS_SOLID)      // solid grass: no discard, the GPU rejects hidden blades early
                half a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a;
                clip(AlphaCover(a) - 0.25h);
                clip(LodKeep(i.lodDist, i.positionCS.xy));
            #endif
                return i.positionCS.z;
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
            #pragma instancing_options assumeuniformscaling      // one matrix per plant instead of two: twice as many per draw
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
                float3 ws = TransformObjectToWorld(i.positionOS.xyz);
                // no wind in the shadow map: the crowns sway in colour, their shadow on the ground stays perfectly still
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
                clip(AlphaCover(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a) - 0.25h);    // the same cut-out as the colour pass
                return 0;
            }
            ENDHLSL
        }
    }
}
