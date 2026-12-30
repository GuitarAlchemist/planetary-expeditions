// BRIQUE-SITE S3, broken bedrock, second drawing. INVENTED below the photo's 25 cm: every outline, height and stone.
// Known only: where rock is, how bright it is on average, and, from the look of official ground photos, that slabs are
// wide and flat, of very uneven size, ragged at the edge, partly drowned by sand, with broken pieces lying between.
// It is a height, so slabs drown where the sand stands higher, and an edge lights up or shades the ground behind it.
struct Slabs
{
    float solid;    // 1 on rock, 0 on sand
    float mean;     // share of solid expected here: keeps the measured brightness
    float tone;     // brightness of this piece, mean 1
    vec2 slope;     // of the rock's own relief
    float lit;      // share of the sun left by the edges' shade
    float open;     // share of the sky left at the foot of an edge
};

const float SLAB = 0.95;     // metres, wide slabs
const float PIECE = 0.31;    // metres, slabs broken in place
const float SCRAP = 0.105;   // metres, loose fragments
#define LIFT SITE_SLAB_LIFT   // metres, tallest edge

// Distance to the border of the nearest cell, in cells (x), and that cell's own number (y).
vec2 cellEdge(vec2 g, ivec2 seed)
{
    ivec2 home = ivec2(floor(g));
    float near = 9.0, next = 9.0, own = 0.0;
    vec2 a = vec2(0.0), b = vec2(1.0), all_[9];
    for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++)
    {
        ivec2 id = home + ivec2(x, y);
        vec2 at = vec2(id) + 0.06 + 0.88 * vec2(mineralTone(id + seed), mineralTone(id + ivec2(seed.y + 37, seed.x + 523)));
        float d = dot(g - at, g - at);
        all_[(y + 1) * 3 + x + 1] = at;
        if (d < near) { next = near; b = a; near = d; a = at; own = mineralTone(id + seed + ivec2(71, 71)); }
        else if (d < next) { next = d; b = at; }
    }
    // The second nearest cell is not always the one behind the nearest border: taken so, slabs were cut along straight lines.
    if (SITE_BEDS > 0.0)
    {
        float border = 9.0;
        for (int k = 0; k < 9; k++) if (dot(all_[k] - a, all_[k] - a) > 1e-6) border = min(border, dot(0.5 * (a + all_[k]) - g, normalize(all_[k] - a)));
        return vec2(max(border, 0.0), own);
    }
    return vec2(abs(dot(g - 0.5 * (a + b), normalize(b - a + 1e-5))), own);
}

// Height of the broken rock in units of LIFT (x), number of the piece (y). Not filtered: the caller fades it.
vec2 slabHeight(vec2 p)
{
    vec2 bend = vec2(turnedBand(p, vec2(0.80, 0.60), vec2(5.1, 2.3), 0.0, 1.30).x, turnedBand(p, vec2(-0.60, 0.80), vec2(1.9, 8.7), 0.0, 1.10).x);
    vec2 nick = vec2(turnedBand(p, vec2(0.96, 0.28), vec2(3.1, 6.3), 0.0, 0.21).x, turnedBand(p, vec2(-0.28, 0.96), vec2(7.9, 4.7), 0.0, 0.17).x);
    float ragged = turnedBand(p, vec2(0.36, 0.93), vec2(-6.1, 12.9), 0.0, 0.062).x;
    vec2 q = p + 0.55 * bend + 0.11 * nick;
    vec2 wide = cellEdge(q / SLAB, ivec2(911, 17));
    vec2 piece = cellEdge((q + 0.05 * nick.yx) / PIECE, ivec2(-313, 77));
    // One slab in two holds in one block; the others lie broken where they were.
    float broken = smoothstep(0.42, 0.50, wide.y);
    float edge = min(wide.x * SLAB, mix(1.0, piece.x * PIECE + 0.012, broken)) + 0.030 * ragged;
    float own = mix(wide.y * 2.0, fract(piece.y * 7.0 + wide.y), broken);
    float top = mix(0.62 + 0.38 * own, 0.18 + 0.82 * own, broken);
    return vec2(top * smoothstep(-0.004, 0.034, edge), own);
}

// Loose fragments: height in units of LIFT (x) and number (y).
vec2 scraps(vec2 p)
{
    vec2 q = p + 0.05 * vec2(turnedBand(p, vec2(0.71, 0.70), vec2(2.7, 9.1), 0.0, 0.10).x, turnedBand(p, vec2(-0.70, 0.71), vec2(8.3, 1.1), 0.0, 0.08).x);
    vec2 g = q / SCRAP;
    ivec2 home = ivec2(floor(g));
    vec2 best = vec2(0.0);
    for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++)
    {
        ivec2 id = home + ivec2(x, y);
        float draw = mineralTone(id + ivec2(1201, -77));
        if (draw > 0.40) continue;
        vec2 at = vec2(id) + 0.2 + 0.6 * vec2(mineralTone(id + ivec2(13, 5)), mineralTone(id + ivec2(41, 29)));
        float size = mix(0.16, 0.62, pow(mineralTone(id + ivec2(7, 191)), 1.8)), turn = 6.2831853 * draw / 0.40;
        vec2 d = g - at;
        d = vec2(cos(turn) * d.x + sin(turn) * d.y, 1.3 * (cos(turn) * d.y - sin(turn) * d.x)) / size;
        float h = size * (1.0 - smoothstep(0.55, 1.0, length(d)));
        if (h > best.x) best = vec2(h, draw / 0.40);
    }
    return best;
}

// How high the sand stands among the slabs on average, same unit. The photo decides: darker ground, more sand.
// SITE_SAND_LEVEL: 0.36 at Gale. Chosen from the look of ground photos.
float sandBase(SiteRead s)
{
    return SITE_SAND_LEVEL + 0.55 * clamp(1.0 - s.tone / SITE_ROCK_TONE, -0.35, 0.8) + 0.9 * (1.0 - smoothstep(0.25, 0.75, s.rock)) + 0.16 * s.hollow;
}

// Its real height here, with drifts.
float sandLevel(vec2 p, SiteRead s)
{
    float drift = 0.52 * turnedBand(p, vec2(0.71, -0.70), vec2(11.7, 5.3), 0.0, 2.3).x + 0.40 * turnedBand(p, vec2(0.52, 0.85), vec2(-3.7, 19.1), 0.0, 0.74).x;
    return sandBase(s) + drift;
}

// Share of the ground the slabs and fragments cover, given what the photo reads. Counted apart from the app.
float slabShare(SiteRead s)
{
    return 0.08 * (1.0 - SITE_PEBBLES) * smoothstep(0.15, 0.6, s.rock) + 0.906 / (1.0 + exp((sandBase(s) - 0.589) / 0.174));
}

// Beds. SITE_BEDS: metres, how thick the rock's layers are on average. 0: none, the older way.
//   SITE_BED_DIP, SITE_BED_TOWARDS: degrees down, and the way they go down, from north by east.
// PUBLISHED at the delta front of Jezero: thin planar beds of 1 to 8 cm, caps of 5 to 15 cm that resist, others that wear away
// (Stack et al. 2023, NTRS 20230000582; Broz et al. 2024, doi 10.1029/2024JE008520), going down 5 to 8 degrees to the south-east.
// The relief is measured at 1 m only: where one bed ends, its true thickness and its ragged edge are INVENTED. The terrain's
// height never changes: a slope of thin beds is drawn as steps around it, so ledges follow the hill as contour lines do.
struct Beds { float high; vec2 rise; }; // the ground's height, and how it climbs east and south, metres per metre

// Height of the stepped rock over the smooth ground, metres (x); 1 in the hollow worn under a bed that resists (y); its own tone (z); 1 on the
// steep face where it ends (w).
vec4 bedStep(vec2 at, vec2 from, Beds b, float block, float blur)
{
    vec2 down = vec2(sin(radians(SITE_BED_TOWARDS)), -cos(radians(SITE_BED_TOWARDS)));
    float thick = SITE_BEDS, bend = 0.55 * thick * turnedBand(at, vec2(0.83, 0.56), vec2(13.1, -4.7), 0.0, 0.47).x + 0.34 * thick * turnedBand(at, vec2(-0.29, 0.96), vec2(2.3, 31.9), 0.0, 0.13).x;
    float c = (b.high + dot(b.rise, at - from) + tan(radians(SITE_BED_DIP)) * dot(at, down) + bend) / thick + 0.55 * (block - 0.5);
    // Beds of uneven thickness: every third border moves.
    float home = floor(c), own = mineralTone(ivec2(int(home), 4177)), low = home + 0.42 * (mineralTone(ivec2(int(home), 911)) - 0.5), next = home + 1.0 + 0.42 * (mineralTone(ivec2(int(home) + 1, 911)) - 0.5);
    if (c < low) { next = low; home -= 1.0; low = home + 0.42 * (mineralTone(ivec2(int(home), 911)) - 0.5); own = mineralTone(ivec2(int(home), 4177)); }
    else if (c > next) { low = next; home += 1.0; next = home + 1.0 + 0.42 * (mineralTone(ivec2(int(home) + 1, 911)) - 0.5); own = mineralTone(ivec2(int(home), 4177)); }
    float f = (c - low) / (next - low), hard = smoothstep(0.30, 0.62, own), face = min(0.95, mix(0.95, 0.16, hard) + blur);
    return vec4((next - low) * thick * (smoothstep(1.0 - face, 1.0, f) - f + 0.22), hard * (1.0 - min(2.0 * blur, 0.9)) * smoothstep(0.86 - face - blur, 0.99 - face, f) * (1.0 - smoothstep(1.0 - face, 1.0 - 0.6 * face, f)), own, hard * smoothstep(0.98 - face, 1.06 - face, f));
}

// SITE_SLAB_SCALE: size of the slabs against the ones drawn here, 1 at Gale. Chosen from the look of ground photos.
Slabs brokenRock(vec2 where, vec2 dx, vec2 dy, SiteRead s, vec3 toSun, Beds beds)
{
    vec2 p = where / SITE_SLAB_SCALE;
    float footprint = max(length(dx), length(dy)) / SITE_SLAB_SCALE;
    Slabs r;
    r.solid = s.rock; r.mean = s.rock; r.tone = 1.0; r.slope = vec2(0.0); r.lit = 1.0; r.open = 1.0;
    // Gone before its smallest useful part is smaller than a pixel.
    float shown = (1.0 - smoothstep(0.035, 0.19, footprint)) * smoothstep(0.03, 0.12, s.rock);
    if (shown <= 0.0) return r;

    float sand = sandLevel(p, s);
    vec2 slab = slabHeight(p), scrap = scraps(p) * vec2(1.0 - smoothstep(0.012, 0.05, footprint), 1.0);
    float few = (1.0 - SITE_PEBBLES) * smoothstep(0.15, 0.6, s.rock); // fragments lie near rock, not out on the dune; painted flat, so none where the pebbles of s3-cailloux stand
    // Beds thinner than a pixel, seen as they come out of the slope, are left to the slabs' own tone.
    float climbs = length(beds.rise + tan(radians(SITE_BED_DIP)) * vec2(sin(radians(SITE_BED_TOWARDS)), -cos(radians(SITE_BED_TOWARDS))));
    float bedded = SITE_BEDS > 0.0 ? 1.0 - smoothstep(0.30, 0.80, max(length(dx), length(dy)) * climbs / SITE_BEDS) : 0.0;
    float blur = 1.2 * max(length(dx), length(dy)) * climbs / max(SITE_BEDS, 1e-3); // a face thinner than a pixel is spread over it
    vec4 bed = bedded > 0.0 ? bedStep(where, where, beds, slab.y, blur) : vec4(0.0, 0.0, 0.5, 0.0);
    float unit = LIFT * SITE_SLAB_SCALE;
    slab.x += bedded * bed.x / unit;
    float rockTop = slab.x, soft = 0.03 + 3.0 * footprint;
    float isSlab = smoothstep(sand - soft, sand + soft, rockTop);
    float isScrap = (1.0 - isSlab) * few * smoothstep(0.02, 0.12, scrap.x);
    float ground = max(rockTop, sand) + isScrap * 0.8 * scrap.x;

    // Shade of an edge: does something towards the sun stand above the ray? Heights along a few short steps.
    vec2 way = toSun.xz / max(length(toSun.xz), 1e-4);
    float climb = toSun.y / max(length(toSun.xz), 1e-4) / LIFT, over = 0.0;
    int steps = SITE_BEDS > 0.0 ? 5 : 2; // two steps left a double band
    for (int k = 1; k <= steps; k++)
    {
        float along = SITE_BEDS > 0.0 ? 0.0065 * float(k * (k + 1)) : 0.028 * float(k * k);
        vec2 at = p + way * along;
        vec2 there = slabHeight(at);
        if (bedded > 0.0) there.x += bedded * (bedStep(at * SITE_SLAB_SCALE, where, beds, there.y, blur).x + dot(beds.rise, way) * along * SITE_SLAB_SCALE) / unit; // the hill itself falls away under the ray
        float other = max(max(there.x, sandLevel(at, s)), sand + few * 0.8 * scraps(at).x);
        over = max(over, (other - ground - climb * along) / 0.16);
    }
    float shade = clamp(over, 0.0, 1.0);

    vec3 b1 = turnedBand(p, vec2(0.28, 0.96), vec2(3.1, -41.7), footprint, 0.31);
    vec3 b2 = turnedBand(p, vec2(0.92, 0.39), vec2(7.7, 2.9), footprint, 0.094);
    vec3 b3 = turnedBand(p, vec2(0.45, 0.89), vec2(-3.3, 9.1), footprint, 0.029);
    float own = mix(slab.y, scrap.y, isScrap);
    float solid = clamp(isSlab + isScrap, 0.0, 1.0);
    // Thin sand lies on part of the slabs too: their brightness is never quite even.
    float film = 0.30 * smoothstep(0.35, -0.05, rockTop - sand) * isSlab;
    // SITE_DUST: share of the slabs under fine soil, in soft patches that thin out towards their edges. 0 at Gale.
    float dusty = smoothstep(-0.16, 0.20, turnedBand(p, vec2(0.64, 0.77), vec2(21.3, -8.1), footprint, 0.83).x + 0.55 * turnedBand(p, vec2(-0.38, 0.92), vec2(4.9, 13.7), footprint, 0.27).x + 0.35 * (SITE_DUST - 0.5));
    film = max(film, min(1.6 * SITE_DUST, 0.92) * dusty * isSlab) * (1.0 - bedded * bed.w);
    r.solid = mix(s.rock, solid * (1.0 - film), shown);
    r.mean = mix(s.rock, slabShare(s) * (1.0 - 0.85 * SITE_DUST), shown);
    vec3 b4 = turnedBand(p, vec2(0.75, 0.66), vec2(6.7, -2.9), footprint, 0.011);
    float pit = smoothstep(0.20, 0.42, b3.x + 0.5 * b4.x); // small hollows, darker
    r.tone = mix(1.0, 1.0 + 0.30 * (own - 0.5), shown) * (1.0 + 0.10 * b1.x + 0.12 * b2.x + 0.16 * b3.x + 0.18 * b4.x - 0.16 * pit);
    // Light on the edges: the height's slope over a hand's width, facing the sun or away from it.
    float e = max(0.012, footprint);
    vec2 g = vec2(slabHeight(p + vec2(e, 0.0)).x - slabHeight(p - vec2(e, 0.0)).x, slabHeight(p + vec2(0.0, e)).x - slabHeight(p - vec2(0.0, e)).x) * LIFT / (2.0 * e);
    r.slope = shown * (isSlab * clamp(0.55 * g, -0.7, 0.7)) + solid * (0.030 * b1.yz + 0.013 * b2.yz + 0.0042 * b3.yz + 0.0020 * b4.yz);
    float f = 0.012;
    vec2 h = vec2(scraps(p + vec2(f, 0.0)).x - scraps(p - vec2(f, 0.0)).x, scraps(p + vec2(0.0, f)).x - scraps(p - vec2(0.0, f)).x) * 0.045 / (2.0 * f);
    r.slope += shown * isScrap * clamp(0.8 * h, -0.6, 0.6);
    float under = 0.0;
    if (SITE_BEDS > 0.0) shade *= clamp(0.030 / max(footprint, 1e-4), 0.0, 1.0); // a line of shade thinner than a pixel darkens it in part only: no dotted lines far off
    if (bedded > 0.0)
    {
        // On a step the rock lies flat; its face stands steep. Both show in the light, whatever the slope of the hill.
        float w = max(0.010, 0.75 * max(length(dx), length(dy)));
        vec2 step_ = vec2(bedStep(where + vec2(w, 0.0), where, beds, slab.y, blur).x - bedStep(where - vec2(w, 0.0), where, beds, slab.y, blur).x,
                          bedStep(where + vec2(0.0, w), where, beds, slab.y, blur).x - bedStep(where - vec2(0.0, w), where, beds, slab.y, blur).x) / (2.0 * w);
        r.slope += shown * bedded * isSlab * clamp(step_, -1.3, 1.3);
        // Its own thin layers, a centimetre or two apart, show there as streaks along the bed: PUBLISHED as laminae, their places INVENTED.
        float leaf = turnedBand(vec2((beds.high + tan(radians(SITE_BED_DIP)) * dot(where, vec2(sin(radians(SITE_BED_TOWARDS)), -cos(radians(SITE_BED_TOWARDS))))) * 1.0, 0.11 * dot(where, vec2(0.71, 0.71))), vec2(1.0, 0.0), vec2(4.3, 17.7), max(length(dx), length(dy)) * climbs, 0.013).x;
        r.tone *= 1.0 + 0.9 * leaf * shown * bedded * bed.w;
        r.tone *= 1.0 - 0.12 * shown * bedded * bed.w; // no dust holds on a steep face: barer, darker rock
        under = shown * bedded * isSlab * bed.y;
        r.tone *= mix(1.0, 0.90 + 0.20 * bed.z, shown * bedded); // some beds paler than others: PUBLISHED, by how much is INVENTED
    }
    r.lit = (1.0 - shown * 0.85 * shade) * (1.0 - 0.75 * under); // worn back under the bed: little sun gets in. INVENTED depth
    r.open = 1.0 - shown * 0.30 * shade;
    return r;
}
