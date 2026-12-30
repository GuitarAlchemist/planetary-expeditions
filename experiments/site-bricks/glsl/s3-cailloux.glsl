// BRIQUE-SITE S3, small stones that cost no triangle. PROTOTYPE, INVENTED: only the law of sizes is published.
// The mesh holds every stone near the place of arrival and only the wide ones farther. Here the ground's own shader stands
// the others, 4.5 to 20 cm wide, wherever one walks: the eye's ray and the sun's ray are tried against half-buried broken eggs, so
// they cover what is behind them and throw a true shade. It changes the light only: no depth, no contact, no wheel feels them.
//   SITE_PEBBLES       0: none, as before. 1: as many as the law gives.
//   SITE_PEBBLE_SHARE  share of the ground under stones, the same as the mesh's.
//   SITE_START         east, south: where one arrives, the middle of the zone the mesh fills.
//   SITE_PEBBLE_FROM   metres from there where the mesh stops holding the small ones.
//   SITE_GRAVEL        0: none, as before. Gravel 1 to 4.5 cm wide near the eye, everywhere, times what the law of sizes gives when
//                      it is carried on below what was counted: that is a SUPPOSITION. How many is CHOSEN by the look.
//   SITE_CHIPS         0: gravel as it falls. 1: it gathers around the wide stones, as if they had shed it. INVENTED.
//   SITE_FOOT_SKY      0: the sky lost at a small stone's foot is a round patch, wider than the stone: a dark ring in the shade. 1: it
//                      follows the stone's own outline and fades as the sky does beside a low bump. WORKED OUT, not measured.
//   SITE_GRAVEL_CALM   0: the edge of a small stone is as sharp as its shape makes it, down to half a pixel: it flickers when the eye turns. 1: every edge,
//                      outline, cut and shade, takes about two pixels, worked out from how fast it comes. A filter, no new detail.
//   SITE_PEBBLE_PLANE  0: a small stone stands on the measured ground's slope. A small dune is drawn on top of it without telling the shader, so a stone
//                      on its side was drawn up to twice too tall. 1: it stands on the slope that is drawn, wherever the two differ by some degrees.
//   SITE_PEBBLED       0: gravel in clumps, as before. 1: soil strewn with small pale broken stones, as on the first photo Perseverance took on the ground
//                      (PIA24430): 1 to 4.5 cm wide, about 6 % of the ground, half again to twice as bright as the soil. The share and the contrast were
//                      READ by eye and by a filter in that one photo, whose scale is not measured; every place is INVENTED. None on the small dunes.
//   SITE_COBBLES       0: only what the law of sizes leaves out of the mesh. 1: loose fields of stones 4.5 to 20 cm wide on top of that, INVENTED.
//   SITE_CLEAN_SAND    0: sand carries stones and gravel, as before. 1: none where the picture from orbit shows loose sand, as on a dune the wind moves.
struct Pebbles { float cover; vec3 normal; vec3 face; float tone; float lit; float open; };

// Same answer on every graphics card: whole numbers only.
vec4 pebbleDice(ivec2 cell, uint salt)
{
    uvec3 v = uvec3(uint(cell.x), uint(cell.y), salt) * 1664525u + 1013904223u;
    v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y; v ^= v >> 16u; v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
    return vec4(float(v.x >> 12u), float(v.y >> 12u), float(v.z >> 12u), float((v.x ^ (v.y << 7u)) >> 12u)) / 1048576.0;
}

struct Egg { vec2 middle; float width; float turn; vec2 thin; float tone; vec3 cuts; };

// Side of the cells, metres, and the narrowest stone of each kind; the widest is twice that.
vec2 pebbleKind(int kind) { return kind == 0 ? vec2(0.45, 0.045) : kind == 1 ? vec2(0.95, 0.10) : kind == 2 ? vec2(SITE_PEBBLED > 0.0 ? 0.105 : 0.19, 0.022) : kind == 3 ? vec2(SITE_PEBBLED > 0.0 ? 0.052 : 0.10, 0.011) : vec2(0.074, 0.013); }

// How near a wide stone of the mesh stands, 0 far, 1 at its foot.
float nearStone(vec2 at)
{
    if (SITE_STONE_HALF <= 0.0 || max(abs(at.x), abs(at.y)) > SITE_STONE_HALF - 2.0) return 0.0;
    float cell = 2.0 * SITE_STONE_HALF / float(textureSize(siteStones, 0).x), most = 0.0;
    ivec2 home = ivec2(floor((at + SITE_STONE_HALF) / cell - 0.5));
    for (int i = 0; i < 4; i++)
    {
        ivec2 o = home + ivec2(i & 1, i >> 1);
        vec4 stone = stoneCell(ivec3(o, 0));
        if (stone.z < 0.10) continue;
        float away = length((vec2(o) + 0.5) * cell - SITE_STONE_HALF + stone.xy - at) / stone.z;
        most = max(most, smoothstep(0.10, 0.20, stone.z) * (1.0 - smoothstep(0.55, 1.9, away)) * (1.0 - smoothstep(0.30 * cell, 0.49 * cell, away * stone.z)));
    }
    return most;
}

// One stone at most in each cell. Few in open sand, more among slabs, in clumps.
bool pebbleIn(ivec2 cell, int kind, float rock, float dune, out Egg egg)
{
    vec2 size = pebbleKind(kind); float side = size.x, least = size.y, most = 2.0 * least;
    vec4 a = pebbleDice(cell, uint(kind) * 2u + 11u), b = pebbleDice(cell, uint(kind) * 2u + 12u);
    vec2 at = (vec2(cell) + 0.5) * side;
    float clump = 0.5 + 1.5 * turnedBand(at, vec2(0.62, 0.78), vec2(3.1, 5.9), 0.0, 9.0).x + turnedBand(at, vec2(-0.36, 0.93), vec2(-2.7, 8.3), 0.0, 3.1).x;
    float law = SITE_PEBBLE_SHARE * (kind == 0 ? 58.0 : 16.0) * side * side; // stones of these widths per square metre, from the law
    egg.width = 1.0 / mix(1.0 / least, 1.0 / most, a.z);
    at -= SITE_START; float start = length(at);
    float missing = max(smoothstep(0.0, 1.0, (start * 0.0055 - egg.width) / 0.02), smoothstep(SITE_PEBBLE_FROM - 5.0, SITE_PEBBLE_FROM, max(abs(at.x), abs(at.y))));
    egg.middle = (vec2(cell) + 0.5 + 0.6 * (a.xy - 0.5)) * side;
    egg.turn = 6.2832 * b.x; egg.thin = vec2(0.62 + 0.33 * b.y, 0.55 + 0.40 * b.z); egg.tone = b.w; egg.cuts = pebbleDice(cell, uint(kind) + 31u).xyz;
    if (SITE_CLEAN_SAND > 0.0 && b.w * 0.999 < SITE_CLEAN_SAND * (1.0 - smoothstep(0.15, 0.60, rock))) return false;
    // SITE_COBBLES: broken stones 4.5 to 20 cm wide in loose fields, wherever the mesh has few of them.
    if (kind < 2 && SITE_COBBLES > 0.0 && a.w < SITE_COBBLES * (kind == 0 ? 0.42 : 0.26) * (1.0 - 0.92 * dune) * clamp(0.40 + 1.7 * turnedBand(egg.middle, vec2(0.93, 0.37), vec2(-3.3, 7.1), 0.0, 5.3).x + 1.1 * turnedBand(egg.middle, vec2(0.18, 0.98), vec2(6.7, 1.9), 0.0, 1.4).x, 0.04, 1.0)) return true;
    if (kind < 2) return a.w < SITE_PEBBLES * missing * law * clamp(2.2 * clump - 0.2, 0.08, 2.4) * (0.35 + 0.9 * rock);
    if (kind == 4) return a.w < 0.85 * SITE_CHIPS * nearStone(egg.middle); // chips only
    float small = SITE_GRAVEL * SITE_PEBBLE_SHARE * (kind == 2 ? 142.0 : 303.0) * side * side * clamp(3.4 * clump - 1.0 + 2.6 * turnedBand(egg.middle, vec2(0.91, 0.42), vec2(4.7, -6.1), 0.0, 0.8).x, 0.05, 3.4);
    if (SITE_PEBBLED > 0.0)
    {
        // Strewn everywhere, thicker in patches a few steps wide and thin where sand has blown in.
        float strewn = clamp(0.62 + 1.3 * turnedBand(egg.middle, vec2(0.77, 0.64), vec2(6.1, 2.3), 0.0, 1.7).x + 0.9 * turnedBand(egg.middle, vec2(-0.28, 0.96), vec2(-8.7, 4.9), 0.0, 0.37).x, 0.10, 1.0);
        small = mix(small, max(small, strewn * (kind == 2 ? 0.30 : 0.80)), SITE_PEBBLED) * (1.0 - 0.92 * dune);
    }
    if (a.w < small) return true;
    return SITE_CHIPS > 0.0 && a.w < 0.7 * SITE_CHIPS && a.w < small + 0.7 * SITE_CHIPS * nearStone(egg.middle);
}

// Share of the sky a small stone hides from the ground at p, half of it at its foot. Its cuts count: many stones are far narrower than their egg.
float skyHidden(Egg egg, vec2 p)
{
    vec2 c = vec2(cos(egg.turn), sin(egg.turn)), d = p - egg.middle;
    vec2 o = vec2(dot(d, c), dot(d, vec2(-c.y, c.x))) / (0.5 * egg.width * vec2(1.0, egg.thin.x));
    float out_ = length(o);
    for (int k = 0; k < 4; k++)
    {
        float round_ = 6.2832 * (0.25 * float(k) + 0.22 * egg.cuts.x + 0.05 * float(k * k)), up = 0.12 + 0.75 * fract(egg.cuts.y * 7.0 + 0.37 * float(k)), deep = 0.60 + 0.27 * fract(egg.cuts.z * 5.0 + 0.61 * float(k));
        out_ = max(out_, (dot(o, vec2(cos(round_), sin(round_))) * sqrt(1.0 - up * up) + 0.22 * up) / deep);
    }
    return min(0.56 * egg.thin.y, 0.46) * exp(-3.6 * max(out_ - 1.0, 0.0));
}

// Ray from the ground at p, straight up part "climb" for each metre along "along". Returns how deep it goes into the egg,
// 1 through the middle, below 0 outside; and the place where it first comes out when it is followed upwards.
float throughEgg(Egg egg, vec2 p, vec2 along, float climb, float across, out vec3 out_, out float far, out float pixels)
{
    vec2 c = vec2(cos(egg.turn), sin(egg.turn)), d = p - egg.middle;
    vec3 radius = 0.5 * egg.width * vec3(1.0, egg.thin.y * 1.15, egg.thin.x);
    float sunk = -0.22 * radius.y;
    vec3 o = vec3(dot(d, c), -sunk, dot(d, vec2(-c.y, c.x))) / radius, r = vec3(dot(along, c), climb, dot(along, vec2(-c.y, c.x))) / radius;
    float rr = dot(r, r), t = -dot(o, r) / rr;
    vec3 nearest = o + r * t; float off = dot(nearest, nearest), half_ = sqrt(max(1.0 - off, 0.0) / rr);
    float enters = t - half_, whole = 1.0 - off; far = t + half_;
    float steepIn = 0.0, steepOut = 0.0, rim = whole / (2.0 * length(nearest / radius)); // for SITE_GRAVEL_CALM: how fast each edge comes, per metre across the ray
    vec3 q = o + r * far, face = q / radius;
    // Four flat cuts, as broken rock has: the ray leaves by the first it meets.
    for (int k = 0; k < 4; k++)
    {
        float round_ = 6.2832 * (0.25 * float(k) + 0.22 * egg.cuts.x + 0.05 * float(k * k)), up = 0.12 + 0.75 * fract(egg.cuts.y * 7.0 + 0.37 * float(k)), deep = 0.60 + 0.27 * fract(egg.cuts.z * 5.0 + 0.61 * float(k));
        float side = sqrt(1.0 - up * up);
        vec3 cut = vec3(cos(round_) * side, up, sin(round_) * side);
        float along_ = dot(r, cut), room = deep - dot(o, cut);
        if (abs(along_) < 1e-5) { if (room < 0.0) whole = -1.0; continue; }
        float meets = room / along_;
        if (SITE_GRAVEL_CALM > 0.0)
        {
            float steep = length(cut / radius) / abs(along_);
            if (along_ > 0.0)
            {
                // Two cuts met at nearly the same place share the pixel.
                float share = smoothstep(-0.5, 0.5, (far - meets) / (2.0 * across * max(steep, 1.0)));
                face = mix(face, mix(cut / radius, face, 0.25), share);
                if (meets < far) { far = meets; steepOut = steep; }
            }
            else if (meets > enters) { enters = meets; steepIn = steep; }
            continue;
        }
        if (along_ > 0.0) { if (meets < far) { far = meets; face = mix(cut / radius, face, 0.25); } }
        else enters = max(enters, meets);
    }
    if (enters < 0.0) steepIn = 0.0;
    pixels = whole <= -1.0 ? -9.0 : min(rim, (far - max(enters, 0.0)) / max(steepIn + steepOut, 1.0)) / max(across, 1e-5);
    whole = min(whole, 2.0 * (far - max(enters, 0.0)) * sqrt(rr));
    out_ = vec3(face.x * c.x - face.z * c.y, face.y, face.x * c.y + face.z * c.x);
    return far > 0.0 ? whole : -1.0;
}

// The normal of the ground as it is drawn under this pixel, at, where it is not the one the light uses. Read from the triangle itself: near the
// same slope, n stays, so that rounding far from the place of arrival moves nothing.
vec3 drawnPlane(vec3 n, vec3 at)
{
    if (SITE_PEBBLE_PLANE <= 0.0) return n;
    vec3 flat_ = cross(dFdx(at), dFdy(at)); if (abs(flat_.y) < 1e-12) return n;
    vec2 drawn = clamp(flat_.xz / flat_.y, -2.0, 2.0), told = n.xz / max(n.y, 0.3);
    return normalize(vec3(mix(told, drawn, SITE_PEBBLE_PLANE * smoothstep(0.03, 0.08, length(drawn - told))), 1.0).xzy);
}

// view: towards the eye. Everything is measured from the ground's own plane, whose normal is n.
Pebbles pebbles(vec2 p, vec3 n, vec3 view, vec3 toSun, float rock, float dune, float across)
{
    Pebbles o = Pebbles(0.0, n, vec3(0.0), 1.0, 1.0, 1.0);
    if (SITE_PEBBLES <= 0.0 || across > 0.06) return o;
    float best = 0.0; int kinds = SITE_GRAVEL > 0.0 ? SITE_CHIPS > 0.0 && across < 0.0075 && nearStone(p) > 0.0 ? 5 : 4 : 2;
    for (int pass = 0; pass < 2; pass++)
    {
        // First what the eye sees, then the shade on what it sees.
        vec3 ray = pass == 0 ? view : toSun; float climb = dot(ray, n) / max(n.y, 0.3), flat_ = max(length(ray.xz), 1e-4);
        if (climb <= 0.01) { if (pass == 1) o.lit = 1.0; continue; }
        for (int kind = 0; kind < kinds; kind++)
        {
            vec2 size = pebbleKind(kind); float side = size.x, small = size.y, tall = kind == 1 ? 0.09 : small;
            if (across > 0.6 * small) continue;
            float reach = min(tall / climb * flat_, 2.5 * side);
            vec2 to = ray.xz / flat_; ivec2 last = ivec2(-1000000);
            for (int k = 0; k < 4; k++)
            {
                float gone = (float(k) / 3.0) * reach;
                ivec2 cell = ivec2(floor((p + to * gone) / side));
                if (cell == last) continue;
                last = cell; Egg egg; vec3 at; float far, pixels;
                if (!pebbleIn(cell, kind, rock, dune, egg)) continue;
                float seen = smoothstep(2.0, 5.0, egg.width / max(across, 1e-5)); // gone before it flickers
                float deep = throughEgg(egg, p, ray.xz, climb, across, at, far, pixels), soft = clamp(4.0 * across / egg.width, 0.02, 0.6);
                if (pass == 0)
                {
                    float cover = seen * (SITE_GRAVEL_CALM > 0.0 ? smoothstep(-0.7, 1.3, pixels) : smoothstep(0.0, soft, deep));
                    if (cover > best) { best = cover; o.cover = cover; o.normal = normalize(at); o.face = vec3(p.x + ray.x * far, climb * far, p.y + ray.z * far); o.tone = egg.tone; }
                    vec2 away = p - egg.middle;
                    o.open = min(o.open, 1.0 - seen * (SITE_FOOT_SKY > 0.0 ? skyHidden(egg, p) : 0.55 * (1.0 - smoothstep(0.42, 0.75, length(away) / egg.width))));
                }
                else o.lit = min(o.lit, 1.0 - seen * min(smoothstep(0.0, clamp(3.0 * soft, 0.12, 0.8), deep), SITE_GRAVEL_CALM > 0.0 ? smoothstep(-0.7, 1.3, pixels) : 1.0));
            }
        }
    }
    return o;
}
