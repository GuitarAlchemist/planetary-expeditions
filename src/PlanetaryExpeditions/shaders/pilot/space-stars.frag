#version 450
layout(location=0) in vec3 ray;
layout(set=1,binding=0) uniform sampler2DArray skyTexture;
layout(location=0) out vec4 color;
void main()
{
    vec3 r=normalize(ray);
    // ICRF catalog map: RA rises to the left, zero at centre, north at top.
    // Local illustrative axes are not an epoch-aligned IAU or ICRF transform.
    vec2 uv=vec2(0.5-atan(r.z,r.x)/6.28318530718,0.5-asin(clamp(r.y,-1.0,1.0))/3.14159265359);
    vec2 dx=dFdx(uv),dy=dFdy(uv);dx.x-=round(dx.x);dy.x-=round(dy.x);
    color=vec4(0.3*textureGrad(skyTexture,vec3(uv,0.0),dx,dy).rgb,1.0);
}
