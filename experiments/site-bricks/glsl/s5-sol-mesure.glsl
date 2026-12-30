// The ground measured in the rover's own stereo photos, dressed with the site's bricks. PROTOTYPE. Only a place that brings such a
// ground compiles this file, after site-bricks.glsl: it calls the shared bricks and changes none of them.
// The slabs and their edges are in the relief here, so nothing of s3-dalles, s3-cailloux or the ripples is drawn: no slab, pebble or ledge
// of ours stands on what was measured. Only the grain, finer than the 2 cm of the grid, is INVENTED.
//   SOL_SLAB, SOL_SAND  linear colours of the two, MEASURED at this stop to about 25 %. Only their hue and their ratio are used: how bright
//                       the ground is on average still comes from the orbital photo, so that the square does not stand out of its surroundings.
//   SOL_SHARE           share of slabs, MEASURED: keeps that average.
//   SOL_STATES          1 paints where each part comes from, for the checks. 0: the picture.
// Needs the light of 30-grain-a-l-ombre (site-ground@10).
// The vertex carries, in red: 1 on a slab, 0 on sand; in green: where that is known from, in eighths; in blue: the tone of the nearest slab,
// CHOSEN. The length of its normal is the share of sky seen from there, worked out on this very relief.
vec3 solState(int code)
{
    return code == 1 ? vec3(0.10, 0.55, 0.20) : code == 2 ? vec3(0.35, 0.95, 0.40) : code == 3 ? vec3(0.05, 0.30, 0.55) : code == 4 ? vec3(0.25, 0.65, 0.95)
         : code == 5 ? vec3(0.45, 0.28, 0.05) : code == 6 ? vec3(0.95, 0.65, 0.15) : code == 7 ? vec3(0.90, 0.10, 0.45) : vec3(0.45, 0.28, 0.05);
}

vec3 measuredGround(vec3 n, vec3 toSun, float visibility, float sky)
{
    vec2 p = vPos.xz, dx = dFdx(p), dy = dFdy(p);
    float print = max(length(dx), length(dy));
    const vec3 weigh = vec3(0.2126, 0.7152, 0.0722);
    SiteRead s = readSite(p);
    float target = mix(dot(sandColor(s), weigh), dot(rockColor(s), weigh), s.rock);
    float slabLight = dot(SOL_SLAB, weigh), sandLight = dot(SOL_SAND, weigh), beside = target / (SOL_SHARE * slabLight / sandLight + 1.0 - SOL_SHARE);

    // The mask is known every 2 cm: its edge is made a little ragged, by less than that.
    float ragged = 0.55 * turnedBand(p, vec2(0.36, 0.93), vec2(-6.1, 12.9), print, 0.026).x + 0.35 * turnedBand(p, vec2(0.80, -0.60), vec2(4.4, 2.7), print, 0.011).x;
    float mask = vColor.r, solid = smoothstep(0.32, 0.68, mask + ragged * (1.0 - abs(2.0 * mask - 1.0)));

    // Beyond 8 m slab and sand were not told apart in the photos, only guessed from the bumps, right two times in three: half the contrast.
    int from = int(floor(vColor.g * 8.0 + 0.5));
    if (from == 3 || from == 4) solid = 0.25 + 0.5 * solid;

    // Sand: the grains and crumbs the common ground has, and nothing larger.
    vec3 wide = stripBand(p, vec2(0.83, 0.56), vec2(3.3, 17.9), dx, dy, 5.3), hand = stripBand(p, vec2(-0.47, 0.88), vec2(9.7, -2.1), dx, dy, 0.62), fine = stripBand(p, vec2(0.21, 0.98), vec2(-7.3, 5.9), dx, dy, 0.11);
    vec3 grit = turnedBand(p, vec2(0.67, 0.74), vec2(5.7, 1.3), print, 0.034), dust = turnedBand(p, vec2(-0.89, 0.45), vec2(2.1, 8.9), print, 0.012);
    vec2 slope = 0.0030 * grit.yz + 0.0018 * dust.yz;
    vec3 sand = SOL_SAND / sandLight * beside * (1.0 + 0.10 * wide.x + 0.14 * hand.x + 0.14 * fine.x + 0.20 * grit.x + 0.16 * dust.x);
    if (SITE_FINE > 0.0 && print < 0.0052)
    {
        vec3 g1 = turnedBand(p, vec2(0.81, 0.59), vec2(1.9, -7.3), print, 0.0052), g2 = turnedBand(p, vec2(-0.53, 0.85), vec2(-4.1, 2.7), print, 0.0021), g3 = turnedBand(p, vec2(0.17, 0.985), vec2(6.3, 3.1), print, 0.0009);
        slope += SITE_FINE * (0.0015 * g1.yz + 0.0006 * g2.yz + 0.00026 * g3.yz);
        sand *= 1.0 + SITE_FINE * (0.16 * g1.x + 0.13 * g2.x + 0.10 * g3.x);
    }
    vec3 soilNormal = normalize(n - n.y * vec3(slope.x, 0.0, slope.y));

    // Slab: the bare face of the common stones, worn and pitted, under a coat of the dust measured here.
    RockFace face = rockFace(vPos, n, print);
    vec3 slab = SOL_SLAB / slabLight * beside * slabLight / sandLight * (1.0 + 0.55 * face.tone.x) * (1.0 - 0.14 * face.tone.y) * (1.0 + 0.10 * hand.x + 0.24 * (vColor.b - 0.5));
    vec3 slabNormal = normalize(mix(n, face.normal, 0.7));

    vec4 tail;
    vec2 stones = stoneShade(p, n, toSun, print, tail); // a standing stone beside the square still shades it; its tail of sand is not drawn on what was measured
    vec3 material = mix(sand, slab, solid), normal = normalize(mix(soilNormal, slabNormal, solid));
    vec3 lit = siteLit(material, n, normal, toSun, siteView(), min(visibility, stones.x), min(length(vNormal), 1.0) * stones.y * (1.0 - 0.12 * solid * face.tone.y), material, 0.0, dot(n.xz, toSun.xz) / max(length(toSun.xz), 1e-4));
    if (SOL_STATES > 0) return solState(from) * (0.25 + 0.9 * dot(lit, weigh) / max(target, 1e-3));
    return SITE_GAIN * lit;
}
