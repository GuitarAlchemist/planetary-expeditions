// Approximate the anisotropic projected pixel footprint of the two authored soil tiles.
// Four symmetric taps along its major axis, a trilinear mip along its short axis,
// and a capped effective anisotropy of four. No hardware feature or new texture.
// World-space UV derivatives are already evaluated outside divergent sampling.
struct SoilFilter
{
    vec2 majorUv;
    float lod;
    float blend;
};

SoilFilter soilFilter(vec2 dx, vec2 dy, float edge)
{
    // Principal axes of JJ^T, where J maps screen XY to texture UV.
    // Using texel units keeps the eigenvectors well conditioned at extreme zoom.
    vec2 u=dx*edge, v=dy*edge;
    float a=u.x*u.x+v.x*v.x, b=u.y*u.y+v.y*v.y, c=u.x*u.y+v.x*v.y;
    float largest=0.5*(a+b+sqrt(max(0.0,(a-b)*(a-b)+4.0*c*c)));
    float major=sqrt(max(0.0, largest));
    if (major<=1.0) return SoilFilter(vec2(0.0),0.0,0.0);
    // Product of singular values is the absolute determinant. Avoid cancellation in the minor eigenvalue.
    float minor=abs(u.x*v.y-u.y*v.x)/major;
    float ratio=major/max(1.0,minor);
    float blend=smoothstep(1.5,2.5,ratio);
    if (blend<=0.0) return SoilFilter(vec2(0.0),0.0,0.0);

    // Stable major eigenvector: choose the longer of the equivalent formulas.
    vec2 direction=normalize(a>=b ? vec2(largest-b,c) : vec2(c,largest-a));
    float lod=clamp(log2(max(1.0,max(minor,major*0.25))),0.0,log2(edge));
    return SoilFilter(direction*(major/edge),lod,blend);
}

vec4 sampleSoil(sampler2DArray tex,vec2 uv,float layer,vec2 dx,vec2 dy,SoilFilter footprintFilter)
{
    if (footprintFilter.blend<=0.0) return textureGrad(tex,vec3(uv,layer),dx,dy);
    vec4 integrated=0.25*(textureLod(tex,vec3(uv-0.375*footprintFilter.majorUv,layer),footprintFilter.lod)
                         +textureLod(tex,vec3(uv-0.125*footprintFilter.majorUv,layer),footprintFilter.lod)
                         +textureLod(tex,vec3(uv+0.125*footprintFilter.majorUv,layer),footprintFilter.lod)
                         +textureLod(tex,vec3(uv+0.375*footprintFilter.majorUv,layer),footprintFilter.lod));
    if (footprintFilter.blend>=1.0) return integrated;
    return mix(textureGrad(tex,vec3(uv,layer),dx,dy),integrated,footprintFilter.blend);
}
