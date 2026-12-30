using System.Numerics;

namespace PlanetaryExpeditions;

internal static class MeasuredPieces
{
    private const float Margin = .05f;

    /// <summary>
    /// The square's own triangles for a wheel to rest on, over an even ground that lies just below all of them. It is the way the small dunes carry
    /// a wheel on the solid rocks: the same list by the square metre, the same rolling. Nothing is new in the rover.
    /// </summary>
    public static ((Func<float, float, float?> At, float Drop) Low, SolidRocks Pieces) Solid(MeasuredGround ground)
    {
        const float every = .25f, blur = .8f, step = .02f;
        var e = ground.Edges;
        var (columns, rows) = ((int)((e.East - e.West) / every) + 1, (int)((e.North - e.South) / every) + 1);
        var smooth = new float[columns * rows];
        Parallel.For(0, smooth.Length, i =>
        {
            var (x, y) = (e.West + (i % columns * every), e.South + (i / columns * every));
            var (sum, weight) = (0f, 0f);
            for (var dx = -2.4f; dx <= 2.4f; dx += .1f)
                for (var dy = -2.4f; dy <= 2.4f; dy += .1f)
                {
                    var w = MathF.Exp(-((dx * dx) + (dy * dy)) / (2 * blur * blur));
                    if (ground.Height(x + dx, y + dy) is not { } h) continue;
                    (sum, weight) = (sum + (w * h), weight + w);
                }

            smooth[i] = sum / weight;
        });
        float Smooth(float east, float north)
        {
            var (x, y) = ((east - e.West) / every, (north - e.South) / every);
            var (c, r) = (Math.Clamp((int)x, 0, columns - 2), Math.Clamp((int)y, 0, rows - 2));
            return float.Lerp(float.Lerp(smooth[(r * columns) + c], smooth[(r * columns) + c + 1], x - c), float.Lerp(smooth[((r + 1) * columns) + c], smooth[((r + 1) * columns) + c + 1], x - c), y - r);
        }

        var drop = 0f;
        for (var x = e.West; x <= e.East; x += step) for (var y = e.South; y <= e.North; y += step) drop = MathF.Max(drop, Smooth(x, y) - ground.Height(x, y)!.Value);
        drop += Margin;
        float? Even(float east, float north) => ground.Inside(east, north) ? Smooth(east, north) - drop : null;

        // One triangle pair for every 2 cm cell: finer than the picture, which spends fewer where the ground is even.
        var corners = new List<Vector3>();
        var (wide, tall) = ((int)((e.East - e.West) / step), (int)((e.North - e.South) / step));
        Vector3 At(int x, int y) { var (a, b) = (MathF.Min(e.West + (x * step), e.East), MathF.Min(e.South + (y * step), e.North)); return new(a, ground.Height(a, b)!.Value, -b); }
        for (var y = 0; y < tall; y++)
            for (var x = 0; x < wide; x++)
            {
                Vector3 a = At(x, y), b = At(x + 1, y), c = At(x + 1, y + 1), d = At(x, y + 1);
                corners.AddRange([a, b, c, a, c, d]);
            }

        return ((Even, drop), SolidRocks.Dunes(corners, Even));
    }
}
