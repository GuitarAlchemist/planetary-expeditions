#version 450
#include "../terrain-contract.glsl"
layout(location=ATTR_POSITION) in vec3 position;
layout(location=ATTR_NORMAL) in vec3 normal;
layout(location=ATTR_COLOR) in vec3 uvAndMaterial;
layout(location=0) out vec3 worldPosition;
layout(location=1) out vec3 worldNormal;
layout(location=2) out vec2 uv;
layout(location=3) flat out float material;
layout(location=4) flat out vec3 eye;

void main()
{
    gl_Position = pc.ViewProjection * vec4(position, 1.0);
    worldPosition = position;
    worldNormal = normal;
    uv = uvAndMaterial.xy;
    material = uvAndMaterial.z;
    // For a perspective projection the eye has clip x=y=w=0, with nonzero z.
    vec4 homogeneousEye = inverse(pc.ViewProjection) * vec4(0, 0, 1, 0);
    eye = homogeneousEye.xyz / homogeneousEye.w;
}
