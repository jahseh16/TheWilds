Shader "Hidden/Wilds/ImpostorBake"
{
    // Editor only: the unlit colour of a tree (texture, tint and baked occlusion) for its impostor. The light is added
    // at run time by Wilds/Vegetation, so the day/night cycle still works.
    Properties
    {
        _BaseMap("Albedo", 2D) = "white" {}
        _BaseColor("Tint", Color) = (1, 1, 1, 1)
        _Cutoff("Alpha cutoff", Float) = 0
        _AOStrength("AO strength", Float) = 1
        _TintVar("Tint variation", Float) = 0
        _TintDark("Dark end", Color) = (0.8, 0.9, 0.78, 1)
        _TintLight("Light end", Color) = (1.12, 1.08, 0.8, 1)
        _SunScale("Sun on this material", Float) = 1
        _Cull("Cull", Float) = 0
    }
    SubShader
    {
        Pass
        {
            Cull [_Cull] ZWrite On ZTest LEqual
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _BaseMap;
            float4 _BaseColor, _TintDark, _TintLight;
            float _Cutoff, _AOStrength, _TintVar, _SunScale;

            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };

            v2f vert(appdata_full v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                o.color = v.color;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                float4 c = tex2D(_BaseMap, i.uv) * _BaseColor;
                if (_Cutoff > 0.001) clip(c.a - _Cutoff);
                c.rgb *= lerp(float3(1, 1, 1), lerp(_TintDark.rgb, _TintLight.rgb, i.color.g), _TintVar);
                c.rgb *= lerp(1.0, i.color.r, _AOStrength);
                c.rgb *= lerp(0.5, 1.0, _SunScale);         // bark stands in the shade of its own crown
                return float4(c.rgb, 1);
            }
            ENDCG
        }
    }
}
