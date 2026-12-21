#version 450
#include "../terrain-contract.glsl"
layout(location=ATTR_POSITION) in vec3 ray;
layout(location=ATTR_NORMAL) in vec3 signedDisk;
layout(location=ATTR_COLOR) in vec3 solarLimb;
layout(location=0) out vec2 disk;
layout(location=1) flat out vec3 sun;
layout(location=2) flat out float moon;
void main()
{
    vec4 clip=pc.ViewProjection*vec4(ray,0.0); // unit direction at infinity, ignores translation
    gl_Position=vec4(clip.xy,clip.w*0.999,clip.w);
    disk=signedDisk.xy;
    moon=signedDisk.z;
    sun=solarLimb;
}
