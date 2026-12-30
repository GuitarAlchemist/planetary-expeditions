// PROTOTYPE, from an earlier picture study of Candor: every line below is that work's but the one that calls placeAt().
// Included after candor-bands.glsl by OrbitalDress.Fragment, where vPos is counted from the visit's start, as in that work.
// The mesh brings what was read in two orbital photos: the ground's tone every 30 cm, where dark sand lies, and each
// boulder's place, width and brightness. Everything below is invented: hues, cracks, plates, ripples, grain, dust.
// Candor's floor is the reverse of Viking's: light, layered, cracked rock, with dark sand in the hollows and in dunes.
const vec3 CANDOR_ROCK = vec3(0.455, 0.284, 0.172);   // linear; the light layered rock
const vec3 CANDOR_SAND = vec3(0.178, 0.108, 0.069);   // dark basaltic sand
const vec3 CANDOR_DARK = vec3(0.150, 0.098, 0.068);   // the darkest boulders
const vec3 CANDOR_SKYLIGHT = vec3(1.12, 0.98, 0.80);  // the dusty sky's own colour on what the sun does not reach
const float CANDOR_FILL = 0.26;                       // how strong it is beside the sun: chosen by eye
// SITE_COVER, SITE_FALL, SITE_SMALLEST_ANGLE and SITE_WIND come from OrbitalDress.cs.

// A rough mesh would shade itself in the wide map's 6 cm texels: read it a little towards the sun.
float stoneSunlight(vec3 toSun)
{
    vec4 p = vec4(placeAt() + 0.12 * toSun + 0.05 * normalize(vNormal), 1.0);
    return texture(shadowMap, vec3(vec2(dot(pc.LightX, p), dot(pc.LightY, p)) * 0.5 + 0.5, min(dot(pc.LightDepth, p), 1.0)));
}

float corner3(ivec3 c) { return mineralTone(ivec2(c.x + 157 * c.z, c.y - 311 * c.z)); }

// Smooth noise around 0 and its slope, in stone space. Fades out before its cells get smaller than a pixel.
vec4 roughness(vec3 at, float cell, float footprint)
{
    float keep = 1.0 - smoothstep(0.30, 0.90, footprint / cell);
    if (keep <= 0.0) return vec4(0.0);
    vec3 grid = at / cell;
    ivec3 i = ivec3(floor(grid));
    vec3 f = fract(grid), t = f * f * (3.0 - 2.0 * f), d = 6.0 * f * (1.0 - f) / cell;
    float a = corner3(i), b = corner3(i + ivec3(1, 0, 0)), c = corner3(i + ivec3(0, 1, 0)), e = corner3(i + ivec3(1, 1, 0));
    float g = corner3(i + ivec3(0, 0, 1)), h = corner3(i + ivec3(1, 0, 1)), k = corner3(i + ivec3(0, 1, 1)), l = corner3(i + ivec3(1, 1, 1));
    float low = mix(mix(a, b, t.x), mix(c, e, t.x), t.y), high = mix(mix(g, h, t.x), mix(k, l, t.x), t.y);
    vec3 slope = vec3(mix(mix(b - a, e - c, t.y), mix(h - g, l - k, t.y), t.z), mix(mix(c - a, e - b, t.x), mix(k - g, l - h, t.x), t.z), high - low) * d;
    return keep * vec4(mix(low, high, t.z) - 0.5, slope);
}

// Plates of broken rock: distance to the nearest joint in metres, the way out across it, each plate's own tone and tilt.
struct Plate { float edge; vec2 outward; float tone; vec2 tilt; };
Plate plateAt(vec2 p, vec2 turn, float cell, float stretch, ivec2 salt)
{
    vec2 q = vec2(turn.x * p.x - turn.y * p.y, turn.y * p.x + turn.x * p.y) / vec2(cell * stretch, cell);
    ivec2 home = ivec2(floor(q));
    float first = 9.0, second = 9.0;
    vec2 to1 = vec2(0.0), to2 = vec2(0.0);
    ivec2 owner = home;
    for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++)
    {
        ivec2 id = home + ivec2(x, y);
        vec2 at = vec2(id) + 0.10 + 0.80 * vec2(mineralTone(id + ivec2(619, 23) + salt), mineralTone(id + ivec2(37, 811) + salt));
        vec2 away = at - q;
        float d = dot(away, away);
        if (d < first) { second = first; to2 = to1; first = d; to1 = away; owner = id; }
        else if (d < second) { second = d; to2 = away; }
    }
    vec2 across = to2 - to1;
    float wide = max(length(across), 1e-4);
    vec2 way = across / wide;
    vec2 way2 = normalize(vec2(way.x / stretch, way.y));
    Plate plate;
    plate.edge = dot(0.5 * (to1 + to2), way) * cell;
    plate.outward = vec2(turn.x * way2.x + turn.y * way2.y, -turn.y * way2.x + turn.x * way2.y);
    plate.tone = mineralTone(owner + ivec2(211, 97) + salt);
    plate.tilt = vec2(mineralTone(owner + ivec2(7, 401) + salt), mineralTone(owner + ivec2(503, 11) + salt)) - 0.5;
    return plate;
}

// Worn edges of thin beds: long, narrow ribs, five times longer than wide. Value (x) and slope (yz).
vec3 ribs(vec2 p, vec2 turn, vec2 shift, float footprint, float cell)
{
    vec2 q = vec2(turn.x * p.x - turn.y * p.y, turn.y * p.x + turn.x * p.y) * vec2(0.2, 1.0) + shift;
    vec3 band = slopedBand(q, footprint, cell);
    band.y *= 0.2;
    return vec3(band.x, turn.x * band.y + turn.y * band.z, turn.x * band.z - turn.y * band.y);
}

// One set of wind ripples: slope (xy) and height from -1 to 1 (z). Each cell of a few wavelengths carries its own short
// train of waves, a little turned and stretched. Where two neighbours disagree a crest forks or ends, as real ones do.
vec3 windRipples(vec2 p, vec2 dx, vec2 dy, float wave, float high, float turn, vec2 shift)
{
    float cycles = max(abs(dot(SITE_WIND, dx)), abs(dot(SITE_WIND, dy))) / wave;
    float keep = 1.0 - smoothstep(0.16, 0.48, cycles);
    if (keep <= 0.0) return vec3(0.0);
    float cell = 4.6 * wave;
    ivec2 home = ivec2(floor(p / cell));
    ivec2 salt = ivec2(shift);
    float s = 0.0, c = 0.0, all = 1e-4;
    vec2 ds = vec2(0.0), dc = vec2(0.0);
    for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++)
    {
        ivec2 id = home + ivec2(x, y);
        vec2 at = (vec2(id) + 0.5 + 0.7 * (vec2(mineralTone(id + salt), mineralTone(id + salt.yx + 71)) - 0.5)) * cell;
        vec2 r = (p - at) / cell;
        float fall = max(1.0 - dot(r, r) / 1.44, 0.0);
        if (fall <= 0.0) continue;
        // The wind's own slow turning, shared by neighbours, then each train's own.
        vec3 wide = turnedBand(at + shift, vec2(0.87, 0.50), vec2(41.3, 7.7), 0.0, 26.0 * wave);
        float angle = turn * (1.5 * wide.x + 0.75 * (mineralTone(id - salt) - 0.5));
        vec2 along = mat2(cos(angle), sin(angle), -sin(angle), cos(angle)) * SITE_WIND;
        vec2 k = along * 6.2831853 / (wave * (0.84 + 0.36 * mineralTone(id + 2 * salt.yx)));
        float phase = 6.2831853 / wave * dot(at, SITE_WIND) + 9.0 * wide.x + dot(k, p - at);
        float w = fall * fall * fall;
        vec2 dw = -6.0 * fall * fall * r / (1.44 * cell);
        float sn = sin(phase), cs = cos(phase);
        s += w * sn; c += w * cs; all += w;
        ds += w * cs * k + dw * sn; dc += dw * cs - w * sn * k;
    }
    float power = max(s * s + c * c, 1e-5), size = min(1.0, 1.5 * sqrt(power) / all);
    float phase = atan(s, c);
    vec2 way = (c * ds - s * dc) / power;
    way *= min(1.0, 1.6 * 6.2831853 / wave / max(length(way), 1e-3)); // a dislocation is no cliff
    float bent = phase - 0.42 * cos(phase); // steeper down the wind
    float h = high * size;
    return keep * vec3(-h * sin(bent) * (1.0 + 0.42 * sin(phase)) * way, size * cos(bent));
}

// The hills past the native tile. MEASURED: tone every metre and 4 m heights. DEDUCED: sand, roughness, crags of 2 to 14 m.
// Invented here: hues and everything finer than a metre.
vec3 hillSurface(vec3 n, vec3 toSun, float sky)
{
    float tone = vColor.r / 0.42, crag = clamp(-vColor.g / 0.22 - 0.05, 0.0, 1.0), sand = 1.0 - vColor.b / 0.13;
    float foot3 = max(length(dFdx(vPos)), length(dFdy(vPos)));
    vec4 a = roughness(vPos, 2.9, foot3), b = roughness(vPos + 11.0, 1.1, foot3), c = roughness(vPos - 7.0, 0.42, foot3), d = roughness(vPos + 3.0, 0.16, foot3);
    // The border between rock and sand is ragged below the photo's metre.
    sand = smoothstep(0.30, 0.70, sand + (0.9 * b.x + 0.7 * c.x + 0.4 * d.x) * smoothstep(0.02, 0.25, sand) * (1.0 - smoothstep(0.75, 0.98, sand)));
    float bare = max(crag, 0.35 * (1.0 - sand));
    vec3 bump = bare * (0.75 * a.yzw + 0.42 * b.yzw + 0.17 * c.yzw + 0.06 * d.yzw) + 0.02 * c.yzw;
    bump -= n * dot(bump, n);
    vec3 normal = normalize(n - bump);
    // Thin beds, level but for a slow warp, only where rock is bare.
    float beds = roughness(vec3(vPos.x * 0.03, vPos.y + 0.8 * a.x, vPos.z * 0.03), 0.8, foot3).x + 0.6 * roughness(vec3(vPos.x * 0.05, vPos.y + 0.5 * b.x + 5.0, vPos.z * 0.05), 0.3, foot3).x;
    vec3 rock = CANDOR_ROCK * mix(1.0, tone, 1.05) * (1.0 + 0.30 * a.x * bare + 0.28 * b.x + 0.24 * c.x + 0.2 * d.x + 0.5 * beds * bare);
    vec3 loose = CANDOR_SAND * mix(1.0, pow(clamp(tone / 0.75, 0.45, 2.6), 1.35), 1.0) * (1.0 + 0.10 * b.x + 0.14 * c.x + 0.16 * d.x);
    // The nearest slopes still show the tile's metre-wide ripples; steep talus has none.
    float gentle = sand * (1.0 - smoothstep(0.35, 0.58, length(n.xz) / max(n.y, 0.1)));
    if (gentle > 0.02)
    {
        vec3 large = gentle * clamp(0.62 + 1.6 * turnedBand(vPos.xz, vec2(0.45, -0.89), vec2(-31.0, 14.0), 0.0, 6.3).x, 0.0, 1.0) * windRipples(vPos.xz, dFdx(vPos.xz), dFdy(vPos.xz), 0.74, 0.016, 0.62, vec2(23.0, -9.0));
        normal = normalize(normal - vec3(large.x, 0.0, large.y));
        loose *= 1.0 + 0.07 * large.z;
    }
    float up = 0.5 + 0.5 * normal.y, facing = max(dot(normal, toSun), 0.0);
    return mix(rock, loose, sand) * (CANDOR_FILL * CANDOR_SKYLIGHT * up + CANDOR_ROCK * 0.35 * (1.0 - up) + 1.1 * facing);
}

vec3 siteSurface(vec3 n, vec3 toSun, float visibility, float sky)
{
    if (vColor.g < 0.0) return hillSurface(n, toSun, sky);
    vec2 p = vPos.xz;
    vec3 wideDx = dFdx(vPos), wideDy = dFdy(vPos);
    float footprint = max(length(wideDx.xz), length(wideDy.xz));
    float meters = 1.0 / gl_FragCoord.w;
    bool isStone = vColor.b > 1.0;
    float light = isStone ? stoneSunlight(toSun) : visibility;
    float lift = 0.0;
#ifdef NEAR_SHADOW
    vec2 nearLight = nearSun(light, wideDx, wideDy);
    light = nearLight.x;
    lift = nearLift(nearLight, toSun);
#endif

    if (isStone)
    {
        float foot3 = max(length(wideDx), length(wideDy));
        float seed = vColor.r, high = vColor.g; // seed: the boulder's brightness in the photos, or a drawn one
        vec3 at = vPos + 40.0 * seed;
        vec4 broad = roughness(at, 0.23, foot3), rough = roughness(at, 0.052, foot3), fine = roughness(at, 0.012, foot3);
        vec3 bump = 0.034 * broad.yzw + 0.0100 * rough.yzw + 0.0026 * fine.yzw;
        // Light blocks fell from layered rock: thin beds across them.
        float layered = smoothstep(0.25, 0.6, seed);
        vec4 thick = roughness(vec3(at.x * 0.12, at.y + 0.10 * broad.x, at.z * 0.12), 0.040, foot3), thin = roughness(vec3(at.x * 0.10, at.y + 0.08 * broad.x + 3.0, at.z * 0.10), 0.013, foot3);
        float beds = layered * (thick.x + 0.7 * thin.x);
        bump += layered * vec3(0.12, 1.0, 0.12) * (0.0085 * thick.yzw + 0.0022 * thin.yzw);
        bump -= n * dot(bump, n);
        vec3 normal = normalize(n - bump);
        vec3 bare = mix(CANDOR_DARK, CANDOR_ROCK * 1.04, smoothstep(0.05, 0.75, seed)) * (1.0 + 0.30 * broad.x + 0.26 * rough.x + 0.24 * fine.x + 0.34 * beds);
        float settled = mix(0.45, 0.16, smoothstep(0.3, 0.7, seed)) * smoothstep(0.55, 0.95, normal.y + 0.5 * broad.x + 0.3 * rough.x);
        settled = max(settled, 0.5 * (1.0 - smoothstep(0.02, 0.20, high + 0.25 * rough.x)));
        vec3 material = mix(bare, mix(CANDOR_ROCK, CANDOR_SAND, 0.45), settled);
        float open = mix(0.45, 1.0, smoothstep(0.0, 0.45, high));
        float up = 0.5 + 0.5 * normal.y;
        vec3 bounced = CANDOR_ROCK * 0.6 * (1.0 - up) * 0.75 * (CANDOR_FILL + 1.1 * toSun.y);
        float facing = max(dot(normal, toSun), 0.0);
        facing = mix(facing, sqrt(facing) * 0.80, 0.45);
        return material * ((CANDOR_FILL * CANDOR_SKYLIGHT * up + lift) * open + bounced + 1.1 * light * facing);
    }

    float tone = vColor.r / 0.42;
    float sandShare = clamp(1.0 - vColor.b / 0.13, 0.0, 1.0);
    vec3 b13 = turnedBand(p, vec2(0.80, 0.60), vec2(17.3, -5.9), footprint, 9.0);
    vec3 b4 = turnedBand(p, vec2(0.96, 0.28), vec2(-8.7, 23.1), footprint, 2.7);
    vec3 b1 = turnedBand(p, vec2(0.28, 0.96), vec2(3.1, -41.7), footprint, 0.83);
    vec3 b05 = turnedBand(p, vec2(0.92, 0.39), vec2(7.7, 2.9), footprint, 0.31);
    vec3 b02 = turnedBand(p, vec2(0.45, 0.89), vec2(-3.3, 9.1), footprint, 0.12);
    vec3 b006 = turnedBand(p, vec2(-0.71, 0.70), vec2(5.9, 1.7), footprint, 0.043);
    vec3 b002 = turnedBand(p, vec2(0.17, 0.98), vec2(2.3, -6.1), footprint, 0.016);
    vec3 b0007 = turnedBand(p, vec2(0.77, 0.64), vec2(9.4, 4.6), footprint, 0.006);

    // Rock: the floor is broken in plates, some split again, with sand in the joints, as Curiosity photographed on other
    // light layered floors. Joints are tight in places and wide in others; they fade before they get thinner than a pixel.
    vec2 bend = p + 0.24 * vec2(b1.x, -b1.x) + 0.10 * vec2(b05.x, b02.x) + 0.018 * vec2(b006.x, -b02.x);
    Plate slab = plateAt(bend, vec2(0.78, 0.63), 0.50, 1.55, ivec2(0)), chip = plateAt(bend, vec2(0.31, -0.95), 0.20, 1.3, ivec2(91, 7));
    float seenSlab = 1.0 - smoothstep(0.05, 0.30, footprint), seenChip = 1.0 - smoothstep(0.015, 0.09, footprint);
    float broken = smoothstep(-0.30, 0.26, turnedBand(p, vec2(0.71, -0.70), vec2(53.1, 8.8), 0.0, 5.3).x + 0.45 * b1.x + 0.25 * b4.x);
    float split = seenChip * smoothstep(0.34, 0.54, slab.tone + 0.25 * b1.x) * broken;
    // No joint runs the same all along: it closes, gapes where a piece is gone, and closes again.
    float opens = smoothstep(-0.26, 0.20, turnedBand(p, vec2(0.45, 0.89), vec2(19.3, -27.7), 0.0, 0.95).x + 0.55 * b05.x);
    float gapSlab = mix(0.0008, 0.024, broken * broken) * mix(0.15, 1.35, opens * opens) * (0.5 + chip.tone), gapChip = 0.0075 * split * opens;
    float wide = 0.6 * footprint;
    float crackSlab = seenSlab * mix(0.30, 1.0, opens) * (1.0 - smoothstep(gapSlab, gapSlab + 0.006 + wide, slab.edge)) * min(1.0, (gapSlab + 0.004) * 2.2 / max(footprint, 0.001));
    float crackChip = split * (1.0 - smoothstep(gapChip, gapChip + 0.005 + wide, chip.edge)) * min(1.0, 0.022 / max(footprint, 0.001));
    // Edges are worn round: they lean outwards over a few centimetres.
    float roundSlab = seenSlab * (0.35 + 0.65 * broken) * mix(0.35, 1.0, opens) * (1.0 - smoothstep(gapSlab, gapSlab + 0.050, slab.edge)), roundChip = split * (1.0 - smoothstep(gapChip, gapChip + 0.022, chip.edge));
    // Where the photo is darker than its surroundings, sand has settled between the plates.
    float low = sandShare - 0.34 + 0.50 * b1.x + 0.52 * b05.x + 0.34 * b02.x + 0.16 * b006.x - 0.12 * seenSlab * (slab.tone - 0.5);
    float settled = smoothstep(0.0, 0.22, low);
    float dune = smoothstep(0.80, 0.97, sandShare);
    float sand = max(dune, settled * 0.86);
    float joint = max(crackSlab, crackChip);
    sand = max(sand, joint * 0.92);
    float bare = 1.0 - sand;

    vec3 rock = CANDOR_ROCK * mix(1.0, tone, 1.05) * (1.0 + 0.10 * b13.x + 0.10 * b4.x + 0.10 * b1.x + 0.10 * b05.x + 0.14 * b02.x + 0.16 * b006.x + 0.16 * b002.x + 0.16 * b0007.x);
    rock *= 1.0 + seenSlab * 0.26 * (slab.tone - 0.5) + split * 0.18 * (chip.tone - 0.5);
    // Beds crop out as ribs, more in some places than in others, with grit in their lee.
    vec2 rib = p + 0.30 * vec2(b1.x, b4.x);
    vec3 r1 = ribs(rib, vec2(0.62, 0.785), vec2(3.7, 12.1), footprint, 0.34), r2 = ribs(rib, vec2(0.68, 0.733), vec2(-7.3, 4.4), footprint, 0.11), r3 = ribs(rib, vec2(0.55, 0.835), vec2(1.9, -8.6), footprint, 0.036);
    float ribbed = smoothstep(-0.22, 0.25, b4.x + 0.5 * b1.x);
    rock *= 1.0 + ribbed * (0.10 * r1.x + 0.14 * r2.x + 0.18 * r3.x);
    vec2 slope = bare * ribbed * (0.022 * r1.yz + 0.012 * r2.yz + 0.0055 * r3.yz) + bare * (0.060 * b1.yz + 0.034 * b05.yz + 0.021 * b02.yz + 0.0078 * b006.yz + 0.0024 * b002.yz + 0.0009 * b0007.yz + seenSlab * (0.10 + 0.12 * broken) * slab.tilt + split * 0.14 * chip.tilt) - (1.0 - settled) * (1.0 - dune) * (0.62 * roundSlab * slab.outward + 0.45 * roundChip * chip.outward);

    // Sand: small ripples on larger, lower ones; both only on real dunes and wide enough pockets.
    vec2 dx = wideDx.xz, dy = wideDy.xz;
    float rippled = (1.0 - joint) * max(dune, 0.6 * smoothstep(0.10, 0.45, low));
    // Ripples come and go in patches, die out on steep faces and against stones, and small ones ride on the backs of large ones.
    float open0 = clamp(vColor.g / 0.22, 0.0, 1.0);
    rippled *= smoothstep(0.50, 0.95, open0) * (1.0 - smoothstep(0.38, 0.60, length(n.xz) / max(n.y, 0.1)));
    float patchy = clamp(0.55 + 1.5 * b13.x + 1.3 * b4.x, 0.0, 1.0), patchyLarge = clamp(0.62 + 1.6 * turnedBand(p, vec2(0.45, -0.89), vec2(-31.0, 14.0), 0.0, 6.3).x - 0.7 * b13.x, 0.0, 1.0);
    vec3 large = patchyLarge * windRipples(p, dx, dy, 0.74, 0.016, 0.62, vec2(23.0, -9.0));
    vec3 small = mix(0.25, 1.0, patchy) * (0.75 + 0.25 * large.z) * windRipples(p + 0.03 * large.xy, dx, dy, 0.092, 0.0030, 0.50, vec2(5.0, 13.0));
    vec3 grains = CANDOR_SAND * mix(1.0, clamp(tone / 0.75, 0.6, 1.7), 0.70) * (1.0 + 0.10 * b4.x + 0.10 * b1.x + 0.08 * b02.x + 0.14 * b002.x + 0.24 * b0007.x);
    grains *= 1.0 + rippled * (0.05 * small.z + 0.07 * large.z);
    slope += sand * (rippled * (small.xy + large.xy) + 0.0010 * b002.yz + 0.0007 * b0007.yz);
    vec3 soil = mix(rock, grains, sand);

    // Chips and pebbles under the meshes' 3.5 cm: only painted, each with its own light.
    Stones stones = Stones(0.0, 0.5, vec2(0.0), 1.0);
    float litter = clamp(0.30 + 0.9 * b1.x + 0.5 * b05.x, 0.0, 1.0) * (1.0 - 0.85 * smoothstep(0.4, 0.9, sandShare));
    addStones(stones, p, footprint, 0.022, 0.70 * litter, ivec2(911, 377), toSun);
    addStones(stones, p, footprint, 0.055, 0.60 * litter, ivec2(-523, 145), toSun);
    addStones(stones, p, footprint, 0.120, 0.38 * litter, ivec2(277, -689), toSun);
    vec3 pebble = mix(mix(CANDOR_ROCK * 0.62, CANDOR_DARK * 1.3, dune), CANDOR_ROCK, smoothstep(0.15, 0.55, stones.tone)) * (0.80 + 0.35 * stones.tone);
    soil = mix(soil, pebble, stones.cover);
    slope = mix(slope, stones.slope + 0.5 * slope, stones.cover);
    light *= mix(stones.lit, 1.0, stones.cover);

    vec3 normal = normalize(n - vec3(slope.x, 0.0, slope.y));
    float open = clamp(vColor.g / 0.22, 0.0, 1.0) * (1.0 - 0.45 * joint * (1.0 - dune) * (1.0 - 0.6 * settled));
    return soil * (CANDOR_FILL * CANDOR_SKYLIGHT * sky * open + lift + mix(0.75, 1.1, open) * light * max(dot(normal, toSun), 0.0));
}
