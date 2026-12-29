// BRIQUE-SITE S3, shade of the standing stones on the ground. The engine's shadow map has one texel per 6 cm and
// blurs over three: a 10 cm stone loses its shadow there and seems to float. The stones are ours, so their place, turn
// and shape are known: the shade is worked out from the very shape that stands there. It dims light, it never paints
// the ground. INVENTED with the stones.
//   SITE_STONE_HALF   metres from the origin to the edge of the map of stones. 0: the site has no stones.
//   SITE_STONE_SLOTS  stones looked up in each cell, 1 to 3.
//   SITE_STONE_FORM   1: the sun's shade follows the stone's own shape. 0: half an egg, the older way.
//   SITE_STONE_SKY    1: so does the share of sky that the stone hides at its foot. 0: a ring, the older way.
// Layers 2k and 2k+1, one cell per texel, stone k: offset from the cell's middle x, z, width, height; cosine, sine, shape, egg's radius.
// Layers from 6: the shapes, one metre wide, 48 texels each. x: height of the top over the ground, on +-0.56 m. y: share of sky left, on +-1.2 m.
layout(set=1,binding=2) uniform sampler2DArray siteStones;
const int SITE_SHAPE_TEXELS = 48;

vec2 stoneShape(int shape, vec2 q, float reach)
{
    int across = textureSize(siteStones, 0).x / SITE_SHAPE_TEXELS;
    vec2 at = clamp((q / reach * 0.5 + 0.5) * float(SITE_SHAPE_TEXELS) - 0.5, vec2(0.0), vec2(float(SITE_SHAPE_TEXELS) - 1.001)), f = fract(at);
    ivec3 o = ivec3(ivec2(shape % across, (shape / across) % across) * SITE_SHAPE_TEXELS + ivec2(at), 6 + shape / (across * across));
    return mix(mix(texelFetch(siteStones, o, 0).xy, texelFetch(siteStones, o + ivec3(1, 0, 0), 0).xy, f.x),
               mix(texelFetch(siteStones, o + ivec3(0, 1, 0), 0).xy, texelFetch(siteStones, o + ivec3(1, 1, 0), 0).xy, f.x), f.y);
}

// How far the sun's ray from q passes under the shape's top, in stone widths. Below 0: it passes over.
// It starts one texel of the shape away: the edge of the shape, blurred over that texel, drew a black line on the sunny side.
float stoneBlocks(int shape, vec2 q, vec2 towards, float climb, float top)
{
    const float reach = 0.72;
    float middle = -dot(q, towards), off = dot(q, q) - middle * middle;
    if (off > reach * reach) return -1.0;
    float half_ = sqrt(reach * reach - off), from = max(middle - half_, 0.03), to = min(middle + half_, top / max(climb, 1e-3));
    if (to <= from) return -1.0;
    float most = -1.0, best = from, pace = (to - from) / 12.0;
    for (int i = 0; i < 12; i++)
    {
        float t = from + (float(i) + 0.5) * pace, under = stoneShape(shape, q + towards * t, 0.56).x - climb * t;
        if (under > most) { most = under; best = t; }
    }
    // Four finer looks around the best one: a crest between two looks would shorten the shade.
    for (int i = 0; i < 4; i++)
    {
        float t = clamp(best + (float(i) - 1.5) * 0.4 * pace, from, to);
        most = max(most, stoneShape(shape, q + towards * t, 0.56).x - climb * t);
    }
    return most;
}

// x: share of the sun left, y: share of the sky left. p: east, south. n: the ground's own normal.
vec2 stoneShade(vec2 p, vec3 n, vec3 toSun, float footprint)
{
    if (SITE_STONE_HALF <= 0.0 || footprint > 0.12 || max(abs(p.x), abs(p.y)) > SITE_STONE_HALF - 2.0) return vec2(1.0);
    int size = textureSize(siteStones, 0).x;
    float cell = 2.0 * SITE_STONE_HALF / float(size), flatSun = max(length(toSun.xz), 1e-4), climb = dot(n, toSun) / (n.y * flatSun);
    vec2 towards = toSun.xz / flatSun, open = vec2(1.0);
    int reach = clamp(int(ceil(0.36 / max(climb, 0.05) / (cell * 1.2))) + 1, 2, 7); // the tallest stone stands 0.36 m
    for (int far = 0; far < reach; far++)
    {
        ivec2 home = ivec2(floor((p + towards * cell * 1.2 * float(far) + SITE_STONE_HALF) / cell));
        for (int i = 0; i < 9; i++)
        {
            ivec2 at = home + ivec2(i % 3 - 1, i / 3 - 1);
            for (int k = 0; k < int(SITE_STONE_SLOTS); k++)
            {
                vec4 stone = texelFetch(siteStones, ivec3(at, 2 * k), 0);
                if (stone.z <= 0.0) break;
                vec2 away = (vec2(at) + 0.5) * cell - SITE_STONE_HALF + stone.xy - p;
                float near = dot(away, away), side = away.x * towards.y - away.y * towards.x;
                if (abs(side) > 1.2 * stone.z && near > 1.44 * stone.z * stone.z) continue;
                vec4 turn = texelFetch(siteStones, ivec3(at, 2 * k + 1), 0);
                vec2 q = -vec2(away.x, -away.y) / stone.z, sun = vec2(towards.x, -towards.y); // east, north
                q = vec2(q.x * turn.x + q.y * turn.y, q.y * turn.x - q.x * turn.y);
                sun = vec2(sun.x * turn.x + sun.y * turn.y, sun.y * turn.x - sun.x * turn.y);
                if (SITE_STONE_FORM > 0.5)
                {
                    float soft = 0.010 + 0.6 * footprint / stone.z * max(climb, 0.7);
                    open.x = min(open.x, 1.0 - smoothstep(-soft, soft, stoneBlocks(int(turn.z), q, sun, climb, stone.w / stone.z)));
                }
                else
                {
                    // Squash the egg to a ball: the sun's ray then passes it at a plain distance.
                    vec3 ray = normalize(vec3(toSun.x, toSun.y * turn.w / stone.w, toSun.z)), to = vec3(away.x, 0.0, away.y);
                    float along = dot(to, ray), soft = 0.10 * turn.w + 0.012 * max(along, 0.0) + 0.7 * footprint;
                    float miss = sqrt(max(dot(to, to) - along * along, 0.0));
                    if (along > -0.3 * turn.w) open.x = min(open.x, smoothstep(turn.w - soft, turn.w + soft, miss));
                }
                if (SITE_STONE_SKY > 0.5) { if (far == 0 && max(abs(q.x), abs(q.y)) < 1.2) open.y = min(open.y, stoneShape(int(turn.z), q, 1.2).y); }
                else open.y = min(open.y, mix(0.45, 1.0, smoothstep(0.7, 1.9, sqrt(near) / turn.w)));
            }
        }
    }
    return mix(open, vec2(1.0), smoothstep(0.05, 0.12, footprint));
}
