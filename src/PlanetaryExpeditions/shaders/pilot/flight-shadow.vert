#version 450
#include "../terrain-contract.glsl"
#include "flight-pose.glsl"
layout(location = ATTR_POSITION) in vec3 inPos;
void main()
{
    vec4 p = vec4(placeFlight(inPos), 1.0);
    gl_Position = vec4(dot(pc.LightX, p), dot(pc.LightY, p), dot(pc.LightDepth, p), 1.0);
}
