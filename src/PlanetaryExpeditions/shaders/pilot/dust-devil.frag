#version 450
// Valid default variant for editors. The runtime supplies the configured value.
#ifndef DUST_DEVIL_PROBE
#define DUST_DEVIL_PROBE false
#endif
#include "../terrain-contract.glsl"
#include "dust-devil.glsl"
layout(location = 0) in vec3 inCard;
layout(location = 1) flat in vec4 inMoment;
layout(location = 0) out vec4 outVeil; // blended as outVeil.rgb + (1 - outVeil.a) * picture
void main()
{
    vec3 toSun = -normalize(pc.LightDepth.xyz); // depth grows away from the sun
    outVeil = dustVeil(inCard, inMoment, toSun);
    if (outVeil.a == 0.0) discard;
    if (DUST_DEVIL_PROBE) outVeil = probeVeil(outVeil.a);
}
