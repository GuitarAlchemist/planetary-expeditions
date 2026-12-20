#version 450
#include "push.glsl"
layout(location = 0) in vec3 inPos;
layout(location = 1) in vec3 inNormal;
void main()
{
    // Label text casts no shadow: it goes outside the map.
    vec4 p = vec4(inPos, 1.0);
    gl_Position = dot(inNormal, inNormal) == 0.0 ? vec4(2.0) : vec4(dot(pc.light[0], p), dot(pc.light[1], p), dot(pc.light[2], p), 1.0);
}
