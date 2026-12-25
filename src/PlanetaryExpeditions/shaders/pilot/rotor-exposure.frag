#version 450
#include "../terrain-contract.glsl"
layout(location = 0) in vec4 inBlade;
layout(location = 0) out vec4 outVeil;
// Diffuse approximation, separate from the opaque PBR surface and sharp shadow pass.
void main()
{
    float sun = max(-normalize(pc.LightDepth.xyz).y, 0.0);
    outVeil = vec4(inBlade.rgb * (0.15 + 1.1 * sun), inBlade.a);
}
