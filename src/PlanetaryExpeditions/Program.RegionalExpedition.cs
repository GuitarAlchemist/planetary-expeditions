using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Brutal.GlfwApi;
using Brutal.Numerics;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

internal static partial class Program
{
    private static int RunRegionalExpeditionCommand(string[] args)
    {
        if(args.Length<2){Console.Error.WriteLine(Usage);return 2;}
        bool checkOnly=args[0]=="--regional-expedition-check";string? capture=null,backdrop=null,soil=null,scout=null;int hold=0;bool hdr=false;
        for(int i=2;i<args.Length;i+=2)
        {
            if(i+1==args.Length||args[i+1].StartsWith("--",StringComparison.Ordinal)){Console.Error.WriteLine(Usage);return 2;}
            if(args[i]=="--capture-dir"&&!checkOnly&&capture is null)capture=args[i+1];
            else if(args[i]=="--regional-backdrop"&&backdrop is null)backdrop=args[i+1];
            else if(args[i]=="--regional-soil"&&soil is null)soil=args[i+1];
            else if(args[i]=="--regional-scout"&&scout is null)scout=args[i+1];
            else if(args[i]=="--regional-hdr"&&!hdr&&args[i+1]=="1")hdr=true;
            else if(args[i]=="--regional-hold-seconds"&&!checkOnly&&hold==0&&int.TryParse(args[i+1],CultureInfo.InvariantCulture,out int seconds)&&seconds is >=1 and <=120)hold=seconds;
            else{Console.Error.WriteLine(Usage);return 2;}
        }
        return RunRegionalExpedition(args[1],checkOnly,capture,backdrop,soil,hold,scout,hdr);
    }
    /// <summary>A separate manual startup, never an action inside a running Jezero
    /// scene. No mailbox, cast, robots, telescope, distant visual-only collision,
    /// inherited PLANETARY configuration or automatic restart.</summary>
    private static int RunRegionalExpedition(string bundle,bool checkOnly,string? captureDirectory=null,string? backdropPath=null,string? soilPath=null,int holdSeconds=0,string? scoutPath=null,bool hdr=false)
    {
        RegionalExpeditionStage regional;Vertex[]? backdrop=null;string backdropDescription="OFF";RegionalScoutCamera? scoutCamera=null;Vertex[][]? scoutParts=null;
        try
        {
            regional=RegionalExpeditionStage.Load(bundle);
            if(soilPath is not null)ValidateRegionalSoil(soilPath);
            if(scoutPath is not null){scoutParts=RegionalScoutAsset.Load(scoutPath);scoutCamera=new RegionalScoutCamera(regional);scoutCamera.Validate();Console.WriteLine($"REGIONAL SCOUT CPU: {scoutParts.Sum(p=>p.Length)/3} baked NASA mesh triangles; illustrative virtual scout, not an Ingenuity flight.");}
            if(backdropPath is not null){backdrop=RegionalBackdrop.Load(backdropPath,out var provenance);backdropDescription="visual-only";Console.WriteLine($"REGIONAL backdrop CPU: {backdrop.Length/3} triangles | {provenance} | projected far pass; no collision");}
            if(scoutCamera is not null)RegionalFramingWitness.Validate(regional,scoutCamera,scoutParts!,backdrop);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,$"REGIONAL Sol 434 | CPU preflight | {regional.VertexCount/3} triangles | {regional.Distance:F3}m | {regional.Duration:F3}s simulated at 30m/s, {regional.StartClearance:F1} to 24m scenic reveal, then 8m clearance | departure {regional.DepartureName} | native + MODELED C0 seam | backdrop {backdropDescription}"));
        }
        catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or OverflowException or KeyNotFoundException or InvalidOperationException)
        {Console.Error.WriteLine($"Cannot start regional expedition: {e.Message}");return 2;}
        // The regional look is fixed by this dedicated entry; no inherited arbitrary controls.

        // The existing renderer reads opt-in settings from environment. Fail closed
        // rather than silently importing a user's Jezero-specific picture or control state.
        var inherited=Environment.GetEnvironmentVariables().Keys.Cast<string>().Where(k=>k.StartsWith("PLANETARY_",StringComparison.OrdinalIgnoreCase)&&!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(k))).OrderBy(k=>k,StringComparer.Ordinal).ToArray();
        if(inherited.Length!=0){Console.Error.WriteLine("Cannot start regional expedition: use a clean process without PLANETARY_* overrides ("+string.Join(", ",inherited)+").");return 2;}
        if(inherited.Length==0)
        {
            Environment.SetEnvironmentVariable("PLANETARY_ATMOSPHERE","1");
            if(scoutParts is not null)Environment.SetEnvironmentVariable("PLANETARY_FLIGHT_INSTANCED","1");
            Environment.SetEnvironmentVariable("PLANETARY_GRAIN_EXPERIMENT","1");
            Environment.SetEnvironmentVariable(PilotShaderSources.RegionalLithologyVariable,"1");
            if(hdr)Environment.SetEnvironmentVariable(HdrComposite.Variable,"1");
        }
        using var font=RealText.Open(RealText.DefaultFont,french:false);
        var missionMap=regional.BuildMissionMap(backdrop);
        // Compile the exact selected atmosphere/grain and optional soil variants in CPU preflight.
        try
        {
            if(hdr){CheckHdrShaders();Console.WriteLine("REGIONAL HDR CPU: composite shaders compiled; GPU not measured.");}
            var airSpv=PilotShaderSources.Terrain(ShaderSources.Folder,dust:false,grain:true,atmosphere:true);
            var soilSpv=soilPath is null?Array.Empty<byte>():PilotShaderSources.Terrain(ShaderSources.Folder,dust:false,grain:true,soil:true,atmosphere:true);
            var hud=RegionalMissionHud.Build(new(1280,720,regional.StartClearance==2,(int)Math.Ceiling(regional.Distance),false,(int)Math.Ceiling(regional.Distance),missionMap));
            if(airSpv.Length==0||(soilPath is not null&&soilSpv.Length==0)||hud.Length is 0 or >32768)throw new InvalidDataException("regional shader or real-font HUD preflight failed");
            Console.WriteLine($"REGIONAL LOOK CPU: Mars atmospheric sky + procedural ground grain, {(soilPath is null?"no optional soil texture":"pinned Blender procedural soil texture")}; true-font HUD {hud.Length} vertices. Appearance illustrative.");
        }
        catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException){Console.Error.WriteLine($"Cannot prepare regional look: {e.Message}");return 2;}
        if(checkOnly)return 0; // shader compilation and font layout are CPU only, before GLFW.
        if(captureDirectory is not null)
        {
            try{captureDirectory=Path.GetFullPath(captureDirectory);if(Directory.Exists(captureDirectory)||File.Exists(captureDirectory))throw new IOException("capture directory must be new");Directory.CreateDirectory(captureDirectory);}
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException){Console.Error.WriteLine($"Cannot prepare regional capture directory: {e.Message}");return 2;}
        }
        TerrainShaders shaders;
        try{VertexLayout.Check();shaders=ShaderSources.LoadTerrain(ShaderSources.Folder);}
        catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException){Console.Error.WriteLine($"Cannot start regional expedition shaders: {e.Message}");return 2;}
        if(!Glfw.Init()){Console.Error.WriteLine("Cannot start regional expedition: GLFW did not initialize");return 1;}
        try
        {
            Glfw.WindowHint(GlfwWindowHint.ClientApi,0);
            using var window=Glfw.CreateWindow(new GlfwWindow.CreateInfo{Title="Planetary Expeditions - Regional Jezero Expedition",Size=InitialSize});
            window.SetSizeLimits(SmallestSize,new int2(NoLimit,NoLimit));
            window.OnKey+=(w,key,_,action,_)=>{if(key==GlfwKey.Escape&&action==GlfwKeyAction.Press)w.ShouldClose=true;};
            using var renderer=new VulkanRenderer(window,shaders){Shadows=true};
            if(backdrop is not null)renderer.SetDistant(renderer.Upload(backdrop));
            renderer.SetSolarDisc();
            if(scoutParts is not null)renderer.InitializeFlightParts(scoutParts);
            if(soilPath is not null)renderer.SetLocalTerrainMaterial(soilPath);
            var stage=regional.Stage;renderer.SetMesh(stage.BuildMesh(new LandingMarker(0,0)));
            var camera=new WalkCamera(stage);var replay=new RegionalScenicPlayback(regional);
            using var evidence=captureDirectory is null?null:new StreamWriter(Path.Combine(captureDirectory,"presented-frames.jsonl"),false,new System.Text.UTF8Encoding(false));
            int frameIndex=0;string cameraMode="subjective";
            static float[] Position(System.Numerics.Vector3 v)=>[v.X,v.Y,v.Z];
            static string HashFile(string p)=>Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(p)));
            if(captureDirectory is not null)File.WriteAllText(Path.Combine(captureDirectory,"route-receipt.json"),JsonSerializer.Serialize(new{schema=1,route_bundle_sha256=HashFile(Path.Combine(bundle,"bundle.json")),transition_sha256=HashFile(Path.Combine(bundle,"transition.json")),renderer_sha256=HashFile(typeof(Program).Assembly.Location),distance_m=regional.Distance,scenic_speed_mps=RegionalExpeditionStage.ScenicSpeed}));
            // Representative illustrative lighting only, not a dated ephemeris.
            var sun=regional.StartClearance==2?new LightingSettings(71.073545915,14):new LightingSettings(140,35);var clock=Stopwatch.StartNew();double last=0;bool reported=false;int captureIndex=0;double arrivedAt=-1;bool panoramaCaptured=false;
            double[] milestones=scoutCamera is null?[0,regional.Distance/2,regional.Distance]:[0,regional.Distance*.15,regional.Distance/2,regional.Distance];string[] captureNames=scoutCamera is null?["01-departure.png","02-midroute.png","03-arrival.png"]:["01-departure.png","01b-exterior-chase.png","02-midroute.png","03-arrival.png"];
            void SetRegionalView(double distance,ExploreView original){var shot=scoutCamera?.At(distance);cameraMode=shot?.Mode switch {"Exterior chase"=>"chase","Wide reveal"=>"wide",_=>"subjective"};var view=shot?.View??original;camera.SetView(view.Eye,view.Target);if(scoutParts is not null)renderer.SetRegionalScoutPose(shot?.Scout);}
            while(!window.ShouldClose)
            {
                Glfw.PollEvents();if(window.ShouldClose)break;
                var now=clock.Elapsed.TotalSeconds;var next=replay.Next(now<holdSeconds?0:Math.Max(0,now-Math.Max(last,holdSeconds)));last=now;
                SetRegionalView(next.Distance,next.View);
                if(replay.Arrived&&arrivedAt>=0){var panorama=regional.ArrivalPan(now-arrivedAt);camera.SetView(panorama.Eye,panorama.Target);cameraMode="arrival-pan";}
                // Optional CTX is drawn in the existing separate far pass, never
                // ground. The near/strip/regional mesh is authoritative.
                string? capture=captureDirectory is not null&&captureIndex<milestones.Length&&next.Distance>=milestones[captureIndex]?Path.Combine(captureDirectory,captureNames[captureIndex]):null;
                // Sample the milestone exactly rather than taking an approximate adjacent video frame.
                if(capture is not null&&next.Distance!=milestones[captureIndex]){next=(milestones[captureIndex],regional.TrySample(milestones[captureIndex])!.Value);SetRegionalView(next.Distance,next.View);}
                var remainingHud=(int)Math.Ceiling((regional.Distance-next.Distance)/5)*5;
                renderer.SetRegionalMissionHud(new(renderer.Size.Width,renderer.Size.Height,regional.StartClearance==2,remainingHud,next.Distance>=regional.Distance,(int)Math.Ceiling(regional.Distance/5)*5,missionMap));
                bool panoramaCapture=capture is null&&captureDirectory is not null&&replay.Arrived&&!panoramaCaptured&&now-arrivedAt>=8;
                if(panoramaCapture)capture=Path.Combine(captureDirectory!,"04-arrival-reveal.png");
                if(renderer.DrawFrame(ViewProjection(stage,camera,renderer.Size),DistantViewProjection(stage,camera,renderer.Size),Geometry.SunView(sun,stage.ShadowCenter,stage.ShadowRadius),capture))
                {
                    var phase=replay.Arrived?(now-arrivedAt<8?"arrival-pan":"arrival-hold"):now<holdSeconds?"intro-hold":"route";
                    replay.Present(next.Distance);
                    if(evidence is not null&&!panoramaCaptured&&frameIndex<20000)
                    {
                        string? digest=capture is not null&&File.Exists(capture)?HashFile(capture):null;
                        evidence.WriteLine(JsonSerializer.Serialize(new{schema=1,frame=frameIndex++,distance_m=replay.Travelled,eye_m=Position(camera.Eye),target_m=Position(camera.Target),route_eye_m=Position(next.View.Eye),camera_mode=cameraMode,phase,presented=true,capture_file=capture is null?null:Path.GetFileName(capture),capture_sha256=digest}));
                        if(capture is not null||replay.Arrived)evidence.Flush();
                    }
                    if(capture is not null){Console.WriteLine($"REGIONAL capture: {capture}");if(panoramaCapture)panoramaCaptured=true;else captureIndex++;}
                }

                if(replay.Arrived&&!reported){reported=true;arrivedAt=now;Console.WriteLine(string.Create(CultureInfo.InvariantCulture,$"REGIONAL Sol 434 ARRIVED | {replay.Travelled:F3}m | scenic replay (not rover) | Escape to close"));}
            }
            if(!reported)Console.WriteLine(string.Create(CultureInfo.InvariantCulture,$"REGIONAL stopped by operator | {replay.Travelled:F3}m | no auto restart"));
            return 0;
        }
        catch(Exception e) when(e is InvalidDataException or HdrCompositeUnsupportedException){Console.Error.WriteLine($"Regional expedition stopped: {e.Message}");return 2;}
        finally{Glfw.Terminate();}
    }
    private static void ValidateRegionalSoil(string folder)
    {
        foreach(var (file,sha) in new[]{("jezero-soil-albedo.rgba","bb1a1907018f9046708f5b4843ee84dfef857c12e1aee305fbc997dd029eb0ec"),("jezero-soil-data.rgba","1e989a3d71fbb98ca62fbfee8ddb6e4399021376c94b1fd6173187d2af01d5e5")})
        {
            var p=Path.Combine(folder,file);if(new FileInfo(p).Length!=2796200||Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(p)))!=sha)throw new InvalidDataException($"regional procedural soil asset identity mismatch: {file}");
        }
    }}
