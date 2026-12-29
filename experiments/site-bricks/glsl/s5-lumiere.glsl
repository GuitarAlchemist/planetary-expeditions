// BRIQUE-SITE S5, the light that falls on the ground and the stones. PROTOTYPE.
//   SITE_SKY_LIGHT  0: the engine's own two terms. 1: sun and sky shared out as the engine's own dust would do it.
//   SITE_ROUGH      degrees of slope of the grains too small to draw. 0: a perfectly even matt face, as before. CHOSEN.
//   SITE_SHEEN      0: no reflection. 1: a rock's bare face, unlike dust, sends a little light back like any stone. CHOSEN.
// Mars's dust takes light from the sun's beam and gives most of it back from the whole sky: the lower the sun, the softer
// the shade. Worked out, not measured, from the dust the engine already assumes (optical depth 0.5): two streams, light sent
// forward at 0.7, a little of it lost. FLAT SUNLIT GROUND KEEPS THE VERY BRIGHTNESS AND COLOUR IT HAD: only shade, slopes and stones change.
const float SITE_DUST_DEPTH = 0.5;      // the engine's own
const float SITE_DUST_FORWARD = 0.7;    // published range for Mars's dust 0.6 to 0.75, value chosen
const float SITE_DUST_LOSS = 0.10;      // share lost, chosen to meet the published table at depth 0.5 (NASA TM-103623 family, Appelbaum and Flood 1990, table III)
const vec3 SITE_SKY_TINT = vec3(1.13, 0.98, 0.75); // red over blue 1.51, the sky of NASA's PIA16800 as the eye would see it

// x: the sun's beam, y: the sky, both on flat ground; their sum is what the engine gives it.
vec2 siteShare(float up)
{
    float m = max(up, 0.03), beam = exp(-SITE_DUST_DEPTH * (1.0 - SITE_DUST_FORWARD * SITE_DUST_FORWARD) / m);
    float thin = (1.0 - SITE_DUST_FORWARD) * SITE_DUST_DEPTH;
    float all_ = (2.0 / 3.0 + m + (2.0 / 3.0 - m) * exp(-thin / m)) / (4.0 / 3.0 + thin) * exp(-SITE_DUST_LOSS * SITE_DUST_DEPTH / m);
    float flat_ = 0.15 + 1.1 * max(up, 0.0);
    return flat_ * vec2(beam, max(all_ - beam, 0.0)) / max(all_, beam);
}

// SITE_BOUNCE  0: the soil sends back a fixed third of its light to a face in the shade. 1: worked out. A face turned from the sun looks on
//   the strip of its own shade, as wide as the sun is low, then on sunlit soil: the share of each is the plain geometry of a long wall on flat
//   ground. Under a high sun most of what it sees is lit. The soil's colour is then the one drawn there, not the site's two ends mixed.
float soilLit(vec3 n, vec3 toSun, float visibility, vec2 share)
{
    float shut = mix(0.35, 1.0, visibility);
    if (SITE_BOUNCE <= 0.0) return shut;
    float level = max(length(toSun.xz), 1e-4), wide = max(-dot(n.xz / max(length(n.xz), 1e-3), toSun.xz / level), 0.0) * level / max(toSun.y, 0.03);
    float dark = 1.0 + wide - sqrt(1.0 + wide * wide), own = 1.0 - dark * share.x / max(share.x + share.y, 1e-4);
    return mix(shut, max(own, shut), SITE_BOUNCE * (1.0 - smoothstep(-0.10, 0.15, dot(n, toSun))));
}

// SITE_SKY_SIDE  0: the sky is a quarter brighter on the sun's side, as before. 1, for the ground's own small relief: as Mars's dust makes it. It
//   sends light forward, so most of the sky's light comes from around the sun: in the shade a grain is still lit from one side. Worked out by
//   single scattering (dust depth 0.5, forward 0.7, the 20 degrees around the sun hidden by what throws the shade), a quarter of the light taken
//   as even for what is scattered more than once. exp(0.86 cos(sun) n) follows that sum within 0.1 up to 60 degrees of slope. Flat ground does not change,
//   nor a hill's or a dune's own slope, given as "large": how far it leans towards the sun; -9 for a stone. Stones keep the older quarter: their far side would lose half its sky light, and no ground photo read here says by how much.
// wide: the surface as the sky sees it. n: the same with its finest grain, for the sun. open: share of the sky it sees. ground: colour of the soil around, which sends light back up.
vec3 siteLight(vec3 wide, vec3 n, vec3 toSun, float visibility, float rough, float open, vec3 ground, float large)
{
    float facing = rough * visibility * max(dot(n, toSun), 0.0);
    if (SITE_SKY_LIGHT <= 0.0) return vec3((0.05 + 0.10 * (0.5 + 0.5 * wide.y)) * open + 1.1 * facing);
    vec2 share = siteShare(toSun.y);
    float up = 0.5 + 0.5 * wide.y, tint = min(1.0, 0.6 * share.x / max(share.y, 1e-4));
    vec3 skyColour = mix(vec3(1.0), SITE_SKY_TINT, tint), beamColour = vec3(1.0) + (vec3(1.0) - skyColour) * share.y / max(share.x, 1e-4);
    vec2 towards = toSun.xz / max(length(toSun.xz), 1e-4);
    float side = 1.0 + 0.25 * dot(wide.xz, towards); // the sky is brighter on the sun's side; nothing on flat ground
    if (SITE_SKY_SIDE > 0.0 && large > -2.0) side = mix(side, (1.0 + 0.25 * large) * exp(0.86 * length(toSun.xz) * (dot(wide.xz, towards) - large)), SITE_SKY_SIDE);
    vec3 fromSky = share.y * skyColour * up * side * open;
    vec3 fromGround = (1.0 - up) * ground * (share.x + share.y) * soilLit(wide, toSun, visibility, share) * open;
    return mix(vec3((0.05 + 0.10 * up) * open + 1.1 * facing), fromSky + fromGround + share.x / max(toSun.y, 0.03) * beamColour * facing, SITE_SKY_LIGHT);
}

// Rough ground hides its own shade from an eye with the sun behind it: brighter there, darker against the sun. Oren and
// Nayar's short form, 1 where no shade is hidden.
float siteRough(vec3 n, vec3 toSun, vec3 view)
{
    float s2 = SITE_ROUGH * SITE_ROUGH * 0.00030462, a = 1.0 - 0.5 * s2 / (s2 + 0.33), b = 0.45 * s2 / (s2 + 0.09);
    float ns = clamp(dot(n, toSun), 0.02, 1.0), nv = clamp(dot(n, view), 0.08, 1.0);
    vec3 s = toSun - n * dot(n, toSun), v = view - n * dot(n, view);
    float same = max(dot(s, v) / max(length(s) * length(v), 1e-4), 0.0);
    return 1.0 + b / a * same * sqrt((1.0 - ns * ns) * (1.0 - nv * nv)) / max(ns, nv);
}

// The whole of it: matt light on the material, and the faint sheen of bare rock beside it, never mixed into its colour.
// bare: 0 under dust, which has none, 1 clean rock. At a low angle the grains hide most of it: a fifth of a smooth face's.
// The ground's slabs lie under dust and get none: with it they looked wet.
vec3 siteLit(vec3 material, vec3 wide, vec3 n, vec3 toSun, vec3 view, float visibility, float open, vec3 ground, float bare, float large)
{
    float rough = SITE_ROUGH > 0.0 ? siteRough(n, toSun, view) : 1.0;
    vec3 lit = material * siteLight(wide, n, toSun, visibility, rough, open, ground, large);
    if (SITE_SHEEN <= 0.0 || bare <= 0.0) return lit;
    vec3 h = normalize(toSun + view);
    float ns = max(dot(n, toSun), 0.0), nv = max(dot(n, view), 0.05), nh = max(dot(n, h), 0.0), vh = max(dot(view, h), 0.0);
    const float A2 = 0.1296; // roughness 0.6, squared twice
    float d = nh * nh * (A2 - 1.0) + 1.0, k = 0.32; // Schlick's k for that roughness
    float shine = A2 / (d * d) * (0.04 + 0.16 * pow(1.0 - vh, 5.0)) / (4.0 * (ns * (1.0 - k) + k) * (nv * (1.0 - k) + k));
    float beam = SITE_SKY_LIGHT > 0.0 ? siteShare(toSun.y).x / max(toSun.y, 0.03) : 1.1;
    return lit + SITE_SHEEN * bare * beam * visibility * ns * shine;
}
