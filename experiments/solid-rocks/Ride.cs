using System.Numerics;
using PlanetaryExpeditions;

/// <summary>
/// How far Perseverance goes among the bricks' stones, stopping at them and going over them. The app's own rover from the
/// same 400 places and headings as an earlier trial with a rover made of boxes. Usage: --ride ASSETS TILE BRICKS [BRICKS ...].
/// </summary>
internal static partial class SolidRocksCheck
{
    private static void Ride(string assets, string terrain, IEnumerable<string> folders)
    {
        var tile = TerrainTile.Load(terrain);
        var stage = tile.GroundLevelStage();
        var ground = stage.Ground!;
        var random = new Random(41);
        var starts = Enumerable.Range(0, 400).Select(_ => (Angle: random.NextSingle() * MathF.Tau, Far: 30 * MathF.Sqrt(random.NextSingle()), Heading: random.NextSingle() * MathF.Tau))
            .Select(s => (At: new Vector2(s.Far * MathF.Sin(s.Angle), s.Far * MathF.Cos(s.Angle)), s.Heading)).ToArray();
        foreach (var folder in folders)
        {
            var site = SiteBricks.Load(folder, tile.SamplesSha256);
            var rocks = SolidRocks.From([.. site.Stones.Select(v => v.Position)], ground);
            if (site.Dunes.Length > 0 && SiteStones.Dunes) rocks = rocks.And(SolidRocks.Dunes([.. site.Dunes.Select(v => v.Position)], ground));
            Console.WriteLine($"{Path.GetFileName(Path.TrimEndingDirectorySeparator(folder))}: {rocks.Rocks.Count + rocks.Scenery} stones, the highest {rocks.Rocks.Max(r => r.Height) * 100:F0} cm");
            foreach (var climb in new[] { false, true })
            {
                Environment.SetEnvironmentVariable(RoverSuspension.Variable, climb ? "1" : "0");
                var robots = new RobotPilot(assets, stage);
                robots.CreateRoverDrive(stage, null); // reads the model once, before the threads
                using var own = new ThreadLocal<SolidRocks>(() => rocks.Over(ground)); // the list keeps notes while it looks: one for each thread
                var runs = starts.AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(s =>
                {
                    var drive = robots.CreateRoverDrive(stage, null)!;
                    drive.Enter(default);
                    if (drive.Move(s.At, MathF.IEEERemainder(s.Heading, MathF.Tau)) != RoverBlock.None) return (Metres: -1f, Why: drive.Blocked, What: "");
                    drive.Rocks = own.Value!;
                    var from = drive.Position;
                    for (var i = 0; i < 12_000 && drive.Blocked == RoverBlock.None && Gone(drive, from) < 50; i++) drive.Tick(Ahead);
                    return (Metres: Gone(drive, from), Why: drive.Blocked, What: drive.Reason());
                }).Where(r => r.Metres >= 0).ToArray();
                var far = runs.Select(r => r.Metres).Order().ToArray();
                Console.WriteLine($"  {(climb ? "going over them" : "stopping at them")}: {far.Count(m => m >= 50)} of {far.Length} go 50 m; median {far[far.Length / 2]:F1} m, a quarter stops before {far[far.Length / 4]:F1} m; by a stone {runs.Count(r => r.Why == RoverBlock.Rock)}, by something else {runs.Count(r => r.Why is not (RoverBlock.Rock or RoverBlock.None))}, too slow {runs.Count(r => r.Why == RoverBlock.None && r.Metres < 50)}");
                if (climb) foreach (var why in runs.Where(r => r.Why != RoverBlock.None).Take(8)) Console.WriteLine($"    {why.Metres:F1} m: {why.What}");
            }
        }
    }

    private static float Gone(RoverDrive drive, Vector3 from) => new Vector2(drive.Position.X - from.X, drive.Position.Z - from.Z).Length();
}
