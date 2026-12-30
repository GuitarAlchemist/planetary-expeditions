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

// Bumps with no thread in them: the height is 0 at every corner of the lattice and leans a drawn way there, so its slope shows no squares, as
// slopedBand's does when the light is low. Height about -0.7 to 0.7 (x) and its slope per metre (yz). p is turned by the caller's shift only.
vec3 looseBand(vec2 p, vec2 shift, float footprint, float cell)
{
    float keep = 1.0 - smoothstep(0.35, 1.0, footprint / cell);
    if (keep <= 0.0) return vec3(0.0);
    vec2 grid = p / cell + shift; ivec2 i = ivec2(floor(grid)); vec2 f = grid - vec2(i);
    vec2 t = f * f * f * (f * (f * 6.0 - 15.0) + 10.0), dt = 30.0 * f * f * (f * (f - 2.0) + 1.0);
    vec4 turn = 6.2831853 * vec4(mineralTone(i), mineralTone(i + ivec2(1, 0)), mineralTone(i + ivec2(0, 1)), mineralTone(i + ivec2(1, 1)));
    vec4 gx = cos(turn), gy = sin(turn), h = gx * vec4(f.x, f.x - 1.0, f.x, f.x - 1.0) + gy * vec4(f.y, f.y, f.y - 1.0, f.y - 1.0);
    vec4 w = vec4((1.0 - t.x) * (1.0 - t.y), t.x * (1.0 - t.y), (1.0 - t.x) * t.y, t.x * t.y);
    vec2 slope = vec2(dot(w, gx), dot(w, gy)) + dt * vec2(mix(h.y - h.x, h.w - h.z, t.y), mix(h.z - h.x, h.w - h.y, t.x));
    return keep * vec3(dot(w, h), slope / cell);
}
