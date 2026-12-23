// Deterministic checks of the walking camera, without a window.
// Usage: dotnet run --project experiments/walk-camera [-- data/cache/jezero-landing.json [data/cache/jezero-landing-south.json]]
//        dotnet run --project experiments/walk-camera -- --moons <measured shapes folder> <native patch folder> [tiles]
// With a terrain tile, it also walks to that tile's four edges. With its southern neighbor too, it walks across the
// join and back, and tries neighbors that must be refused.
// With --moons, it compares the moons' ground with a projection of the same shapes made apart from the app.

using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.Json;
using PlanetaryExpeditions;

// Fast CPU witness: synthetic ridge, and optionally the actual Deimos shape cache. Never opens a window.
if (args is ["--deimos-normals"] or ["--deimos-normals", _])
{
    DeimosNormalsCheck.Run(Check, args.Length == 2 ? args[1] : null);
    return;
}

// Export only on explicit request; ordinary CI is unchanged. A receipt is written after rock checks complete.
string? observationPath = null;
RockGeometryObservations? observations = null;
if (args is ["--rock-observations", var path, ..])
{
    observationPath = Path.GetFullPath(path);
    if (File.Exists(observationPath)) throw new IOException("Refusing to overwrite rock observations.");
    observations = new RockGeometryObservations();
    args = args[2..];
}

const float Frame = 1 / 60f;
const float Tolerance = 0.01f;

// A 40 m square of sloping ground with a 4 m hole in its data, 5 to 9 m north of the start.
static float? Ground(float east, float north) =>
    MathF.Abs(east) > 20 || MathF.Abs(north) > 20 || (MathF.Abs(east) < 2 && north is > 5 and < 9) ? null : 0.1f * east;

static Stage Facing(float east, float north, Func<float, float, float?>? ground) => new(
    "check",
    Eye: Geometry.World(0, 0, WalkCamera.EyeHeight),
    Target: Geometry.World(east, north, WalkCamera.EyeHeight - 0.3f),
    ViewDistance: 100,
    ShadowCenter: Vector3.Zero,
    ShadowRadius: 10,
    BuildMesh: _ => new([]),
    ground);

static WalkCamera Walked(Stage stage, int forward, int right, float seconds, bool fast = false)
{
    var camera = new WalkCamera(stage);
    for (var i = 0; i < (int)MathF.Round(seconds / Frame); i++)
    {
        camera.Walk(forward, right, Frame, fast);
    }

    return camera;
}

var north = Facing(0, 10, Ground);
var east = Facing(10, 0, Ground);
var northEast = Facing(10, 10, Ground);

// Where one second of walking, at 3 m/s, ends: metres east and north. The eye stays 2 m above the ground there.
CheckPlace("forward, facing north", Walked(north, 1, 0, 1), 0, 3);
CheckPlace("back, facing north", Walked(north, -1, 0, 1), 0, -3);
CheckPlace("right, facing north", Walked(north, 0, 1, 1), 3, 0);
CheckPlace("left, facing north", Walked(north, 0, -1, 1), -3, 0);
CheckPlace("forward, facing east", Walked(east, 1, 0, 1), 3, 0);
CheckPlace("right, facing east", Walked(east, 0, 1, 1), 0, -3);
CheckPlace("forward and right is no faster", Walked(north, 1, 1, 1), 2.121f, 2.121f);
CheckPlace("fast", Walked(north, 1, 0, 0.25f, fast: true), 0, 3);
CheckPlace("stops before missing data", Walked(north, 1, 0, 5), 0, 5, within: 0.06f);
CheckPlace("stops at the edge", Walked(east, 1, 0, 30), 20, 0, within: 0.06f);
CheckPlace("slides along the edge", Walked(Facing(10, 1, Ground), 1, 0, 30), 20, 8.95f, within: 0.2f);
CheckPlace("slides into the corner", Walked(northEast, 1, 0, 30), 20, 20, within: 0.06f);

var stalled = new WalkCamera(north);
stalled.Walk(1, 0, seconds: 10, fast: true);
CheckPlace("a 10 s stall is not a leap", stalled, 0, 1.2f);

var looking = new WalkCamera(north);
looking.Look(MathF.PI / 2, 0);
looking.Walk(1, 0, 0.1f);
CheckPlace("walks where it looks", looking, 0.3f, 0);
looking.Look(0, 10);
Check("looking up stops at 85 degrees", MathF.Abs(looking.Direction.Y - MathF.Sin(85 * MathF.PI / 180)) < 1e-4f, $"{looking.Direction}");
looking.Walk(1, 0, 0.1f);
CheckPlace("looking up walks level and as fast", looking, 0.6f, 0);
looking.Reset();
Check("reset restores the exact view", looking.Eye == north.Eye && looking.Target == north.Target, $"{looking.Eye} {looking.Target}");

var view = Facing(0, 10, ground: null);
var still = Walked(view, 1, 1, 1);
still.Look(1, 1);
Check("a stage without ground stays fixed", still.Eye == view.Eye && still.Target == view.Target, $"{still.Eye}");

CheckNeighborLifetime();
CheckEmptyNeighbor();
CheckFractalSeeds();
RockGeometryObservations.CheckContract(Check);
PebbleShapeCheck.Run(Check, observations);
PebbleVolumeCheck.Run(Check, observations);
if (observationPath is not null) observations!.Save(observationPath);
PebbleLodCheck.Run(Check);
CheckSol4Foreground();
DustDevilGroundCheck.Run(Check);
MoonGroundCheck.Run(Check);
DeimosNormalsCheck.Run(Check);
MoonRegolithCheck.Run(Check);
if (args is ["--moons", var shapes, var native, ..])
{
    MoonGroundCheck.RunMeasured(shapes, native, Check);
    MoonRegolithCheck.RunMeasured(shapes, Check);    args = args[3..];
}

static void CheckSol4Foreground()
{
    static float? Slope(float east, float north) => 0.05f * east - 0.03f * north;
    static List<Vertex> Build(bool sol4)
    {
        var built = new List<Vertex>();
        ClusteredRocks.AddTo(built, Slope, sol4);
        return built;
    }

    var mesh = Build(true);
    Check("sol4 foreground is deterministic", mesh.SequenceEqual(Build(true)), $"{mesh.Count / 3} triangles");
    Check("sol4 foreground differs from clustered", !mesh.SequenceEqual(Build(false)), "compared");

    // A stone is a set of triangles that share corners. Each must reach below the ground.
    var parent = new Dictionary<Vector3, Vector3>();
    Vector3 Root(Vector3 p)
    {
        while (parent[p] != p) p = parent[p];
        return p;
    }

    foreach (var vertex in mesh) parent.TryAdd(vertex.Position, vertex.Position);
    for (var i = 0; i < mesh.Count; i += 3)
        for (var j = 1; j < 3; j++)
            parent[Root(mesh[i + j].Position)] = Root(mesh[i].Position);

    var stones = parent.Keys.GroupBy(Root).ToList();
    var floating = stones.Count(stone => stone.All(p => p.Y >= Slope(p.X, -p.Z)!.Value));
    Check("every sol4 stone reaches into the ground", stones.Count > 30 && floating == 0, $"{stones.Count} stones, {floating} floating");
}

static void CheckFractalSeeds()
{
    Vector2[] outline = [new(-1,-1), new(1,-1), new(1,1), new(-1,1)];
    var seed = FractalSlabOutline.PieceSeed(1729, slabIndex: 0, part: 0);
    var contours = FractalSlabOutline.Build(outline, seed);
    Check("same fractal seed gives the same outline",
        contours.Length > outline.Length && contours.SequenceEqual(FractalSlabOutline.Build(outline, seed)),
        $"{contours.Length} vertices");
    var other = FractalSlabOutline.PieceSeed(1729, slabIndex: 0, part: 1);
    Check("different slab pieces have different seeded outlines",
        seed != other && !contours.SequenceEqual(FractalSlabOutline.Build(outline, other)), $"{seed}, {other}");
}

if (args.Length > 0)
{
    var stage = TerrainTile.Load(args[0]).GroundLevelStage();
    DustDevilGroundCheck.RunMeasured(stage.Ground!, Check);
    foreach (var (name, turn) in new[] { ("ahead", 0f), ("right", MathF.PI / 2), ("behind", MathF.PI), ("left", -MathF.PI / 2) })
    {
        var camera = new WalkCamera(stage);
        camera.Look(turn, 0);
        for (var i = 0; i < 60 * 120; i++)
        {
            camera.Walk(1, 0, Frame, fast: true);
        }

        var ground = stage.Ground!(camera.Eye.X, -camera.Eye.Z);
        var far = MathF.Max(MathF.Abs(camera.Eye.X), MathF.Abs(camera.Eye.Z));
        Check($"tile edge, {name}", far > 240 && ground is { } g && MathF.Abs(camera.Eye.Y - g - WalkCamera.EyeHeight) < 1e-4f, $"{camera.Eye}");
    }
}

if (args.Length > 1)
{
    const float join = -254.5134f; // metres north of the landing reference
    var landing = TerrainTile.Load(args[0]);
    var alone = landing.GroundLevelStage();
    var joined = landing.JoinedTo(TerrainTile.Load(args[1]));
    var both = joined.Extend(alone);

    var camera = new WalkCamera(alone);
    camera.Look(-15 * MathF.PI / 180, 0); // due south
    WalkAhead(camera, 60);
    Check("alone, stops at the edge", -camera.Eye.Z is > join and < join + 0.2f, $"{camera.Eye}");
    var (eye, target) = (camera.Eye, camera.Target);
    camera.Ground = both.Ground;
    Check("the new ground moves nothing", camera.Eye == eye && camera.Target == target, $"{camera.Eye}");
    var rise = WalkAhead(camera, 1);
    Check("joined, walks on without a jump", -camera.Eye.Z < join - 11 && rise < 0.1f, $"{camera.Eye}, at most {rise:F3} m up or down in a frame");
    camera.Look(MathF.PI, 0);
    WalkAhead(camera, 2);
    Check("and comes back", -camera.Eye.Z > join + 11, $"{camera.Eye}");
    camera.Look(MathF.PI, 0);
    WalkAhead(camera, 60);
    Check("stops at the neighbor's far edge", -camera.Eye.Z is > join - 511.01f and < join - 510.8f, $"{camera.Eye}");
    camera.Reset();
    Check("reset returns to the landing view", camera.Eye == alone.Eye && camera.Target == alone.Target, $"{camera.Eye}");

    var worst = 0f;
    for (var x = -243f; x < 241; x += 0.37f)
    {
        worst = MathF.Max(worst, MathF.Abs(alone.Ground!(x, join + 0.001f)!.Value - both.Ground!(x, join - 0.001f)!.Value));
    }

    Check("the ground is as high on both sides of the join", worst < 0.005f, $"{worst:F4} m within 2 mm");

    // Both meshes place and light the join's corners alike, once the neighbor's strip covers the loaded one.
    var mesh = joined.BuildNeighborMesh();
    var strip = mesh[..(511 * 6)];
    var rest = mesh[(511 * 6)..(511 * 12)].ToHashSet();
    var loaded = alone.BuildMesh(new(0, 0)).Vertices.Select(v => v.Position).ToHashSet();
    var shared = strip.Where(v => rest.Contains(v)).Distinct().Count();
    Check("the meshes share every corner of the join", shared == 512 && strip.All(v => loaded.Contains(v.Position)), $"{shared} corners");

    // Neighbors that are not usable. Each is a small change to the real one.
    Refused("missing", "Could not find", null);
    Refused("altered", "do not match their description", (_, samples) => samples[5000] += 1, sign: false);
    Refused("a truncated file", "do not match their description", (tile, _) => tile["rows"] = 513);
    Refused("not a number", "not numbers", (_, samples) => samples[5000] = float.NaN);
    Refused("another edge height", "edge does not match", (_, samples) => samples[200] += 0.01f);
    Refused("a missing edge sample", "edge does not match", (tile, samples) => samples[200] = (float)tile["noData"]!);
    Refused("another elevation model", "same elevation model", (tile, _) => tile["source"]!["productId"] = "OTHER");
    Refused("one row further", "whole edge", (tile, _) => tile["source"]!["firstRow"] = (int)tile["source"]!["firstRow"]! + 1);
    Refused("another datum", "local frame", (tile, _) => tile["anchor"]!["elevationMeters"] = -2570);
    Refused("moved", "local frame", (tile, _) => tile["localFrame"]!["firstPixelEast"] = 0);

    // Missing data inside a valid neighbor: the walk stops at the last measured ground.
    var hole = landing.JoinedTo(TerrainTile.Load(Changed((tile, samples) => samples.AsSpan(2 * 512, 512).Fill((float)tile["noData"]!)))).Extend(alone);
    camera = new WalkCamera(hole);
    camera.Look(-15 * MathF.PI / 180, 0);
    WalkAhead(camera, 60);
    Check("stops before the neighbor's missing data", -camera.Eye.Z is > join - 1.001f and < join - 0.8f, $"{camera.Eye}");

    foreach (var file in Directory.GetFiles(Path.GetTempPath(), "planetary-neighbor-check.*"))
    {
        File.Delete(file);
    }

    void Refused(string name, string reason, Action<JsonNode, float[]>? change, bool sign = true)
    {
        try
        {
            landing.JoinedTo(TerrainTile.Load(change is null ? Path.Combine(Path.GetTempPath(), "no-such-tile.json") : Changed(change, sign)));
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            Check($"refused, {name}", e.Message.Contains(reason), e.Message);
            return;
        }

        Check($"refused, {name}", false, "accepted");
    }

    // A changed copy of the neighbor, with its checksum made right again unless told otherwise.
    string Changed(Action<JsonNode, float[]> change, bool sign = true)
    {
        var tile = JsonNode.Parse(File.ReadAllText(args[1]))!;
        var samples = MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(Path.ChangeExtension(args[1], ".f32"))).ToArray();
        change(tile, samples);
        var bytes = MemoryMarshal.AsBytes(samples.AsSpan()).ToArray();
        if (sign)
        {
            tile["sha256"] = Convert.ToHexStringLower(SHA256.HashData(bytes));
        }

        var copy = Path.Combine(Path.GetTempPath(), "planetary-neighbor-check.json");
        File.WriteAllText(copy, tile.ToJsonString());
        File.WriteAllBytes(Path.ChangeExtension(copy, ".f32"), bytes);
        return copy;
    }
}

static void CheckNeighborLifetime()
{
    var pending = new PendingLoad<object>();
    var completed = new object();
    var fail = new InvalidOperationException("frame failed");
    var cleanupFailure = new IOException("worker failed");
    var mayComplete = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var frameExiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    int released = 0;
    var owningLoop = Task.Run(() =>
    {
        try
        {
            pending.RunWithDrain(
                () =>
                {
                    pending.Start(() =>
                    {
                        mayComplete.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
                        return completed;
                    });
                    frameExiting.SetResult();
                    throw fail;
                },
                item =>
                {
                    if (!ReferenceEquals(item, completed))
                        throw new InvalidOperationException("Wrong resource retired.");
                    released++;
                },
                error => throw new InvalidOperationException("Unexpected cleanup error.", error));
        }
        catch (InvalidOperationException error) when (ReferenceEquals(error, fail))
        {
            return;
        }
        throw new InvalidOperationException("The frame fault did not escape.");
    });

    frameExiting.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
    Check("frame fault stays in scope while the upload owns resources", !owningLoop.IsCompleted, "worker paused");
    mayComplete.SetResult();
    owningLoop.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
    Check("frame failure joins and releases the unadopted upload", released == 1 && !pending.IsPending, $"released {released}");

    pending.RunWithDrain(() =>
    {
        pending.Start(() => completed);
        object? winner = null;
        if (!SpinWait.SpinUntil(() => (winner = pending.TakeIfCompleted()) is not null, TimeSpan.FromSeconds(10)) ||
            !ReferenceEquals(winner, completed))
            throw new InvalidOperationException("No upload was adopted.");
    }, _ => released++, error => throw new InvalidOperationException("Unexpected cleanup error.", error));
    Check("adopted upload is not released twice", released == 1 && !pending.IsPending, $"released {released} once");

    Exception? reported = null;
    Exception? observed = null;
    try
    {
        pending.RunWithDrain(() =>
        {
            pending.Start(() => throw cleanupFailure);
            throw fail;
        }, _ => released++, error => reported = error);
    }
    catch (Exception error)
    {
        observed = error;
    }
    Check("worker fault cannot replace the original frame fault", ReferenceEquals(observed, fail) &&
        ReferenceEquals(reported, cleanupFailure) && !pending.IsPending, "frame fault propagated, worker fault reported");

    observed = null;
    try
    {
        pending.RunWithDrain(() =>
        {
            pending.Start(() => throw cleanupFailure);
            throw fail;
        }, _ => released++, _ => throw new IOException("stderr unavailable"));
    }
    catch (Exception error)
    {
        observed = error;
    }
    Check("secondary diagnostic failure cannot replace the frame fault",
        ReferenceEquals(observed, fail), "frame fault propagated");

    observed = null;
    try
    {
        pending.RunWithDrain(() => pending.Start(() => throw cleanupFailure), _ => released++, _ => { });
    }
    catch (Exception error)
    {
        observed = error;
    }
    Check("worker fault propagates on normal loop exit", ReferenceEquals(observed, cleanupFailure) &&
        !pending.IsPending, "worker fault propagated");
}

static void CheckEmptyNeighbor()
{
    const float noData = -9999f;
    var folder = Directory.CreateTempSubdirectory("planetary-empty-neighbor-");
    string primary = Path.Combine(folder.FullName, "primary.json");
    string empty = Path.Combine(folder.FullName, "empty.json");
    try
    {
        var primarySamples = Enumerable.Repeat(10f, 16).ToArray();
        primarySamples.AsSpan(12, 4).Fill(noData);
        Save(primary, primarySamples, firstRow: 0, firstNorth: 40);
        Save(empty, Enumerable.Repeat(noData, 16).ToArray(), firstRow: 3, firstNorth: -50);
        var firstTile = TerrainTile.Load(primary);
        var primaryStage = firstTile.GroundLevelStage();
        Check("distant mesh at stride 1 omits cells touching nodata",
            firstTile.BuildDistantMesh(1).Length == 36, "six drawable cells");
        Check("distant mesh at stride 2 takes a two-sample step",
            firstTile.BuildDistantMesh(2).Length == 6, "one drawable cell");
        var invalidStride = false;
        try { _ = firstTile.BuildDistantMesh(0); }
        catch (ArgumentOutOfRangeException) { invalidStride = true; }
        Check("distant mesh rejects zero stride", invalidStride, "invalid argument");
        var emptyMesh = false;
        try { _ = TerrainTile.Load(empty).BuildDistantMesh(1); }
        catch (InvalidDataException) { emptyMesh = true; }
        Check("distant mesh rejects an entirely missing tile", emptyMesh, "no geometry");
        var joined = firstTile.JoinedTo(TerrainTile.Load(empty));
        Exception? observed = null;
        try
        {
            _ = joined.BuildNeighborMesh();
        }
        catch (InvalidDataException error)
        {
            observed = error;
        }

        Check("fully missing neighbor is rejected before Vulkan upload",
            observed?.Message.Contains("no drawable terrain", StringComparison.Ordinal) == true &&
            primaryStage.Ground!(0, 0) == 0,
            observed?.Message ?? "empty geometry was accepted");
    }
    finally
    {
        foreach (var file in new[] { primary, empty, Path.ChangeExtension(primary, ".f32"), Path.ChangeExtension(empty, ".f32") })
            File.Delete(file);
        folder.Delete();
    }

    static void Save(string path, float[] samples, int firstRow, int firstNorth)
    {
        var bytes = MemoryMarshal.AsBytes(samples.AsSpan()).ToArray();
        File.WriteAllBytes(Path.ChangeExtension(path, ".f32"), bytes);
        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            columns = 4, rows = 4, noData, sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)),
            source = new { productId = "fixture", firstColumn = 0, firstRow },
            anchor = new { latitudeDeg = 0, longitudeDegEast = 0, elevationMeters = 10 },
            localFrame = new { firstPixelEast = -40, firstPixelNorth = firstNorth, eastPerColumn = 30, northPerRow = -30 }
        }));
    }
}

// Walks fast for some seconds and returns the largest height change in one frame.
static float WalkAhead(WalkCamera camera, float seconds)
{
    var most = 0f;
    for (var i = 0; i < seconds / Frame; i++)
    {
        var before = camera.Eye.Y;
        camera.Walk(1, 0, Frame, fast: true);
        most = MathF.Max(most, MathF.Abs(camera.Eye.Y - before));
    }

    return most;
}

static void CheckPlace(string name, WalkCamera camera, float east, float north, float within = Tolerance)
{
    var ground = Ground(camera.Eye.X, -camera.Eye.Z);
    var close = MathF.Abs(camera.Eye.X - east) <= within && MathF.Abs(-camera.Eye.Z - north) <= within;
    Check(name, close && ground is { } g && MathF.Abs(camera.Eye.Y - g - WalkCamera.EyeHeight) < 1e-4f, $"{camera.Eye}");
}

static void Check(string name, bool ok, string state)
{
    if (!ok)
    {
        throw new InvalidOperationException($"{name}: got {state}");
    }

    Console.WriteLine($"PASS {name}: {state}");
}
