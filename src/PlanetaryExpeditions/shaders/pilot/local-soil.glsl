layout(set=1,binding=0) uniform sampler2DArray groundAlbedo;
layout(set=1,binding=1) uniform sampler2DArray groundSurface;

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
    vec2 px=dFdx(p), py=dFdy(p);
    vec3 dust=textureGrad(groundAlbedo,vec3(uv,0),dx,dy).rgb;
    vec3 stone=textureGrad(groundAlbedo,vec3(uv,1),dx,dy).rgb;
    vec2 dg=textureGrad(groundSurface,vec3(uv,0),dx,dy).rg;
    vec2 rg=textureGrad(groundSurface,vec3(uv,1),dx,dy).rg;
    float depth=1.0/gl_FragCoord.w;
    float localWeight=(1.0-smoothstep(patchInner,patchOuter,length(p-center)))*(1.0-smoothstep(fadeStart,fadeEnd,depth));
    // Dérivées écran prises avant le retour anticipé, et séparément pour chaque couche :
    // la transition du masque poussière/pierre ne crée ainsi aucune arête dans le bump.
    vec2 dustRise=vec2(dFdx(dg.r),dFdy(dg.r));
    vec2 stoneRise=vec2(dFdx(rg.r),dFdy(rg.r));
    if (localWeight<=0.0) return previous;

    // Trois octaves du value noise en mètres du shader hôte (grainBand), chacune tournée
    // et décalée pour qu'aucune grille ne s'aligne sur les axes, la tuile ou les autres.
    // grainBand estompe une octave avant que ses cellules deviennent plus petites qu'un pixel.
    float footprint=max(length(px),length(py));
    float wide=grainBand(mat2(.8,.6,-.6,.8)*p+vec2(17.3,-5.9),vec2(footprint),3.1);
    float middle=grainBand(mat2(.28,.96,-.96,.28)*p+vec2(-8.7,23.1),vec2(footprint),1.15);
    float fine=grainBand(mat2(-.6,.8,-.8,-.6)*p+vec2(31.9,11.3),vec2(footprint),.43);

    // Couverture de pierre : de larges zones, fragmentées aux échelles plus petites. L'écart
    // de hauteur fait suivre au bord le relief du matériau ; faible pour ne pas le strier.
    float cover=.5+.60*wide+.45*middle+.30*fine+.12*(rg.r-dg.r)+.43*(1.0-n.y);
    float rock=smoothstep(.60,.88,cover);

    // Le ton de la poussière varie avec des poids orthogonaux à ceux de la couverture : les
    // zones claires et sombres ne soulignent pas les zones pierreuses. Pierre un peu grisée.
    float drift=.30*wide-.25*middle-.23*fine;
    vec3 driftDust=dust*(1.0+.8*drift);
    vec3 greyStone=mix(stone,vec3(dot(stone,vec3(.2126,.7152,.0722))),.30);

    // Le soleil rasant distingue les zones de sable lisse des zones plus graveleuses.
    float gravel=smoothstep(-.20,.20,middle-.5*wide);
    vec2 rise=mix(dustRise*mix(.5,1.15,gravel),stoneRise,rock);

    // A bump changes the normal only. No geometry, occlusion, or heightmap samples change.
    const float bumpMeters = .007;
    float det=px.x*py.y-px.y*py.x;
    vec2 slope=vec2(0.0);
    if (abs(det)>1e-8)
        slope=vec2(rise.x*py.y-rise.y*px.y,px.x*rise.y-py.x*rise.x)/det;
    vec3 normal=normalize(n-localWeight*bumpMeters*vec3(slope.x,0,slope.y));
    // Rough dusty ground uses a broad, low-amplitude raking-light response, not metal highlights.
    float facing=max(dot(normal,toSun),0.0);
    float broadSheen=(1.0-mix(dg.g,rg.g,rock))*.05*sqrt(facing);
    vec3 material=mix(driftDust,greyStone,rock);
    vec3 textured=material*(.05+.10*sky+1.1*visibility*facing) + visibility*broadSheen*material;
    return mix(previous,textured,localWeight*.87);
}
