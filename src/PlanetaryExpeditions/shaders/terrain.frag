#version 450
#include "push.glsl"
layout(location = 0) in vec3 vNormal;
layout(location = 1) in vec3 vColor;
layout(location = 2) in vec3 vPos;
layout(set = 0, binding = 0) uniform sampler2DShadow shadowMap;
layout(location = 0) out vec4 outColor;

// How much of the sun reaches the point: 0 in full shadow, softened over 3 x 3 texels.
float sunlight()
{
    vec4 p = vec4(vPos, 1.0);
    vec3 at = vec3(vec2(dot(pc.light[0], p), dot(pc.light[1], p)) * 0.5 + 0.5, min(dot(pc.light[2], p), 1.0)); // past the map's depth: lit
    vec2 texel = 1.0 / vec2(textureSize(shadowMap, 0));
    float lit = 0.0;
    for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
            lit += texture(shadowMap, at + vec3(vec2(x, y) * texel, 0.0));
    return lit / 9.0;
}

void main()
{
    if (dot(vNormal, vNormal) == 0.0)
    {
        outColor = vec4(vColor, 1.0);
        return;
    }

    vec3 n = normalize(vNormal);
    vec3 toSun = -normalize(pc.light[2].xyz); // depth grows away from the sun
    float sun = max(dot(n, toSun), 0.0) * sunlight();
    float sky = 0.5 + 0.5 * n.y;
    outColor = vec4(vColor * (0.05 + 0.10 * sky + 1.1 * sun), 1.0);
}
