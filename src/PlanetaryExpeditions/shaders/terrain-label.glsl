// Hand-written GLSL. The C# label mesh uses a zero normal to mark screen-space text.
// All three terrain stages share this test: labels are positioned in pixels, are unlit, and cast no shadow.
#ifndef TERRAIN_LABEL_GLSL
#define TERRAIN_LABEL_GLSL

// Summary: recognize screen-space text before applying world-space lighting or shadows.
// Input: normal, a vec3 supplied by the vertex mesh (interpolated in the fragment shader).
// Result: true for the zero normal used by label meshes; false for a nonzero terrain normal.
// This is a project convention, not a GLSL rule. The function does not modify its input.
bool isLabelVertex(vec3 normal)
{
    return dot(normal, normal) == 0.0;
}

#endif
