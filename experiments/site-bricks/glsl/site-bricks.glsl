// The bricks of one site, in the order they need each other. PROTOTYPE, off by default: see experiments/site-bricks.
#include "site-noise.glsl"
#include "../soil-footprint-filter.glsl"
#include "s3-petites-rides.glsl"
#include "s2-couleur.glsl"
#include "s3-grandes-rides.glsl"
#include "s3-dalles-03.glsl"
#include "s3-pierres.glsl"
#include "s3-cailloux.glsl"
#include "s5-lumiere.glsl"
#include "s5-sol.glsl"

// The marker post and any other object share the ground's mesh: they keep the light they had.
vec3 siteSurface(vec3 lit, vec3 n, vec3 toSun, float visibility, float sky)
{
    return isStone(vColor) ? lit : siteGround(n, toSun, visibility, sky);
}
