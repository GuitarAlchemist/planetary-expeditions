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
    private const string Usage = "Usage: PlanetaryExpeditions --regional-expedition <bundle> [--capture-dir NEW_DIR] [--regional-backdrop CTX_VISUAL.json] [--regional-soil PINNED_ASSETS] [--regional-scout PINNED_ASSETS] [--regional-hdr 1] | --regional-expedition-check <bundle> [--regional-backdrop CTX_VISUAL.json] [--regional-soil PINNED_ASSETS] [--regional-scout PINNED_ASSETS] [--regional-hdr 1] | PlanetaryExpeditions [scene.json] [--terrain tile.json [--neighbor tile.json] | --ridge native-patch.json [--ridge-context native-context.json] [--ridge-rocks SEED] [--ridge-check]] [--sector tile-folder points-folder [--sector-provenance] [--sector-route] [--sector-beauty [--sector-margin]]] [--coupon folder [--coupon-lod 1|2|4] [--coupon-view rover|close|side] [--coupon-stereo folder] [--coupon-arc | --coupon-walk] [--coupon-provenance | --coupon-mask | --coupon-material]] [--observed-zone FOLDER [--observed-zone-provenance | --observed-zone-check]] [--no-shadows] [--distant ctx.json] [--view camera.json] [--seconds N] [--capture-dir DIR] [--trace frames.csv] [--hidden]";

    private static int Main(string[] args)
    {
        if(args is ["--observed-zone-selftest"]){ObservedStereoZone.CheckSynthetic();return 0;}
        try{_ = FictionalRobots.ReadBreed(Environment.GetEnvironmentVariable(FictionalRobots.BreedVariable));
            _ = FictionalRobots.ReadGait(Environment.GetEnvironmentVariable(FictionalRobots.GaitVariable));
            _ = FictionalRobots.ReadSnakeGait(Environment.GetEnvironmentVariable(FictionalRobots.SnakeGaitVariable));
            _ = FictionalRobots.ReadSnakeStyle(Environment.GetEnvironmentVariable(FictionalRobots.SnakeStyleVariable));}
        catch(InvalidDataException e){Console.Error.WriteLine($"Cannot start: {e.Message}");return 2;}
        var fictionalStill=FictionalRobots.Enabled(Environment.GetEnvironmentVariable(FictionalRobots.CaptureVariable));
        var fictionalVideo=FictionalRobots.Enabled(Environment.GetEnvironmentVariable(FictionalRobotVideo.Variable));
        var fictionalCapture=fictionalStill||fictionalVideo;
        try
        {
            var subject=Environment.GetEnvironmentVariable(FictionalRobotVideo.SubjectVariable);
            _=FictionalRobotVideo.Subjects(subject);
            if(!fictionalVideo&&!string.IsNullOrEmpty(subject))
                throw new InvalidDataException("Fictional video subject requires explicit video mode.");
        }
        catch(InvalidDataException e){Console.Error.WriteLine($"Cannot start: {e.Message}");return 2;}
        if(fictionalStill&&fictionalVideo){Console.Error.WriteLine("Cannot start: fictional still and video flags are mutually exclusive.");return 2;}
        var monoCaptureRequested=Environment.GetEnvironmentVariable(MonocyclePrototype.CaptureVariable)=="1" || Environment.GetEnvironmentVariable(MonocyclePilot.Capture)=="1" || Environment.GetEnvironmentVariable(MonocycleFilm.Variable) is {Length:>0};
        if(fictionalCapture&&(monoCaptureRequested||Environment.GetEnvironmentVariable(MonocyclePilot.Variable)=="1")){Console.Error.WriteLine("Cannot start: select exactly one fictional vehicle capture.");return 2;}
        if(args.Length>0&&args[0] is "--regional-expedition" or "--regional-expedition-check")
        {
            if(fictionalCapture||monoCaptureRequested){Console.Error.WriteLine("Cannot start: fictional vehicle capture is local Jezero only.");return 2;}
            return RunRegionalExpeditionCommand(args);
        }
        if(fictionalVideo&&args.Length>0&&(args[0].StartsWith("--telescope-",StringComparison.Ordinal)||args[0].StartsWith("--native-",StringComparison.Ordinal)||args[0] is "--temporal-near-witness" or "--neural-material-witness"))
        {Console.Error.WriteLine("Cannot start: fictional video cannot run another witness.");return 2;}
        if(args is ["--camera-place",..])return RunCameraPlace(args);
        if(args is ["--native-metric-bricks",var brickSource,var brickOut])
        {try{NativeMetricBricks.Export(brickSource,brickOut);return 0;}catch(Exception e){Console.Error.WriteLine(e.Message);return 2;}}
        if(args is ["--native-metric-bricks-verify",var verifySource,var verifyOut])
        {try{NativeMetricBricks.Verify(verifySource,verifyOut);return 0;}catch(Exception e){Console.Error.WriteLine(e.Message);return 2;}}
        if(args is ["--native-metric-bricks-selftest"]){NativeMetricBricks.Check();return 0;}
        if(args is [CandorCapture.Argument,..])return RunCandorCapture(args);
        if(args is ["--native-coupon-check",var nativeCheck])
        {try{NativeReferenceCoupon.Load(nativeCheck);return 0;}catch(Exception e){Console.Error.WriteLine(e.Message);return 2;}}
        if(args is ["--native-coupon-selftest"]){NativeReferenceCoupon.Check();return 0;}
        if(args is ["--telescope-bearing-selftest"]){ScopeBearingReadout.Check();return 0;}
        if(args is ["--telescope-range-selftest"]){TelescopeRangefinder.Check();return 0;}
        if(args is ["--telescope-range-replay-check",var near,var neighbor,var assets,var ctx])
        {TelescopeReplay.CheckRange(near,neighbor,assets,ctx);return 0;}
        if(args is ["--telescope-range-native",var rangeTile,var rangeCtx]){TelescopeRangefinder.CheckNative(rangeTile,rangeCtx);return 0;}
        if (args.Length == 2 && args[0] == "--temporal-near-witness")
            return NearInputGpuWitness.Run(args[1]);
        if (args.Length == 2 && args[0] == "--neural-material-witness")
            return NearInputGpuWitness.RunMaterial(args[1]);
        if (!TryParse(args, out var options))
        {
            Console.Error.WriteLine(Usage);
            Console.Error.WriteLine("Native diagnostic: [scene.json] --native-coupon SOURCE --hidden --seconds N --capture-dir DIR | --native-coupon-check SOURCE | --native-coupon-selftest");
            return 2;
        }
        if(fictionalCapture)
        {
            if(fictionalVideo&&FictionalRobotVideo.Conflict(fictionalStill,options.Shadows,
                Environment.GetEnvironmentVariable(DroneVideo.Variable) is {Length:>0}||
                Environment.GetEnvironmentVariable(CinematicRails.Variable) is {Length:>0}) is {} videoConflict)
            {Console.Error.WriteLine($"Cannot start: fictional video {videoConflict}.");return 2;}
            var competing=options.NativeCouponPath is not null||options.NeighborPath is not null||options.SectorPath is not null||options.CouponPath is not null
                ||options.RidgePath is not null||options.ViewPath is not null||options.TracePath is not null
                ||Environment.GetEnvironmentVariable(DroneRecipe.Variable) is not null
                ||Environment.GetEnvironmentVariable(TelescopeReplay.Variable) is not null
                ||Environment.GetEnvironmentVariable("PLANETARY_MOON_FIXTURE") is not null
                ||Environment.GetEnvironmentVariables().Keys.Cast<string>().Any(name=>
                    name.StartsWith("PLANETARY_",StringComparison.Ordinal)
                    &&(name.Contains("_SMOKE",StringComparison.Ordinal)||name.Contains("_REPLAY",StringComparison.Ordinal)
                        ||name.Contains("_PROBE",StringComparison.Ordinal)||name=="PLANETARY_SHADOW_WALK")
                    &&Environment.GetEnvironmentVariable(name) is {Length:>0} value&&value!="0");
            var fictionalConflict=FictionalRobotCapture.Conflict(options.Hidden,options.CaptureDirectory is not null,options.TerrainPath is not null,competing,
                Environment.GetEnvironmentVariable("PLANETARY_ROBOT_ASSETS") is {Length:>0},Environment.GetEnvironmentVariable(RealText.EnabledVariable)=="1");
            if(fictionalConflict is not null){Console.Error.WriteLine($"Cannot start: fictional robot capture {fictionalConflict}.");return 2;}
            try
            {
                if(Directory.Exists(options.CaptureDirectory)&&Directory.EnumerateFileSystemEntries(options.CaptureDirectory).Any())
                {Console.Error.WriteLine("Cannot start: fictional robot capture directory must be new or empty.");return 2;}
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException)
            {Console.Error.WriteLine($"Cannot start: capture directory {e.Message}");return 2;}
        }
        var compactSectorHud=CompactSectorHud.Enabled(Environment.GetEnvironmentVariable(CompactSectorHud.Variable),
            options.SectorBeauty,options.SectorMargin,options.SectorPaint==CouponPaint.Provenance);

        if(GeologyPockets.Enabled && GeologyPocketMaterial.Conflict(options.TerrainPath is not null,
            options.SectorPath is not null || options.CouponPath is not null || options.RidgePath is not null,
            PebbleLayout.Enabled, !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLANETARY_ROBOT_ASSETS")),
            Environment.GetEnvironmentVariable("PLANETARY_ROBOT_VIEW") ?? "pair",
            Environment.GetEnvironmentVariable("PLANETARY_REAL_TEXT")=="1", Environment.GetEnvironmentVariable("PLANETARY_ROCK_LOOK"),
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLANETARY_ROCK_RAY_EXPORT")) ||
            Environment.GetEnvironmentVariable("PLANETARY_RAY_CONTACT")=="1",
            hiddenMoonCapture:options.Hidden && options.CaptureDirectory is not null &&
                Environment.GetEnvironmentVariable("PLANETARY_MOON_FIXTURE") is not null) is {} geologyConflict)
        {
            Console.Error.WriteLine($"Cannot start: illustrative geology pockets require {geologyConflict}.");
            return 2;
        }

        // A ridge visit is an independent walking-only startup, not a teleport of the Jezero mission.
        if (options.RidgePath is not null && RidgeVisit.MissionConflict() is { } conflict)
        {
            Console.Error.WriteLine($"Cannot start: ridge walking mode is incompatible with {conflict}");
            return 2;
        }

        if (options.CouponPath is not null && Sol3Coupon.Conflict(options.Hidden, options.CaptureDirectory is not null,
                options.TerrainPath is not null || options.RidgePath is not null || options.NeighborPath is not null || options.DistantPath is not null || options.ViewPath is not null,
                Environment.GetEnvironmentVariables().Keys.Cast<string>(), options.CouponWalk) is { } couponConflict)
        {
            Console.Error.WriteLine($"Cannot start: coupon: {couponConflict}");
            return 2;
        }
        if(options.NativeCouponPath is not null && Sol3Coupon.Conflict(options.Hidden,options.CaptureDirectory is not null,false,
            Environment.GetEnvironmentVariables().Keys.Cast<string>(),false) is { } nativeConflict)
        {
            Console.Error.WriteLine($"Cannot start: native coupon: {nativeConflict}");
            return 2;
        }

        if (options.ObservedZonePath is not null)
        {
            var observedConflict = ObservedStereoZone.Conflict(options.Hidden || options.ObservedZoneCheck,
                options.CaptureDirectory is not null || options.ObservedZoneCheck,
                Environment.GetEnvironmentVariables().Keys.Cast<string>());
            if (observedConflict is not null)
            {
                Console.Error.WriteLine($"Cannot start: observed stereo {observedConflict}");
                return 2;
            }
            if (options.ObservedZoneCheck)
            {
                try { ObservedStereoZone.Load(options.ObservedZonePath, false).Check(); return 0; }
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

        bool telescopeReplay;
        try
        {
            telescopeReplay = TelescopeReplay.Enabled(Environment.GetEnvironmentVariable(TelescopeReplay.Variable));
            if (telescopeReplay)
                TelescopeReplay.ValidateContext(options.Hidden, options.CaptureDirectory is not null, options.NeighborPath is not null,
                    robots: Environment.GetEnvironmentVariable("PLANETARY_ROBOT_ASSETS") is not null,
                    ownView: options.ViewPath is not null || options.SectorPath is not null,
                    competing: recipe is not null || Environment.GetEnvironmentVariable("PLANETARY_MOON_FIXTURE") is not null
                    || new[] { "PLANETARY_TELESCOPE_SMOKE", "PLANETARY_DRONE_SMOKE", "PLANETARY_MOON_DESTINATION_SMOKE", "PLANETARY_EXPLORE_SMOKE" }
                        .Any(name => Environment.GetEnvironmentVariable(name) == "1"));
        }
        catch (InvalidDataException e)
        {
            Console.Error.WriteLine($"Cannot start: {e.Message}");
            return 2;
        }

        VkSampleCountFlags samples;
        bool solarDisc;
        WeatherMotion? weather;
        try
        {
            samples = SceneMultisampling.Parse(Environment.GetEnvironmentVariable(SceneMultisampling.Variable));
            _=VulkanApiPolicy.Select(null,Environment.GetEnvironmentVariable(VulkanApiPolicy.Variable));
            bool hdr=HdrComposite.Parse(Environment.GetEnvironmentVariable(HdrComposite.Variable),Environment.GetEnvironmentVariable(HdrComposite.ClearVariable),samples);
            if(hdr&&(options.NativeCouponPath is not null||options.CouponPath is not null||options.SectorPath is not null||
                Environment.GetEnvironmentVariable("PLANETARY_ROCK_LOOK") is "ids" or "mask"||
                Environment.GetEnvironmentVariables().Keys.Cast<string>().Any(k=>k.StartsWith("PLANETARY_",StringComparison.OrdinalIgnoreCase)&&
                    k.Contains("_PROBE",StringComparison.OrdinalIgnoreCase)&&Environment.GetEnvironmentVariable(k) is {Length:>0} value&&value!="0")))
                throw new InvalidDataException("HDR composite is an illustrative scene look, not a diagnostic/provenance capture.");
            _=RockIndirectPlan.Parse(Environment.GetEnvironmentVariable(RockIndirectPlan.Variable));
            if (Environment.GetEnvironmentVariable("PLANETARY_ROCK_LOOK") == "ids" &&
                (!options.Hidden || options.CaptureDirectory is null || options.TerrainPath is null || samples != SceneMultisampling.Off ||
                 Environment.GetEnvironmentVariable("PLANETARY_ROCK_PATCH") != "sol4" ||
                 Environment.GetEnvironmentVariable("PLANETARY_FOREGROUND_ROCKS") != "1" ||
                 Environment.GetEnvironmentVariable("PLANETARY_LOCAL_SOIL") != "1" ||
                 Environment.GetEnvironmentVariable("PLANETARY_RELIEF_PEBBLES") != "1" ||
                 string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PLANETARY_ROBOT_ASSETS")) ||
                 Environment.GetEnvironmentVariable("PLANETARY_RAY_CONTACT") == "1"))
                throw new InvalidDataException("Rock piece IDs require a hidden single-sample Sol4 soil capture, without ray contact.");
            weather = WeatherMotion.Read(Environment.GetEnvironmentVariable(WeatherMotion.Variable), Environment.GetEnvironmentVariable(WeatherMotion.SecondVariable), options.Hidden || options.CaptureDirectory is not null);
            solarDisc = SolarDisc.Enabled(Environment.GetEnvironmentVariable(SolarDisc.Variable));
        }
        catch (InvalidDataException e)
        {
            Console.Error.WriteLine($"Cannot start: {e.Message}");
            return 2;
        }

        // Shaders and the vertex layout they read are checked first, before anything slow and before any window.
        var cacheTimings = PipelineCacheFile.Enabled(Environment.GetEnvironmentVariable(PipelineCacheFile.Variable));
        var cacheStageClock = cacheTimings ? System.Diagnostics.Stopwatch.StartNew() : null;
        TerrainShaders shaders;
        try
        {
            VertexLayout.Check();
            shaders = ShaderSources.LoadTerrain(ShaderSources.Folder);
            if(Environment.GetEnvironmentVariable(HdrComposite.Variable)=="1")CheckHdrShaders();
        }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Cannot start: shader {e.Message}");
            return 2;
        }

        if (cacheStageClock is not null)
        {
            Console.WriteLine($"PIPELINE CACHE shaders_ms={cacheStageClock.Elapsed.TotalMilliseconds:F2}");
            cacheStageClock.Restart();
        }
        // The window opens only on a valid scene: there is no last valid one to fall back to yet.
        var reloader = new SceneReloader(options.ScenePath);
        if (reloader.CheckForChangesAsync().GetAwaiter().GetResult() is Rejected(var reason))
        {
            Console.Error.WriteLine($"Cannot start: {options.ScenePath}: {reason}");
            return 2;
        }

        TerrainTile? tile = null;
        RidgeVisit? ridge = null;
        MeasuredSector? sector = null;
        var stage = TestScene.Stage;
        try
        {
            if (options.ObservedZonePath is { } observedPath)
                stage = ObservedStereoZone.Load(observedPath, options.ObservedZoneProvenance).Stage;
            else if(options.NativeCouponPath is { } nativePath)
                stage=NativeReferenceCoupon.Load(nativePath);
            else if (options.RidgePath is { } ridgePath)
            {
                ridge = RidgeVisit.Load(ridgePath, options.RidgeContextPath, options.RidgeRockSeed);
                tile = ridge.Tile;
                stage = ridge.Stage;
            }
            else if (options.TerrainPath is { } terrainPath)
            {
                tile = TerrainTile.Load(terrainPath);
                stage = tile.GroundLevelStage(allowCloseRockDetail: options.SectorPath is null);
                if (options.SectorPath is { } sectorPath)
                {
                    (stage, sector) = Sol3Coupon.Load(sectorPath, options.SectorPoints).PlaceIn(stage, tile.GroundVertices, tile.DrawnHeight, options.SectorPaint, options.SectorBeauty ? tile.DrawnPlane : null, options.SectorBeauty ? tile.DrawnTriangles : null,options.SectorMargin,compactSectorHud);
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"SECTOR source={Sol3Coupon.SourceId} status=HOLD place=ILLUSTRATIVE east={sector.Middle.X:F3} north={sector.Middle.Y:F3} lift={sector.Lift:F3} paint={options.SectorPaint}"));
                }
            }
            else if (options.CouponPath is { } couponPath)
            {
                var coupon = Sol3Coupon.Load(couponPath, options.CouponStereo);
                stage = options.CouponWalk ? coupon.WalkStage(options.CouponPaint) : coupon.Stage(options.CouponStep, options.CouponView, options.CouponPaint);
            }
        }
        catch (Exception e) when (IsUnusableTile(e) || options.NativeCouponPath is not null && e is (System.Xml.XmlException or FormatException or InvalidOperationException or KeyNotFoundException or ArgumentException))
        {
            Console.Error.WriteLine($"Cannot start: terrain {options.NativeCouponPath ?? options.RidgePath ?? options.TerrainPath ?? options.CouponPath}: {e.Message}");
            return 2;
        }

        // Reuse the actual startup stage and mesh preflight without creating a Vulkan window.
        if (options.RidgeCheck)
        {
            ridge!.Preflight(reloader.ActiveScene!.Marker!);
            return 0;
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

        if(fictionalCapture&&tile?.IsNativeJezeroLandingTile!=true)
        {Console.Error.WriteLine("Cannot start: fictional robot capture needs the original native HiRISE landing product.");return 2;}
        DustDevil? dustDevil = null;
        try
        {
            if (DustDevil.Read(Environment.GetEnvironmentVariable(DustDevil.Variable), Environment.GetEnvironmentVariable(DustDevil.SecondsVariable)) is { } wanted)
            {
                // The moons in Jezero's sky are drawn far behind it, and nothing may be laid over them.
                DustDevil.RequireCompatibleSky(wanted,Environment.GetEnvironmentVariable("PLANETARY_MOON_FIXTURE") is not null);
                if (weather is not null && Environment.GetEnvironmentVariable(DustDevil.SecondsVariable) is not null)
                    throw new InvalidDataException($"Weather uses {WeatherMotion.SecondVariable}, not {DustDevil.SecondsVariable}.");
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
            video = DroneVideo.Open(Environment.GetEnvironmentVariable(DroneVideo.Variable), recipe, options.CaptureDirectory, shots:Environment.GetEnvironmentVariable(CinematicRails.Variable));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Cannot start: {e.Message}");
            return 2;
        }

        // Opt-in prototype. Off, or without a usable font, labels keep their block letters.
        using var environmentText = RealText.FromEnvironment();
        if(GeologyPockets.Enabled && environmentText is null)
        {Console.Error.WriteLine("Cannot start: geology pockets need a usable proportional font.");return 2;}
        RealText? sectorText = null;
        if ((Environment.GetEnvironmentVariable(MonocyclePilot.Variable)=="1" || sector is not null || TelescopeRangefinder.Enabled(Environment.GetEnvironmentVariable(TelescopeRangefinder.Variable)) || ScopeBearingSample.Enabled(Environment.GetEnvironmentVariable(ScopeBearingSample.Variable))) && environmentText is null)
        {
            // The sector's labels need digits and small print that the block letters do not have.
            try
            {
                sectorText = RealText.Open(RealText.DefaultFont, french: false);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException
                or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
            {
                if(sector is not null||Environment.GetEnvironmentVariable(MonocyclePilot.Variable)=="1")
                { Console.Error.WriteLine($"Cannot start: measured sector or cockpit needs a real font: {e.Message}");return 2; }
                Console.Error.WriteLine($"Rangefinder HUD unavailable without a real font: {e.Message}");
            }
        }

        using var realText = sectorText;

        if(fictionalCapture&&RealText.Active is null)
        {Console.Error.WriteLine("Cannot start: fictional robot capture requires a readable proportional font.");return 2;}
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


            if (cacheStageClock is not null)
            {
                Console.WriteLine($"PIPELINE CACHE scene_and_window_ms={cacheStageClock.Elapsed.TotalMilliseconds:F2}");
                cacheStageClock.Restart();
            }
            using var renderer = new VulkanRenderer(window, shaders, samples, weather) { Shadows = options.Shadows };
            if (cacheStageClock is not null) Console.WriteLine($"PIPELINE CACHE renderer_ctor_ms={cacheStageClock.Elapsed.TotalMilliseconds:F2}");
            if (solarDisc) renderer.SetSolarDisc();
            using var trace = options.TracePath is null ? null : new StreamWriter(options.TracePath) { AutoFlush = true };
            Console.WriteLine($"WATCHING {options.ScenePath}");
            if (Environment.GetEnvironmentVariable(SiteBricks.Variable) is { Length: > 0 } siteFolder)
            {
                try
                {
                    var site = SiteBricks.Load(siteFolder, tile is { IsJezeroLanding: true } ? tile.SamplesSha256 : throw new InvalidDataException("site bricks need the terrain tile they were made for"));
                    renderer.SetSiteBricks(site);
                    SiteStones.Found(site);
                    if (Environment.GetEnvironmentVariable(SiteBricksTuner.Variable) == "1")
                    {
                        renderer.SiteTuner = new SiteBricksTuner(siteFolder, site, renderer);
                        Console.WriteLine($"SITE BRICKS live: {Path.Combine(siteFolder, "site.json")}");
                    }
                }
                catch (Exception e) when (e is InvalidDataException or IOException or KeyNotFoundException or InvalidOperationException or FormatException or System.Text.Json.JsonException)
                {
                    Console.Error.WriteLine($"Cannot start: {SiteBricks.Variable}: {e.Message}");
                    return 2;
                }
            }
            var rangeDistant=ShowDistant(renderer, options);
            ridge?.UploadContext(renderer);
            if (dustDevil is not null) renderer.SetDustDevil(dustDevil, stage.Ground);
            Run(window, renderer, reloader, stage, tile, options, trace, recipe, video, sector,compactSectorHud,rangeDistant,telescopeReplay);
            if (sector is not null) Console.WriteLine($"SECTOR contact {sector.Counts}");
            return 0;
        }
        catch (InvalidDataException e) when (Environment.GetEnvironmentVariable(MonocyclePilot.Variable)=="1"||Environment.GetEnvironmentVariable(MonocyclePilot.Capture)=="1"||Environment.GetEnvironmentVariable(MonocycleFilm.Variable) is {Length:>0})
        {Console.Error.WriteLine($"Monocycle pilot failed: {e.Message}");return 2;}
        catch (InvalidDataException e) when (fictionalCapture)
        {
            Console.Error.WriteLine($"Fictional robot capture failed: {e.Message}");
            return 2;
        }
        catch (InvalidDataException e) when (recipe is not null)
        {
            Console.Error.WriteLine($"Drone recipe failed: {e.Message}");
            return 2;
        }
        catch (InvalidDataException e) when (telescopeReplay)
        {
            Console.Error.WriteLine($"Telescope replay failed: {e.Message}");
            return 2;
        }
        catch(HdrCompositeUnsupportedException e)
        {Console.Error.WriteLine($"Cannot start HDR composite: {e.Message}");return 2;}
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

    private static void Run(GlfwWindow window, VulkanRenderer renderer, SceneReloader reloader, Stage stage, TerrainTile? tile, Options options, StreamWriter? trace, DroneRecipe? recipe, DroneVideo? video, MeasuredSector? sector = null,bool compactSectorHud=false,TerrainTile? rangeDistant=null,bool telescopeReplay=false)
    {
        var moonPath=Environment.GetEnvironmentVariable("PLANETARY_MOON_FIXTURE");
        var moonDemo=moonPath is null ? null : MoonSky.Load(moonPath);
        var robotAssets = Environment.GetEnvironmentVariable("PLANETARY_ROBOT_ASSETS");
        var robotView = Environment.GetEnvironmentVariable("PLANETARY_ROBOT_VIEW") ?? "pair";
        var robots = robotAssets is null ? null : new RobotPilot(robotAssets, stage);
        var monoCapture=Environment.GetEnvironmentVariable(MonocyclePrototype.CaptureVariable)=="1";
        var monoEnabled=Environment.GetEnvironmentVariable(MonocyclePrototype.EnabledVariable)=="1";
        bool monoPilot=Environment.GetEnvironmentVariable(MonocyclePilot.Variable)=="1",monoPilotCapture=Environment.GetEnvironmentVariable(MonocyclePilot.Capture)=="1";
        var monoFilm=Environment.GetEnvironmentVariable(MonocycleFilm.Variable);
        if(!string.IsNullOrEmpty(monoFilm)&&(!monoPilotCapture||!monoPilot||monoFilm is not ("chase" or "cockpit" or MonocycleHillFilm.Mode)))
            throw new InvalidDataException("Monocycle film requires isolated hidden pilot capture and chase, cockpit or hill-cockpit view.");
        if(monoFilm==MonocycleHillFilm.Mode&&Environment.GetEnvironmentVariable(MonocyclePilot.OffroadVariable)!="1")
            throw new InvalidDataException("Native hill cockpit film requires explicit offroad mode.");
        if((monoPilot||monoPilotCapture)&&(!monoEnabled||!monoPilot||monoCapture||options.Hidden!=monoPilotCapture||monoPilotCapture&&options.CaptureDirectory is null||
           tile?.IsNativeJezeroLandingTile!=true||options.SectorPath is not null||options.CouponPath is not null||options.RidgePath is not null||recipe is not null||telescopeReplay||moonDemo is not null||
           new[]{"PLANETARY_EXPLORE_SMOKE","PLANETARY_TELESCOPE_SMOKE","PLANETARY_DRONE_SMOKE","PLANETARY_MOON_DESTINATION_SMOKE","PLANETARY_LOCATION_DETAILS_SMOKE",FictionalRobots.CaptureVariable}.Any(flag=>Environment.GetEnvironmentVariable(flag)=="1")))
            throw new InvalidDataException("Dedicated monocycle pilot needs original native Jezero, explicit opt-in and isolated hidden capture or visible interactive session.");
        MonocycleRoute? mono=null;
        if(monoCapture&&(!monoEnabled||!options.Hidden||options.CaptureDirectory is null||options.TerrainPath is null||options.SectorPath is not null||options.CouponPath is not null||options.RidgePath is not null||recipe is not null||telescopeReplay||moonDemo is not null||
            new[]{"PLANETARY_EXPLORE_SMOKE","PLANETARY_TELESCOPE_SMOKE","PLANETARY_DRONE_SMOKE","PLANETARY_MOON_DESTINATION_SMOKE","PLANETARY_LOCATION_DETAILS_SMOKE"}.Any(flag=>Environment.GetEnvironmentVariable(flag)=="1")))
            throw new InvalidDataException("Monocycle capture needs explicit opt-in and an isolated hidden ordinary Jezero scene, with a new capture directory and no other replays.");
        // Existing hidden/NASA captures stay unaffected even if the interactive flag was inherited.
        if(monoEnabled&&(!options.Hidden||monoCapture||monoPilotCapture))
        {
            mono=tile?.GeographicAnchor is not null&&stage.Contact is null&&sector is null?MonocycleRoute.TryCreate(stage,robots?.CinemaAnchor,robots?.IngenuityAnchor):null;
            if(mono is not null)renderer.SetMonocycle(mono);
            else if(monoCapture||monoPilot)throw new InvalidDataException("Monocycle capture refused: no bounded gentle native-ground loop.");
            else Console.WriteLine("MONOCYCLE refused: no bounded gentle native-ground loop within the current scene; default scene unchanged.");
        }
        bool bearingEnabled=ScopeBearingSample.Enabled(Environment.GetEnvironmentVariable(ScopeBearingSample.Variable))&&RealText.Active is not null;
        bool rangeEnabled=TelescopeRangefinder.Enabled(Environment.GetEnvironmentVariable(TelescopeRangefinder.Variable)) && RealText.Active is not null;
        TelescopeRangefinder.VirtualMeshSurface? rangeRover=null, rangeHeli=null;
        Vertex[][]? rangeFlightParts=null;
        var rangeNear=tile;
        if (robots is not null)
        {
            var roverMesh=robots.RoverMesh();
            var heliMesh=robots.HelicopterMesh();
            renderer.SetPilotRobots(roverMesh,heliMesh);
            renderer.RoverRuns=RoverSuspension.Enabled||RoverSuspension.Rolls?robots.Suspension?.Runs:null;
            if(rangeEnabled&&heliMesh.Length>0)rangeHeli=new(heliMesh);
            if(rangeEnabled&&roverMesh.Length>0)rangeRover=new(roverMesh);
            if (Environment.GetEnvironmentVariable("PLANETARY_LOCAL_SOIL")=="1") renderer.SetLocalTerrainMaterial(robotAssets!);
            var materialMode=Environment.GetEnvironmentVariable("PLANETARY_ROBOT_MATERIALS");
            var materialExhibit = robotView is "material" or "material-ref" or "shadow-pair";
            var sceneEnvironment = materialMode == "scene-env";
            var flightMaterials = FlightPresentation.UseMaterials(FlightPresentation.MaterialsEnabled, FlightPresentation.Enabled, robotView, materialMode);
            if (FlightPresentation.MaterialsEnabled && !flightMaterials) Console.WriteLine("INGENUITY FLIGHT PBR requires drone, scene-env and instanced flight; inactive.");
            if ((materialExhibit && materialMode is ("1" or "probe" or "env" or "scene-env"))
                || (sceneEnvironment && robotView == "pair") || flightMaterials)
                renderer.SetIngenuityMaterials(robotAssets!,robots.MaterialHelicopterMesh(robotAssets!),materialMode=="probe",detailedEnvironment: materialMode=="env" || sceneEnvironment,sceneEnvironment: sceneEnvironment, flightGeometry: flightMaterials ? robots.FlightMaterialParts(robotAssets!) : null);
            if(Environment.GetEnvironmentVariable(RoverWheelMaterials.Variable) is {Length:>0} wheelFolder&&robots.RoverVisible)
            {
                var wheelPayload=RoverWheelMaterials.Load(wheelFolder,robotAssets!);
                renderer.SetRoverWheelMaterials(wheelPayload,robotAssets!,robots.MaterialWheelsMesh(wheelPayload),robots.RoverBodyVertexCount,
                    probe:Environment.GetEnvironmentVariable("PLANETARY_ROVER_WHEEL_PBR_PROBE"));
            }
            if(Environment.GetEnvironmentVariable(RoverBodyMaterials.Variable) is {Length:>0} bodyFolder&&robots.RoverVisible)
            {
                var bodyPayload=RoverBodyMaterials.Load(bodyFolder,robotAssets!);
                renderer.SetRoverBodyMaterials(bodyPayload,robotAssets!,robots.MaterialBodyMesh(bodyPayload),robots.RoverBodyVertexCount,
                    Environment.GetEnvironmentVariable("PLANETARY_ROVER_BODY_PBR_PROBE"));
            }
            if(Environment.GetEnvironmentVariable(RoverMetalMaterials.Variable) is {Length:>0} metalFolder&&robots.RoverVisible)
            {
                var metalPayload=RoverMetalMaterials.Load(metalFolder,robotAssets!);
                renderer.SetRoverMetalMaterials(metalPayload,robotAssets!,robots.MaterialMetalMesh(metalPayload),robots.RoverBodyVertexCount,
                    Environment.GetEnvironmentVariable("PLANETARY_ROVER_METAL_PBR_PROBE"));
            }
            if(RoverSuspension.Rolls&&robots.RoverVisible&&robots.RoverAxles is {} axles)renderer.InitializeRoverWheels(axles.Middles,axles.Axle);
            // An explicit comparison camera takes precedence over the default robot staging view.
            if (options.ViewPath is null) stage = robots.View(stage,robotView);
        }
        if(monoPilot)
        {
            if(mono is null)throw new InvalidDataException("Monocycle pilot route unavailable.");
            var (pilotSun,pilotMarker)=Active(reloader);
            renderer.RockToneGain=(float)reloader.ActiveScene!.RockToneGain;
            renderer.SetMesh(stage.BuildMesh(pilotMarker));
            RunMonocyclePilot(window,renderer,stage,mono,pilotSun,robots,options,monoPilotCapture,tile!.GeographicAnchor);
            return;
        }
        if(moonDemo is not null)
        {
            var target=moonDemo.Moons.Single(m=>m.Id==moonDemo.Target);
            stage=stage with { Target=stage.Eye+target.Direction,FieldOfView=float.DegreesToRadians(43) };
            if(Environment.GetEnvironmentVariable("PLANETARY_MOON_DISABLED")!="1") renderer.SetMoonSky(moonDemo);
        }
        double nextGlobeUpdate = 0;
        (int,int) globeSize = default;
        bool globeVisible = false;
        var globeEnabled = Environment.GetEnvironmentVariable(MarsHudSample.EnabledVariable) == "1";
        var tvHudEnabled = TvHud.Enabled(Environment.GetEnvironmentVariable(TvHud.Variable)) && RealText.Active is not null;
        if(TvHud.Enabled(Environment.GetEnvironmentVariable(TvHud.Variable)))Console.WriteLine(tvHudEnabled?"TV HUD: proportional 720p-safe telemetry; illustrative lighting.":"TV HUD unavailable: enable PLANETARY_REAL_TEXT=1 with a usable font.");
        double nextTvHudUpdate=0;
        (TvHudWorld World,TvHudMode Mode,int Width,int Height,bool Hidden,bool Arrival)? previousTvHud=null;
        var tvArrival=new TvHudArrival();
        var locationEnabled = globeEnabled && Environment.GetEnvironmentVariable(LocationPopover.Variable) == "1";
        var locationPopover = new LocationPopover();
        var castEnabled=CastEntry.Enabled(Environment.GetEnvironmentVariable(CastEntry.Variable),options.Hidden);
        if(castEnabled)Console.WriteLine("CAST F10: open Chrome local TV preview; choose the Planetary window and TV manually.");
        var locationReplay = Environment.GetEnvironmentVariable("PLANETARY_LOCATION_DETAILS_SMOKE")=="1";
        var locationReplayCompleted=false;
        if(locationReplay && (!locationEnabled||RealText.Active is null||!options.Hidden||options.CaptureDirectory is null||
            options.NeighborPath is null||tile?.GeographicAnchor is null||telescopeReplay||recipe is not null||moonDemo is not null||
            options.SectorPath is not null||new[]{"PLANETARY_EXPLORE_SMOKE","PLANETARY_TELESCOPE_SMOKE","PLANETARY_DRONE_SMOKE","PLANETARY_MOON_DESTINATION_SMOKE"}
                .Any(flag=>Environment.GetEnvironmentVariable(flag)=="1")))
            throw new InvalidDataException("Location details smoke requires enabled real text/globe/details and anchored hidden neighbor scene, without other replays.");
        (LocationWorld? World,bool Open,int Width,int Height,MarsSite? Selected)? previousLocationLayout=null;
        double nextLocationUpdate=0;
        var camera = new WalkCamera(stage);
        var wideShadow = (stage.ShadowCenter, stage.ShadowRadius);
        var routeWalked = false;
        var explore = new ExploreWheel();
        var visualQuality = renderer.CreateVisualQuality(); // loaded resources only; MSAA is immutable for this renderer
        bool visualQualityUsed = false;
        Console.WriteLine("VISUAL F9: cycle loaded raster modes | F4: shadows | anti-aliasing is a launch setting.");
        ExploreAction? cinema = null;
        ExploreView? cinemaReturn = null;
        float cinemaSeconds = 0;
        WalkCamera? moonCamera = null; // walks on the moon being visited; Jezero's camera waits untouched
        var flight = robotView == "drone" ? robots?.CreateDrone(stage) : null;
        var flightCameraEase = flight is not null && FlightCameraEase.Enabled ? new FlightCameraEase() : null;
        if(flight is not null&&FlightPresentation.Enabled)
        {
            var flightParts=robots!.FlightLocalParts();
            renderer.InitializeFlightParts(flightParts);
            if(rangeEnabled)rangeFlightParts=flightParts;
        }

        var telescope = new TelescopePilot();
        double nextRangeUpdate=0; bool rangeVisible=false; (int,int) rangeSize=default;
        // Space also makes the drone climb, so there is no hop in flight, nor through the telescope.
        var drive = robots?.CreateRoverDrive(stage, flight);
        // Opt-in local exhibit only: don't introduce invented actors into measured stereo,
        // diagnostic captures, regional/multiworld replay or unsupported/synthetic terrain.
        var fictionalRobots=FictionalRobots.Enabled(Environment.GetEnvironmentVariable(FictionalRobots.Variable))
            &&!options.Hidden&&recipe is null&&!telescopeReplay&&!locationReplay&&tile?.GeographicAnchor is not null
            &&sector is null&&stage.Contact is null&&RealText.Active is not null&&robots?.CinemaAnchor is {} fictionOrigin
            ?new FictionalRobots(new(fictionOrigin.X,fictionOrigin.Z),FictionalRobots.ReadBreed(Environment.GetEnvironmentVariable(FictionalRobots.BreedVariable)),FictionalRobots.ReadGait(Environment.GetEnvironmentVariable(FictionalRobots.GaitVariable)),FictionalRobots.ReadSnakeGait(Environment.GetEnvironmentVariable(FictionalRobots.SnakeGaitVariable))):null;
        if(fictionalRobots is not null)Console.WriteLine(FictionalRobots.Notice+" (illustrative kinematics; not NASA assets).");
        long fictionalUploadTick=-1;
        if (flight is not null && drive is not null)
            flight.RoverPositionAtLaunch = () => drive.Position;
        using var sites = SiteGuide.FromEnvironment(window, renderer, tile?.IsJezeroLanding == true && options.RidgePath is null && sector is null && recipe is null && !telescopeReplay && !locationReplay);
        var controls = new WalkControls(window, () => moonCamera ?? camera, () => !explore.Open && cinema is null && drive?.Active != true && sites?.Busy != true,
            canHop: () => flight?.Active != true && !telescope.Active);
        var roverControls = drive is null ? null : new RoverControls(window, drive);
        var quit = new QuitPrompt();
        var mailbox=SceneCommandMailbox.FromEnvironment(!options.Hidden&&recipe is null&&!telescopeReplay&&!locationReplay&&
            !options.SectorRoute&&!options.CouponArc&&!options.CouponWalk,options.ScenePath);
        double nextMailboxPoll=0;
        static double Seconds() => Environment.TickCount64 / 1000.0;
        if (drive is not null)
            Console.WriteLine("PERSEVERANCE  G: drive, G or Escape: back to walking | W/S (Z/S AZERTY) or up/down: forward/back | A/D (Q/D AZERTY) or left/right: turn | right mouse drag: chase orbit. Illustrative speed.");
        Console.WriteLine("QUIT Escape leaves the current mode. While walking it asks, and Enter confirms. The window's close button always works.");

        bool telescopeSmoke = options.Hidden && Environment.GetEnvironmentVariable("PLANETARY_TELESCOPE_SMOKE")=="1";

        bool droneSmoke = flight is not null && options.Hidden
            && Environment.GetEnvironmentVariable("PLANETARY_DRONE_SMOKE") == "1";
        if (recipe is not null && flight is null) throw new InvalidDataException("Recipe has no virtual drone on the loaded terrain.");
        bool recipeCompleted=false;
        var telescopeReplayCompleted = false;
        var walkingFov = stage.FieldOfView;
        DroneFlight.View? savedWalk = null;
        var nextDroneUpload = 0.0;
        if (robotAssets is not null && Environment.GetEnvironmentVariable("PLANETARY_ROBOT_HUD") != "0")
            renderer.SetRobotHud(robotAssets,flight is null ? "exhibit" : "parked");
        if (flight is not null)
            Console.WriteLine("JEZERO DRONE  F: launch | WASD/ZQSD: fly | Space/C: rise/descend | Q/E (A/E AZERTY) or arrows: yaw | right mouse drag: chase orbit/onboard look | Home: recenter onboard | V: onboard/chase | Shift: boost | Escape: land. Release sticks: auto survey.");

        var destinationDemo = robotAssets is not null || moonDemo is not null ||
            Environment.GetEnvironmentVariable("PLANETARY_MOON_DESTINATIONS")=="1";
        // Build the tiny orthographic portraits once from the very same robot and measured moon meshes.
        var portraits=robots?.ExplorePortraits() ?? new Dictionary<ExploreAction,ExploreThumbnail>();
        if(destinationDemo && Environment.GetEnvironmentVariable("PLANETARY_MOON_SHAPES") is {Length:>0} shapesPath)
        {
            foreach(var (action,id) in new[]{(ExploreAction.Phobos,401),(ExploreAction.Deimos,402)})
            {
                try { portraits[action]=ExploreThumbnail.Moon(MoonShape.Load(shapesPath,id)); }
                catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException)
                { Console.WriteLine($"Explore portrait {action} unavailable: {e.Message}"); }
            }
        }
        renderer.SetExplorePortraits(portraits);
        var destinationSmoke = options.Hidden && Environment.GetEnvironmentVariable("PLANETARY_MOON_DESTINATION_SMOKE")=="1";
        MoonDestinationPilot.Destination? currentDestination=null;
        Stage? destinationView=null;
        var telescopeEnabled=robotAssets is not null || moonDemo is not null || telescopeSmoke || rangeEnabled || bearingEnabled
            || Environment.GetEnvironmentVariable("PLANETARY_TELESCOPE")=="1";
        var scopeControls=telescopeEnabled?new TelescopeControls(window,telescope):null;
        double scopeLocalUntil=0;
        var droneControls = flight is not null ? new DroneControls(window,flight,
            () => currentDestination is null && !telescope.Active && !explore.Open && cinema is null && camera.Grounded && drive?.Active != true && sites?.Busy != true) : null;
        var views=new Dictionary<MoonDestinationPilot.Destination,(Stage Stage,WalkCamera Camera)>();
        var moonShapeReceipts=new Dictionary<MoonDestinationPilot.Destination,string>();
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
            if (currentDestination is { } moon)
                return [ExploreAction.Jezero, moon == MoonDestinationPilot.Destination.Phobos ? ExploreAction.Deimos : ExploreAction.Phobos];
            return ExploreLabels.JezeroChoices(robots?.CinemaAnchor is not null,destinationDemo,flight is not null,drive is not null);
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
                case ExploreAction.Jezero: SceneKey(w, GlfwKey.F8, GlfwKeyAction.Press); break;
                case ExploreAction.Drone: flight?.Launch(); break;
                case ExploreAction.Rover: EnterRover(); break;
            }
            Console.WriteLine($"EXPLORE {choice}");
        }
        bool CanExplore() => !telescope.Active && flight?.Active != true && drive?.Active != true && (moonCamera ?? camera).Grounded;

        PilotModes Modes() => new(explore.Open, cinema is not null, currentDestination is not null, telescope.Active,
            flight?.Active == true, drive?.Active == true, !(moonCamera ?? camera).Grounded);
        var plainTitle = stage.Title;
        var rockStop = ""; // what stops the walker or the drone
        void ShowTitle() => window.Title = quit.Open ? "Quit? Enter: yes | Escape: no"
            : drive?.Active == true ? "Driving Perseverance | W/S drive, A/D turn, G or Escape: walk" + (drive.Blocked == RoverBlock.None ? "" : $" | stopped: {drive.Reason()}")
            : plainTitle + (rockStop == "" ? "" : $" | stopped: {rockStop}");
        void EnterRover()
        {
            if (drive is null || !Modes().CanDrive || !drive.Enter(new(camera.Eye, camera.Target))) return;
            controls.Clear();
            droneControls?.Clear();
            roverControls!.Clear();
            stage = stage with { FieldOfView = float.DegreesToRadians(49) };
            Console.WriteLine($"ROVER driving from {drive.Position}");
            ShowTitle();
        }
        void LeaveRover()
        {
            if (drive?.Active != true) return;
            var walking = drive.Leave();
            roverControls!.Clear();
            camera.SetView(walking.Eye, walking.Target);
            stage = stage with { FieldOfView = walkingFov };
            Console.WriteLine($"ROVER left at {drive.Position}; walking");
            ShowTitle();
        }
        var remoteRobots=mailbox is null?null:new VirtualRobotControl(drive,flight,EnterRover,LeaveRover);
        bool RobotRemoteAllowed()=>sites?.Busy!=true&&mailbox is {Disabled:false,CinemaActive:false}&&currentDestination is null&&tile?.GeographicAnchor is not null&&stage.Contact is null&&!quit.Open&&!locationPopover.Open&&!explore.Open&&cinema is null&&!telescope.Active&&
            !controls.IsInteracting&&roverControls?.IsInteracting!=true&&droneControls?.IsInteracting!=true;
        var remoteScope=mailbox is not null&&telescopeEnabled?new VirtualTelescopeControl(telescope,OpenTelescope,LeaveTelescope,ScopeTarget):null;
        bool ScopeRemoteAllowed()=>sites?.Busy!=true&&mailbox is {Disabled:false,CinemaActive:false}&&telescopeEnabled&&currentDestination is null&&tile?.GeographicAnchor is not null&&
            !quit.Open&&!locationPopover.Open&&!explore.Open&&cinema is null&&flight?.Active!=true&&drive?.Active!=true&&
            !controls.IsInteracting&&scopeControls?.IsInteracting!=true&&Seconds()>=scopeLocalUntil;
        (Vector3 Direction,string Provenance)? ScopeTarget(string target)
        {
            if(VirtualTelescopeControl.ModelTarget(telescope,target,drive?.Position??robots?.CinemaAnchor,flight?.Position??robots?.IngenuityAnchor) is {} model)return model;
            if(target is not ("phobos" or "deimos")||moonDemo is null||Environment.GetEnvironmentVariable("PLANETARY_MOON_DISABLED")=="1")return null;
            var id=target=="phobos"?401:402;var body=moonDemo.Moons.Single(m=>m.Id==id);
            return body.Elevation>0?(body.Direction,$"loaded NASA/JPL sky fixture {moonDemo.Utc:O}; not live ephemeris or confirmed visibility"):null;
        }
        var remoteWorld=mailbox is not null&&destinationDemo?new VirtualWorldControl(SelectRemoteWorld,WorldObservation):null;
        bool SelectRemoteWorld(string target)=>sites?.Busy!=true&&ChangeDestination(target switch {"phobos"=>MoonDestinationPilot.Destination.Phobos,"deimos"=>MoonDestinationPilot.Destination.Deimos,_=>(MoonDestinationPilot.Destination?)null},keepWindowTitle:true);
        VirtualWorldControl.Observation WorldObservation()=>currentDestination is {} moon?new(moon.ToString(),moonCamera!,$"NAIF measured shape {(moon==MoonDestinationPilot.Destination.Phobos?401:402)}; illustrative surface viewpoint and Mars direction, not surveyed station",moonShapeReceipts.GetValueOrDefault(moon)):
            new(tile?.GeographicAnchor is not null?"Mars":"UnregisteredScene",camera,"existing anchored scene camera; no new site invented");
        bool CastBadgeVisible()=>CastEntry.BadgeVisible(castEnabled,telescope.Active,explore.Open,currentDestination is not null,quit.Open,renderer.Size.Width,renderer.Size.Height);
        void OpenCast()
        {
            if(!CastEntry.CanOpen(castEnabled,window.IsFocused,quit.Open,explore.Open))return;
            CastEntry.Open(RealText.Active?.IsFrench??Environment.GetEnvironmentVariable(RealText.LanguageVariable)=="fr");
        }
        LocationWorld? LocationAvailable()
        {
            if(!locationEnabled||RealText.Active is null||!window.IsFocused||telescope.Active||explore.Open||
                !LocationPopover.Fits(renderer.Size.Width,renderer.Size.Height))return null;
            if(currentDestination is { } moon)return moon==MoonDestinationPilot.Destination.Phobos?LocationWorld.Phobos:LocationWorld.Deimos;
            return tile?.GeographicAnchor is not null?LocationWorld.Mars:null;
        }
        void UpdateLocationDetails(double now)
        {
            if(!locationEnabled)return;
            var body=LocationAvailable();
            locationPopover.Sync(body);
            var key=(body,locationPopover.Open,renderer.Size.Width,renderer.Size.Height,locationPopover.Selected);
            if(previousLocationLayout==key&&now<nextLocationUpdate)return;
            previousLocationLayout=key;nextLocationUpdate=now+.2;
            var selectedCamera=moonCamera??camera;
            var position=selectedCamera.Eye;
            var heading=selectedCamera.Direction;
            var observer="view";
            if(body==LocationWorld.Mars&&flight?.Active==true)
            {
                position=flight.Position;
                heading=new(MathF.Sin(flight.Yaw),0,-MathF.Cos(flight.Yaw));
                observer="Ingenuity simulated";
            }
            else if(body==LocationWorld.Mars&&drive?.Active==true)
            {
                position=drive.Position;
                heading=new(-MathF.Sin(drive.Heading),0,MathF.Cos(drive.Heading));
                observer="Perseverance simulated";
            }
            renderer.SetLocationDetails(LocationDetailsSample.Create(body,renderer.Size.Width,renderer.Size.Height,locationPopover.Open,
                tile?.GeographicAnchor,position,heading,observer,drive?.Position??robots?.CinemaAnchor,flight?.Position??robots?.IngenuityAnchor,locationPopover.Selected));
        }
        void UpdateTvHud(double now,WalkCamera view)
        {
            if(!tvHudEnabled)return;
            var world=currentDestination is {} moon?moon==MoonDestinationPilot.Destination.Phobos?TvHudWorld.Phobos:TvHudWorld.Deimos:
                tile?.GeographicAnchor is not null?TvHudWorld.Jezero:TvHudWorld.Unregistered;
            var mode=telescope.Active?TvHudMode.Telescope:flight?.Active==true?TvHudMode.Flight:drive?.Active==true?TvHudMode.Rover:
                cinema is not null||mailbox?.CinemaActive==true?TvHudMode.Cinema:TvHudMode.Walk;
            var (width,height)=renderer.Size;
            bool hidden=locationPopover.Open||quit.Open||explore.Open;
            bool arrivalTitle=tvArrival.Observe(world,now);
            var key=(world,mode,width,height,hidden,arrivalTitle);
            if(previousTvHud==key&&now<nextTvHudUpdate)return;
            previousTvHud=key;nextTvHudUpdate=now+.2;
            renderer.SetTvHud(hidden?null:TvHudSample.Create(width,height,world,mode,view.Eye,
                telescope.Active?telescope.OpticalDirection:view.Direction,view.Ground?.Invoke(view.Eye.X,-view.Eye.Z),
                world==TvHudWorld.Jezero?drive?.Position??robots?.CinemaAnchor:null) with {Arrival=arrivalTitle, Stop=mode switch {TvHudMode.Rover when SolidRocks.ForRover=>drive?.Reason(RealText.Active?.IsFrench==true),TvHudMode.Flight=>flight?.Reason(RealText.Active?.IsFrench==true),TvHudMode.Walk=>view.Reason(RealText.Active?.IsFrench==true),_=>null}, Navigation=!hidden&&world==TvHudWorld.Jezero&&!telescope.Active&&mailbox?.ShowSol91Navigation==true&&tile?.GeographicAnchor is {} geo&&view.Ground is {} ground?TvNavSample.Create(view.Eye,geo,ground,ViewProjection(stage,view,(width,height))):null, FlightCompass=!hidden&&flight?.Active==true?TvCompassSample.Create(view.Eye,ViewProjection(stage,view,(width,height)),flight.Yaw,flight.HorizontalSpeedMps):null});
        }
        void PressEscape(GlfwWindow w)
        {
            if(mailbox?.StopCinema("LOCAL_ESCAPE")==true)return;
            locationPopover.Sync(LocationAvailable());
            if(locationPopover.Dismiss()) return; // leave the current scene/tool intact
            var action = Modes().Escape;
            if (action != EscapeAction.AskQuit) quit.Cancel();
            switch (action)
            {
                case EscapeAction.CloseWheel: explore.Cancel(); break;
                case EscapeAction.StopCinema: StopCinema(); break;
                case EscapeAction.LeaveMoon: SceneKey(w, GlfwKey.F8, GlfwKeyAction.Press); break;
                case EscapeAction.CloseScope: LeaveTelescope(); break;
                case EscapeAction.LandDrone: flight!.Land(); break;
                case EscapeAction.LeaveRover: LeaveRover(); break;
                case EscapeAction.AskQuit:
                    quit.Escape(Seconds());
                    Console.WriteLine(quit.Open ? "QUIT? Enter: yes | Escape: no" : "QUIT cancelled");
                    break;
            }
            ShowTitle();
        }

        window.OnCursorPos += (w, pos) =>
        {
            if (!w.IsFocused || !explore.Open) return;
            var (width, height) = window.Size;
            var pixels = renderer.Size;
            var offset = ExploreRing.PointerOffset(new((float)pos.X, (float)pos.Y),
                new(width,height), new(pixels.Width,pixels.Height));
            explore.Point(offset, ExploreRing.For(pixels.Width,pixels.Height).Inner);
        };
        // One route for all vertical wheel gestures: in Scope they belong to optical zoom, not the menu.
        window.OnScroll += (w, offset) =>
        {
            if (sites?.Busy == true) return;
            switch (ExploreInput.Scroll(offset.Y,w.IsFocused,telescope.Active,CanExplore(),
                explore.Open,currentDestination is not null,telescopeEnabled,telescope.Power<=TelescopePilot.MinimumPower))
            {
                case ExploreScrollAction.ZoomScope: scopeLocalUntil=Seconds()+.5;telescope.AdjustPower((float)offset.Y); break;
                case ExploreScrollAction.ExitScope: scopeLocalUntil=Seconds()+.5;LeaveTelescope(); break;
                case ExploreScrollAction.EnterScope: scopeLocalUntil=Seconds()+.5;RunExplore(w,ExploreAction.Scope); break;
                case ExploreScrollAction.OpenWheel:
                    var choices = Choices();
                    if (choices.Count <= 1) break;
                    explore.Latch(choices);
                    controls.Clear();
                    droneControls?.Clear();
                    break;
                case ExploreScrollAction.StepWheel: explore.Step(Math.Sign(offset.Y)); break;
            }
        };
        window.OnFocus += (w, _) =>
        {
            explore.FocusChanged(w.IsFocused);
            if (!w.IsFocused) { controls.Clear(); droneControls?.Clear(); roverControls?.Clear(); locationPopover.Sync(null); }
        };
        window.OnMouseButton += (w, button, action, _) =>
        {
            if(sites?.Busy==true||!w.IsFocused||button!=GlfwMouseButton.Left||action!=GlfwButtonAction.Press)return;
            if(CastBadgeVisible())
            {
                var (width,height)=w.Size;
                var pixels=LocationPopover.Pixels(new((float)w.CursorPos.X,(float)w.CursorPos.Y),width,height,renderer.Size.Width,renderer.Size.Height);
                if(pixels is {} p&&CastEntry.Badge(renderer.Size.Width).Contains(p)){OpenCast();return;}
            }
            if(locationEnabled)
            {
                var (width,height)=w.Size;
                var pixels=LocationPopover.Pixels(new((float)w.CursorPos.X,(float)w.CursorPos.Y),width,height,renderer.Size.Width,renderer.Size.Height);
                if(locationPopover.Click(LocationAvailable(),renderer.Size.Width,renderer.Size.Height,pixels))
                {
                    quit.Cancel();
                    ShowTitle();
                    return;
                }
            }
            if(explore.Open)RunExplore(w,explore.Pick());
        };
        if (Choices().Count > 1)
            Console.WriteLine("EXPLORE scroll up: Scope (down at minimum returns); scroll down or Tab: wheel | on a moon scroll/Tab: return or visit | click or Tab release: select | Escape: cancel.");
        window.OnKey += (w, key, _, action, _) =>
        {
            if (sites?.Takes(key, action, free: Modes().Escape == EscapeAction.AskQuit && !quit.Open && !locationPopover.Open && mailbox?.CinemaActive != true) == true) return;
            if (action == GlfwKeyAction.Press)
            {
                if(key==GlfwKey.O||telescope.Active&&key is GlfwKey.Equal or GlfwKey.Minus or GlfwKey.KpAdd or GlfwKey.KpSubtract or GlfwKey.Escape)scopeLocalUntil=Seconds()+.5;
                if(castEnabled&&key==GlfwKey.F10){OpenCast();return;}
                if (key == GlfwKey.Escape)
                {
                    PressEscape(w);
                    return;
                }
                if (quit.Open)
                {
                    // Only Enter answers yes, and only while still plainly walking. Any other key goes on with the scene.
                    var sure = key is GlfwKey.Enter or GlfwKey.KpEnter && Modes().Escape == EscapeAction.AskQuit && quit.Confirm(Seconds());
                    quit.Cancel();
                    ShowTitle();
                    if (sure)
                    {
                        w.ShouldClose = true;
                        return;
                    }
                }
                if (key == GlfwKey.G)
                {
                    if (drive?.Active == true) LeaveRover();
                    else EnterRover();
                    return;
                }
            }
            if (key == GlfwKey.Tab)
            {
                if (action == GlfwKeyAction.Press && CanExplore())
                {
                    var choices = Choices();
                    if (choices.Count <= 1) return;
                    explore.PressTab(choices);
                    controls.Clear();
                    droneControls?.Clear();
                }
                else if (action == GlfwKeyAction.Release)
                {
                    if (w.IsFocused) RunExplore(w, explore.ReleaseTab());
                    else explore.Cancel();
                }
                return;
            }
            if (explore.Open) return;
            if (cinema is not null && action == GlfwKeyAction.Press
                && key is GlfwKey.F6 or GlfwKey.F7 or GlfwKey.F8 or GlfwKey.O)
                StopCinema();
            SceneKey(w, key, action);
        };

        void ReportVisual(GlfwWindow w)
        {
            var status=visualQuality.Describe(currentDestination is not null || renderer.Wireframe) + (renderer.Wireframe ? " | wireframe debug" : "");
            plainTitle=stage.Title+" | "+status;
            ShowTitle();
            Console.WriteLine("VISUAL "+status);
        }

        void SceneKey(GlfwWindow w, GlfwKey key, GlfwKeyAction action)
        {
            // Ridge-only diagnostic: WalkControls already handles R. Capture its reset or the current pose.
            if (options.RidgePath is not null && action == GlfwKeyAction.Press && key is (GlfwKey.R or GlfwKey.F2))
            {
                viewChanged = true;
                return;
            }

            // Independent visual command. No camera, destination, timing or flight property is touched.
            if (action == GlfwKeyAction.Press && key == GlfwKey.F9)
            {
                renderer.ApplyVisualQuality(visualQuality.Next(currentDestination is not null), VisualTraceKind.F9);
                visualQualityUsed=true;
                ReportVisual(w);
                viewChanged=currentDestination is null;
                return;
            }
            if (destinationDemo && action == GlfwKeyAction.Press)
            {
                if(key==GlfwKey.F8){ChangeDestination(null);return;}
                if(key is GlfwKey.F6 or GlfwKey.F7){ChangeDestination(key==GlfwKey.F6?MoonDestinationPilot.Destination.Phobos:MoonDestinationPilot.Destination.Deimos);return;}
                if(currentDestination is not null)return;
            }
            if (action == GlfwKeyAction.Press && key == GlfwKey.O && telescopeEnabled && flight?.Active != true && drive?.Active != true && camera.Grounded)
            {
                if(telescope.Active) LeaveTelescope();
                else OpenTelescope();
                return;
            }
            if (action == GlfwKeyAction.Press && key is (GlfwKey.F3 or GlfwKey.F4))
            {
                if (key == GlfwKey.F3)
                {
                    renderer.Wireframe=!renderer.Wireframe;
                    if (visualQualityUsed) ReportVisual(w);
                }
                else
                {
                    renderer.ApplyVisualQuality(visualQuality.SetShadows(!renderer.Shadows), VisualTraceKind.F4);
                    if (visualQualityUsed) ReportVisual(w);
                }
                viewChanged = true;
            }
        }

        bool ChangeDestination(MoonDestinationPilot.Destination? target,bool keepWindowTitle=false)
        {
            if(!destinationDemo)return false;
            if(target is null)
            {
                if(currentDestination is null)return true;
                renderer.SelectMoonDestination(null);
                currentDestination=null;destinationView=null;moonCamera=null;
                controls.Clear();
                arrival="jezero";
                if(visualQualityUsed&&!keepWindowTitle)ReportVisual(window);
                return true;
            }
            // Same existing F6/F7/F8 destination path. The Mars camera/terrain and parked actors stay intact.
            if(flight?.Active==true){Console.WriteLine("OBSERVATION Land before changing destination.");return false;}
            if(drive?.Active==true){Console.WriteLine("OBSERVATION Leave the rover (G) before changing destination.");return false;}
            var keyMoon=target.Value;
            if(!views.TryGetValue(keyMoon,out var moonView))
            {
                try
                {
                    var shapePath=Environment.GetEnvironmentVariable("PLANETARY_MOON_SHAPES")??throw new InvalidDataException("measured moon shapes missing");
                    var manifest=Path.Combine(shapePath,"measured-moon-shapes.json");
                    string Sha()=>Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(manifest)));
                    var before=Sha();var place=MoonDestinationPilot.Create(keyMoon);
                    if(Sha()!=before)throw new InvalidDataException("moon shape manifest changed during load");
                    moonView=(place,new WalkCamera(place));
                    renderer.SelectMoonDestination(keyMoon,moonView.Stage.BuildMesh(destinationMarker));
                    views.Add(keyMoon,moonView);moonShapeReceipts[keyMoon]=before;
                }
                catch(Exception e) when(IsUnusableTile(e))
                {Console.WriteLine($"OBSERVATION {keyMoon} unavailable: {e.Message}");return false;}
                catch(VkResultError e) when(e.Result is VkResult.ErrorOutOfDeviceMemory or VkResult.ErrorMemoryMapFailed)
                {Console.WriteLine($"OBSERVATION {keyMoon} upload unavailable: {e.Message}");return false;}
            }
            else renderer.SelectMoonDestination(keyMoon);
            if(telescope.Active)LeaveTelescope();
            renderer.ShowTelescopeEyepiece(false);
            moonView.Camera.Reset();controls.Clear();
            currentDestination=keyMoon;destinationView=moonView.Stage;moonCamera=moonView.Camera;
            arrival=keyMoon.ToString().ToLowerInvariant();
            if(visualQualityUsed&&!keepWindowTitle)ReportVisual(window);
            return true;
        }
        if (sites is not null)
        {
            sites.Opened = () => { controls.Clear(); droneControls?.Clear(); quit.Cancel(); };
            sites.Returned = () => { controls.Clear(); ShowTitle(); };
            // The demo's round begins only where a person at rest could open the list, and never behind a hidden or a filming window.
            sites.MayStartCircuit = () => window.IsFocused && Modes().Escape == EscapeAction.AskQuit && !quit.Open && !locationPopover.Open && !explore.Open && !controls.IsInteracting && mailbox?.CinemaActive != true;
            if (!options.Hidden && options.CaptureDirectory is null && !sites.Touring && sites.OpenCircuit() is not null) Console.WriteLine("CIRCUIT ready: it starts by itself when nobody touches anything; any key, the mouse or another window ends it at once.");
            if (locationEnabled && JezeroPlaces.Enabled) sites.OpenMap = () =>
            {
                var (width, height) = renderer.Size;
                var badge = LocationPopover.Badge(LocationWorld.Mars, width);
                if (!locationPopover.Open) locationPopover.Click(LocationAvailable(), width, height, new Vector2(badge.X + (badge.Width / 2), badge.Y + (badge.Height / 2)));
            };
        }
        // The scene on screen. It changes only when a check applies a new one.
        var (sun, marker) = Active(reloader);
        renderer.RockToneGain = (float)reloader.ActiveScene!.RockToneGain;
        ShowMesh();
        void ShowMesh()
        {
            var built = stage.BuildMesh(marker);
            renderer.SetMesh(built);
            // Everyone who is to stop at rocks stops at those of the very mesh that is on screen.
            var rocks = SiteStones.With(built.Rocks, stage.Ground);
            camera.Rocks = SolidRocks.ForWalker ? rocks : null;
            if (flight is not null) flight.Rocks = SolidRocks.ForDrone ? rocks : null;
            if (drive is null || !SolidRocks.ForRover) return;
            drive.Rocks = rocks;
            if (built.Rocks is null) Console.WriteLine("ROVER rocks unknown: this mesh has no list of them, so it drives through any.");
        }
        if (Environment.GetEnvironmentVariable(RoverScriptVariable) is { Length: > 0 } roverScript)
        {
            RunRoverScript(renderer, stage, sun, camera, drive, roverScript, options, () => UpdateTvHud(0, camera));
            return;
        }
        if (Environment.GetEnvironmentVariable(RockScriptVariable) is { Length: > 0 } rockScript)
        {
            RunRockScript(renderer, stage, sun, camera, robots, flight, rockScript, options, () => UpdateTvHud(0, camera));
            return;
        }
        if(FictionalRobots.Enabled(Environment.GetEnvironmentVariable(FictionalRobots.CaptureVariable))||
            FictionalRobots.Enabled(Environment.GetEnvironmentVariable(FictionalRobotVideo.Variable)))
        {
            if(!options.Hidden||options.CaptureDirectory is not {} fictionFolder||robots?.CinemaAnchor is not {} roverAnchor||
                robots.IngenuityAnchor is not {} helicopterAnchor||tile?.IsNativeJezeroLandingTile!=true)
                throw new InvalidDataException("Fictional capture context or visible source actors unavailable.");
            if(FictionalRobots.Enabled(Environment.GetEnvironmentVariable(FictionalRobotVideo.Variable)))
                RunFictionalRobotVideo(renderer,stage,roverAnchor,helicopterAnchor,fictionFolder);
            else RunFictionalRobotCapture(renderer,stage,sun,roverAnchor,helicopterAnchor,fictionFolder);
            return;
        }
        if(compactSectorHud)renderer.SetCompactSectorHud();
        if(monoCapture&&mono is not null)
        {
            // Capture one explicit fixed tick, pose and camera before the free-running frame loop or reloader.
            var directory=options.CaptureDirectory!;
            if(Directory.EnumerateFileSystemEntries(directory).Any())throw new InvalidDataException("Monocycle capture directory must be empty.");
            var shot=mono.CaptureView(stage);var shotCamera=new WalkCamera(shot);var pose=mono.AtTick(MonocycleRoute.CaptureTick);
            renderer.SetWeatherSceneSecond(0);renderer.UpdateMonocycle(MonocycleRoute.CaptureTick/(double)MonocycleRoute.TicksPerSecond);
            var file=Path.Combine(directory,"monocycle-concept.png");var shadow=Geometry.SunView(sun,pose.Centre,12);
            bool written=false;
            for(int attempt=0;attempt<3&&!written;attempt++)written=renderer.DrawFrame(ViewProjection(shot,shotCamera,renderer.Size),DistantViewProjection(shot,shotCamera,renderer.Size),shadow,file);
            if(!written||!File.Exists(file))throw new InvalidOperationException("Monocycle fixed capture failed.");
            Console.WriteLine(FormattableString.Invariant($"MONOCYCLE CAPTURE tick {MonocycleRoute.CaptureTick} centre {pose.Centre}, camera {shot.Eye}, sun {sun.Azimuth}/{sun.Elevation}; {file}"));
            return;
        }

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
        if(locationReplay&&!locationReplayCompleted)throw new InvalidDataException("Location details did not reach the neighbor-ready capture seam.");
        if (telescopeReplay && !telescopeReplayCompleted) throw new InvalidDataException("It never reached the neighbor-ready capture seam.");
        bool OpenTelescope()
        {
            if(!telescopeEnabled||flight?.Active==true||drive?.Active==true||!camera.Grounded||!telescope.Open(camera.Eye,camera.Target,stage.FieldOfView,camera.Ground))return false;
            Console.WriteLine("JEZERO TELESCOPE | O/Escape close | right drag aim | wheel or +/- zoom 6x to 1000x."+(rangeEnabled?" | virtual range estimate at reticle":""));
            return true;
        }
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

        // The fixed walk at 60 steps a second, whatever the machine's speed, with a picture at each named place.
        void WalkSectorRoute(string directory)
        {
            var walker = new WalkCamera(stage);
            var walk = new SectorRoute(sector!, new(walker.Eye.X, -walker.Eye.Z));
            Capture("start");
            for (var frame = 1; !walk.Done; frame++)
            {
                if (frame > 60 * 120) throw new InvalidOperationException("The sector walk did not finish.");
                var place = walk.Step(walker, sector!, 1 / 60f);
                if (place is not null) Capture(place);
                else if (frame % 6 == 0) Capture($"film-{frame / 6:0000}");
            }

            void Capture(string name)
            {
                var shot = SectorShadow(stage, wideShadow, sector!, walker);
                if (!renderer.DrawFrame(ViewProjection(shot, walker, renderer.Size), DistantViewProjection(shot, walker, renderer.Size),
                    Geometry.SunView(sun, shot.ShadowCenter, shot.ShadowRadius), Path.Combine(directory, $"route-{name}.png")))
                    throw new InvalidOperationException($"Sector picture failed: {name}.");
                if (!name.StartsWith("film", StringComparison.Ordinal))
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"ROUTE {name}{Looking(walker)}; camera {walker.Eye}; {sector!.Counts}"));
            }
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
                var ring = ExploreRing.For(renderer.Size.Width,renderer.Size.Height);
                explore.Point(ring.LabelRadius * ExploreWheel.Spoke(choices.IndexOf(action),choices.Count),ring.Inner);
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

        void CaptureLocationDetails(string directory)
        {
            var (width,height)=renderer.Size;
            var sample=MarsHudSample.Create(width,height,tile!.GeographicAnchor,camera.Eye,camera.Direction,false,false)
                ?? throw new InvalidDataException("No visible anchored location badge.");
            renderer.SetMarsHud(sample);
            renderer.SetLocationDetails(null);
            var replay=new LocationPopover();
            Capture("location-closed");
            var badge=LocationPopover.Badge(LocationWorld.Mars,width);
            if(!replay.Click(LocationWorld.Mars,width,height,new Vector2(badge.X+badge.Width/2,badge.Y+badge.Height/2))||!replay.Open)
                throw new InvalidDataException("The location badge click did not open the panel.");
            renderer.SetLocationDetails(LocationDetailsSample.Create(LocationWorld.Mars,width,height,replay.Open,tile.GeographicAnchor,
                camera.Eye,camera.Direction,"view",robots?.CinemaAnchor,robots?.IngenuityAnchor));
            Capture("location-open");
            var mark=MarsReferenceMap.For(width,height).Point(MarsReferenceMap.Sites.Single(p=>p.Id==MarsSite.BrightAngel).Place)
                ?? throw new InvalidDataException("Reference station is outside the map.");
            if(!replay.Click(LocationWorld.Mars,width,height,mark)||replay.Selected!=MarsSite.BrightAngel)
                throw new InvalidDataException("Location map marker was not selected.");
            renderer.SetLocationDetails(LocationDetailsSample.Create(LocationWorld.Mars,width,height,replay.Open,tile.GeographicAnchor,
                camera.Eye,camera.Direction,"view",robots?.CinemaAnchor,robots?.IngenuityAnchor,replay.Selected));
            Capture("location-selected");
            if(!replay.Dismiss()||replay.Open)throw new InvalidDataException("The location panel did not dismiss.");
            renderer.SetLocationDetails(null);
            Capture("location-dismissed");
            Console.WriteLine("LOCATION DETAILS SMOKE completed: fixed camera, closed/open/selected/dismissed");

            void Capture(string name)
            {
                if(!renderer.DrawFrame(ViewProjection(stage,camera,renderer.Size),DistantViewProjection(stage,camera,renderer.Size),
                    Geometry.SunView(sun,stage.ShadowCenter,stage.ShadowRadius),Path.Combine(directory,name+".png")))
                    throw new InvalidDataException($"Location details capture failed: {name}.");
            }
        }
        void PollMailbox(double now)
        {
            if(mailbox is not {Disabled:false})return;
            bool canMove=sites?.Busy!=true&&!controls.IsInteracting&&!quit.Open&&!locationPopover.Open&&!explore.Open&&cinema is null&&
                !telescope.Active&&flight?.Active!=true&&drive?.Active!=true&&savedWalk is null;
            var world=sites?.Away==true?"UnregisteredScene":currentDestination?.ToString()??(tile?.GeographicAnchor is not null?"Mars":"UnregisteredScene");
            if(now>=nextMailboxPoll)
            {
                nextMailboxPoll=now+CheckInterval;
                var rover=currentDestination is null&&stage.Contact is null?drive?.Position??robots?.CinemaAnchor:null;
                if(mailbox.Poll(moonCamera??camera,canMove,world,reloader.Revision,rover,flight?.Position??robots?.IngenuityAnchor,remoteRobots,RobotRemoteAllowed(),canMove&&currentDestination is null&&camera.Grounded,currentDestination is null&&tile?.GeographicAnchor is not null&&stage.Contact is null,remoteScope,ScopeRemoteAllowed(),canMove&&currentDestination is null&&camera.Grounded,remoteWorld,canMove&&(moonCamera??camera).Grounded,new SceneCommandMailbox.SceneContext(sun.Azimuth,sun.Elevation,ClusteredRocks.FractalSeed,ClusteredRocks.GravelLayoutSeed),tile?.GeographicAnchor) is {} commandReceipt)
                    Console.WriteLine($"SCENE MAILBOX {commandReceipt.Id}: {commandReceipt.Status} ({commandReceipt.Reason})");
            }
            mailbox.AdvanceCinema(moonCamera??camera,(float)(now-lastFrame),canMove,world);
        }
        void RunFrames()
        {
            while (!window.ShouldClose && clock.Elapsed.TotalSeconds < options.Seconds)
            {
                Glfw.PollEvents();
                var now = clock.Elapsed.TotalSeconds;
                renderer.SetWeatherSceneSecond(now);
                renderer.UpdateMonocycle(now);
                renderer.SetExploreWheel(explore);
                if (quit.Expire(Seconds())) ShowTitle();
                if (sites?.Frame(now, (float)(now - lastFrame)) == true)
                {
                    // Answered at once and refused, or it would move something at Jezero when one is back.
                    PollMailbox(now);
                    lastFrame = now;
                    continue;
                }
                PollMailbox(now);
                if (destinationView is { } vista && moonCamera is { } station)
                {
                    renderer.SetMarsHud(null);
                    globeVisible = false;
                    UpdateLocationDetails(now);
                    renderer.SetCastEntryHud(false);
                    if (!explore.Open) controls.Update((float)(now-lastFrame));
                    trace?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"{now:F4},{station.Eye.X},{station.Eye.Y},{station.Eye.Z},{station.Direction.X},{station.Direction.Y},{station.Direction.Z},{currentDestination}"));
                    if(renderer.Ready())
                    {
                        UpdateTvHud(now,station);
                        var path=Arrived(station);
                        renderer.DrawFrame(ViewProjection(vista,station,renderer.Size),DistantViewProjection(vista,station,renderer.Size),
                            Geometry.SunView(DestinationSun,vista.ShadowCenter,vista.ShadowRadius),path);
                    }
                    else Thread.Sleep(50);
                    lastFrame=now;
                    continue;
                }
                var dt = (float)(now-lastFrame);
                if (sector is not null) stage = SectorShadow(stage, wideShadow, sector, camera);
                if (telescope.Active && flight?.Active == true) LeaveTelescope();

                bool droneMeshChanged = false;
                if (flight?.Active == true && droneControls is not null)
                {
                    savedWalk ??= new DroneFlight.View(camera.Eye,camera.Target);
                    var before = flight.Mode;
                    if(remoteRobots is not null)remoteRobots.UpdateDrone(dt,droneControls.Read(),RobotRemoteAllowed(),droneControls.IsInteracting);
                    else flight.Update(dt,droneControls.Read());
                    if (before != flight.Mode) Console.WriteLine($"DRONE {before} -> {flight.Mode}");
                    if (flight.Active)
                    {
                        var rig = flightCameraEase?.Sample(flight,dt) ?? flight.Camera(dt);
                        camera.SetView(rig.Eye,rig.Target);
                        var fov = float.DegreesToRadians(rig.FieldOfViewDegrees ?? (flight.Onboard?57:49));
                        if (stage.FieldOfView != fov) stage = stage with { FieldOfView=fov };
                        droneMeshChanged = renderer.FlightInstanced || now>=nextDroneUpload;
                    }
                }
                if (flight?.Active != true)
                {
                    flightCameraEase?.Reset();
                    if (savedWalk is { } restore)
                    {
                        camera.SetView(restore.Eye,restore.Target);
                        stage = stage with { FieldOfView=walkingFov };
                        savedWalk = null;
                        droneMeshChanged = true; // Keep the landed mesh in its new location.
                    }
                    else if (drive?.Active == true)
                    {
                        var before = (drive.Blocked, drive.Rock?.Rock.Id, drive.Rock?.Part);
                        if(remoteRobots is not null)remoteRobots.UpdateRover(dt,roverControls!.Read(),RobotRemoteAllowed(),roverControls.IsInteracting);
                        else drive.Update(dt, roverControls!.Read());
                        (renderer.RoverMotion, renderer.RoverArms, renderer.RoverNecks, renderer.RoverRolls) = (drive.Motion, drive.Arms, drive.Necks, drive.Rolls);
                        var rig = drive.Camera(dt);
                        camera.SetView(rig.Eye, rig.Target);
                        if (before != (drive.Blocked, drive.Rock?.Rock.Id, drive.Rock?.Part))
                        {
                            if (drive.Blocked != RoverBlock.None) Console.WriteLine($"ROVER stopped: {drive.Reason()} at {drive.Position}{(drive.Rock is { } hit ? $", touching at {hit.Place}" : "")}");
                            ShowTitle();
                        }
                    }
                    else if(telescope.Active)
                    {
                        var view=telescope.Update(dt);
                        camera.SetView(view.Eye,view.Target);
                        stage=stage with { FieldOfView=view.VerticalFov };
                    }
                    else if (cinema is { } mode && !explore.Open)
                    {
                        if ((drive?.Position ?? robots?.CinemaAnchor) is { } rover && camera.Ground is { } ground
                            && RoverCinema.View(mode, cinemaSeconds, rover, ground) is { } shot)
                        {
                            camera.SetView(shot.Eye, shot.Target);
                            cinemaSeconds += Math.Clamp(dt, 0, .10f);
                        }
                        else StopCinema();
                    }
                    else if (!explore.Open) controls.Update(dt);
                }
                var stoppedBy = flight?.Active == true ? flight.Reason() : drive?.Active == true || telescope.Active || cinema is not null ? "" : camera.Reason();
                if (stoppedBy != rockStop)
                {
                    rockStop = stoppedBy;
                    if (rockStop != "") Console.WriteLine($"{(flight?.Active == true ? "DRONE" : "WALK")} stopped: {rockStop}");
                    ShowTitle();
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
                if(fictionalRobots is {} fiction&&camera.Ground is {} fictionGround)
                {
                    fiction.Advance(dt);
                    // Sample every three fixed simulation ticks (~20 Hz maximum).
                    if(fiction.Tick/3!=fictionalUploadTick)
                    {
                        renderer.SetFictionalRobots(fiction.Sample(fictionGround,drive?.Position??robots?.CinemaAnchor,flight?.Position??robots?.IngenuityAnchor));
                        fictionalUploadTick=fiction.Tick/3;
                    }
                    renderer.UpdateFictionalRobotNotice();
                }
                if(compactSectorHud)renderer.SetCompactSectorHud();


                if (globeEnabled && RealText.Active is not null)
                {
                    bool visible = !telescope.Active && !explore.Open;
                    bool airborne = flight?.Active == true;
                    if (visible != globeVisible || globeSize != renderer.Size || now >= nextGlobeUpdate)
                    {
                        var position = airborne ? flight!.Position : camera.Eye;
                        var heading = airborne ? new Vector3(MathF.Sin(flight!.Yaw),0,-MathF.Cos(flight.Yaw)) : camera.Direction;
                        renderer.SetMarsHud(MarsHudSample.Create(renderer.Size.Width, renderer.Size.Height, tile?.GeographicAnchor, position, heading, airborne, !visible));
                        globeVisible=visible;
                        globeSize=renderer.Size;
                        nextGlobeUpdate=now+.2; // 5 Hz readout, immediate hide or resize.
                    }
                }
                UpdateLocationDetails(now);
                renderer.SetCastEntryHud(CastBadgeVisible());
                renderer.ShowTelescopeEyepiece(telescope.Active);
                if(bearingEnabled)
                    renderer.SetScopeBearingHud(telescope.Active&&currentDestination is null
                        ? ScopeBearingSample.Create(renderer.Size.Width,renderer.Size.Height,telescope.OpticalDirection)
                        : null);
                if(rangeEnabled)
                {
                    var visible=telescope.Active&&currentDestination is null;
                    if(visible&&(now>=nextRangeUpdate||!rangeVisible||rangeSize!=renderer.Size))
                    {
                        Func<float,float,float?>? near=sector is null&&rangeNear is {} local?local.DrawnHeight:camera.Ground;
                        Func<float,float,float?>? distant=rangeDistant is {} far?(e,n)=>far.OpticalRangeHeight(e,n,SelectDistantStride()):null;
                        var read=TelescopeRangefinder.Observe(camera.Eye,telescope.OpticalDirection,near,distant,rangeRover,renderer.RoverMotion,ingenuity:rangeHeli);
                        renderer.SetScopeRangeHud(ScopeRangeSample.Create(renderer.Size.Width,renderer.Size.Height,read,(int)(now*5)%5==0));
                        rangeSize=renderer.Size;nextRangeUpdate=now+.2;
                    }
                    else if(!visible&&rangeVisible)renderer.SetScopeRangeHud(null);
                    rangeVisible=visible;
                }
                if (robotAssets is not null && Environment.GetEnvironmentVariable("PLANETARY_ROBOT_HUD") != "0")
                    renderer.SetRobotHud(robotAssets,telescope.Active?"scope":flight is null?"exhibit":RobotHud.FlightState(flight));
                UpdateTvHud(now,camera);

                if (droneMeshChanged && robots is not null && flight is not null)
                {
                    if(renderer.FlightInstanced)
                    {
                        renderer.SetFlightPose(flight);
                        if(rangeEnabled&&!flight.Active&&rangeFlightParts is { } parts)
                            rangeHeli=TelescopeRangefinder.FromFlightParts(parts,FlightPresentation.From(flight));
                    }
                    else
                    {
                        var currentHeli=robots.DroneMesh(flight);
                        renderer.SetPilotHelicopter(currentHeli);
                        if(rangeEnabled&&!flight.Active&&currentHeli.Length>0)rangeHeli=new(currentHeli);
                        nextDroneUpload = now+1.0/24.0; // Legacy capture path, deliberately retained for A/B.
                    }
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
                        stage = sector is null ? joined.Extend(stage) : sector.Extend(joined.Extend(stage,allowCloseRockDetail:false), stage, joined.DrawnHeight);
                        camera.Ground = stage.Ground;
                        if (stage.Ground is { } walked) camera.Rocks=camera.Rocks?.Over(walked);
                        if (flight is not null && stage.Ground is { } terrain)
                        {
                            flight.Ground=terrain;
                            flight.Rocks=flight.Rocks?.Over(terrain);
                        }
                        if (drive is not null && stage.Ground is { } driven)
                        {
                            drive.Ground=driven;
                            drive.Rocks=drive.Rocks?.Over(driven); // the neighbor's own mesh is ground only
                        }
                        neighborShown = true;
                        if(rangeEnabled)rangeNear=joined;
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
                        if(locationReplay)
                        {
                            CaptureLocationDetails(options.CaptureDirectory!);
                            locationReplayCompleted=true;
                            return;
                        }
                        if (telescopeReplay)
                        {
                            RunTelescopeReplay(renderer, stage, sun, marker, tile!.GroundVertices, robots!, options.CaptureDirectory!, rangeEnabled, rangeNear, rangeDistant, rangeRover,rangeHeli,bearingEnabled);
                            telescopeReplayCompleted = true;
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
                        renderer.RockToneGain = (float)reloader.ActiveScene!.RockToneGain;
                        if (marker != previousMarker)
                        {
                            ShowMesh();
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

                if (renderer.SiteTuner?.Update(clock.Elapsed.TotalSeconds) is { } tuned)
                {
                    news = news is null ? tuned : $"{news}; {tuned}";
                    if (options.CaptureDirectory is not null) capturePath ??= Path.Combine(options.CaptureDirectory, $"{++captures:00}-site.png");
                }

                var drawn = renderer.DrawFrame(ViewProjection(stage, camera, renderer.Size,telescope.Active?telescope.OpticalDirection:null), DistantViewProjection(stage, camera, renderer.Size,telescope.Active?telescope.OpticalDirection:null), Geometry.SunView(sun, stage.ShadowCenter, stage.ShadowRadius), capturePath);
                if (news is not null)
                {
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"RELOAD {news}; showing sun azimuth {sun.Azimuth}, elevation {sun.Elevation}{(reloader.ActiveScene is { Schema: 2 } recipeScene ? $", rock tone gain {recipeScene.RockToneGain}" : "")}{Looking(camera)}; camera {camera.Eye}; capture {(drawn ? capturePath ?? "off" : "missed")}"));
                }

                if (sites?.Touring == true && drawn && options.CaptureDirectory is { } tour)
                {
                    bool Jezero(string path) => renderer.DrawFrame(ViewProjection(stage, camera, renderer.Size), DistantViewProjection(stage, camera, renderer.Size), Geometry.SunView(sun, stage.ShadowCenter, stage.ShadowRadius), path);
                    if (sites.Tour == "1") SiteTour.Run(sites, renderer, tour, Jezero);
                    else if (sites.Tour.Split(':') is ["circuit", var fps, var from, var to, var each]) sites.FilmCircuit(tour, double.Parse(fps, CultureInfo.InvariantCulture), (int.Parse(from, CultureInfo.InvariantCulture), int.Parse(to, CultureInfo.InvariantCulture), int.Parse(each, CultureInfo.InvariantCulture)), Jezero);
                    else SiteTour.Refusals(sites, renderer, tour, Jezero, sites.Tour.Split(':', 2) is [_, var some] ? some.Split(',') : []);
                    return;
                }

                if (options.SectorRoute && news is not null && drawn && !routeWalked)
                {
                    routeWalked = true;
                    WalkSectorRoute(options.CaptureDirectory!);
                }

                if (options.CouponArc && news is not null && drawn)
                {
                    // One pass across the coupon with the first frame's sun, saved as numbered pictures for a short film.
                    for (var frame = 0; frame < Sol3Coupon.ArcFrames; frame++)
                    {
                        var (eye, target) = Sol3Coupon.Arc(frame);
                        var shot = new WalkCamera(stage with { Eye = eye, Target = target });
                        if (!renderer.DrawFrame(ViewProjection(stage, shot, renderer.Size), DistantViewProjection(stage, shot, renderer.Size),
                            Geometry.SunView(sun, stage.ShadowCenter, stage.ShadowRadius), Path.Combine(options.CaptureDirectory!, $"arc-{frame:000}.png")))
                        {
                            throw new InvalidOperationException($"Arc picture {frame} failed.");
                        }
                    }

                    Console.WriteLine($"COUPON ARC {Sol3Coupon.ArcFrames} pictures");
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
    private static TerrainTile? ShowDistant(VulkanRenderer renderer, Options options)
    {
        TerrainTile? rangeTile=null;
        var label = new List<Vertex>();
        if (options.DistantPath is not null)
        {
            try
            {
                var started = Stopwatch.StartNew();
                var distantTile=TerrainTile.Load(options.DistantPath);
                var vertices = distantTile.BuildDistantMesh(SelectDistantStride());
                renderer.SetDistant(renderer.Upload(vertices));
                if(TelescopeRangefinder.Enabled(Environment.GetEnvironmentVariable(TelescopeRangefinder.Variable)))rangeTile=distantTile;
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
        return rangeTile;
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

    /// <summary>The fixed close-ups of <see cref="TelescopeReplay"/>, drawn as the live telescope draws them, with the poses in poses.csv.</summary>
    private static void RunTelescopeReplay(VulkanRenderer renderer, Stage stage, LightingSettings sun, LandingMarker marker, int groundVertices, RobotPilot robots, string directory, bool rangeEnabled, TerrainTile? rangeNear, TerrainTile? rangeDistant,
        TelescopeRangefinder.VirtualMeshSurface? rangeRover,TelescopeRangefinder.VirtualMeshSurface? rangeHeli,bool bearingEnabled)
    {
        var preset = Environment.GetEnvironmentVariable(TelescopeReplay.Variable);
        var includeSolar = preset == TelescopeReplay.RobotsPreset;
        var anchor = includeSolar ? robots.IngenuityAnchor ?? throw new InvalidDataException("Ingenuity is hidden.") : (System.Numerics.Vector3?)null;
        var roverAnchor=robots.CinemaAnchor??throw new InvalidDataException("The rover is hidden.");
        var shots = preset switch
        {
            TelescopeReplay.FoilPreset=>TelescopeReplay.FoilShots(stage.Ground!,roverAnchor),
            TelescopeReplay.MetalPreset=>TelescopeReplay.MetalShots(stage.Ground!,roverAnchor),
            _=>TelescopeReplay.Shots(stage.Ground!,roverAnchor,anchor)
        };
        var hits = TelescopeReplay.Verify(shots, stage.BuildMesh(marker).Vertices.AsSpan(), groundVertices, robots.RoverMesh(), includeSolar ? robots.HelicopterMesh() : [],
            includeSolar ? robots.MaterialHelicopterMesh(Environment.GetEnvironmentVariable("PLANETARY_ROBOT_ASSETS")!) : []);
        renderer.ShowTelescopeEyepiece(true);
        using var poses = new StreamWriter(Path.Combine(directory, "poses.csv"));
        poses.WriteLine("name,power,fovRadians,eyeX,eyeY,eyeZ,lookX,lookY,lookZ,surface,surfaceMetres,fieldHeightMetres,width,height");
        // For range-enabled replay only, use the same loaded near/distant/rover sources as live.
        // No range flag => no queries, no extra CSV, no new HUD or additional captures.
        Func<float,float,float?>? near=rangeEnabled?(rangeNear is {} local?local.DrawnHeight:stage.Ground):null;
        Func<float,float,float?>? distant=rangeEnabled&&rangeDistant is {} far?(e,n)=>far.OpticalRangeHeight(e,n,SelectDistantStride()):null;
        using var ranges=rangeEnabled?new StreamWriter(Path.Combine(directory,"ranges.csv")):null;
        ranges?.WriteLine("name,kind,metres,knownThrough,text,detail,pulse");
        void SetRange(TelescopeReplay.Shot shot)
        {
            var (reading,sample)=TelescopeReplay.ObserveRange(shot,renderer.Size.Width,renderer.Size.Height,
                near,distant,rangeRover,renderer.RoverMotion,ingenuity:rangeHeli);
            if(shot.Expected==TelescopeReplay.Surface.Sky&&reading.Hit)throw new InvalidDataException("Sky range control returned a distance.");
            renderer.SetScopeRangeHud(sample);
            string metres=reading.Hit?reading.Metres.ToString("R",CultureInfo.InvariantCulture):"";
            ranges!.WriteLine(FormattableString.Invariant($"{shot.Name},{reading.Kind},{metres},{reading.KnownThrough:R},{sample.Text},{sample.Detail},{sample.Pulse}"));
            Console.WriteLine(FormattableString.Invariant($"TELESCOPE RANGE {shot.Name} {reading.Kind}; metres={metres}; {sample.Text}; {sample.Detail}"));
        }
        using var bearings=bearingEnabled?new StreamWriter(Path.Combine(directory,"bearings.csv")):null;
        bearings?.WriteLine("name,heading,azimuthDeg,elevationDeg");
        void SetBearing(TelescopeReplay.Shot shot)
        {
            var sample=ScopeBearingSample.Create(renderer.Size.Width,renderer.Size.Height,shot.Direction);
            renderer.SetScopeBearingHud(sample);
            string az=sample.AzimuthTenths is { } a?(a/10d).ToString("F1",CultureInfo.InvariantCulture):"";
            string el=sample.ElevationTenths is { } e?(e/10d).ToString("F1",CultureInfo.InvariantCulture):"";
            bearings!.WriteLine($"{shot.Name},{sample.Heading},{az},{el}");
        }
        foreach (var (shot, hit) in shots.Zip(hits))
        {
            if(rangeEnabled)SetRange(shot);
            if(bearingEnabled)SetBearing(shot);
            var view = stage with { Eye = shot.Eye, Target = shot.Eye + shot.Direction, FieldOfView = shot.FieldOfView };
            var camera = new WalkCamera(view);
            if (!renderer.DrawFrame(ViewProjection(view, camera, renderer.Size, shot.Direction), DistantViewProjection(view, camera, renderer.Size, shot.Direction),
                Geometry.SunView(sun, stage.ShadowCenter, stage.ShadowRadius), Path.Combine(directory, $"telescope-{shot.Name}.png")))
                throw new InvalidDataException($"{shot.Name} was not drawn.");
            poses.WriteLine(FormattableString.Invariant(
                $"{shot.Name},{shot.Power:R},{shot.FieldOfView:R},{shot.Eye.X:R},{shot.Eye.Y:R},{shot.Eye.Z:R},{shot.Direction.X:R},{shot.Direction.Y:R},{shot.Direction.Z:R},{hit.Surface},{hit.Distance:R},{2 * hit.Distance * MathF.Tan(shot.FieldOfView / 2):R},{renderer.Size.Width},{renderer.Size.Height}"));
        }

        if(rangeEnabled)
        {
            var sky=TelescopeReplay.SkyRangeShot(shots[0],stage.Ground!);
            SetRange(sky);
            if(bearingEnabled)SetBearing(sky);
            var view=stage with {Eye=sky.Eye,Target=sky.Eye+sky.Direction,FieldOfView=sky.FieldOfView};
            var camera=new WalkCamera(view);
            if(!renderer.DrawFrame(ViewProjection(view,camera,renderer.Size,sky.Direction),DistantViewProjection(view,camera,renderer.Size,sky.Direction),
                Geometry.SunView(sun,stage.ShadowCenter,stage.ShadowRadius),Path.Combine(directory,$"telescope-{sky.Name}.png")))
                throw new InvalidDataException("Sky range negative control not drawn.");
            renderer.SetScopeRangeHud(null);
        }
        if(bearingEnabled)renderer.SetScopeBearingHud(null);
        Console.WriteLine($"TELESCOPE REPLAY {preset} completed: {shots.Count+(rangeEnabled?1:0)} pictures");
    }


    private static void RunFictionalRobotCapture(VulkanRenderer renderer,Stage stage,LightingSettings sun,Vector3 rover,Vector3 helicopter,string folder)
    {
        // No wall-time locomotion, no input/mailbox, no terrain reload, no competition with smoke tests.
        var breed=FictionalRobots.ReadBreed(Environment.GetEnvironmentVariable(FictionalRobots.BreedVariable));
        var gait=FictionalRobots.ReadGait(Environment.GetEnvironmentVariable(FictionalRobots.GaitVariable));
        var snakeGait=FictionalRobots.ReadSnakeGait(Environment.GetEnvironmentVariable(FictionalRobots.SnakeGaitVariable));
        var shots=FictionalRobotCapture.Plan(stage,rover,helicopter,breed,gait,snakeGait);
        var receipts=new List<object>();
        foreach(var shot in shots)
        {
            Glfw.PollEvents();
            if(!renderer.Ready())throw new InvalidDataException("Fictional capture surface not ready.");
            renderer.SetWeatherSceneSecond(shot.Tick/(double)FictionalRobots.Hertz);
            renderer.SetFictionalRobots(shot.Pose);
            renderer.UpdateFictionalRobotNotice();
            if(!renderer.FictionalRobotNoticeReady)throw new InvalidDataException("Fictional capture label unavailable.");
            var camera=new WalkCamera(shot.View);
            var path=Path.Combine(folder,shot.Name);
            var shotSun=shot.LightOverride??sun;
            var shadow=FictionalRobotCapture.ShadowPlan(shot,shotSun);
            if(!renderer.DrawFrame(ViewProjection(shot.View,camera,renderer.Size),DistantViewProjection(shot.View,camera,renderer.Size),
                Geometry.SunView(shotSun,shadow.Center,shadow.Radius),path)||!File.Exists(path))
                throw new InvalidDataException($"Fictional frame {shot.Name} was not captured.");
            var hash=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));
            receipts.Add(new {file=shot.Name,simulation_tick=shot.Tick,vertices=shot.Pose.Vertices.Length,sha256=hash,
                eye=new[]{camera.Eye.X,camera.Eye.Y,camera.Eye.Z},target=new[]{camera.Target.X,camera.Target.Y,camera.Target.Z},
                shadow_center=new[]{shadow.Center.X,shadow.Center.Y,shadow.Center.Z},shadow_radius=shadow.Radius,sun_azimuth=shotSun.Azimuth,sun_elevation=shotSun.Elevation,illustrative_light_override=shot.LightOverride is not null,dog_breed=FictionalRobots.BreedName(breed),dog_gait=FictionalRobots.GaitName(gait),dog_speed_mps=FictionalRobots.GaitDimensions(gait).Speed,snake_style=FictionalRobots.SnakeStyleName(FictionalRobots.ReadSnakeStyle(Environment.GetEnvironmentVariable(FictionalRobots.SnakeStyleVariable))),snake_gait=FictionalRobots.SnakeGaitName(snakeGait),snake_speed_mps=FictionalRobots.SnakeDimensions(snakeGait).Speed,snake_links=FictionalRobots.SnakeDimensions(snakeGait).Links,run_aerial_gravity_mps2=gait is FictionalRobots.Gait.Run or FictionalRobots.Gait.Gallop?(float?)FictionalRobots.MarsGravityMps2:null,provenance=FictionalRobots.BreedNotice(breed)});
            Console.WriteLine($"FICTIONAL CAPTURE {shot.Name} tick={shot.Tick} sha256={hash}");
        }
        File.WriteAllText(Path.Combine(folder,"fictional-receipt.json"),System.Text.Json.JsonSerializer.Serialize(receipts,
            new System.Text.Json.JsonSerializerOptions{WriteIndented=true}));
    }

    private static void RunFictionalRobotVideo(VulkanRenderer renderer,Stage stage,Vector3 rover,Vector3 helicopter,string folder)
    {
        var sun=FictionalRobotVideo.Sun;
        var breed=FictionalRobots.ReadBreed(Environment.GetEnvironmentVariable(FictionalRobots.BreedVariable));
        var gait=FictionalRobots.ReadGait(Environment.GetEnvironmentVariable(FictionalRobots.GaitVariable));
        var snakeGait=FictionalRobots.ReadSnakeGait(Environment.GetEnvironmentVariable(FictionalRobots.SnakeGaitVariable));
        var clips=new List<object>(2);
        long totalBytes=0;
        var subjects=FictionalRobotVideo.Subjects(Environment.GetEnvironmentVariable(FictionalRobotVideo.SubjectVariable));
        var envelopes=subjects.ToDictionary(a=>a,a=>FictionalRobotVideo.ShadowEnvelope(stage,rover,helicopter,a,breed,gait,snakeGait));
        foreach(var actor in subjects)
        {
            // Fixed light and shadow footprint for the entire clip; preflight
            // exact poses before writing the first picture.
            var shadow=envelopes[actor];
            var label=FictionalRobotVideo.Folder(actor);
            var directory=Path.Combine(folder,label);
            Directory.CreateDirectory(directory);
            var frames=new List<object>(FictionalRobotVideo.Frames);
            var lightView=Geometry.SunView(sun,shadow.Center,shadow.Radius);
            foreach(var shot in FictionalRobotVideo.Sequence(stage,rover,helicopter,actor,breed,gait,snakeGait))
            {
                Glfw.PollEvents();
                if(!renderer.Ready()||renderer.Size!=(FictionalRobotVideo.Width,FictionalRobotVideo.Height))
                    throw new InvalidDataException("Locomotion video requires a ready 1280x720 render surface.");
                renderer.SetWeatherSceneSecond(shot.Tick/(double)FictionalRobots.Hertz);
                renderer.SetFictionalRobots(shot.Pose);
                renderer.UpdateFictionalRobotNotice();
                if(!renderer.FictionalRobotNoticeReady)throw new InvalidDataException("Locomotion video notice unavailable.");
                var camera=new WalkCamera(shot.View);
                var path=Path.Combine(directory,shot.Name);
                if(!renderer.DrawFrame(ViewProjection(shot.View,camera,renderer.Size),
                    DistantViewProjection(shot.View,camera,renderer.Size),lightView,path)||!File.Exists(path))
                    throw new InvalidDataException($"Locomotion frame {label}/{shot.Name} not captured.");
                using var stream=File.OpenRead(path);
                if(stream.Length>FictionalRobotVideo.MaxFrameBytes||(totalBytes+=stream.Length)>FictionalRobotVideo.MaxBytes)
                    throw new InvalidDataException("Locomotion video disk budget exceeded.");
                var header=new byte[24];stream.ReadExactly(header);
                if(!header.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})||
                    System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(16,4))!=FictionalRobotVideo.Width||
                    System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(20,4))!=FictionalRobotVideo.Height)
                    throw new InvalidDataException("Locomotion frame PNG header or dimensions invalid.");
                stream.Position=0;
                var hash=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(stream));
                static float[] V(Vector3 v)=>[v.X,v.Y,v.Z];
                object pose=actor==FictionalRobotVideo.Subject.Dog
                    ?new {body=V(shot.Pose.Dog!.Body),forward=V(shot.Pose.Dog.Front),pitch=shot.Pose.Dog.Pitch,tail_yaw=shot.Pose.Dog.TailYaw,tail_pitch=shot.Pose.Dog.TailPitch,spine_stretch=shot.Pose.Dog.Stretch,
                        legs=shot.Pose.Dog.Legs.Select(l=>new {hip=V(l.Hip),knee=V(l.Knee),foot=V(l.Foot),stance=l.Stance}).ToArray()}
                    :new {nodes=shot.Pose.Snake!.Nodes.Select(V).ToArray()};
                frames.Add(new {file=shot.Name,tick=shot.Tick,sha256=hash,bytes=stream.Length,pose,eye=V(camera.Eye),target=V(camera.Target)});
                if((shot.Index+1)%30==0)Console.WriteLine($"FICTIONAL VIDEO {label}: {shot.Index+1}/{FictionalRobotVideo.Frames}");
            }
            if(frames.Count!=FictionalRobotVideo.Frames)throw new InvalidDataException("Locomotion video frame count mismatch.");
            clips.Add(new {subject=label,folder=label,shadow_radius=shadow.Radius,shadow_center=new[]{shadow.Center.X,shadow.Center.Y,shadow.Center.Z},frames});
        }
        var result=new {mode="fictional kinematic locomotion",fps=FictionalRobotVideo.Fps,ticks_per_frame=FictionalRobotVideo.TicksPerFrame,
            width=FictionalRobotVideo.Width,height=FictionalRobotVideo.Height,seconds_per_clip=FictionalRobotVideo.Seconds,
            sun_azimuth=sun.Azimuth,sun_elevation=sun.Elevation,illustrative_light_override=true,frames_per_clip=FictionalRobotVideo.Frames,
            clip_count=subjects.Length,selected_subjects=subjects.Select(FictionalRobotVideo.Folder).ToArray(),total_bytes=totalBytes,dog_breed=FictionalRobots.BreedName(breed),dog_gait=FictionalRobots.GaitName(gait),dog_speed_mps=FictionalRobots.GaitDimensions(gait).Speed,snake_style=FictionalRobots.SnakeStyleName(FictionalRobots.ReadSnakeStyle(Environment.GetEnvironmentVariable(FictionalRobots.SnakeStyleVariable))),snake_gait=FictionalRobots.SnakeGaitName(snakeGait),snake_speed_mps=FictionalRobots.SnakeDimensions(snakeGait).Speed,snake_links=FictionalRobots.SnakeDimensions(snakeGait).Links,run_aerial_gravity_mps2=gait is FictionalRobots.Gait.Run or FictionalRobots.Gait.Gallop?(float?)FictionalRobots.MarsGravityMps2:null,provenance=FictionalRobots.BreedNotice(breed),clips};
        File.WriteAllText(Path.Combine(folder,"fictional-video-receipt.json"),System.Text.Json.JsonSerializer.Serialize(result,
            new System.Text.Json.JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine($"FICTIONAL VIDEO completed: {subjects.Length} x {FictionalRobotVideo.Frames} frames at {FictionalRobotVideo.Fps} fps; no interpolation or audio.");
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
            if (renderer.FlightInstanced) renderer.SetFlightPose(flight);
            else renderer.SetPilotHelicopter(robots.DroneMesh(flight));
            if (Environment.GetEnvironmentVariable("PLANETARY_ROBOT_ASSETS") is { } assets
                && Environment.GetEnvironmentVariable("PLANETARY_ROBOT_HUD") != "0")
                renderer.SetRobotHud(assets,RobotHud.FlightState(flight,onboard));
            var shot=stage with { Eye=view.Eye,Target=view.Target,FieldOfView=float.DegreesToRadians(view.FieldOfViewDegrees ?? (onboard?57:49)) };
            var pose=new WalkCamera(shot);
            return renderer.DrawFrame(ViewProjection(shot,pose,renderer.Size),DistantViewProjection(shot,pose,renderer.Size),
                Geometry.SunView(sun,stage.ShadowCenter,stage.ShadowRadius),path);
        }

    /// <summary>The ordinary shadow area far from the sector, and a small one around it close by. Unchanged beyond 2.5 m.</summary>
    private static Stage SectorShadow(Stage stage, (Vector3 Center, float Radius) wide, MeasuredSector sector, WalkCamera camera)
    {
        var away = sector.Away(new(camera.Eye.X, -camera.Eye.Z));
        var middle = Geometry.World(sector.Middle.X, sector.Middle.Y, sector.Ground(sector.Middle.X, sector.Middle.Y) ?? wide.Center.Y);
        return stage with { ShadowCenter = Vector3.Lerp(middle, wide.Center, away), ShadowRadius = float.Lerp(1.5f, wide.Radius, away) };
    }

    private static void CheckHdrShaders()
    {
        _=ShaderSources.Compile(Path.Combine(ShaderSources.Folder,"hdr-composite.vert"),Brutal.ShaderCApi.ShaderKind.VertexShader);
        _=ShaderSources.Compile(Path.Combine(ShaderSources.Folder,"hdr-composite.frag"),Brutal.ShaderCApi.ShaderKind.FragmentShader);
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
                case "--ridge-check":
                    options = options with { RidgeCheck = true };
                    break;
                case "--hidden":
                    options = options with { Hidden = true };
                    break;
                case "--seconds" when i + 1 < args.Length && double.TryParse(args[i + 1], CultureInfo.InvariantCulture, out var seconds) && seconds > 0:
                    options = options with { Seconds = seconds };
                    i++;
                    break;
                case "--ridge" when options.RidgePath is null && i + 1 < args.Length && !args[i + 1].StartsWith('-'):
                    options = options with { RidgePath = Path.GetFullPath(args[++i]) };
                    break;
                case "--ridge-context" when options.RidgeContextPath is null && i + 1 < args.Length && !args[i + 1].StartsWith('-'):
                    options = options with { RidgeContextPath = Path.GetFullPath(args[++i]) };
                    break;
                case "--ridge-rocks" when options.RidgeRockSeed is null && i + 1 < args.Length
                    && int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var seed):
                    options = options with { RidgeRockSeed = seed };
                    i++;
                    break;
                case "--native-coupon" when options.NativeCouponPath is null && i+1<args.Length && !args[i+1].StartsWith('-'):
                    options=options with {NativeCouponPath=Path.GetFullPath(args[++i])};break;
                case "--coupon" when options.CouponPath is null && i + 1 < args.Length && !args[i + 1].StartsWith('-'):
                    options = options with { CouponPath = Path.GetFullPath(args[++i]) };
                    break;
                case "--sector" when options.SectorPath is null && i + 2 < args.Length && !args[i + 1].StartsWith('-') && !args[i + 2].StartsWith('-'):
                    options = options with { SectorPath = Path.GetFullPath(args[++i]), SectorPoints = Path.GetFullPath(args[++i]) };
                    break;
                case "--sector-provenance":
                    options = options with { SectorPaint = CouponPaint.Provenance };
                    break;
                case "--sector-beauty":
                    options = options with { SectorBeauty = true };
                    break;
                case "--sector-margin":
                    options = options with { SectorMargin = true };
                    break;
                case "--sector-route":
                    options = options with { SectorRoute = true };
                    break;
                case "--coupon-lod" when i + 1 < args.Length && args[i + 1] is "1" or "2" or "4":
                    options = options with { CouponStep = args[++i][0] - '0' };
                    break;
                case "--coupon-view" when i + 1 < args.Length && args[i + 1] is "rover" or "close" or "side":
                    options = options with { CouponView = args[++i] };
                    break;
                case "--coupon-stereo" when options.CouponStereo is null && i + 1 < args.Length && !args[i + 1].StartsWith('-'):
                    options = options with { CouponStereo = Path.GetFullPath(args[++i]) };
                    break;
                case "--coupon-walk":
                    options = options with { CouponWalk = true };
                    break;
                case "--coupon-arc":
                    options = options with { CouponArc = true };
                    break;
                // One at a time: a second one is refused below as an unknown argument.
                case "--coupon-provenance" or "--coupon-mask" or "--coupon-material" when options.CouponPaint == CouponPaint.Plain:
                    options = options with { CouponPaint = args[i] switch { "--coupon-mask" => CouponPaint.Mask, "--coupon-material" => CouponPaint.Material, _ => CouponPaint.Provenance } };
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
                case "--observed-zone-provenance":
                    options = options with { ObservedZoneProvenance = true };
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

        if (options.ObservedZonePath is null && (options.ObservedZoneProvenance || options.ObservedZoneCheck)) return false;
        if (options.ObservedZonePath is not null && (options.TerrainPath is not null || options.NeighborPath is not null ||
            options.DistantPath is not null || options.ViewPath is not null || options.RidgePath is not null || options.NativeCouponPath is not null || options.CouponPath is not null || options.SectorPath is not null ||
            options.ObservedZoneCheck && (options.CaptureDirectory is not null || options.ObservedZoneProvenance))) return false;
        if(options.NativeCouponPath is not null && (!options.Hidden || options.CaptureDirectory is null || options.TerrainPath is not null || options.CouponPath is not null || options.RidgePath is not null || options.SectorPath is not null || options.ViewPath is not null || options.NeighborPath is not null || options.DistantPath is not null))return false;
        if ((options.RidgeCheck || options.RidgeContextPath is not null || options.RidgeRockSeed is not null) && options.RidgePath is null) return false;
        if (options.CouponPath is null && (options.CouponStep != 1 || options.CouponView != "rover" || options.CouponPaint != CouponPaint.Plain || options.CouponStereo is not null || options.CouponArc || options.CouponWalk)) return false;
        // Walking is on the stereo surface only, from its own start: the fixed views and the film do not apply.
        if (options.CouponWalk && (options.CouponStereo is null || options.CouponArc || options.CouponView != "rover")) return false;
        if (options.CouponStereo is not null && options.CouponStep != 1) return false; // no coarser stereo levels
        if (options.SectorPath is not null && (options.TerrainPath is null || options.CouponPath is not null || options.RidgePath is not null || options.ViewPath is not null)) return false;
        if (options.SectorPath is null && (options.SectorRoute || options.SectorBeauty || options.SectorPaint != CouponPaint.Material)) return false;
        if (options.SectorMargin && !options.SectorBeauty) return false;
        if (options.SectorRoute && (!options.Hidden || options.CaptureDirectory is null)) return false;
        if (options.RidgePath is not null)
            return options.TerrainPath is null && options.NeighborPath is null && options.DistantPath is null && options.ViewPath is null;
        return options.NeighborPath is null || options.TerrainPath is not null;
    }

    private sealed record Options(
        string ScenePath, string? TerrainPath, string? NeighborPath, bool Shadows, double Seconds, string? CaptureDirectory, string? TracePath, bool Hidden, string? DistantPath = null, string? ViewPath = null, string? RidgePath = null, bool RidgeCheck = false, string? RidgeContextPath = null, int? RidgeRockSeed = null,
        string? CouponPath = null, int CouponStep = 1, string CouponView = "rover", CouponPaint CouponPaint = CouponPaint.Plain, string? CouponStereo = null, bool CouponArc = false, bool CouponWalk = false,
        string? SectorPath = null, string? SectorPoints = null, CouponPaint SectorPaint = CouponPaint.Material, bool SectorRoute = false, bool SectorBeauty = false, bool SectorMargin = false, string? NativeCouponPath = null, string? ObservedZonePath = null, bool ObservedZoneProvenance = false, bool ObservedZoneCheck = false);

    /// <summary>Both tiles joined and the new one's mesh, or the problem that keeps it out.</summary>
    private sealed record Neighbor(TerrainTile? Joined, VulkanRenderer.GpuMesh? Mesh, string? Problem);
}
