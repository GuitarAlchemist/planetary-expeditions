#version 450
// MSBuild generates this include in obj from TerrainShaderContract.props. Edit the .props, not the output.
#include "terrain-contract.glsl"
#include "terrain-label.glsl" // Hand-written rule shared by the terrain and shadow passes.
layout(location = ATTR_POSITION) in vec3 inPos;
layout(location = ATTR_NORMAL) in vec3 inNormal;
layout(location = ATTR_COLOR) in vec3 inColor;
// The GPU interpolates these outputs across each triangle.
// Their locations match the inputs in terrain.frag.
// Scale example: one 512 x 512 Jezero tile has 522,242 terrain triangles before clipping.
layout(location = VARYING_POSITION) out vec3 outPos;
layout(location = VARYING_NORMAL) out vec3 outNormal;
layout(location = VARYING_COLOR) out vec3 outColor;
void main()
{
    // Screen-space labels use pixel coordinates measured from the top-left corner.
    bool isLabel = isLabelVertex(inNormal);
    if (isLabel)
    {
        gl_Position = vec4(inPos.xy / pc.Viewport * 2.0 - 1.0, 0.0, 1.0);
    }
    else
    {
        gl_Position = pc.ViewProjection * vec4(inPos, 1.0);
    }

    outPos = inPos;
    outNormal = inNormal;
    outColor = inColor;
}
