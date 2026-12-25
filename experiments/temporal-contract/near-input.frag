#version 450
// Near-only opaque diagnostic MRT. Clear ID to zero before drawing; no sky,
// distant geometry or HUD belongs here. Same invocation writes each attachment.
layout(set = 0, binding = 0, std140) uniform Temporal
{
    mat4 Raster;
    mat4 Current;
    mat4 Previous;
    vec4 Size;
} frame;
layout(location = 0) in vec4 inNow;
layout(location = 1) in vec4 inBefore;
layout(location = 2) flat in uint inId;

layout(location = 0) out vec2 motion;  // RG32F, previous minus current, pixels
layout(location = 1) out float depth;  // R32F common projected depth
layout(location = 2) out vec4 color;   // RGBA32F debug material, not scene beauty
layout(location = 3) out uint objectId; // R32_UINT: zero = outside witness
void main()
{
    motion = inBefore.w > 0.0
        ? (inBefore.xy / inBefore.w - inNow.xy / inNow.w) * 0.5 * frame.Size.xy
        : 2.0 * frame.Size.xy;
    depth = 25000.0 / 24999.9 - 2500.0 / (24999.9 * inNow.w);
    color = inId == 1u ? vec4(1, 0, 0, 1) : vec4(0, 1, 0, 1);
    objectId = inId;
}
