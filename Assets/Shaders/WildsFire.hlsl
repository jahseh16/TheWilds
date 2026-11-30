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
CBUFFER_END

half3 WildsFire(float3 positionWS, half3 normalWS)
{
    float3 d = _WildsFirePos.xyz - positionWS;
    float d2 = dot(d, d);
    half att = saturate(1.0 - d2 * _WildsFirePos.w);
    att *= att;
    half ndl = saturate(dot(normalWS, d * rsqrt(max(d2, 1e-4))) * 0.6 + 0.4);   // wrapped: leaves and grass glow on the far side too
    return _WildsFireColor.rgb * (att * ndl);
}
#endif
