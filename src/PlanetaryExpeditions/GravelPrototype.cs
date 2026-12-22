using System.Globalization;
using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// PROTOTYPE, to throw away (MARS-MC-01). Question: which outlines keep the painted gravel in local-soil.glsl from
/// reading as repeated five-pointed stars? PLANETARY_GRAVEL_PROTOTYPE=1..12 picks a variant; anything else leaves the
/// shader source exactly as it was. Places, radii and density come from the shader's own draws and do not change.
/// </summary>
internal sealed record GravelPrototype(int Number, int Fewest, int Most, float Jitter, float Stretch, float Spread, float Flat, float Tilt)
{
    internal readonly record struct Stone(Vector2[] Corners, Func<Vector2, (float Edge, Vector2 Slope)> At);

    /// <summary>The five-sided stones as they are today.</summary>
    public static readonly GravelPrototype Today = new(0, 5, 5, 0, 0, .25f / .93f, .45f, 0);

    /// <summary>A Latin hypercube: in each setting, the twelve variants fall in twelve different slices of its range.</summary>
    public static readonly GravelPrototype[] Variants = Sample();

    public static readonly GravelPrototype? Chosen =
        int.TryParse(Environment.GetEnvironmentVariable("PLANETARY_GRAVEL_PROTOTYPE"), out var number) && number is >= 1 and <= 12 ? Variants[number - 1] : null;

    // For each number of sides, the size that gives the same mean area as today's stones.
    private readonly Lazy<float[]> sizes = new(() => [.. Enumerable.Range(0, 8).Select(n => n < Fewest || n > Most ? 1f : EqualSize(new(Number, n, n, Jitter, Stretch, Spread, Flat, Tilt)))]);

    public float[] Sizes => Number == 0 ? [.. Enumerable.Repeat(.93f, 8)] : sizes.Value;

    /// <summary>For the shader, ahead of local-soil.glsl.</summary>
    public string Glsl => string.Create(CultureInfo.InvariantCulture, $"""
        #define GRAVEL_PROTOTYPE
        const int GRAVEL_FEWEST = {Fewest};
        const int GRAVEL_MOST = {Most};
        const float GRAVEL_JITTER = {Jitter:F5};
        const float GRAVEL_STRETCH = {Stretch:F5};
        const float GRAVEL_SPREAD = {Spread:F5};
        const float GRAVEL_FLAT = {Flat:F5};
        const float GRAVEL_TILT = {Tilt:F5};
        const float GRAVEL_SIZE[8] = float[8]({string.Join(", ", Sizes.Select(s => s.ToString("F5", CultureInfo.InvariantCulture)))});

        """);

    /// <summary>The stone the shader paints for this cell, with a radius of one. The same draws as addStones.</summary>
    public Stone Make(int x, int y) => Make(x, y, Sizes);

    private Stone Make(int x, int y, float[] scale)
    {
        var sides = Fewest + (int)(Tone(x + 211, y + 17) * (Most - Fewest + 1) * .9999f);
        var axis = 6.2832f * Tone(x + 227, y + 59);
        var lie = new Vector2(MathF.Cos(axis), MathF.Sin(axis));
        var over = new Vector2(-lie.Y, lie.X);
        var thin = MathF.Sqrt(1 + (Stretch * Tone(x + 223, y + 41)));
        var slant = Tilt * ((2 * new Vector2(Tone(x + 229, y + 67), Tone(x + 233, y + 71))) - Vector2.One);
        var turn = 6.2832f * Tone(x + 5, y + 83);
        var normals = new Vector2[sides];
        for (var k = 0; k < sides; k++)
        {
            var angle = turn + (6.2832f / sides * (k + (Jitter * (Tone(x + 151 + k, y + 23) - .5f))));
            var reach = scale[sides] * (1 + (Spread * ((2 * Tone(x + 101 + k, y + 7)) - 1)));
            var side = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) / reach;
            normals[k] = (lie * side.X / thin) + (over * side.Y * thin);
        }

        List<Vector2> corners = [new(-9, -9), new(9, -9), new(9, 9), new(-9, 9)];
        foreach (var n in normals) corners = Cut(corners, n);
        var flat = Flat;
        return new([.. corners], q =>
        {
            var (edge, facet) = (-1f, Vector2.Zero);
            foreach (var n in normals)
                if (Vector2.Dot(q, n) > edge) (edge, facet) = (Vector2.Dot(q, n), Vector2.Normalize(n));
            var t = Math.Clamp((edge - flat) / (1 - flat), 0, 1);
            return (edge, slant - (facet * .55f * t * t * (3 - (2 * t))));
        });
    }

    public static float Area(Vector2[] corners) => corners.Select((p, i) => Cross(p, corners[(i + 1) % corners.Length])).Sum() / 2;

    public static float Cross(Vector2 a, Vector2 b) => (a.X * b.Y) - (a.Y * b.X);

    /// <summary>mineralTone in the shaders.</summary>
    public static float Tone(int x, int y)
    {
        unchecked
        {
            var v = ((uint)x * 0x9e3779b9u) ^ ((uint)y * 0x85ebca6bu);
            v = (v ^ (v >> 16)) * 0x7feb352du;
            v ^= v >> 15;
            return (v >> 8) / 16777215f;
        }
    }

    private static List<Vector2> Cut(List<Vector2> corners, Vector2 normal)
    {
        var kept = new List<Vector2>();
        for (var i = 0; i < corners.Count; i++)
        {
            var (a, b) = (corners[i], corners[(i + 1) % corners.Count]);
            var (u, v) = (Vector2.Dot(a, normal) - 1, Vector2.Dot(b, normal) - 1);
            if (u <= 0) kept.Add(a);
            if (u <= 0 != v <= 0) kept.Add(Vector2.Lerp(a, b, u / (u - v)));
        }

        return kept;
    }

    // Measured on cells of its own, neither the training nor the held-out ones.
    private static float EqualSize(GravelPrototype variant)
    {
        float[] one = [.. Enumerable.Repeat(1f, 8)], today = [.. Enumerable.Repeat(.93f, 8)];
        float Mean(GravelPrototype v, float[] scale) => Enumerable.Range(0, 2000).Average(i => Area(v.Make(500000 + (17 * i), 900000 - (13 * i), scale).Corners));
        return MathF.Sqrt(Mean(Today, today) / Mean(variant, one));
    }

    private static GravelPrototype[] Sample()
    {
        const int Count = 12;
        var random = new Random(20261221);
        (int, int)[] sides = [(4, 6), (4, 7), (5, 7), (3, 6)];
        float[] Slices(float low, float high)
        {
            var order = Enumerable.Range(0, Count).ToArray();
            random.Shuffle(order);
            return [.. order.Select(i => float.Lerp(low, high, (i + random.NextSingle()) / Count))];
        }

        var (which, jitter, stretch) = (Slices(0, 4), Slices(0, .60f), Slices(0, .90f));
        var (spread, flat, tilt) = (Slices(.05f, .32f), Slices(.25f, .70f), Slices(0, .35f));
        return [.. Enumerable.Range(0, Count).Select(i =>
        {
            var (fewest, most) = sides[Math.Min(3, (int)which[i])];
            return new GravelPrototype(i + 1, fewest, most, jitter[i], stretch[i], spread[i], flat[i], tilt[i]);
        })];
    }
}
