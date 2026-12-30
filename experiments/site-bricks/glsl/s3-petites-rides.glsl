// PROTOTYPE. Small wind ripples in the dust, for the light only: the mesh, the depth, the shadow
// map and what wheels and feet touch stay as they are. Include it after turnedBand and mineralTone.
// What is known: at the landing site today's sand wind blows towards azimuth 288 (285 to 292 in two papers), and small
// Martian ripples are about 8 cm apart (measured at Gale, not at Jezero).
// What is invented: every crest's place, the 5 mm height at most, the lopsided shape and where the ripples gather.
#ifdef SITE_WIND
const vec2 RIPPLE_WIND = SITE_WIND;
#else
const vec2 RIPPLE_WIND = vec2(-0.9511, -0.3090);
#endif
// x east, y south, down the wind
const float RIPPLE_WAVE = 0.085;                 // metres from crest to crest
const float RIPPLE_HALF = 0.0026;                // metres, half the height from trough to crest
const float RIPPLE_CELL = 0.50;                  // at most one pair of loose crest ends in each
const vec2 RIPPLE_SKEW = vec2(-0.42, 0.18);      // steeper down the wind, crests a little sharper than troughs

// Height in -1..1 (x) and its slope per radian (y). phase 0 is about a crest.
vec2 rippleShape(float phase)
{
    float bent = phase + RIPPLE_SKEW.x * cos(phase) - RIPPLE_SKEW.y * sin(phase);
    return vec2(cos(bent), -sin(bent) * (1.0 - RIPPLE_SKEW.x * sin(phase) - RIPPLE_SKEW.y * cos(phase)));
}

// Phase in radians (x), its slope per metre (yz) and 0 at a loose crest end (w). Crests run on from cell to cell: the
// only jumps are whole turns, which no cosine sees.
vec4 ripplePhase(vec2 p)
{
    const float turns = 6.2831853 / RIPPLE_WAVE;
    // Never filtered by distance: a crest that moved when it came nearer would crawl.
    vec3 wide = turnedBand(p, vec2(0.87, 0.50), vec2(41.3, 7.7), 0.0, 1.35);
    vec3 close = turnedBand(p, vec2(0.34, -0.94), vec2(-12.9, 3.3), 0.0, 0.41);
    vec3 phase = turns * (vec3(dot(p, RIPPLE_WIND), RIPPLE_WIND) + 0.190 * wide + 0.046 * close);
    float ends = 1.0;
    ivec2 home = ivec2(floor(p / RIPPLE_CELL));
    for (int y = -1; y <= 1; y++)
        for (int x = -1; x <= 1; x++)
        {
            ivec2 id = home + ivec2(x, y) + ivec2(-1277, 809);
            if (mineralTone(id) > 0.80) continue;
            vec2 at = (vec2(home + ivec2(x, y)) + 0.25 + 0.5 * vec2(mineralTone(id + ivec2(19, 47)), mineralTone(id + ivec2(53, 29)))) * RIPPLE_CELL;
            // Two ends of opposite sign, mostly along the crest. The angle they make at p gains one whole turn across
            // the line between them, and fades to nothing before the loop above stops looking.
            float angle = 0.7 * (mineralTone(id + ivec2(5, 83)) - 0.5);
            vec2 along = vec2(-RIPPLE_WIND.y, RIPPLE_WIND.x);
            vec2 reach = mix(0.05, 0.13, mineralTone(id + ivec2(71, 13))) * (cos(angle) * along + sin(angle) * RIPPLE_WIND);
            vec2 a = p - at - reach, b = p - at + reach;
            float away = length(p - at);
            float keep = 1.0 - smoothstep(0.24, 0.62, away);
            if (keep <= 0.0) continue;
            float aa = max(dot(a, a), 1e-7), bb = max(dot(b, b), 1e-7);
            float turn = atan(a.x * b.y - a.y * b.x, dot(a, b));
            float t = clamp((away - 0.24) / 0.38, 0.0, 1.0);
            vec2 fade = -6.0 * t * (1.0 - t) / 0.38 * (p - at) / max(away, 1e-4);
            float hand = mineralTone(id + ivec2(31, 61)) < 0.5 ? -1.0 : 1.0;
            phase += hand * vec3(keep * turn, keep * (vec2(-b.y, b.x) / bb - vec2(-a.y, a.x) / aa) + turn * fade);
            const float core = 0.0004; // 2 cm across: the crest dies away instead of spinning round its end
            ends *= aa / (aa + core) * bb / (bb + core);
        }
    return vec4(phase, ends);
}

// The ripples at one point: what sandRipples gives back.
vec4 ripplesAt(vec2 p, vec2 dx, vec2 dy, float strength, vec3 toSun)
{
    vec4 phase = ripplePhase(p);
    // How many crests one pixel covers, across the crests: seen along them, they last much farther. Beside a loose end
    // the phase stands still at one point: the plain crests' own count keeps that point from staying behind alone.
    const float turns = 6.2831853 / RIPPLE_WAVE;
    vec2 most = max(abs(vec2(dot(phase.yz, dx), dot(phase.yz, dy))), turns * abs(vec2(dot(RIPPLE_WIND, dx), dot(RIPPLE_WIND, dy))));
    float keep = 1.0 - smoothstep(0.18, 0.50, max(most.x, most.y) / 6.2831853);
    if (SITE_RIPPLE_FAR > 0.0) keep = mix(keep, 1.0 - smoothstep(.08, .26, max(most.x, most.y) / 6.2831853), SITE_RIPPLE_FAR); // under three pixels a crest, they only sparkle
    // Closer crests are lower, so no slope gets steeper than the shape allows.
    float height = RIPPLE_HALF * strength * phase.w * min(1.0, turns / max(length(phase.yz), 1.0));
    vec2 shape = rippleShape(phase.x);

    // Their own shade: does a crest towards the sun stand above the ray?
    vec2 way = toSun.xz / max(length(toSun.xz), 1e-4);
    float climb = toSun.y / max(length(toSun.xz), 1e-4);
    float reach = min(2.0 * height / max(climb, 0.03), 0.8 * RIPPLE_WAVE);
    float over = 0.0; // how far the ray clears the crests, in soft edges; 0 is enough
    for (int k = 1; k <= 5; k++)
    {
        float along = reach * (float(k) - 0.3) / 5.0;
        float other = rippleShape(phase.x + dot(phase.yz, way) * along).x;
        over = min(over, (height * (shape.x - other) + climb * along) / 0.0007);
    }
    float lit = clamp(1.0 + over, 0.0, 1.0);
    return vec4(keep * height * shape.y * phase.yz, -0.05 * keep * strength * phase.w * shape.x, mix(1.0, lit, keep));
}

// Slope to add to the soil's (xy), change of tone (z), share of the sun left by the ripples' own shade (w).
// sandy: 1 in dust, 0 where gravel gathers. dx, dy: how far one pixel goes on the ground.
vec4 sandRipples(vec2 p, vec2 dx, vec2 dy, float sandy, vec3 toSun)
{
    vec4 none = vec4(0.0, 0.0, 0.0, 1.0);
    // Patches, not a carpet: the edges fade over several crests.
    float patches = turnedBand(p, vec2(0.64, 0.77), vec2(-27.1, 15.7), 0.0, 5.9).x
                  + 0.45 * turnedBand(p, vec2(-0.42, 0.91), vec2(9.9, 51.3), 0.0, 1.9).x;
    // Worn: no crest keeps its height for long, and dust has filled some of them.
    float worn = turnedBand(p, vec2(0.55, -0.84), vec2(63.7, 5.3), 0.0, 0.29).x + 0.8 * turnedBand(p, vec2(0.99, 0.14), vec2(-3.9, 71.1), 0.0, 0.83).x;
    float strength = mix(smoothstep(0.35, 0.80, sandy) * smoothstep(0.0, 0.34, patches + 0.16 * worn), smoothstep(0.12, 0.95, sandy) * smoothstep(-0.42, 0.40, patches + 0.16 * worn), SITE_RIPPLE_REACH) * clamp(0.62 + 0.95 * worn, 0.12, 1.0);
    float cycles = max(length(dx), length(dy)) / RIPPLE_WAVE;
    if (strength <= 0.0 || cycles > (SITE_RIPPLE_FAR > 0.0 ? 12.0 : 4.0)) return none;
    // SITE_RIPPLE_FAR  1: far off, a pixel is long on the ground and the crests bend inside it. One look at its middle beats against the pixels
    // and turns as the eye moves: look at four places along it and give back their mean.
    if (SITE_RIPPLE_FAR > 0.0 && cycles > 0.5)
    {
        bool down = dot(dy, dy) > dot(dx, dx);
        vec2 far = down ? dy : dx, part = 0.25 * far;
        vec4 mean = vec4(0.0, 0.0, 0.0, 0.0);
        for (int k = 0; k < 4; k++) mean += 0.25 * ripplesAt(p + (0.25 * float(k) - 0.375) * far, down ? dx : part, down ? part : dy, strength, toSun);
        return vec4(mean.xyz, mean.w - 1.0) * (1.0 - smoothstep(0.10, 0.28, length(far))) + vec4(0.0, 0.0, 0.0, 1.0);
    }
    return ripplesAt(p, dx, dy, strength, toSun);
}
