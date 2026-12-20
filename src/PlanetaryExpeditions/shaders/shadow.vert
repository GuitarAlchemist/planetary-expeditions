#version 450
#include "terrain-contract.glsl"
layout(location = ATTR_POSITION) in vec3 inPos;
layout(location = ATTR_NORMAL) in vec3 inNormal;
void main()
{
    // Label text casts no shadow: it goes outside the map.
    vec4 p = vec4(inPos, 1.0);
    gl_Position = dot(inNormal, inNormal) == 0.0 ? vec4(2.0) : vec4(dot(pc.LightX, p), dot(pc.LightY, p), dot(pc.LightDepth, p), 1.0);
}
