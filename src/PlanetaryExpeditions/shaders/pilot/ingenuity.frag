#version 450
// Valid defaults for standalone editors and GLSL tools. The game supplies overrides.
#ifndef INGENUITY_LAYER
#define INGENUITY_LAYER material
#endif
#ifndef INGENUITY_PROBE
#define INGENUITY_PROBE false
#endif
#ifndef INGENUITY_ENVIRONMENT
#define INGENUITY_ENVIRONMENT false
#endif
#ifndef INGENUITY_SCENE_ENVIRONMENT
#define INGENUITY_SCENE_ENVIRONMENT false
#endif

#include "../terrain-contract.glsl"
layout(set=SHADOW_MAP_SET,binding=SHADOW_MAP_BINDING) uniform sampler2DShadow shadowMap;
layout(set=1,binding=0) uniform sampler2DArray baseColorMap;
layout(set=1,binding=1) uniform sampler2DArray roughMetalMap;
layout(set=1,binding=2) uniform sampler2DArray normalMap;
layout(set=1,binding=3) uniform sampler2DArray environmentMap;

layout(location=0) in vec3 worldPosition;
layout(location=1) in vec3 worldNormal;
layout(location=2) in vec2 uv;
layout(location=3) flat in float material;
layout(location=4) flat in vec3 eye;
layout(location=0) out vec4 outColor;

const float Pi = 3.14159265;

// Sample the terrain shadow map in the robot's world coordinates.
// Return direct Sun visibility; the material and surface angle are applied later.
float sunlight()
{
    vec4 point = vec4(worldPosition, 1);
    vec3 at = vec3(vec2(dot(pc.LightX, point), dot(pc.LightY, point)) * 0.5 + 0.5,
                   min(dot(pc.LightDepth, point), 1.0));
    vec2 texel = 1.0 / vec2(textureSize(shadowMap, 0));
    float lit = 0.0;
    for(int x=-1; x<=1; x++)
        for(int y=-1; y<=1; y++)
            lit += texture(shadowMap, at + vec3(vec2(x,y)*texel, 0));
    return lit / 9.0;
}

// Convert the sampled tangent-space normal to world space without changing the mesh.
vec3 detailNormal(vec3 n, vec3 sampled)
{
    // Rebuild a tangent basis from the UV derivatives. Degenerate UVs use the mesh normal.
    vec3 dx = dFdx(worldPosition), dy = dFdy(worldPosition);
    vec2 ux = dFdx(uv), uy = dFdy(uv);
    float det = ux.x*uy.y - ux.y*uy.x;
    if (abs(det) < 1e-10) return n;
    vec3 t = (dx*uy.y - dy*ux.y) * sign(det);
    vec3 b = (dy*ux.x - dx*uy.x) * sign(det);
    t -= n*dot(n,t);
    if (dot(t,t) < 1e-16) return n;
    t = normalize(t);
    b = cross(n,t) * (dot(cross(n,t),b)<0 ? -1.0 : 1.0);
    return normalize(t*sampled.x + b*sampled.y + n*sampled.z);
}

// Approximate Fresnel: f0 is reflectance at normal incidence; grazing reflections strengthen.
vec3 schlick(vec3 f0, float cosine)
{
    return f0 + (1.0-f0)*pow(1.0-cosine,5.0);
}

// Look up indirect reflection by world direction and interpolate the baked roughness levels.
vec3 reflectedEnvironment(vec3 r, float rough)
{
    // The six layers are prefiltered with increasing GGX roughness, not normal texture mips.
    const float MaxRoughnessLayer=5.0;
    const float HalfTexel=0.5/128.0;
    vec2 envUV=vec2(atan(r.z,r.x)/(2.0*Pi)+0.5,
                     clamp(0.5-asin(clamp(r.y,-1.0,1.0))/Pi,HalfTexel,1.0-HalfTexel));
    float layer=rough*MaxRoughnessLayer;
    return mix(textureLod(environmentMap,vec3(envUV,floor(layer)),0).rgb,
               textureLod(environmentMap,vec3(envUV,min(floor(layer)+1.0,MaxRoughnessLayer)),0).rgb,
               fract(layer));
}


// Read the chosen material layer and keep direct Sun and environment lighting separate.
#ifdef ROVER_WHEEL_MATERIALS
float sourceWheelNormalWeight(float layer)
{
    if (layer < 2.0) return 0.0;
    if (layer >= 3.0) return 0.0;
    return 1.0;
}
#endif
#ifdef ROVER_FOIL_MATERIALS
// The three original NASA foil/krinkle materials share the same normal image.
// The first fifteen layers are constant metals with exact geometric normals.
float sourceFoilNormalWeight(float layer)
{
    if (layer < 15.0) return 0.0;
    if (layer >= 18.0) return 0.0;
    return 1.0;
}
#endif
void main()
{
#ifdef ROVER_WHEEL_IDS
    // Diagnostic only: exact visible material IDs from the same geometry and
    // depth test, no lighting. On an sRGB target green codes are 137/188/225.
    outColor = vec4(1.0, (material+1.0)*0.25, 1.0, 1.0);
    return;
#endif
#ifdef ROVER_BODY_IDS
    // Exact visible IDs for the six opaque Body source layers.
    outColor = vec4(1.0, (material+1.0)*0.125, 1.0, 1.0);
    return;
#endif
#ifdef ROVER_METAL_IDS
#ifdef ROVER_FOIL_MATERIALS
    outColor = vec4(1.0, (material+1.0)/32.0, 1.0, 1.0);
#else
    outColor = vec4(1.0, (material+1.0)/16.0, 1.0, 1.0);
#endif
    return;
#endif
    vec3 lookup = vec3(uv, INGENUITY_LAYER);
    vec3 albedo = texture(baseColorMap, lookup).rgb; // Hardware sRGB -> linear
    vec2 roughMetal = texture(roughMetalMap, lookup).gb; // Linear data, never sRGB
    if (INGENUITY_PROBE)
    {
        outColor = vec4(albedo.r, roughMetal.x, roughMetal.y, 1);
        return;
    }

    vec3 geometric = normalize(worldNormal);
    vec3 v = normalize(eye-worldPosition);
    if (dot(geometric, v) < 0) geometric = -geometric;
#ifdef ROVER_FOIL_MATERIALS
    // Normal scale is applied once during the source map bake. No change for
    // the previously validated 15 constant-metal materials.
    vec3 n = sourceFoilNormalWeight(material) > 0.5 ? detailNormal(geometric, texture(normalMap,vec3(uv,0.0)).rgb*2-1) : geometric;
#elif defined(ROVER_BODY_MATERIALS)
    // None of this object's six source materials has a normal texture.
    vec3 n = geometric;
#elif defined(ROVER_WHEEL_MATERIALS)
    // The two source aluminum materials have no normal texture. Retain their
    // geometric normals exactly, rather than quantizing a synthetic neutral map.
    vec3 n = sourceWheelNormalWeight(material) > 0.5 ? detailNormal(geometric, texture(normalMap,lookup).rgb*2-1) : geometric;
#else
    vec3 n = detailNormal(geometric, texture(normalMap,lookup).rgb*2-1);
#endif
    vec3 l = -normalize(pc.LightDepth.xyz);
    vec3 h = normalize(v+l);
    float nv = max(dot(n,v),.001);
    float nl = max(dot(n,l),0.0);
    float nh = max(dot(n,h),0.0);
    float hv = max(dot(h,v),0.0);
    float rough = clamp(roughMetal.x, .08, 1);
    float metal = roughMetal.y;
    vec3 f0 = mix(vec3(.04),albedo,metal);
    vec3 f = schlick(f0,hv);
    float a = rough*rough, a2 = a*a;
    float d = nh*nh*(a2-1.0)+1.0;
    float distribution = a2/(Pi*d*d);
    float k = (rough+1.0)*(rough+1.0)/8.0;
    float g = (nv/(nv*(1.0-k)+k)) * (nl/(nl*(1.0-k)+k));
    vec3 spec = f*distribution*g/max(.01,4.0*nv*nl);
    vec3 diffuse = (1.0-metal)*(1.0-f)*albedo/Pi;
    vec3 direct = (diffuse+spec) * (3.45*nl*sunlight());

    // Lightweight reflected fill, separate from sun visibility. Not a measured environment map.
    float skySide = smoothstep(-.4,.6,reflect(-v,n).y);
    vec3 fill = mix(vec3(.10,.070,.052),vec3(.29,.24,.20),skySide);
    fill = mix(fill,vec3(.16,.13,.105),rough*.7);
    if (INGENUITY_ENVIRONMENT) fill = reflectedEnvironment(reflect(-v,n),rough);
    vec3 diffuseSky = albedo*(1.0-metal)*(.07+.08*max(n.y,0.0));
    if (INGENUITY_SCENE_ENVIRONMENT)
    {
        // At dusk both the sky and the soil reflected by the metal darken.
        // The broad sunward tint is dust-colored sky, not a second sun highlight.
        vec3 reflectedRay = reflect(-v,n);
        float daylight = smoothstep(-.15,.22,l.y);
        float reflectedSky = smoothstep(-.14,.22,reflectedRay.y);
        float sunward = pow(max(0.0,dot(reflectedRay,l)),mix(12.0,2.0,rough));
        vec3 nightSky = vec3(.025,.032,.053);
        fill *= mix(nightSky,vec3(1.0),daylight);
        fill += vec3(.105,.059,.030) * daylight * reflectedSky * sunward;
        diffuseSky *= mix(nightSky,vec3(1.0),daylight);
        // A slope may face the solar direction at night, but it cannot see the Sun below the horizon.
        direct *= smoothstep(-.012,.018,l.y);
    }
    vec3 ambient = diffuseSky + fill*schlick(f0,nv);
    outColor=vec4(direct+ambient,1.0);
}
