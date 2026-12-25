using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using PlanetaryExpeditions;

// CPU companion to Program.WalkSectorRoute: no window, Vulkan, device control, or frame/similarity claims.
internal static class SectorSurvey
{
    private const int Hz = 60, Limit = 120 * Hz;
    private static readonly string[] Stops = ["start", "edge", "inside", "gap", "refused", "edge-back", "return"];
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static string FileHash(string path) { using var input = File.OpenRead(path); return Convert.ToHexStringLower(SHA256.HashData(input)); }
    private static readonly string[] RobotMeshes = ["perseverance-body", "perseverance-wheels", "ingenuity-body",
        "ingenuity-leg_01", "ingenuity-leg_02", "ingenuity-leg_03", "ingenuity-leg_04", "ingenuity-rotors_01", "ingenuity-rotors_02"];
    private static float[] Xyz(Vector3 v) => [v.X, v.Y, v.Z];
    private sealed record Pose(string Name, int Tick, float[] EyeM, float[] TargetM, float FovRad, string Contact);
    private sealed record Slot(Pose Pose, string PoseSha256, string ExpectedFrame, string FrameStatus = "NOT_MEASURED");
    private sealed record Run(int Ticks, long UnknownMoveRefusals, Slot[] Slots, string PoseStreamSha256);

    // All paths in stdout are relative to an evidence root, never locations on the operator's PC.
    public static void RunCli(string[] args)
    {
        var stdout = Console.Out;
        Console.SetOut(Console.Error); // existing terrain/robot load diagnostics must not corrupt JSON stdout
        try
        {
            if (args is ["--survey-selftest"]) { SelfTest(); SurveyVariantPlan.SelfTest(); stdout.WriteLine("{\"selftest\":\"PASS\"}"); return; }
            byte[]? baseline = null;
            if (args[0] == "--survey-plan")
            {
                if (args.Length is not (5 or 6)) throw new ArgumentException("Usage: --survey-plan <neutral-scene.json> <Sol3-folder> <points-folder> <terrain.json> [robot-assets-folder]");
                if (new FileInfo(args[1]).Length > 65536) throw new InvalidDataException("Baseline exceeds 64 KiB.");
                baseline = File.ReadAllBytes(args[1]);
                args = ["--survey", .. args[2..]];
            }
            if (args is not ["--survey", _, _, _] && args is not ["--survey", _, _, _, _])
                throw new ArgumentException("Usage: --survey <Sol3-folder> <points-folder> <terrain.json> [robot-assets-folder]");
            var tile = TerrainTile.Load(args[3]);
            var (stage, sector) = Sol3Coupon.Load(args[1], args[2]).PlaceIn(tile.GroundLevelStage(), tile.GroundVertices, tile.DrawnHeight, CouponPaint.Provenance);
            var withRobots = args.Length == 5;
            if (withRobots) stage = new RobotPilot(args[4], stage).View(stage, "pair");
            var run = Replay(stage, sector, Limit);
            stdout.WriteLine(JsonSerializer.Serialize(new
            {
                schema = "planetary-sector-survey/1", route = "sector-route", ticks_per_second = Hz,
                camera_start = withRobots ? "pair" : "terrain", coordinate_frame = "engine XYZ metres; +X east, +Y up, -Z north",
                sector_placement = "ILLUSTRATIVE", sources = new {
                    sol3 = Sol3Coupon.SourceId, stereo_sha256 = FileHash(Path.Combine(args[2], "xyr.IMG")),
                    terrain_manifest_sha256 = FileHash(args[3]), terrain_heights_sha256 = FileHash(Path.ChangeExtension(args[3], ".f32")),
                    sector_tile_sha256 = FileHash(Path.Combine(args[1], "terrain-tile.npz")),
                    route_robot_meshes = withRobots ? RobotMeshes.Select(name => new { name, sha256 = FileHash(Path.Combine(args[4], name + ".f32")) }).ToArray() : null
                }, observation = run, diagnosis = "NOT_MEASURED", proposed_recipe = (string?)null, decision = "HOLD", rollback = "NOT_APPLIED",
                pose_replay_key = run.PoseStreamSha256,
                experiment_plan = baseline is null ? null : SurveyVariantPlan.Prepare(baseline, run.PoseStreamSha256)
            }, Json));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or InvalidOperationException or UnauthorizedAccessException or JsonException)
        {
            Console.Error.WriteLine(e.Message);
            stdout.WriteLine("{\"schema\":\"planetary-sector-survey/1\",\"decision\":\"HOLD\",\"observation\":null}");
            Environment.ExitCode = 2;
        }
        finally { Console.SetOut(stdout); }
    }

    private static Run Replay(Stage stage, MeasuredSector sector, int limit)
    {
        if (!ReferenceEquals(stage.Contact, sector) || stage.Ground is null) throw new InvalidDataException("Missing sector contact");
        var camera = new WalkCamera(stage);
        Vector2 Feet() => new(camera.Eye.X, -camera.Eye.Z);
        string Support() => sector.At(Feet()).Kind switch
        {
            ContactKind.Fallback => "COARSE_TERRAIN", ContactKind.Measured => "OBSERVED_SECTOR",
            ContactKind.MadeUp => "INTERPOLATED", _ => throw new InvalidDataException("Traversal lacks walkable contact")
        };
        var slots = new List<Slot>();
        using var trace = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Record(int tick, string? name)
        {
            var pose = new Pose(name ?? "", tick, Xyz(camera.Eye), Xyz(camera.Target), stage.FieldOfView, Support());
            var bytes = JsonSerializer.SerializeToUtf8Bytes(pose, Json);
            trace.AppendData(bytes);
            trace.AppendData("\n"u8);
            if (name is not null) slots.Add(new(pose, Hash(bytes), $"route-{name}.png"));
        }
        Record(0, "start");
        var start = Feet();
        var route = new SectorRoute(sector, start);
        var blocked = sector.Counts.RefusedUnknown;
        var tick = 0;
        while (!route.Done && tick < limit)
        {
            var name = route.Step(camera, sector, 1f / Hz);
            Record(++tick, name);
        }
        if (!route.Done || !slots.Select(x => x.Pose.Name).SequenceEqual(Stops)
            || sector.Counts.RefusedUnknown <= blocked || Vector2.Distance(Feet(), start) >= .001f)
            throw new InvalidDataException("The bounded route did not complete its return and refusal witness");
        return new(tick, sector.Counts.RefusedUnknown - blocked, [.. slots], Convert.ToHexStringLower(trace.GetHashAndReset()));
    }

    private static void SelfTest()
    {
        const int size = 100;
        var sector = SectorCheck.Flat(size, (x, y) => x is >= 49 and < 60 && y is >= 49 and < 60,
            new(Vector2.Zero, Vector2.UnitY));
        var stage = new Stage("survey fixture", new(0, 2, 1), new(0, 0, 0), 100, default, 60,
            _ => new([]), sector.Ground, Contact: sector);
        var one = Replay(stage, sector, Limit);
        var two = Replay(stage, sector, Limit);
        void Require(bool pass, string name) { if (!pass) throw new InvalidDataException("Failed: " + name); Console.WriteLine("PASS " + name); }
        Require(JsonSerializer.Serialize(one, Json) == JsonSerializer.Serialize(two, Json), "full replay repeat");
        Require(one.Slots.Length == 7 && one.Slots.All(s => s.FrameStatus == "NOT_MEASURED"), "all frame slots unmeasured");
        Require(one.Slots.All(s => s.PoseSha256 == Hash(JsonSerializer.SerializeToUtf8Bytes(s.Pose, Json))) &&
            one.Slots.Select(s => s.PoseSha256).Distinct().Count() == 7, "pose hashes");
        Require(one.Slots.Zip(one.Slots.Skip(1)).All(p => p.First.Pose.Tick < p.Second.Pose.Tick), "ordered ticks");
        Require(one.Slots.Any(s => s.Pose.Contact == "OBSERVED_SECTOR") && one.Slots.Any(s => s.Pose.Contact == "COARSE_TERRAIN"), "different support kinds");
        var variant = Replay(stage with { Eye = new(.11f, 2, 1) }, sector, Limit);
        Require(variant.PoseStreamSha256 != one.PoseStreamSha256, "different starting view changes replay key");
        void MustReject(Action action, string name) { try { action(); } catch (InvalidDataException) { Require(true, name); return; } throw new InvalidDataException("Accepted: " + name); }
        MustReject(() => Replay(stage, sector, 1), "budget exhausted");
        MustReject(() => Replay(stage with { Contact = null }, sector, Limit), "no collision provider");
        var unknown = sector.ToScene(new(.052f, .052f));
        MustReject(() => Replay(stage with { Eye = new(unknown.X, 2, -unknown.Y) }, sector, Limit), "start on unknown surface");
    }
}
