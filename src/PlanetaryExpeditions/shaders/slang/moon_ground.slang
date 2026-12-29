// moon-ground-detail.glsl in Slang, operation for operation.
// Invented sub-grid appearance only; sampled in metres, independent of triangles.
// Fade octaves by projected pixel footprint; no detail on Mars or beyond local survey patch.
module moon_ground;
import ground_detail;

float moonHash(float3 p)
{
    p = frac(p * .1031);
    p += dot(p, p.yzx + 33.33);
    return frac((p.x + p.y) * p.z);
}

float moonNoise(float3 p)
{
    float3 i = floor(p), f = frac(p);
    f = f * f * (3. - 2. * f);
    return lerp(lerp(lerp(moonHash(i), moonHash(i + float3(1, 0, 0)), f.x),
        lerp(moonHash(i + float3(0, 1, 0)), moonHash(i + float3(1, 1, 0)), f.x), f.y),
        lerp(lerp(moonHash(i + float3(0, 0, 1)), moonHash(i + float3(1, 0, 1)), f.x),
        lerp(moonHash(i + float3(0, 1, 1)), moonHash(i + float3(1, 1, 1)), f.x), f.y), f.z) * 2. - 1.;
}

float moonBand(float3 p, float scale, float footprint)
{
    float available = 1. - smoothstep(.25, .75, footprint / scale);
    return available * moonNoise(p / scale);
}

public struct MoonGround : IGroundDetail
{
    public static void apply(float3 p, inout float3 n, inout float3 material)
    {
        float weight = 1. - smoothstep(96., 128., max(abs(p.x), abs(p.z)));
        weight *= 1. - smoothstep(180., 200., length(p));
        float footprint = max(length(ddx(p)), length(ddy(p)));
        if (weight <= 0.) return;
        // Grain families remain sparse, rather than unbounded high-frequency noise.
        float a = moonBand(p, .35, footprint), b = moonBand(p, .08, footprint), c = moonBand(p, .018, footprint);
        float dust = smoothstep(.65, .95, n.y);
        material *= 1. + weight * (.13 * a + .17 * b + .15 * c) * (1. - .30 * dust);
        float3 gradient = float3(moonBand(p + float3(.040, 0, 0), .08, footprint) - b, 0.,
            moonBand(p + float3(0, 0, .040), .08, footprint) - b);
        // A tiny roughness proxy, projected onto the original tangent plane.
        n = normalize(n + weight * .17 * (gradient - n * dot(n, gradient)));
    }
}
