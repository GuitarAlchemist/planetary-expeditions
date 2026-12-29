// BRIQUE-SITE S5, the ground put together: S2 gives colour, S3 grain, the sun and the shadow map come from the engine,
// S4 (the engine's own air) is applied after it. Takes the place of localSurface() at @SOIL_BLEND@. It changes the
// light only: mesh, depth, shadow map and what wheels and feet touch stay as they are.
//   SITE_GAIN  exposure, chosen.
//   SITE_STEP  0 to 5, how many bricks are laid; all of them unless a board asks for fewer.
#ifndef SITE_STEP
#define SITE_STEP 5
#endif
// A stone standing on the ground: its own mesh, its own colour, carried by the vertex. The ground's vertices all have
// one colour, as in the engine (PebbleLayout.GroundColor), so nothing else is needed to tell them apart.
bool isStone(vec3 c) { return abs(c.r - 0.42) + abs(c.g - 0.22) + abs(c.b - 0.13) > 0.004; }

// Towards the eye. The engine keeps no place for it here: the rows of its matrix give the ray of each pixel.
vec3 siteView()
{
    mat4 rows = transpose(pc.ViewProjection);
    vec2 ndc = gl_FragCoord.xy / pc.Viewport * 2.0 - 1.0;
    return -normalize(rows[3].xyz + ndc.x * rows[0].xyz / dot(rows[0].xyz, rows[0].xyz) + ndc.y * rows[1].xyz / dot(rows[1].xyz, rows[1].xyz));
}

// The bare face of a stone, the same on all its sides. SITE_STONE_GRAIN 0: the older way, which laid one flat pattern over
// the top and another over the sides, stretched where a side turns away. Here three patterns, one for each way a face can
// look, are blended by how much it looks that way. The frame is turned to the wind that wore the stones.
//   SITE_STONE_FLUTES    1: shallow grooves along that wind. 0: none.
//   SITE_FLUTES_TOWARDS  the way it blew, degrees from north by east: PUBLISHED at Jezero, 94 +- 7 (Herkenhoff et al. 2023).
// That these stones are pitted at every scale and hold redder soil in the hollows of their tops is PUBLISHED (Bell et al. 2022); each pit is INVENTED.
// tone: x light and dark, y pits, z how low, for the soil that settles there.
struct RockFace { vec3 normal; vec3 tone; };
RockFace rockFace(vec3 at, vec3 n, float footprint)
{
    vec2 along = vec2(sin(radians(SITE_FLUTES_TOWARDS)), -cos(radians(SITE_FLUTES_TOWARDS))), across = vec2(-along.y, along.x);
    vec3 q = vec3(dot(at.xz, along), at.y, dot(at.xz, across)), m = vec3(dot(n.xz, along), n.y, dot(n.xz, across));
    vec3 share = pow(abs(m), vec3(4.0)); share = max(share / (share.x + share.y + share.z) - 0.06, 0.0); share /= share.x + share.y + share.z;
    vec3 tilt = vec3(0.0), tone = vec3(0.0);
    for (int side = 0; side < 3; side++)
    {
        float part = share[side];
        if (part <= 0.0) continue;
        vec2 p = side == 0 ? q.zy : side == 1 ? q.xz : q.xy; // looks along the wind, up, across it
        vec3 a = turnedBand(p, vec2(0.80, 0.60), vec2(3.7, 9.2), footprint, 0.061), b = turnedBand(p, vec2(0.28, 0.96), vec2(-5.1, 1.4), footprint, 0.021);
        vec3 c = turnedBand(p, vec2(0.63, 0.78), vec2(8.3, -2.6), footprint, 0.0072), d = turnedBand(p, vec2(-0.41, 0.91), vec2(1.7, 6.9), footprint, 0.0024);
        float wide = smoothstep(0.17, 0.46, b.x), small = smoothstep(0.12, 0.42, c.x); // pits, two sizes
        vec2 slope = 0.0098 * a.yz + 0.0052 * b.yz + 0.0023 * c.yz + 0.00075 * d.yz - 0.0100 * wide * b.yz - 0.0042 * small * c.yz;
        if (SITE_STONE_FLUTES > 0.0 && side > 0)
        {
            vec3 f = turnedBand(p * vec2(0.17, 1.0), vec2(1.0, 0.0), vec2(6.1, 3.3), footprint, 0.026);
            slope += SITE_STONE_FLUTES * 0.0042 * f.yz * vec2(0.17, 1.0);
            tone.x += part * SITE_STONE_FLUTES * 0.10 * f.x;
        }
        tilt += part * (side == 0 ? vec3(0.0, slope.y, slope.x) : side == 1 ? vec3(slope.x, 0.0, slope.y) : vec3(slope, 0.0));
        tone += part * vec3(0.36 * a.x + 0.34 * b.x + 0.26 * c.x + 0.20 * d.x, max(0.8 * wide, small), -a.x - 0.7 * b.x);
    }
    tilt -= m * dot(tilt, m);
    vec3 turned = normalize(m - SITE_STONE_GRAIN * tilt);
    return RockFace(vec3(turned.x * along.x + turned.z * across.x, turned.y, turned.x * along.y + turned.z * across.y), tone);
}

// The soil around a stone, as the ground draws it over a couple of metres: what a stone's sides look on.
vec3 soilAround(vec2 p)
{
    if (SITE_BOUNCE <= 0.0) return mix(SITE_SAND, SITE_ROCK, 0.3);
    SiteRead s; vec4 read = textureLod(siteTone, SITE_AT(p / (2.0 * SITE_HALF) + 0.5), 3.0);
    s.inside = 1.0; s.hollow = 0.0; s.tone = read.r; s.rock = read.g;
    vec3 c = mix(sandColor(s), rockColor(s), s.rock);
    return mix(c, hueOf(dot(c, vec3(0.2126, 0.7152, 0.0722)), 0.6 + 0.45 * dustOf(s.tone)), SITE_TINT);
}

// The face of a stone, mesh or not: rough, dusty on its flat top.
vec3 stoneFace(vec3 at, vec3 n, vec3 own, float footprint, vec3 toSun, vec3 view, float visibility, float sky, float coat)
{
    if (SITE_STONE_GRAIN > 0.0)
    {
        RockFace face = rockFace(at, n, footprint);
        // Some stones carry more dust than others, and it stays in the hollows of their tops.
        float laden = 0.80 + 0.9 * turnedBand(at.xz, vec2(0.60, 0.80), vec2(2.9, 6.3), 0.0, 0.83).x;
        float settled = clamp(coat * laden * smoothstep(0.55, 0.95, n.y + 0.22 * face.tone.z) * (0.55 + 0.9 * face.tone.z + 0.5 * face.tone.y), 0.0, 0.85) * step(0.001, SITE_DUST);
        vec3 bare = own * (1.0 + SITE_STONE_GRAIN * face.tone.x) * (1.0 - 0.10 * SITE_STONE_GRAIN * face.tone.y);
        vec3 whole = mix(bare, mix(SITE_SAND * 1.15, SITE_DUSTY, SITE_TINT) * (1.0 + 0.4 * face.tone.x), settled);
        vec3 worn = normalize(mix(face.normal, n, 0.45 * settled)); // the sky sees most of it too: in the shade a pit is a hollow, not a stain
        return siteLit(whole, normalize(mix(n, worn, 0.8)), worn, toSun, view, visibility, 1.0 - 0.30 * SITE_STONE_GRAIN * face.tone.y, soilAround(at.xz), 0.45 * (1.0 - settled), -9.0);
    }
    bool flatTop = abs(n.y) > 0.6;
    vec2 side = flatTop ? at.xz : vec2(at.x + at.z, at.y * 1.7);
    vec3 a = turnedBand(side, vec2(0.80, 0.60), vec2(3.7, 9.2), footprint, 0.045), b = turnedBand(side, vec2(0.28, 0.96), vec2(-5.1, 1.4), footprint, 0.013);
    float dust = 0.78 * coat * smoothstep(0.50, 0.92, n.y + 0.30 * a.x + 0.12 * b.x) * step(0.001, SITE_DUST); // fine soil stays on flat tops
    float fine = 0.0;
    if (SITE_FINE > 0.0)
    {
        vec3 c = turnedBand(side, vec2(0.63, 0.78), vec2(8.3, -2.6), footprint, 0.0047), d = turnedBand(side, vec2(-0.41, 0.91), vec2(1.7, 6.9), footprint, 0.0018);
        vec2 bump = (1.0 - 0.6 * dust) * (0.0080 * a.yz + 0.0036 * b.yz + 0.0015 * c.yz + 0.0005 * d.yz);
        vec3 tilt = flatTop ? vec3(bump.x, 0.0, bump.y) : vec3(bump.x, 1.7 * bump.y, bump.x);
        n = normalize(n - SITE_FINE * (tilt - n * dot(tilt, n))); // a rough face, invented: the mesh keeps its outline
        fine = SITE_FINE * (0.16 * c.x + 0.12 * d.x);
    }
    vec3 material = mix(own * (1.0 + 0.35 * a.x + 0.30 * b.x + fine), mix(SITE_SAND * 1.25, SITE_DUSTY, SITE_TINT) * (1.0 + 0.5 * fine), dust);
    return siteLit(material, n, n, toSun, view, visibility, 1.0, soilAround(at.xz), 1.0 - dust, -9.0);
}

// SITE_STONE_FADE: a stone near the size of a pixel flickers when the camera moves. It takes the light of the ground
// around it before that. The engine hands the stone's width in its red: 2 for each centimetre.
vec3 standingStone(vec3 n, vec3 toSun, float visibility, float sky)
{
    vec2 across = vec2(length(dFdx(vPos)), length(dFdy(vPos)));
    float footprint = max(across.x, across.y), width = 0.01 * floor(vColor.r * 0.5);
    vec3 own = vColor - vec3(200.0 * width, 0.0, 0.0);
    vec3 lit = SITE_GAIN * stoneFace(vPos, n, own, footprint, toSun, siteView(), visibility, sky, 1.0);
    float pixels = width / max(min(across.x, across.y), 1e-4);
    if (SITE_STONE_FADE <= 0.0 || pixels > 8.0) return lit;
    SiteRead s = readSite(vPos.xz);
    vec3 around = SITE_GAIN * mix(sandColor(s), rockColor(s), s.rock) * siteLight(vec3(0.0, 1.0, 0.0), vec3(0.0, 1.0, 0.0), toSun, mix(1.0, visibility, SITE_FOOT_SKY), 1.0, 1.0, vec3(0.0), -9.0); // in the shade, the ground a far stone melts into is in the shade too
    return mix(around, lit, smoothstep(2.5, 8.0, pixels));
}

// Seen at a low angle one pixel covers a long thin strip. turnedBand drops a grain as soon as the strip is longer than
// it, although it still shows across. Four taps along the strip, each filtered by the strip's width only: the far ground
// keeps its streaks instead of going smooth. SITE_SHARP_FAR 0: as before.
vec3 stripBand(vec2 p, vec2 turn, vec2 shift, vec2 dx, vec2 dy, float cell)
{
    float a = length(dx), b = length(dy), most = max(a, b), least = abs(dx.x * dy.y - dx.y * dy.x) / max(most, 1e-6);
    if (SITE_SHARP_FAR <= 0.0 || most < 0.35 * cell || most < 1.5 * least) return turnedBand(p, turn, shift, most, cell);
    vec2 along = a > b ? dx : dy;
    float width = max(least, 0.25 * most);
    return 0.25 * (turnedBand(p - 0.375 * along, turn, shift, width, cell) + turnedBand(p - 0.125 * along, turn, shift, width, cell)
                 + turnedBand(p + 0.125 * along, turn, shift, width, cell) + turnedBand(p + 0.375 * along, turn, shift, width, cell));
}

vec3 siteGround(vec3 n, vec3 toSun, float visibility, float sky)
{
    if (isStone(vColor)) return standingStone(n, toSun, visibility, sky);
    vec2 p = vPos.xz, dx = dFdx(p), dy = dFdy(p);
    SiteRead s = readSite(p);
    vec2 slope = SITE_STEP >= 1 ? largeRipples(p, s) : vec2(0.0);
    Slabs rock = SITE_STEP >= 2 ? brokenRock(p, dx, dy, s, toSun, Beds(vPos.y, -n.xz / max(n.y, 0.2))) : Slabs(s.rock, s.rock, 1.0, vec2(0.0), 1.0, 1.0);
    vec3 sand = sandColor(s), stone = rockColor(s) * rock.tone;
    // The photo already mixes slabs and the sand between them: brighten the slabs so the mean stays what was read.
    // One factor for the three colours, or thin edges would turn orange.
    const vec3 weigh = vec3(0.2126, 0.7152, 0.0722);
    float light = dot(sand, weigh), pale = dot(rockColor(s), weigh);
    float target = mix(light, pale, s.rock);
    float lift = clamp((target - light * (1.0 - rock.mean)) / max(pale * rock.mean, 1e-4), 0.6, 1.6);
    stone *= lift;
    // Where slabs are too few to carry it alone, the sand between them, full of crumbs too small to draw, takes the rest.
    sand *= clamp((target - lift * pale * rock.mean) / max(light * (1.0 - rock.mean), 1e-4), 0.8, 1.6);
    // SITE_SLAB_CONTRAST: slab against the soil right beside it, where dust has settled on both. 0: not used, as at
    // Gale, whose dark sand is blown in from the dunes. The mean read from the photo is kept exactly either way.
    if (SITE_SLAB_CONTRAST > 0.0)
    {
        float beside = target / (rock.mean * SITE_SLAB_CONTRAST + 1.0 - rock.mean);
        sand = sand / max(dot(sand, weigh), 1e-4) * beside;
        stone = rockColor(s) / pale * rock.tone * beside * SITE_SLAB_CONTRAST;
    }
    if (SITE_TINT > 0.0)
    {
        float print = max(length(dx), length(dy));
        float wide = stripBand(p, vec2(0.83, 0.56), vec2(3.3, 17.9), dx, dy, 5.3).x, hand = stripBand(p, vec2(-0.47, 0.88), vec2(9.7, -2.1), dx, dy, 0.62).x, fine = stripBand(p, vec2(0.21, 0.98), vec2(-7.3, 5.9), dx, dy, 0.11).x;
        float base = dustOf(s.tone);
        // Soil: fine and red, greyer where coarse grains gather. Slabs: each its own coat, thicker in patches.
        float soil = 0.78 - 0.30 * s.hollow + 0.5 * base + 1.1 * wide + 0.8 * hand + 0.5 * fine, coat = 0.28 + 0.4 * base + 0.7 * (rock.tone - 1.0) + 0.9 * hand + 0.6 * wide;
        vec3 grit = turnedBand(p, vec2(0.67, 0.74), vec2(5.7, 1.3), print, 0.034), dust = turnedBand(p, vec2(-0.89, 0.45), vec2(2.1, 8.9), print, 0.012);
        vec3 rough = stripBand(p, vec2(0.94, -0.34), vec2(-3.9, 6.1), dx, dy, 0.19);
        float pits = rock.solid * smoothstep(0.20, 0.38, turnedBand(p, vec2(0.43, 0.90), vec2(8.7, 2.9), print, 0.055).x);
        float crumbs = 1.0 - SITE_CLEAN_SAND * (1.0 - smoothstep(0.15, 0.60, s.rock)); // sand the wind moves is sorted: no crumbs in it, only its ripples
        slope += (1.0 - rock.solid) * crumbs * (0.0040 * grit.yz + 0.0018 * dust.yz) + rock.solid * (0.0065 * grit.yz + 0.0022 * dust.yz + 0.016 * rough.yz); // grains, crumbs and a worn, pitted rock, invented
        sand = mix(sand, hueOf(dot(sand, weigh) * (1.0 - 0.13 * s.hollow + 0.22 * wide * crumbs + 0.20 * hand * crumbs + 0.16 * fine * crumbs + 0.20 * grit.x * crumbs + 0.16 * dust.x * crumbs), soil), SITE_TINT);
        stone = mix(stone, hueOf(dot(stone, weigh) * (1.0 + 0.30 * hand + 0.30 * fine + 0.34 * grit.x + 0.22 * dust.x + 0.30 * rough.x) * (1.0 - 0.30 * pits), coat), SITE_TINT);
    }
    vec3 material = mix(sand, stone, rock.solid);
    // SITE_FINE: grains of 5, 2 and 1 mm, for a camera close to the ground or a zoom. Each goes before it is a pixel wide. INVENTED.
    float close = max(length(dx), length(dy));
    if (SITE_FINE > 0.0 && close < 0.0052)
    {
        vec3 g1 = turnedBand(p, vec2(0.81, 0.59), vec2(1.9, -7.3), close, 0.0052), g2 = turnedBand(p, vec2(-0.53, 0.85), vec2(-4.1, 2.7), close, 0.0021), g3 = turnedBand(p, vec2(0.17, 0.985), vec2(6.3, 3.1), close, 0.0009);
        float grain = smoothstep(0.14, 0.36, g1.x) * (1.0 - smoothstep(0.0021, 0.0050, close)); // coarser grains, standing out of the fine soil
        slope += SITE_FINE * mix(0.0015 * g1.yz + 0.0006 * g2.yz + 0.00026 * g3.yz, 0.0019 * g1.yz + 0.0008 * g2.yz + 0.00026 * g3.yz, rock.solid);
        material *= 1.0 + SITE_FINE * (0.16 * g1.x + 0.13 * g2.x + 0.10 * g3.x + 0.16 * grain * (g2.x + 0.15) * (1.0 - rock.solid));
    }
#ifdef SAND_RIPPLES
    if (SITE_STEP >= 3)
    {
    // Where sand gathers: dark in the photo, low in the relief. The two are read; that ripples follow them is a guess.
    float gathers = clamp(0.54 + 1.25 * (1.0 - s.tone) + 0.55 * s.hollow - 0.9 * s.rock + 0.35 * turnedBand(p, vec2(0.55, -0.83), vec2(1.7, 4.3), 0.0, 3.7).x, 0.0, 1.0);
    float sandy = mix((1.0 - rock.solid) * (1.0 - 0.75 * smoothstep(0.1, 0.5, s.rock)) * mix(smoothstep(0.02, 0.20, turnedBand(p, vec2(0.55, -0.83), vec2(1.7, 4.3), 0.0, 3.7).x), 1.0, SITE_SMALL_RIPPLES), (1.0 - rock.solid) * gathers, SITE_RIPPLE_REACH);
    vec4 small = sandRipples(p, dx, dy, sandy, toSun);
    material *= 1.0 + small.z;
    slope += small.xy;
    visibility *= small.w;
    }
#endif
    visibility *= rock.lit;
    if (SITE_STEP >= 4)
    {
        vec4 tail;
        vec2 stones = stoneShade(p, n, toSun, max(length(dx), length(dy)), tail);
        // Fine sand behind the stone covers slabs and crumbs alike.
        slope = mix(slope, 0.35 * slope, tail.w) + tail.xy * step(1e-5, tail.w); rock.slope *= 1.0 - tail.w;
        material = mix(material, hueOf(dot(sand, weigh) * 1.12, 0.75), 0.75 * tail.w);
        // Coarse grey grains gather at the foot of the larger stones: PUBLISHED (Bell et al. 2022), 1 to 2 mm. How far and how thick is INVENTED.
        float skirt = SITE_STONE_SKIRT * smoothstep(0.02, 0.30, 1.0 - stones.y) * clamp(0.75 + 1.1 * turnedBand(p, vec2(0.37, 0.93), vec2(5.5, 0.7), max(length(dx), length(dy)), 0.036).x, 0.0, 1.0);
        material = mix(material, mix(SITE_BARE, vec3(dot(SITE_BARE, weigh)), 0.30) * (0.92 + 0.5 * turnedBand(p, vec2(0.81, 0.59), vec2(1.9, -7.3), max(length(dx), length(dy)), 0.0032).x), 0.45 * skirt);
        visibility = min(visibility, stones.x);
        rock.open *= stones.y;
    }
    float large = dot(n.xz, toSun.xz) / max(length(toSun.xz), 1e-4);
    vec3 normal = normalize(n - n.y * vec3(slope.x + rock.slope.x, 0.0, slope.y + rock.slope.y));
    if (SITE_STEP >= 4 && SITE_PEBBLES > 0.0)
    {
        float sunHere = visibility;
        Pebbles few = pebbles(p, n, siteView(), toSun, s.rock, min(length(dx), length(dy)));
        visibility *= few.lit; rock.open *= few.open;
        vec3 soil = siteLit(material, SITE_SKY_LIGHT > 0.0 ? normal : n, normal, toSun, siteView(), visibility, rock.open, material, 0.0, large);
        if (few.cover <= 0.0) return SITE_GAIN * soil;
        vec3 lit = stoneFace(few.face, few.normal, rockColor(s) * (0.62 + 0.55 * few.tone), close, toSun, siteView(), sunHere, 0.5 + 0.5 * few.normal.y, 0.35); // dust as pale as the soil around made a small stone look like a hollow
        return SITE_GAIN * mix(soil, lit, few.cover);
    }
    return SITE_GAIN * siteLit(material, SITE_SKY_LIGHT > 0.0 ? normal : n, normal, toSun, siteView(), visibility, rock.open, material, 0.0, large);
}
