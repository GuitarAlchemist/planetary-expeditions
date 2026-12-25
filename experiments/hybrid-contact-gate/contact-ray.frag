#version 460
// Compile-only contact-ray seam, not loaded by the application.
#ifndef CONTACT_RT
#define CONTACT_RT 0
#endif
#if CONTACT_RT
#extension GL_EXT_ray_query : require
layout(set=2,binding=0) uniform accelerationStructureEXT contactScene;
#endif
layout(location=0) in vec3 worldPosition;
layout(location=1) in vec3 toSun;
// x = baseline raster visibility, y = forward depth (m), z = caster-neighborhood mask
layout(location=2) in vec3 sampleInputs;
layout(location=0) out vec4 outColor;

float contactVisibility(vec3 p, vec3 sun, float raster, float forwardDepth, bool neighborhood)
{
#if CONTACT_RT
    // A bounded supplemental ray only; no whole-frame GI or additional shadow-map pass.
    if (!neighborhood || sun.y <= 0.0 || forwardDepth <= 0.0 || forwardDepth >= 20.0 || raster <= 0.0)
        return raster;
    rayQueryEXT q;
    rayQueryInitializeEXT(q, contactScene, gl_RayFlagsOpaqueEXT | gl_RayFlagsTerminateOnFirstHitEXT,
                         0xff, p + sun * 0.002, 0.001, sun, 1.5);
    while (rayQueryProceedEXT(q)) {}
    bool hit = rayQueryGetIntersectionTypeEXT(q, true) != gl_RayQueryCommittedIntersectionNoneEXT;
    float keep = 1.0 - smoothstep(15.0,20.0,forwardDepth);
    // Select stronger direct occlusion; never multiply two estimates of the same shadow.
    return hit ? min(raster, 1.0 - keep) : raster;
#else
    return raster;
#endif
}
void main()
{
    // Diagnostic visibility only, never an override of the ambient/material lighting.
    outColor = vec4(contactVisibility(worldPosition, normalize(toSun), sampleInputs.x,
                   sampleInputs.y, sampleInputs.z > 0.5),0.0,0.0,1.0);
}
