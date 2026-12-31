Shader "Wilds/GradientSky"
{
    // Procedural day/night sky driven every frame by TimeOfDay, with moving clouds (WildsClouds.hlsl, driven by SkyClouds):
    //  - zenith -> horizon gradient. The horizon colour IS the fog colour, and everything below the horizon is that same colour,
    //    so the sea (which fades into the fog) and the far island meet the sky without a seam;
    //  - a twilight band (sunrise pink/gold, sunset orange) hugging the horizon around the sun, fading to ZERO exactly at the
    //    horizon so the fog/sea line stays clean;
    //  - sun glow and disc, a moon disc with soft craters and a halo, and procedural twinkling stars that fade in at night.
    Properties
    {
        _Zenith("Zenith", Color) = (0.30, 0.52, 0.80, 1)
        _Horizon("Horizon (= fog colour)", Color) = (0.70, 0.79, 0.84, 1)
        _Ground("Below horizon (= fog colour)", Color) = (0.70, 0.79, 0.84, 1)
        _SunDir("Sun direction (towards the sun)", Vector) = (0.4, 0.6, 0.5, 0)
        _SunColor("Sun colour", Color) = (1.0, 0.93, 0.78, 1)
        _GlowColor("Twilight band (rgb) and strength (a)", Color) = (1, 0.5, 0.2, 0)
        _MoonDir("Moon direction (towards the moon)", Vector) = (-0.4, -0.6, -0.5, 0)
        _MoonColor("Moon colour", Color) = (0.78, 0.84, 1.0, 1)
        _NightAmount("Night (0 day .. 1 night)", Range(0, 1)) = 0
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
            #include "WildsGrade.hlsl"
            #include "WildsClouds.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Zenith, _Horizon, _Ground, _SunColor, _GlowColor, _MoonColor;
                float4 _SunDir, _MoonDir;
                half _NightAmount;
                float _HorizonSharp;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; };
            struct V { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };
            V vert(A i) { V o; o.positionCS = TransformObjectToHClip(i.positionOS.xyz); o.dir = i.positionOS.xyz; return o; }

            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }
            float Hash21(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }
            float VNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash21(i), Hash21(i + float2(1, 0)), f.x), lerp(Hash21(i + float2(0, 1)), Hash21(i + float2(1, 1)), f.x), f.y);
            }

            half4 frag(V i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float up = d.y;
                float3 sd = normalize(_SunDir.xyz);
                float3 md = normalize(_MoonDir.xyz);

                // gradient; below the horizon the colour is exactly the fog colour
                half3 col = lerp(_Horizon.rgb, _Zenith.rgb, pow(saturate(up), 1.0 / _HorizonSharp));
                col = up < 0 ? lerp(_Horizon.rgb, _Ground.rgb, saturate(-up * 6.0)) : col;

                // twilight band: strongest a few degrees above the horizon on the sun's side, zero at the horizon itself
                float2 hs = normalize(sd.xz + 1e-4), hd = normalize(d.xz + 1e-4);
                float side = pow(saturate(dot(hd, hs) * 0.5 + 0.5), 3.0);
                float band = smoothstep(0.0, 0.07, up) * (1.0 - smoothstep(0.07, 0.50, up));
                col += _GlowColor.rgb * (_GlowColor.a * band * side);
                col = WildsSunsetHaze(col, _Zenith.rgb, (half)up, (half)side);
                half3 haze = lerp(lerp(_Horizon.rgb, col, 0.5h), col, _WildsCloudHaze.a);          // what the distant clouds melt into

                // sun: wide glow, tight halo and a hard disc; hidden as it sinks under the horizon
                float s = saturate(dot(d, sd));
                float sunVis = saturate(up * 10.0 + 0.6);
                col += _SunColor.rgb * ((pow(s, 24.0) * 0.20 + pow(s, 4.0) * 0.06 + pow(s, 900.0) * 1.5) * sunVis);
                col = lerp(col, _SunColor.rgb * 1.6, smoothstep(0.99965, 0.99985, s) * sunVis);

                // night: stars (3-D cell hash, so they do not stretch at the zenith), then the moon on top
                half night = _NightAmount;
                if (night > 0.01 && up > -0.02)
                {
                    float3 sp = d * 85.0;
                    float3 cell = floor(sp);
                    float h = Hash31(cell);
                    float3 f = frac(sp) - 0.5 + (float3(Hash31(cell + 7.1), Hash31(cell + 13.7), Hash31(cell + 3.9)) - 0.5) * 0.4;
                    float star = step(0.983, h) * smoothstep(0.30, 0.0, length(f));
                    star *= 0.55 + 0.45 * sin(_Time.y * (1.5 + h * 3.0) + h * 60.0);          // twinkle
                    star *= lerp(0.5, 1.0, frac(h * 91.7));                                      // brightness variety
                    col += half3(0.85, 0.90, 1.0) * star * night * saturate(up * 5.0) * 1.6;

                    float m = dot(d, md);
                    float3 t1 = normalize(cross(md, float3(0, 1, 0)));
                    float3 t2 = cross(md, t1);
                    float2 mp = float2(dot(d, t1), dot(d, t2)) / 0.030;                         // 0.030 rad = moon radius
                    float disc = smoothstep(0.99955, 0.99970, m);
                    float shade = 0.72 + 0.28 * VNoise(mp * 3.1 + 5.3) * (0.6 + 0.4 * VNoise(mp * 8.0));
                    half moonVis = saturate(md.y * 8.0 + 0.4) * saturate(night * 1.5);
                    col += _MoonColor.rgb * pow(saturate(m), 140.0) * 0.13 * moonVis;           // halo
                    col = lerp(col, _MoonColor.rgb * shade * 1.15, disc * moonVis);
                }
                UNITY_BRANCH if (_WildsCloudLight.a > 0.01h) col = WildsClouds(col, haze, d);                     // in front of the sun, the moon and the stars
                col = lerp(col, _WildsMist.rgb, WildsSkyMist(up));      // the forest mist hides the open sky
                return half4(WildsTonemap(col), 1);
            }
            ENDHLSL
        }
    }
}
