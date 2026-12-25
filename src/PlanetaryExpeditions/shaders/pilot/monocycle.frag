#version 450
#include "../terrain-contract.glsl"
layout(set=SHADOW_MAP_SET,binding=SHADOW_MAP_BINDING) uniform sampler2DShadow shadowMap;
layout(location=0) in vec3 worldPosition;
layout(location=1) in vec3 worldNormal;
layout(location=2) in vec2 uv;
layout(location=3) flat in float material;
layout(location=4) flat in vec3 eye;
layout(location=0) out vec4 outColor;
// @MONOCYCLE_MATERIAL_PALETTE@
const float Pi=3.14159265;
float sunlight()
{
    vec4 p=vec4(worldPosition,1.0);
    vec3 at=vec3(vec2(dot(pc.LightX,p),dot(pc.LightY,p))*0.5+0.5,min(dot(pc.LightDepth,p),1.0));
    vec2 texel=1.0/vec2(textureSize(shadowMap,0));float lit=0.0;
    for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)lit+=texture(shadowMap,at+vec3(vec2(x,y)*texel,0));
    return lit/9.0;
}
vec3 monoSchlick(vec3 f0,float cosine){return f0+(1.0-f0)*pow(1.0-cosine,5.0);}
vec3 monoBase(float layer) {return monoBaseRough[int(clamp(layer,0.0,float(MonoMaterialCount-1)))].rgb;}
float monoRough(float layer) {return monoBaseRough[int(clamp(layer,0.0,float(MonoMaterialCount-1)))].a;}
vec2 monoOptical(float layer) {return monoMetalEmission[int(clamp(layer,0.0,float(MonoMaterialCount-1)))];}
#ifdef MONO_CHARACTER
// Local material coordinates follow each mesh part. Smooth, deterministic
// band-limited brush/wear signals; separated roles, no image-derived textures.
float monoFiltered(float phase)
{
    return sin(phase)*(1.0-smoothstep(.65,3.0,fwidth(phase)));
}
float monoDustCoverage(float mask,float metal)
{
    return .075*metal*smoothstep(.38,.75,mask);
}
vec3 monoEnvironment(float up,float rough)
{
    // Analytic finite radiance proxy: dusty ground below, neutral bright sky above.
    // Not a calibrated HDR environment, but orientation follows true world-up.
    vec3 sky=vec3(.32,.30,.27),ground=vec3(.13,.095,.075);
    vec3 directional=mix(ground,sky,smoothstep(-.30,.50,up));
    return mix(directional,mix(ground,sky,.55),rough*rough);
}
void monoSurface(inout vec3 base,inout float rough,inout float metal,inout vec3 n,vec3 p,float id)
{
    if(id==3.0||id==5.0||id==6.0||id==8.0)return;
    float metallic=metal;
    float brushed=monoFiltered(p.y*235.0+p.z*12.0)*.65+monoFiltered(p.z*163.0+p.x*21.0)*.35;
    float broad=monoFiltered(dot(p,vec3(51.0,43.0,29.0)))*.60+monoFiltered(dot(p,vec3(-23.0,72.0,38.0)))*.40;
    float wear=monoDustCoverage(broad,metallic);
    if(id==0.0||id==10.0)
    {
        // Airless resilient alloy tread styling, not a modeled spring weave.
        // Crossed local micro channels suggest abrasion / mesh-like metal.
        float micro=monoFiltered(p.x*540.0+atan(p.z,p.y)*390.0)*monoFiltered(p.x*540.0-atan(p.z,p.y)*390.0);
        base*=1.0+.13*micro;
        rough=clamp(rough+.055*micro,.08,1.0);
    }
    if(id==14.0)
    {
        // Alternating over/under bands in local panel Y/Z or X/Z; suppressed
        // continuously before Nyquist. Carbon fibre is a dielectric composite.
        float a=monoFiltered((p.y+p.x)*610.0),b=monoFiltered(p.z*610.0);
        float weave=a*b;
        base*=1.0+.20*weave;
        rough=clamp(rough+.06*weave,.08,1.0);
    }
    // Albedo/dust coverage, roughness, and normal perturbation are independent
    // quantities. Exposed conductor retains metallic=1 except bounded dust coverage.
    base=mix(base*(1.0+.055*brushed+.065*broad),vec3(.31,.22,.145),wear);
    rough=clamp(rough+.07*broad+.044*brushed+wear*.35,.08,1.0);
    metal=metallic*(1.0-wear);
    vec3 slope=vec3(.022*monoFiltered(p.x*179.0+p.z*23.0),.038*brushed,.017*broad);
    n=normalize(n+slope-n*dot(n,slope));
}
#endif
void main()
{
    vec3 base=monoBase(material);
    float rough=clamp(monoRough(material),0.08,1.0);
    vec2 optical=monoOptical(material);float metal=optical.x;
    vec3 n=normalize(worldNormal),v=normalize(eye-worldPosition),l=-normalize(pc.LightDepth.xyz);
    if(dot(n,v)<0.0)n=-n;
#ifdef MONO_CHARACTER
    monoSurface(base,rough,metal,n,worldPosition,material);
#endif
    vec3 sum=v+l;vec3 h=dot(sum,sum)>1e-8?normalize(sum):n;
    float nv=max(dot(n,v),0.001),nl=max(dot(n,l),0.0),nh=max(dot(n,h),0.0),hv=clamp(dot(h,v),0.0,1.0);
    vec3 f0=mix(vec3(.04),base,metal),f=monoSchlick(f0,hv);
    float a=rough*rough,a2=a*a,d=nh*nh*(a2-1.0)+1.0;
    float distribution=a2/(Pi*d*d),k=(rough+1.0)*(rough+1.0)/8.0;
    float g=(nv/(nv*(1.0-k)+k))*(nl/(nl*(1.0-k)+k));
    vec3 spec=f*distribution*g/max(0.01,4.0*nv*nl);
    vec3 diffuse=(1.0-metal)*(1.0-f)*base/Pi;
    // One explicitly synthetic isotropic reflected fill, rotation invariant for the rolling tire.
    // No environment texture, sky orientation, reconstructed glass, dust advection or actual lamp lighting.
    vec3 ambient=base*(1.0-metal)*0.12+monoSchlick(f0,nv)*mix(.24,.15,rough);
#ifdef MONO_CHARACTER
    vec3 localWorldUp=normalize(vec3(pc.Viewport,pc.RockToneGain));
    float reflectedUp=dot(reflect(-v,n),localWorldUp);
    ambient=base*(1.0-metal)*.12+monoSchlick(f0,nv)*monoEnvironment(reflectedUp,rough);
#endif
    outColor=vec4((diffuse+spec)*(3.45*nl*sunlight())+ambient+base*optical.y,1.0);
}
