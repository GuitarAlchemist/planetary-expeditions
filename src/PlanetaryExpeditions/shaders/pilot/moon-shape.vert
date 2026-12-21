#version 450
#include "../terrain-contract.glsl"
layout(location=ATTR_POSITION) in vec3 ray;
layout(location=ATTR_NORMAL) in vec3 surfaceNormal;
layout(location=ATTR_COLOR) in vec3 shapeData;
layout(location=0) flat out vec3 normal;
layout(location=1) flat out float albedo;
void main()
{
    vec4 clip=pc.ViewProjection*vec4(ray,0);
    gl_Position=vec4(clip.xy,(0.95+0.01*shapeData.x)*clip.w,clip.w);
    normal=surfaceNormal;
    albedo=shapeData.y;
}
