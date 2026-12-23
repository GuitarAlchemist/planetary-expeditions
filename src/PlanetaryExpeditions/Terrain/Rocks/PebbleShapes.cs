using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// Outlines and profiles for the optional pebbles, in three invented families. Only the shape comes from here: place,
/// footprint, height, turn and tone stay those of the single-shape pebbles.
/// </summary>
internal static class PebbleShapes
{
    internal enum Look { Single, Families }
    internal enum Family { Plate, Shard, Cobble }

    /// <summary>One pebble in a unit box. Shoulder and tops are fractions of its height, Taper of the way out to the edge.
    /// The top lies on one plane: Level at the outline's middle, rising along Lean.</summary>
    internal sealed record Shape(Vector2[] Outline, float Shoulder, float Taper, float[] Top, Vector2 Crown, float CrownTop, float Level, Vector2 Lean);

    public static readonly Look Chosen = Environment.GetEnvironmentVariable("PLANETARY_PEBBLE_SHAPES") == "families" ? Look.Families : Look.Single;

    // The single shape's box, so that no pebble gets wider or narrower.
    private static readonly Vector2 BoxLow = new(-.50f, -.48f);
    private static readonly Vector2 BoxHigh = new(.44f, .48f);

    /// <summary>The layout already draws each pebble's height, 0.25 to 0.5 of its width: low ones are plates.</summary>
    public static Family FamilyOf(PebbleLayout.Pebble pebble) => (pebble.Height / pebble.Radius) switch
    {
        < 0.667f => Family.Plate,
        < 0.833f => Family.Shard,
        _ => Family.Cobble,
    };

    public static Shape Make(PebbleLayout.Pebble pebble)
    {
        var random = new Random(unchecked(pebble.Seed * 31 + 97));
        var family = FamilyOf(pebble);
        var outline = family switch
        {
            Family.Plate => Filled(ClusteredRocks.SlabHalves[random.Next(ClusteredRocks.SlabHalves.Length)]),
            Family.Shard => Shard(),
            _ => Cobble(random),
        };
        if (random.NextSingle() < 0.5f) outline = [.. outline.Select(p => p with { X = -p.X }).Reverse()];
        outline = Boxed(Blunted(Boxed(outline)));

        var (shoulder, taper, top, slope) = family switch
        {
            Family.Plate => (.66f, .90f, .94f, .10f),
            Family.Shard => (.32f, .64f, .82f, .20f),
            _ => (.48f, .70f, .88f, .28f),
        };
        var turn = MathF.Tau * random.NextSingle();
        var side = new Vector2(MathF.Cos(turn), MathF.Sin(turn));
        var middle = Middle(outline);
        float[] tops = [.. outline.Select(p => top + (slope * Vector2.Dot(p - middle, side)))];

        // A shard's crown sits to one side; the others stay near the middle. The top is a fan around it: bring it back
        // until no part of the fan folds over.
        var aside = (family == Family.Shard ? .16f : .05f) * side;
        Vector2[] rim = [.. outline.Select(p => Vector2.Lerp(middle, p, taper))];
        while (aside.Length() > .01f && !IsFan(rim, middle + aside)) aside *= .6f;
        if (!IsFan(rim, middle + aside)) aside = Vector2.Zero;
        // On the leaning top, not at the rim's mean height: that would fold the top and leave a corner standing as a spike.
        return new(outline, shoulder, taper, tops, middle + aside, top + (slope * Vector2.Dot(aside, side)), top, slope * side);
    }

    // A half slab has a deep bite where its other half fits. Alone and this small, it would look like a missing piece.
    private static Vector2[] Filled(Vector2[] outline) => [.. outline.Select((p, i) =>
    {
        var (a, b) = (outline[(i + outline.Length - 1) % outline.Length], outline[(i + 1) % outline.Length]);
        return Cross(p - a, b - p) < 0 ? Vector2.Lerp(p, (a + b) / 2, .8f) : p;
    })];

    // A splinter across the box's diagonal: long and pointed, yet as wide and deep as the other pebbles.
    private static Vector2[] Shard()
    {
        var turn = Matrix3x2.CreateRotation(MathF.PI / 4);
        return [.. Enumerable.Range(0, 5).Select(i =>
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / 5);
            return Vector2.Transform(new Vector2(cos, .66f * sin), turn);
        })];
    }

    // The sol4 cobble: a ring with two corners fallen onto their chords.
    private static Vector2[] Cobble(Random random)
    {
        var ring = new Vector2[7];
        for (var i = 0; i < ring.Length; i++)
        {
            var (sin, cos) = MathF.SinCos((i + (.4f * random.NextSingle())) * MathF.Tau / ring.Length);
            ring[i] = new(cos, sin);
        }

        ring[1] = Vector2.Lerp(ring[0], ring[2], .5f);
        ring[4] = Vector2.Lerp(ring[3], ring[5], .5f);
        return ring;
    }

    // Breaks off every corner sharper than 95 degrees: seen from the side, such a corner stands up as a spike.
    private static Vector2[] Blunted(Vector2[] outline) => [.. outline.SelectMany<Vector2, Vector2>((p, i) =>
    {
        var (a, b) = (outline[(i + outline.Length - 1) % outline.Length], outline[(i + 1) % outline.Length]);
        var sharp = Vector2.Dot(Vector2.Normalize(a - p), Vector2.Normalize(b - p)) > -.087f;
        return sharp ? [Vector2.Lerp(p, a, .28f), Vector2.Lerp(p, b, .28f)] : [p];
    })];

    private static Vector2[] Boxed(Vector2[] outline)
    {
        var low = outline.Aggregate(Vector2.Min);
        var high = outline.Aggregate(Vector2.Max);
        return [.. outline.Select(p => BoxLow + ((p - low) / (high - low) * (BoxHigh - BoxLow)))];
    }

    internal static Vector2 Middle(Vector2[] outline) => outline.Aggregate(Vector2.Zero, (sum, p) => sum + p) / outline.Length;

    internal static bool IsFan(Vector2[] outline, Vector2 middle) =>
        !outline.Where((p, i) => Cross(p - middle, outline[(i + 1) % outline.Length] - middle) <= 1e-5f).Any();

    private static float Cross(Vector2 a, Vector2 b) => (a.X * b.Y) - (a.Y * b.X);
}
