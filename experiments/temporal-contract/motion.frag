#version 450
// The same rules as TemporalFrame.Motion and TemporalMath.Depth. PROTOTYPE: compiled by the check, used by no pipeline yet.
layout(set = 0, binding = 0, std140) uniform Temporal
{
    mat4 Raster;
    mat4 Current;
    mat4 Previous;
    vec4 Size;
} frame;
layout(location = 0) in vec4 inNow;
layout(location = 1) in vec4 inBefore;
layout(location = 0) out vec2 outMotion; // pixels, previous minus current, y down
layout(location = 1) out float outDepth; // one range for near and distant terrain
const float NEAR_PLANE = 0.1, FAR_PLANE = 25000.0;
void main()
{
    // Behind the previous camera there is no earlier place: point outside the picture, where no history is found.
    outMotion = inBefore.w > 0.0
        ? (inBefore.xy / inBefore.w - inNow.xy / inNow.w) * 0.5 * frame.Size.xy
        : 2.0 * frame.Size.xy;
    outDepth = FAR_PLANE / (FAR_PLANE - NEAR_PLANE) - NEAR_PLANE * FAR_PLANE / ((FAR_PLANE - NEAR_PLANE) * inNow.w);
}
