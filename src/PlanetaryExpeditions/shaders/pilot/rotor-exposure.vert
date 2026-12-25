#version 450
#include "../terrain-contract.glsl"
#include "flight-pose.glsl"
layout(location = ATTR_POSITION) in vec3 inPos;
layout(location = ATTR_NORMAL) in vec3 inNormal;
layout(location = ATTR_COLOR) in vec3 inColor;
layout(location = 0) out vec4 outBlade;
// Finite exposure follows the same live position and centered rotor phase as the opaque blades.
void main()
{
    gl_Position = pc.ViewProjection * vec4(placeFlight(inPos), 1.0);
    // Interpolate premultiplied colour, not straight colour at the transparent blade tips.
    outBlade = vec4(inColor * inNormal.x, inNormal.x);
}
