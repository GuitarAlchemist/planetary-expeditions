#version 450
// MSBuild generates this include in obj from TerrainShaderContract.props. Edit the .props, not the output.
#include "terrain-contract.glsl"
#include "terrain-label.glsl" // Hand-written rule shared by the terrain and shadow passes.
layout(location = VARYING_POSITION) in vec3 inPos;
layout(location = VARYING_NORMAL) in vec3 inNormal;
layout(location = VARYING_COLOR) in vec3 inColor;
layout(set = SHADOW_MAP_SET, binding = SHADOW_MAP_BINDING) uniform sampler2DShadow shadowMap;
layout(location = 0) out vec4 outColor;

// How much of the sun reaches the point: 0 in full shadow, softened over 3 x 3 texels.
float sunlight()
{
    vec4 p = vec4(inPos, 1.0);
    // Put this point in the same sun-space coordinates as shadow.vert.
    // Remap x/y to texture coordinates; the third value is the depth to compare.
    vec3 at = vec3(vec2(dot(pc.LightX, p), dot(pc.LightY, p)) * 0.5 + 0.5, min(dot(pc.LightDepth, p), 1.0)); // past the map's depth: lit
    vec2 texel = 1.0 / vec2(textureSize(shadowMap, 0));
    // Each comparison asks if the point is visible from the sun. Average nine neighbors
    // so that partial coverage softens the shadow edge instead of making it a hard step.
    float lit = 0.0;
    for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
            lit += texture(shadowMap, at + vec3(vec2(x, y) * texel, 0.0));
    return lit / 9.0;
}

void main()
{
    if (isLabelVertex(inNormal))
    {
        outColor = vec4(inColor, 1.0);
        return;
    }

    vec3 n = normalize(inNormal);
    vec3 toSun = -normalize(pc.LightDepth.xyz); // depth grows away from the sun
    // Facing the sun and not being blocked are separate: multiply the two factors.
    float sun = max(dot(n, toSun), 0.0) * sunlight();
    float sky = 0.5 + 0.5 * n.y;
    outColor = vec4(inColor * (0.05 + 0.10 * sky + 1.1 * sun), 1.0);
}
