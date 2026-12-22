using System.Numerics;
using PlanetaryExpeditions;

/// <summary>PROTOTYPE (MARS-FRACTAL-LOD-01): the finer levels of the blocks, and which of them a view gets.</summary>
internal static class PebbleLodCheck
{
    public static void Run(Action<string, bool, string> check)
    {
        static float? Ground(float east, float north) => (0.15f * east) - (0.10f * north);
        var (plain, _, _) = Build(false);
        var (mesh, fine, stones) = Build(true);
        check("the ordinary mesh does not change", mesh.SequenceEqual(plain), $"{mesh.Count / 3} triangles");
        check("finer levels repeat exactly", fine.SequenceEqual(Build(true).Fine), $"{stones.Count} blocks, {fine.Count / 3} triangles in store");

        var (nested, tones, inside, above, folded, foot, peak) = (true, true, 0f, 0f, 0, float.MinValue, 0f);
        var shift = new float[3];
        var counts = new int[4];
        foreach (var stone in stones)
        {
            var levels = new[] { mesh.GetRange(stone.Coarse.First, stone.Coarse.Count), Finer(0), Finer(1), Finer(2) };
            List<Vertex> Finer(int i) => fine.GetRange(stone.Finer[i].First, stone.Finer[i].Count);
            Vector2[] ring = [.. Feet(levels[0], 5)];
            for (var level = 0; level < levels.Length; level++)
            {
                counts[level] += levels[level].Count / 3;
                folded += Enumerable.Range(0, levels[level].Count / 3).Count(t => t % Faces(level) >= 2 && levels[level][3 * t].Normal.Y <= 0);
                foot = MathF.Max(foot, Feet3(levels[level], Faces(level)).Max(Above));
                if (level == 0) continue;
                nested &= level == 1 || Feet3(levels[level - 1], Faces(level - 1)).All(p => Feet3(levels[level], Faces(level)).Contains(p));
                tones &= levels[level].All(v => v.Color == levels[0][0].Color);
                inside = MathF.Max(inside, Feet(levels[level], Faces(level)).Max(p => Outside(ring, p)));
                above = MathF.Max(above, levels[level].Max(v => v.Position.Y) - levels[0].Max(v => v.Position.Y));
                peak = MathF.Max(peak, 1 - (levels[level].Max(v => Above(v.Position)) / levels[0].Max(v => Above(v.Position))));
                // How far the outline moves when this level replaces the one before.
                Vector2[] before = [.. Feet(levels[level - 1], Faces(level - 1))];
                shift[level - 1] = MathF.Max(shift[level - 1], Feet(levels[level], Faces(level)).Max(p => -Outside(before, p)) / stone.Width);
                Vector2[] after = [.. Feet(levels[level], Faces(level))];
                shift[level - 1] = MathF.Max(shift[level - 1], before.Max(p => Outside(after, p)) / stone.Width);
            }
        }

        check("each finer level keeps every corner of the one before", nested, $"{string.Join(", ", counts)} triangles for all {stones.Count} blocks");
        check("a finer block keeps its tone, and nearly its height", tones && peak < 0.08f, $"up to {100 * peak:F1}% lower");
        check("no finer corner leaves the footprint or rises above the block", inside < 1e-5f && above < 1e-5f, $"{1000 * inside:F4} mm outside, {1000 * above:F4} mm above");
        check("no finer face on the shoulder or top is overturned", folded == 0, $"{folded} faces");
        check("every finer block reaches into the ground on all sides", foot < -0.004f, $"shallowest foot {-1000 * foot:F1} mm under the ground");
        Console.WriteLine($"LOD the outline moves by at most {string.Join("%, ", shift.Select(s => (100 * s).ToString("F1")))}% of the width at levels 1, 2 and 3");

        PebbleLod Loaded(int fixedLevel = 0) => PebbleLod.For(StageMesh.WithFiner(mesh, fine, stones, fixedLevel))!;

        // A walk through the field and back, at 5 cm per step, with the 45 degree view 1440 pixels high.
        var lod = Loaded();
        var whole = lod.Draws is [var only] && only == new VertexRange(0, mesh.Count);
        var pixels = 720 / MathF.Tan(MathF.PI / 8);
        var (most, mostStones, mostDraws, switches, covered) = (0, 0, 0, 0, true);
        var way = Enumerable.Range(0, 400).Select(i => new Vector3(-9 + (0.05f * i), 0, 3.7f)).ToArray();
        foreach (var place in way.Concat(way.Reverse()))
        {
            var before = lod.Chosen.ToArray();
            lod.Update(place + new Vector3(0, Ground(place.X, -place.Z)!.Value + 0.6f, 0), pixels);
            switches += before.Zip(lod.Chosen).Count(l => l.First != l.Second);
            most = Math.Max(most, stones.Select((s, i) => PebbleLod.Extra(s, lod.Chosen[i])).Sum());
            mostStones = Math.Max(mostStones, lod.Chosen.Count(l => l > 0));
            mostDraws = Math.Max(mostDraws, lod.Draws.Count);
            covered &= lod.Draws.Sum(d => d.Count) / 3 == (mesh.Count / 3) + stones.Select((s, i) => PebbleLod.Extra(s, lod.Chosen[i])).Sum();
        }

        check("with no block near, one draw of the ordinary mesh", whole && lod.Chosen.All(l => l == 0) == (lod.Draws.Count == 1), "");
        check("a walk stays within the budget", most <= PebbleLod.TriangleBudget && mostStones is > 0 and <= PebbleLod.MostStones && mostDraws <= PebbleLod.MostDraws && covered, $"at most {most} more triangles, {mostStones} blocks, {mostDraws} draws; {switches} switches over {2 * way.Length} steps");

        var at = way[200] + new Vector3(0, 1, 0);
        lod.Update(at, pixels);
        var rest = Enumerable.Range(0, 200).Count(i => lod.Update(at + new Vector3(0.02f * MathF.Sin(i), 0, 0), pixels));
        check("a block does not flicker when the eye sways by 2 cm", rest <= 2, $"{rest} changes over 200 frames");
        var view = Matrix4x4.CreateLookTo(at, new(1, -0.4f, 0), Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 4, 16 / 9f, 0.1f, 1200);
        lod.Update(view, 1440);
        var chosen = lod.Chosen.ToArray();
        var turned = Matrix4x4.CreateLookTo(at, new(-1, -0.2f, 1), Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 4, 16 / 9f, 0.1f, 1200);
        check("turning on the spot changes no level", !lod.Update(turned, 1440) && chosen.Any(l => l > 0), $"{chosen.Count(l => l > 0)} blocks refined");
        lod.Update(at + new Vector3(0, 300, 0), pixels * 170);
        check("the telescope refines nothing far away", lod.Chosen.All(l => l == 0), "");

        // The camera's window can be larger: more blocks then ask for detail, and the budget decides at larger sizes.
        foreach (var high in new[] { 720, 1440, 2160 })
        {
            var other = Loaded();
            var (scale, sizes, used) = (high / 2 / MathF.Tan(MathF.PI / 8), new List<float>(), 0);
            foreach (var place in way.Concat(way.Reverse()))
            {
                var (eye, before) = (place + new Vector3(0, Ground(place.X, -place.Z)!.Value + 0.6f, 0), other.Chosen.ToArray());
                other.Update(eye, scale);
                sizes.AddRange(stones.Where((_, i) => Math.Min(before[i], other.Chosen[i]) == 0 && before[i] != other.Chosen[i]).Select(s => s.Width * scale / Vector3.Distance(eye, s.Place)));
                used = Math.Max(used, other.Chosen.Count(l => l > 0));
            }

            sizes.Sort();
            Console.WriteLine($"LOD {high} pixels high: {used} blocks refined at most; size when a block starts or stops being refined p50 {sizes[sizes.Count / 2]:F0}, p95 {sizes[(int)(0.95 * (sizes.Count - 1))]:F0}, max {sizes[^1]:F0} px");
        }

        MeshesStayApart(check, mesh, fine, stones, plain, [.. way.Select(p => p + new Vector3(0, Ground(p.X, -p.Z)!.Value + 0.6f, 0))], pixels);
        BadRangesAreRefused(check);
        DrawsAreCapped(check);

        static int Faces(int level) => level < 2 ? 5 : 7;
        float Above(Vector3 p) => p.Y - Ground(p.X, -p.Z)!.Value;
        static IEnumerable<Vector3> Feet3(List<Vertex> stone, int faces) => Enumerable.Range(0, stone.Count / (3 * faces)).Select(side => stone[3 * faces * side].Position);
        static IEnumerable<Vector2> Feet(List<Vertex> stone, int faces) => Feet3(stone, faces).Select(p => new Vector2(p.X, -p.Z));

        // Distance to the nearest edge: positive outside the ring, negative inside.
        static float Outside(Vector2[] ring, Vector2 p)
        {
            var (nearest, crossings) = (float.MaxValue, false);
            for (var i = 0; i < ring.Length; i++)
            {
                var (a, b) = (ring[i], ring[(i + 1) % ring.Length]);
                nearest = MathF.Min(nearest, Vector2.Distance(p, Vector2.Lerp(a, b, Math.Clamp(Vector2.Dot(p - a, b - a) / (b - a).LengthSquared(), 0, 1))));
                if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < a.X + ((p.Y - a.Y) / (b.Y - a.Y) * (b.X - a.X))) crossings = !crossings;
            }

            return nearest < 1e-6f ? 0 : crossings ? -nearest : nearest;
        }

        static (List<Vertex> Mesh, List<Vertex> Fine, List<LodStone> Stones) Build(bool finer)
        {
            var (mesh, fine, stones) = (new List<Vertex>(), new List<Vertex>(), new List<LodStone>());
            var output = Console.Out;
            Console.SetOut(TextWriter.Null);
            ClusteredRocks.AddReliefPebbles(mesh, Ground, PebbleShapes.Look.Families, stocky: true, finer: finer ? (fine, stones) : null);
            Console.SetOut(output);
            return (mesh, fine, stones);
        }
    }

    /// <summary>A has finer levels, B has none, and both exist before either is loaded, in both orders.</summary>
    private static void MeshesStayApart(Action<string, bool, string> check, List<Vertex> ordinary, List<Vertex> fine, List<LodStone> stones, List<Vertex> plain, Vector3[] way, float pixels)
    {
        var apart = true;
        foreach (var lastBuilt in "BA")
        {
            StageMesh? a = null, b = null;
            foreach (var name in lastBuilt == 'B' ? "AB" : "BA")
            {
                if (name == 'A') a = StageMesh.WithFiner(ordinary, fine, stones);
                else b = new([.. plain]);
            }

            foreach (var order in new[] { "ABA", "BAB" })
            {
                var seen = new Dictionary<char, string>();
                foreach (var name in order)
                {
                    // What the renderer does with a mesh: a fresh state for this copy, then one update per frame.
                    var loaded = name == 'A' ? a! : b!;
                    var lod = PebbleLod.For(loaded);
                    var frames = string.Join('|', way.Select(eye => { lod?.Update(eye, pixels); return Drawn(loaded, lod); }).Prepend(Drawn(loaded, lod)));
                    apart &= seen.TryAdd(name, frames) || seen[name] == frames;
                    apart &= name == 'A' ? lod!.Draws.Count > 1 : lod is null;
                }

                apart &= seen['B'] == string.Join('|', Enumerable.Repeat($"0+{plain.Count}", way.Length + 1));
                apart &= seen['A'].StartsWith($"0+{ordinary.Count}|", StringComparison.Ordinal) && seen['A'] != seen['B'];
            }
        }

        check("a mesh with levels and one without do not mix, whichever was built last", apart, $"A-B-A and B-A-B over {way.Length} frames each");

        // Two copies of one mesh: walking with the first leaves the second as it was.
        var mesh = StageMesh.WithFiner(ordinary, fine, stones);
        var (first, second) = (PebbleLod.For(mesh)!, PebbleLod.For(mesh)!);
        foreach (var eye in way[..(way.Length / 2)]) first.Update(eye, pixels);
        check("each loaded copy keeps its own levels", first.Chosen.Any(l => l > 0) && second.Chosen.All(l => l == 0) && second.Draws.Count == 1, $"{first.Chosen.Count(l => l > 0)} blocks refined in one, none in the other");

        static string Drawn(StageMesh mesh, PebbleLod? lod) => lod is null ? $"0+{mesh.Vertices.Length}" : string.Join(' ', lod.Draws.Select(d => $"{d.First}+{d.Count}"));
    }

    private static void BadRangesAreRefused(Action<string, bool, string> check)
    {
        // Two stones of two triangles in an ordinary mesh of six, then one finer level of three triangles each.
        const int coarse = 18, length = 36;
        LodStone[] good = [Stone(new(3, 6), new(18, 9)), Stone(new(9, 6), new(27, 9))];
        var accepted = Problem(good) is null && Problem([]) is null && Problem([good[0]], coarse, 1) is null;
        (string What, string? Problem)[] bad =
        [
            ("a start inside a triangle", Problem([Stone(new(4, 6), new(18, 9))])),
            ("a count that cuts a triangle", Problem([Stone(new(3, 5), new(18, 9))])),
            ("a finer range that cuts a triangle", Problem([Stone(new(3, 6), new(18, 10))])),
            ("a negative start", Problem([Stone(new(-3, 6), new(18, 9))])),
            ("an empty range", Problem([Stone(new(3, 0), new(18, 9))])),
            ("an ordinary range past the ordinary mesh", Problem([Stone(new(15, 6), new(18, 9))])),
            ("a finer range inside the ordinary mesh", Problem([Stone(new(3, 6), new(15, 9))])),
            ("a finer range past the end", Problem([Stone(new(3, 6), new(30, 9))])),
            ("a count that would overflow", Problem([Stone(new(3, 6), new(18, int.MaxValue - 1))])),
            ("stones that overlap", Problem([good[0], Stone(new(6, 6), new(27, 9))])),
            ("stones out of order", Problem([good[1], good[0]])),
            ("a stone without its level", Problem([good[0], good[1] with { Finer = [] }])),
            ("an ordinary mesh longer than the mesh", Problem(good, length + 3)),
            ("an ordinary mesh that cuts a triangle", Problem([], coarse + 1)),
            ("a mesh that cuts a triangle", Problem([], coarse, 0, length + 1)),
            ("a level that does not exist", Problem(good, coarse, 2)),
        ];
        check("ranges are checked before anything can be uploaded", accepted && bad.All(b => b.Problem is not null), $"{bad.Length} bad ones refused{string.Concat(bad.Where(b => b.Problem is null).Select(b => $"; accepted {b.What}"))}");

        static LodStone Stone(VertexRange ordinary, VertexRange finer) => new(Vector3.Zero, 0.1f, ordinary, [finer]);
        static string? Problem(LodStone[] stones, int coarse = coarse, int fixedLevel = 0, int length = length)
        {
            try
            {
                _ = new StageMesh([.. new Vertex[length]], new([.. stones], coarse, fixedLevel));
                return null;
            }
            catch (ArgumentException error)
            {
                return error.Message;
            }
        }
    }

    /// <summary>More stones than the budget takes, all large on screen and none next to another: the most ranges there can be.</summary>
    private static void DrawsAreCapped(Action<string, bool, string> check)
    {
        const int count = 100;
        var ordinary = new List<Vertex>(new Vertex[(6 * count) + 3]);
        var finer = new List<Vertex>(new Vertex[6 * PebbleLod.Levels * count]);
        var stones = Enumerable.Range(0, count).Select(i => new LodStone(Vector3.Zero, 0.1f, new((6 * i) + 3, 3),
            [.. Enumerable.Range(0, PebbleLod.Levels).Select(level => new VertexRange(6 * ((PebbleLod.Levels * i) + level), 6))]));
        var lod = PebbleLod.For(StageMesh.WithFiner(ordinary, finer, stones))!;
        lod.Update(new Vector3(0, 1, 0), 2000);
        check("the draws are capped", lod.Draws.Count == PebbleLod.MostDraws && lod.Chosen.Count(l => l > 0) == PebbleLod.MostStones, $"{lod.Draws.Count} draws with {count} large stones apart from each other, the most there can be");
    }
}
