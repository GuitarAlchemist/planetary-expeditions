#version 450
#include "../terrain-contract.glsl"
layout(location=ATTR_POSITION) in vec3 corner;
layout(location=ATTR_NORMAL) in vec3 planetRadius;
layout(location=ATTR_COLOR) in vec3 planetDirection;
layout(location=0) out vec3 ray;
layout(location=1) flat out float radius;
layout(location=2) flat out vec3 center;
void main()
{
    // Same orthogonal perspective basis as the Mars atmosphere's viewRay.
    mat4 rows=transpose(pc.ViewProjection);
    ray=rows[3].xyz + corner.x*rows[0].xyz/dot(rows[0].xyz,rows[0].xyz)
                    + corner.y*rows[1].xyz/dot(rows[1].xyz,rows[1].xyz);
    radius=planetRadius.x;
    center=planetDirection;
    gl_Position=vec4(corner.xy,0.999,1.0);
}
