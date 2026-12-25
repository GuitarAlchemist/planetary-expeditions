#version 450
#include "../terrain-contract.glsl"
layout(set=SHADOW_MAP_SET,binding=SHADOW_MAP_BINDING) uniform sampler2DShadow shadowMap;
layout(location=0) in vec3 worldPosition;
layout(location=1) in vec3 worldNormal;
layout(location=2) flat in int materialId;
layout(location=3) flat in vec3 eye;
layout(location=4) in vec3 localPosition;
layout(location=0) out vec4 outColor;
// @BLENDER_MATERIAL_PALETTE@
const float Pi=3.14159265;

float sunlight()
{
    vec4 p=vec4(worldPosition,1.0);
    vec3 at=vec3(vec2(dot(pc.LightX,p),dot(pc.LightY,p))*0.5+0.5,min(dot(pc.LightDepth,p),1.0));
    vec2 texel=1.0/vec2(textureSize(shadowMap,0));
    float lit=0.0;
    for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)
        lit+=texture(shadowMap,at+vec3(vec2(x,y)*texel,0));
    return lit/9.0;
}
vec3 schlick(vec3 f0,float cosine){return f0+(1.0-f0)*pow(1.0-clamp(cosine,0.0,1.0),5.0);}

const float Tau=6.28318530718;
// A sinusoidal band is explicitly suppressed as its local-coordinate footprint
// approaches Nyquist. Never resurrect unresolved subpixel detail.
float band(float cycles)
{
    float coverage=1.0-smoothstep(.20,.50,fwidth(cycles));
    return sin(Tau*cycles)*coverage;
}
float grainSignal(int style,vec3 p)
{
    // Broad finishing streaks remain subtle; micrometre roughness is represented
    // by the BRDF, not by fake visible millimetre scratches.
    if(style==1)
        return .45*band(19.0*p.x+7.0*p.y)+.35*band(140.0*p.x+57.0*p.y)+.20*band(340.0*p.x+91.0*p.y);
    if(style==2)
    {
        // Triaxial illustrative carbon fabric pattern, only on designated panels.
        // At distance the weave smoothly disappears, leaving graphite composite.
        vec3 q=vec3(band(100.0*p.x),band(100.0*p.y),band(100.0*p.z));
        vec3 fine=vec3(band(210.0*p.x),band(210.0*p.y),band(210.0*p.z));
        return clamp(.30*(q.x*q.y+q.y*q.z+q.z*q.x)+.20*(fine.x*fine.y+fine.y*fine.z+fine.z*fine.x),-1.0,1.0);
    }
    if(style==3)return .35*band(75.0*p.x+23.0*p.z);
    if(style==4)return 0.0; // keep optical faces clear
    return .4*band(dot(p,vec3(37.0,61.0,53.0)))+.35*band(dot(p,vec3(-71.0,49.0,113.0)))+
           .25*band(dot(p,vec3(177.0,-137.0,89.0)));
}

float finishMaterial(int id,inout vec3 base,inout float rough,inout float metal)
{
    vec4 recipe=Finish[id];
    int style=int(recipe.x);
    float grain=grainSignal(style,localPosition);
    // Signals are signed and zero-mean; only the declared material finish is varied.
    base=clamp(base*(1.0+recipe.y*grain),vec3(0),vec3(1));
    rough=clamp(rough+recipe.z*grain,.08,1.0);
    // Light dust near down-facing/lower surfaces. Authored local positions anchor
    // the slowly varying coating; orientation affects exposure, not grain phase.
    // Distinct scattering layer proxy: dusty patches become more dielectric/matte.
    float dustPatch=.55+.45*band(dot(localPosition,vec3(14.0,9.0,11.0)));
    float exposed=.27+.73*(1.0-smoothstep(-.25,.7,localPosition.y*8.0));
    float dust=clamp(recipe.w*dustPatch*exposed,0.0,.10);
    float dustyColor=style==4?0.0:dust;
    base=mix(base,vec3(.36,.22,.13),dustyColor);
    rough=mix(rough,.78,dustyColor);
    metal*=1.0-dustyColor;
    // Illustrative microscopic height, 0.08mm maximum. No mesh displacement.
    return style==4?0.0:.00008*grain*min(recipe.y/.10,1.0);
}

vec3 surfaceNormal(vec3 n,float height)
{
    // Screen derivatives convert local height into world tangent gradient.
    // Bound the perturbation (<=4.6 degrees) and reject degenerate derivatives.
    vec3 px=dFdx(worldPosition),py=dFdy(worldPosition);
    vec3 r1=cross(py,n),r2=cross(n,px);
    float determinant=dot(px,r1);
    float hx=dFdx(height),hy=dFdy(height);
    if(abs(determinant)<1e-12)return n;
    vec3 gradient=(r1*hx+r2*hy)/determinant;
    float slope=length(gradient);
    if(isnan(slope)||isinf(slope))return n;
    return normalize(n-gradient*min(1.0,.08/max(slope,1e-8)));
}

void main()
{
    // Unknown palette IDs are diagnostic failure, not a guessed replacement material.
    if(materialId<0||materialId>=MaterialCount){outColor=vec4(1,0,1,1);return;}
    vec3 base=BaseRough[materialId].rgb;
    float rough=clamp(BaseRough[materialId].a,.08,1.0);
    float metal=Metal[materialId];
    vec3 n=normalize(worldNormal),v=normalize(eye-worldPosition),l=-normalize(pc.LightDepth.xyz);
    if(dot(n,v)<0.0)n=-n;
    float height=finishMaterial(materialId,base,rough,metal);
    n=surfaceNormal(n,height);
    vec3 sum=v+l;vec3 h=dot(sum,sum)>1e-8?normalize(sum):n;
    float nv=max(dot(n,v),.001),nl=max(dot(n,l),0.0),nh=max(dot(n,h),0.0),hv=clamp(dot(h,v),0.0,1.0);
    vec3 f0=mix(vec3(.04),base,metal),f=schlick(f0,hv);
    // Same GGX/Schlick direct-light model as the monocycle and source rover materials.
    float a=rough*rough,a2=a*a,d=nh*nh*(a2-1.0)+1.0;
    float distribution=a2/(Pi*d*d),k=(rough+1.0)*(rough+1.0)/8.0;
    float g=(nv/(nv*(1.0-k)+k))*(nl/(nl*(1.0-k)+k));
    vec3 spec=f*distribution*g/max(.01,4.0*nv*nl);
    vec3 diffuse=(1.0-metal)*(1.0-f)*base/Pi;
    vec3 direct=(diffuse+spec)*(3.45*nl*sunlight())*smoothstep(-.012,.018,l.y);

    // Same approximate Mars directional environment and solar elevation gating as
    // ingenuity.frag scene environment. No screen-space or ray-traced reflections.
    vec3 ray=reflect(-v,n);
    float skySide=smoothstep(-.4,.6,ray.y);
    vec3 fill=mix(vec3(.10,.070,.052),vec3(.29,.24,.20),skySide);
    fill=mix(fill,vec3(.16,.13,.105),rough*.7);
    float daylight=smoothstep(-.15,.22,l.y);
    float sunward=pow(max(0.0,dot(ray,l)),mix(12.0,2.0,rough));
    vec3 nightSky=vec3(.025,.032,.053);
    fill*=mix(nightSky,vec3(1),daylight);
    fill+=vec3(.105,.059,.030)*daylight*smoothstep(-.14,.22,ray.y)*sunward;
    vec3 diffuseSky=base*(1.0-metal)*(.07+.08*max(n.y,0.0))*mix(nightSky,vec3(1),daylight);
    // Tiny functional status lenses emit locally; no bloom or fictitious world lighting.
    outColor=vec4(direct+diffuseSky+fill*schlick(f0,nv)+base*Emission[materialId],1.0);
}
