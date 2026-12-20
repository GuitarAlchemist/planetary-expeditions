using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Brutal.GlfwApi;
using Brutal.Numerics;
using Brutal.VulkanApi;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

/// <summary>
/// Shows the synthetic test patch, or a terrain tile to walk on, and reloads the scene file while running. The camera
/// is not in the scene file, so a reload can't move it.
/// </summary>
internal static class Program
{
    private static readonly int2 InitialSize = new(1280, 720);
    private static readonly int2 SmallestSize = new(540, 200); // keeps the label whole

    private const int NoLimit = -1; // GLFW_DONT_CARE
    private const double CheckInterval = 0.25;
    private const string Usage = "Usage: PlanetaryExpeditions [scene.json] [--terrain tile.json [--neighbor tile.json]] [--no-shadows] [--seconds N] [--capture-dir DIR] [--trace frames.csv] [--hidden]";

    private static int Main(string[] args)
    {
        if (!TryParse(args, out var options))
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }

        // Shaders and the vertex layout they read are checked first, before anything slow and before any window.
        TerrainShaders shaders;
        try
        {
            VertexLayout.Check();
            shaders = ShaderSources.LoadTerrain(ShaderSources.Folder);
        }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Cannot start: shader {e.Message}");
            return 2;
        }

        // The window opens only on a valid scene: there is no last valid one to fall back to yet.
        var reloader = new SceneReloader(options.ScenePath);
        if (reloader.CheckForChangesAsync().GetAwaiter().GetResult() is Rejected(var reason))
        {
            Console.Error.WriteLine($"Cannot start: {options.ScenePath}: {reason}");
            return 2;
        }

        TerrainTile? tile = null;
        var stage = TestScene.Stage;
        try
        {
            if (options.TerrainPath is not null)
            {
                tile = TerrainTile.Load(options.TerrainPath);
                stage = tile.GroundLevelStage();
            }
        }
        catch (Exception e) when (IsUnusableTile(e))
        {
            Console.Error.WriteLine($"Cannot start: terrain {options.TerrainPath}: {e.Message}");
            return 2;
        }

        if (options.CaptureDirectory is not null)
        {
            Directory.CreateDirectory(options.CaptureDirectory);
        }

        if (!Glfw.Init())
        {
            Console.Error.WriteLine("Cannot start: GLFW did not initialize");
            return 1;
        }

        try
        {
            Glfw.WindowHint(GlfwWindowHint.ClientApi, 0);
            if (options.Hidden)
            {
                Glfw.WindowHint(GlfwWindowHint.Visible, 0);
            }

            using var window = Glfw.CreateWindow(new GlfwWindow.CreateInfo
            {
                Title = stage.Title,
                Size = InitialSize,
            });
            window.SetSizeLimits(SmallestSize, new int2(NoLimit, NoLimit));
            window.OnKey += (w, key, _, action, _) =>
            {
                if (key == GlfwKey.Escape && action == GlfwKeyAction.Press)
                {
                    w.ShouldClose = true;
                }
            };

            using var renderer = new VulkanRenderer(window, shaders) { Shadows = options.Shadows };
            using var trace = options.TracePath is null ? null : new StreamWriter(options.TracePath) { AutoFlush = true };
            Console.WriteLine($"WATCHING {options.ScenePath}");
            Run(window, renderer, reloader, stage, tile, options, trace);
            return 0;
        }
        finally
        {
            Glfw.Terminate();
        }
    }

    private static void Run(GlfwWindow window, VulkanRenderer renderer, SceneReloader reloader, Stage stage, TerrainTile? tile, Options options, StreamWriter? trace)
    {
        var camera = new WalkCamera(stage);
        var controls = new WalkControls(window, camera);

        // To look into something odd on screen without moving: the triangles' edges, and the same view without shadows.
        var viewChanged = false;
        window.OnKey += (_, key, _, action, _) =>
        {
            if (action == GlfwKeyAction.Press && key is (GlfwKey.F3 or GlfwKey.F4))
            {
                (renderer.Wireframe, renderer.Shadows) = key == GlfwKey.F3 ? (!renderer.Wireframe, renderer.Shadows) : (renderer.Wireframe, !renderer.Shadows);
                viewChanged = true;
            }
        };

        // The scene on screen. It changes only when a check applies a new one.
        var (sun, marker) = Active(reloader);
        renderer.SetMesh(stage.BuildMesh(marker));

        var clock = Stopwatch.StartNew();
        var captures = 0;
        var nextCheck = CheckInterval;
        string? lastReport = null;
        var rebuilds = renderer.Rebuilds;
        var lastFrame = 0.0;

        // The neighbor loads in the background once the first frame is up. Until it is shown, or if it is refused, the
        // loaded tile's edge is where the ground ends.
        var neighbor = new PendingLoad<Neighbor>();
        var neighborWanted = options.NeighborPath is not null;
        var neighborShown = false;
        var loadingSince = 0.0;
        var slowestFrame = 0.0;
        trace?.WriteLine("seconds,eyeX,eyeY,eyeZ,lookX,lookY,lookZ,neighbor");

        // The scene that opened the window is the first outcome to report; each finished check brings the next.
        var check = Task.FromResult<ReloadOutcome>(new Applied(reloader.Revision));

        // This owns the uploader until it ends. The caller disposes the renderer after Run returns or throws.
        neighbor.RunWithDrain(
            RunFrames,
            unused => renderer.ReleaseUnusedNeighbor(unused.Mesh),
            error => Console.Error.WriteLine($"NEIGHBOR cleanup also failed: {error.Message}"));

        void RunFrames()
        {
            while (!window.ShouldClose && clock.Elapsed.TotalSeconds < options.Seconds)
            {
                Glfw.PollEvents();
                var now = clock.Elapsed.TotalSeconds;
                controls.Update((float)(now - lastFrame));
                if (neighbor.IsPending)
                {
                    slowestFrame = Math.Max(slowestFrame, now - Math.Max(lastFrame, loadingSince));
                }

                lastFrame = now;
                trace?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{now:F4},{camera.Eye.X},{camera.Eye.Y},{camera.Eye.Z},{camera.Direction.X},{camera.Direction.Y},{camera.Direction.Z},{(neighborShown ? 1 : 0)}"));
                if (!renderer.Ready())
                {
                    Thread.Sleep(50); // minimized: changes wait for the window to come back
                    continue;
                }

                if (renderer.Rebuilds != rebuilds)
                {
                    rebuilds = renderer.Rebuilds;
                    var (width, height) = renderer.Size;
                    var resizePath = options.CaptureDirectory is null ? null : Path.Combine(options.CaptureDirectory, $"{++captures:00}-window-{width}x{height}.png");
                    var resizeDrawn = renderer.DrawFrame(ViewProjection(stage, camera, renderer.Size), Geometry.SunView(sun, stage.ShadowCenter, stage.ShadowRadius), resizePath);
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"WINDOW {width}x{height}{Looking(camera)}; camera {camera.Eye}; capture {(resizeDrawn ? resizePath ?? "off" : "missed")}"));
                    continue;
                }

                if (viewChanged)
                {
                    viewChanged = false;
                    var viewPath = options.CaptureDirectory is null ? null : Path.Combine(options.CaptureDirectory, $"{++captures:00}-view.png");
                    var viewDrawn = renderer.DrawFrame(ViewProjection(stage, camera, renderer.Size), Geometry.SunView(sun, stage.ShadowCenter, stage.ShadowRadius), viewPath);
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"VIEW wireframe {(renderer.Wireframe ? "on" : "off")}, shadows {(renderer.Shadows ? "on" : "off")}{Looking(camera)}; camera {camera.Eye}; capture {(viewDrawn ? viewPath ?? "off" : "missed")}"));
                    continue;
                }

                // Between two frames: the next one has the neighbor's mesh and its ground, or neither.
                if (neighbor.TakeIfCompleted() is { } candidate)
                {
                    var (joined, uploaded, problem) = candidate;
                    if (joined is null || uploaded is null)
                    {
                        Console.WriteLine($"NEIGHBOR Rejected({problem}); the ground ends at the loaded tile's edge");
                    }
                    else
                    {
                        var before = clock.Elapsed.TotalSeconds;
                        renderer.AddNeighbor(uploaded);
                        stage = joined.Extend(stage);
                        camera.Ground = stage.Ground;
                        neighborShown = true;
                        var after = clock.Elapsed.TotalSeconds;
                        var neighborPath = options.CaptureDirectory is null ? null : Path.Combine(options.CaptureDirectory, $"{++captures:00}-neighbor.png");
                        var neighborDrawn = renderer.DrawFrame(ViewProjection(stage, camera, renderer.Size), Geometry.SunView(sun, stage.ShadowCenter, stage.ShadowRadius), neighborPath);
                        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                            $"NEIGHBOR Applied; loaded in {(now - loadingSince) * 1000:F0} ms, slowest frame meanwhile {slowestFrame * 1000:F1} ms, switched in {(after - before) * 1000:F2} ms{Looking(camera)}; camera {camera.Eye}; capture {(neighborDrawn ? neighborPath ?? "off" : "missed")}"));
                        continue;
                    }
                }

                // One check at a time, as the reloader requires. Frames go on while the file is read.
                string? news = null;
                string? capturePath = null;
                if (check is { IsCompleted: true })
                {
                    var outcome = check.GetAwaiter().GetResult();
                    check = null;
                    nextCheck = clock.Elapsed.TotalSeconds + CheckInterval;

                    var (name, report) = Describe(outcome);

                    if (outcome is Applied)
                    {
                        var previousMarker = marker;
                        (sun, marker) = Active(reloader);
                        if (marker != previousMarker)
                        {
                            renderer.SetMesh(stage.BuildMesh(marker));
                        }
                    }

                    // A file that stays unreadable is rejected at every check: report it once.
                    news = report == lastReport ? null : report;
                    lastReport = report;
                    if (news is not null && options.CaptureDirectory is not null)
                    {
                        capturePath = Path.Combine(options.CaptureDirectory, $"{++captures:00}-{name}.png");
                    }
                }
                else if (check is null && clock.Elapsed.TotalSeconds >= nextCheck)
                {
                    check = reloader.CheckForChangesAsync();
                }

                var drawn = renderer.DrawFrame(ViewProjection(stage, camera, renderer.Size), Geometry.SunView(sun, stage.ShadowCenter, stage.ShadowRadius), capturePath);
                if (news is not null)
                {
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"RELOAD {news}; showing sun azimuth {sun.Azimuth}, elevation {sun.Elevation}{Looking(camera)}; camera {camera.Eye}; capture {(drawn ? capturePath ?? "off" : "missed")}"));
                }

                if (neighborWanted && drawn)
                {
                    neighborWanted = false;
                    loadingSince = clock.Elapsed.TotalSeconds;
                    neighbor.Start(() => LoadNeighbor(tile!, options.NeighborPath!, renderer));
                }
            }
        }
    }

    /// <summary>Reads, checks and uploads the tile next to the loaded one, away from the frame loop.</summary>
    private static Neighbor LoadNeighbor(TerrainTile tile, string path, VulkanRenderer renderer)
    {
        try
        {
            var joined = tile.JoinedTo(TerrainTile.Load(path));
            return new Neighbor(joined, renderer.Upload(joined.BuildNeighborMesh()), null);
        }
        catch (Exception e) when (IsUnusableTile(e))
        {
            return new Neighbor(null, null, e.Message);
        }
        catch (VkResultError e) when (e.Result is VkResult.ErrorOutOfDeviceMemory or VkResult.ErrorMemoryMapFailed)
        {
            // These optional upload failures don't invalidate the device or the primary tile.
            return new Neighbor(null, null, $"GPU upload unavailable: {e.Message}");
        }
    }

    private static bool IsUnusableTile(Exception e) =>
        e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException;

    /// <summary>
    /// The camera's view through a window of this size. The vertical field of view is constant, so a wider window
    /// shows more at the sides and nothing is stretched.
    /// </summary>
    private static Matrix4x4 ViewProjection(Stage stage, WalkCamera camera, (int Width, int Height) size)
    {
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 4, size.Width / (float)size.Height, 0.1f, stage.ViewDistance);
        projection.M22 = -projection.M22; // Vulkan's clip space has y pointing down
        return Matrix4x4.CreateLookAt(camera.Eye, camera.Target, Vector3.UnitY) * projection;
    }

    /// <summary>Where a camera that can turn is looking, for the log.</summary>
    private static string Looking(WalkCamera camera) =>
        camera.CanWalk ? string.Create(CultureInfo.InvariantCulture, $"; looking {camera.Direction}") : "";

    /// <summary>The outcome's file name part and log text. An unchanged file has nothing to report.</summary>
    private static (string Name, string? Report) Describe(ReloadOutcome outcome) => outcome switch
    {
        Applied(var revision) => ("applied", $"Applied({revision})"),
        Rejected(var reason) => ("rejected", $"Rejected({reason})"),
        Unchanged => ("unchanged", null),
    };

    /// <summary>The active scene's parts. The reloader only activates scenes that have both.</summary>
    private static (LightingSettings Sun, LandingMarker Marker) Active(SceneReloader reloader) =>
        (reloader.ActiveScene!.Sun!, reloader.ActiveScene.Marker!);

    private static bool TryParse(string[] args, out Options options)
    {
        options = new Options(Path.Combine(AppContext.BaseDirectory, "scenes", "hot-reload.json"), null, null, true, double.PositiveInfinity, null, null, false);
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--hidden":
                    options = options with { Hidden = true };
                    break;
                case "--seconds" when i + 1 < args.Length && double.TryParse(args[i + 1], CultureInfo.InvariantCulture, out var seconds) && seconds > 0:
                    options = options with { Seconds = seconds };
                    i++;
                    break;
                case "--terrain" when i + 1 < args.Length:
                    options = options with { TerrainPath = Path.GetFullPath(args[++i]) };
                    break;
                case "--neighbor" when i + 1 < args.Length:
                    options = options with { NeighborPath = Path.GetFullPath(args[++i]) };
                    break;
                case "--no-shadows":
                    options = options with { Shadows = false };
                    break;
                case "--trace" when i + 1 < args.Length:
                    options = options with { TracePath = Path.GetFullPath(args[++i]) };
                    break;
                case "--capture-dir" when i + 1 < args.Length:
                    options = options with { CaptureDirectory = Path.GetFullPath(args[++i]) };
                    break;
                case var path when i == 0 && !path.StartsWith('-'):
                    options = options with { ScenePath = Path.GetFullPath(path) };
                    break;
                default:
                    return false;
            }
        }

        return options.NeighborPath is null || options.TerrainPath is not null;
    }

    private sealed record Options(
        string ScenePath, string? TerrainPath, string? NeighborPath, bool Shadows, double Seconds, string? CaptureDirectory, string? TracePath, bool Hidden);

    /// <summary>Both tiles joined and the new one's mesh, or the problem that keeps it out.</summary>
    private sealed record Neighbor(TerrainTile? Joined, VulkanRenderer.GpuMesh? Mesh, string? Problem);
}
