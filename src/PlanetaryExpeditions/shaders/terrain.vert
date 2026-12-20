#version 450
#include "push.glsl"
layout(location = 0) in vec3 inPos;
layout(location = 1) in vec3 inNormal;
layout(location = 2) in vec3 inColor;
layout(location = 0) out vec3 vNormal;
layout(location = 1) out vec3 vColor;
layout(location = 2) out vec3 vPos;
void main()
{
    // A zero normal marks label text, placed in pixels from the window's top left corner.
    bool label = dot(inNormal, inNormal) == 0.0;
    gl_Position = label ? vec4(inPos.xy / pc.viewport * 2.0 - 1.0, 0.0, 1.0) : pc.viewProj * vec4(inPos, 1.0);
    vNormal = inNormal;
    vColor = inColor;
    vPos = inPos;
}
