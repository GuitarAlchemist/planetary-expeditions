#version 450
#include "terrain-contract.glsl"
layout(location=VARYING_POSITION) in vec3 inPos;
layout(location=VARYING_COLOR) in vec3 inColor;
layout(location=0) out vec4 outColor;
// Premultiplied alpha, composed on top of the scene but behind depth-writing glyphs.
void main(){float opacity=clamp(inPos.z,0.0,1.0);outColor=vec4(inColor*opacity,opacity);}