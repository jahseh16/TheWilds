// The Wilds: copy of URP 17 TerrainLitPasses.hlsl; the forward colour ends in WildsGrade (height fog + ACES tonemap).

#ifndef UNIVERSAL_TERRAIN_LIT_PASSES_INCLUDED
#define UNIVERSAL_TERRAIN_LIT_PASSES_INCLUDED
#include "../WildsGrade.hlsl"

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/GBufferOutput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"

// Far terrain (base pass, beyond basemapDistance): the baked basemap is only colour, so a real rock scan (the limestone,
// one fetch) is projected vertically along the slope - horizontal strata on the cliffs - and steep faces are shaded a little
// darker. Flat ground is left as the basemap paints it.
TEXTURE2D(_WildsFarRock); SAMPLER(sampler_WildsFarRock);
half3 WildsFarRock(half3 albedo, float3 positionWS, half3 normalWS)
{
    half slope = 1.0h - saturate(normalWS.y);
    half k = smoothstep(0.25h, 0.65h, slope) * (half)_WildsFarRock_ST.y;
    float2 t = normalize(float2(-normalWS.z, normalWS.x) + float2(1e-4, 0));
    float2 uv = float2(dot(positionWS.xz, t), positionWS.y) * _WildsFarRock_ST.x;
    half d = dot(SAMPLE_TEXTURE2D(_WildsFarRock, sampler_WildsFarRock, uv).rgb, half3(0.30h, 0.59h, 0.11h)) * (half)_WildsFarRock_ST.z;
    return albedo * lerp(1.0h, d * (1.0h - 0.18h * slope), k);
}

// Forest shade: a mask per terrain (terrain UV, baked from the tree positions by ForestMaskBaker) darkens the ground under
// the crowns at any distance - real shadows only reach 48 m - and, far away, turns it forest green where the trees are no
// longer drawn (290 m). One fetch; the default texture is black (no effect).
TEXTURE2D(_WildsForestMask); SAMPLER(sampler_WildsForestMask);
// Green = wetness along the water (ValleyWetSoil): wet ground is darker and has a soft sheen.
// _WILDS_NEEDLES (Island_Extension): the same mask also lays a needle litter scan under the spruces, on ground that is neither
// steep, nor rock, nor wet. The fetch is branched: open meadow pays nothing. Its edge follows the light and dark of the scan.
#ifdef _WILDS_NEEDLES
TEXTURE2D(_WildsNeedles); SAMPLER(sampler_WildsNeedles);
#define WILDS_NEEDLES_TILE 2.1      // metres
#define WILDS_FOREST_SHADE half3(0.56h, 0.55h, 0.53h)      // neutral: brown litter must not turn green
#else
#define WILDS_FOREST_SHADE half3(0.50h, 0.58h, 0.48h)
#endif
half3 WildsForest(half3 albedo, float2 uv, float3 positionWS, half ny, half rock, inout half smoothness)
{
    half2 mask = SAMPLE_TEXTURE2D(_WildsForestMask, sampler_WildsForestMask, uv).rg;
    half m = mask.r, wet = mask.g;
    albedo *= lerp(half3(1.0h, 1.0h, 1.0h), half3(0.73h, 0.74h, 0.76h), wet);
    smoothness = lerp(smoothness, max(smoothness, 0.36h), wet);
#ifdef _WILDS_NEEDLES
    float2 nuv = positionWS.xz / WILDS_NEEDLES_TILE, ndx = ddx(nuv), ndy = ddy(nuv);
    half open = saturate((ny - 0.62h) * 6.0h) * (1.0h - rock) * (1.0h - wet) * (half)saturate((96.0 - positionWS.y) * 0.1);   // below the snow
    UNITY_BRANCH if (m * open > 0.02h)
    {
        half3 litter = SAMPLE_TEXTURE2D_GRAD(_WildsNeedles, sampler_WildsNeedles, nuv, ndx, ndy).rgb;
        half k = smoothstep(0.14h, 0.42h, m + (dot(litter, half3(0.21h, 0.72h, 0.07h)) - 0.055h) * 1.2h) * open;
        albedo = lerp(albedo, litter, k);
        smoothness = lerp(smoothness, 0.10h, k);
    }
#endif
    albedo *= lerp(half3(1.0h, 1.0h, 1.0h), WILDS_FOREST_SHADE, m);
    half far = (half)smoothstep(140.0, 300.0, distance(positionWS, GetCameraPositionWS()));
    return lerp(albedo, half3(0.030h, 0.058h, 0.030h), m * far * 0.8h);
}

// splat weights do not exist beyond basemapDistance: there, grey ground on a slope is rock
half WildsRockFromBasemap(half3 albedo)
{
    half hi = max(albedo.r, max(albedo.g, albedo.b)), lo = min(albedo.r, min(albedo.g, albedo.b));
    return 1.0h - smoothstep(0.20h, 0.38h, (hi - lo) / max(hi, 0.001h));
}

#ifdef _WILDS_CLIFF
// Alpine look, shared by both islands.
// - Steep rock: the terrain projects its layers from above, which smears them down a cliff, so the limestone scan is
//   projected from the two sides instead (world ZY and XY). It is read at two scales (14 m and 53 m) to break the repeat.
//   Those fetches are branched: flat ground pays nothing for them.
// - Ground: low-frequency patches (drier/greener grass, lighter/darker gravel), ALU only.
// - Snow by height and slope on top of everything, no fifth terrain layer.
// The near pass reads the scan through layer 2 (the same texture on both islands, checked by AlpineGround): GLES3 GPUs like the
// Adreno 610 take 16 textures per pixel shader and a texture of its own made 17.
#if defined(TERRAIN_SPLAT_BASEPASS) || defined(TERRAIN_SPLAT_ADDPASS)
TEXTURE2D(_WildsCliffTex); SAMPLER(sampler_WildsCliffTex);
#define WILDS_ROCK_TEX _WildsCliffTex
#define WILDS_ROCK_SAMPLER sampler_WildsCliffTex
#else
#define WILDS_ROCK_TEX _Splat2
#define WILDS_ROCK_SAMPLER sampler_Splat0
#endif
#define WILDS_ROCK_MEAN 0.17h       // linear luminance of the rock scan
#define WILDS_SNOW_START 98.0       // world height (m) where the first patches appear
#define WILDS_SNOW_FULL 134.0

half WildsLuma(half3 c) { return dot(c, half3(0.21h, 0.72h, 0.07h)); }

half3 WildsRockAt(float2 uv, float2 dx, float2 dy)
{
    return SAMPLE_TEXTURE2D_GRAD(WILDS_ROCK_TEX, WILDS_ROCK_SAMPLER, uv, dx, dy).rgb;
}

float WildsStrata(float3 p)
{
    return sin(p.y * 0.55 + sin(p.x * 0.045 + p.z * 0.031) * 2.5 + sin(p.x * 0.013 - p.z * 0.019) * 4.0);
}

half3 WildsAlpine(half3 albedo, float3 p, half3 n, half rock)
{
    const float kNear = 1.0 / 14.0, kFar = 1.0 / 53.0;
    float3 dx = ddx(p), dy = ddy(p);

    // ground patches: two slow waves warp the three patterns, so none of them reads as a grid
    float wx = sin(p.x * 0.037), wz = sin(p.z * 0.053);
    half v1 = (half)(sin(p.x * 0.071 + wz * 2.3) * sin(p.z * 0.089 + wx * 2.1));
    half v2 = (half)(sin(p.x * 0.19 + wz * 2.0) * sin(p.z * 0.23 + wx * 2.0));
    half gMax = max(albedo.g, 0.001h);
    half green = saturate((albedo.g - albedo.b) / gMax * 2.5h - 0.1h) * saturate((albedo.g - albedo.r) / gMax * 10.0h + 0.3h);
    albedo *= lerp(half3(1.0h, 1.0h, 1.0h), half3(1.12h, 1.04h, 0.90h), saturate(v1) * green);     // dry, straw coloured
    albedo *= 1.0h - 0.16h * saturate(-v1) * green + 0.07h * (v1 + v2);
    // bare gravel and pebbles also get metre-sized patches, which hide the repeat of their small tiles
    half v3 = (half)(sin(p.x * 0.61 + p.z * 0.47 + wz * 6.0) * sin(p.z * 0.83 - p.x * 0.38 + wx * 7.0));
    albedo *= 1.0h + 0.11h * v3 * (1.0h - green);

    half k = saturate((0.80h - n.y) * 5.0h) * rock;    // starts at ~37 degrees, full from ~53
    half2 w = n.xz * n.xz;
    w *= w;
    w /= max(w.x + w.y, 1e-4h);
    UNITY_BRANCH if (k > 0.01h)
    {
        half3 c = WildsRockAt(p.zy * kNear, dx.zy * kNear, dy.zy * kNear) * w.x
                + WildsRockAt(p.xy * kNear, dx.xy * kNear, dy.xy * kNear) * w.y;
        half3 m = WildsRockAt(p.zy * kFar + 0.37, dx.zy * kFar, dy.zy * kFar) * w.x
                + WildsRockAt(p.xy * kFar + 0.61, dx.xy * kFar, dy.xy * kFar) * w.y;
        c *= lerp(1.0h, WildsLuma(m) / WILDS_ROCK_MEAN, 0.7h);
        float u = p.x * w.y + p.z * w.x;                   // metres along the face
        half streak = smoothstep(0.45h, 1.0h, (half)sin(u * 0.23 + sin(u * 0.061) * 3.0 + p.y * 0.02));    // dark water runs
        c *= (1.0h + 0.07h * (half)WildsStrata(p)) * (1.0h - 0.25h * streak);
        albedo = lerp(albedo, c, k);
    }
    // gentle rock keeps its top-down layer and only gets the second scale
    half top = (rock - k) * saturate((0.95h - n.y) * 8.0h);
    UNITY_BRANCH if (top > 0.01h)
    {
        half3 m = WildsRockAt(p.xz * kFar, dx.xz * kFar, dy.xz * kFar);
        albedo *= lerp(1.0h, WildsLuma(m) / WILDS_ROCK_MEAN, 0.7h * top);
    }

    // snow: a wavy line in height; it lies on gentle ground and on the lit ledges of the rock, never on sheer faces
    UNITY_BRANCH if (p.y > WILDS_SNOW_START - 14.0)
    {
        float wave = p.y + 8.0 * sin(p.x * 0.061 + wz * 2.0) + 5.0 * sin(p.z * 0.097 - p.x * 0.029);
        half high = (half)smoothstep(WILDS_SNOW_START, WILDS_SNOW_FULL, wave);
        half relief = WildsLuma(albedo) - 0.2h;
        half lies = smoothstep(0.50h, 0.80h, n.y + relief * 0.9h + v2 * 0.08h);
        half ledge = smoothstep(0.80h, 1.0h, (half)WildsStrata(p)) * smoothstep(0.15h, 0.45h, n.y) * 0.8h;
        albedo = lerp(albedo, half3(0.66h, 0.71h, 0.78h) * (1.0h + 0.05h * v2), high * max(lies, ledge));
    }
    return albedo;
}
#endif

// Terrain lighting matched to the rest of the forest (Wilds/Vegetation): Lambert + the trilight ambient + a cheap Blinn-Phong
// sheen driven by the layer smoothness (wet mud, sand), instead of URP's PBR path (GGX, per-pixel SH, reflection cubemap),
// which cost ~5 ms per frame on an Adreno 610 for a nearly identical matte forest floor.
half3 WildsTerrainLighting(InputData d, half3 albedo, half smoothness, half occlusion)
{
    Light l = GetMainLight(d.shadowCoord);
    half ndl = saturate(dot(d.normalWS, l.direction));
    half3 h = normalize(l.direction + d.viewDirectionWS);
    half nh = saturate(dot(d.normalWS, h));
    half spec = pow(nh, exp2(smoothness * 9.0h + 2.0h)) * smoothness * 0.45h;
    half3 direct = l.color * (ndl * l.shadowAttenuation);
    return albedo * (direct + WildsAmbient(d.normalWS) * occlusion) + direct * spec;
}


struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 texcoord : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float4 uvMainAndLM              : TEXCOORD0; // xy: control, zw: lightmap
    #ifndef TERRAIN_SPLAT_BASEPASS
        float4 uvSplat01                : TEXCOORD1; // xy: splat0, zw: splat1
        float4 uvSplat23                : TEXCOORD2; // xy: splat2, zw: splat3
    #endif

    #if defined(_NORMALMAP) && !defined(ENABLE_TERRAIN_PERPIXEL_NORMAL)
        half4 normal                    : TEXCOORD3;    // xyz: normal, w: viewDir.x
        half4 tangent                   : TEXCOORD4;    // xyz: tangent, w: viewDir.y
        half4 bitangent                 : TEXCOORD5;    // xyz: bitangent, w: viewDir.z
    #else
        half3 normal                    : TEXCOORD3;
        half3 vertexSH                  : TEXCOORD4; // SH
    #endif

    #ifdef _ADDITIONAL_LIGHTS_VERTEX
        half4 fogFactorAndVertexLight   : TEXCOORD6; // x: fogFactor, yzw: vertex light
    #else
        half  fogFactor                 : TEXCOORD6;
    #endif

    float3 positionWS               : TEXCOORD7;

    #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
        float4 shadowCoord              : TEXCOORD8;
    #endif

#if defined(DYNAMICLIGHTMAP_ON)
    float2 dynamicLightmapUV        : TEXCOORD9;
#endif

#ifdef USE_APV_PROBE_OCCLUSION
    float4 probeOcclusion           : TEXCOORD10;
#endif

    half wildsFog                   : TEXCOORD11;   // The Wilds: height fog amount, per vertex (the terrain mesh is dense)

    float4 clipPos                  : SV_POSITION;
    UNITY_VERTEX_OUTPUT_STEREO
};

void InitializeInputData(Varyings IN, half3 normalTS, out InputData inputData)
{
    inputData = (InputData)0;

    inputData.positionWS = IN.positionWS;
    inputData.positionCS = IN.clipPos;

    #if defined(_NORMALMAP) && !defined(ENABLE_TERRAIN_PERPIXEL_NORMAL)
        half3 viewDirWS = half3(IN.normal.w, IN.tangent.w, IN.bitangent.w);
        inputData.tangentToWorld = half3x3(-IN.tangent.xyz, IN.bitangent.xyz, IN.normal.xyz);
        inputData.normalWS = TransformTangentToWorld(normalTS, inputData.tangentToWorld);
        half3 SH = 0;
    #elif defined(ENABLE_TERRAIN_PERPIXEL_NORMAL)
        half3 viewDirWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);
        float2 sampleCoords = (IN.uvMainAndLM.xy / _TerrainHeightmapRecipSize.zw + 0.5f) * _TerrainHeightmapRecipSize.xy;
        half3 normalWS = TransformObjectToWorldNormal(normalize(SAMPLE_TEXTURE2D(_TerrainNormalmapTexture, sampler_TerrainNormalmapTexture, sampleCoords).rgb * 2 - 1));
        half3 tangentWS = cross(GetObjectToWorldMatrix()._13_23_33, normalWS);
        inputData.normalWS = TransformTangentToWorld(normalTS, half3x3(-tangentWS, cross(normalWS, tangentWS), normalWS));
        half3 SH = IN.vertexSH;
    #else
        half3 viewDirWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);
        inputData.normalWS = IN.normal;
        half3 SH = IN.vertexSH;
    #endif

    inputData.normalWS = NormalizeNormalPerPixel(inputData.normalWS);
    inputData.viewDirectionWS = viewDirWS;

    #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
        inputData.shadowCoord = IN.shadowCoord;
    #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
        inputData.shadowCoord = TransformWorldToShadowCoord(inputData.positionWS);
    #else
        inputData.shadowCoord = float4(0, 0, 0, 0);
    #endif

    #ifdef _ADDITIONAL_LIGHTS_VERTEX
        inputData.fogCoord = InitializeInputDataFog(float4(IN.positionWS, 1.0), IN.fogFactorAndVertexLight.x) * WildsAltitudeFog(IN.positionWS.y);
        inputData.vertexLighting = IN.fogFactorAndVertexLight.yzw;
    #else
    // The Wilds: URP 17 evaluates the terrain fog per pixel (_FOG_FRAGMENT): thinner air up the mountain is applied here
    inputData.fogCoord = InitializeInputDataFog(float4(IN.positionWS, 1.0), IN.fogFactor) * WildsAltitudeFog(IN.positionWS.y);
    #endif

    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.clipPos);

    #if defined(DEBUG_DISPLAY)
    #if defined(DYNAMICLIGHTMAP_ON)
    inputData.dynamicLightmapUV = IN.dynamicLightmapUV;
    #endif
    #if defined(LIGHTMAP_ON)
    inputData.staticLightmapUV = IN.uvMainAndLM.zw;
    #else
    inputData.vertexSH = SH;
    #endif
    #if defined(USE_APV_PROBE_OCCLUSION)
    inputData.probeOcclusion = IN.probeOcclusion;
    #endif
    #endif
}

void InitializeBakedGIData(Varyings IN, inout InputData inputData)
{
    #if defined(_NORMALMAP) && !defined(ENABLE_TERRAIN_PERPIXEL_NORMAL)
    half3 SH = 0;
    #else
    half3 SH = IN.vertexSH;
    #endif

#if defined(_SCREEN_SPACE_IRRADIANCE)
    inputData.bakedGI = SAMPLE_GI(_ScreenSpaceIrradiance, inputData.positionCS.xy);
#elif defined(DYNAMICLIGHTMAP_ON)
    inputData.bakedGI = SAMPLE_GI(IN.uvMainAndLM.zw, IN.dynamicLightmapUV, SH, inputData.normalWS);
    inputData.shadowMask = SAMPLE_SHADOWMASK(IN.uvMainAndLM.zw);
#elif !defined(LIGHTMAP_ON) && (defined(PROBE_VOLUMES_L1) || defined(PROBE_VOLUMES_L2))
    inputData.bakedGI = SAMPLE_GI(SH,
        GetAbsolutePositionWS(inputData.positionWS),
        inputData.normalWS,
        inputData.viewDirectionWS,
        inputData.positionCS.xy,
        IN.probeOcclusion,
        inputData.shadowMask);
#else
    inputData.bakedGI = SAMPLE_GI(IN.uvMainAndLM.zw, SH, inputData.normalWS);
    inputData.shadowMask = SAMPLE_SHADOWMASK(IN.uvMainAndLM.zw);
#endif
}

#ifndef TERRAIN_SPLAT_BASEPASS

void NormalMapMix(float4 uvSplat01, float4 uvSplat23, inout half4 splatControl, inout half3 mixedNormal)
{
    #if defined(_NORMALMAP)
        half3 nrm = half(0.0);
        nrm += splatControl.r * UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal0, sampler_Normal0, uvSplat01.xy), _NormalScale0);
        nrm += splatControl.g * UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal1, sampler_Normal0, uvSplat01.zw), _NormalScale1);
        nrm += splatControl.b * UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal2, sampler_Normal0, uvSplat23.xy), _NormalScale2);
        nrm += splatControl.a * UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal3, sampler_Normal0, uvSplat23.zw), _NormalScale3);

        // avoid risk of NaN when normalizing.
        #if !HALF_IS_FLOAT
            nrm.z += half(0.01);
        #else
            nrm.z += 1e-5f;
        #endif

        mixedNormal = normalize(nrm.xyz);
    #endif
}

void SplatmapMix(float4 uvMainAndLM, float4 uvSplat01, float4 uvSplat23, inout half4 splatControl, out half weight, out half4 mixedDiffuse, out half4 defaultSmoothness, inout half3 mixedNormal)
{
    half4 diffAlbedo[4];

    diffAlbedo[0] = SAMPLE_TEXTURE2D(_Splat0, sampler_Splat0, uvSplat01.xy);
    diffAlbedo[1] = SAMPLE_TEXTURE2D(_Splat1, sampler_Splat0, uvSplat01.zw);
    diffAlbedo[2] = SAMPLE_TEXTURE2D(_Splat2, sampler_Splat0, uvSplat23.xy);
    diffAlbedo[3] = SAMPLE_TEXTURE2D(_Splat3, sampler_Splat0, uvSplat23.zw);

    // This might be a bit of a gamble -- the assumption here is that if the diffuseMap has no
    // alpha channel, then diffAlbedo[n].a = 1.0 (and _DiffuseHasAlphaN = 0.0)
    // Prior to coming in, _SmoothnessN is actually set to max(_DiffuseHasAlphaN, _SmoothnessN)
    // This means that if we have an alpha channel, _SmoothnessN is locked to 1.0 and
    // otherwise, the true slider value is passed down and diffAlbedo[n].a == 1.0.
    defaultSmoothness = half4(diffAlbedo[0].a, diffAlbedo[1].a, diffAlbedo[2].a, diffAlbedo[3].a);
    defaultSmoothness *= half4(_Smoothness0, _Smoothness1, _Smoothness2, _Smoothness3);

#ifndef _TERRAIN_BLEND_HEIGHT // density blending
    if(_NumLayersCount <= 4)
    {
        // 20.0 is the number of steps in inputAlphaMask (Density mask. We decided 20 empirically)
        half4 opacityAsDensity = saturate((half4(diffAlbedo[0].a, diffAlbedo[1].a, diffAlbedo[2].a, diffAlbedo[3].a) - (1 - splatControl)) * 20.0);
        opacityAsDensity += 0.001h * splatControl;      // if all weights are zero, default to what the blend mask says
        half4 useOpacityAsDensityParam = { _DiffuseRemapScale0.w, _DiffuseRemapScale1.w, _DiffuseRemapScale2.w, _DiffuseRemapScale3.w }; // 1 is off
        splatControl = lerp(opacityAsDensity, splatControl, useOpacityAsDensityParam);
    }
#endif

    // Now that splatControl has changed, we can compute the final weight and normalize
    weight = dot(splatControl, 1.0h);

#ifdef TERRAIN_SPLAT_ADDPASS
    clip(weight <= 0.005h ? -1.0h : 1.0h);
#endif

#ifndef _TERRAIN_BASEMAP_GEN
    // Normalize weights before lighting and restore weights in final modifier functions so that the overal
    // lighting result can be correctly weighted.
    splatControl /= (weight + HALF_MIN);
#endif

    mixedDiffuse = 0.0h;
    mixedDiffuse += diffAlbedo[0] * half4(_DiffuseRemapScale0.rgb * splatControl.rrr, 1.0h);
    mixedDiffuse += diffAlbedo[1] * half4(_DiffuseRemapScale1.rgb * splatControl.ggg, 1.0h);
    mixedDiffuse += diffAlbedo[2] * half4(_DiffuseRemapScale2.rgb * splatControl.bbb, 1.0h);
    mixedDiffuse += diffAlbedo[3] * half4(_DiffuseRemapScale3.rgb * splatControl.aaa, 1.0h);

    NormalMapMix(uvSplat01, uvSplat23, splatControl, mixedNormal);
}

#endif

#ifdef _TERRAIN_BLEND_HEIGHT
void HeightBasedSplatModify(inout half4 splatControl, in half4 masks[4])
{
    // heights are in mask blue channel, we multiply by the splat Control weights to get combined height
    half4 splatHeight = half4(masks[0].b, masks[1].b, masks[2].b, masks[3].b) * splatControl.rgba;
    half maxHeight = max(splatHeight.r, max(splatHeight.g, max(splatHeight.b, splatHeight.a)));

    // Ensure that the transition height is not zero.
    half transition = max(_HeightTransition, 1e-5);

    // This sets the highest splat to "transition", and everything else to a lower value relative to that, clamping to zero
    // Then we clamp this to zero and normalize everything
    half4 weightedHeights = splatHeight + transition - maxHeight.xxxx;
    weightedHeights = max(0, weightedHeights);

    // We need to add an epsilon here for active layers (hence the blendMask again)
    // so that at least a layer shows up if everything's too low.
    weightedHeights = (weightedHeights + 1e-6) * splatControl;

    // Normalize (and clamp to epsilon to keep from dividing by zero)
    half sumHeight = max(dot(weightedHeights, half4(1, 1, 1, 1)), 1e-6);
    splatControl = weightedHeights / sumHeight.xxxx;
}
#endif

#if !defined(TERRAIN_SPLAT_BASEPASS) && !defined(WILDS_TERRAIN_FULL)
// The Wilds: the same splat mix, reading only the layers each pixel shows (most of the ground shows one or two of the four).
//  - masks only where the control map gives the layer some weight; albedo and normal only where it survives the height blend;
//  - the normal maps of the ground layers only near the camera (they fade out over the last metres of _WildsTerrainNear);
//    the rock keeps its own at any distance: without it the far cliffs turn flat.
// Inside the branches the textures are read with explicit gradients (implicit ones are undefined in non-uniform flow).
// WILDS_TERRAIN_FULL brings back the original path (PerfProbe "tfull"); _WildsTerrainNear 0 means the default distance.
float _WildsTerrainNear;
#define WILDS_TERRAIN_NEAR 30.0     // metres
#define WILDS_NORMAL_FADE 8.0       // metres
#define WILDS_LAYER_MIN 0.002h      // less than half an 8-bit step

#define WILDS_LAYER_MASK(i, uv, dx, dy) masks[i] = SAMPLE_TEXTURE2D_GRAD(_Mask##i, sampler_Mask0, uv, dx, dy)
#define WILDS_LAYER_ALBEDO(i, uv, dx, dy) diff[i] = SAMPLE_TEXTURE2D_GRAD(_Splat##i, sampler_Splat0, uv, dx, dy)
#define WILDS_LAYER_NORMAL(i, w, uv, dx, dy) nrm += (w) * UnpackNormalScale(SAMPLE_TEXTURE2D_GRAD(_Normal##i, sampler_Normal0, uv, dx, dy), _NormalScale##i)

void WildsSplat(Varyings IN, half4 hasMask, inout half4 splatControl, out half4 masks[4], out half3 mixedDiffuse,
                out half4 defaultSmoothness, inout half3 mixedNormal)
{
    float2 uv0 = IN.uvSplat01.xy, uv1 = IN.uvSplat01.zw, uv2 = IN.uvSplat23.xy, uv3 = IN.uvSplat23.zw;
    float2 dx0 = ddx(uv0), dy0 = ddy(uv0), dx1 = ddx(uv1), dy1 = ddy(uv1);
    float2 dx2 = ddx(uv2), dy2 = ddy(uv2), dx3 = ddx(uv3), dy3 = ddy(uv3);
    half4 painted = step(WILDS_LAYER_MIN, splatControl);

    half4 diff[4];
    diff[0] = 0.0h; diff[1] = 0.0h; diff[2] = 0.0h; diff[3] = 0.0h;
    masks[0] = 0.5h; masks[1] = 0.5h; masks[2] = 0.5h; masks[3] = 0.5h;
#ifdef _MASKMAP
    UNITY_BRANCH if (painted.r > 0.5h && hasMask.x > 0.5h) WILDS_LAYER_MASK(0, uv0, dx0, dy0);
#ifdef _WILDS_NEEDLES
    // layer 1 has no mask here (its slot holds the needles): its relief is the brightness of its own colour, read once
    UNITY_BRANCH if (painted.g > 0.5h) WILDS_LAYER_ALBEDO(1, uv1, dx1, dy1);
    masks[1] = half4(0.0h, 1.0h, saturate(dot(diff[1].rgb, half3(0.21h, 0.72h, 0.07h)) * 5.0h), 0.0h);
#else
    UNITY_BRANCH if (painted.g > 0.5h && hasMask.y > 0.5h) WILDS_LAYER_MASK(1, uv1, dx1, dy1);
#endif
    UNITY_BRANCH if (painted.b > 0.5h && hasMask.z > 0.5h) WILDS_LAYER_MASK(2, uv2, dx2, dy2);
    UNITY_BRANCH if (painted.a > 0.5h && hasMask.w > 0.5h) WILDS_LAYER_MASK(3, uv3, dx3, dy3);
#endif
    masks[0] = masks[0] * _MaskMapRemapScale0.rgba + _MaskMapRemapOffset0.rgba;
    masks[1] = masks[1] * _MaskMapRemapScale1.rgba + _MaskMapRemapOffset1.rgba;
    masks[2] = masks[2] * _MaskMapRemapScale2.rgba + _MaskMapRemapOffset2.rgba;
    masks[3] = masks[3] * _MaskMapRemapScale3.rgba + _MaskMapRemapOffset3.rgba;

#ifdef _TERRAIN_BLEND_HEIGHT
    if (_NumLayersCount <= 4)
        HeightBasedSplatModify(splatControl, masks);
    half4 shown = step(WILDS_LAYER_MIN, splatControl);
#else
    half4 shown = painted;      // the density blend below needs the alpha of every painted layer
#endif

    UNITY_BRANCH if (shown.r > 0.5h) WILDS_LAYER_ALBEDO(0, uv0, dx0, dy0);
#ifndef _WILDS_NEEDLES
    UNITY_BRANCH if (shown.g > 0.5h) WILDS_LAYER_ALBEDO(1, uv1, dx1, dy1);
#elif !defined(_MASKMAP)
    UNITY_BRANCH if (shown.g > 0.5h) WILDS_LAYER_ALBEDO(1, uv1, dx1, dy1);
#endif
    UNITY_BRANCH if (shown.b > 0.5h) WILDS_LAYER_ALBEDO(2, uv2, dx2, dy2);
    UNITY_BRANCH if (shown.a > 0.5h) WILDS_LAYER_ALBEDO(3, uv3, dx3, dy3);

    defaultSmoothness = half4(diff[0].a, diff[1].a, diff[2].a, diff[3].a) * half4(_Smoothness0, _Smoothness1, _Smoothness2, _Smoothness3);

#ifndef _TERRAIN_BLEND_HEIGHT // density blending, as in SplatmapMix
    if (_NumLayersCount <= 4)
    {
        half4 opacityAsDensity = saturate((half4(diff[0].a, diff[1].a, diff[2].a, diff[3].a) - (1 - splatControl)) * 20.0);
        opacityAsDensity += 0.001h * splatControl;
        half4 useOpacityAsDensityParam = { _DiffuseRemapScale0.w, _DiffuseRemapScale1.w, _DiffuseRemapScale2.w, _DiffuseRemapScale3.w };
        splatControl = lerp(opacityAsDensity, splatControl, useOpacityAsDensityParam);
    }
#endif
    half weight = dot(splatControl, 1.0h);
    splatControl /= (weight + HALF_MIN);

    mixedDiffuse = diff[0].rgb * (_DiffuseRemapScale0.rgb * splatControl.r) + diff[1].rgb * (_DiffuseRemapScale1.rgb * splatControl.g)
                 + diff[2].rgb * (_DiffuseRemapScale2.rgb * splatControl.b) + diff[3].rgb * (_DiffuseRemapScale3.rgb * splatControl.a);

#ifdef _NORMALMAP
    float reach = _WildsTerrainNear > 0.0 ? _WildsTerrainNear : WILDS_TERRAIN_NEAR;
    half detail = (half)saturate((reach - distance(IN.positionWS, GetCameraPositionWS())) / WILDS_NORMAL_FADE);
    half3 nrm = half(0.0);
    // layer 2 is the rock of both islands: the cliffs keep their relief at any distance
    UNITY_BRANCH if (splatControl.b > WILDS_LAYER_MIN) WILDS_LAYER_NORMAL(2, splatControl.b, uv2, dx2, dy2);
    half ground = splatControl.r + splatControl.g + splatControl.a;
    UNITY_BRANCH if (detail > 0.0h)
    {
        half3 flatPart = half3(0.0h, 0.0h, ground * (1.0h - detail));
        half3 rockPart = nrm;
        nrm = half(0.0);
        UNITY_BRANCH if (splatControl.r > WILDS_LAYER_MIN) WILDS_LAYER_NORMAL(0, splatControl.r, uv0, dx0, dy0);
        UNITY_BRANCH if (splatControl.g > WILDS_LAYER_MIN) WILDS_LAYER_NORMAL(1, splatControl.g, uv1, dx1, dy1);
        UNITY_BRANCH if (splatControl.a > WILDS_LAYER_MIN) WILDS_LAYER_NORMAL(3, splatControl.a, uv3, dx3, dy3);
        nrm = rockPart + flatPart + nrm * detail;
    }
    else
        nrm.z += ground;
    #if !HALF_IS_FLOAT
        nrm.z += half(0.01);
    #else
        nrm.z += 1e-5f;
    #endif
    mixedNormal = normalize(nrm);
#endif
}
#endif

void SplatmapFinalColor(inout half4 color, half fogCoord)
{
    color.rgb *= color.a;

    #ifndef TERRAIN_GBUFFER // Technically we don't need fogCoord, but it is still passed from the vertex shader.

    #ifdef TERRAIN_SPLAT_ADDPASS
        color.rgb = MixFogColor(color.rgb, half3(0,0,0), fogCoord);
    #else
        color.rgb = MixFog(color.rgb, fogCoord);
    #endif

    #endif
}

void SetupTerrainDebugTextureData(inout InputData inputData, float2 uv)
{
    #if defined(DEBUG_DISPLAY)
        #if defined(TERRAIN_SPLAT_ADDPASS)
            if (_DebugMipInfoMode != DEBUGMIPINFOMODE_NONE)
            {
                discard; // Layer 4 & beyond are done additively, doesn't make sense for the mipmap streaming debug views -> stop.
            }
        #endif

        switch (_DebugMipMapTerrainTextureMode)
        {
            case DEBUGMIPMAPMODETERRAINTEXTURE_CONTROL:
                SETUP_DEBUG_TEXTURE_DATA_FOR_TEX(inputData, TRANSFORM_TEX(uv, _Control), _Control);
                break;
            case DEBUGMIPMAPMODETERRAINTEXTURE_LAYER0:
                SETUP_DEBUG_TEXTURE_DATA_FOR_TEX(inputData, TRANSFORM_TEX(uv, _Splat0), _Splat0);
                break;
            case DEBUGMIPMAPMODETERRAINTEXTURE_LAYER1:
                SETUP_DEBUG_TEXTURE_DATA_FOR_TEX(inputData, TRANSFORM_TEX(uv, _Splat1), _Splat1);
                break;
            case DEBUGMIPMAPMODETERRAINTEXTURE_LAYER2:
                SETUP_DEBUG_TEXTURE_DATA_FOR_TEX(inputData, TRANSFORM_TEX(uv, _Splat2), _Splat2);
                break;
            case DEBUGMIPMAPMODETERRAINTEXTURE_LAYER3:
                SETUP_DEBUG_TEXTURE_DATA_FOR_TEX(inputData, TRANSFORM_TEX(uv, _Splat3), _Splat3);
                break;
            default:
                break;
        }

        // TERRAIN_STREAM_INFO: no streamInfo will have been set (no MeshRenderer); set status to "6" to reflect in the debug status that this is a terrain
        // also, set the per-material status to "4" to indicate warnings
        inputData.streamInfo = TERRAIN_STREAM_INFO;
    #endif
}

///////////////////////////////////////////////////////////////////////////////
//                  Vertex and Fragment functions                            //
///////////////////////////////////////////////////////////////////////////////

// Used in Standard Terrain shader
Varyings SplatmapVert(Attributes v)
{
    Varyings o = (Varyings)0;

    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    TerrainInstancing(v.positionOS, v.normalOS, v.texcoord);

    VertexPositionInputs Attributes = GetVertexPositionInputs(v.positionOS.xyz);

    o.uvMainAndLM.xy = v.texcoord;
    o.uvMainAndLM.zw = v.texcoord * unity_LightmapST.xy + unity_LightmapST.zw;

    #ifndef TERRAIN_SPLAT_BASEPASS
        o.uvSplat01.xy = TRANSFORM_TEX(v.texcoord, _Splat0);
        o.uvSplat01.zw = TRANSFORM_TEX(v.texcoord, _Splat1);
        o.uvSplat23.xy = TRANSFORM_TEX(v.texcoord, _Splat2);
        o.uvSplat23.zw = TRANSFORM_TEX(v.texcoord, _Splat3);
    #endif

#if defined(DYNAMICLIGHTMAP_ON)
    o.dynamicLightmapUV = v.texcoord * unity_DynamicLightmapST.xy + unity_DynamicLightmapST.zw;
#endif

    #if defined(_NORMALMAP) && !defined(ENABLE_TERRAIN_PERPIXEL_NORMAL)
        half3 viewDirWS = GetWorldSpaceNormalizeViewDir(Attributes.positionWS);
        float4 vertexTangent = float4(cross(float3(0, 0, 1), v.normalOS), 1.0);
        VertexNormalInputs normalInput = GetVertexNormalInputs(v.normalOS, vertexTangent);

        o.normal = half4(normalInput.normalWS, viewDirWS.x);
        o.tangent = half4(normalInput.tangentWS, viewDirWS.y);
        o.bitangent = half4(normalInput.bitangentWS, viewDirWS.z);
    #else
        o.normal = TransformObjectToWorldNormal(v.normalOS);
        OUTPUT_SH4(Attributes.positionWS, o.normal.xyz, GetWorldSpaceNormalizeViewDir(Attributes.positionWS), o.vertexSH, o.probeOcclusion);
    #endif

    half fogFactor = 0;
    #if !defined(_FOG_FRAGMENT)
        fogFactor = ComputeFogFactor(Attributes.positionCS.z);
    #endif

    #ifdef _ADDITIONAL_LIGHTS_VERTEX
        o.fogFactorAndVertexLight.x = fogFactor;
        o.fogFactorAndVertexLight.yzw = VertexLighting(Attributes.positionWS, o.normal.xyz);
    #else
        o.fogFactor = fogFactor;
    #endif

    o.positionWS = Attributes.positionWS;
    o.wildsFog = WildsHeightFog(Attributes.positionWS);
    o.clipPos = Attributes.positionCS;

    #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
        o.shadowCoord = GetShadowCoord(Attributes);
    #endif

    return o;
}

void ComputeMasks(out half4 masks[4], half4 hasMask, Varyings IN, half4 ctl)
{
    masks[0] = 0.5h;
    masks[1] = 0.5h;
    masks[2] = 0.5h;
    masks[3] = 0.5h;

#ifdef _MASKMAP
    masks[0] = lerp(masks[0], SAMPLE_TEXTURE2D(_Mask0, sampler_Mask0, IN.uvSplat01.xy), hasMask.x);
#ifdef _WILDS_NEEDLES
    // the needle litter takes the texture slot of this mask (16 at most on GLES3): the relief of layer 1 is its own brightness
    masks[1] = half4(0.0h, 1.0h, saturate(dot(SAMPLE_TEXTURE2D(_Splat1, sampler_Splat0, IN.uvSplat01.zw).rgb, half3(0.21h, 0.72h, 0.07h)) * 5.0h), 0.0h);
#else
    masks[1] = lerp(masks[1], SAMPLE_TEXTURE2D(_Mask1, sampler_Mask0, IN.uvSplat01.zw), hasMask.y);
#endif
    masks[2] = lerp(masks[2], SAMPLE_TEXTURE2D(_Mask2, sampler_Mask0, IN.uvSplat23.xy), hasMask.z);
    masks[3] = lerp(masks[3], SAMPLE_TEXTURE2D(_Mask3, sampler_Mask0, IN.uvSplat23.zw), hasMask.w);
#endif

    masks[0] *= _MaskMapRemapScale0.rgba;
    masks[0] += _MaskMapRemapOffset0.rgba;
    masks[1] *= _MaskMapRemapScale1.rgba;
    masks[1] += _MaskMapRemapOffset1.rgba;
    masks[2] *= _MaskMapRemapScale2.rgba;
    masks[2] += _MaskMapRemapOffset2.rgba;
    masks[3] *= _MaskMapRemapScale3.rgba;
    masks[3] += _MaskMapRemapOffset3.rgba;
}

// Used in Standard Terrain shader
#ifdef TERRAIN_GBUFFER
GBufferFragOutput SplatmapFragment(Varyings IN)
#else
void SplatmapFragment(
    Varyings IN
    , out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
    )
#endif
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
#ifdef _ALPHATEST_ON
    ClipHoles(IN.uvMainAndLM.xy);
#endif

    half3 normalTS = half3(0.0h, 0.0h, 1.0h);
#ifdef TERRAIN_SPLAT_BASEPASS
    half3 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uvMainAndLM.xy).rgb;
    half smoothness = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uvMainAndLM.xy).a;
    half metallic = SAMPLE_TEXTURE2D(_MetallicTex, sampler_MetallicTex, IN.uvMainAndLM.xy).r;
    half alpha = 1;
    half occlusion = 1;
    half rock = WildsRockFromBasemap(albedo);
#else

    half4 hasMask = half4(_LayerHasMask0, _LayerHasMask1, _LayerHasMask2, _LayerHasMask3);
    float2 splatUV = (IN.uvMainAndLM.xy * (_Control_TexelSize.zw - 1.0f) + 0.5f) * _Control_TexelSize.xy;
    half4 splatControl = SAMPLE_TEXTURE2D(_Control, sampler_Control, splatUV);

    half4 masks[4];
    half4 defaultSmoothness;
    half alpha = dot(splatControl, 1.0h);
#ifdef WILDS_TERRAIN_FULL
    ComputeMasks(masks, hasMask, IN, splatControl);
#ifdef _TERRAIN_BLEND_HEIGHT
    // disable Height Based blend when there are more than 4 layers (multi-pass breaks the normalization)
    if (_NumLayersCount <= 4)
        HeightBasedSplatModify(splatControl, masks);
#endif

    half weight;
    half4 mixedDiffuse;
    SplatmapMix(IN.uvMainAndLM, IN.uvSplat01, IN.uvSplat23, splatControl, weight, mixedDiffuse, defaultSmoothness, normalTS);
    half3 albedo = mixedDiffuse.rgb;
#else
    half3 albedo;
    WildsSplat(IN, hasMask, splatControl, masks, albedo, defaultSmoothness, normalTS);
#endif

    half4 defaultMetallic = half4(_Metallic0, _Metallic1, _Metallic2, _Metallic3);
    half4 defaultOcclusion = half4(_MaskMapRemapScale0.g, _MaskMapRemapScale1.g, _MaskMapRemapScale2.g, _MaskMapRemapScale3.g) +
                            half4(_MaskMapRemapOffset0.g, _MaskMapRemapOffset1.g, _MaskMapRemapOffset2.g, _MaskMapRemapOffset3.g);

    half4 maskSmoothness = half4(masks[0].a, masks[1].a, masks[2].a, masks[3].a);
    defaultSmoothness = lerp(defaultSmoothness, maskSmoothness, hasMask);
    half smoothness = dot(splatControl, defaultSmoothness);

    half4 maskMetallic = half4(masks[0].r, masks[1].r, masks[2].r, masks[3].r);
    defaultMetallic = lerp(defaultMetallic, maskMetallic, hasMask);
    half metallic = dot(splatControl, defaultMetallic);

    half4 maskOcclusion = half4(masks[0].g, masks[1].g, masks[2].g, masks[3].g);
    defaultOcclusion = lerp(defaultOcclusion, maskOcclusion, hasMask);
    half occlusion = dot(splatControl, defaultOcclusion);
    half rock = splatControl.b;      // layer 2 = rock on both islands
#endif

    InputData inputData;
    InitializeInputData(IN, normalTS, inputData);
    SetupTerrainDebugTextureData(inputData, IN.uvMainAndLM.xy);

#if defined(_DBUFFER)
    half3 specular = half3(0.0h, 0.0h, 0.0h);
    ApplyDecal(IN.clipPos,
        albedo,
        specular,
        inputData.normalWS,
        metallic,
        occlusion,
        smoothness);
#endif

    InitializeBakedGIData(IN, inputData);

#ifdef TERRAIN_GBUFFER

    BRDFData brdfData;
    InitializeBRDFData(albedo, metallic, /* specular */ half3(0.0h, 0.0h, 0.0h), smoothness, alpha, brdfData);

    // Baked lighting.
    half4 color;
    Light mainLight = GetMainLight(inputData.shadowCoord, inputData.positionWS, inputData.shadowMask);
    MixRealtimeAndBakedGI(mainLight, inputData.normalWS, inputData.bakedGI, inputData.shadowMask);
    color.rgb = GlobalIllumination(brdfData, (BRDFData)0, 0, inputData.bakedGI, occlusion, inputData.positionWS,
                                   inputData.normalWS, inputData.viewDirectionWS, inputData.normalizedScreenSpaceUV);
    color.a = alpha;
    SplatmapFinalColor(color, inputData.fogCoord);

    // Dynamic lighting: emulate SplatmapFinalColor() by scaling gbuffer material properties. This will not give the same results
    // as forward renderer because we apply blending pre-lighting instead of post-lighting.
    // Blending of smoothness and normals is also not correct but close enough?
    brdfData.albedo.rgb *= alpha;
    brdfData.diffuse.rgb *= alpha;
    brdfData.specular.rgb *= alpha;
    brdfData.reflectivity *= alpha;
    inputData.normalWS = inputData.normalWS * alpha;
    smoothness *= alpha;

    return PackGBuffersBRDFData(brdfData, inputData, smoothness, color.rgb, occlusion);
#else

#ifdef _WILDS_CLIFF
    albedo = WildsAlpine(albedo, inputData.positionWS, inputData.normalWS, rock);
#elif defined(TERRAIN_SPLAT_BASEPASS)
    albedo = WildsFarRock(albedo, inputData.positionWS, inputData.normalWS);
#endif
#ifndef TERRAIN_SPLAT_ADDPASS
    albedo = WildsForest(albedo, IN.uvMainAndLM.xy, inputData.positionWS, inputData.normalWS.y, rock, smoothness);
#endif
    // The Wilds lighting instead of URP's PBR (measured -6 ms on an Adreno 610, the same matte forest floor)
    half4 color = half4(WildsTerrainLighting(inputData, albedo, smoothness, occlusion), alpha);

    SplatmapFinalColor(color, inputData.fogCoord);
#ifndef TERRAIN_SPLAT_ADDPASS
    color.rgb = WildsGrade(color.rgb, IN.wildsFog);    // The Wilds: height fog + ACES
#endif

    outColor = half4(color.rgb, 1.0h);

#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
#endif
}

// Shadow pass

// Shadow Casting Light geometric parameters. These variables are used when applying the shadow Normal Bias and are set by UnityEngine.Rendering.Universal.ShadowUtils.SetupShadowCasterConstantBuffer in com.unity.render-pipelines.universal/Runtime/ShadowUtils.cs
// For Directional lights, _LightDirection is used when applying shadow Normal Bias.
// For Spot lights and Point lights, _LightPosition is used to compute the actual light direction because it is different at each shadow caster geometry vertex.
float3 _LightDirection;
float3 _LightPosition;

struct AttributesLean
{
    float4 position     : POSITION;
    float3 normalOS       : NORMAL;
    float2 texcoord     : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct VaryingsLean
{
    float4 clipPos      : SV_POSITION;
    float2 texcoord     : TEXCOORD0;
    UNITY_VERTEX_OUTPUT_STEREO
};

VaryingsLean ShadowPassVertex(AttributesLean v)
{
    VaryingsLean o = (VaryingsLean)0;
    UNITY_SETUP_INSTANCE_ID(v);
    TerrainInstancing(v.position, v.normalOS, v.texcoord);

    float3 positionWS = TransformObjectToWorld(v.position.xyz);
    float3 normalWS = TransformObjectToWorldNormal(v.normalOS);

#if _CASTING_PUNCTUAL_LIGHT_SHADOW
    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
#else
    float3 lightDirectionWS = _LightDirection;
#endif

    float4 clipPos = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));

#if UNITY_REVERSED_Z
    clipPos.z = min(clipPos.z, UNITY_NEAR_CLIP_VALUE);
#else
    clipPos.z = max(clipPos.z, UNITY_NEAR_CLIP_VALUE);
#endif

    o.clipPos = clipPos;

    o.texcoord = v.texcoord;

    return o;
}

half4 ShadowPassFragment(VaryingsLean IN) : SV_TARGET
{
#ifdef _ALPHATEST_ON
    ClipHoles(IN.texcoord);
#endif
    return 0;
}

// Depth pass

VaryingsLean DepthOnlyVertex(AttributesLean v)
{
    VaryingsLean o = (VaryingsLean)0;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    TerrainInstancing(v.position, v.normalOS);
    o.clipPos = TransformObjectToHClip(v.position.xyz);
    o.texcoord = v.texcoord;
    return o;
}

half4 DepthOnlyFragment(VaryingsLean IN) : SV_TARGET
{
#ifdef _ALPHATEST_ON
    ClipHoles(IN.texcoord);
#endif
#ifdef SCENESELECTIONPASS
    // We use depth prepass for scene selection in the editor, this code allow to output the outline correctly
    return half4(_ObjectId, _PassValue, 1.0, 1.0);
#endif
    return IN.clipPos.z;
}

#endif
