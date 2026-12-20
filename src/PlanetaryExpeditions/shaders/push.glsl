// The push constants shared by the terrain shaders. It is included by them, not compiled on its own.
layout(push_constant) uniform Push
{
    mat4 viewProj;
    vec4 light[3]; // rows taking a world position to the shadow map's x, y and depth
    vec2 viewport;
} pc;
