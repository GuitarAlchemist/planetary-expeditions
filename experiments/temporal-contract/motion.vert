#version 450
// Motion and depth of solid geometry. PROTOTYPE: compiled by the check, used by no pipeline yet.
// The two extra matrices do not fit next to TerrainPush in the 128 bytes of push constants Vulkan guarantees.
layout(set = 0, binding = 0, std140) uniform Temporal
{
    mat4 Raster;   // this frame with jitter: gl_Position only
    mat4 Current;  // this frame without
    mat4 Previous; // the last submitted frame without
    vec4 Size;     // render width and height in pixels, unused, unused
} frame;
layout(location = 0) in vec3 inPos;
#ifdef MOVING_PART
layout(location = 3) in vec4 poseNow; // as in flight-pose.glsl
layout(location = 4) in vec4 poseBefore;
vec3 place(vec4 pose, vec3 p)
{
    float c = cos(pose.w), s = sin(pose.w);
    return pose.xyz + vec3(c*p.x + s*p.z, p.y, -s*p.x + c*p.z);
}
#endif
layout(location = 0) out vec4 outNow;
layout(location = 1) out vec4 outBefore;
#ifdef NEAR_WITNESS
// One opaque draw per material. Export an ID in the same fragment as all inputs.
// Draw with firstInstance 0 (ground) or 1 (mover).
layout(location = 2) flat out uint outId;
#endif
#ifdef NEURAL_COUPON
layout(location = 3) out vec2 materialUv;
#endif
void main()
{
#ifdef MOVING_PART
    vec3 now = place(poseNow, inPos), before = place(poseBefore, inPos);
#else
    vec3 now = inPos, before = inPos;
#endif
#ifdef NEURAL_COUPON
    materialUv = inPos.xy * vec2(0.25, 1.0/3.0) + 0.5;
#endif
    gl_Position = frame.Raster * vec4(now, 1.0);
    outNow = frame.Current * vec4(now, 1.0);
    outBefore = frame.Previous * vec4(before, 1.0);
#ifdef NEAR_WITNESS
    outId = uint(gl_InstanceIndex) + 1u;
#endif
}
