Shader "Hidden/Wilds/Menu Blur"
{
    // Blur of the moving forest behind the entry menus, run by MenuBlurPass only while one of them is open.
    // Dual filtering (M. Bjorge, "Bandwidth-efficient rendering", SIGGRAPH 2015): the image goes down to 1/2, 1/4 and 1/8 and
    // comes back up; almost all the work is on very few pixels.  pass 0 - down (5 taps), pass 1 - up (8 taps)
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        half3 S(float2 uv) { return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb; }
        ENDHLSL
        Pass
        {
            Name "Down"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment frag
            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord, o = _BlitTexture_TexelSize.xy;
                return half4((S(uv) * 4.0h + S(uv - o) + S(uv + o) + S(uv + float2(o.x, -o.y)) + S(uv + float2(-o.x, o.y))) * 0.125h, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Up"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment frag
            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord, o = _BlitTexture_TexelSize.xy * 0.5;
                half3 c = S(uv + float2(-o.x * 2.0, 0)) + S(uv + float2(o.x * 2.0, 0)) + S(uv + float2(0, o.y * 2.0)) + S(uv + float2(0, -o.y * 2.0));
                c += (S(uv - o) + S(uv + o) + S(uv + float2(o.x, -o.y)) + S(uv + float2(-o.x, o.y))) * 2.0h;
                return half4(c / 12.0h, 1);
            }
            ENDHLSL
        }
    }
}
