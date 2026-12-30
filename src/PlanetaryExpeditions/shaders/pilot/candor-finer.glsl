// PROTOTYPE, the second look of Candor. Included after candor-look.glsl, whose noise, ripples, stones and hills it uses.
// READ in two orbital photos, for each pixel: tone and dark sand every 25 cm, the thin dark lines both photos show, and which
// way the layers run. INVENTED: the plates, their joints and the few centimetres between them, the grain and every hue.
// The ground's shape is not touched: heights below only turn the light and lay small shadows.
layout(set=1,binding=1) uniform sampler2DArray finerPhoto; // tone / 2.55, sand, thin dark lines, how clearly the layers show
layout(set=1,binding=2) uniform sampler2DArray finerBeds;  // metres across the layers, metres along them

const vec3 FINER_PALE = vec3(0.520, 0.362, 0.240);  // the lightest beds
const vec3 FINER_WARM = vec3(0.442, 0.244, 0.128);  // beds stained by dust
const vec3 FINER_BROWN = vec3(0.330, 0.218, 0.146); // the greyer, darker ones
const vec3 FINER_DUST = vec3(0.466, 0.274, 0.158);  // what the wind leaves on flat rock

layout(set=1,binding=3) uniform sampler2DArray finerHills;    // tone / 2.55 and sand, every 50 cm over 2 km
layout(set=1,binding=4) uniform sampler2DArray finerMountain; // the same every 25 cm over the mountain

layout(set=1,binding=5) uniform sampler2DArray finerShade;    // share in the shadow of a stone, every 25 cm, past the wide map

// Seen at a low angle a pixel is long and thin on the ground: read the photo several times along it, not once and blurred.
vec4 photoAt(sampler2DArray photo, vec2 at, vec2 dx, vec2 dy, vec2 size)
{
    float x = length(dx * size), y = length(dy * size);
    vec2 far = x > y ? dx : dy;
    float thin = max(min(x, y), max(x, y) / 12.0), taps = clamp(ceil(max(x, y) / max(thin, 1.0)), 1.0, 12.0), lod = log2(max(thin, 1.0));
    vec4 sum = vec4(0.0);
    for (float k = 0.5; k < taps; k += 1.0) sum += textureLod(photo, vec3(at + (k / taps - 0.5) * far, 0.0), lod);
    return sum / taps;
}

// Sun past the wide shadow map: that one ends 60 m from the start.
float farSun(vec2 p, vec2 dx, vec2 dy)
{
    vec4 at = vec4(placeAt(), 1.0);
    float past = smoothstep(0.90, 0.985, max(max(abs(dot(pc.LightX, at)), abs(dot(pc.LightY, at))), 0.0));
    if (past <= 0.0) return 1.0;
    vec2 size = vec2(textureSize(finerShade, 0).xy);
    return 1.0 - past * photoAt(finerShade, (p - PHOTO_FIRST) / SHADE_ACROSS + 0.5 / size, dx / SHADE_ACROSS, dy / SHADE_ACROSS, size).r;
}

// Metres across the layers, and which way that grows, east and south. There is no such number along them, so what is drawn
// out along the layers takes any fixed direction for its other axis: divided by a large stretch, its slant does not show.
struct Beds { float at; vec2 grows; vec2 across; float clear; };
Beds bedsAt(vec2 p)
{
    ivec2 size = textureSize(finerBeds, 0).xy;
    vec2 grid = clamp((p - BEDS_FIRST) / BEDS_STEP, vec2(0.0), vec2(size) - 1.001);
    ivec2 i = ivec2(floor(grid));
    vec2 f = grid - vec2(i);
    float a = texelFetch(finerBeds, ivec3(i, 0), 0).r, b = texelFetch(finerBeds, ivec3(i + ivec2(1, 0), 0), 0).r;
    float c = texelFetch(finerBeds, ivec3(i + ivec2(0, 1), 0), 0).r, d = texelFetch(finerBeds, ivec3(i + ivec2(1, 1), 0), 0).r;
    vec2 grows = vec2(mix(b - a, d - c, f.y), mix(c - a, d - b, f.x)) * BEDS_SPAN / BEDS_STEP;
    float steep = length(grows);
    return Beds(mix(mix(a, b, f.x), mix(c, d, f.x), f.y) * BEDS_SPAN, grows, grows / max(steep, 1e-3), smoothstep(0.15, 0.55, steep));
}

vec3 bedBand(Beds beds, vec2 p, float stretch, vec2 shift, float footprint, float cell)
{
    const vec2 other = vec2(0.6, 0.8);
    vec3 band = slopedBand(vec2(dot(p, other) / stretch, beds.at) + shift, footprint, cell);
    return vec3(band.x, band.y / stretch * other + band.z * beds.grows);
}

// Broken rock: angular pieces, each at its own height. A higher neighbour lays its shadow on this one.
struct Piece
{
    float edge;    // metres to the nearest joint
    vec2 outward;  // across it, east and south
    float tone;    // the piece's own, 0 to 1
    float high;    // metres above or below the others
    vec2 lean;
    float shade;   // 0 in the sun, 1 in a neighbour's shadow
    float shut;    // how much the walls around hide of the sky
    float inner;   // 1 where the nearest joint only cuts a block, 0 between two blocks
};
// Layers that end one after the other make low steps: pieces go down across them, then up again by the height of a step.
const float LEDGE_RUN = 3.1; // metres from one step to the next
float pieceHigh(ivec2 id, float relief, float layer, float step_)
{
    float h = mineralTone(id + ivec2(389, 57)), row = layer / LEDGE_RUN;
    return relief * (2.0 * h - 1.0 - 1.1 * step(0.93, 1.0 - h)) + step_ * (0.5 - fract(row)) * (0.35 + 1.3 * mineralTone(ivec2(int(floor(row)), 733)));
}
// Rock breaks into blocks first, then some blocks break again: joints of one size everywhere look like tiles. A block takes
// one to four pieces side by side, two rows out of step with the next two. Half the blocks stay whole.
struct Block { ivec2 key; vec2 middle; bool whole; };
Block blockOf(ivec2 id)
{
    int row = id.y >> 1, run = id.x + int(5.0 * mineralTone(ivec2(row, 5171))), five = int(floor(float(run) / 5.0)), part = run - 5 * five;
    int which = part < 2 ? 0 : part < 3 ? 1 : 2, first = which == 0 ? 0 : which == 1 ? 2 : 3, count = which == 1 ? 1 : 2;
    ivec2 key = ivec2(3 * five + which, row);
    vec2 middle = vec2(id) + vec2(float(first - part) + 0.5 * float(count), 1.0 - float(id.y & 1));
    if (mineralTone(key + ivec2(907, 271)) < 0.35) return Block(ivec2(key.x + 7919, id.y), vec2(middle.x, float(id.y) + 0.5), mineralTone(key + ivec2(id.y, 83)) < 0.5);
    return Block(key, middle, mineralTone(key + ivec2(17, 643)) < 0.5);
}
// Longer along the layers than across them: distances are squeezed along them by the stretch before pieces share the ground.
Piece pieceAt(vec2 p, vec2 across, float stretch, float cell, ivec2 salt, float relief, float gap, float layer, vec2 grows, float step_, vec2 sun, float reach, vec2 dx, vec2 dy, bool blocks)
{
    vec2 along = vec2(-across.y, across.x) / stretch, q = p / cell;
    ivec2 home = ivec2(floor(q)), owner = home;
    vec2 to = vec2(9.0), middle = vec2(0.0);
    float first = 99.0;
    for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++)
    {
        ivec2 id = home + ivec2(x, y);
        vec2 away = vec2(id) + 0.5 + 0.90 * (vec2(mineralTone(id + ivec2(619, 23) + salt), mineralTone(id + ivec2(37, 811) + salt)) - 0.5) - q;
        vec2 flat_ = away;
        away = vec2(dot(away, along), dot(away, across));
        float d = dot(away, away);
        if (d < first) { first = d; to = away; owner = id; middle = flat_; }
    }
    Piece piece;
    piece.inner = 0.0;
    Block mine = Block(owner, vec2(owner) + 0.5, false);
    if (blocks) mine = blockOf(owner);
    ivec2 as = mine.whole ? mine.key : owner;
    piece.edge = 9.0;
    piece.outward = vec2(0.0);
    piece.tone = mix(mineralTone(as + ivec2(211, 97) + salt), mineralTone(mine.key + ivec2(311, 59)), blocks ? 0.55 : 0.0);
    piece.high = blocks ? 0.75 * pieceHigh(mine.key + salt, relief, layer + cell * dot(grows, mine.middle - q), step_) + (mine.whole ? 0.0 : 0.30 * pieceHigh(owner + salt, relief, 0.0, 0.0)) : pieceHigh(owner + salt, relief, layer + cell * dot(grows, middle), step_);
    piece.lean = vec2(mineralTone(as + ivec2(7, 401) + salt), mineralTone(as + ivec2(503, 11) + salt)) - 0.5;
    piece.shade = 0.0;
    piece.shut = 0.0;
    for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++)
    {
        if (x == 0 && y == 0 || abs(x * y) == 4) continue;
        ivec2 id = owner + ivec2(x, y);
        Block other = Block(id, vec2(0.0), false);
        if (blocks) other = blockOf(id);
        bool same = blocks && other.key == mine.key;
        if (same && mine.whole) continue;
        vec2 away = vec2(id) + 0.5 + 0.90 * (vec2(mineralTone(id + ivec2(619, 23) + salt), mineralTone(id + ivec2(37, 811) + salt)) - 0.5) - q;
        float there = layer + cell * dot(grows, away);
        away = vec2(dot(away, along), dot(away, across));
        vec2 m = normalize(away - to), n = m.x * along + m.y * across;
        float metre = length(n), d = dot(0.5 * (away + to), m) / metre * cell;
        n /= metre;
        if (d < piece.edge) { piece.edge = d; piece.outward = n; piece.inner = same ? 1.0 : 0.0; }
        if (d > 0.25) continue;
        float drop = (blocks ? 0.75 * pieceHigh(other.key + salt, relief, layer + cell * dot(grows, other.middle - q), step_) + (other.whole ? 0.0 : 0.30 * pieceHigh(id + salt, relief, 0.0, 0.0)) : pieceHigh(id + salt, relief, there, step_)) - piece.high;
        if (drop <= 0.0) continue;
        float wall = d + gap, towards = dot(n, sun), blur = 0.004 + 1.2 * (abs(dot(n, dx)) + abs(dot(n, dy)));
        if (towards > 0.03) piece.shade = max(piece.shade, 1.0 - smoothstep(-blur, blur + 0.12 * drop * reach * towards, wall - drop * reach * towards));
        float across_ = abs(dot(n, dx)) + abs(dot(n, dy));
        piece.shut = max(piece.shut, drop / (drop + 1.2 * (wall + 0.8 * across_)));
    }
    return piece;
}

// Small stones without a mesh, 1 to 9 cm: each is a small block with flat breaks, set in the ground, met by the eye's ray, so that it hides what
// lies behind it, and by the sun's, so that it lays a shadow. After SITE_GRAVEL of the site bricks, written
// again here because that code reads textures Candor does not have. How many there are is CHOSEN; nothing feels them.
vec3 viewRay(vec2 screen); // in mars-atmosphere.glsl, which comes later
struct Pebble { float cover; float tone; vec3 normal; float lit; };
Pebble gravelAt(vec2 p, float footprint, float litter, vec3 toSun)
{
    Pebble found = Pebble(0.0, 0.5, vec3(0.0, 1.0, 0.0), 1.0);
    vec3 toEye = -normalize(viewRay(gl_FragCoord.xy / pc.Viewport));
    toEye.y = max(toEye.y, 0.02);
    toEye = normalize(vec3(toEye.x, max(toEye.y, 0.38 * length(toEye.xz)), toEye.z)); // very flat rays would need stones from far cells
    float best = 0.0;
    for (int kind = 0; kind < 3; kind++)
    {
        float cell = kind == 0 ? 0.085 : kind == 1 ? 0.17 : 0.36, keep = 1.0 - smoothstep(0.035, 0.11, footprint / cell);
        if (keep <= 0.0) continue;
        ivec2 home = ivec2(floor(p / cell)), salt = ivec2(911, 377) * (kind + 1);
        for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++)
        {
            ivec2 id = home + ivec2(x, y) + salt;
            float drawn = mineralTone(id);
            if (drawn >= litter * (kind == 2 ? 0.34 : 0.62)) continue;
            float size = mineralTone(id + ivec2(71, 13)), turn = 6.2832 * mineralTone(id + ivec2(5, 83));
            float wide = cell * mix(0.065, 0.135, size * size); // half its width
            vec3 half_ = wide * vec3(1.0, mix(0.35, 0.85, mineralTone(id + ivec2(41, 17))), mix(0.55, 1.0, mineralTone(id + ivec2(23, 59))));
            vec2 off = p - (vec2(home + ivec2(x, y)) + 0.22 + 0.56 * vec2(mineralTone(id + ivec2(19, 47)), mineralTone(id + ivec2(53, 29)))) * cell;
            float s = sin(turn), c = cos(turn);
            mat3 to = mat3(c, 0.0, -s, 0.0, 1.0, 0.0, s, 0.0, c); // the stone's own axes
            vec3 at = to * vec3(off.x, 0.0, off.y) / half_, eye = to * toEye / half_, sun = to * toSun / half_;
            float a = dot(eye, eye), b = dot(at, eye);
            float a2 = dot(sun, sun), b2 = dot(at, sun), most = dot(at, at) - 1.7;
            bool mayHide = b * b > a * most, mayShade = b2 * b2 > a2 * most;
            if (!mayHide && !mayShade) continue;
            // A block cut by eight breaks. Going up a ray, it is left through the nearest break that faces up the ray.
            vec2 seen = vec2(0.0, 9.0), lit = vec2(0.0, 9.0);
            vec3 out_ = vec3(0.0, 1.0, 0.0);
            for (int f = 0; f < 8; f++)
            {
                vec3 h = vec3(mineralTone(id + ivec2(3 + f, 9)), mineralTone(id + ivec2(8, 2 + f)), mineralTone(id + ivec2(6 + f, 6 - f))) - 0.5;
                float round_ = 6.2832 * (float(f) + 0.7 * h.x) / 5.0;
                vec3 way = f < 5 ? vec3(cos(round_), 0.25 + 0.9 * h.y, sin(round_)) : f < 7 ? vec3(f == 5 ? 0.8 : -0.8, 0.9 + 0.5 * h.y, 1.4 * h.z) : vec3(0.7 * h.x, 1.0, 0.7 * h.z);
                way = normalize(way);
                float room = (f < 5 ? 0.80 : 0.74) + 0.34 * h.z - dot(way, at), up = dot(way, eye), sunUp = dot(way, sun);
                if (up > 1e-4) { if (room / up < seen.y) { seen.y = room / up; out_ = way; } } else seen.x = max(seen.x, up < -1e-4 ? room / up : room < 0.0 ? 9.0 : 0.0);
                if (sunUp > 1e-4) lit.y = min(lit.y, room / sunUp); else lit.x = max(lit.x, sunUp < -1e-4 ? room / sunUp : room < 0.0 ? 9.0 : 0.0);
            }
            float thick = (seen.y - seen.x) * sqrt(a) * wide / max(footprint, 1e-4);
            if (mayHide && thick > 0.0)
            {
                if (seen.y > best)
                {
                    best = seen.y;
                    found.normal = normalize(transpose(to) * (out_ / half_));
                    found.tone = mineralTone(id + ivec2(31, 61));
                    found.cover = keep * min(1.0, 0.6 * thick);
                }
            }
            else if (mayShade && lit.y > lit.x) found.lit = min(found.lit, 1.0 - 0.9 * keep * min(1.0, 2.0 * wide / footprint) * smoothstep(0.0, 0.25 + 0.6 * footprint / wide, (lit.y - lit.x) * sqrt(a2)));
        }
    }
    found.lit = mix(found.lit, 1.0, found.cover);
    return found;
}

// Noise with firm edges: patches, not clouds.
float crisp(float x) { return 2.0 * smoothstep(-0.16, 0.16, x) - 1.0; }

// Coarse grit, a few millimetres to a centimetre and a half: at most one grain a cell, light or dark. x: tone, yz: slope.
vec3 gritAt(vec2 p, float cell, float footprint, float share, ivec2 salt)
{
    float keep = 1.0 - smoothstep(0.10, 0.34, footprint / cell);
    if (keep <= 0.0) return vec3(0.0);
    ivec2 id = ivec2(floor(p / cell)) + salt;
    float drawn = mineralTone(id);
    if (drawn > share) return vec3(0.0);
    vec2 off = fract(p / cell) - 0.5 - 0.44 * (vec2(mineralTone(id + ivec2(3, 71)), mineralTone(id + ivec2(59, 5))) - 0.5);
    float size = mix(0.12, 0.27, mineralTone(id + ivec2(13, 29))), far = length(off * vec2(1.0, mix(1.0, 1.5, mineralTone(id + ivec2(37, 2))))) / size;
    float edge = clamp(0.7 * footprint / (cell * size), 0.08, 1.0), cover = keep * (1.0 - smoothstep(1.0 - edge, 1.0 + edge, far));
    return cover * vec3(mineralTone(id + ivec2(91, 47)) - 0.42, -1.1 * off / size);
}

vec3 finerGround(vec3 n, vec3 toSun, float light, float lift, float sky)
{
    vec2 p = vPos.xz;
    vec3 wideDx = dFdx(vPos), wideDy = dFdy(vPos);
    vec2 dx = wideDx.xz, dy = wideDy.xz;
    float footprint = max(length(dx), length(dy));
    // Noise without a direction, for what has none: dust, grit, sand.
    vec3 b13 = turnedBand(p, vec2(0.80, 0.60), vec2(17.3, -5.9), footprint, 9.0);
    vec3 b4 = turnedBand(p, vec2(0.96, 0.28), vec2(-8.7, 23.1), footprint, 2.7);
    vec3 b1 = turnedBand(p, vec2(0.28, 0.96), vec2(3.1, -41.7), footprint, 0.83);
    vec3 b05 = turnedBand(p, vec2(0.92, 0.39), vec2(7.7, 2.9), footprint, 0.31);
    vec3 b02 = turnedBand(p, vec2(0.45, 0.89), vec2(-3.3, 9.1), footprint, 0.12);
    vec3 b006 = turnedBand(p, vec2(-0.71, 0.70), vec2(5.9, 1.7), footprint, 0.043);
    vec3 b002 = turnedBand(p, vec2(0.17, 0.98), vec2(2.3, -6.1), footprint, 0.016);
    vec3 b0007 = turnedBand(p, vec2(0.77, 0.64), vec2(9.4, 4.6), footprint, 0.006);

    // The photo, its 25 cm squares broken up by a few centimetres of noise.
    vec2 size = vec2(textureSize(finerPhoto, 0).xy);
    vec2 look = ((p + 0.16 * vec2(b05.x, b02.x) - PHOTO_FIRST) / PHOTO_STEP + 0.5) / size;
    vec4 photo = photoAt(finerPhoto, look, dx / (PHOTO_STEP * size), dy / (PHOTO_STEP * size), size);
    float tone = photo.r * 2.55, sandShare = photo.g, line = photo.b;
    float wideTone = textureLod(finerPhoto, vec3(look, 0.0), 4.0).r * 2.55; // the mean over about 4 m
    tone = clamp(wideTone + 1.55 * (tone - wideTone), 0.2, 2.4);
    float dune = smoothstep(0.80, 0.97, sandShare);

    Beds beds = bedsAt(p);
    vec2 sunFlat = toSun.xz / max(length(toSun.xz), 1e-4);
    float reach = min(length(toSun.xz) / max(toSun.y, 0.05), 3.0);

    // Plates and the smaller pieces some of them broke into. Joints wander by a few centimetres, never by a round bend.
    float seenPlate = 1.0 - smoothstep(0.14, 0.42, footprint), seenChip = 1.0 - smoothstep(0.035, 0.12, footprint);
    float broken = smoothstep(-0.34, 0.30, b13.x + 0.7 * turnedBand(p, vec2(0.71, -0.70), vec2(53.1, 8.8), 0.0, 5.3).x + 0.35 * b1.x);
    // Elsewhere the rock is whole, or dust hides its joints.
    float whole = smoothstep(0.02, 0.34, turnedBand(p, vec2(0.20, 0.98), vec2(-71.3, 35.8), 0.0, 6.1).x + 0.55 * b4.x - 0.25 * b13.x);
    float jointed = 1.0 - whole;
    vec2 ragged = vec2(0.070 * b05.x + 0.036 * b02.x + 0.012 * b006.x, 0.10 * b05.x * (b1.x + 0.3) + 0.036 * (b006.x - b02.x));
    vec2 at = p + ragged + 0.005 * vec2(b002.x, -b002.x);
    float longer = mix(1.0, 1.45, beds.clear);
    Piece plate = Piece(9.0, vec2(0.0), 0.5, 0.0, vec2(0.0), 0.0, 0.0, 0.0), chip = plate;
    float gapPlate = jointed * mix(0.001, 0.026, broken * broken) * (0.25 + 1.6 * clamp(0.5 + 1.7 * b05.x + 0.6 * b1.x, 0.0, 1.0)), gapChip = 0.003;
    if (seenPlate > 0.0) plate = pieceAt(at, beds.across, longer, 0.74, ivec2(0), jointed * mix(0.010, 0.042, broken), gapPlate, beds.at + 1.6 * turnedBand(p, vec2(0.6, 0.8), vec2(4.4, 61.0), 0.0, 7.7).x, beds.grows, 0.085 * beds.clear * jointed * clamp(0.6 + 1.6 * b13.x + 1.2 * b4.x, 0.0, 1.0), sunFlat, reach, dx, dy, true);
    gapPlate *= mix(1.0, 0.32, plate.inner);
    float split = jointed * seenChip * smoothstep(0.50, 0.62, plate.tone + 0.35 * (broken - 0.5));
    if (split > 0.0) chip = pieceAt(at + 3.7, beds.across, longer, 0.26, ivec2(91, 7), 0.013 * split, gapChip, 0.0, vec2(0.0), 0.0, sunFlat, reach, dx, dy, false);
    float thinPlate = abs(dot(plate.outward, dx)) + abs(dot(plate.outward, dy)), thinChip = abs(dot(chip.outward, dx)) + abs(dot(chip.outward, dy));

    // Thin beds, along the layers the photos show: ledges of a centimetre or two, and finer leaves on them.
    vec3 r0 = bedBand(beds, p, 9.0, vec2(3.7, 12.1), footprint, 0.62), r1 = bedBand(beds, p, 7.0, vec2(-7.3, 4.4), footprint, 0.21);
    vec3 r2 = bedBand(beds, p, 6.0, vec2(1.9, -8.6), footprint, 0.070), r3 = bedBand(beds, p, 5.0, vec2(8.1, 2.2), footprint, 0.024);
    float leafy = photo.a * smoothstep(-0.30, 0.25, b4.x + 0.5 * b1.x);

    // Heights, in metres: the rock's top, and the sand's. Where sand stands higher, it hides the rock.
    float top = seenPlate * plate.high + chip.high + 0.030 * r0.x + 0.014 * r1.x + 0.030 * b05.x + 0.014 * b02.x + 0.005 * b006.x - 0.070 * line;
    float level = -0.034 + 0.022 * smoothstep(0.03, 0.25, footprint) + 0.140 * (sandShare - 0.22) + 0.16 * (wideTone - tone) / wideTone + 0.040 * b1.x + 0.028 * b4.x + 0.10 * dune; // darker than around it: sand lies there
    // Against a wall of rock the wind leaves more of it, so a joint's side is never a clean line.
    float pocket = (1.0 - dune) * (1.0 - smoothstep(0.02, 0.2, footprint));
    level += pocket * (0.020 * exp(-min(plate.edge, 2.0) / (0.05 + thinPlate)) * 0.05 / (0.05 + thinPlate) * step(plate.edge, 5.0) * clamp(0.5 + 1.6 * b05.x + 1.2 * b1.x, 0.0, 1.3) + 0.010 * crisp(b02.x) + 0.004 * crisp(b006.x));
    float soft = 0.004 + 0.10 * min(thinPlate, 0.25) * seenPlate + 0.010 * (1.0 - seenPlate) + 0.03 * smoothstep(0.02, 0.3, footprint);
    float sand = smoothstep(-soft, soft, level - top);
    float jointPlate = seenPlate * smoothstep(0.0, 0.3, jointed) * (1.0 - smoothstep(gapPlate - 0.7 * thinPlate, gapPlate + 0.003 + 1.4 * thinPlate, plate.edge)) * min(1.0, 1.6 * gapPlate / max(thinPlate, 1e-4));
    float jointChip = split * (1.0 - smoothstep(gapChip - 0.7 * thinChip, gapChip + 0.003 + 1.4 * thinChip, chip.edge)) * min(1.0, 1.6 * gapChip / max(thinChip, 1e-4));
    float joint = max(jointPlate, jointChip) * (1.0 - sand);
    // What lies in a joint is below both sides: the side towards the sun shades it.
    float deep = 0.006 + 0.024 * broken;
    float own = joint * (1.0 - smoothstep(0.6, 1.1, 2.0 * gapPlate / (deep * reach))) * (1.0 - 0.6 * smoothstep(0.02, 0.10, thinPlate));
    sand = max(sand, max(dune, 0.9 * joint));
    float bare = 1.0 - sand;
    float shade = max(max(seenPlate * plate.shade, split * chip.shade) * (1.0 - 0.75 * smoothstep(0.0, 0.03, level - top)), 0.7 * own) * (1.0 - dune);
    float shut = max(max(0.55 * seenPlate * plate.shut, 0.45 * split * chip.shut) * (1.0 - 0.6 * sand), 0.45 * joint) * (1.0 - dune);

    // Hues: each bed its own, each plate a little apart from its neighbours, dust where the rock lies flat.
    float bedHue = 1.25 * bedBand(beds, p, 14.0, vec2(21.7, -3.3), footprint, 2.9).x + 1.0 * bedBand(beds, p, 11.0, vec2(-4.1, 9.7), footprint, 0.88).x + 0.35 * r1.x;
    float hue = bedHue + 0.70 * seenPlate * jointed * (plate.tone - 0.5) + 0.35 * split * (chip.tone - 0.5) + 0.55 * b4.x + 0.4 * b13.x;
    vec3 rock = mix(mix(CANDOR_ROCK, FINER_BROWN, smoothstep(0.02, 0.62, -hue)), FINER_PALE, smoothstep(0.02, 0.60, hue));
    rock = mix(rock, FINER_WARM, 0.75 * smoothstep(-0.10, 0.45, 0.9 * b13.x + 0.6 * b1.x + 0.5 * r0.x));
    rock *= mix(1.0, tone, 1.05) * (1.0 + 0.09 * b1.x + 0.07 * b05.x + 0.05 * b02.x + 0.05 * crisp(b02.x) * b05.x * 2.0 + 0.10 * b006.x + 0.045 * crisp(b006.x + 0.5 * b02.x) + 0.20 * b002.x + 0.20 * b0007.x + leafy * (0.12 * r1.x + 0.20 * r2.x + 0.22 * r3.x));
    rock *= 1.0 + 0.22 * seenPlate * jointed * (plate.tone - 0.5) + 0.14 * split * (chip.tone - 0.5);
    float dust = smoothstep(-0.05, 0.50, 0.8 * b13.x + 0.9 * b4.x + 0.6 * b05.x + 0.35 * b02.x) * (1.0 - 0.5 * leafy);
    rock = mix(rock, FINER_DUST * mix(1.0, tone, 0.9) * (1.0 + 0.10 * b002.x + 0.14 * b0007.x), 0.55 * dust);

    vec2 slope = bare * (0.026 * r0.yz + leafy * (0.017 * r1.yz + 0.0085 * r2.yz + 0.0034 * r3.yz) + (1.0 - 0.5 * dust) * (0.036 * b1.yz + 0.036 * b05.yz + 0.026 * b02.yz + 0.0105 * b006.yz + 0.0036 * b002.yz + 0.0013 * b0007.yz));
    vec2 lean = seenPlate * jointed * mix(0.05, 0.13, broken) * plate.lean + split * 0.13 * chip.lean;
    // A broken edge is steep over a centimetre or two; its corner is chipped, not rounded.
    float rimPlate = seenPlate * jointed * (1.0 - smoothstep(gapPlate + 0.002, gapPlate + 0.020 + thinPlate, plate.edge)) * smoothstep(-0.012, 0.012, plate.high) * min(1.0, 0.012 / max(thinPlate, 1e-4)), rimChip = split * (1.0 - smoothstep(gapChip + 0.001, gapChip + 0.011 + thinChip, chip.edge)) * min(1.0, 0.007 / max(thinChip, 1e-4));
    lean -= 0.75 * rimPlate * plate.outward + 0.50 * rimChip * chip.outward;
    slope += bare * lean;

    // Sand, as in the first look: small ripples riding on larger ones, on real dunes and in pockets wide enough.
    float open0 = clamp(vColor.g / 0.22, 0.0, 1.0);
    float rippled = (1.0 - joint) * max(dune, 0.55 * smoothstep(0.010, 0.045, level - top)) * smoothstep(0.50, 0.95, open0) * (1.0 - smoothstep(0.38, 0.60, length(n.xz) / max(n.y, 0.1)));
    float patchy = clamp(0.55 + 1.5 * b13.x + 1.3 * b4.x, 0.0, 1.0), patchyLarge = clamp(0.62 + 1.6 * turnedBand(p, vec2(0.45, -0.89), vec2(-31.0, 14.0), 0.0, 6.3).x - 0.7 * b13.x, 0.0, 1.0);
    vec3 large = vec3(0.0), small = vec3(0.0);
    if (rippled > 0.0)
    {
        large = patchyLarge * windRipples(p, dx, dy, 0.74, 0.016, 0.62, vec2(23.0, -9.0));
        small = mix(0.25, 1.0, patchy) * (0.75 + 0.25 * large.z) * windRipples(p + 0.03 * large.xy, dx, dy, 0.092, 0.0030, 0.50, vec2(5.0, 13.0));
    }
    vec3 grains = CANDOR_SAND * mix(1.0, clamp(tone / 0.75, 0.6, 1.7), 0.70) * (1.0 + 0.10 * b4.x + 0.10 * b1.x + 0.10 * b02.x + 0.16 * b002.x + 0.26 * b0007.x);
    // A thin pocket on rock is part dust: paler and redder than a dune.
    grains = mix(grains, 0.62 * FINER_DUST * mix(1.0, tone, 0.6), (1.0 - dune) * (1.0 - smoothstep(0.35, 0.8, sandShare)) * (0.30 + 0.5 * clamp(0.5 + 1.2 * b1.x, 0.0, 1.0)));
    // Never sorted like a dune's: crumbs of the rock, darker grit left behind by the wind, thin places where rock shows.
    float mixed = 1.0 - dune;
    vec3 crumbs = mix(FINER_DUST, CANDOR_ROCK, clamp(0.5 + 1.4 * b006.x, 0.0, 1.0)) * mix(1.0, tone, 0.6);
    grains = mix(grains, 0.86 * crumbs, mixed * clamp(0.22 + 0.30 * crisp(b05.x + 0.5 * b02.x) + 0.16 * crisp(b006.x) + 0.10 * crisp(b002.x), 0.0, 0.75));
    grains *= 1.0 + mixed * (0.10 * crisp(b02.x) * crisp(b1.x) + 0.12 * crisp(b006.x) + 0.12 * crisp(b002.x) + 0.10 * b0007.x);
    float gritty = clamp(0.40 + 1.1 * b1.x + 0.9 * b05.x, 0.05, 0.85);
    vec3 grit = gritAt(p, 0.031, footprint, 0.55 * gritty, ivec2(17, 5)) , grit2 = gritAt(p, 0.013, footprint, 0.75 * gritty, ivec2(5, 111));
    if (grit.x == 0.0 && grit.y == 0.0) grit = grit2;
    grit *= mix(0.45, 1.0, sand) * mixed;
    float thinCover = mixed * (1.0 - smoothstep(0.0, 0.030, level - top));
    grains = mix(grains, rock * 0.90, 0.55 * thinCover * smoothstep(-0.1, 0.2, b006.x + 0.7 * b002.x));
    grains *= 1.0 + rippled * (0.05 * small.z + 0.07 * large.z);
    slope += sand * (rippled * (small.xy + large.xy) + (1.0 - dune) * (0.0045 * b1.yz + 0.016 * b05.yz + 0.012 * b02.yz) + mix(0.0085, 0.0030, dune) * b006.yz + mix(0.0036, 0.0012, dune) * b002.yz + mix(0.0014, 0.0008, dune) * b0007.yz);
    vec3 soil = mix(rock, grains, sand) * (1.0 + 0.95 * grit.x);
    slope -= 0.55 * grit.yz;

    // Gravel and chips too small for a mesh: thicker in joints, at the foot of stones and where the rock broke.
    float clump = clamp(0.5 + 1.9 * b05.x + 1.4 * b4.x, 0.0, 1.0), litter = clamp(0.05 + 0.42 * clump * clump + 0.9 * b1.x + 0.6 * b05.x + 0.25 * broken + 0.45 * joint + 1.2 * (1.0 - open0), 0.0, 1.0) * (1.0 - 0.80 * smoothstep(0.4, 0.9, sandShare));
    litter = clamp(litter + 0.30 * sand * mixed * clamp(0.6 + 1.5 * b1.x, 0.0, 1.0), 0.0, 1.0);
    Pebble pebble = gravelAt(p, footprint, litter, toSun);
    if (pebble.cover > 0.0)
    {
        vec3 hues = mix(mix(FINER_BROWN * 0.78, CANDOR_DARK * 1.3, dune), FINER_PALE * 0.92, smoothstep(0.25, 0.80, pebble.tone)) * (0.80 + 0.30 * pebble.tone) * (1.0 + 0.25 * b002.x + 0.25 * b0007.x);
        soil = mix(soil, hues, pebble.cover);
        slope *= 1.0 - 0.9 * pebble.cover;
        shade *= 1.0 - 0.7 * pebble.cover;
        shut *= 1.0 - 0.7 * pebble.cover;
    }
    light *= pebble.lit * (1.0 - 0.94 * shade);

    vec3 normal = normalize(mix(normalize(n - vec3(slope.x, 0.0, slope.y)), pebble.normal, pebble.cover));
    float open = open0 * (1.0 - shut);
    // The photo already holds the shade of all this, seen from above: give it back where it is drawn.
    soil *= 1.0 + 0.10 * seenPlate * bare;
    return soil * (CANDOR_FILL * CANDOR_SKYLIGHT * sky * open + lift + mix(0.75, 1.1, open) * light * max(dot(normal, toSun), 0.0));
}

// A stone of the second look: flat broken faces. vColor: brightness, height from the ground (0) to the top (1), 3 for a slab.
vec3 finerStone(vec3 n, vec3 toSun, float light, float lift)
{
    vec3 wideDx = dFdx(vPos), wideDy = dFdy(vPos);
    float foot3 = max(length(wideDx), length(wideDy)), seed = vColor.r, high = vColor.g, slab = step(2.5, vColor.b);
    vec3 at = vPos + 40.0 * seed;
    vec4 broad = roughness(at, 0.31, foot3), mid = roughness(at + 9.0, 0.105, foot3), rough = roughness(at, 0.037, foot3), fine = roughness(at, 0.0125, foot3), grit = roughness(at, 0.0045, foot3);
    vec3 bump = 0.020 * broad.yzw + 0.0125 * mid.yzw + 0.0062 * rough.yzw + 0.0024 * fine.yzw + 0.0008 * grit.yzw;
    // Pits: only the hollows of one noise count.
    float pit = smoothstep(0.16, 0.36, -rough.x) * smoothstep(-0.1, 0.25, mid.x);
    bump += 0.010 * pit * rough.yzw;
    // Beds of a slab: thin, level with it, some eaten back.
    float layered = max(slab, 0.35) * smoothstep(0.10, 0.45, seed);
    vec4 thick = roughness(vec3(at.x * 0.10, at.y + 0.05 * broad.x, at.z * 0.10), 0.046, foot3), thin = roughness(vec3(at.x * 0.09, at.y + 0.04 * broad.x + 3.0, at.z * 0.09), 0.0145, foot3);
    float wall = 1.0 - smoothstep(0.45, 0.85, abs(n.y));
    bump += layered * wall * vec3(0.10, 1.0, 0.10) * (0.0150 * thick.yzw + 0.0034 * thin.yzw);
    bump -= n * dot(bump, n);
    vec3 normal = normalize(n - bump);
    float hue = seed + 0.55 * broad.x + 0.35 * layered * thick.x;
    vec3 bare = mix(CANDOR_DARK * 1.12, FINER_BROWN, smoothstep(0.05, 0.40, hue));
    bare = mix(bare, CANDOR_ROCK, smoothstep(0.35, 0.62, hue));
    bare = mix(bare, FINER_PALE, smoothstep(0.60, 1.05, hue));
    bare *= 1.0 + 0.24 * broad.x + 0.22 * mid.x + 0.24 * rough.x + 0.24 * fine.x + 0.20 * grit.x + layered * wall * (0.34 * thick.x + 0.26 * thin.x) - 0.28 * pit;
    // Dust on what faces up, sand at the foot: more on dark ground than on rock, as the stones' own hue tells.
    float dusty = 0.62 * smoothstep(0.62, 0.98, normal.y + 0.45 * mid.x + 0.30 * rough.x);
    float foot = 1.0 - smoothstep(0.0, 0.16, high + 0.16 * mid.x + 0.10 * rough.x);
    vec3 material = mix(bare, FINER_DUST * (1.0 + 0.2 * fine.x + 0.2 * grit.x), dusty * (0.55 + 0.45 * seed));
    material = mix(material, mix(CANDOR_SAND, FINER_DUST, 0.45), 0.60 * foot);
    float open = mix(0.38, 1.0, smoothstep(0.0, 0.40, high)) * (1.0 - 0.35 * pit);
    float up = 0.5 + 0.5 * normal.y;
    vec3 bounced = CANDOR_ROCK * 0.6 * (1.0 - up) * 0.75 * (CANDOR_FILL + 1.1 * toSun.y);
    float facing = max(dot(normal, toSun), 0.0);
    facing = mix(facing, sqrt(facing) * 0.80, 0.25);
    return material * ((CANDOR_FILL * CANDOR_SKYLIGHT * up + lift) * open + bounced * open + 1.1 * light * facing);
}

// The hills past the tile. MEASURED: relief at 1 m where the producer has any, tone and sand every 25 or 50 cm. DEDUCED from
// the photo's shades: crags of 2 to 14 m, above all on the mountain's near side, where the producer's relief is only a fill.
// INVENTED: hues, and what is finer than the photo.
const float MOUNTAIN_CONTRAST = 1.9; // chosen by eye; the ground near the start has 1.55
vec3 finerHill(vec3 n, vec3 toSun, float sky)
{
    float tone = vColor.r / 0.42, crag = clamp(-vColor.g / 0.22 - 0.05, 0.0, 1.0), sand = 1.0 - vColor.b / 0.13;
    vec3 wideDx = dFdx(vPos), wideDy = dFdy(vPos);
    float foot3 = max(length(wideDx), length(wideDy));
    vec4 a = roughness(vPos, 2.9, foot3), b = roughness(vPos + 11.0, 1.1, foot3), c = roughness(vPos - 7.0, 0.42, foot3), d = roughness(vPos + 3.0, 0.16, foot3);
    vec2 p = vPos.xz + 0.22 * vec2(c.x, d.x);
    vec2 near = (p - MOUNTAIN_AT.xy) / MOUNTAIN_AT.z + 0.5, far = (p - HILLS_AT.xy) / HILLS_AT.z + 0.5;
    float inNear = smoothstep(0.0, 60.0, min(min(near.x, near.y), min(MOUNTAIN_AT.w - near.x, MOUNTAIN_AT.w - near.y))), inFar = smoothstep(0.0, 60.0, min(min(far.x, far.y), min(HILLS_AT.w - far.x, HILLS_AT.w - far.y)));
    vec2 seen = vec2(tone, sand);
    if (inFar > 0.0 && inNear < 1.0) seen = mix(seen, photoAt(finerHills, far / HILLS_AT.w, wideDx.xz / (HILLS_AT.z * HILLS_AT.w), wideDy.xz / (HILLS_AT.z * HILLS_AT.w), vec2(HILLS_AT.w)).rg * vec2(2.55, 1.0), inFar);
    if (inNear > 0.0) seen = mix(seen, photoAt(finerMountain, near / MOUNTAIN_AT.w, wideDx.xz / (MOUNTAIN_AT.z * MOUNTAIN_AT.w), wideDy.xz / (MOUNTAIN_AT.z * MOUNTAIN_AT.w), vec2(MOUNTAIN_AT.w)).rg * vec2(2.55, 1.0), inNear);
    // The dust in the air took contrast from the photo: what stands out over a few metres, blocks and runnels, gets some of it back.
    vec2 broad = vec2(seen.x);
    if (inFar > 0.0) broad.x = mix(broad.x, textureLod(finerHills, vec3(far / HILLS_AT.w, 0.0), 4.0).r * 2.55, inFar);
    if (inNear > 0.0) broad.x = mix(broad.x, textureLod(finerMountain, vec3(near / MOUNTAIN_AT.w, 0.0), 5.0).r * 2.55, inNear);
    tone = clamp(broad.x + MOUNTAIN_CONTRAST * (seen.x - broad.x), 0.2, 2.6);
    sand = seen.y;
    sand = smoothstep(0.30, 0.70, sand + (0.9 * b.x + 0.7 * c.x + 0.4 * d.x) * smoothstep(0.02, 0.25, sand) * (1.0 - smoothstep(0.75, 0.98, sand)));
    float steep = length(n.xz) / max(n.y, 0.1), bare = max(crag, 0.35 * (1.0 - sand));
    vec3 bump = bare * (0.75 * a.yzw + 0.42 * b.yzw + 0.17 * c.yzw + 0.06 * d.yzw) + 0.02 * c.yzw;
    // Loose slopes are full of small blocks.
    bump += sand * smoothstep(0.30, 0.55, steep) * (0.10 * c.yzw + 0.05 * d.yzw);
    bump -= n * dot(bump, n);
    vec3 normal = normalize(n - bump);
    float beds = roughness(vec3(vPos.x * 0.03, vPos.y + 0.8 * a.x, vPos.z * 0.03), 0.8, foot3).x + 0.6 * roughness(vec3(vPos.x * 0.05, vPos.y + 0.5 * b.x + 5.0, vPos.z * 0.05), 0.3, foot3).x;
    // Whole layers of the hill, metres thick, each with its own hue.
    float bedHue = roughness(vec3(vPos.x * 0.012, vPos.y + 1.6 * a.x, vPos.z * 0.012) + 31.0, 5.2, foot3).x + 0.8 * roughness(vec3(vPos.x * 0.02, vPos.y + 1.0 * a.x, vPos.z * 0.02) - 17.0, 1.9, foot3).x;
    vec3 stone = mix(mix(CANDOR_ROCK, FINER_BROWN * 1.12, smoothstep(0.05, 0.50, -bedHue)), FINER_PALE, smoothstep(0.05, 0.50, bedHue + 0.5 * (tone - 1.15)));
    vec3 rock = stone * mix(1.0, tone, 1.05) * (1.0 + 0.24 * a.x * bare + 0.24 * b.x + 0.24 * c.x + 0.2 * d.x + 0.42 * beds * bare);
    vec3 loose = CANDOR_SAND * pow(clamp(tone / 0.75, 0.40, 2.6), 1.35) * (1.0 + 0.10 * b.x + 0.16 * c.x + 0.18 * d.x);

    float gentle = sand * (1.0 - smoothstep(0.35, 0.58, steep));
    if (gentle > 0.02)
    {
        vec3 large = gentle * clamp(0.62 + 1.6 * turnedBand(vPos.xz, vec2(0.45, -0.89), vec2(-31.0, 14.0), 0.0, 6.3).x, 0.0, 1.0) * windRipples(vPos.xz, wideDx.xz, wideDy.xz, 0.74, 0.016, 0.62, vec2(23.0, -9.0));
        normal = normalize(normal - vec3(large.x, 0.0, large.y));
        loose *= 1.0 + 0.07 * large.z;
    }
    float up = 0.5 + 0.5 * normal.y, facing = max(dot(normal, toSun), 0.0);
    return mix(rock, loose, sand) * (CANDOR_FILL * CANDOR_SKYLIGHT * up + CANDOR_ROCK * 0.35 * (1.0 - up) + 1.1 * facing);
}

vec3 finerSurface(vec3 n, vec3 toSun, float visibility, float sky)
{
    if (vColor.g < 0.0) return finerHill(n, toSun, sky);
    bool isStone = vColor.b > 1.0;
    float light = isStone ? stoneSunlight(toSun) : visibility * farSun(vPos.xz, dFdx(vPos).xz, dFdy(vPos).xz), lift = 0.0;
#ifdef NEAR_SHADOW
    vec2 nearLight = nearSun(light, dFdx(vPos), dFdy(vPos));
    light = nearLight.x;
    lift = nearLift(nearLight, toSun);
#endif
    return isStone ? finerStone(n, toSun, light, lift) : finerGround(n, toSun, light, lift, sky);
}
