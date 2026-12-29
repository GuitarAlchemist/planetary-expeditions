// What the terrain's stages share with C#. The numbers are not written here: the build generates the include from
// TerrainShaderContract.props, the same source as terrain-contract.glsl and TerrainShaderContract.g.cs.
// No "module" line on purpose: without one, Slang keeps every name importable, and the generated include has no "public".
#include "terrain-contract.hlsli"

// Depth comparison and texture in one descriptor, as sampler2DShadow in GLSL.
[[vk::binding(SHADOW_MAP_BINDING, SHADOW_MAP_SET)]] Sampler2DShadow shadowMap;

// The C# label mesh marks screen-space text with a zero normal: placed in pixels, unlit. Same rule as terrain-label.glsl.
bool isLabelVertex(float3 normal)
{
    return dot(normal, normal) == 0.0;
}
