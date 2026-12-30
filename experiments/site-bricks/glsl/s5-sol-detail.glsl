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
//
// DETAIL READ IN THE PHOTO. Two maps of the same square, drawn only: what a wheel or a foot touches is
// still MeasuredGround.Height, every 2 cm, and does not change.
//   solFine, 2 layers, one texel per SOL_FINE.w metres. Layer 0: r share of slab, g tone, b how much this map counts, a share of sky.
//            Layer 1: r, g slope east and south, b height over the drawn ground, a share of pebble.
//   solSeen, 1 layer, one texel per SOL_SEEN.w metres: r share of slab, g tone, b how much it counts. All the ground the photos saw.
// MEASURED: the 2 cm relief under it. SEEN in the photo: outline of slabs, cracks, tone, place and width of pebbles. DEDUCED: how high a
// slab's edge and a pebble stand, from the stereo and from the shadow in the photo. INVENTED: a pebble's facets.
//   SOL_FINE, SOL_SEEN  west edge, north edge (as east and south of the world, metres), width, metres in a texel. A width of 0: no such map.
layout(set=2,binding=0) uniform sampler2DArray solFine;
layout(set=2,binding=1) uniform sampler2DArray solSeen;
const float SOL_TONE = 200.0 / 255.0, SOL_HIGH = 0.04, SOL_STEEP = 2.0;

vec2 solUv(vec4 where_, vec2 p) { return (p - where_.xy) / max(where_.z, 1e-3); }
float solUp(vec2 uv, float lod) { return (textureLod(solFine, vec3(uv, 1.0), lod).b * 2.0 - 1.0) * SOL_HIGH; }

// Share of the sun left by the small relief, under any sun. The shadow map, one texel per 2 cm, does the rest.
float solSunny(vec2 p, vec3 n, vec3 toSun, float lod, float print)
{
    float flat_ = max(length(toSun.xz), 1e-4), climb = max(dot(n, toSun) / (max(n.y, 0.3) * flat_), 0.02), here = solUp(solUv(SOL_FINE, p), lod);
    float reach = min((SOL_HIGH - here) / climb, 0.35), most = -1.0;
    for (int i = 0; i < 20; i++)
    {
        float t = (float(i) + 0.7) / 20.0; t *= t; t = 0.0035 + t * reach; // shorter steps near the point
        most = max(most, solUp(solUv(SOL_FINE, p + toSun.xz / flat_ * t), lod) - here - climb * t);
    }
    return 1.0 - smoothstep(0.0002, 0.0016 + 0.35 * print, most);
}

//   SOL_SOWN  1: invented pebbles where nothing was seen. 0: none.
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
    int from = int(floor(vColor.g * 8.0 + 0.5));

    // The map of 4 mm, where there is one and a pixel is small enough to gain from it; then the one of 2 cm; then the corners' own values.
    vec2 uvSeen = solUv(SOL_SEEN, p), sx = dx / max(SOL_SEEN.z, 1e-3), sy = dy / max(SOL_SEEN.z, 1e-3), uvFine = solUv(SOL_FINE, p), fx = dx / max(SOL_FINE.z, 1e-3), fy = dy / max(SOL_FINE.z, 1e-3);
    vec4 seen = vec4(0.0), photo = vec4(0.0), small = vec4(0.5, 0.5, 0.5, 0.0);
    if (SOL_SEEN.z > 0.0 && all(lessThan(abs(uvSeen - 0.5), vec2(0.5)))) seen = sampleSoil(solSeen, uvSeen, 0.0, sx, sy, soilFilter(sx, sy, float(textureSize(solSeen, 0).x)));
    float lit_ = 1.0, lod = 0.0;
    bool near = SOL_FINE.z > 0.0 && all(lessThan(abs(uvFine - 0.5), vec2(0.499)));
    if (near)
    {
        float edge = float(textureSize(solFine, 0).x), across = min(length(dx), length(dy));
        lod = clamp(log2(max(across / SOL_FINE.w, 1.0)), 0.0, 6.0);
        if (textureLod(solFine, vec3(uvFine, 0.0), 3.0).b > 0.0)
        {
            SoilFilter print_ = soilFilter(fx, fy, edge);
            photo = sampleSoil(solFine, uvFine, 0.0, fx, fy, print_);
            small = sampleSoil(solFine, uvFine, 1.0, fx, fy, print_);
            if (across < 0.03) lit_ = mix(1.0, solSunny(p, n, toSun, lod, across), 1.0 - smoothstep(0.012, 0.03, across));
        }
    }
    float known = max(photo.b, from == 1 || from == 2 ? seen.b : 0.0); // 1: the photo saw this very ground
    float tone = mix(seen.g, photo.g, photo.b), share_ = mix(seen.r, photo.r, photo.b);
    float target = mix(dot(sandColor(s), weigh), dot(rockColor(s), weigh), s.rock);
    float slabLight = dot(SOL_SLAB, weigh), sandLight = dot(SOL_SAND, weigh), beside = target / (SOL_SHARE * slabLight / sandLight + 1.0 - SOL_SHARE);

    // The mask is known every 2 cm: its edge is made a little ragged, by less than that.
    float ragged = 0.55 * turnedBand(p, vec2(0.36, 0.93), vec2(-6.1, 12.9), print, 0.026).x + 0.35 * turnedBand(p, vec2(0.80, -0.60), vec2(4.4, 2.7), print, 0.011).x;
    float mask = vColor.r, solid = smoothstep(0.32, 0.68, mask + ragged * (1.0 - abs(2.0 * mask - 1.0)));

    // Beyond 8 m slab and sand were not told apart in the photos, only guessed from the bumps, right two times in three: half the contrast.
    if (from == 3 || from == 4) solid = 0.25 + 0.5 * solid;
    solid = mix(solid, share_, known);

    // Sand: the grains and crumbs the common ground has, and nothing larger.
    vec3 wide = stripBand(p, vec2(0.83, 0.56), vec2(3.3, 17.9), dx, dy, 5.3), hand = stripBand(p, vec2(-0.47, 0.88), vec2(9.7, -2.1), dx, dy, 0.62), fine = stripBand(p, vec2(0.21, 0.98), vec2(-7.3, 5.9), dx, dy, 0.11);
    vec3 grit = turnedBand(p, vec2(0.67, 0.74), vec2(5.7, 1.3), print, 0.034), dust = turnedBand(p, vec2(-0.89, 0.45), vec2(2.1, 8.9), print, 0.012);
    // Where the photo gives the tone, only what is finer than its texel stays invented.
    float ours = 1.0 - known, finer = 1.0 - photo.b;
    wide.x *= ours; hand.x *= ours; fine.x *= ours; grit *= finer; dust.x *= 0.35 + 0.65 * finer;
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
    face.tone *= mix(1.0, 0.45, photo.b);
    vec3 slab = SOL_SLAB / slabLight * beside * slabLight / sandLight * (1.0 + 0.55 * face.tone.x) * (1.0 - 0.14 * face.tone.y) * (1.0 + 0.10 * hand.x + 0.24 * (vColor.b - 0.5) * ours);
    // As bright as the photo has it, with its light and its shadows taken out; on average as the orbital photo has it.
    float photoTone = exp((tone - 128.0 / 255.0) / SOL_TONE) * target;
    sand *= mix(1.0, photoTone / beside, known); slab *= mix(1.0, photoTone / (beside * slabLight / sandLight), known);
    vec3 slabNormal = normalize(mix(n, face.normal, mix(0.7, 0.45, photo.b)));
    vec3 bent = n.y * vec3((small.r * 255.0 - 127.5) / 127.5 * SOL_STEEP, 0.0, (small.g * 255.0 - 127.5) / 127.5 * SOL_STEEP) * step(1e-4, photo.b);
    soilNormal = normalize(soilNormal - bent); slabNormal = normalize(slabNormal - bent);
    // A pebble wears the slabs' own hue, cleaner on top. CHOSEN.
    solid = max(solid, 0.8 * small.a * step(1e-4, photo.b));

    vec4 tail;
    vec2 stones = stoneShade(p, n, toSun, print, tail); // a standing stone beside the square still shades it; its tail of sand is not drawn on what was measured
    vec3 material = mix(sand, slab, solid), normal = normalize(mix(soilNormal, slabNormal, solid));
    vec3 lit = siteLit(material, n, normal, toSun, siteView(), min(min(visibility, stones.x), lit_), min(length(vNormal), 1.0) * mix(1.0, photo.a, 0.5 * photo.b) * stones.y * (1.0 - 0.12 * solid * face.tone.y), material, 0.0, dot(n.xz, toSun.xz) / max(length(toSun.xz), 1e-4));
    // Where the rover hid the ground, nothing was seen: the common ground's own INVENTED pebbles go on there, and never on what was measured.
    if (SOL_SOWN > 0.0 && from >= 5 && SITE_STEP >= 4 && SITE_PEBBLES > 0.0 && SOL_STATES == 0)
    {
        Pebbles few = pebbles(p, n, siteView(), toSun, s.rock, s.dune, min(length(dx), length(dy)));
        lit *= mix(0.45 + 0.55 * few.lit, 1.0, step(0.999, few.lit)) * few.open;
        if (few.cover > 0.0) lit = mix(lit, stoneFace(few.face, few.normal, rockColor(s) * (0.62 + 0.55 * few.tone), 0.0, toSun, siteView(), visibility, 0.5 + 0.5 * few.normal.y, 0.35), few.cover * SOL_SOWN);
    }
    if (SOL_STATES > 0) return solState(from) * (0.25 + 0.9 * dot(lit, weigh) / max(target, 1e-3));
    return SITE_GAIN * lit;
}
