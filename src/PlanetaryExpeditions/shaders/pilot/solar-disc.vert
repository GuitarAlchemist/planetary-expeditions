#version 450
// Turns a small quad towards the scene's sun, infinitely far away. The direction is read from the light matrix that
// shades the ground and casts its shadows, so the disc cannot point anywhere else.
#include "../terrain-contract.glsl"
layout(location = ATTR_POSITION) in vec3 corner; // xy: place on the quad, in solar radii from its middle
layout(location = ATTR_COLOR) in vec3 between;   // dust's optical depth, planet's radius in dust heights, 1: level horizon hides
layout(location = 0) out vec2 disk;
layout(location = 1) out float aboveHorizon;
layout(location = 2) flat out float light;

const float solarRadiusKm = 695700.0;
const float meanDistanceKm = 1.524 * 149597870.7;
const float sunSine = solarRadiusKm / meanDistanceKm; // of half the apparent width, 0.1748 degrees
const float sunTangent = sunSine / sqrt(1.0 - sunSine * sunSine);

// Depth in the sun's view grows away from the sun.
vec3 towardsSun(vec3 lightDepth)
{
    return -normalize(lightDepth);
}

// The look towards a place on the quad. On a plane at distance 1 facing the sun, a circle as wide as the tangent is
// exactly the cone of looks that meet the sun.
vec3 sunRay(vec3 toSun, vec2 place)
{
    vec3 across; // any direction square to the sun's; level unless the sun is near straight up or down
    if (toSun.y * toSun.y < 0.98) across = normalize(vec3(-toSun.z, 0.0, toSun.x));
    else across = normalize(vec3(0.0, toSun.z, -toSun.y));
    vec3 along = cross(toSun, across);
    return toSun + sunTangent * (place.x * across + place.y * along);
}

// The disc's brightness, where 1 is a white surface facing the sun without air: light spread over a half space is that
// much weaker than its source, whose size in the sky is known. About 107000 without dust, so a picture shows it white.
// Dust dims it along a slanted path through one even layer on a round planet: 1 layer overhead, about 25 at the horizon.
float sunlight(float sunHeight, float opticalDepth, float planetHeights)
{
    float climb = planetHeights * max(sunHeight, 0.0);
    float layers = sqrt(climb * climb + 2.0 * planetHeights + 1.0) - climb;
    return exp(-opticalDepth * layers) / (sunSine * sunSine);
}

void main()
{
    vec3 toSun = towardsSun(pc.LightDepth.xyz);
    vec3 ray = sunRay(toSun, corner.xy);
    vec4 clip = pc.ViewProjection * vec4(ray, 0.0); // a direction: walking does not move it
    gl_Position = vec4(clip.xy, 0.999 * clip.w, clip.w); // in front of the cleared depth only; behind the eye w < 0 clips it
    disk = corner.xy;
    aboveHorizon = mix(1.0, ray.y, between.z);
    light = sunlight(toSun.y, between.x, between.y);
}
