Shader "Hidden/Wilds/Underwater Screen"
{
    // Screen part of the underwater look, run by UnderwaterPass only while the camera is submerged:
    //  pass 0 - copy of the image at half resolution (4 bilinear taps = a 4 x 4 box);
    //  pass 1 - back to the screen: 5-tap blur, a slow refraction sway, water tint and darker corners.
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        half4 _UwTint;          // rgb = tint, a = amount
        float4 _UwParams;       // x = blur radius (half-res texels), y = sway (fraction of the screen), z = vignette, w = fade in
        half3 S(float2 uv) { return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb; }
        ENDHLSL
        Pass
        {
            Name "Downsample"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment frag
            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord, o = _BlitTexture_TexelSize.xy;
                return half4((S(uv + float2(-o.x, -o.y)) + S(uv + float2(o.x, -o.y)) + S(uv + float2(-o.x, o.y)) + S(uv + o)) * 0.25h, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Underwater"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment frag
            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord; float t = _Time.y;
                float2 sway = float2(sin(uv.y * 11.0 + t * 1.3) + 0.5 * sin(uv.y * 23.0 - t * 1.9),
                                     cos(uv.x * 9.0 + t * 1.1) + 0.5 * cos(uv.x * 19.0 - t * 1.6));
                float2 c = uv * 2.0 - 1.0;
                sway *= saturate((1.0 - c * c) * 6.0);                       // nothing is pulled in from outside the screen
                uv += sway * _UwParams.y * _UwParams.w;
                float2 o = _BlitTexture_TexelSize.xy * _UwParams.x * _UwParams.w;
                half3 col = S(uv) * 0.28h + (S(uv + float2(-o.x, -o.y)) + S(uv + float2(o.x, -o.y)) + S(uv + float2(-o.x, o.y)) + S(uv + o)) * 0.18h;
                half l = dot(col, half3(0.2126h, 0.7152h, 0.0722h));
                col = lerp(col, _UwTint.rgb * (l * 1.6h + 0.02h), _UwTint.a * _UwParams.w);
                col *= 1.0h - (half)(dot(c, c) * 0.5 * _UwParams.z * _UwParams.w);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
