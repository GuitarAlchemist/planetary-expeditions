layout(set=1,binding=0) uniform sampler2DArray groundAlbedo;
layout(set=1,binding=1) uniform sampler2DArray groundSurface;

float field(vec2 p)
{
    return .5+.24*sin(p.x*1.11+p.y*.78)+.16*sin(p.y*2.12-p.x*.64)+.10*cos(dot(p,vec2(2.31,3.27)));
}

vec3 localSurface(vec3 previous, vec3 n, vec3 toSun, float visibility, float sky)
{
    const vec2 center = vec2(1.1,3.7);
    const float patchInner = 10.0;
    const float patchOuter = 15.0;
    const float fadeStart = 16.0;
    const float fadeEnd = 36.0;
    const float tileMeters = 1.68;
    vec2 p=vPos.xz;
    vec2 uv=p/tileMeters;
    vec2 dx=dFdx(uv), dy=dFdy(uv);
    float rock=smoothstep(.63,.92,field(p)+.43*(1.0-n.y));
    vec3 dust=textureGrad(groundAlbedo,vec3(uv,0),dx,dy).rgb;
    vec3 stone=textureGrad(groundAlbedo,vec3(uv,1),dx,dy).rgb;
    vec2 dg=textureGrad(groundSurface,vec3(uv,0),dx,dy).rg;
    vec2 rg=textureGrad(groundSurface,vec3(uv,1),dx,dy).rg;
    vec2 channels=mix(dg,rg,rock);
    float depth=1.0/gl_FragCoord.w;
    float localWeight=(1.0-smoothstep(patchInner,patchOuter,length(p-center)))*(1.0-smoothstep(fadeStart,fadeEnd,depth));
    vec2 heightDifferential=vec2(dFdx(channels.r),dFdy(channels.r));
    if (localWeight<=0.0) return previous;
    // A bump changes the normal only. No geometry, occlusion, or heightmap samples change.
    const float bumpMeters = .007;
    vec2 px=dFdx(p), py=dFdy(p);
    float det=px.x*py.y-px.y*py.x;
    vec2 slope=vec2(0.0);
    if (abs(det)>1e-8)
    {
        vec2 h=heightDifferential;
        slope=vec2(h.x*py.y-h.y*px.y,px.x*h.y-py.x*h.x)/det;
    }
    vec3 normal=normalize(n-localWeight*bumpMeters*vec3(slope.x,0,slope.y));
    // Rough dusty ground uses a broad, low-amplitude raking-light response, not metal highlights.
    float facing=max(dot(normal,toSun),0.0);
    float broadSheen=(1.0-channels.g)*.05*sqrt(facing);
    vec3 material=mix(dust,stone,rock);
    vec3 textured=material*(.05+.10*sky+1.1*visibility*facing) + visibility*broadSheen*material;
    return mix(previous,textured,localWeight*.87);
}
