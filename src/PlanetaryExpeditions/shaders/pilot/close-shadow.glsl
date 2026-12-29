// PROTOTYPE. Included only by OrbitalDress.Fragment, which also gives the constants.
layout(set=1,binding=0) uniform sampler2D nearShadowMap; // read without comparison: each tap has its own bias

// x: how much sun reaches the point. y: how much the fine map had to say, 1 inside, 0 outside, blended over its rim.
// The bias follows the surface the point lies on, tap by tap. Lifting the point instead made every shadow too short.
vec2 nearSun(float wide, vec3 surfaceDx, vec3 surfaceDy)
{
    vec3 x = normalize(pc.LightX.xyz), y = normalize(pc.LightY.xyz), z = normalize(pc.LightDepth.xyz);
    vec3 from = vPos - NEAR_CENTER;
    vec2 side = vec2(dot(x, from), dot(y, from)) / NEAR_HALF; // the same axes as CloseShadow.Axes
    float rim = max(abs(side.x), abs(side.y));
    float weight = 1.0 - smoothstep(0.90, 0.97, rim);
    // The taps below span three texels. Where a pixel covers more ground than that, shadow edges would flicker at each step.
    weight *= 1.0 - smoothstep(0.021, 0.063, max(length(surfaceDx), length(surfaceDy)));
    if (weight <= 0.0) return vec2(wide, 0.0);

    vec3 face = normalize(cross(surfaceDx, surfaceDy));
    float towards = dot(face, z);
    float lit = 0.0;
    if (abs(towards) >= 0.02) // a face the sun only grazes gets none
    {
        float metres = length(pc.LightDepth.xyz); // depth per metre
        vec2 rise = -vec2(dot(face, x), dot(face, y)) / towards * metres * 2.0 * NEAR_HALF; // depth per whole map
        float depth = dot(pc.LightDepth, vec4(vPos, 1.0));
        vec2 at = side * 0.5 + 0.5;
        vec2 size = vec2(textureSize(nearShadowMap, 0));
        vec2 grid = at * size - 0.5;
        ivec2 home = ivec2(floor(grid));
        vec2 part = fract(grid);
        // Three texels wide wherever the point lies between them, so no texel edge shows on the ground.
        for (int j = -1; j <= 2; j++)
            for (int i = -1; i <= 2; i++)
            {
                ivec2 texel = home + ivec2(i, j);
                vec2 away = (vec2(texel) + 0.5) / size - at;
                float share = (i < 0 ? 1.0 - part.x : i > 1 ? part.x : 1.0) * (j < 0 ? 1.0 - part.y : j > 1 ? part.y : 1.0);
                lit += share * step(depth + dot(rise, away) - 0.0008 * metres, texelFetch(nearShadowMap, texel, 0).r);
            }
        lit /= 9.0;
    }
    return vec2(mix(wide, lit, weight), weight);
}

// A little more light in the fine shadows. An adjustment by eye: rover shadows in NASA photos are brighter still.
float nearLift(vec2 sun, vec3 toSun)
{
    return 0.12 * sun.y * (1.0 - sun.x) * (0.15 + 1.1 * toSun.y);
}
