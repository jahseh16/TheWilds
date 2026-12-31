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
        _FlipBackNormals("Flip back faces", Float) = 0
        _Depth("Front z, 1 / depth, how much the far side darkens", Vector) = (0, 1, 0, 0)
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
            float4 _Depth;

            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; float z : TEXCOORD1; };

            v2f vert(appdata_full v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                o.color = v.color;
                o.z = v.vertex.z;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                float4 c = tex2D(_BaseMap, i.uv) * _BaseColor;
                if (_Cutoff > 0.001) clip(c.a - _Cutoff);
                c.rgb *= lerp(float3(1, 1, 1), lerp(_TintDark.rgb, _TintLight.rgb, i.color.g), _TintVar);
                c.rgb *= lerp(1.0, i.color.r, _AOStrength);
                c.rgb *= lerp(0.5, 1.0, _SunScale);         // bark stands in the shade of its own crown
                // leaves seen through the gaps, at the back of the crown, are in its shade: gives the flat picture its depth
                c.rgb *= 1.0 - _Depth.z * smoothstep(0.35, 1.0, (i.z - _Depth.x) * _Depth.y);
                return float4(c.rgb, 1);
            }
            ENDCG
        }

        // Normals in the frame of the quad (x right, y up, z towards the camera), encoded 0..1.
        Pass
        {
            Cull [_Cull] ZWrite On ZTest LEqual
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _BaseMap;
            float4 _BaseColor;
            float _Cutoff, _FlipBackNormals;

            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 n : TEXCOORD1; };

            v2f vert(appdata_full v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                o.n = v.normal;
                return o;
            }

            float4 frag(v2f i, float face : VFACE) : SV_Target
            {
                if (_Cutoff > 0.001) clip(tex2D(_BaseMap, i.uv).a * _BaseColor.a - _Cutoff);
                float3 n = normalize(i.n);
                if (_FlipBackNormals > 0.5 && face < 0) n = -n;
                n = normalize(float3(n.xy, max(-n.z, 0.12)));      // the camera looks along +z
                return float4(n * 0.5 + 0.5, 1);
            }
            ENDCG
        }
    }
}
