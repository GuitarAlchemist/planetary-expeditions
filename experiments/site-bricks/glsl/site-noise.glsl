// Copied word for word from local-soil.glsl, which also declares two textures these bricks do not have.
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
vec3 turnedBand(vec2 p, vec2 turn, vec2 shift, float footprint, float cell)
{
    vec3 band = slopedBand(vec2(turn.x * p.x - turn.y * p.y, turn.y * p.x + turn.x * p.y) + shift, footprint, cell);
    return vec3(band.x, turn.x * band.y + turn.y * band.z, turn.x * band.z - turn.y * band.y);
}
