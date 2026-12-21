#version 450
layout(location=0) in vec2 disk;
layout(location=1) flat in vec3 sun;
layout(location=2) flat in float moon;
layout(location=0) out vec4 emission;
void main()
{
    // Resolve the genuine sub-pixel footprint (e.g. Deimos at 1x), not a forced minimum diameter.
    vec2 dx=dFdx(disk), dy=dFdy(disk);
    int count=max(length(dx),length(dy))>.4 ? 4 : 2;
    float light=0.0;
    for(int i=0;i<count;i++)
       for(int j=0;j<count;j++)
       {
           vec2 sub=(vec2(i,j)+.5)/float(count)-.5;
           vec2 p=disk+sub.x*dx+sub.y*dy;
           float rr=dot(p,p);
           if(rr<=1.0)
           {
               vec3 n=vec3(p,sqrt(max(1.0-rr,0.0)));
               light+=max(dot(n,sun),0.0);
           }
       }
    // Illustrative exposure only, no eclipse, measured albedo, or effect on ground lighting.
    vec3 color=mix(vec3(.54,.49,.42),vec3(.42,.40,.38),moon);
    emission=vec4(color*(light/float(count*count)),0.0);
}
