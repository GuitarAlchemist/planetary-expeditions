using System.Numerics;
using PlanetaryExpeditions;

/// <summary>
/// Perseverance's six wheels on the ground measured at the stop of sol 709. The app's own rover, arms and speed, three ways:
/// on the 1 m tile as today, on the 2 cm grid read right under each wheel, and with the grid's own triangles under the whole
/// tread. How far each wheel is off the measured ground is worked out here, apart from the drive.
/// </summary>
internal static partial class MeasuredGroundCheck
{
    private static readonly RoverDrive.Stick Ahead = new(1, 0), Right = new(0, 1);

    private readonly record struct Stand(float[] Gaps, bool Measured);

    private static void Wheels(string assets, TerrainTile tile, MeasuredGround ground, string? routes, string? only)
    {
        var stage = tile.GroundLevelStage();
        var robots = new RobotPilot(assets, stage);
        var probe = robots.CreateRoverDrive(stage, null)!;
        var arms = probe.Suspension!;
        var (low, solid) = MeasuredPieces.Solid(ground);
        Console.WriteLine($"{solid.Rocks.Count} pieces of a square metre; the even ground under them lies {low.Drop * 100:F1} cm below the smoothed relief");

        // Every half metre, eight headings: only where all six treads lie wholly on measured posts.
        var e = ground.Edges;
        var starts = (from x in Steps(e.West + 1.6f, e.East - 1.6f, .5f)
                      from y in Steps(e.South + 1.6f, e.North - 1.6f, .5f)
                      from h in Enumerable.Range(0, 8)
                      select (At: new Vector2(x, -y), Heading: MathF.IEEERemainder(h * MathF.PI / 4, MathF.Tau))).ToArray();
        var level = arms.Solve(new float[RoverSuspension.Wheels]);
        starts = [.. starts.AsParallel().AsOrdered().Where(s => Contact(ground, arms, level, Flat(s.At, s.Heading), out _).Measured)];
        Console.WriteLine($"{starts.Length} starts with all six wheels on measured ground");

        foreach (var (name, height) in new (string, Func<float, float, float?>)[] { ("on the 1 m tile, as today", (a, b) => tile.DrawnHeight(a, b)), ("on the 2 cm grid, one point under each wheel", ground.Height) })
        {
            var drive = robots.CreateRoverDrive(stage, null)!;
            drive.Ground = height;
            var why = new Dictionary<RoverBlock, int>();
            var gaps = new List<float>();
            foreach (var s in starts)
            {
                var block = drive.Place(s.At, s.Heading, out var pose);
                why[block] = why.GetValueOrDefault(block) + 1;
                if (block == RoverBlock.None) gaps.AddRange(Contact(ground, arms, level, pose, out _).Gaps);
            }

            Console.WriteLine($"{name}: {string.Join(", ", why.OrderByDescending(w => w.Value).Select(w => $"{(w.Key == RoverBlock.None ? "stands" : w.Key)} {w.Value}"))}");
            Say("  standing", gaps);
        }

        var ticks = new System.Collections.Concurrent.ConcurrentBag<float>();
        var lean = new System.Collections.Concurrent.ConcurrentBag<float>();
        using var own = new ThreadLocal<SolidRocks>(() => solid.Over(low.At));
        var random = new Random(709);
        var some = starts.OrderBy(_ => random.Next()).Take(int.Parse(routes ?? "120")).ToArray();
        foreach (var turning in new[] { false, true }.Where(t => only is null || t == (only == "turn")))
        {
            ticks.Clear();
            lean.Clear();
            var runs = some.AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select((float Metres, float Turned, string End, string What, float Off) ((Vector2 At, float Heading) s) =>
            {
                var drive = robots.CreateRoverDrive(stage, null)!;
                // Set down from above: what it already stood in when it is told of it, the drive ignores until it has left it.
                drive.Ground = (a, b) => low.At(a, b) + 1;
                drive.Enter(default);
                if (drive.Move(s.At, s.Heading) != RoverBlock.None) return (0, 0, "start refused: even ground", "", 0);
                drive.Rocks = own.Value!;
                drive.Ground = low.At;
                var first = drive.Move(s.At + (new Vector2(-MathF.Sin(s.Heading), MathF.Cos(s.Heading)) * .03f), s.Heading);
                if (first != RoverBlock.None) return (0, 0, $"start refused: {first}", drive.Rock is null ? "" : drive.Reason(), 0);
                var from = drive.Position;
                var (last, gone, turned, heading, off) = (from, 0f, 0f, drive.Heading, 0f);
                for (var i = 0; i < 1500; i++)
                {
                    drive.Tick(turning ? Right : Ahead);
                    gone += Vector3.Distance(drive.Position, last);
                    turned += MathF.Abs(MathF.IEEERemainder(drive.Heading - heading, MathF.Tau));
                    (last, heading) = (drive.Position, drive.Heading);
                    if (drive.Blocked != RoverBlock.None) return (gone, turned, drive.Blocked.ToString(), drive.Reason(), off);
                    if (i % 6 != 0) continue;
                    var stand = Contact(ground, arms, arms.Solve(drive.Lifts.ToArray(), Steers(drive)), Pose(drive), out var up);
                    if (!stand.Measured) return (gone, turned, "leaves the measured ground", "", off);
                    foreach (var gap in stand.Gaps) ticks.Add(gap);
                    lean.Add(MathF.Acos(MathF.Min(1, up)) * 180 / MathF.PI);
                    off = MathF.Max(off, stand.Gaps.Max(MathF.Abs));
                }

                return (gone, turned, "time is over", "", off);
            }).ToArray();
            Console.WriteLine($"on the grid's own triangles, {(turning ? "turning on the spot" : "straight ahead")}, {runs.Length} routes: {(turning ? $"{runs.Sum(r => r.Turned) * 180 / MathF.PI:F0} degrees" : $"{runs.Sum(r => r.Metres):F0} m")} in all; {string.Join(", ", runs.GroupBy(r => r.End).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}"))}");
            Say("  rolling", [.. ticks]);
            if (!lean.IsEmpty) Console.WriteLine($"  the body leans {lean.Order().ElementAt(lean.Count / 2):F1} degrees (median), {lean.Max():F1} at most");
            foreach (var r in runs.Where(r => r.What != "").GroupBy(r => r.What.Split(", ")[^1]).OrderByDescending(g => g.Count()).Take(8)) Console.WriteLine($"  stopped at the {r.Key}: {r.Count()}, for instance {r.First().What} after {r.First().Metres:F1} m");
        }
    }

    /// <summary>Straight across the whole square, over what was filled and invented too, and among the stones that are drawn there.</summary>
    private static void Across(string assets, TerrainTile tile, MeasuredGround ground, string place, int every)
    {
        var stage = tile.GroundLevelStage();
        var robots = new RobotPilot(assets, stage);
        var arms = robots.CreateRoverDrive(stage, null)!.Suspension!;
        var (low, solid) = MeasuredPieces.Solid(ground);
        var site = SiteBricks.Load(place, tile.SamplesSha256);
        var stones = SolidRocks.From([.. site.Stones.Select(v => v.Position)], (a, b) => ground.Inside(a, b) ? ground.Height(a, b) : null);
        var all = solid.And(stones);
        var e = ground.Edges;
        var starts = Enumerable.Range(0, 9).Where(i => i % every == 0).SelectMany(i => new[]
        {
            (At: new Vector2(float.Lerp(e.West + 3, e.East - 3, i / 8f), -(e.South + 2.5f)), Heading: MathF.PI), // north
            (At: new Vector2(e.West + 2.5f, -float.Lerp(e.South + 3, e.North - 3, i / 8f)), Heading: -MathF.PI / 2), // east
        }).ToArray();
        using var own = new ThreadLocal<SolidRocks>(() => all.Over(low.At));
        var runs = starts.AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(s =>
        {
            var drive = robots.CreateRoverDrive(stage, null)!;
            drive.Ground = (a, b) => low.At(a, b) + 1;
            drive.Enter(default);
            if (drive.Move(s.At, s.Heading) != RoverBlock.None) return (Metres: 0f, End: "start refused");
            drive.Rocks = own.Value!;
            drive.Ground = low.At;
            if (drive.Move(s.At + (new Vector2(-MathF.Sin(s.Heading), MathF.Cos(s.Heading)) * .03f), s.Heading) != RoverBlock.None) return (Metres: 0f, End: $"start refused, {drive.Reason()}");
            var from = drive.Position;
            for (var i = 0; i < 4200 && drive.Blocked == RoverBlock.None; i++) drive.Tick(Ahead);
            return (Metres: Vector3.Distance(from, drive.Position), End: drive.Blocked is RoverBlock.UnknownGround or RoverBlock.UnknownRocks ? "reaches the other side" : $"stopped, {drive.Reason()}");
        }).ToArray();
        Console.WriteLine($"across the square, {runs.Length} routes, with {stones.Rocks.Count} stones of 3 cm and more: {runs.Sum(r => r.Metres):F0} m in all; {runs.Count(r => r.End.StartsWith("reaches"))} reach the other side");
        foreach (var r in runs) Console.WriteLine($"  {r.Metres:F1} m: {r.End}");
    }

    private static IEnumerable<float> Steps(float from, float to, float step)
    {
        for (var i = 0; from + (i * step) <= to; i++) yield return from + (i * step);
    }

    private static void Say(string what, List<float> gaps)
    {
        if (gaps.Count == 0) { Console.WriteLine($"{what}: nothing to measure"); return; }
        var sorted = gaps.Select(MathF.Abs).Order().ToArray();
        float At(float share) => sorted[(int)((sorted.Length - 1) * share)] * 100;
        Console.WriteLine($"{what}: {sorted.Length} wheels; off the ground by {At(.5f):F2} cm (median), {At(.95f):F2} (95 of 100), {At(1):F2} at most; within 1 cm {100f * sorted.Count(g => g <= .01f) / sorted.Length:F1} %; {100f * gaps.Count(g => g > .01f) / sorted.Length:F1} % hang more than 1 cm over it, {100f * gaps.Count(g => g < -.01f) / sorted.Length:F1} % are more than 1 cm inside it");
    }

    private static Matrix4x4 Flat(Vector2 at, float heading) => Matrix4x4.CreateRotationY(-heading) * Matrix4x4.CreateTranslation(at.X, 0, at.Y);

    private static Matrix4x4 Pose(RoverDrive drive) => drive.Place(new(drive.Position.X, drive.Position.Z), drive.Heading, out var pose) == RoverBlock.None ? pose : throw new InvalidOperationException("the rover stands where it cannot");

    private static float[] Steers(RoverDrive drive) => drive.Steers.ToArray();

    // Positive: how far the lowest place of the tread hangs over the ground. Negative: how deep the ground reaches into it.
    private static Stand Contact(MeasuredGround ground, RoverSuspension arms, RoverSuspension.Shape shape, Matrix4x4 pose, out float up)
    {
        const float fine = .01f;
        var gaps = new float[RoverSuspension.Wheels];
        var measured = true;
        up = Vector3.TransformNormal(Vector3.UnitY, shape.Body * pose).Y;
        for (var i = 0; i < gaps.Length; i++)
        {
            var wheel = arms.Wheel(shape, i, pose);
            var (radius, half) = (arms.Radii[i], arms.HalfWidth);
            Matrix4x4.Invert(wheel, out var into);
            var deepest = float.NegativeInfinity;
            for (var a = -half - .05f; a <= half + .05f; a += fine)
                for (var f = -radius - .05f; f <= radius + .05f; f += fine)
                {
                    var over = Vector3.Transform(new(a, -radius, f), wheel);
                    if (ground.Height(over.X, -over.Z) is not { } height) { measured = false; continue; }
                    var p = Vector3.Transform(new Vector3(over.X, height, over.Z), into);
                    if (MathF.Abs(p.X) > half || MathF.Abs(p.Z) >= radius) continue;
                    if (ground.State(over.X, -over.Z) != MeasuredGround.Measured) measured = false;
                    deepest = MathF.Max(deepest, p.Y + MathF.Sqrt((radius * radius) - (p.Z * p.Z)));
                }

            gaps[i] = -deepest;
        }

        return new(gaps, measured);
    }
}
