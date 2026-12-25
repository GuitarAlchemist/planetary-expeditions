using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using PlanetaryExpeditions;

/// <summary>
/// The opt-in made-up craters and blocks: that the ground without them has not changed by a byte, and that with them one
/// still stands on what is drawn, only where there is data, among blocks that neither float nor turn inside out.
/// </summary>
internal static class MoonRegolithCheck
{
    private const int MostAddedTriangles = 150_000; // for the finer square and the blocks together
    private static readonly (string Name, RegolithStyle Style, uint Seed)[] Moons = [("phobos", RegolithStyle.Phobos, 401), ("deimos", RegolithStyle.Deimos, 402)];

    public static void Run(Action<string, bool, string> check)
    {
        var plane = MoonGroundCheck.Patch((e, n) => (e / 8) + (n / 16), hole: (_, _) => false);
        Unchanged("made-up plane", new MoonGround(plane, 7), "BD6FD2F0EBE0BED9CBEBFF16FD97E8BD34BB30386E38A0CE19EF6107EF91A1C2", check);

        // The facets from 0 to 40 m east and north of the start are missing: the hole's corner is the start itself.
        var holed = MoonGroundCheck.Patch((e, n) => (e / 8) + (n / 16), hole: (e, n) => e is >= 0 and < 40 && n is >= 0 and < 40);
        foreach (var (name, style, seed) in Moons)
        {
            var regolith = new MoonRegolith(style, seed);
            Craters(name, regolith, check);
            IndexParity(name, regolith, check);
            Ground($"{name} style, plane", plane, regolith, seed, check);

            var (bare, ground) = (new MoonGround(holed, seed), new MoonGround(holed, seed, regolith));
            Ground($"{name} style, plane with a hole", holed, regolith, seed, check);
            var invented = 0;
            for (var e = -97f; e <= 97; e += .37f)
                for (var n = -97f; n <= 97; n += .37f)
                    invented += ground.Height(e, n) is null == bare.Height(e, n) is null ? 0 : 1;
            check($"{name} style, carries exactly where the bare ground does", invented == 0 && ground.Height(20, 20) is null && ground.Height(-20, 20) is { }, "275 000 places, hole and edges included");

            var stopped = MoonGroundCheck.Walked(ground, MathF.PI / 2, 60, east: -10, north: 20).Eye;
            check($"{name} style, walking stops at the hole", stopped.X is > -.5f and <= 0, $"{stopped.X:F3} m east");

            var (one, two, other) = (Everything(plane, style, seed), Everything(plane, style, seed), Everything(plane, style, seed + 1));
            check($"{name} style, a seed always gives the same ground and blocks", one.SequenceEqual(two) && !one.SequenceEqual(other), Hash(one)[..16]);
        }

        // The same measure of both: Phobos is rougher and blockier.
        var (phobos, deimos) = (Measure(plane, Moons[0]), Measure(plane, Moons[1]));
        check("the two styles differ", phobos.Slope > 1.8 * deimos.Slope && phobos.Blocks > 2 * deimos.Blocks && phobos.Largest > deimos.Largest,
            $"root mean square slope {phobos.Slope:F3} and {deimos.Slope:F3}, {phobos.Blocks} and {deimos.Blocks} blocks, the largest {phobos.Largest:F2} and {deimos.Largest:F2} m wide");
    }

    public static void RunMeasured(string shapes, Action<string, bool, string> check)
    {
        foreach (var ((name, style, seed), hash) in Moons.Zip([
            "D52EA97562052D9C42CDAECBB9A2D820A667005CA65B00A5E5A63C7EF376F4A0", "DAF21CE2CEC4CA40A6A1966EA166119BB8838306AF395B1EBD77AB32A613B172"]))
        {
            var shape = MoonShape.Load(shapes, (int)seed);
            Unchanged(name, new MoonGround(shape, seed), hash, check);
            Ground($"{name} with regolith", shape, new MoonRegolith(style, seed), seed, check);
        }
    }

    /// <summary>The hash was taken from the ground's code as it was before there was any regolith.</summary>
    private static void Unchanged(string name, MoonGround ground, string hash, Action<string, bool, string> check)
    {
        var now = Hash(MoonGroundCheck.Mesh(ground));
        check($"{name}, without regolith not a byte changes", now == hash, now[..16]);
    }

    /// <summary>Independent full scan is the oracle, including the float neighbors of cell and crater boundaries.</summary>
    private static void IndexParity(string name, MoonRegolith regolith, Action<string, bool, string> check)
    {
        var (count, mismatches) = (0, 0);
        void Compare(float east, float north)
        {
            var expected = 0f;
            foreach (var crater in regolith.Craters) expected += crater.At(east, north);
            count++;
            if (BitConverter.SingleToInt32Bits(expected) != BitConverter.SingleToInt32Bits(regolith.Relief(east, north))) mismatches++;
        }
        for (var e = -100f; e <= 100; e += .5f)
            for (var n = -100f; n <= 100; n += .5f) Compare(e, n);
        var random = new Random(1234);
        for (var i = 0; i < 50_000; i++) Compare(240 * random.NextSingle() - 120, 240 * random.NextSingle() - 120);
        foreach (var crater in regolith.Craters)
            foreach (var sign in new[] { -1f, 1f })
            {
                var e = crater.East + sign * crater.Reach;
                var n = crater.North + sign * crater.Reach;
                Compare(e, crater.North); Compare(MathF.BitDecrement(e), crater.North); Compare(MathF.BitIncrement(e), crater.North);
                Compare(crater.East, n); Compare(crater.East, MathF.BitDecrement(n)); Compare(crater.East, MathF.BitIncrement(n));
            }
        for (var e = -120f; e <= 120; e += 8)
            for (var n = -120f; n <= 120; n += 8)
            {
                Compare(MathF.BitDecrement(e), MathF.BitDecrement(n));
                Compare(MathF.BitIncrement(e), MathF.BitIncrement(n));
            }
        check($"{name}, spatial index equals full scan bit for bit", mismatches == 0, $"{count} independent samples, {mismatches} mismatches");
    }

    private static void Craters(string name, MoonRegolith regolith, Action<string, bool, string> check)
    {
        var (sunk, raised, still, uneven) = (0, 0, 0, 0);
        foreach (var crater in regolith.Craters)
        {
            var turns = Enumerable.Range(0, 72).Select(i => i * MathF.Tau / 72).ToArray();
            float On(float angle, float part) => crater.At(
                crater.East + (part * crater.Outline(angle) * MathF.Cos(angle)), crater.North + (part * crater.Outline(angle) * MathF.Sin(angle)));
            var bottom = crater.At(crater.East, crater.North);
            sunk += MathF.Abs(bottom + crater.Depth) < 1e-4f ? 1 : 0;
            raised += turns.All(t => On(t, 1) > 0 && On(t, 1) > On(t, .8f) && On(t, 1) > On(t, 1.3f)) ? 1 : 0;
            still += turns.All(t => crater.At(crater.East + (crater.Reach * 1.001f * MathF.Cos(t)), crater.North + (crater.Reach * 1.001f * MathF.Sin(t))) == 0) ? 1 : 0;
            var outline = turns.Select(crater.Outline).ToArray();
            uneven += outline.Max() / outline.Min() > 1.08f && turns.Max(t => On(t, .5f)) - turns.Min(t => On(t, .5f)) > .02f * crater.Depth ? 1 : 0;
        }
        var all = regolith.Craters.Count;
        check($"{name} style, every crater has a sunken middle, a raised rim and an end", (sunk, raised, still) == (all, all, all) && all == regolith.Style.Tiers.Sum(t => t.Count), $"{all} craters");
        check($"{name} style, no crater is round", uneven == all, "outline and slopes both uneven");
    }

    private static void Ground(string name, MoonShape shape, MoonRegolith regolith, uint seed, Action<string, bool, string> check)
    {
        var (bare, ground) = (new MoonGround(shape, seed), new MoonGround(shape, seed, regolith));
        var (before, mesh) = (MoonGroundCheck.Mesh(bare), MoonGroundCheck.Mesh(ground));

        // Every drawn triangle in the walkable square at several places, and their whole area seen from above: no gap, no overlap.
        var (worst, area, triangles, cells) = (0f, 0.0, 0, 0);
        for (var i = 0; i < mesh.Count; i += 3)
        {
            var (a, b, c) = (mesh[i].Position, mesh[i + 1].Position, mesh[i + 2].Position);
            var middle = (a + b + c) / 3;
            if (MathF.Abs(middle.X) >= MoonGround.Walkable || MathF.Abs(middle.Z) >= MoonGround.Walkable || mesh[i].Normal.Y <= 0) continue;
            triangles++;
            area += Vector3.Cross(b - a, c - a).Y / 2;
            foreach (var p in new[] { middle, Vector3.Lerp(middle, a, .9f), Vector3.Lerp(middle, b, .9f), Vector3.Lerp(middle, c, .9f) })
                worst = MathF.Max(worst, MathF.Abs(p.Y - (ground.Height(p.X, -p.Z) ?? float.PositiveInfinity)));
        }
        var most = 0f;
        for (var e = -MoonGround.Walkable; e < MoonGround.Walkable; e++)
        {
            for (var n = -MoonGround.Walkable; n < MoonGround.Walkable; n++)
            {
                if (ground.Height(e + .5f, n + .5f) is not { } up) continue;
                cells++;
                most = MathF.Max(most, MathF.Abs(up - ground.Measured(e + .5f, n + .5f)!.Value));
            }
        }
        check($"{name}, stands on what is drawn, without gap or overlap", worst < .001f && Math.Abs(area - cells) < .01, $"{triangles} triangles, at most {worst * 1000:F3} mm apart, {area:F2} m2 for {cells} m2 of ground");
        check($"{name}, relief stays bounded", most > .3f * regolith.LargestRelief / 2 && most <= MoonGround.LargestBump + regolith.LargestRelief, $"at most {most:F2} m from the measured facets, {MoonGround.LargestBump + regolith.LargestRelief:F2} m allowed");

        // Outside the walkable square and its fade, the measured facets are the very same triangles in the same order.
        static IEnumerable<Vertex> Far(List<Vertex> from) => from.Where(v => MathF.Max(MathF.Abs(v.Position.X), MathF.Abs(v.Position.Z)) >= MoonGround.Half);
        check($"{name}, the measured horizon is untouched", Far(before).SequenceEqual(Far(mesh)), $"{Far(mesh).Count()} corners");
        check($"{name}, the start keeps its height", MathF.Abs((ground.Height(-.01f, -.01f) - bare.Height(-.01f, -.01f))!.Value) < .06f, $"{(ground.Height(-.01f, -.01f) - bare.Height(-.01f, -.01f)) * 1000:F0} mm of grain");

        foreach (var turn in new[] { MathF.PI, -MathF.PI / 2 })
        {
            var camera = MoonGroundCheck.Walked(ground, turn, 60, east: -10, north: -10);
            var far = MathF.Max(MathF.Abs(camera.Eye.X), MathF.Abs(camera.Eye.Z));
            check($"{name}, walks {(turn > 0 ? "south" : "west")} to the edge", far is > 95 and <= MoonGround.Walkable
                && MathF.Abs(camera.Eye.Y - ground.Height(camera.Eye.X, -camera.Eye.Z)!.Value - WalkCamera.EyeHeight) < 1e-4f, $"stopped at {far:F2} m, eye 2 m above the ground");
        }

        var ground0 = mesh.Count;
        Blocks(name, mesh, regolith.AddBlocks(mesh, ground.Height), ground, regolith.Style, check);
        var added = (mesh.Count - before.Count) / 3;
        check($"{name}, triangle budget", added is > 0 and <= MostAddedTriangles, $"{before.Count / 3} before, {added} more: {(ground0 - before.Count) / 3} ground and {(mesh.Count - ground0) / 3} blocks; {mesh.Count * 36L / 1e6:F1} MB in all");
    }

    internal static void Blocks(string name, List<Vertex> mesh, IReadOnlyList<MoonBlock> blocks, MoonGround ground, RegolithStyle style, Action<string, bool, string> check)
    {
        var (floating, inverted, open, high, shallowest) = (0, 0, 0, 0f, float.PositiveInfinity);
        foreach (var block in blocks)
        {
            var corners = mesh.GetRange(block.First, block.Count);
            var middle = corners.Aggregate(Vector3.Zero, (sum, v) => sum + v.Position) / corners.Count;
            float Over(Vector3 p) => p.Y - (ground.Height(p.X, -p.Z) ?? float.NegativeInfinity);
            var foot = float.NegativeInfinity; // the highest place of the base over the ground
            var (volume, edges, turned) = (0f, new Dictionary<(Vector3, Vector3), int>(), false);
            for (var i = 0; i < corners.Count; i += 3)
            {
                var (a, b, c) = (corners[i].Position, corners[i + 1].Position, corners[i + 2].Position);
                var (normal, cross) = (corners[i].Normal, Vector3.Cross(b - a, c - a));
                // Slivers have no reliable direction of their own; their stored normal is still checked against the middle.
                turned |= Vector3.Dot(normal, a - middle) <= 0 || (cross.Length() > 1e-5f && Vector3.Dot(Vector3.Normalize(cross), normal) < .99f);
                volume += Vector3.Dot(a - middle, cross) / 6;
                foreach (var edge in new[] { (a, b), (b, c), (c, a) })
                    edges[edge] = edges.GetValueOrDefault(edge) + 1;
                if (i == 0 || normal == corners[0].Normal)
                    foreach (var p in new[] { a, b, c, (a + b) / 2, (b + c) / 2, (c + a) / 2 }) foot = MathF.Max(foot, Over(p));
            }
            inverted += turned || volume <= 0 ? 1 : 0;
            open += edges.All(e => e.Value == 1 && edges.ContainsKey((e.Key.Item2, e.Key.Item1))) ? 0 : 1; // each edge once each way
            floating += foot < 0 && corners.Max(v => Over(v.Position)) > 0 ? 0 : 1;
            shallowest = MathF.Min(shallowest, -foot);
            high = MathF.Max(high, corners.Max(v => v.Position.Y) - ground.Height(block.East, block.North)!.Value);
        }
        var far = blocks.Max(b => MathF.Sqrt((b.East * b.East) + (b.North * b.North)));
        check($"{name}, no block floats", floating == 0, $"{blocks.Count} blocks, every base at least {shallowest * 1000:F0} mm under the ground");
        check($"{name}, no block is open or inside out", (inverted, open) == (0, 0), $"{inverted} turned, {open} open");
        check($"{name}, blocks stay near, low and few", blocks.Count <= style.Blocks && blocks.Count > style.Blocks / 2 && far <= MoonBlocks.Farthest && high <= MoonBlocks.Highest + .001f,
            $"{blocks.Count} of {style.Blocks}, within {far:F1} m, at most {high:F2} m high, under the 2 m eye");
    }

    private static (double Slope, int Blocks, float Largest) Measure(MoonShape plane, (string Name, RegolithStyle Style, uint Seed) moon)
    {
        var regolith = new MoonRegolith(moon.Style, moon.Seed);
        var (bare, ground) = (new MoonGround(plane, moon.Seed), new MoonGround(plane, moon.Seed, regolith));
        var (sum, count) = (0.0, 0);
        for (var e = -30f; e < 30; e += .5f)
            for (var n = -30f; n < 30; n += .5f, count++)
            {
                float Added(float east, float north) => (ground.Height(east, north) - bare.Height(east, north))!.Value;
                sum += Math.Pow(Added(e + .5f, n) - Added(e, n), 2) + Math.Pow(Added(e, n + .5f) - Added(e, n), 2);
            }
        var blocks = regolith.AddBlocks([], ground.Height);
        return (Math.Sqrt(sum / count) / .5, blocks.Count, blocks.Max(b => b.Width));
    }

    private static List<Vertex> Everything(MoonShape shape, RegolithStyle style, uint seed)
    {
        var regolith = new MoonRegolith(style, seed);
        var ground = new MoonGround(shape, 7, regolith); // the same bumps, so that only the regolith's seed can differ
        var mesh = MoonGroundCheck.Mesh(ground);
        regolith.AddBlocks(mesh, ground.Height);
        return mesh;
    }

    private static string Hash(List<Vertex> mesh) => Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(mesh))));
}
