// BRIQUE-SITE S3, small stones that cost no triangle. PROTOTYPE, INVENTED: only the law of sizes is published.
// The mesh holds every stone near the place of arrival and only the wide ones farther. Here the ground's own shader stands
// the others, 4.5 to 20 cm wide, wherever one walks: the eye's ray and the sun's ray are tried against half-buried broken eggs, so
// they cover what is behind them and throw a true shade. It changes the light only: no depth, no contact, no wheel feels them.
//   SITE_PEBBLES       0: none, as before. 1: as many as the law gives.
//   SITE_PEBBLE_SHARE  share of the ground under stones, the same as the mesh's.
//   SITE_START         east, south: where one arrives, the middle of the zone the mesh fills.
//   SITE_PEBBLE_FROM   metres from there where the mesh stops holding the small ones.
struct Pebbles { float cover; vec3 normal; vec3 face; float tone; float lit; float open; };

// Same answer on every graphics card: whole numbers only.
vec4 pebbleDice(ivec2 cell, uint salt)
{
    uvec3 v = uvec3(uint(cell.x), uint(cell.y), salt) * 1664525u + 1013904223u;
    v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y; v ^= v >> 16u; v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
    return vec4(float(v.x >> 12u), float(v.y >> 12u), float(v.z >> 12u), float((v.x ^ (v.y << 7u)) >> 12u)) / 1048576.0;
}

struct Egg { vec2 middle; float width; float turn; vec2 thin; float tone; vec3 cuts; };

// One stone at most in each cell. Few in open sand, more among slabs, in clumps.
bool pebbleIn(ivec2 cell, int kind, float rock, out Egg egg)
{
    float side = kind == 0 ? 0.45 : 0.95, least = kind == 0 ? 0.045 : 0.10, most = 2.0 * least;
    vec4 a = pebbleDice(cell, uint(kind) * 2u + 11u), b = pebbleDice(cell, uint(kind) * 2u + 12u);
    vec2 at = (vec2(cell) + 0.5) * side;
    float clump = 0.5 + 1.5 * turnedBand(at, vec2(0.62, 0.78), vec2(3.1, 5.9), 0.0, 9.0).x + turnedBand(at, vec2(-0.36, 0.93), vec2(-2.7, 8.3), 0.0, 3.1).x;
    float law = SITE_PEBBLE_SHARE * (kind == 0 ? 58.0 : 16.0) * side * side; // stones of these widths per square metre, from the law
    egg.width = 1.0 / mix(1.0 / least, 1.0 / most, a.z);
    at -= SITE_START; float start = length(at);
    float missing = max(smoothstep(0.0, 1.0, (start * 0.0055 - egg.width) / 0.02), smoothstep(SITE_PEBBLE_FROM - 5.0, SITE_PEBBLE_FROM, max(abs(at.x), abs(at.y))));
    egg.middle = (vec2(cell) + 0.5 + 0.6 * (a.xy - 0.5)) * side;
    egg.turn = 6.2832 * b.x; egg.thin = vec2(0.62 + 0.33 * b.y, 0.55 + 0.40 * b.z); egg.tone = b.w; egg.cuts = pebbleDice(cell, uint(kind) + 31u).xyz;
    return a.w < SITE_PEBBLES * missing * law * clamp(2.2 * clump - 0.2, 0.08, 2.4) * (0.35 + 0.9 * rock);
}

// Ray from the ground at p, straight up part "climb" for each metre along "along". Returns how deep it goes into the egg,
// 1 through the middle, below 0 outside; and the place where it first comes out when it is followed upwards.
float throughEgg(Egg egg, vec2 p, vec2 along, float climb, out vec3 out_, out float far)
{
    vec2 c = vec2(cos(egg.turn), sin(egg.turn)), d = p - egg.middle;
    vec3 radius = 0.5 * egg.width * vec3(1.0, egg.thin.y * 1.15, egg.thin.x);
    float sunk = -0.22 * radius.y;
    vec3 o = vec3(dot(d, c), -sunk, dot(d, vec2(-c.y, c.x))) / radius, r = vec3(dot(along, c), climb, dot(along, vec2(-c.y, c.x))) / radius;
    float rr = dot(r, r), t = -dot(o, r) / rr;
    vec3 nearest = o + r * t; float off = dot(nearest, nearest), half_ = sqrt(max(1.0 - off, 0.0) / rr);
    float enters = t - half_, whole = 1.0 - off; far = t + half_;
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
        if (along_ > 0.0) { if (meets < far) { far = meets; face = mix(cut / radius, face, 0.25); } }
        else enters = max(enters, meets);
    }
    whole = min(whole, 2.0 * (far - max(enters, 0.0)) * sqrt(rr));
    out_ = vec3(face.x * c.x - face.z * c.y, face.y, face.x * c.y + face.z * c.x);
    return far > 0.0 ? whole : -1.0;
}

// view: towards the eye. Everything is measured from the ground's own plane, whose normal is n.
Pebbles pebbles(vec2 p, vec3 n, vec3 view, vec3 toSun, float rock, float across)
{
    Pebbles o = Pebbles(0.0, n, vec3(0.0), 1.0, 1.0, 1.0);
    if (SITE_PEBBLES <= 0.0 || across > 0.06) return o;
    float best = 0.0;
    for (int pass = 0; pass < 2; pass++)
    {
        // First what the eye sees, then the shade on what it sees.
        vec3 ray = pass == 0 ? view : toSun; float climb = dot(ray, n) / max(n.y, 0.3), flat_ = max(length(ray.xz), 1e-4);
        if (climb <= 0.01) { if (pass == 1) o.lit = 1.0; continue; }
        for (int kind = 0; kind < 2; kind++)
        {
            float side = kind == 0 ? 0.45 : 0.95, tall = kind == 0 ? 0.045 : 0.09, small = kind == 0 ? 0.045 : 0.10;
            if (across > 0.6 * small) continue;
            float reach = min(tall / climb * flat_, 2.5 * side);
            vec2 to = ray.xz / flat_; ivec2 last = ivec2(-1000000);
            for (int k = 0; k < 4; k++)
            {
                float gone = (float(k) / 3.0) * reach;
                ivec2 cell = ivec2(floor((p + to * gone) / side));
                if (cell == last) continue;
                last = cell; Egg egg; vec3 at; float far;
                if (!pebbleIn(cell, kind, rock, egg)) continue;
                float seen = smoothstep(2.0, 5.0, egg.width / max(across, 1e-5)); // gone before it flickers
                float deep = throughEgg(egg, p, ray.xz, climb, at, far), soft = clamp(4.0 * across / egg.width, 0.02, 0.6);
                if (pass == 0)
                {
                    float cover = seen * smoothstep(0.0, soft, deep);
                    if (cover > best) { best = cover; o.cover = cover; o.normal = normalize(at); o.face = vec3(p.x + ray.x * far, climb * far, p.y + ray.z * far); o.tone = egg.tone; }
                    vec2 away = p - egg.middle;
                    o.open = min(o.open, 1.0 - 0.55 * seen * (1.0 - smoothstep(0.42, 0.75, length(away) / egg.width)));
                }
                else o.lit = min(o.lit, 1.0 - seen * smoothstep(0.0, clamp(3.0 * soft, 0.12, 0.8), deep));
            }
        }
    }
    return o;
}
