using System.Numerics;
using PlanetaryExpeditions;

/// <summary>PROTOTYPE (MARS-VOLUME-01): what raising some pebbles into blocks changes, and what it must leave alone.</summary>
internal static class PebbleVolumeCheck
{
    private const float SlopeEast = .15f, SlopeNorth = -.10f;

    public static void Run(Action<string, bool, string> check, RockGeometryObservations? observations = null)
    {
        // Steeper than the landing site, so that a stone that does not reach the ground would show.
        static float Ground(float east, float north) => SlopeEast * east + SlopeNorth * north;
        var pebbles = PebbleLayout.Build(out _, stocky: true);
        var context = FormattableString.Invariant($"volume-v1/slope-{SlopeEast}-{SlopeNorth}/layout:{RockGeometryObservations.LayoutKey(pebbles)}");
        var (flat, raised) = (Build(false), Build(true));
        var blocks = pebbles.Count(p => p.Raise > 1);
        var plates = pebbles.Count(p => PebbleShapes.FamilyOf(p) == PebbleShapes.Family.Plate);
        check("blocks repeat exactly", raised.SelectMany(s => s).SequenceEqual(Build(true).SelectMany(s => s)), $"{blocks} of {pebbles.Count} pebbles");
        check("blocks are a minority, and no plate is one", blocks > 0 && blocks < pebbles.Count / 4 && pebbles.All(p => p.Raise == 1 || PebbleShapes.FamilyOf(p) != PebbleShapes.Family.Plate), $"{100.0 * blocks / pebbles.Count:F1}% blocks, {100.0 * plates / pebbles.Count:F1}% plates");
        check("every stone keeps its plan and tone", flat.Zip(raised).All(s => s.First.Length == s.Second.Length && s.First.Zip(s.Second).All(v => v.First.Position.X == v.Second.Position.X && v.First.Position.Z == v.Second.Position.Z && v.First.Color == v.Second.Color)), $"{raised.Sum(s => s.Length) / 3} triangles, {flat.Sum(s => s.Length) / 3} without blocks");
        check("a stone that is no block does not change", pebbles.Select((p, i) => p.Raise > 1 || flat[i].SequenceEqual(raised[i])).All(same => same), $"{pebbles.Count - blocks} pebbles");

        // Every third vertex group of five is a side: its lowest corners must lie under the ground, all the way round.
        var shallowest = raised.Min(s => Enumerable.Range(0, s.Length / 15).Min(side => Above(s[15 * side]) * -1));
        check("every stone reaches into the ground on all sides", shallowest > 0.004f, $"shallowest foot {1000 * shallowest:F1} mm under the ground");

        observations?.Add(context, "raised_stone_fraction", "fraction", "without blocks", 0);
        observations?.Add(context, "raised_stone_fraction", "fraction", "with blocks", (double)blocks / pebbles.Count);
        observations?.Add(context, "plate_fraction", "fraction", "with blocks", (double)plates / pebbles.Count);
        Table("without blocks", flat);
        Table("with blocks", raised);

        // The shader fades its contact shadow out between 0.65 and 1 of its span: it ends, to the eye, halfway through.
        // That length against the mesh's own, for the scene's sun: elevation 20, azimuth 280.
        var away = Vector2.Normalize(new Vector2(MathF.Sin(float.DegreesToRadians(100)), -MathF.Cos(float.DegreesToRadians(100)))); // x, z
        var reach = 1 / MathF.Tan(float.DegreesToRadians(20));
        var worst = new Dictionary<string, float>();
        foreach (var (name, chosen) in new[] { ("blocks", true), ("others", false) })
        {
            var ratios = pebbles.Select((p, i) => (p, i)).Where(x => x.p.Raise > 1 == chosen).Select(x =>
            {
                var real = raised[x.i].Max(v => Vector2.Dot(new Vector2(v.Position.X, v.Position.Z) - x.p.Place, away) + (MathF.Max(0, Above(v)) * reach));
                return 0.825f * x.p.Radius * (0.6f + (x.p.Tall / x.p.Radius * reach)) / real;
            }).Order().ToArray();
            Console.WriteLine($"SHADOW {name}: painted over real length p10 {At(ratios, .1f):F2}, p50 {At(ratios, .5f):F2}, p90 {At(ratios, .9f):F2}");
            worst[name] = ratios.Max(r => MathF.Abs(r - 1));
        }

        check("the blocks' contact shadows fit their stones no worse than the other pebbles' do", worst["blocks"] <= worst["others"], $"off by {100 * worst["blocks"]:F0}% at most, the others by {100 * worst["others"]:F0}%");

        float Above(Vertex v) => v.Position.Y - Ground(v.Position.X, -v.Position.Z);

        void Table(string name, List<Vertex[]> stones)
        {
            var rows = stones.Select((s, i) => (Seed: pebbles[i].Seed, Family: PebbleShapes.FamilyOf(pebbles[i]), Block: name == "with blocks" && pebbles[i].Raise > 1, Ratio: s.Max(Above) / Width(s, pebbles[i]))).ToArray();
            foreach (var family in Enum.GetValues<PebbleShapes.Family>()) Row(family.ToString(), rows.Where(r => r.Family == family));
            Row("(blocks only)", rows.Where(r => r.Block));
            Row("all", rows);

            void Row(string label, IEnumerable<(int Seed, PebbleShapes.Family, bool, float Ratio)> some)
            {
                var r = some.Select(x => x.Ratio).Order().ToArray();
                if (r.Length > 0 && observations is not null)
                {
                    var groupContext = context + "/group:" + label + "/cohort:" + RockGeometryObservations.CohortKey(some.Select(x => x.Seed));
                    observations.Add(groupContext, "height_width_p10", "ratio", name, At(r, .1f));
                    observations.Add(groupContext, "height_width_p50", "ratio", name, At(r, .5f));
                    observations.Add(groupContext, "height_width_p90", "ratio", name, At(r, .9f));
                    observations.Add(groupContext, "height_width_max", "ratio", name, r[^1]);
                    observations.Add(groupContext, "stones", "count", name, r.Length);
                }
                if (r.Length > 0) Console.WriteLine($"HEIGHT/WIDTH {name,-14} {label,-13} n {r.Length,3}  p10 {At(r, .1f):F2}  p50 {At(r, .5f):F2}  p90 {At(r, .9f):F2}  max {r[^1]:F2}");
            }
        }

        static float At(float[] sorted, float share)
        {
            var place = share * (sorted.Length - 1);
            return float.Lerp(sorted[(int)place], sorted[Math.Min((int)place + 1, sorted.Length - 1)], place - (int)place);
        }

        // The larger side of the stone's box in plan, along the stone's own axes.
        static float Width(Vertex[] stone, PebbleLayout.Pebble pebble)
        {
            var random = new Random(pebble.Seed);
            random.NextSingle();
            var turn = Matrix4x4.CreateRotationY(-MathF.Tau * random.NextSingle());
            var points = stone.Select(v => Vector3.Transform(v.Position, turn)).ToArray();
            return MathF.Max(points.Max(p => p.X) - points.Min(p => p.X), points.Max(p => p.Z) - points.Min(p => p.Z));
        }

        static List<Vertex[]> Build(bool stocky)
        {
            var (mesh, first) = (new List<Vertex>(), new List<int>());
            var output = Console.Out;
            Console.SetOut(TextWriter.Null);
            ClusteredRocks.AddReliefPebbles(mesh, (e, n) => Ground(e, n), PebbleShapes.Look.Families, first, stocky);
            Console.SetOut(output);
            first.Add(mesh.Count);
            return [.. first.Zip(first.Skip(1), (a, b) => mesh.GetRange(a, b - a).ToArray())];
        }
    }
}
