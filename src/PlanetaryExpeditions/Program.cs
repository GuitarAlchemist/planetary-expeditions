using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using Brutal.GlfwApi;
using Brutal.Numerics;
using Brutal.VulkanApi;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

/// <summary>
/// Shows the synthetic test patch, or a terrain tile to walk on, and reloads the scene file while running. The camera
/// is not in the scene file, so a reload can't move it.
/// </summary>
internal static partial class Program
{
    private static readonly int2 InitialSize = new(1280, 720);
    private static readonly int2 SmallestSize = new(540, 200); // keeps the label whole

    private const int NoLimit = -1; // GLFW_DONT_CARE
    private const double CheckInterval = 0.25;
    private const int DistantStride = 2; // native 20 m samples, roughly 40 m between vertices
    private const int CoarseDistantStride = 4; // roughly 80 m
    private const string CoarseDistantVariable = "PLANETARY_COARSE_CTX";
    private static int SelectDistantStride() =>
        Environment.GetEnvironmentVariable(CoarseDistantVariable) == "1" ? CoarseDistantStride : DistantStride;
    private const string Usage = "Usage: PlanetaryExpeditions [scene.json] [--terrain tile.json [--neighbor tile.json]] [--observed-zone FOLDER [--observed-zone-provenance | [--observed-zone-smooth] [--observed-zone-pigment]] [--observed-zone-check] [--observed-site SECOND-FOLDER --observed-site-view sol15|sol16|survey]] [--no-shadows] [--distant ctx.json] [--view camera.json] [--seconds N] [--capture-dir DIR] [--trace frames.csv] [--hidden]";

    private static int Main(string[] args)
    {
        if (args is ["--observed-zone-selftest"])
        {
            ObservedStereoZone.CheckSynthetic();
            SitePlacement.CheckSynthetic();
            return 0;
        }
        if (args.Length == 3 && args[0] == "--observed-site-check")
            return ObservedCommonSite.Check(args[1], args[2]);
        if (!TryParse(args, out var options))
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }

        if (options.ObservedZonePath is not null)
        {
            var conflict = ObservedStereoZone.Conflict(options.Hidden || options.ObservedZoneCheck,
                options.CaptureDirectory is not null || options.ObservedZoneCheck,
                Environment.GetEnvironmentVariables().Keys.Cast<string>());
            if (conflict is not null)
            {
                Console.Error.WriteLine($"Cannot start: observed stereo {conflict}");
                return 2;
            }
            if (options.ObservedZoneCheck && options.ObservedSitePath is null)
            {
                try { ObservedStereoZone.Load(options.ObservedZonePath, false, options.ObservedZoneSmooth, options.ObservedZonePigment).Check(); return 0; }
                catch (Exception e) when (IsUnusableTile(e) || e is InvalidOperationException or FormatException or System.Xml.XmlException)
                {
                    Console.Error.WriteLine($"Cannot start: observed stereo: {e.Message}");
                    return 2;
                }
            }
        }

        DroneRecipe? recipe = null;
        if (DroneRecipe.Enabled(Environment.GetEnvironmentVariable(DroneRecipe.Variable)))
        {
            try
            {
                DroneRecipe.ValidateContext(options.Hidden, options.NeighborPath is not null,
                    options.CaptureDirectory is not null, Environment.GetEnvironmentVariable("PLANETARY_ROBOT_VIEW")=="drone"
                    && Environment.GetEnvironmentVariable("PLANETARY_ROBOT_ASSETS") is not null,
                    Environment.GetEnvironmentVariable("PLANETARY_DRONE_SMOKE")=="1"
                    || Environment.GetEnvironmentVariable("PLANETARY_TELESCOPE_SMOKE")=="1"
                    || Environment.GetEnvironmentVariable("PLANETARY_MOON_DESTINATION_SMOKE")=="1"
                    || Environment.GetEnvironmentVariable("PLANETARY_EXPLORE_SMOKE")=="1"
                    || Environment.GetEnvironmentVariable("PLANETARY_MOON_FIXTURE") is not null);
                recipe = DroneRecipe.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"demos","jezero.yaml")));
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"Cannot start: drone recipe {e.Message}");
                return 2;
            }
        }

        VkSampleCountFlags samples;
        bool solarDisc;
        try
        {
            samples = SceneMultisampling.Parse(Environment.GetEnvironmentVariable(SceneMultisampling.Variable));
            solarDisc = SolarDisc.Enabled(Environment.GetEnvironmentVariable(SolarDisc.Variable));
        }
        catch (InvalidDataException e)
        {
            Console.Error.WriteLine($"Cannot start: {e.Message}");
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
            if (options.ObservedZonePath is { } observedPath)
            {
                var zone = ObservedStereoZone.Load(observedPath, options.ObservedZoneProvenance, options.ObservedZoneSmooth, options.ObservedZonePigment);
                stage = zone.Stage;
                if (options.ObservedSitePath is { } sitePath)
                {
                    var other = ObservedStereoZone.Load(sitePath, options.ObservedZoneProvenance);
                    stage = ObservedCommonSite.SurveyStage(zone, other, options.ObservedSiteView!, reloader.ActiveScene!.Sun!);
                    if (options.ObservedZoneCheck)
                    {
                        ObservedCommonSite.CheckSurvey(stage, options.ObservedSiteView!, reloader.ActiveScene!.Marker!, zone, other);
                        return 0;
                    }
                }
            }
            else if (options.TerrainPath is not null)
            {
                tile = TerrainTile.Load(options.TerrainPath);
                stage = tile.GroundLevelStage();
            }
        }
        catch (Exception e) when (IsUnusableTile(e))
        {
            Console.Error.WriteLine($"Cannot start: terrain {options.ObservedZonePath ?? options.TerrainPath}: {e.Message}");
            return 2;
        }

        var windowSize = options.ObservedZonePath is not null ? new int2(ObservedStereoZone.Width, ObservedStereoZone.Height) : InitialSize;
        try
        {
            if (options.ViewPath is not null)
            {
                (stage, windowSize) = WithView(stage, options.ViewPath);
            }
        }
        catch (Exception e) when (IsUnusableTile(e) || e is KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException or FormatException)
        {
            Console.Error.WriteLine($"Cannot start: view {options.ViewPath}: {e.Message}");
            return 2;
        }

        DustDevil? dustDevil = null;
        try
        {
            if (DustDevil.Read(Environment.GetEnvironmentVariable(DustDevil.Variable), Environment.GetEnvironmentVariable(DustDevil.SecondsVariable)) is { } wanted)
            {
                // The moons in Jezero's sky are drawn far behind it, and nothing may be laid over them.
                if (Environment.GetEnvironmentVariable("PLANETARY_MOON_FIXTURE") is not null)
                    throw new InvalidDataException("it is not drawn together with the moons in the sky (PLANETARY_MOON_FIXTURE)");
                dustDevil = DustDevil.OnGround(wanted, stage.Ground);
            }
        }
        catch (InvalidDataException e)
        {
            Console.Error.WriteLine($"Cannot start: dust devil: {e.Message}");
            return 2;
        }

        if (options.CaptureDirectory is not null)
        {
            Directory.CreateDirectory(options.CaptureDirectory);
        }

        DroneVideo? video;
        try
        {
            video = DroneVideo.Open(Environment.GetEnvironmentVariable(DroneVideo.Variable), recipe, options.CaptureDirectory);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Cannot start: {e.Message}");
            return 2;
        }

        // Opt-in prototype. Off, or without a usable font, labels keep their block letters.
        using var realText = RealText.FromEnvironment();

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
                Size = windowSize,
            });
            window.SetSizeLimits(SmallestSize, new int2(NoLimit, NoLimit));


            using var renderer = new VulkanRenderer(window, shaders, samples) { Shadows = options.Shadows };
            if (solarDisc) renderer.SetSolarDisc();
            using var trace = options.TracePath is null ? null : new StreamWriter(options.TracePath) { AutoFlush = true };
            Console.WriteLine($"WATCHING {options.ScenePath}");
            ShowDistant(renderer, options);
            if (dustDevil is not null) renderer.SetDustDevil(dustDevil);
            Run(window, renderer, reloader, stage, tile, options, trace, recipe, video);
            return 0;
        }
        catch (InvalidDataException e) when (recipe is not null)
        {
            Console.Error.WriteLine($"Drone recipe failed: {e.Message}");
            return 2;
        }
        catch (MultisamplingUnsupportedException e)
        {
            Console.Error.WriteLine($"Cannot start: {e.Message}");
            return 2;
        }
        finally
        {
            Glfw.Terminate();
        }
    }

    private static void Run(GlfwWindow window, VulkanRenderer renderer, SceneReloader reloader, Stage stage, TerrainTile? tile, Options options, StreamWriter? trace, DroneRecipe? recipe, DroneVideo? video)
    {
        var moonPath=Environment.GetEnvironmentVariable("PLANETARY_MOON_FIXTURE");
        var moonDemo=moonPath is null ? null : MoonSky.Load(moonPath);
        var robotAssets = Environment.GetEnvironmentVariable("PLANETARY_ROBOT_ASSETS");
        var robotView = Environment.GetEnvironmentVariable("PLANETARY_ROBOT_VIEW") ?? "pair";
        var robots = robotAssets is null ? null : new RobotPilot(robotAssets, stage);
        if (robots is not null)
        {
            renderer.SetPilotRobots(robots.RoverMesh(), robots.HelicopterMesh());
            if (Environment.GetEnvironmentVariable("PLANETARY_LOCAL_SOIL")=="1") renderer.SetLocalTerrainMaterial(robotAssets!);
            var materialMode=Environment.GetEnvironmentVariable("PLANETARY_ROBOT_MATERIALS");
            var materialExhibit = robotView is "material" or "material-ref" or "shadow-pair";
            var sceneEnvironment = materialMode == "scene-env";
            // Flight uploads a different moving mesh; do not overlay the static material model in that mode.
            if ((materialExhibit && materialMode is ("1" or "probe" or "env" or "scene-env"))
                || (sceneEnvironment && robotView == "pair"))
                renderer.SetIngenuityMaterials(robotAssets!,robots.MaterialHelicopterMesh(robotAssets!),materialMode=="probe",detailedEnvironment: materialMode=="env" || sceneEnvironment,sceneEnvironment: sceneEnvironment);
            // An explicit comparison camera takes precedence over the default robot staging view.
            if (options.ViewPath is null) stage = robots.View(stage,robotView);
        }
        if(moonDemo is not null)
        {
            var target=moonDemo.Moons.Single(m=>m.Id==moonDemo.Target);
            stage=stage with { Target=stage.Eye+target.Direction,FieldOfView=float.DegreesToRadians(43) };
            if(Environment.GetEnvironmentVariable("PLANETARY_MOON_DISABLED")!="1") renderer.SetMoonSky(moonDemo);
        }
        var camera = new WalkCamera(stage);
        var explore = new ExploreWheel();
        ExploreAction? cinema = null;
        ExploreView? cinemaReturn = null;
        float cinemaSeconds = 0;
        WalkCamera? moonCamera = null; // walks on the moon being visited; Jezero's camera waits untouched
        var flight = robotView == "drone" ? robots?.CreateDrone(stage) : null;

        var telescope = new TelescopePilot();
        // Space also makes the drone climb, so there is no hop in flight, nor through the telescope.
        var controls = new WalkControls(window, () => moonCamera ?? camera, () => !explore.Open && cinema is null,
            canHop: () => flight?.Active != true && !telescope.Active);

        bool telescopeSmoke = options.Hidden && Environment.GetEnvironmentVariable("PLANETARY_TELESCOPE_SMOKE")=="1";

        bool droneSmoke = flight is not null && options.Hidden
            && Environment.GetEnvironmentVariable("PLANETARY_DRONE_SMOKE") == "1";
        if (recipe is not null && flight is null) throw new InvalidDataException("Recipe has no virtual drone on the loaded terrain.");
        bool recipeCompleted=false;
        var walkingFov = stage.FieldOfView;
        DroneFlight.View? savedWalk = null;
        var nextDroneUpload = 0.0;
        if (robotAssets is not null && Environment.GetEnvironmentVariable("PLANETARY_ROBOT_HUD") != "0")
            renderer.SetRobotHud(robotAssets,flight is null ? "exhibit" : "parked");
        if (flight is not null)
            Console.WriteLine("JEZERO DRONE  F: launch | WASD/ZQSD: fly | Space/C: rise/descend | Q/E (A/E AZERTY) or arrows: yaw | right mouse drag: chase orbit | V: onboard/chase | Shift: boost | Escape: land. Release sticks: auto survey.");

        var destinationDemo = robotAssets is not null || moonDemo is not null ||
            Environment.GetEnvironmentVariable("PLANETARY_MOON_DESTINATIONS")=="1";
        var destinationSmoke = options.Hidden && Environment.GetEnvironmentVariable("PLANETARY_MOON_DESTINATION_SMOKE")=="1";
        MoonDestinationPilot.Destination? currentDestination=null;
        Stage? destinationView=null;
        var telescopeEnabled=robotAssets is not null || moonDemo is not null || telescopeSmoke
            || Environment.GetEnvironmentVariable("PLANETARY_TELESCOPE")=="1";
        if(telescopeEnabled) _ = new TelescopeControls(window,telescope);
        var droneControls = flight is not null ? new DroneControls(window,flight,
            () => currentDestination is null && !telescope.Active && !explore.Open && cinema is null && camera.Grounded) : null;
        var views=new Dictionary<MoonDestinationPilot.Destination,(Stage Stage,WalkCamera Camera)>();
        string? arrival=null;
        var destinationMarker=new LandingMarker(0,0);
        if(destinationDemo)Console.WriteLine("OBSERVATION | F6: Phobos | F7: Deimos | F8: Jezero | walk as at Jezero | Space: hop.");

        // To look into something odd on screen without moving: the triangles' edges, and the same view without shadows.
        var viewChanged = false;
        void StopCinema()
        {
            if (cinemaReturn is { } old) camera.SetView(old.Eye, old.Target);
            cinemaReturn = null;
            cinema = null;
        }
        List<ExploreAction> Choices()
        {
            var actions = new List<ExploreAction> { ExploreAction.Walk };
            if (robots?.CinemaAnchor is not null) actions.Add(ExploreAction.Orbit);
            if (telescopeEnabled) actions.Add(ExploreAction.Scope);
            if (destinationDemo) actions.AddRange([ExploreAction.Phobos, ExploreAction.Deimos]);
            if (robots?.CinemaAnchor is not null) actions.Add(ExploreAction.Sweep);
            if (flight is not null) actions.Add(ExploreAction.Drone);
            return actions;
        }
        void RunExplore(GlfwWindow w, ExploreAction? choice)
        {
            if (choice is null) return;
            StopCinema();
            switch (choice.Value)
            {
                case ExploreAction.Orbit or ExploreAction.Sweep:
                    cinemaReturn = new(camera.Eye, camera.Target);
                    cinema = choice;
                    cinemaSeconds = 0;
                    break;
                case ExploreAction.Scope: SceneKey(w, GlfwKey.O, GlfwKeyAction.Press); break;
                case ExploreAction.Phobos: SceneKey(w, GlfwKey.F6, GlfwKeyAction.Press); break;
                case ExploreAction.Deimos: SceneKey(w, GlfwKey.F7, GlfwKeyAction.Press); break;
                case ExploreAction.Drone: flight?.Launch(); break;
            }
            Console.WriteLine($"EXPLORE {choice}");
        }
        window.OnCursorPos += (_, pos) =>
        {
            if (!explore.Open) return;
            var (width, height) = window.Size;
            explore.Point(new((float)(pos.X - width * .5), (float)(pos.Y - height * .5)));
        };
        window.OnMouseButton += (w, button, action, _) =>
        {
            if (explore.Open && button == GlfwMouseButton.Left && action == GlfwButtonAction.Press)
                RunExplore(w, explore.Pick());
        };
        if (Choices().Count > 1)
            Console.WriteLine("EXPLORE Tab: wheel, point and release or click; Escape: cancel or leave cinematic camera.");
        window.OnKey += (w, key, _, action, _) =>
        {
            if (key == GlfwKey.Tab)
            {
                if (action == GlfwKeyAction.Press && currentDestination is null && !telescope.Active && flight?.Active != true && camera.Grounded)
                {
                    var choices = Choices();
                    if (choices.Count <= 1) return;
                    explore.PressTab(choices);
                    controls.Clear();
                    droneControls?.Clear();
                }
                else if (action == GlfwKeyAction.Release) RunExplore(w, explore.ReleaseTab());
                return;
            }
            if (explore.Open)
            {
                if (key == GlfwKey.Escape && action == GlfwKeyAction.Press) explore.Cancel();
                return;
            }
            if (cinema is not null && action == GlfwKeyAction.Press
                && key is GlfwKey.Escape or GlfwKey.F6 or GlfwKey.F7 or GlfwKey.F8 or GlfwKey.O)
            {
                StopCinema();
                if (key == GlfwKey.Escape) return;
            }
            SceneKey(w, key, action);
        };

        void SceneKey(GlfwWindow w, GlfwKey key, GlfwKeyAction action)
        {
            if (destinationDemo && action == GlfwKeyAction.Press)
            {
                if (key==GlfwKey.F8 || (currentDestination is not null && key==GlfwKey.Escape))
                {
                    if(currentDestination is null)return;
                    renderer.SelectMoonDestination(null);
                    currentDestination=null;destinationView=null;moonCamera=null;
                    controls.Clear();
                    arrival="jezero";
                    return;
                }
                if (key is GlfwKey.F6 or GlfwKey.F7)
                {
                    // Keep the parked drone and the original camera/terrain intact for the return trip.
                    if (flight?.Active==true) {Console.WriteLine("OBSERVATION Land before changing destination.");return;}
                    var keyMoon=key==GlfwKey.F6?MoonDestinationPilot.Destination.Phobos:MoonDestinationPilot.Destination.Deimos;
                    if(!views.TryGetValue(keyMoon,out var moonView))
                    {
                        try { var place=MoonDestinationPilot.Create(keyMoon);moonView=(place,new WalkCamera(place)); }
                        catch(Exception e) when (IsUnusableTile(e)) { Console.WriteLine($"OBSERVATION {keyMoon} unavailable: {e.Message}");return; }
                        renderer.SelectMoonDestination(keyMoon,moonView.Stage.BuildMesh(destinationMarker));
                        views.Add(keyMoon,moonView);
                    }else renderer.SelectMoonDestination(keyMoon);
                    if (telescope.Active)LeaveTelescope();
                    renderer.ShowTelescopeEyepiece(false);
                    moonView.Camera.Reset();
                    controls.Clear();
                    currentDestination=keyMoon;destinationView=moonView.Stage;moonCamera=moonView.Camera;
                    arrival=keyMoon.ToString().ToLowerInvariant();
                    return;
                }
                if(currentDestination is not null)return;
            }
            if (action == GlfwKeyAction.Press && key == GlfwKey.O && telescopeEnabled && flight?.Active != true && camera.Grounded)
            {
                if(telescope.Active) LeaveTelescope();
                else if(telescope.Open(camera.Eye,camera.Target,stage.FieldOfView,camera.Ground))
                    Console.WriteLine("JEZERO TELESCOPE | O/Escape close | right drag aim | wheel or +/- zoom 6x to 1000x.");
                return;
            }
            if (action == GlfwKeyAction.Press && key == GlfwKey.Escape && telescope.Active)
            {
                LeaveTelescope();
                return;
            }

            if (action == GlfwKeyAction.Press && key == GlfwKey.Escape)
            {
                if (flight?.Active == true) flight.Land();
                else w.ShouldClose = true;
                return;
            }
            if (action == GlfwKeyAction.Press && key is (GlfwKey.F3 or GlfwKey.F4))
            {
                (renderer.Wireframe, renderer.Shadows) = key == GlfwKey.F3 ? (!renderer.Wireframe, renderer.Shadows) : (renderer.Wireframe, !renderer.Shadows);
                viewChanged = true;
            }
        }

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

        if(recipe is not null && !recipeCompleted) throw new InvalidDataException("Recipe never reached the neighbor-ready capture seam.");
        void LeaveTelescope()
        {
            var previous = telescope.Close();
            camera.SetView(previous.Eye,previous.Target);
            stage = stage with { FieldOfView=previous.VerticalFov };
        }


        // The first frame of a place just reached: reported, and captured if captures are on.
        string? Arrived(WalkCamera at)
        {
            if (arrival is not { } place) return null;
            arrival = null;
            var path = options.CaptureDirectory is null ? null : Path.Combine(options.CaptureDirectory, $"{++captures:00}-{place}.png");
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"OBSERVATION at {place}{Looking(at)}; camera {at.Eye}; capture {path ?? "off"}"));
            return path;
        }

        void CaptureExplore(string directory)
        {
            void Capture(string name)
            {
                renderer.SetExploreWheel(explore);
                if (!renderer.DrawFrame(ViewProjection(stage,camera,renderer.Size),
                    DistantViewProjection(stage,camera,renderer.Size),Geometry.SunView(sun,stage.ShadowCenter,stage.ShadowRadius),
                    Path.Combine(directory,name+".png"))) throw new InvalidOperationException($"Explore capture failed: {name}.");
            }
            var walking = new ExploreView(camera.Eye, camera.Target);
            Capture("explore-0-walk");
            var choices = Choices();
            foreach (var action in new[] { ExploreAction.Orbit, ExploreAction.Sweep })
            {
                explore.PressTab(choices);
                explore.Point(100 * ExploreWheel.Spoke(choices.IndexOf(action),choices.Count));
                if (action == ExploreAction.Orbit) Capture("explore-1-wheel");
                RunExplore(window,explore.ReleaseTab());
                var shot = RoverCinema.View(action,action == ExploreAction.Orbit ? 6 : 2,robots!.CinemaAnchor!.Value,camera.Ground!)
                    ?? throw new InvalidOperationException("Cinema shot has missing terrain.");
                camera.SetView(shot.Eye,shot.Target);
                Capture(action == ExploreAction.Orbit ? "explore-2-orbit" : "explore-3-sweep");
            }
            StopCinema();
            if (new ExploreView(camera.Eye,camera.Target) != walking) throw new InvalidOperationException("Camera not restored exactly.");
            Capture("explore-4-restored");
            Console.WriteLine("EXPLORE SMOKE exact camera restore");
        }

        void RunFrames()
        {
            while (!window.ShouldClose && clock.Elapsed.TotalSeconds < options.Seconds)
            {
                Glfw.PollEvents();
                var now = clock.Elapsed.TotalSeconds;
                renderer.SetExploreWheel(explore);
                if (destinationView is { } vista && moonCamera is { } station)
                {
                    controls.Update((float)(now-lastFrame));
                    trace?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"{now:F4},{station.Eye.X},{station.Eye.Y},{station.Eye.Z},{station.Direction.X},{station.Direction.Y},{station.Direction.Z},{currentDestination}"));
                    if(renderer.Ready())
                    {
                        var path=Arrived(station);
                        renderer.DrawFrame(ViewProjection(vista,station,renderer.Size),DistantViewProjection(vista,station,renderer.Size),
                            Geometry.SunView(DestinationSun,vista.ShadowCenter,vista.ShadowRadius),path);
                    }
                    else Thread.Sleep(50);
                    lastFrame=now;
                    continue;
                }
                var dt = (float)(now-lastFrame);
                if (telescope.Active && flight?.Active == true) LeaveTelescope();

                bool droneMeshChanged = false;
                if (flight?.Active == true && droneControls is not null)
                {
                    savedWalk ??= new DroneFlight.View(camera.Eye,camera.Target);
                    var before = flight.Mode;
                    flight.Update(dt,droneControls.Read());
                    if (before != flight.Mode) Console.WriteLine($"DRONE {before} -> {flight.Mode}");
                    if (flight.Active)
                    {
                        var rig = flight.Camera(dt);
                        camera.SetView(rig.Eye,rig.Target);
                        var fov = float.DegreesToRadians(flight.Onboard?57:49);
                        if (stage.FieldOfView != fov) stage = stage with { FieldOfView=fov };
                        droneMeshChanged = now>=nextDroneUpload;
                    }
                }
                if (flight?.Active != true)
                {
                    if (savedWalk is { } restore)
                    {
                        camera.SetView(restore.Eye,restore.Target);
                        stage = stage with { FieldOfView=walkingFov };
                        savedWalk = null;
                        droneMeshChanged = true; // Keep the landed mesh in its new location.
                    }
                    else if(telescope.Active)
                    {
                        var view=telescope.Update(dt);
                        camera.SetView(view.Eye,view.Target);
                        stage=stage with { FieldOfView=view.VerticalFov };
                    }
                    else if (cinema is { } mode && !explore.Open)
                    {
                        if (robots?.CinemaAnchor is { } rover && camera.Ground is { } ground
                            && RoverCinema.View(mode, cinemaSeconds, rover, ground) is { } shot)
                        {
                            camera.SetView(shot.Eye, shot.Target);
                            cinemaSeconds += Math.Clamp(dt, 0, .10f);
                        }
                        else StopCinema();
                    }
                    else if (!explore.Open) controls.Update(dt);
                }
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

                renderer.ShowTelescopeEyepiece(telescope.Active);
                if (robotAssets is not null && Environment.GetEnvironmentVariable("PLANETARY_ROBOT_HUD") != "0")
                    renderer.SetRobotHud(robotAssets,telescope.Active?"scope":flight is null?"exhibit":RobotHud.FlightState(flight));

                if (droneMeshChanged && robots is not null && flight is not null)
                {
                    renderer.SetPilotHelicopter(robots.DroneMesh(flight));
                    nextDroneUpload = now+1.0/24.0; // Pilot path; production should use a streamed transform, not upload a mesh.
                }

                if (renderer.Rebuilds != rebuilds)
                {
                    rebuilds = renderer.Rebuilds;
                    var (width, height) = renderer.Size;
                    var resizePath = options.CaptureDirectory is null ? null : Path.Combine(options.CaptureDirectory, $"{++captures:00}-window-{width}x{height}.png");
                    var resizeDrawn = renderer.DrawFrame(ViewProjection(stage, camera, renderer.Size,telescope.Active?telescope.OpticalDirection:null), DistantViewProjection(stage, camera, renderer.Size,telescope.Active?telescope.OpticalDirection:null), Geometry.SunView(sun, stage.ShadowCenter, stage.ShadowRadius), resizePath);
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"WINDOW {width}x{height}{Looking(camera)}; camera {camera.Eye}; capture {(resizeDrawn ? resizePath ?? "off" : "missed")}"));
                    continue;
                }

                if (viewChanged)
                {
                    viewChanged = false;
                    var viewPath = options.CaptureDirectory is null ? null : Path.Combine(options.CaptureDirectory, $"{++captures:00}-view.png");
                    var viewDrawn = renderer.DrawFrame(ViewProjection(stage, camera, renderer.Size,telescope.Active?telescope.OpticalDirection:null), DistantViewProjection(stage, camera, renderer.Size,telescope.Active?telescope.OpticalDirection:null), Geometry.SunView(sun, stage.ShadowCenter, stage.ShadowRadius), viewPath);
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
                        if (flight is not null && stage.Ground is { } terrain) flight.Ground=terrain;
                        neighborShown = true;
                        if (options.Hidden && Environment.GetEnvironmentVariable("PLANETARY_EXPLORE_SMOKE") == "1"
                            && options.CaptureDirectory is { } explorePath && robots?.CinemaAnchor is { })
                            CaptureExplore(explorePath);
                        if (destinationSmoke && options.CaptureDirectory is { } destinationPath)
                        {
                            if (Environment.GetEnvironmentVariable("PLANETARY_SOLAR_DISC_SMOKE")=="1")
                                RunSolarDiscSmoke(renderer,stage,marker,destinationPath);
                            else RunMoonDestinationSmoke(renderer,stage,sun,marker,destinationPath);
                            return;
                        }
                        if (moonDemo is not null && options.Hidden && options.CaptureDirectory is { } skyPath)
                        {
                            if(Math.Abs((double)sun.Azimuth - moonDemo.SunAzimuth)>.0001 || Math.Abs((double)sun.Elevation-moonDemo.SunElevation)>.0001)
                                throw new InvalidDataException("The active solar scene does not match the lunar fixture timestamp.");
                            RunMoonSkySmoke(renderer,stage,sun,moonDemo,skyPath);
                            return;
                        }
                        if (telescopeSmoke && options.CaptureDirectory is { } scopePath)
                        {
                            RunTelescopeSmoke(renderer,stage,sun,scopePath);
                            return;
                        }

                        if (recipe is not null && flight is not null && robots is not null && options.CaptureDirectory is { } recipePath)
                        {
                            DroneVideo.Render drawVideo=(path,view,onboard)=>DrawDroneView(renderer,stage,sun,robots,flight,path,view,onboard);
                            recipe.Replay(flight, view=>CaptureDroneView(renderer,stage,sun,robots,flight,recipePath,"recipe-panorama",view),
                                video is null ? null : tick=>video.OnTick(flight,tick,drawVideo));
                            video?.Finish(flight,drawVideo);
                            recipeCompleted=true;
                            Console.WriteLine("DRONE RECIPE completed and landed.");
                            return;
                        }
                        if (droneSmoke && flight is not null && robots is not null && options.CaptureDirectory is { } dronePath)
                        {
                            RunDroneSmoke(renderer,stage,sun,robots,flight,dronePath);
                            return;
                        }
                        if ((robotView is not ("drone" or "terrain-walk")) && robots is not null && options.CaptureDirectory is { } robotOutput)
                        {
                            bool capturedFlight = robotView is "flight" or "heli-cam";
                            int frames = robotView switch { "orbit" => 12, "flight" or "heli-cam" => 16, _ => 1 };
                            for (int i = 0; i < frames; i++)
                            {
                                float t = robotView == "orbit" ? MathF.Tau * i / frames : i * .15f;
                                var view = robots.View(stage,robotView,t);
                                var pose = new WalkCamera(view);
                                if (capturedFlight) renderer.SetPilotHelicopter(robots.HelicopterMesh(t,true));
                                if (!renderer.DrawFrame(ViewProjection(view,pose,renderer.Size),DistantViewProjection(view,pose,renderer.Size),
                                    Geometry.SunView(sun,stage.ShadowCenter,stage.ShadowRadius),
                                    Path.Combine(robotOutput,$"robot-{i:D2}.png")))
                                    throw new InvalidOperationException($"Robot frame {i} failed.");
                            }
                            return;
                        }
                        if (Environment.GetEnvironmentVariable("PLANETARY_SHADOW_WALK") == "1"
                            && options.CaptureDirectory is { } walkDirectory)
                        {
                            // Diagnostic: keep the loaded mesh and Sun fixed; only change the camera at fixed steps.
                            using var walk = new StreamWriter(Path.Combine(walkDirectory, "shadow-walk.csv"));
                            walk.WriteLine("frame,eyeX,eyeY,eyeZ,lookX,lookY,lookZ,m11,m12,m13,m14,m21,m22,m23,m24,m31,m32,m33,m34,m41,m42,m43,m44");
                            const int stillFrames = 3;
                            const int walkFrames = 16;
                            const int turnFrames = 8;
                            for (int frame = 0; frame < stillFrames * 2 + walkFrames + turnFrames; frame++)
                            {
                                if (frame >= stillFrames && frame < stillFrames + walkFrames)
                                    camera.Walk(0, 1, 1f / 30f);
                                else if (frame >= stillFrames + walkFrames && frame < stillFrames + walkFrames + turnFrames)
                                    camera.Look(MathF.PI / (18 * turnFrames), 0);
                                var eye = camera.Eye;
                                var look = camera.Direction;
                                var light = Geometry.SunView(sun, stage.ShadowCenter, stage.ShadowRadius);
                                walk.WriteLine(FormattableString.Invariant(
                                    $"{frame},{eye.X:R},{eye.Y:R},{eye.Z:R},{look.X:R},{look.Y:R},{look.Z:R},{light.M11:R},{light.M12:R},{light.M13:R},{light.M14:R},{light.M21:R},{light.M22:R},{light.M23:R},{light.M24:R},{light.M31:R},{light.M32:R},{light.M33:R},{light.M34:R},{light.M41:R},{light.M42:R},{light.M43:R},{light.M44:R}"));
                                if (!renderer.DrawFrame(ViewProjection(stage, camera, renderer.Size,telescope.Active?telescope.OpticalDirection:null),
                                    DistantViewProjection(stage, camera, renderer.Size,telescope.Active?telescope.OpticalDirection:null), light,
                                    Path.Combine(walkDirectory, $"walk-{frame:D3}.png")))
                                    throw new InvalidOperationException($"Shadow walk frame {frame} was not drawn.");
                            }
                            return;
                        }
                        var after = clock.Elapsed.TotalSeconds;
                        var neighborPath = options.CaptureDirectory is null ? null : Path.Combine(options.CaptureDirectory, $"{++captures:00}-neighbor.png");
                        var neighborDrawn = renderer.DrawFrame(ViewProjection(stage, camera, renderer.Size,telescope.Active?telescope.OpticalDirection:null), DistantViewProjection(stage, camera, renderer.Size,telescope.Active?telescope.OpticalDirection:null), Geometry.SunView(sun, stage.ShadowCenter, stage.ShadowRadius), neighborPath);
                        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                            $"NEIGHBOR Applied; loaded in {(now - loadingSince) * 1000:F0} ms, slowest frame meanwhile {slowestFrame * 1000:F1} ms, switched in {(after - before) * 1000:F2} ms{Looking(camera)}; camera {camera.Eye}; capture {(neighborDrawn ? neighborPath ?? "off" : "missed")}"));
                        continue;
                    }
                }

                // One check at a time, as the reloader requires. Frames go on while the file is read.
                string? news = null;
                string? capturePath = Arrived(camera);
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
                        capturePath ??= Path.Combine(options.CaptureDirectory, $"{++captures:00}-{name}.png");
                    }
                }
                else if (check is null && clock.Elapsed.TotalSeconds >= nextCheck)
                {
                    check = reloader.CheckForChangesAsync();
                }

                var drawn = renderer.DrawFrame(ViewProjection(stage, camera, renderer.Size,telescope.Active?telescope.OpticalDirection:null), DistantViewProjection(stage, camera, renderer.Size,telescope.Active?telescope.OpticalDirection:null), Geometry.SunView(sun, stage.ShadowCenter, stage.ShadowRadius), capturePath);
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

    /// <summary>
    /// The opt-in distant terrain and the labels that say what is on screen. A distant tile that cannot be shown is
    /// reported and left out: the HiRISE view goes on without it.
    /// </summary>
    private static void ShowDistant(VulkanRenderer renderer, Options options)
    {
        var label = new List<Vertex>();
        if (options.DistantPath is not null)
        {
            try
            {
                var started = Stopwatch.StartNew();
                var vertices = TerrainTile.Load(options.DistantPath).BuildDistantMesh(SelectDistantStride());
                renderer.SetDistant(renderer.Upload(vertices));
                Geometry.AddLabel(label, "DISTANT TERRAIN USGS", row: 3);
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"DISTANT Applied; {vertices.Length / 6} cells, {vertices.Length * (long)Unsafe.SizeOf<Vertex>() / 1e6:F0} MB, ready in {started.Elapsed.TotalMilliseconds:F0} ms"));
            }
            catch (Exception e) when (IsUnusableTile(e))
            {
                Console.WriteLine($"DISTANT Rejected({e.Message}); the view goes on without it");
            }
            catch (VkResultError e) when (e.Result is VkResult.ErrorOutOfDeviceMemory or VkResult.ErrorMemoryMapFailed)
            {
                Console.WriteLine($"DISTANT Rejected(GPU upload unavailable: {e.Message}); the view goes on without it");
            }
        }

        if (options.ViewPath is not null)
        {
            Geometry.AddLabel(label, "CAMERA NOT REGISTERED", row: 4);
            Console.WriteLine($"VIEW provisional camera from {options.ViewPath}; not checked against the photo");
        }

        if (label.Count > 0 && Environment.GetEnvironmentVariable("PLANETARY_ROBOT_ASSETS") is null && Environment.GetEnvironmentVariable("PLANETARY_MOON_FIXTURE") is null)
        {
            renderer.SetOverlay(renderer.Upload([.. label]));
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
    private static void RunTelescopeSmoke(VulkanRenderer renderer,Stage stage,LightingSettings sun,string directory)
    {
        var compass=float.DegreesToRadians(228.2f);
        var tilt=float.DegreesToRadians(3.6f);
        var aim=stage.Eye+Geometry.World(MathF.Sin(compass)*MathF.Cos(tilt),MathF.Cos(compass)*MathF.Cos(tilt),MathF.Sin(tilt));
        var scope=new TelescopePilot();
        void Capture(TelescopePilot.View view,string name,bool eyepiece)
        {
            renderer.ShowTelescopeEyepiece(eyepiece);
            var shot=stage with { Eye=view.Eye,Target=view.Target,FieldOfView=view.VerticalFov };
            var camera=new WalkCamera(shot);
            if (!renderer.DrawFrame(ViewProjection(shot,camera,renderer.Size),DistantViewProjection(shot,camera,renderer.Size),
                Geometry.SunView(sun,stage.ShadowCenter,stage.ShadowRadius),Path.Combine(directory,$"telescope-{name}.png")))
                throw new InvalidOperationException($"Telescope smoke capture failed: {name}");
            Console.WriteLine(FormattableString.Invariant(
                $"TELESCOPE {name} eye={view.Eye} target={view.Target} field={float.RadiansToDegrees(view.VerticalFov):F5}"));
        }
        var wide=new TelescopePilot.View(stage.Eye,aim,stage.FieldOfView);
        Capture(wide,"wide",false);
        if (!scope.Open(wide.Eye,wide.Target,wide.VerticalFov,stage.Ground)) throw new InvalidOperationException("Cannot locate telescope ground.");
        TelescopePilot.View Settle()
        {
            for (int i=0;i<120;i++) scope.Update(1f/60f);
            return scope.Update(0);
        }
        Capture(Settle(),"12x",true);
        scope.AdjustPower(40);
        Capture(Settle(),"100x",true);
        Capture(scope.Close(),"closed",false);
    }


    private static void RunDroneSmoke(VulkanRenderer renderer,Stage stage,LightingSettings sun,RobotPilot robots,DroneFlight flight,string directory)
    {
        const float dt=1f/60f;
        if (!flight.Launch()) throw new InvalidOperationException("The drone failed to launch.");
        void Step(int ticks,DroneFlight.Stick stick=default)
        {
            for (int i=0;i<ticks;i++) flight.Update(dt,stick);
        }
        void Capture(string mode) => CaptureDroneView(renderer,stage,sun,robots,flight,directory,mode,flight.Camera(.1f));
        Step(85);
        Capture("chase");
        flight.Orbit(1.15f,.15f);
        for (int i=0;i<24;i++) flight.Camera(dt);
        Capture("orbit");
        Step(75,new DroneFlight.Stick(.7f,.6f,.4f,.5f));
        if (flight.Mode!=DroneFlight.FlightMode.Manual) throw new InvalidOperationException("No manual takeover.");
        flight.ToggleView();
        Capture("onboard");
        Step(78);
        if (flight.Mode!=DroneFlight.FlightMode.Survey) throw new InvalidOperationException("No autopilot handover.");
        flight.ToggleView();
        Capture("survey");
        flight.Land();
        Step(480);
        if (flight.Active) throw new InvalidOperationException("The drone did not land.");
        Capture("landed");
    }

    private static void CaptureDroneView(VulkanRenderer renderer,Stage stage,LightingSettings sun,RobotPilot robots,DroneFlight flight,string directory,string mode,DroneFlight.View view)
        {
            if (!DrawDroneView(renderer,stage,sun,robots,flight,Path.Combine(directory,$"drone-{mode}.png"),view,flight.Onboard))
                throw new InvalidOperationException($"Drone smoke capture failed: {mode}");
            Console.WriteLine($"DRONE SMOKE {mode} mode={flight.Mode} onboard={flight.Onboard} position={flight.Position}");
        }

    private static bool DrawDroneView(VulkanRenderer renderer,Stage stage,LightingSettings sun,RobotPilot robots,DroneFlight flight,string path,DroneFlight.View view,bool onboard)
        {
            renderer.SetPilotHelicopter(robots.DroneMesh(flight));
            if (Environment.GetEnvironmentVariable("PLANETARY_ROBOT_ASSETS") is { } assets
                && Environment.GetEnvironmentVariable("PLANETARY_ROBOT_HUD") != "0")
                renderer.SetRobotHud(assets,RobotHud.FlightState(flight,onboard));
            var shot=stage with { Eye=view.Eye,Target=view.Target,FieldOfView=float.DegreesToRadians(onboard?57:49) };
            var pose=new WalkCamera(shot);
            return renderer.DrawFrame(ViewProjection(shot,pose,renderer.Size),DistantViewProjection(shot,pose,renderer.Size),
                Geometry.SunView(sun,stage.ShadowCenter,stage.ShadowRadius),path);
        }

    private static Matrix4x4 ViewProjection(Stage stage, WalkCamera camera, (int Width, int Height) size, Vector3? lookDirection=null)
    {
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(stage.FieldOfView, size.Width / (float)size.Height, 0.1f, stage.ViewDistance);
        projection.M22 = -projection.M22; // Vulkan's clip space has y pointing down
        return Matrix4x4.CreateLookTo(camera.Eye,lookDirection ?? camera.Direction,stage.FixedViewUp ?? Vector3.UnitY) * projection;
    }

    /// <summary>
    /// The CTX pass fills the view where no HiRISE mesh is drawn. Use the same near plane so it can fill the space immediately beyond a HiRISE edge.
    /// </summary>
    private static Matrix4x4 DistantViewProjection(Stage stage, WalkCamera camera, (int Width, int Height) size, Vector3? lookDirection=null)
    {
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(stage.FieldOfView, size.Width / (float)size.Height, 0.1f, 25_000f);
        projection.M22 = -projection.M22;
        return Matrix4x4.CreateLookTo(camera.Eye,lookDirection ?? camera.Direction,stage.FixedViewUp ?? Vector3.UnitY) * projection;
    }

    /// <summary>
    /// A fixed camera from a file such as the Sol 4 photo reference's camera-candidate.json: where it is in local
    /// east/north/up metres, where it looks, its vertical field of view and the picture's size. It is provisional: the
    /// file must say so, and nothing checks it against the photo.
    /// </summary>
    private static (Stage Stage, int2 Size) WithView(Stage stage, string path)
    {
        using var file = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        var root = file.RootElement;
        if (!root.TryGetProperty("activation"u8, out var activation) || activation.GetString()?.StartsWith("provisional", StringComparison.Ordinal) != true)
        {
            throw new InvalidDataException("not a provisional camera candidate");
        }

        Vector3 Enu(string name)
        {
            var v = root.GetProperty(name).EnumerateArray().Select(e => (float)e.GetDouble()).ToArray();
            return v.Length == 3 ? Geometry.World(v[0], v[1], v[2]) : throw new InvalidDataException($"{name} is not three numbers");
        }

        var eye = Enu("candidate_camera_enu_m");
        var axis = Vector3.Normalize(Enu("candidate_unit_axis_enu"));
        var fov = root.GetProperty("approximate_linear_fov_deg"u8)[1].GetDouble();
        var pixels = root.GetProperty("pixel_dimensions"u8);
        var size = new int2(pixels[0].GetInt32() / 2, pixels[1].GetInt32() / 2);
        if (fov is <= 0 or >= 120 || size.X < SmallestSize.X || size.Y < SmallestSize.Y)
        {
            throw new InvalidDataException("the field of view or picture size is out of range");
        }

        return (stage with { Eye = eye, Target = eye + axis, FieldOfView = float.DegreesToRadians((float)fov) }, size);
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
                case "--distant" when i + 1 < args.Length:
                    options = options with { DistantPath = Path.GetFullPath(args[++i]) };
                    break;
                case "--view" when i + 1 < args.Length:
                    options = options with { ViewPath = Path.GetFullPath(args[++i]) };
                    break;
                case "--observed-zone" when options.ObservedZonePath is null && i + 1 < args.Length && !args[i + 1].StartsWith('-'):
                    options = options with { ObservedZonePath = Path.GetFullPath(args[++i]) };
                    break;
                case "--observed-site" when options.ObservedSitePath is null && i + 1 < args.Length && !args[i + 1].StartsWith('-'):
                    options = options with { ObservedSitePath = Path.GetFullPath(args[++i]) };
                    break;
                case "--observed-site-view" when options.ObservedSiteView is null && i + 1 < args.Length && args[i + 1] is ("sol15" or "sol16" or "survey"):
                    options = options with { ObservedSiteView = args[++i] };
                    break;
                case "--observed-zone-provenance":
                    options = options with { ObservedZoneProvenance = true };
                    break;
                case "--observed-zone-smooth":
                    options = options with { ObservedZoneSmooth = true };
                    break;
                case "--observed-zone-pigment":
                    options = options with { ObservedZonePigment = true };
                    break;
                case "--observed-zone-check":
                    options = options with { ObservedZoneCheck = true };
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

        if ((options.ObservedSitePath is null) != (options.ObservedSiteView is null)) return false;
        if (options.ObservedSitePath is not null && (options.ObservedZonePath is null || options.ObservedZoneSmooth || options.ObservedZonePigment)) return false;
        if (options.ObservedZonePath is null && (options.ObservedZoneProvenance || options.ObservedZoneCheck || options.ObservedZoneSmooth || options.ObservedZonePigment)) return false;
        if (options.ObservedZoneProvenance && (options.ObservedZoneSmooth || options.ObservedZonePigment)) return false;
        if (options.ObservedZonePath is not null && (options.TerrainPath is not null || options.NeighborPath is not null ||
            options.DistantPath is not null || options.ViewPath is not null ||
            options.ObservedZoneCheck && (options.CaptureDirectory is not null || options.ObservedZoneProvenance))) return false;
        return options.NeighborPath is null || options.TerrainPath is not null;
    }

    private sealed record Options(
        string ScenePath, string? TerrainPath, string? NeighborPath, bool Shadows, double Seconds, string? CaptureDirectory, string? TracePath, bool Hidden, string? DistantPath = null, string? ViewPath = null, string? ObservedZonePath = null, bool ObservedZoneProvenance = false, bool ObservedZoneCheck = false, bool ObservedZoneSmooth = false, bool ObservedZonePigment = false, string? ObservedSitePath = null, string? ObservedSiteView = null);

    /// <summary>Both tiles joined and the new one's mesh, or the problem that keeps it out.</summary>
    private sealed record Neighbor(TerrainTile? Joined, VulkanRenderer.GpuMesh? Mesh, string? Problem);
}
