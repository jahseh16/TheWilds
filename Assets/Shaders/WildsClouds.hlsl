// Moving clouds for the sky dome, as 2D layers (no volumes, no ray-marching): 4 reads of ONE tileable map.
//  - the view ray is intersected with a curved shell, so the clouds shrink towards the horizon but never to infinity (no shimmer);
//  - the shape is the sum of layers that drift at different speeds and is then cut by a threshold: clouds do not only slide,
//    they grow, join and dissolve;
//  - light: the density is read again a step towards the sun (self-shadow), and thin parts let the sun through (gold rims, bright
//    veils around the sun, grey hearts away from it);
//  - near the horizon they melt into the haze, so the sea / fog line stays clean.
// SkyClouds.cs sets the globals. Without it the opacity is 0 and nothing is drawn.
#ifndef WILDS_CLOUDS_INCLUDED
#define WILDS_CLOUDS_INCLUDED

TEXTURE2D(_WildsCloudMap); SAMPLER(sampler_WildsCloudMap);     // R billowy base, G fine billows, B high wisps
float4 _WildsCloudWindA;      // xy drift of the base, zw drift of the fine billows (repeats, wrapped to 0..1)
float4 _WildsCloudWindB;      // xy drift of the large banks and the wisps
float4 _WildsCloudShape;      // x threshold, y 1 / edge softness, z scale, w fine detail
float4 _WildsCloudSun;        // xyz towards the sun (or the moon at night), w self-shadow
half4 _WildsCloudLight;       // rgb lit side, a opacity
half4 _WildsCloudShade;       // rgb shaded heart, a amount of high wisps
half4 _WildsCloudGlow;        // rgb light passing through (already multiplied by its strength)

half4 _WildsCloudHaze;        // rgb haze band over the horizon at sunset (sun side), a amount

#define CLOUD_SHELL 6.0       // radius of the shell in cloud heights: 1 overhead, 3.6 at the horizon

float2 WildsCloudPlane(float3 d)
{
    float b = CLOUD_SHELL * max(d.y, 0.0);
    return d.xz * (sqrt(b * b + 2.0 * CLOUD_SHELL + 1.0) - b);
}

// Sunset haze over the horizon: golden on the sun's side, the dim zenith grey on the other. 0 at the horizon itself, where the sky must be the fog colour.
half3 WildsSunsetHaze(half3 sky, half3 zenith, half up, half side)
{
    half k = smoothstep(0.0h, 0.19h, up) * (1.0h - 0.75h * smoothstep(0.12h, 0.60h, up));
    return lerp(sky, lerp(zenith * 0.85h, _WildsCloudHaze.rgb, 0.35h + 0.65h * side), k * _WildsCloudHaze.a);
}

// Call it only while _WildsCloudLight.a > 0. sky: the colour behind (with sun, stars and moon). Returns the sky with the clouds over it.
half3 WildsClouds(half3 sky, half3 haze, float3 d)
{
    float2 p = WildsCloudPlane(d);
    float2 toSun = WildsCloudPlane(_WildsCloudSun.xyz) - p;
    toSun *= rcp(sqrt(dot(toSun, toSun)) + 0.15);              // shorter step right around the sun
    p *= _WildsCloudShape.z;

    // ---------- shape ----------
    float2 uvA = p + _WildsCloudWindA.xy;
    half3 banks = SAMPLE_TEXTURE2D(_WildsCloudMap, sampler_WildsCloudMap, float2(p.x * 0.47 - p.y * 0.31, p.x * 0.31 + p.y * 0.47) + _WildsCloudWindB.xy).rgb;
    half base = SAMPLE_TEXTURE2D(_WildsCloudMap, sampler_WildsCloudMap, uvA).r;
    float2 uvD = float2(p.x * 1.57 + p.y * 1.21, p.y * 1.57 - p.x * 1.21) + _WildsCloudWindA.zw + base * 0.05;
    half fine = SAMPLE_TEXTURE2D(_WildsCloudMap, sampler_WildsCloudMap, uvD).g;
    half rest = banks.r * 0.36h + (fine - 0.5h) * (half)_WildsCloudShape.w;
    half h = base * 0.64h + rest;
    half dens = saturate((h - (half)_WildsCloudShape.x) * (half)_WildsCloudShape.y);

    // ---------- light ----------
    half towards = SAMPLE_TEXTURE2D_BIAS(_WildsCloudMap, sampler_WildsCloudMap, uvA + toSun * 0.045, 1.5).r * 0.64h + banks.r * 0.36h;
    half block = saturate((towards - (half)_WildsCloudShape.x) * 2.6h);                      // cloud standing between here and the sun
    half relief = saturate(0.55h + (h - towards) * 2.4h);
    half lit = relief * (1.0h - block * (half)_WildsCloudSun.w);
    half s = saturate(dot((half3)d, (half3)_WildsCloudSun.xyz) * 0.5h + 0.5h); s *= s; s *= s;      // 1 at the sun, 0.06 at 90 degrees
    half s4 = s * s; s4 *= s4;
    half depth = saturate((h - (half)_WildsCloudShape.x) * 2.8h);
    half thin = 1.0h - depth; thin *= thin;                                                   // what the sun crosses easily
    half3 through = _WildsCloudGlow.rgb * (s * (0.22h * lit + 0.55h * thin) + s4 * (0.25h + 1.1h * thin));
    half3 col = lerp(_WildsCloudShade.rgb, _WildsCloudLight.rgb, lit) + through;

    // ---------- high wisps, behind ----------
    half wisp = smoothstep(0.38h, 1.0h, banks.b) * _WildsCloudShade.a;
    half up = (half)d.y;
    half rise = smoothstep(0.015h, 0.17h, up);
    sky = lerp(sky, _WildsCloudLight.rgb + _WildsCloudGlow.rgb * (s * 0.5h), wisp * rise * _WildsCloudLight.a);

    // ---------- distance: into the haze ----------
    half away = 1.0h - smoothstep(0.03h, 0.42h, up);
    col = lerp(col, haze, away * 0.62h);
    return lerp(sky, col, dens * (2.0h - dens) * rise * _WildsCloudLight.a);
}
#endif
