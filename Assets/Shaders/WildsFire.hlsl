// Campfire light shared by the hand-written Wilds shaders (vegetation, survivor).
// Instanced trees and ground cover are drawn with Graphics.RenderMeshInstanced, which carries no per-object light list, so a
// URP additional light would never reach them. TimeOfDay/FireFlicker publish the nearest lit fire as two globals instead:
//   _WildsFirePos   xyz = world position of the flame, w = 1 / range^2
//   _WildsFireColor rgb = colour * intensity (black when no fire is near)
// The terrain (URP Terrain Lit) still receives the real point light through the pipeline.
#ifndef WILDS_FIRE_INCLUDED
#define WILDS_FIRE_INCLUDED
CBUFFER_START(WildsGlobals)
    float4 _WildsFirePos;
    half4 _WildsFireColor;
    float _WildsFadeScale;       // quality preset scale of every distance fade (0 = unset = 1)
    float4 _WildsHeightFog;      // WildsGrade.hlsl: density, base height, falloff, max amount (0 = off)
    float4 _WildsTonemap;        // WildsGrade.hlsl: exposure, on
    float4 _WildsAltFog;         // WildsGrade.hlsl: altitude fog - start height, end height, factor at the end (0,0,0 = off)
    float4 _WildsFarRock_ST;     // far terrain rock detail: 1/tile (m), strength, 1/mean luminance of the texture
    half4 _WildsMist;            // WildsGrade.hlsl: colour of the height fog (linear), set by TimeOfDay
    half4 _WildsAmbSky, _WildsAmbEq, _WildsAmbGnd;   // trilight ambient (linear), set by TimeOfDay: replaces the per-pixel SampleSH
CBUFFER_END

half3 WildsFire(float3 positionWS, half3 normalWS)
{
    float3 d = _WildsFirePos.xyz - positionWS;
    float d2 = dot(d, d);
    half att = saturate(1.0 - d2 * _WildsFirePos.w);
    att *= att * rcp(1.0 + 0.22 * d2);      // bright next to the flames, soft tail: inverse square, bounded at the source
    half ndl = saturate(dot(normalWS, d * rsqrt(max(d2, 1e-4))) * 0.6 + 0.4);   // wrapped: leaves and grass glow on the far side too
    return _WildsFireColor.rgb * (att * ndl);
}
#endif
