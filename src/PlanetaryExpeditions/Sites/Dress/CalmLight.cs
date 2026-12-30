using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// Below 4 m, the bumps of Candor's 1 m relief are not in either orbital photo: they agree with them by 0.01 to 0.08, when the
/// two photos agree by 0.84 to 0.98 with each other. They are noise of the survey, and light rakes them into lumps. So the
/// ground is lit as if they were not there, on slopes gentle enough. FOR THE EYE ONLY: no height moves, not even as drawn.
/// </summary>
internal sealed class CalmLight
{
    private const int Side = 660; // metres, one post each, wide enough for the tile
    private readonly float[] calm = new float[Side * Side];
    private readonly Vector2 first;

    public CalmLight(Func<float, float, float?> ground)
    {
        // The tile's own extent, found from the start outwards.
        var (west, north) = (0f, 0f);
        while (ground(west - 1, 0) is not null) west--;
        while (ground(0, north + 1) is not null) north++;
        first = new(west - 2, -north - 2);
        var full = new float[calm.Length];
        Parallel.For(0, Side, r =>
        {
            for (var c = 0; c < Side; c++) full[(r * Side) + c] = ground(first.X + c, -(first.Y + r)) ?? float.NaN;
        });
        const float sigma = 1.7f; // metres: takes bumps under 4 m away, leaves those over 8 m
        var weights = Enumerable.Range(-5, 11).Select(i => MathF.Exp(-i * i / (2 * sigma * sigma))).ToArray();
        var half = new float[calm.Length];
        void Pass(float[] from, float[] to, int step, int other) => Parallel.For(0, Side, line =>
        {
            for (var i = 0; i < Side; i++)
            {
                var (sum, all) = (0f, 0f);
                for (var k = -5; k <= 5; k++)
                {
                    if (i + k is < 0 or >= Side || !float.IsFinite(from[(line * other) + ((i + k) * step)])) continue;
                    (sum, all) = (sum + (weights[k + 5] * from[(line * other) + ((i + k) * step)]), all + weights[k + 5]);
                }

                to[(line * other) + (i * step)] = all > 0 ? sum / all : float.NaN;
            }
        });
        Pass(full, half, 1, Side);
        Pass(half, calm, Side, 1);
    }

    /// <summary>The calmer normal, or the surveyed one on steep ground, where real steps are, and near the tile's end.</summary>
    public Vector3 Normal(Vector3 at, Vector3 own)
    {
        float High(float x, float z)
        {
            var (u, v) = (x - first.X, z - first.Y);
            var (i, j) = ((int)MathF.Floor(u), (int)MathF.Floor(v));
            if (i < 0 || j < 0 || i + 1 >= Side || j + 1 >= Side) return float.NaN;
            float P(int c, int r) => calm[(r * Side) + c];
            return float.Lerp(float.Lerp(P(i, j), P(i + 1, j), u - i), float.Lerp(P(i, j + 1), P(i + 1, j + 1), u - i), v - j);
        }

        var smooth = Vector3.Normalize(new Vector3(High(at.X - 1, at.Z) - High(at.X + 1, at.Z), 2, High(at.X, at.Z - 1) - High(at.X, at.Z + 1)));
        if (!float.IsFinite(smooth.X + smooth.Y + smooth.Z)) return own;
        var steep = new Vector2(smooth.X, smooth.Z).Length() / smooth.Y;
        return Vector3.Normalize(Vector3.Lerp(smooth, own, Math.Clamp((steep - .40f) / .35f, 0, 1)));
    }
}
