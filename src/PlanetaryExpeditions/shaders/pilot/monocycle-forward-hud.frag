#version 450
#include "../terrain-contract.glsl"
layout(location = VARYING_POSITION) in vec3 inPos;
layout(location = VARYING_COLOR) in vec3 inColor;
layout(location = 0) out vec4 outVeil;
vec4 forwardHudVeil(vec3 color, float coverage)
{
    float alpha=clamp(coverage,0.0,0.88);
    return vec4(color*alpha,alpha);
}
void main()
{
    outVeil=forwardHudVeil(inColor,inPos.z);
    if(outVeil.a<=0.0) discard;
}