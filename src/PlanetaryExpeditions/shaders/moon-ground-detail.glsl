// Invented sub-grid appearance only; sampled in metres, independent of triangles.
// Fade octaves by projected pixel footprint; no detail on Mars or beyond local survey patch.
float moonHash(vec3 p)
{
    p=fract(p*.1031); p+=dot(p,p.yzx+33.33); return fract((p.x+p.y)*p.z);
}
float moonNoise(vec3 p)
{
    vec3 i=floor(p),f=fract(p);
    f=f*f*(3.-2.*f);
    return mix(mix(mix(moonHash(i),moonHash(i+vec3(1,0,0)),f.x),
        mix(moonHash(i+vec3(0,1,0)),moonHash(i+vec3(1,1,0)),f.x),f.y),
        mix(mix(moonHash(i+vec3(0,0,1)),moonHash(i+vec3(1,0,1)),f.x),
        mix(moonHash(i+vec3(0,1,1)),moonHash(i+vec3(1,1,1)),f.x),f.y),f.z)*2.-1.;
}
float moonBand(vec3 p,float scale,float footprint)
{
    float available=1.-smoothstep(.25,.75,footprint/scale);
    return available*moonNoise(p/scale);
}
void moonLocalDetail(vec3 p,inout vec3 n,inout vec3 material)
{
    float weight=1.-smoothstep(96.,128.,max(abs(p.x),abs(p.z)));
    weight*=1.-smoothstep(180.,200.,length(p));
    float footprint=max(length(dFdx(p)),length(dFdy(p)));
    if(weight<=0.) return;
    // Grain families remain sparse, rather than unbounded high-frequency noise.
    float a=moonBand(p,.35,footprint), b=moonBand(p,.08,footprint), c=moonBand(p,.018,footprint);
    float dust=smoothstep(.65,.95,n.y);
    material*=1.+weight*(.13*a+.17*b+.15*c)*(1.-.30*dust);
    vec3 gradient=vec3(moonBand(p+vec3(.040,0,0),.08,footprint)-b,0.,
        moonBand(p+vec3(0,0,.040),.08,footprint)-b);
    // A tiny roughness proxy, projected onto the original tangent plane.
    n=normalize(n+weight*.17*(gradient-n*dot(n,gradient)));
}
