using System.Numerics;
using PlanetaryExpeditions;

/// <summary>Compares the pebble looks without a window: what must not change, and how varied the silhouettes are.</summary>
internal static class PebbleShapeCheck
{
    private const int Grid = 48;
    private const int Turns = 24;
    private const int SampleStride = 5;
    private const float SlopeEast = .05f, SlopeNorth = -.03f;

    public static void Run(Action<string, bool, string> check, RockGeometryObservations? observations = null)
    {
        static float? Slope(float east, float north) => SlopeEast * east + SlopeNorth * north;
        var pebbles = PebbleLayout.Build(out _);
        var context = FormattableString.Invariant($"silhouette-v1/slope-{SlopeEast}-{SlopeNorth}/grid{Grid}/rot{Turns}/every{SampleStride}/layout:{RockGeometryObservations.LayoutKey(pebbles)}");
        var single = Build(PebbleShapes.Look.Single);
        var low = Report("single", single);
        foreach (var look in new[] { PebbleShapes.Look.Families })
        {
            var shaped = Build(look);
            check($"{look} pebbles repeat exactly", shaped.SelectMany(p => p).SequenceEqual(Build(look).SelectMany(p => p)), $"{shaped.Count} pebbles");
            var (size, tone, inward) = (0f, 0f, 0);
            for (var i = 0; i < shaped.Count; i++)
            {
                size = MathF.Max(size, Vector3.Distance(Extent(shaped[i], pebbles[i]), Extent(single[i], pebbles[i])));
                tone = MathF.Max(tone, Vector3.Distance(shaped[i][0].Color, single[i][0].Color));
                // A closed, outward-facing shell over open ground: the sides look away from the middle, the top looks up.
                inward += Enumerable.Range(0, shaped[i].Length / 3).Count(t => (t % 5 == 4) && shaped[i][3 * t].Normal.Y <= 0);
            }

            check($"{look} pebbles keep each place, width, depth, height and tone", size < 1e-4f && tone < 1e-6f, $"largest difference {size * 1000:F3} mm");
            check($"{look} pebbles have no overturned top", inward == 0, $"{shaped.Sum(p => p.Length) / 3} triangles");
            var spread = Report(look.ToString(), shaped);
            check($"{look} silhouettes differ more than the single shape's", spread.Above > low.Above && spread.Side > low.Side, $"above {spread.Above:F3}, side {spread.Side:F3}");
        }

        List<Vertex[]> Build(PebbleShapes.Look look)
        {
            var (mesh, first) = (new List<Vertex>(), new List<int>());
            var output = Console.Out;
            Console.SetOut(TextWriter.Null);
            ClusteredRocks.AddReliefPebbles(mesh, Slope, look, first);
            Console.SetOut(output);
            first.Add(mesh.Count);
            return [.. first.Zip(first.Skip(1), (a, b) => mesh.GetRange(a, b - a).ToArray())];
        }

        // Along the pebble's own axes: width, depth, and height above its place.
        static Vector3 Extent(Vertex[] stone, PebbleLayout.Pebble pebble)
        {
            var turn = Matrix4x4.CreateRotationY(-Turn(pebble));
            var points = stone.Select(v => Vector3.Transform(v.Position - new Vector3(pebble.Place.X, 0, pebble.Place.Y), turn)).ToArray();
            return new(points.Max(p => p.X) - points.Min(p => p.X), stone.Max(v => v.Position.Y), points.Max(p => p.Z) - points.Min(p => p.Z));
        }

        static float Turn(PebbleLayout.Pebble pebble)
        {
            var random = new Random(pebble.Seed);
            random.NextSingle();
            return MathF.Tau * random.NextSingle();
        }

        // Mean share of area two pebbles do not have in common, scaled to one size, at the turn where they match best.
        (float Above, float Side) Report(string name, List<Vertex[]> stones)
        {
            var above = Spread(stones, 90);
            var side = Spread(stones, 25);
            Console.WriteLine($"SHAPES {name}: {stones.Sum(s => s.Length) / 3} triangles; silhouettes differ by {above:P1} from above, {side:P1} seen 25 degrees down");
            observations?.Add(context, "normalized_silhouette_distance_overhead", "fraction", name, above);
            observations?.Add(context, "normalized_silhouette_distance_25deg", "fraction", name, side);
            observations?.Add(context, "mesh_triangles", "count", name, stones.Sum(s => s.Length) / 3);
            observations?.Add(context, "stones", "count", name, stones.Count);
            return (above, side);
        }
    }

    private static float Spread(List<Vertex[]> stones, float down)
    {
        var some = stones.Where((_, i) => i % SampleStride == 0).ToArray(); // 121 stones, 7260 pairs
        var masks = some.AsParallel().AsOrdered().Select(s => Enumerable.Range(0, Turns).Select(t => Mask(s, MathF.Tau * t / Turns, down)).ToArray()).ToArray();
        var total = Enumerable.Range(0, masks.Length).AsParallel().Sum(i =>
        {
            var sum = 0.0;
            for (var j = i + 1; j < masks.Length; j++) sum += masks[j].Min(m => Unshared(masks[i][0], m));
            return sum;
        });
        return (float)(total / (masks.Length * (masks.Length - 1) / 2));
    }

    private static double Unshared(ulong[] a, ulong[] b)
    {
        var (both, any) = (0, 0);
        for (var i = 0; i < a.Length; i++)
        {
            both += BitOperations.PopCount(a[i] & b[i]);
            any += BitOperations.PopCount(a[i] | b[i]);
        }

        return 1.0 - ((double)both / any);
    }

    // The visible part (above the ground's slope at its foot) as seen from one side, centred and scaled to equal area.
    private static ulong[] Mask(Vertex[] stone, float turn, float down)
    {
        var foot = stone.Min(v => v.Position.Y);
        var middle = (stone.Aggregate(new Vector3(float.MaxValue), (m, v) => Vector3.Min(m, v.Position)) + stone.Aggregate(new Vector3(float.MinValue), (m, v) => Vector3.Max(m, v.Position))) / 2;
        var tall = stone.Max(v => v.Position.Y) - foot;
        var buried = tall > 0.09f ? 0.09f : tall * 0.52f; // as AddPiece and AddShaped bury them
        var (sin, cos) = MathF.SinCos(float.DegreesToRadians(down));
        var spin = Matrix4x4.CreateRotationY(turn);
        var flat = stone.Select(v =>
        {
            var p = Vector3.Transform(v.Position - middle, spin);
            var up = MathF.Max(v.Position.Y - foot - buried, 0);
            return new Vector2(p.X, (up * cos) - (p.Z * sin));
        }).ToArray();
        var mask = Draw(flat, Vector2.Zero, 1 / flat.Max(p => p.Length()));
        var (area, sum) = Weigh(mask);
        var scale = MathF.Sqrt(0.30f * Grid * Grid / area) / flat.Max(p => p.Length());
        var centre = ((sum / area) - new Vector2(Grid / 2f)) / (Grid / 2f) * flat.Max(p => p.Length());
        return Draw(flat, centre, scale);
    }

    private static (int Area, Vector2 Sum) Weigh(ulong[] mask)
    {
        var (area, sum) = (0, Vector2.Zero);
        for (var i = 0; i < Grid * Grid; i++)
        {
            if ((mask[i / 64] >> (i % 64) & 1) == 0) continue;
            area++;
            sum += new Vector2((i % Grid) + .5f, (i / Grid) + .5f);
        }

        return (area, sum);
    }

    private static ulong[] Draw(Vector2[] flat, Vector2 centre, float scale)
    {
        var mask = new ulong[Grid * Grid / 64];
        for (var t = 0; t < flat.Length; t += 3)
        {
            var (a, b, c) = (Place(flat[t]), Place(flat[t + 1]), Place(flat[t + 2]));
            var (low, high) = (Vector2.Min(a, Vector2.Min(b, c)), Vector2.Max(a, Vector2.Max(b, c)));
            for (var y = Math.Max(0, (int)low.Y); y <= Math.Min(Grid - 1, (int)high.Y); y++)
            {
                for (var x = Math.Max(0, (int)low.X); x <= Math.Min(Grid - 1, (int)high.X); x++)
                {
                    var p = new Vector2(x + .5f, y + .5f);
                    var (u, v, w) = (Side(a, b, p), Side(b, c, p), Side(c, a, p));
                    if ((u >= 0 && v >= 0 && w >= 0) || (u <= 0 && v <= 0 && w <= 0)) mask[((y * Grid) + x) / 64] |= 1UL << (((y * Grid) + x) % 64);
                }
            }
        }

        return mask;

        Vector2 Place(Vector2 p) => new Vector2(Grid / 2f) + ((p - centre) * scale * Grid / 2f);
        static float Side(Vector2 a, Vector2 b, Vector2 p) => ((b.X - a.X) * (p.Y - a.Y)) - ((b.Y - a.Y) * (p.X - a.X));
    }
}
