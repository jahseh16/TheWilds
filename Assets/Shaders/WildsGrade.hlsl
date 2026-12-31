// Final look shared by every Wilds shader (vegetation, terrain, water, sky, survivor), done inside the shaders: no URP
// Volume and no full-screen post-processing pass.
//  - height fog: an exponential layer of haze that lies in the valleys and over the water, on top of the distance fog, in
//    its own colour (_WildsMist). The sky takes the same mist (WildsSkyMist), so far trees and sky never show a seam;
//  - ACES filmic tonemapping (Narkowicz fit) with an exposure: highlights (sunlit leaves, the bright sky) roll off softly
//    instead of clipping.
// TimeOfDay sets the globals per moment of the day:
//   _WildsHeightFog  x = density at the base height (1/m), y = base height (m), z = falloff (m), w = max amount (0 = off)
//   _WildsTonemap    x = exposure, y = 1 on / 0 off, z = contrast (1 = none), w = saturation (1 = none)
#ifndef WILDS_GRADE_INCLUDED
#define WILDS_GRADE_INCLUDED
#include "WildsFire.hlsl"

// Trilight ambient: what Unity's SH holds for a sky/equator/ground gradient, without the 7-term SH polynomial per pixel
// (~5 ms on an Adreno 610 in the dense forest).
half3 WildsAmbient(half3 n)
{
    half up = saturate(n.y), down = saturate(-n.y);
    return lerp(lerp(_WildsAmbEq.rgb, _WildsAmbSky.rgb, up), _WildsAmbGnd.rgb, down);
}

// Amount of height fog (0..w) between the camera and a point: the mean density of the exponential profile along the ray.
// Call it per VERTEX where the mesh is dense enough (the result interpolates smoothly): it is the costly part of the grade.
half WildsHeightFog(float3 positionWS)
{
    if (_WildsHeightFog.w <= 0.0) return 0.0h;
    float3 cam = GetCameraPositionWS();
    float dist = distance(positionWS, cam);
    float k = 1.0 / max(_WildsHeightFog.z, 0.01);
    float h0 = max(cam.y - _WildsHeightFog.y, 0.0) * k;
    float h1 = max(positionWS.y - _WildsHeightFog.y, 0.0) * k;
    float dh = h1 - h0;
    float mean = abs(dh) > 1e-3 ? (exp(-h0) - exp(-h1)) / dh : exp(-h0);
    return (half)min(1.0 - exp(-_WildsHeightFog.x * mean * dist), _WildsHeightFog.w);
}

// The same mist in front of the sky and of the far mountains: the integral of the profile along a ray that never ends
// (iquilezles.org/articles/fog). Thick towards the horizon, thin overhead; nothing once the camera is above the layer.
half WildsSkyMist(float up)
{
    if (_WildsHeightFog.w <= 0.0) return 0.0h;
    float h0 = max(GetCameraPositionWS().y - _WildsHeightFog.y, 0.0) / max(_WildsHeightFog.z, 0.01);
    return (half)min(1.0 - exp(-_WildsHeightFog.x * _WildsHeightFog.z * exp(-h0) / max(up, 0.02)), _WildsHeightFog.w);
}

half3 WildsTonemap(half3 c)
{
    UNITY_BRANCH if (_WildsTonemap.y < 0.5) return c;
    half3 x = c * (half)_WildsTonemap.x;
    // contrast around mid grey (a power curve in linear = a straight contrast in log space, as grading tools do it before
    // the filmic curve) and saturation around the luminance: a few ALU, no extra pass
    half con = _WildsTonemap.z > 0.0 ? (half)_WildsTonemap.z : 1.0h, sat = _WildsTonemap.w > 0.0 ? (half)_WildsTonemap.w : 1.0h;
    x = 0.18h * pow(max(x * (1.0h / 0.18h), 1e-4h), con);
    half l = dot(x, half3(0.2126h, 0.7152h, 0.0722h));
    x = max(lerp(l.xxx, x, sat), 0.0h);
    return saturate((x * (2.51h * x + 0.03h)) / (x * (2.43h * x + 0.59h) + 0.14h));
}

// Thinner air higher up: the distance-fog factor shrinks with the altitude of the point, so the mountain keeps its shape and
// colour from far away while the forest floor keeps its haze. Multiplies URP's per-vertex fog factor (exp2: visibility
// exp(-(k d density)^2)).
float WildsAltitudeFog(float y)
{
    if (_WildsAltFog.y <= _WildsAltFog.x) return 1.0;
    return lerp(1.0, _WildsAltFog.z, smoothstep(_WildsAltFog.x, _WildsAltFog.y, y));
}

// After the distance fog: the height fog (precomputed amount), then the tonemap.
half3 WildsGrade(half3 colAfterFog, half heightFog)
{
    return WildsTonemap(lerp(colAfterFog, _WildsMist.rgb, heightFog));
}
#endif
