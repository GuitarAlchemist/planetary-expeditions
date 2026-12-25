// The shape, dust and light of one small dust devil, drawn on a single upright card that turns to face the eye.
// An illustration, not a measured column. Where it stands and at which second come from DustDevil.cs; nothing here moves it.
// Lengths are in metres, light is linear RGB relative to white = 1.
//
// Cost: one card, no marching, no loop, no texture: 4 noise samples (16 integer hashes) per pixel of the card.

const float columnHeight = 40.0; // assumed; "small" is the point, not a measured height
const float footRadius = 1.5;    // the visible column is 3 m wide at the ground and 8 m at the top:
const float topRadius = 4.0;     // chosen inside the 2 to 11 m reported as visible for a real one
const float bendMeters = 1.8;    // assumed: how far the top strays from upright, on each axis

const float cardHalfWidth = 9.0; // room for the widest radius and the bend; the dust has faded before the edge
const float skirt = 2.0;         // the card goes on below its foot, so falling ground opens no gap under it
const float hiddenWithin = 10.0; // a flat card cannot be stood in: it fades out between these two distances
const float wholeBeyond = 20.0;

// Optical depth is not opacity. Light through the thickest part keeps exp(-0.12) = 0.887, so the card hides at most
// 0.113 of what is behind it.
const float thickestOpticalDepth = 0.12;
const float leastOpacity = 0.001; // less than this is not drawn at all, so pixels without dust keep their exact bits

const float spin = 2.0; // radians per second, assumed
const float rise = 1.5; // metres per second, assumed
const vec3 dustColor = vec3(0.44, 0.30, 0.18); // assumed: lighter than sunlit ground, darker than the day's horizon
const float halfTurn = 3.14159265;

// ---- The card ----

// From the eye to a place, in world metres, from the rows of the view-projection matrix. The first two rows are the
// eye's right and down times a scale, the last is forward: each gives one part of the way.
vec3 fromEye(vec4 right, vec4 down, vec4 ahead, vec3 place)
{
    vec4 p = vec4(place, 1.0);
    return right.xyz * (dot(right, p) / dot(right.xyz, right.xyz))
         + down.xyz * (dot(down, p) / dot(down.xyz, down.xyz))
         + ahead.xyz * dot(ahead, p);
}

// How much of the column is shown at a level distance from the eye: x and z of fromEye.
float presence(vec2 level)
{
    return smoothstep(hiddenWithin, wholeBeyond, sqrt(dot(level, level)));
}

// The card's direction to the right as the eye sees it, world x and z. It depends on where the eye is, not on where it
// looks: turning the head does not turn the card.
vec2 cardAcross(vec2 level)
{
    return normalize(vec2(-level.y, level.x));
}

// A corner (-1 or 1 across, 0 or 1 up) in metres on the card: across from the middle, up from the foot.
vec2 cardMeters(vec2 corner)
{
    return vec2(corner.x * cardHalfWidth, mix(-skirt, columnHeight, corner.y));
}

// The world place of a point on the card.
vec3 cardPlace(vec3 foot, vec2 across, vec2 meters)
{
    return foot + vec3(across.x * meters.x, meters.y, across.y * meters.x);
}

// ---- The dust ----

float dustHash(ivec2 cell)
{
    uint v = uint(cell.x) * 0x9e3779b9u ^ uint(cell.y) * 0x85ebca6bu;
    v = (v ^ (v >> 16u)) * 0x7feb352du;
    v ^= v >> 15u;
    return float(v >> 8u) / 16777215.0;
}

// Smooth noise from 0 to 1 that repeats every so many cells of x, to close around the column without a seam.
float ringNoise(vec2 cells, float around, int seed)
{
    vec2 low = floor(cells);
    vec2 t = smoothstep(vec2(0.0), vec2(1.0), cells - low);
    int left = int(mod(low.x, around));
    int right = int(mod(low.x + 1.0, around));
    int row = int(low.y) + seed;
    return mix(mix(dustHash(ivec2(left, row)), dustHash(ivec2(right, row)), t.x),
               mix(dustHash(ivec2(left, row + 1)), dustHash(ivec2(right, row + 1)), t.x), t.y);
}

// Uneven dust at a compass-like angle around the column, 0 to 1. It belongs to the column, which turns and rises.
float wisps(float angle, float up, float seconds, float seed)
{
    float turns = (angle - spin * seconds) / (2.0 * halfTurn);
    float climbed = up - rise * seconds;
    float broad = ringNoise(vec2(5.0 * turns + 0.20 * climbed, climbed / 4.0), 5.0, int(seed));
    float fine = ringNoise(vec2(11.0 * turns + 0.45 * climbed, climbed / 1.7), 11.0, int(seed) + 101);
    return 0.6 * broad + 0.4 * fine;
}

// The eye looks through the near side and the far side. x is the distance from the axis over the radius; across is the
// card's direction in the world, so walking around the column shows its other sides.
float columnPattern(float x, float up, float seconds, float seed, vec2 across)
{
    float facing = atan(across.y, across.x);
    float side = asin(clamp(x, -1.0, 1.0));
    float near = wisps(facing + 0.5 * halfTurn - side, up, seconds, seed);
    float far = wisps(facing - 0.5 * halfTurn + side, up, seconds, seed);
    return mix(0.25, 1.0, smoothstep(0.25, 0.75, 0.5 * (near + far)));
}

float columnRadius(float up)
{
    return mix(footRadius, topRadius, sqrt(clamp(up / columnHeight, 0.0, 1.0)));
}

// How far the axis is from upright at a height, world x and z.
vec2 columnBend(float up, float seconds, float seed)
{
    float phase = 0.11 * up - 0.8 * seconds + seed;
    return bendMeters * clamp(up / columnHeight, 0.0, 1.0) * sin(vec2(phase, phase + 1.9));
}

// Straight through dust that thins out as a bell curve around the axis, the optical depth is that same curve.
float columnProfile(float x)
{
    return exp(-2.0 * x * x);
}

// Nothing at the card's top and bottom edges; most dust in the lower third.
float columnAmount(float up)
{
    return smoothstep(-skirt, 0.0, up) * (1.0 - smoothstep(0.35 * columnHeight, columnHeight, up));
}

// card: metres across and up. moment: the second, the seed, and the card's direction across in the world.
float columnOpticalDepth(vec2 card, vec4 moment)
{
    float middle = dot(columnBend(card.y, moment.x, moment.y), moment.zw);
    float x = (card.x - middle) / columnRadius(card.y);
    return thickestOpticalDepth * columnAmount(card.y) * columnProfile(x)
         * columnPattern(x, card.y, moment.x, moment.y, moment.zw);
}

#ifdef DUST_DEVIL_GUST
// Low dust lifted by the passing vortex. The assumed skirt trails opposite its 190-degree motion.
// This is a local, ephemeral ALPHA veil, not a particle simulation or independently observed dust mask.
const float skirtHeight = 2.8;
const float skirtOpticalDepth = 0.075;

float gustOpticalDepth(vec2 card, vec4 moment)
{
    if(card.y <= -skirt) return 0.0;
    if(card.y >= skirtHeight) return 0.0;
    if(abs(card.x) >= 8.8) return 0.0;
    // Behind the moving vortex (east, south), projected into the viewer's world-facing card.
    float tail = dot(vec2(0.173648, -0.984808), moment.zw);
    vec2 world = card.x * moment.zw;
    float pulse = 0.5 + 0.5 * sin(1.7 * moment.x + 0.42 * (world.x - world.y) + moment.y);
    float center = tail * (2.0 + 0.8 * pulse);
    float width = 3.4 + 0.9 * pulse;
    float x = (card.x - center) / width;
    float againstEdge = 1.0 - smoothstep(7.0, 8.8, abs(card.x));
    float up = smoothstep(-skirt, 0.15, card.y) * (1.0 - smoothstep(0.25, skirtHeight, card.y));
    float variation = ringNoise(vec2((world.x + world.y) * 0.7 - 1.2 * moment.x, card.y * 1.6), 32.0, int(moment.y) + 211);
    return skirtOpticalDepth * (0.35 + 0.65 * pulse) * up * againstEdge * columnProfile(x)
        * (0.4 + 0.6 * variation);
}

float combinedOpticalDepth(vec2 card, vec4 moment)
{
    // Even where the illustrative skirt and column overlap, leave the same >= 88.7% transmission.
    return min(thickestOpticalDepth, columnOpticalDepth(card, moment) + gustOpticalDepth(card, moment));
}
#endif

float opacity(float opticalDepth)
{
    return 1.0 - exp(-opticalDepth);
}

// ---- The light ----

// Lit by the same sun as the ground, evenly over the column. It never outshines the day's horizon.
vec3 dustLight(vec3 toSun)
{
    return dustColor * mix(0.03, 1.0, smoothstep(-0.10, 0.25, toSun.y));
}

// What to lay over the picture: the dust's light already times its opacity, then the opacity. All zero without dust.
// card.z is the presence.
vec4 dustVeil(vec3 card, vec4 moment, vec3 toSun)
{
#ifdef DUST_DEVIL_GUST
    float hidden = opacity(card.z * combinedOpticalDepth(card.xy, moment));
#else
    float hidden = opacity(card.z * columnOpticalDepth(card.xy, moment));
#endif
    if (hidden < leastOpacity) return vec4(0.0);
    return vec4(dustLight(toSun) * hidden, hidden);
}

// PLANETARY_MARS_DUST_DEVIL=probe: exactly the pixels the dust may change, in an opaque magenta that Mars does not
// have. Green carries the opacity over the most there can be, as linear light; the sRGB picture encodes it.
vec4 probeVeil(float hidden)
{
    return vec4(1.0, hidden / opacity(thickestOpticalDepth), 1.0, 1.0);
}
