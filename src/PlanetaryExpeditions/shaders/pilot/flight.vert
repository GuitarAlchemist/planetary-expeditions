#version 450
#include "../terrain-contract.glsl"
#include "flight-pose.glsl"
layout(location = ATTR_POSITION) in vec3 inPos;
layout(location = ATTR_NORMAL) in vec3 inNormal;
layout(location = ATTR_COLOR) in vec3 inColor;
layout(location = VARYING_POSITION) out vec3 outPos;
layout(location = VARYING_NORMAL) out vec3 outNormal;
layout(location = VARYING_COLOR) out vec3 outColor;
void main()
{
    outPos = placeFlight(inPos);
    outNormal = rotateFlight(inNormal);
    outColor = inColor;
    gl_Position = pc.ViewProjection * vec4(outPos, 1.0);
}
