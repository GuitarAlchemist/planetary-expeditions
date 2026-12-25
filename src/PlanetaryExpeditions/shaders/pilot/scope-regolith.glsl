#ifdef SCOPE_REGOLITH
// Illustrative stochastic granules, not measured albedo or displacement.
// Randomly distributed compact C2 kernels over independently seeded cells;
// no global sine carrier, axis-aligned texture tile, or repeating screen pattern.
uint grainHash(ivec2 cell,uint salt)
{
    uint h=uint(cell.x)*0x9e3779b9u ^ uint(cell.y)*0x85ebca6bu ^ salt;
    h=(h^(h>>16u))*0x7feb352du; h=(h^(h>>15u))*0x846ca68bu;
    return h^(h>>16u);
}
float grainDraw(ivec2 cell,uint salt)
{
    return float(grainHash(cell,salt)>>8u)/16777215.0;
}

// x: signed tone, yz: analytic tangent height gradient. The compact
// (1-r^2)^3 kernel and its first two derivatives vanish at the radius.
vec3 grainKernel(vec2 displacement,float radius,float tone,float height)
{
    vec2 q=displacement/radius;
    float t=max(0.0,1.0-dot(q,q));
    return vec3(t*t*t*tone,(-6.0*height/radius)*q*t*t);
}
vec3 regolithGrains(vec2 p,vec2 dpdx,vec2 dpdy,float cell,float height,float albedo,uint salt,float fill)
{
    // Conservative pixel radius in units of the smallest possible granule.
    // Fade before the pixel footprint spans a whole grain; no high-frequency
    // reconstruction at unresolved scale. At tiny footprints the center
    // sample is sufficient; four Gaussian-quadrature samples cover a pixel
    // at the transition.
    float coverage=.5*(length(dpdx)+length(dpdy))/(.29*cell);
    float keep=1.0-smoothstep(.20,.63,coverage);
    if(keep<=0.0)return vec3(0.0);
    vec2 grid=p/cell;
    ivec2 home=ivec2(floor(grid));
    vec2 within=fract(grid)*cell;
    vec2 sx=dpdx*.288675134594813,sy=dpdy*.288675134594813;
    float integrate=smoothstep(.06,.18,coverage);
    vec3 result=vec3(0.0);
    // Radius <= .57 cell, pixel extent < .19 cell while enabled: 3x3
    // neighbor cells contain every contributing kernel, including boundary.
    for(int y=-1;y<=1;y++)
    for(int x=-1;x<=1;x++)
    {
        ivec2 id=home+ivec2(x,y);
        if(grainDraw(id,salt)>fill)continue;
        vec2 center=(vec2(x,y)+vec2(grainDraw(id,salt^0x45b8a3f1u),grainDraw(id,salt^0x91572d43u)))*cell;
        float radius=cell*mix(.29,.57,grainDraw(id,salt^0x21384fb9u));
        // Independent symmetric signs: zero mean over the hashed seed ensemble.
        float tone=albedo*(2.0*grainDraw(id,salt^0xdf5488a1u)-1.0);
        float rise=height*(2.0*grainDraw(id,salt^0x4a761b29u)-1.0);
        vec2 q=within-center;
        vec3 mid=grainKernel(q,radius,tone,rise);
        if(integrate>0.0)
        {
            vec3 box=.25*(grainKernel(q+sx+sy,radius,tone,rise)+grainKernel(q+sx-sy,radius,tone,rise)
                         +grainKernel(q-sx+sy,radius,tone,rise)+grainKernel(q-sx-sy,radius,tone,rise));
            mid=mix(mid,box,integrate);
        }
        result+=mid;
    }
    return result*keep;
}
vec3 scopeRegolith(vec2 p,vec2 dpdx,vec2 dpdy,float gravel)
{
    float precisionKeep=1.0-smoothstep(28.0,64.0,length(p));
    if(precisionKeep<=0.0)return vec3(0.0);
    float density=mix(.52,.82,clamp(gravel,0.0,1.0));
    vec3 detail=regolithGrains(p,dpdx,dpdy,.00240,.000060,.080,0x9fa731bdu,density)
               +regolithGrains(p,dpdx,dpdy,.00095,.000024,.055,0x1786ad3fu,density)
               +regolithGrains(p,dpdx,dpdy,.00032,.000008,.035,0xd7952f85u,density);
    // Smooth saturation of rare overlaps keeps shading-only perturbations bounded
    // and symmetric in sign. Dust is quieter; gravel supports stronger detail.
    detail.x=.12*detail.x/sqrt(.0144+detail.x*detail.x);
    detail.yz*=.32/sqrt(.1024+dot(detail.yz,detail.yz));
    return precisionKeep*mix(.65,.95,clamp(gravel,0.0,1.0))*detail;
}
#endif
