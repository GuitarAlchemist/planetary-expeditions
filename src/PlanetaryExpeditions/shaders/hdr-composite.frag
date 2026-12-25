#version 450
layout(location=0) in vec2 uv;
layout(set=0,binding=0) uniform sampler2D sceneHdr;
layout(location=0) out vec4 outColor;
// The common compact ACES-like filmic fit, not a full ACES color workflow.
vec3 hdrAces(vec3 c)
{
    vec3 x=clamp(c,vec3(0),vec3(64));
    return clamp((x*(2.51*x+0.03))/(x*(2.43*x+0.59)+0.14),0.0,1.0);
}
// Strictly scene-linear highlight excess. SDR pixels alone never glow.
vec3 hdrBright(vec3 c)
{
    vec3 x=clamp(c,vec3(0),vec3(16));
    float peak=max(x.r,max(x.g,x.b));
    return x*(max(peak-1.0,0.0)/max(peak,0.0001));
}
void main()
{
    vec2 px=1.0/vec2(textureSize(sceneHdr,0));
    vec3 direct=texture(sceneHdr,uv).rgb;
    // Bounded 12-tap native-pixel-radius bloom approximation.
    // Three rotated symmetric rings, not yet a mip/compute blur pyramid.
    vec3 bloom=vec3(0);
    bloom+=0.125*(hdrBright(texture(sceneHdr,uv+px*vec2( 2, 0)).rgb)+hdrBright(texture(sceneHdr,uv+px*vec2(-2, 0)).rgb)
                 +hdrBright(texture(sceneHdr,uv+px*vec2( 0, 2)).rgb)+hdrBright(texture(sceneHdr,uv+px*vec2( 0,-2)).rgb));
    bloom+=0.075*(hdrBright(texture(sceneHdr,uv+px*vec2( 6, 6)).rgb)+hdrBright(texture(sceneHdr,uv+px*vec2(-6, 6)).rgb)
                 +hdrBright(texture(sceneHdr,uv+px*vec2( 6,-6)).rgb)+hdrBright(texture(sceneHdr,uv+px*vec2(-6,-6)).rgb));
    bloom+=0.050*(hdrBright(texture(sceneHdr,uv+px*vec2(18, 0)).rgb)+hdrBright(texture(sceneHdr,uv+px*vec2(-18, 0)).rgb)
                 +hdrBright(texture(sceneHdr,uv+px*vec2( 0,18)).rgb)+hdrBright(texture(sceneHdr,uv+px*vec2( 0,-18)).rgb));
    // Swapchain is sRGB: hardware performs the sole linear->sRGB encoding.
    outColor=vec4(hdrAces(direct+bloom*0.10),1.0);
}
