#include "terrain-contract.hlsli"
// Selected production variant: Rover Body, no probe, no baked environment, scene environment ON.
// Only this selected variant; never a replacement for other Ingenuity/rover shaders.
[[vk::binding(0,0)]] Sampler2DShadow shadowMap;
[[vk::binding(0,1)]] Sampler2DArray<float4> baseColorMap;
[[vk::binding(1,1)]] Sampler2DArray<float4> roughMetalMap;
struct BodyInput {
 [[vk::location(0)]] float3 worldPosition : TEXCOORD0;
 [[vk::location(1)]] float3 worldNormal : TEXCOORD1;
 [[vk::location(2)]] float2 uv : TEXCOORD2;
 [[vk::location(3)]] nointerpolation float material : TEXCOORD3;
 [[vk::location(4)]] nointerpolation float3 eye : TEXCOORD4;
};
float sunlight(float3 worldPosition)
{
 float4 point=float4(worldPosition,1);
 float3 at=float3(float2(dot(pc.LightX,point),dot(pc.LightY,point))*0.5+0.5,min(dot(pc.LightDepth,point),1.0));
 uint width,height;shadowMap.GetDimensions(width,height);
 float2 texel=1.0/float2(width,height);float lit=0.0;
 for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)lit+=shadowMap.SampleCmp(float2(at.xy)+float2(x,y)*texel,at.z);
 return lit/9.0;
}
float3 schlick(float3 f0,float cosine){return f0+(1.0-f0)*pow(1.0-cosine,5.0);}
float3 shadeBody(float3 albedo,float2 roughMetal,float3 geometric,float3 v,float3 l,float visibility)
{
 if(dot(geometric,v)<0)geometric=-geometric;
 float3 n=geometric;float3 h=normalize(v+l);
 float nv=max(dot(n,v),.001),nl=max(dot(n,l),0.0),nh=max(dot(n,h),0.0),hv=max(dot(h,v),0.0);
 float rough=clamp(roughMetal.x,.08,1.0),metal=roughMetal.y;
 float3 f0=lerp(float3(.04),albedo,metal),f=schlick(f0,hv);
 float a=rough*rough,a2=a*a,d=nh*nh*(a2-1.0)+1.0;
 float distribution=a2/(3.14159265*d*d),k=(rough+1.0)*(rough+1.0)/8.0;
 float g=(nv/(nv*(1.0-k)+k))*(nl/(nl*(1.0-k)+k));
 float3 spec=f*distribution*g/max(.01,4.0*nv*nl);
 float3 diffuse=(1.0-metal)*(1.0-f)*albedo/3.14159265;
 float3 direct=(diffuse+spec)*(3.45*nl*visibility);
 float3 reflectedRay=reflect(-v,n);
 float skySide=smoothstep(-.4,.6,reflectedRay.y);
 float3 fill=lerp(float3(.10,.070,.052),float3(.29,.24,.20),skySide);
 fill=lerp(fill,float3(.16,.13,.105),rough*.7);
 float3 diffuseSky=albedo*(1.0-metal)*(.07+.08*max(n.y,0.0));
 float daylight=smoothstep(-.15,.22,l.y),reflectedSky=smoothstep(-.14,.22,reflectedRay.y);
 float sunward=pow(max(0.0,dot(reflectedRay,l)),lerp(12.0,2.0,rough));
 float3 nightSky=float3(.025,.032,.053);
 fill*=lerp(nightSky,float3(1.0),daylight);
 fill+=float3(.105,.059,.030)*daylight*reflectedSky*sunward;
 diffuseSky*=lerp(nightSky,float3(1.0),daylight);
 direct*=smoothstep(-.012,.018,l.y);
 float3 ambient=diffuseSky+fill*schlick(f0,nv);
 return direct+ambient;
}
[shader("fragment")]
float4 main(BodyInput input):SV_Target0
{
 float3 lookup=float3(input.uv,input.material);
 return float4(shadeBody(baseColorMap.Sample(lookup).rgb,roughMetalMap.Sample(lookup).gb,normalize(input.worldNormal),normalize(input.eye-input.worldPosition),-normalize(pc.LightDepth.xyz),sunlight(input.worldPosition)),1.0);
}
