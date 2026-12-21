#version 450
#include "../terrain-contract.glsl"
layout(location=0) flat in vec3 normal;
layout(location=1) flat in float albedo;
layout(location=0) out vec4 color;
void main()
{
    vec3 solar=-normalize(pc.LightDepth.xyz);
    // Illuminated measured shape; faint illustrative fill, not photometry.
    float light=.010+albedo*max(dot(normalize(normal),solar),0.0);
    color=vec4(light*vec3(1.0,.94,.87),1.0);
}
