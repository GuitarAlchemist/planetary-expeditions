layout(set=1,binding=0) uniform sampler2DArray groundAlbedo;
layout(set=1,binding=1) uniform sampler2DArray groundSurface;
#ifdef SCOPE_REGOLITH
#include "scope-regolith.glsl"
#endif
#ifdef DIRECTIONAL_SOIL
#include "soil-footprint-filter.glsl"
#endif

// Look development for the ground around the landing site. Everything here is procedural and invented: it is not a
// NASA measurement of soil, stones or colour. It is anchored in world metres and changes shading only: the HiRISE
// mesh, the depth and the shadow map stay as they are.

// Value noise in -0.5..0.5 (x) with its slope per metre (yz). A band leaves before its cells get smaller than a pixel.
vec3 slopedBand(vec2 p, float footprint, float cell)
{
    float keep = 1.0 - smoothstep(0.35, 1.0, footprint / cell);
    if (keep <= 0.0) return vec3(0.0);
    vec2 grid = p / cell;
    ivec2 i = ivec2(floor(grid));
    vec2 f = fract(grid);
    vec2 t = f * f * (3.0 - 2.0 * f);
    vec2 dt = 6.0 * f * (1.0 - f) / cell;
    float a = mineralTone(i), b = mineralTone(i + ivec2(1, 0));
    float c = mineralTone(i + ivec2(0, 1)), d = mineralTone(i + ivec2(1, 1));
    float value = mix(mix(a, b, t.x), mix(c, d, t.x), t.y) - 0.5;
    vec2 slope = dt * vec2(mix(b - a, d - c, t.y), mix(c - a, d - b, t.x));
    return keep * vec3(value, slope);
}

// Turns the lattice of one band, so no two bands line up with each other, the tile or the axes.
vec3 turnedBand(vec2 p, vec2 turn, vec2 shift, float footprint, float cell)
{
    vec3 band = slopedBand(vec2(turn.x * p.x - turn.y * p.y, turn.y * p.x + turn.x * p.y) + shift, footprint, cell);
    return vec3(band.x, turn.x * band.y + turn.y * band.z, turn.x * band.z - turn.y * band.y);
}

struct Stones
{
    float cover;  // how much of the pixel is stone
    float tone;   // that stone's own brightness
    vec2 slope;   // the stone's facets
    float lit;    // 1 in the sun, less in the short shadow a stone lays on the ground
};

#ifdef RELIEF_PEBBLES // set, with its RELIEF_ constants, by PebbleLayout.cs, which makes the same draw for the mesh
float reliefDensity(vec2 p)
{
    float mask = 0.45 * turnedBand(p, vec2(0.80, 0.60), vec2(17.3, -5.9), 0.0, 13.0).x
               + 0.70 * turnedBand(p, vec2(0.96, 0.28), vec2(-8.7, 23.1), 0.0, 4.3).x
               + 0.45 * turnedBand(p, vec2(0.60, -0.80), vec2(31.9, 11.3), 0.0, 1.45).x
               + 0.30 * turnedBand(p, vec2(0.28, 0.96), vec2(3.1, -41.7), 0.0, 0.47).x;
    return mix(RELIEF_FEWEST, RELIEF_MOST, smoothstep(-0.12, 0.42, mask))
           * (1.0 - smoothstep(RELIEF_CORE, RELIEF_REACH, distance(p, RELIEF_CENTER)));
}

// Whether this cell's pebble is a mesh. The cheap test first: most draws are too high anywhere.
bool isRelief(ivec2 cell, float draw)
{
    return draw < RELIEF_MOST && draw < reliefDensity((vec2(cell) + 0.5) * RELIEF_CELL);
}

// Painted pebbles of the size the meshes replace: none where a mesh is, none in the core, all of them past the reach.
bool staysPainted(ivec2 cell, ivec2 id)
{
    float away = distance((vec2(cell) + 0.5) * RELIEF_CELL, RELIEF_CENTER);
    return mineralTone(id + ivec2(3, 97)) < smoothstep(RELIEF_CORE, RELIEF_REACH, away) && !isRelief(cell, mineralTone(id));
}

// Sun on a pebble, read a little way towards the sun: in 6 cm texels a pebble would otherwise shade itself all over.
float reliefSunlight(vec3 toSun)
{
    vec4 p = vec4(vPos + 0.25 * toSun, 1.0);
    vec3 at = vec3(vec2(dot(pc.LightX, p), dot(pc.LightY, p)) * 0.5 + 0.5, min(dot(pc.LightDepth, p), 1.0));
    return texture(shadowMap, at);
}

// What the pebble meshes do to the ground beside them. The shadow map has 6 cm texels, too coarse for them.
// x: how much sun is left. y: how much sky is left, less right against the stone. z: 0 where the stone stands, to
// keep painted pebbles from showing at its foot.
vec3 reliefContact(vec2 p, float footprint, vec3 toSun)
{
    vec3 left = vec3(1.0);
    float keep = 1.0 - smoothstep(0.05, 0.16, footprint / RELIEF_CELL);
    if (keep <= 0.0) return left;
    vec2 away = -toSun.xz / max(length(toSun.xz), 1e-4);
    float reach = min(length(toSun.xz) / max(toSun.y, 0.05), 3.0);
    ivec2 home = ivec2(floor(p / RELIEF_CELL));
    for (int y = -1; y <= 1; y++)
        for (int x = -1; x <= 1; x++)
        {
            ivec2 cell = home + ivec2(x, y);
            ivec2 id = cell + RELIEF_SEED;
            float draw = mineralTone(id);
            if (draw >= RELIEF_MOST) continue;
            float size = mineralTone(id + ivec2(71, 13));
            float radius = RELIEF_CELL * mix(0.08, 0.23, size * size);
            vec2 jitter = vec2(mineralTone(id + ivec2(19, 47)), mineralTone(id + ivec2(53, 29)));
            vec2 q = p - (vec2(cell) + 0.25 + 0.5 * jitter) * RELIEF_CELL;
            float tall = mix(0.5, 1.0, jitter.x);
#ifdef RELIEF_BLOCKS // the same draw as PebbleLayout.cs
            if (tall >= BLOCK_LOWEST && mineralTone(id + ivec2(131, 211)) < BLOCK_SHARE)
                tall = mix(BLOCK_LOW, BLOCK_HIGH, mineralTone(id + ivec2(137, 223)));
#endif
            float span = radius * (0.6 + tall * reach);
            if (dot(q, q) > (radius + span) * (radius + span)) continue;
            if (!isRelief(cell, draw)) continue;

            float along = dot(q, away);
            float across = abs(dot(q, vec2(-away.y, away.x)));
            float narrowing = radius * mix(0.95, 0.45, clamp(along / span, 0.0, 1.0));
            float shade = smoothstep(-0.3 * radius, 0.2 * radius, along) * (1.0 - smoothstep(0.65 * span, span, along))
                        * (1.0 - smoothstep(0.75, 1.10, across / narrowing));
            left.x = min(left.x, 1.0 - 0.9 * keep * shade);
            left.y = min(left.y, 1.0 - 0.35 * keep * (1.0 - smoothstep(0.7, 1.6, length(q) / radius)));
            left.z = min(left.z, smoothstep(1.1, 1.7, length(q) / radius));
        }
    return left;
}
#endif

// Scattered angular stones: at most one per cell, a five-sided outline with a flat top. Many cells stay empty.
void addStones(inout Stones s, vec2 p, float footprint, float cell, float density, ivec2 seed, vec3 toSun)
{
    float keep = 1.0 - smoothstep(0.05, 0.16, footprint / cell);
    if (keep <= 0.0) return;
    vec2 away = -toSun.xz / max(length(toSun.xz), 1e-4);
    float reach = min(length(toSun.xz) / max(toSun.y, 0.05), 3.0); // shadow length for a height of one
    ivec2 home = ivec2(floor(p / cell));
    for (int y = -1; y <= 1; y++)
        for (int x = -1; x <= 1; x++)
        {
            ivec2 id = home + ivec2(x, y) + seed;
#ifdef RELIEF_PEBBLES
            if (seed == RELIEF_SEED && !staysPainted(home + ivec2(x, y), id)) continue;
#endif
            if (mineralTone(id) >= density) continue;
            float size = mineralTone(id + ivec2(71, 13));
            float radius = cell * mix(0.08, 0.23, size * size); // many small ones, few large ones
            vec2 jitter = vec2(mineralTone(id + ivec2(19, 47)), mineralTone(id + ivec2(53, 29)));
            vec2 q = p - (vec2(home + ivec2(x, y)) + 0.25 + 0.5 * jitter) * cell;
            float height = radius * mix(0.35, 0.75, jitter.x);
            if (dot(q, q) > (2.0 * radius + height * reach) * (2.0 * radius + height * reach)) continue;

            float turn = 6.2832 * mineralTone(id + ivec2(5, 83));
#ifdef GRAVEL_PROTOTYPE // PROTOTYPE MARS-MC-01: the constants and the same draws are in GravelPrototype.cs
            int sides = GRAVEL_FEWEST + int(mineralTone(id + ivec2(211, 17)) * float(GRAVEL_MOST - GRAVEL_FEWEST + 1) * 0.9999);
            float axis = 6.2832 * mineralTone(id + ivec2(227, 59));
            vec2 lie = vec2(cos(axis), sin(axis));
            vec2 over = vec2(-lie.y, lie.x);
            float thin = sqrt(1.0 + GRAVEL_STRETCH * mineralTone(id + ivec2(223, 41)));
            vec2 slant = GRAVEL_TILT * (2.0 * vec2(mineralTone(id + ivec2(229, 67)), mineralTone(id + ivec2(233, 71))) - 1.0);
            vec2 even = vec2(dot(q, lie) / thin, dot(q, over) * thin) / (radius * GRAVEL_SIZE[sides]);
#endif
            float edge = -1.0;
            vec2 facet = vec2(0.0);
#ifdef GRAVEL_PROTOTYPE
            for (int k = 0; k < sides; k++)
            {
                float angle = turn + 6.2832 / float(sides) * (float(k) + GRAVEL_JITTER * (mineralTone(id + ivec2(151 + k, 23)) - 0.5));
                vec2 side = vec2(cos(angle), sin(angle));
                float d = dot(even, side) / (1.0 + GRAVEL_SPREAD * (2.0 * mineralTone(id + ivec2(101 + k, 7)) - 1.0));
                if (d > edge) { edge = d; facet = side; }
            }
            facet = normalize(lie * facet.x / thin + over * facet.y * thin);
#else
            for (int k = 0; k < 5; k++)
            {
                float angle = turn + 1.2566 * float(k);
                vec2 side = vec2(cos(angle), sin(angle));
                float d = dot(q, side) / (radius * (0.68 + 0.50 * mineralTone(id + ivec2(101 + k, 7))));
                if (d > edge) { edge = d; facet = side; }
            }
#endif
            float soft = clamp(footprint / radius, 0.04, 0.6);
            float inside = keep * (1.0 - smoothstep(1.0 - soft, 1.0 + soft, edge));

            float along = dot(q, away);
            float across = abs(dot(q, vec2(-away.y, away.x)));
            float span = height * reach + 0.5 * radius;
            float shade = step(0.0, along) * (1.0 - smoothstep(0.55 * span, span, along))
                        * (1.0 - smoothstep(0.55, 1.0, across / (radius * 0.85)));
            s.lit = min(s.lit, 1.0 - 0.85 * keep * shade);
            if (inside > s.cover)
            {
                s.cover = inside;
                s.tone = mineralTone(id + ivec2(31, 61));
#ifdef GRAVEL_PROTOTYPE
                s.slope = slant - facet * 0.55 * smoothstep(GRAVEL_FLAT, 1.0, edge);
#else
                s.slope = -facet * 0.55 * smoothstep(0.45, 1.0, edge);
#endif
            }
        }
}

#ifdef ROCK_LOOK // PROTOTYPE MARS-ROCKLOOK-01: the colours are in RockLook.cs. All of it is anchored in world metres.
float rockTone(ivec3 cell)
{
    return mineralTone(cell.xy + cell.z * ivec2(1597, -2741));
}

// Value noise in -0.5..0.5 (x) and its slope per cell (yzw), in three dimensions so that steep faces get no streaks.
vec4 rockGrain(vec3 p, float footprint, float cell)
{
    float keep = 1.0 - smoothstep(0.35, 1.0, footprint / cell);
    if (keep <= 0.0) return vec4(0.0);
    vec3 grid = p / cell;
    ivec3 i = ivec3(floor(grid));
    vec3 f = fract(grid);
    vec3 t = f * f * (3.0 - 2.0 * f);
    vec3 dt = 6.0 * f * (1.0 - f);
    vec4 low = vec4(rockTone(i), rockTone(i + ivec3(1, 0, 0)), rockTone(i + ivec3(0, 1, 0)), rockTone(i + ivec3(1, 1, 0)));
    vec4 high = vec4(rockTone(i + ivec3(0, 0, 1)), rockTone(i + ivec3(1, 0, 1)), rockTone(i + ivec3(0, 1, 1)), rockTone(i + ivec3(1, 1, 1)));
    vec4 level = mix(low, high, t.z);
    vec4 rise = high - low;
    vec2 row = mix(level.xz, level.yw, t.x);
    vec2 riseRow = mix(rise.xz, rise.yw, t.x);
    vec3 slope = dt * vec3(mix(level.y - level.x, level.w - level.z, t.y), row.y - row.x, mix(riseRow.x, riseRow.y, t.y));
    return keep * vec4(mix(row.x, row.y, t.y) - 0.5, slope);
}

// Broken faces of one size: the stone falls into angular pieces, each with its own tilt (xyz).
// w: 0 along the crack between two pieces, 1 inside a piece.
vec4 rockBreaks(vec3 p, float footprint, float cell, ivec3 seed)
{
    float keep = 1.0 - smoothstep(0.15, 0.50, footprint / cell);
    if (keep <= 0.0) return vec4(0.0, 0.0, 0.0, 1.0);
    vec3 grid = p / cell;
    ivec3 home = ivec3(floor(grid));
    vec3 within = fract(grid);
    float nearest = 9.0, second = 9.0;
    ivec3 piece = home;
    for (int z = -1; z <= 1; z++)
        for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
            {
                ivec3 id = home + ivec3(x, y, z) + seed;
                vec3 at = vec3(x, y, z) + vec3(rockTone(id), rockTone(id + ivec3(37, 11, 0)), rockTone(id + ivec3(5, 59, 0))) - within;
                float d = dot(at, at);
                if (d < nearest) { second = nearest; nearest = d; piece = id; }
                else if (d < second) second = d;
            }
    vec3 tilt = 2.0 * vec3(rockTone(piece + ivec3(71, 3, 0)), rockTone(piece + ivec3(13, 83, 0)), rockTone(piece + ivec3(97, 29, 0))) - 1.0;
    float inside = smoothstep(0.0, max(0.10, 1.5 * footprint / cell), sqrt(second) - sqrt(nearest));
    return vec4(keep * tilt, mix(1.0, inside, keep));
}

// The stone's colour (rgb) before light, and how much its cracks and hollows close it to the light (a). Turns worn.
vec4 rockLook(inout vec3 worn, vec3 n, float footprint)
{
    // Relief for the light: rough at three sizes, then broken faces at two. Beds lie flat, so all of it is wider than high.
    vec3 p = vPos * vec3(1.0, 1.6, 1.0);
    vec4 coarse = rockGrain(p + 3.1, footprint, 0.0170);
    vec4 middle = rockGrain(p.zxy + 7.7, footprint, 0.0071);
    vec4 fine = rockGrain(p.yzx - 5.3, footprint, 0.0031);
    vec3 rough = 0.34 * coarse.yzw + 0.27 * middle.zwy + 0.24 * fine.wyz;
    vec3 bent = p + 0.010 * vec3(coarse.x, middle.x, coarse.y);
    vec4 large = rockBreaks(bent, footprint, 0.036, ivec3(211, 17, 5));
    vec4 small = rockBreaks(bent, footprint, 0.0130, ivec3(-83, 401, 9));
    rough -= 0.44 * large.w * large.xyz + 0.24 * small.w * small.xyz; // flat inside a piece, bevelled at its edge
    worn = normalize(worn - (rough - dot(rough, n) * n));

    // Every stone of the mesh has one tone in its vertex colour: it says how bright the stone is and which rock it is.
    const vec3 luminance = vec3(0.2126, 0.7152, 0.0722);
    float tone = clamp((dot(vColor, luminance) / dot(GROUND_COLOR, luminance) - 0.62) / 0.55, 0.0, 1.0);
    float kind = abs(2.0 * fract(7.3 * tone) - 1.0);      // 0 brown, then grey, 1 beige
    float coat = abs(2.0 * fract(11.9 * tone + 0.3) - 1.0); // how dusty this stone is
    float patches = rockGrain(vPos, footprint, 0.031).x;
    kind = clamp(kind + 0.25 * patches, 0.0, 1.0);
    vec3 color = mix(mix(ROCK_BROWN, ROCK_GREY, smoothstep(0.20, 0.60, kind)), ROCK_BEIGE, smoothstep(0.70, 1.0, kind));
    float greyness = 0.15 + 0.30 * smoothstep(0.15, 0.45, kind) * (1.0 - smoothstep(0.60, 0.90, kind));
    color = mix(color, vec3(dot(color, luminance)), greyness);
    float hollow = clamp(0.5 - 0.5 * coarse.x - 0.8 * middle.x - 1.0 * fine.x, 0.0, 1.0); // 1 at the bottom
    color *= mix(0.56, 1.0, tone) * (1.0 + 0.12 * patches + 0.55 * fine.x);
    color *= pc.RockToneGain; // the scene file's gain: before the dust, which is the ground's and keeps its tone

    // The ground's dust: a thin film all over, more in the hollows and on what faces up.
    float dusty = 0.10 + 0.24 * coat + 0.14 * hollow + 0.26 * smoothstep(0.60, 0.95, n.y) * smoothstep(-0.20, 0.25, patches);
    color = mix(color, 1.10 * GROUND_COLOR, dusty);

    // Cracks open here and there only: drawn around every piece they would look like dried mud.
    float open = smoothstep(0.05, 0.20, rockGrain(vPos + 9.1, footprint, 0.023).x);
    return vec4(color, (1.0 - 0.40 * open * (1.0 - large.w)) * mix(1.0, 0.76, hollow * hollow));
}
#endif

#ifdef GEOLOGY_POCKET_MATERIAL
// CPU disjoint-mesh witness reserves the world annulus for new macro-stones.
// Preserve the caller's optical or depth fade exactly outside it.
float geologyPocketFade(float radius, float legacyFade)
{
    if (radius < GEOLOGY_INNER) return legacyFade;
    if (radius > GEOLOGY_OUTER) return legacyFade;
    return 0.0;
}
#endif
vec3 localSurface(vec3 previous, vec3 n, vec3 toSun, float visibility, float sky)
{
    const vec2 center = vec2(1.1, 3.7);
    const float fadeStart = 60.0;
    const float fadeEnd = 150.0; // well inside the tile, whose nearest edge is about 240 m away: its joins are untouched
    const float tileMeters = 1.68;
    vec2 p = vPos.xz;
    vec2 uv = p / tileMeters;
    vec2 dx = dFdx(uv), dy = dFdy(uv);
#ifdef SCOPE_REGOLITH
    vec2 microDx=dFdx(p), microDy=dFdy(p);
#endif
#ifdef SCOPE_FOOTPRINT
    vec3 surfaceDx = dFdx(vPos), surfaceDy = dFdy(vPos);
    float surfaceFootprint = projectedFootprint(surfaceDx, surfaceDy);
    float footprint = projectedFootprint(vec3(surfaceDx.xz,0.0), vec3(surfaceDy.xz,0.0));
#else
    float footprint = max(length(dFdx(p)), length(dFdy(p)));
#endif
#ifdef ROCK_LOOK
#ifdef SCOPE_FOOTPRINT
    // The rock look stretches the y coordinate; anti-alias using the same metric.
    const vec3 stretch = vec3(1.0, 1.6, 1.0);
    float footprint3 = projectedFootprint(surfaceDx * stretch, surfaceDy * stretch);
#else
    float footprint3 = max(length(dFdx(vPos)), length(dFdy(vPos)));
#endif
#endif
#ifdef RELIEF_PEBBLES
    // A stone's own mesh: real facets, so no painted pebbles or ground relief on top of it.
    // Its sides also get light back from the ground, or those in shade would be nearly black.
    // Far away they melt into the ground: smaller than a few pixels they would only be dark specks.
    if (distance(vColor, GROUND_COLOR) > 0.02)
    {
#ifdef ROCK_MASK
        return vec3(1.0, 0.0, 1.0);
#endif
        vec3 grain = textureGrad(groundAlbedo, vec3(uv, 1), dx, dy).rgb / textureLod(groundAlbedo, vec3(uv, 1), 9.0).rgb;
        vec3 worn = normalize(mix(n, vec3(0.0, 1.0, 0.0), 0.30)); // softens the edges between facets
        float direct = 1.1 * reliefSunlight(toSun);
        float bounce = 0.90 * toSun.y * (1.0 - sky);
#ifdef ROCK_LOOK
        vec4 look = rockLook(worn, n, footprint3);
        vec3 stone = look.rgb * look.a * (0.05 + 0.10 * sky + bounce + direct * max(dot(worn, toSun), 0.0));
        grain = vec3(1.0); // the baked texture is laid from above and would streak down steep faces
#else
        vec3 stone = vColor * (0.05 + 0.10 * sky + bounce + direct * max(dot(worn, toSun), 0.0));
#endif
        vec3 far = GROUND_COLOR * (0.15 + direct * toSun.y);
#ifdef SCOPE_FOOTPRINT
        // A physically distant but optically large rock is not an unresolved speck.
        // Preserve the existing material and its individually filtered detail bands.
        // 4..11m at 43 degrees/720px correspond to about 4.4..12mm per pixel.
        float unresolved = smoothstep(0.0044, 0.012, surfaceFootprint);
#ifdef GEOLOGY_POCKET_MATERIAL
        unresolved = geologyPocketFade(length(p), unresolved);
#endif
        return mix(stone * mix(vec3(1.0), grain, 0.45), far, unresolved);
#else
#ifdef GEOLOGY_POCKET_MATERIAL
        return mix(stone * mix(vec3(1.0), grain, 0.45), far, geologyPocketFade(length(p), smoothstep(4.0, 11.0, 1.0 / gl_FragCoord.w)));
#else
        return mix(stone * mix(vec3(1.0), grain, 0.45), far, smoothstep(4.0, 11.0, 1.0 / gl_FragCoord.w));
#endif
#endif
    }
#endif
    float weight = (1.0 - smoothstep(fadeStart, fadeEnd, length(p - center))) * smoothstep(0.20, 0.62, n.y);
    if (weight <= 0.0) return previous;

    // Tone: wide drifts first, then smaller ones. The same bands decide where gravel gathers, so it is never even.
    float drift = turnedBand(p, vec2(0.80, 0.60), vec2(17.3, -5.9), footprint, 13.0).x;
    float wide = turnedBand(p, vec2(0.96, 0.28), vec2(-8.7, 23.1), footprint, 4.3).x;
    float middle = turnedBand(p, vec2(0.60, -0.80), vec2(31.9, 11.3), footprint, 1.45).x;
    float small = turnedBand(p, vec2(0.28, 0.96), vec2(3.1, -41.7), footprint, 0.47).x;

    // The baked tiles add fine tone only: dividing by their own average (the last mip) removes their orange cast.
#ifdef DIRECTIONAL_SOIL
    SoilFilter footprintFilter = soilFilter(dx, dy, float(textureSize(groundAlbedo, 0).x));
    vec3 dust = sampleSoil(groundAlbedo, uv, 0, dx, dy, footprintFilter).rgb / textureLod(groundAlbedo, vec3(uv, 0), 9.0).rgb;
    vec3 rock = sampleSoil(groundAlbedo, uv, 1, dx, dy, footprintFilter).rgb / textureLod(groundAlbedo, vec3(uv, 1), 9.0).rgb;
    float rise = sampleSoil(groundSurface, uv, 1, dx, dy, footprintFilter).r - sampleSoil(groundSurface, uv, 0, dx, dy, footprintFilter).r;
#else
    vec3 dust = textureGrad(groundAlbedo, vec3(uv, 0), dx, dy).rgb / textureLod(groundAlbedo, vec3(uv, 0), 9.0).rgb;
    vec3 rock = textureGrad(groundAlbedo, vec3(uv, 1), dx, dy).rgb / textureLod(groundAlbedo, vec3(uv, 1), 9.0).rgb;
    float rise = textureGrad(groundSurface, vec3(uv, 1), dx, dy).r - textureGrad(groundSurface, vec3(uv, 0), dx, dy).r;
#endif
    float gravel = smoothstep(-0.12, 0.42, 0.45 * drift + 0.70 * wide + 0.45 * middle + 0.30 * small + 0.10 * rise);

    float grey = dot(vColor, vec3(0.2126, 0.7152, 0.0722));
    vec3 dustColor = vColor * (1.10 + 0.34 * drift + 0.22 * wide - 0.20 * middle + 0.16 * small) * mix(vec3(1.0), dust, 0.45);
    vec3 sandColor = mix(vColor, vec3(grey), 0.38) * 0.66 * (1.0 + 0.30 * middle + 0.30 * small) * mix(vec3(1.0), rock, 0.45);
    vec3 material = mix(dustColor, sandColor, 0.85 * gravel);

    // Relief for the light only, in metres: soft ripples in the dust, rougher where gravel gathers.
    float rough = mix(0.45, 1.25, gravel);
    vec2 slope = 0.022 * turnedBand(p, vec2(0.92, 0.39), vec2(7.7, 2.9), footprint, 0.52).yz
               + 0.0075 * rough * turnedBand(p, vec2(0.45, 0.89), vec2(-3.3, 9.1), footprint, 0.16).yz
               + 0.0034 * rough * turnedBand(p, vec2(-0.71, 0.70), vec2(5.9, 1.7), footprint, 0.052).yz
               + 0.0013 * rough * turnedBand(p, vec2(0.17, 0.98), vec2(2.3, -6.1), footprint, 0.017).yz;

    Stones stones = Stones(0.0, 0.5, vec2(0.0), 1.0);
    // Pebbles only. A larger painted stone would look flat up close, and the robots would seem to stand on it.
    addStones(stones, p, footprint, 0.038, mix(0.12, 0.80, gravel), ivec2(911, 377), toSun);
    addStones(stones, p, footprint, 0.105, mix(0.06, 0.62, gravel), ivec2(-523, 145), toSun);
    addStones(stones, p, footprint, 0.24, mix(0.02, 0.38, gravel), ivec2(277, -689), toSun);
#ifdef RELIEF_PEBBLES
    vec3 contact = reliefContact(p, footprint, toSun);
    stones.cover *= contact.z;
    stones.lit = mix(1.0, stones.lit, contact.z);
#endif
    // Stones are greyer than the dust; the paler ones still carry some of it.
    vec3 stoneColor = mix(vec3(grey), vColor, 0.35 + 0.45 * stones.tone) * (0.62 + 0.55 * stones.tone);
    material = mix(material, stoneColor, stones.cover);
    slope = mix(slope, stones.slope + 0.8 * slope, stones.cover);
#ifdef SCOPE_REGOLITH
    // No effect on fully covered painted pebbles or the earlier real-rock branch.
    vec3 grainDetail=scopeRegolith(p,microDx,microDy,gravel)*(1.0-stones.cover);
    material *= 1.0 + grainDetail.x;
    slope += grainDetail.yz;
#endif
    float direct = visibility * mix(stones.lit, 1.0, stones.cover);
    float open = 1.0;
#ifdef RELIEF_PEBBLES
    direct *= contact.x;
    open = contact.y;
#endif

    vec3 normal = normalize(n - weight * vec3(slope.x, 0.0, slope.y));
    float facing = max(dot(normal, toSun), 0.0);
    vec3 textured = material * ((0.05 + 0.10 * sky) * open + 1.1 * direct * facing);
    return mix(previous, textured, weight);
}
