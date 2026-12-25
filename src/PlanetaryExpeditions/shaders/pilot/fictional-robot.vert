#version 450
#include "../terrain-contract.glsl"
layout(location=ATTR_POSITION) in vec3 position;
layout(location=ATTR_NORMAL) in vec3 normal;
layout(location=ATTR_COLOR) in vec3 baseKey;
layout(location=3) in vec3 partLocal;
layout(location=0) out vec3 worldPosition;
layout(location=1) out vec3 worldNormal;
layout(location=2) flat out int materialId;
layout(location=3) flat out vec3 eye;
layout(location=4) out vec3 localPosition;
// @BLENDER_MATERIAL_PALETTE@

void main()
{
    gl_Position=pc.ViewProjection*vec4(position,1.0);
    worldPosition=position;
    worldNormal=normal;
    localPosition=partLocal;
    // Each triangle carries identical authored RGB exactly, validated on the CPU.
    materialId=-1;
    for(int i=0;i<MaterialCount;i++)
        if(all(lessThan(abs(BaseRough[i].rgb-baseKey),vec3(0.000001)))) materialId=i;
    vec4 e=inverse(pc.ViewProjection)*vec4(0,0,1,0);
    eye=e.xyz/e.w;
}
