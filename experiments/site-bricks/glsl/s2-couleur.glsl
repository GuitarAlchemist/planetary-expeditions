// BRIQUE-SITE S2, colour of the ground. PROTOTYPE, off by default.
// Reads what the photos measured: the ground's own tone with light and shadow taken out, and the share of rock.
// The site file gives every SITE_ constant. Without it this file does not compile, so no Martian tone can reach
// another world by default.
//   SITE_SAND, SITE_ROCK  linear colours of the two ends.   SITE_ROCK_TONE  tone of the rock, sand = 1
//   SITE_HALF, SITE_FAR_HALF  metres from the site's origin to the edge of the near and far maps
#ifdef SITE_IN_ENGINE // the engine's own uploader makes one-layer arrays
#define SITE_MAP sampler2DArray
#define SITE_AT(uv) vec3(uv, 0.0)
#else
#define SITE_MAP sampler2D
#define SITE_AT(uv) (uv)
#endif
layout(set=1,binding=0) uniform SITE_MAP siteTone;   // r: tone, 1 = the site's sand. g: share of rock. b: large ripples' height, m
layout(set=1,binding=1) uniform SITE_MAP siteFar;    // r: the same tone, coarser, for what lies farther

struct SiteRead
{
    float tone;    // 1 = the site's sand
    float rock;    // 0..1
    float inside;  // 1 on the near map, 0 past it
    float dune;    // 1 where a large ripple or a small dune stands, read in the photo; 0 where the site does not use it
    float hollow;  // -1 on a rise, 1 in a hollow, read in the relief over 6 m; 0 where the site does not use it
};

// Seen at a low angle a pixel covers a long thin strip of ground. The engine's own filter (soil-footprint-filter.glsl)
// blurs along the strip only, where a plain mip blurs both ways and draws bands across the plain.
vec4 siteTexel(vec2 uv)
{
#ifdef SITE_IN_ENGINE
    if (SITE_STEP >= 5 && SITE_SHARP_FAR > 0.0)
    {
        vec2 dx = dFdx(uv), dy = dFdy(uv);
        return sampleSoil(siteTone, uv, 0.0, dx, dy, soilFilter(dx, dy, float(textureSize(siteTone, 0).x)));
    }
#endif
    return texture(siteTone, SITE_AT(uv));
}

SiteRead readSite(vec2 p)
{
    SiteRead s;
    s.inside = 1.0 - smoothstep(0.94, 0.99, max(abs(p.x), abs(p.y)) / SITE_HALF);
    vec4 read = siteTexel(p / (2.0 * SITE_HALF) + 0.5);
    // Past the far map nothing is known here: its own mean.
    float known = 1.0 - smoothstep(0.90, 0.99, max(abs(p.x), abs(p.y)) / SITE_FAR_HALF);
    float far = mix(textureLod(siteFar, SITE_AT(vec2(0.5)), 16.0).r, texture(siteFar, SITE_AT(p / (2.0 * SITE_FAR_HALF) + 0.5)).r, known);
    s.tone = mix(far, read.r, s.inside);
    s.rock = mix(smoothstep(1.1, 1.8, s.tone), read.g, s.inside);
    s.dune = SITE_PEBBLED > 0.0 ? smoothstep(0.02, 0.09, read.b) * s.inside : 0.0;
    s.hollow = SITE_HOLLOW * read.a * s.inside; // HYPOTHESIS: what the wind leaves where. Not measured.
    return s;
}

// The two measured ends, and the measured tone between and beyond them.
vec3 sandColor(SiteRead s) { return SITE_SAND * mix(1.0, s.tone, 0.8 * (1.0 - s.rock)); }
vec3 rockColor(SiteRead s) { return SITE_ROCK * mix(1.0, s.tone / SITE_ROCK_TONE, 0.85); }

// SITE_BARE, SITE_DUSTY: calibrated colour of bare dark rock and of thick dust, both measured on the ground by the
// rover's camera. Brightness still comes from the orbital photo; only the hue moves between the two. "dusty" 0..1.
// SITE_TINT: 0 leaves the site's two chosen or measured colours as they are, as at Gale.
vec3 hueOf(float bright, float dusty)
{
    const vec3 weigh = vec3(0.2126, 0.7152, 0.0722);
    return bright * mix(SITE_BARE / dot(SITE_BARE, weigh), SITE_DUSTY / dot(SITE_DUSTY, weigh), clamp(dusty, 0.0, 1.0));
}

// Brighter ground is redder: slope measured between two colour photos at Gale, 0.265 in logs, over a hue range of 0.19.
float dustOf(float tone) { return 1.4 * log(max(tone, 0.2)); }
