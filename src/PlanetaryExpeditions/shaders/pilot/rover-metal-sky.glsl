// Rover-only indirect sky chromaticity witness. Reuse the scene's dustySky function
// and keep the original prefiltered atlas/intensity: not a calibrated sky radiance
// field, measured BRDF or full directional GGX convolution of clouds.
vec3 sceneMetalSkyFill(vec3 atlasFill, vec3 reflectedRay, vec3 toSun, float roughness, float metal)
{
    // Keep the source dielectric krinkle unchanged: this is a metallic-only witness.
    if (metal < 0.5) return atlasFill;
    // Ground and the horizon are unchanged. Cross the horizon without a color seam.
    if (reflectedRay.y <= 0.0) return atlasFill;
    const vec3 luminance = vec3(0.2126, 0.7152, 0.0722);
    vec3 sky = dustySky(reflectedRay, toSun);
    // Very rough materials should not inherit the sharp chromaticity of a tiny sky patch.
    // This is an explicitly approximate, bounded chromaticity blend toward zenith.
    float broaden = roughness*roughness;
    sky = mix(sky,dustySky(vec3(0.0,1.0,0.0),toSun),vec3(broaden));
    float skyY = dot(sky,luminance);
    if (skyY <= 0.000001) return atlasFill;
    vec3 matched = sky * (dot(atlasFill,luminance)/skyY);
    float aboveHorizon = smoothstep(0.0,0.22,reflectedRay.y);
    return mix(atlasFill,matched,vec3(aboveHorizon));
}
