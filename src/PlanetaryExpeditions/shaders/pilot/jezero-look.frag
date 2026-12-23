#version 450
// Valid default variant for editors. The runtime supplies the configured values.
#ifndef JEZERO_CONFIGURED
#define JEZERO_DUST false
#define JEZERO_GRAIN false
#define JEZERO_CENTER_TAP false
#define JEZERO_PROBE false
#define JEZERO_SHADOW_SHIFT 0.0
#endif
#include "../terrain-contract.glsl"
#include "../terrain-label.glsl"
layout(location = VARYING_NORMAL) in vec3 vNormal;
layout(location = VARYING_COLOR) in vec3 vColor;
layout(location = VARYING_POSITION) in vec3 vPos;
layout(set = SHADOW_MAP_SET, binding = SHADOW_MAP_BINDING) uniform sampler2DShadow shadowMap;
layout(location = 0) out vec4 outColor;

// Deterministic value noise in world metres, independent of tile and camera.
// Integer mixing constants decorrelate neighboring lattice coordinates.
float mineralTone(ivec2 cell)
{
    const uint eastMix = 0x9e3779b9u;
    const uint northMix = 0x85ebca6bu;
    const uint avalancheMix = 0x7feb352du;
    uint v = uint(cell.x) * eastMix ^ uint(cell.y) * northMix;
    v = (v ^ (v >> 16u)) * avalancheMix;
    v ^= v >> 15u;
    return float(v >> 8u) / 16777215.0;
}

// Sample one signed, zero-centered grain band at a fixed scale in world metres.
// Fade the band as a pixel covers a cell, so distant grains do not shimmer.
float grainBand(vec2 worldMeters, vec2 footprintMeters, float cellMeters)
{
    vec2 grid = worldMeters / cellMeters;
    ivec2 i = ivec2(floor(grid));
    vec2 t = smoothstep(vec2(0.0), vec2(1.0), fract(grid));
    float low = mix(mineralTone(i), mineralTone(i + ivec2(1, 0)), t.x);
    float high = mix(mineralTone(i + ivec2(0, 1)), mineralTone(i + ivec2(1, 1)), t.x);
    // Fade a frequency before its cells become smaller than one screen pixel.
    float cellCoverage = max(footprintMeters.x, footprintMeters.y) / cellMeters;
    return (mix(low, high, t.y) - 0.5) * (1.0 - smoothstep(0.35, 1.0, cellCoverage));
}

// How much of the sun reaches the point: 0 in full shadow, softened over 3 x 3 texels.
// Return direct Sun visibility in [0, 1], before applying the surface angle.
// The center tap and texel shift are diagnostic controls for the walking replay.
float sunlight()
{
    vec4 p = vec4(vPos, 1.0);
    vec3 at = vec3(vec2(dot(pc.LightX, p), dot(pc.LightY, p)) * 0.5 + 0.5, min(dot(pc.LightDepth, p), 1.0)); // past the map's depth: lit
    at.x += JEZERO_SHADOW_SHIFT / float(textureSize(shadowMap, 0).x);
    if (JEZERO_CENTER_TAP) return texture(shadowMap, at);
    vec2 texel = 1.0 / vec2(textureSize(shadowMap, 0));
    float lit = 0.0;
    for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
            lit += texture(shadowMap, at + vec3(vec2(x, y) * texel, 0.0));
    return lit / 9.0;
}

// @SOIL_DECLARATIONS@
// @ATMOSPHERE_DECLARATIONS@
// Keep labels unlit; shade near terrain from the Sun, then layer the soil detail.
void main()
{
    if (isLabelVertex(vNormal))
    {
        // @ATMOSPHERE_SKY@
        outColor = vec4(vColor, 1.0);
        return;
    }

    vec3 n = normalize(vNormal);
    vec3 toSun = -normalize(pc.LightDepth.xyz); // depth grows away from the sun
    float visibility = sunlight();
    if (JEZERO_PROBE)
    {
        // Red is linear light visibility encoded by the sRGB attachment.
        // Green and blue hold the two bytes of the world height, useful for rejecting foreground occlusion.
        uint millimetres = uint(round(clamp(vPos.y + 10.0, 0.0, 65.534) * 1000.0)) + 1u;
        vec2 bytes = vec2(float((millimetres >> 8u) & 255u), float(millimetres & 255u)) / 255.0;
        vec2 linearBytes = mix(pow((bytes + 0.055) / 1.055, vec2(2.4)), bytes / 12.92,
                               lessThanEqual(bytes, vec2(0.04045)));
        outColor = vec4(visibility, linearBytes, 1.0);
        return;
    }
    float sun = max(dot(n, toSun), 0.0) * visibility;
    float sky = 0.5 + 0.5 * n.y;
    vec3 litTerrain = vColor * (0.05 + 0.10 * sky + 1.1 * sun);
    const bool groundGrainEnabled = JEZERO_GRAIN;
    if (groundGrainEnabled)
    {
        const float fullGrainToMeters = 24.0;
        const float grainEndsAtMeters = 90.0;
        const float fineCellMeters = 0.075;
        const float broadCellMeters = 0.32;
        const float fineAmplitude = 0.34;
        const float broadAmplitude = 0.26;
        const float slopeFadeStart = 0.20;
        const float slopeFadeEnd = 0.62;
        vec2 worldMeters = vPos.xz;
        vec2 footprintMeters = fwidth(worldMeters);
        float depthMeters = 1.0 / gl_FragCoord.w;
        if (depthMeters < grainEndsAtMeters && n.y > slopeFadeStart)
        {
            float grain = fineAmplitude * grainBand(worldMeters, footprintMeters, fineCellMeters)
                        + broadAmplitude * grainBand(worldMeters, footprintMeters, broadCellMeters);
            float visible = (1.0 - smoothstep(fullGrainToMeters, grainEndsAtMeters, depthMeters))
                          * smoothstep(slopeFadeStart, slopeFadeEnd, n.y);
            litTerrain *= 1.0 + visible * grain;
        }
    }
    // @SOIL_BLEND@
    const bool dustEnabled = JEZERO_DUST;
    if (dustEnabled)
    {
        // Perspective clip W is forward depth in metres; the fragment exposes its reciprocal.
        // This is a distance cue, not a radiometric model. The existing early label return bypasses it.
        const float clearForegroundMeters = 1000.0;
        const float dustEfoldMeters = 10500.0;
        const vec3 daylightDustLinear = vec3(0.43, 0.28, 0.18);
#ifdef JEZERO_CONFIGURED
        // @DaySkyGradient.DustTransitionGlsl@
#else
        // The standalone editor variant never enables dust; these unused values only make it valid GLSL.
        const float nightSunY = -1.0;
        const float daySunY = 0.0;
        const vec3 nightHorizonLinear = vec3(0.0);
#endif
        float depthMeters = 1.0 / gl_FragCoord.w;
        if (depthMeters > clearForegroundMeters)
        {
            float inDustMeters = depthMeters - clearForegroundMeters;
            float transmittance = exp(-inDustMeters / dustEfoldMeters);
            const float dustBlendScale = 0.40;
            float dustWeight = dustBlendScale * (1.0 - transmittance);
            vec3 dustColorLinear = daylightDustLinear;
            // Saturated day bypasses the interpolation to retain the exact daytime image.
            if (toSun.y < daySunY)
            {
                float availableDaylight = smoothstep(nightSunY, daySunY, toSun.y);
                dustColorLinear = mix(nightHorizonLinear, daylightDustLinear, availableDaylight);
            }
            litTerrain = mix(litTerrain, dustColorLinear, dustWeight);
        }
    }
    // @ATMOSPHERE_BLEND@
    outColor = vec4(litTerrain, 1.0);
}
