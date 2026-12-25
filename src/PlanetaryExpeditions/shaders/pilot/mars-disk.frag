#version 450
#include "../terrain-contract.glsl"
layout(location=0) in vec3 ray;
layout(location=1) flat in float radius;
layout(location=2) flat in vec3 center;
layout(set=1,binding=0) uniform sampler2DArray skyTexture;
layout(location=0) out vec4 emission;
void main()
{
    vec3 r=normalize(ray),c=normalize(center);
    float toward=dot(r,c);
    float impact=length(cross(r,c));
    float edge=radius-impact;
    float w=max(fwidth(edge)*0.5,1e-6);
    float coverage=smoothstep(-w,w,edge);
    // Nearest sphere intersection at unit centre distance, evaluated also at the anti-aliased limb.
    vec3 normal=normalize(r*(toward-sqrt(max(0.0,radius*radius-impact*impact)))-c);
    vec2 uv=vec2(atan(normal.z,normal.x)/6.28318530718+0.35,0.5-asin(clamp(normal.y,-1.0,1.0))/3.14159265359);
    // Keep mip derivatives across the U wrap finite; the sampler clamps the poles.
    vec2 dx=dFdx(uv),dy=dFdy(uv);dx.x-=round(dx.x);dy.x-=round(dy.x);
    if(toward<=0.0||coverage<=0.0)discard;
    vec3 sun=-normalize(pc.LightDepth.xyz);
    float day=max(dot(normal,sun),0.0);
    vec3 color=textureGrad(skyTexture,vec3(uv,0.0),dx,dy).rgb;
    // Display only: Lambert direct light and a small, day-side bounded limb scatter approximation.
    // Night hemisphere is opaque dark, never made-up polar color or a global ambient fill.
    float limb=pow(clamp(1.0-dot(normal,-r),0.0,1.0),6.0);
    vec3 lit=(1.2*color+0.035*vec3(0.9,0.45,0.15)*limb)*day;
    emission=vec4(lit*coverage,coverage);
}
