// The noise and the painted pebbles of local-soil.glsl, copied: that file also declares two textures that a place does not
// bind. sites-check compares both files, function by function, so that one cannot change without the other.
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
            if (mineralTone(id) >= density) continue;
            float size = mineralTone(id + ivec2(71, 13));
            float radius = cell * mix(0.08, 0.23, size * size); // many small ones, few large ones
            vec2 jitter = vec2(mineralTone(id + ivec2(19, 47)), mineralTone(id + ivec2(53, 29)));
            vec2 q = p - (vec2(home + ivec2(x, y)) + 0.25 + 0.5 * jitter) * cell;
            float height = radius * mix(0.35, 0.75, jitter.x);
            if (dot(q, q) > (2.0 * radius + height * reach) * (2.0 * radius + height * reach)) continue;

            float turn = 6.2832 * mineralTone(id + ivec2(5, 83));
            float edge = -1.0;
            vec2 facet = vec2(0.0);
            for (int k = 0; k < 5; k++)
            {
                float angle = turn + 1.2566 * float(k);
                vec2 side = vec2(cos(angle), sin(angle));
                float d = dot(q, side) / (radius * (0.68 + 0.50 * mineralTone(id + ivec2(101 + k, 7))));
                if (d > edge) { edge = d; facet = side; }
            }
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
                s.slope = -facet * 0.55 * smoothstep(0.45, 1.0, edge);
            }
        }
}
