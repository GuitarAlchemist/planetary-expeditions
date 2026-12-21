#version 450
// MSBuild generates this include in obj from TerrainShaderContract.props. Edit the .props, not the output.
#include "terrain-contract.glsl"
#include "terrain-label.glsl" // Hand-written rule shared by the terrain and shadow passes.
layout(location = ATTR_POSITION) in vec3 inPos;
layout(location = ATTR_NORMAL) in vec3 inNormal;
void main()
{
    // Label text casts no shadow: it goes outside the map.
    vec4 p = vec4(inPos, 1.0);
    // This pass records the depth of the closest caster seen from the sun.
    // sunlight() in terrain.frag later compares against that depth.
    gl_Position = isLabelVertex(inNormal)
        ? vec4(2.0) // Label: place it outside the shadow map.
        : vec4(dot(pc.LightX, p), dot(pc.LightY, p), dot(pc.LightDepth, p), 1.0); // Terrain: project from the sun.
}
