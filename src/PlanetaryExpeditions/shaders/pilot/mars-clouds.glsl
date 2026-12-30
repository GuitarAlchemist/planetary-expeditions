// A thin sheet of water-ice cloud high above Jezero, lit before the sun reaches the ground. An illustration, not the
// weather of a day: only the radius is a measured value. The height is within what one study found in some cases
// (40 to 50 km); the amount of ice, its pattern and its light are chosen to stay faint.
// Pasted in after mars-atmosphere.glsl, for the sky's own pass only. Lengths are in km, light is linear RGB.
//
// Cost: one flat evaluation per sky pixel, no marching, no texture, no loop: 1 shell crossing and 4 noise samples
// (16 integer hashes). The sky is drawn once, first, so the worst case is every pixel of the window, once per frame.

const float marsRadiusKm = 3389.5;
const float cloudHeightKm = 45.0; // assumed
const float shellGapKm2 = cloudHeightKm * (2.0 * marsRadiusKm + cloudHeightKm); // (R + h)^2 - R^2, without losing digits

// Seen from the sheet, the ground's edge is 9.285 degrees below level: the sine of that, downwards.
const float limbSine = -sqrt(shellGapKm2) / (marsRadiusKm + cloudHeightKm);
const float sunHalfWidthSine = 0.00305; // half the sun's disc seen from Mars, 0.175 degrees

#ifdef CLOUDY_DAY
const float thickestOpticalDepth = 0.55;                   // assumed: a day with clouds one sees at a glance, as on the photos of sols 691 and 738
#else
const float thickestOpticalDepth = 0.12;                   // assumed, straight through the densest streak
#endif
const vec3 directIceLight = 0.75 * vec3(0.92, 0.95, 1.0);  // assumed, looking right at the sun; not a calibrated color
const float diffuseShare = 0.3;                            // assumed part of the sky's own light the ice sends on

// Geometry: where a look upwards crosses the sheet, from the center of Mars. The eye stands on the sphere, y is up.
vec3 cloudPoint(vec3 direction)
{
    float climb = marsRadiusKm * direction.y;
    float distanceKm = shellGapKm2 / (climb + sqrt(climb * climb + shellGapKm2));
    return vec3(0.0, marsRadiusKm, 0.0) + distanceKm * direction;
}

// Direct light: how much of the sun's disc clears Mars at this point of the sheet, not at the eye. Each point has its
// own up, so the edge of the night crosses the sky instead of switching it off.
float sunOnCloud(vec3 point, vec3 toSun)
{
    float sunSine = dot(normalize(point), toSun);
    return smoothstep(limbSine - sunHalfWidthSine, limbSine + sunHalfWidthSine, sunSine);
}

float cloudNoise(vec2 cells, int seed)
{
    ivec2 i = ivec2(floor(cells));
    vec2 t = smoothstep(vec2(0.0), vec2(1.0), cells - floor(cells));
    i += ivec2(seed, -seed);
    float low = mix(mineralTone(i), mineralTone(i + ivec2(1, 0)), t.x);
    float high = mix(mineralTone(i + ivec2(0, 1)), mineralTone(i + ivec2(1, 1)), t.x);
    return mix(low, high, t.y);
}

// Opacity: long soft streaks, 0 to 1. Seeded and still: no simulated time reaches the shaders, so nothing drifts.
float cloudPattern(vec2 km)
{
    const vec2 along = vec2(0.906, 0.423); // assumed direction of the streaks
    vec2 p = vec2(dot(km, along), dot(km, vec2(-along.y, along.x)));
    p.y += 16.0 * cloudNoise(p / 70.0, 691); // bends them
    float sheet = cloudNoise(p / vec2(130.0, 48.0), 738);
    float streaks = cloudNoise(p / vec2(64.0, 13.0), 45);
    float threads = cloudNoise(p / vec2(27.0, 4.5), 9);
    return smoothstep(0.30, 0.95, 0.50 * sheet + 0.32 * streaks + 0.18 * threads);
}

float cloudOpacity(vec3 point, vec3 direction)
{
    float slant = 1.0 / dot(direction, normalize(point)); // at most 6.2, at the horizon
    return 1.0 - exp(-thickestOpticalDepth * cloudPattern(point.xz) * slant);
}

// Lighting: ice sends sunlight mostly forward. The diffuse part stays when the direct one is gone.
vec3 cloudLight(vec3 point, vec3 direction, vec3 toSun, vec3 sky)
{
    float forward = pow(0.5 + 0.5 * dot(direction, toSun), 4.0);
    vec3 direct = directIceLight * mix(0.35, 1.0, forward) * sunOnCloud(point, toSun);
    return direct + diffuseShare * sky;
}

// The sheet is above nearly all the dust: its light is added behind the dust's own, and the dust dims it on the way
// down. That also fades it out towards the horizon, where the pattern would get finer than a pixel.
vec3 cloudySky(vec3 direction, vec3 toSun)
{
    vec3 sky = dustySky(direction, toSun);
    if (direction.y <= 0.0) return sky;
    vec3 point = cloudPoint(direction);
    float seen = cloudOpacity(point, direction) * exp(-dustOpticalDepth / direction.y);
    return sky + seen * cloudLight(point, direction, toSun, sky);
}

// PLANETARY_MARS_CLOUDS=probe: red is the direct light alone, green the opacity, blue marks the sky above the horizon.
// Linear values; the sRGB picture encodes them.
vec3 cloudProbe(vec3 direction, vec3 toSun)
{
    if (direction.y <= 0.0) return vec3(0.0);
    vec3 point = cloudPoint(direction);
    return vec3(sunOnCloud(point, toSun), cloudOpacity(point, direction), 1.0);
}

#ifdef WEATHER_MOVING_CLOUDS
// Only the pattern moves. Shell geometry, local sunlight, blue aureole, and horizon stay unchanged.
vec3 cloudySkyDrift(vec3 direction, vec3 toSun, vec2 offsetKm)
{
    vec3 sky = dustySky(direction, toSun);
    if (direction.y <= 0.0) return sky;
    vec3 point = cloudPoint(direction);
    float slant = 1.0 / dot(direction, normalize(point));
    float seen = (1.0 - exp(-thickestOpticalDepth * cloudPattern(point.xz - offsetKm) * slant))
                 * exp(-dustOpticalDepth / direction.y);
    return sky + seen * cloudLight(point, direction, toSun, sky);
}
vec3 movingCloudySky(vec3 direction, vec3 toSun)
{
    if (pc.LightX.w == 0.0 && pc.LightY.w == 0.0) return cloudySky(direction, toSun);
    return cloudySkyDrift(direction, toSun, vec2(pc.LightX.w, pc.LightY.w));
}
#endif
