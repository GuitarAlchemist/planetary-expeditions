using System.Diagnostics;
using Brutal.GlfwApi;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

internal static partial class Program
{
    // Dedicated local mode: no walk/rover/drone/Cast/mailbox handlers are installed.
    private static void RunMonocyclePilot(GlfwWindow window,VulkanRenderer renderer,Stage stage,MonocycleRoute route,
        LightingSettings sun,RobotPilot? robots,Options options,bool smoke,MarsLocation anchor)
    {
        bool offroad=Environment.GetEnvironmentVariable(MonocyclePilot.OffroadVariable)=="1";
        bool hill=Environment.GetEnvironmentVariable(MonocycleFilm.Variable)==MonocycleHillFilm.Mode;
        var hillPlan=hill?MonocycleHillFilm.Select(stage.Ground!,robots?.CinemaAnchor,robots?.IngenuityAnchor):null;
        var pilot=new MonocyclePilot(hillPlan?.Start??route.AtTick(0),stage.Ground!,robots?.CinemaAnchor,robots?.IngenuityAnchor,offroad,hill);
        bool jumpRequested=false;
        if(RealText.Active is null)throw new InvalidDataException("Monocycle cockpit requires a true proportional font.");
        window.Title="Planetary Expeditions - Monocycle Pilot";
        var camera=new WalkCamera(stage);var held=new HashSet<GlfwKey>();
        window.OnKey+=(w,key,_,action,_)=>
        {
            if(action==GlfwKeyAction.Release){held.Remove(key);return;}
            if(action!=GlfwKeyAction.Press)return;
            if(key==GlfwKey.M){jumpRequested=false;held.Clear();if(pilot.Active)pilot.Exit();else pilot.Enter();}
            else if(key==GlfwKey.V){pilot.ToggleView();}
            else if(key==GlfwKey.Escape){jumpRequested=false;held.Clear();if(pilot.Active)pilot.Exit();else w.ShouldClose=true;}
            else if(key==GlfwKey.Space&&pilot.Active&&offroad)jumpRequested=true;
            else if(pilot.Active)held.Add(key);
        };
        window.OnFocus+=(_,_)=>{held.Clear();jumpRequested=false;pilot.Brake();};
        int Axis(GlfwKey[] positive,GlfwKey[] negative)=>(positive.Any(held.Contains)?1:0)-(negative.Any(held.Contains)?1:0);
        GlfwKey[] forward=[GlfwKey.W,GlfwKey.Z,GlfwKey.Up],back=[GlfwKey.S,GlfwKey.Down],right=[GlfwKey.D,GlfwKey.Right],left=[GlfwKey.A,GlfwKey.Q,GlfwKey.Left];
        MonocycleTerrainPanel? panel=null;(int East,int North)? panelAt=null;
        bool Draw(string? capture=null)
        {
            var shot=pilot.Camera();camera.SetView(shot.Eye,shot.Target);
            renderer.SetMonocyclePilotPose(pilot.Pose,pilot.Cockpit);
            var centre=pilot.Pose.Centre;
            var bucket=((int)MathF.Round(centre.X),(int)MathF.Round(-centre.Z));
            if(pilot.Cockpit&&panelAt!=bucket){panelAt=bucket;panel=MonocycleTerrainPanel.Sample(stage.Ground!,new System.Numerics.Vector3(bucket.Item1,centre.Y,-bucket.Item2));}
            renderer.SetMonocycleHud(new(renderer.Size.Width,renderer.Size.Height,pilot.Active,pilot.Cockpit,(int)MathF.Round(pilot.Speed*10),(int)MathF.Round(pilot.HeadingDegrees)%360,pilot.Blocked,pilot.Cockpit?panel:null,(int)Math.Round(pilot.Pose.Distance*10),MonocycleInstruments.PitchTenth(shot),SpeedLimit10:(int)Math.Round(pilot.SpeedLimit*10),ForwardHud:Environment.GetEnvironmentVariable(MonocycleForwardHud.Variable)=="1",Offroad:pilot.Offroad,Airborne:pilot.Airborne,Vertical10:(int)MathF.Round(pilot.VerticalVelocity*10),JumpRefused:pilot.JumpRefused));
            var perspective=stage with{FieldOfView=float.DegreesToRadians(pilot.Cockpit?MonocycleInterior.VerticalFovDegrees:49)};
            return renderer.DrawFrame(ViewProjection(perspective,camera,renderer.Size),DistantViewProjection(perspective,camera,renderer.Size),
                Geometry.SunView(sun,pilot.Pose.Centre,16),capture);
        }
        Console.WriteLine("MONOCYCLE VIRTUAL PILOT | M enter/exit | WASD/ZQSD/arrows drive | V cockpit/chase | Escape exit, then close. Measured ground support, kinematic fiction. Forward camera is live rendered scene; bezel is HUD, not render-to-texture.");
        if(offroad)Console.WriteLine("MONOCYCLE VIRTUAL OFFROAD | 9 m/s cap | Space: one vetted jump when moving forward | fixed-tick ballistic game motion; no real vehicle dynamics.");
        if(smoke)
        {
            var folder=options.CaptureDirectory!;
            if(Directory.EnumerateFileSystemEntries(folder).Any())throw new InvalidDataException("Pilot capture folder must be empty.");
            var filmView=Environment.GetEnvironmentVariable(MonocycleFilm.Variable);
            if(!string.IsNullOrEmpty(filmView))
            {
                if(filmView is not ("chase" or "cockpit" or MonocycleHillFilm.Mode))throw new InvalidDataException("Film view must be chase, cockpit or hill-cockpit.");
                var film=hill?null:MonocycleFilm.Select(route.AtTick(0),stage.Ground!,robots?.CinemaAnchor,robots?.IngenuityAnchor,offroad);
                int frameCount=hill?MonocycleHillFilm.FrameCount:MonocycleFilm.FrameCount;
                if(hillPlan is {} planned)Console.WriteLine(FormattableString.Invariant($"NATIVE HILL COCKPIT | ascent {planned.Gain:F3}m | start {planned.Start.Centre} | max grade {planned.MaxGrade:P2}"));
                pilot.Enter();if(filmView=="chase")pilot.ToggleView();
                using var rows=new StreamWriter(Path.Combine(folder,"frames.jsonl"),false,new System.Text.UTF8Encoding(false));
                static float[] Vec(System.Numerics.Vector3 v)=>[v.X,v.Y,v.Z];
                for(int frame=0;frame<frameCount;frame++)
                {
                    int tick=frame*MonocycleFilm.TicksPerFrame;
                    if(frame>0){if(hillPlan is {} ascent)ascent.Advance(pilot,tick-MonocycleFilm.TicksPerFrame,MonocycleFilm.TicksPerFrame);else film!.Advance(pilot,tick-MonocycleFilm.TicksPerFrame,MonocycleFilm.TicksPerFrame);}
                    renderer.SetWeatherSceneSecond(tick/60d);
                    var pose=pilot.Pose;var view=pilot.Camera();
                    var name=$"frame-{frame:0000}.png";var path=Path.Combine(folder,name);
                    bool ok=false;for(int retry=0;retry<3&&!ok;retry++)ok=Draw(path);
                    if(!ok||!File.Exists(path))throw new InvalidDataException($"Monocycle film capture failed at frame {frame}; no completed receipt.");
                    using var image=File.OpenRead(path);var sha=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(image));
                    var geo=anchor.Offset(pose.Centre.X,-pose.Centre.Z);
                    float? currentGround=hill?stage.Ground!(pose.Centre.X,-pose.Centre.Z):null;
                    object receipt=hillPlan is {} climb ? new{frame,tick,seconds=tick/60d,view="cockpit",mode=filmView,
                        speed_mps=pilot.Speed,distance_m=pose.Distance,centre_m=Vec(pose.Centre),yaw_rad=pose.Yaw,wheel_rad=pose.WheelAngle,
                        ground_up_m=currentGround,gain_m=currentGround-climb.StartGround,grade_percent=pilot.GroundGrade*100,camera_pitch_deg=MonocycleInstruments.PitchTenth(view)/10f,
                        latitude=geo.Latitude,longitude=geo.Longitude,camera_eye_m=Vec(view.Eye),camera_target_m=Vec(view.Target),blocked=pilot.Blocked,file=name,sha256=sha}
                        : offroad ? new{frame,tick,seconds=tick/60d,view=filmView,
                        speed_mps=pilot.Speed,distance_m=pose.Distance,centre_m=Vec(pose.Centre),yaw_rad=pose.Yaw,wheel_rad=pose.WheelAngle,
                        camera_eye_m=Vec(view.Eye),camera_target_m=Vec(view.Target),blocked=pilot.Blocked,offroad,airborne=pilot.Airborne,vertical_mps=pilot.VerticalVelocity,jumps=pilot.JumpCount,landings=pilot.LandCount,file=name,sha256=sha}
                        : new{frame,tick,seconds=tick/60d,view=filmView,
                        speed_mps=pilot.Speed,distance_m=pose.Distance,centre_m=Vec(pose.Centre),yaw_rad=pose.Yaw,wheel_rad=pose.WheelAngle,
                        camera_eye_m=Vec(view.Eye),camera_target_m=Vec(view.Target),blocked=pilot.Blocked,file=name,sha256=sha};
                    rows.WriteLine(System.Text.Json.JsonSerializer.Serialize(receipt));
                }
                rows.Flush();
                if(pilot.Speed!=0||pilot.Airborne)throw new InvalidDataException("Monocycle film did not brake to rest.");
                float? actualEnd=hill?stage.Ground!(pilot.Pose.Centre.X,-pilot.Pose.Centre.Z):null;
                if(hillPlan is {} expected&&(pilot.JumpCount!=0||actualEnd is null||Math.Abs(actualEnd.Value-expected.EndGround)>.001f))throw new InvalidDataException("Hill capture departed from expected continuous native ascent.");
                object completion=hillPlan is {} done ? new{schema="planetary.monocycle-hill-film.v1",view="cockpit",mode=filmView,frames=frameCount,fps=15,ticks_per_frame=4,last_tick=MonocycleHillFilm.FinalTick,seconds=frameCount/15d,
                    profile=new{MonocycleHillFilm.ThrottleTicks,planned_gain_m=done.Gain,max_grade_percent=done.MaxGrade*100,uphill_fraction=done.UphillFraction,done.CandidatesChecked},distance_m=pilot.Pose.Distance,gain_m=actualEnd-done.StartGround,
                    start_geo=anchor.Offset(done.Start.Centre.X,-done.Start.Centre.Z),end_geo=anchor.Offset(pilot.Pose.Centre.X,-pilot.Pose.Centre.Z),kinematic=true,interpolated=false,source="native HiRISE ground support",completed=true}
                    : offroad ? new{
                    schema="planetary.monocycle-offroad-film.v1",view=filmView,frames=MonocycleFilm.FrameCount,fps=MonocycleFilm.FramesPerSecond,
                    ticks_per_frame=MonocycleFilm.TicksPerFrame,last_tick=MonocycleFilm.FinalTick,seconds=MonocycleFilm.FrameCount/(double)MonocycleFilm.FramesPerSecond,
                    profile=new{film!.ThrottleTicks,film.TurnStart,film.TurnTicks,film.TurnDirection,film.JumpTick},distance_m=pilot.Pose.Distance,offroad,jumps=pilot.JumpCount,landings=pilot.LandCount,
                    gravity_mps2=MonocyclePilot.MarsGravity,kinematic=true,interpolated=false,source="native-ground support",completed=true}
                    : new{schema="planetary.monocycle-film.v1",view=filmView,frames=MonocycleFilm.FrameCount,fps=MonocycleFilm.FramesPerSecond,
                    ticks_per_frame=MonocycleFilm.TicksPerFrame,last_tick=MonocycleFilm.FinalTick,seconds=MonocycleFilm.FrameCount/(double)MonocycleFilm.FramesPerSecond,
                    profile=new{film!.ThrottleTicks,film.TurnStart,film.TurnTicks,film.TurnDirection},distance_m=pilot.Pose.Distance,
                    kinematic=true,interpolated=false,source="native-ground support",completed=true};
                File.WriteAllText(Path.Combine(folder,"film-complete.json"),System.Text.Json.JsonSerializer.Serialize(completion));
                Console.WriteLine(FormattableString.Invariant($"MONOCYCLE FILM COMPLETE {filmView} | {frameCount} PNG at 15fps | {pilot.Pose.Distance:F3}m | tick {(frameCount-1)*4} | stopped"));
                pilot.Exit();return;
            }
            renderer.SetWeatherSceneSecond(0);
            void Capture(string file){bool ok=false;var path=Path.Combine(folder,file);for(int i=0;i<3&&!ok;i++)ok=Draw(path);if(!ok||!File.Exists(path))throw new InvalidDataException("Pilot capture failed: "+file);Console.WriteLine(FormattableString.Invariant($"MONOCYCLE PILOT CAPTURE {file} centre={pilot.Pose.Centre} speed={pilot.Speed:F3} yaw={pilot.Pose.Yaw:F3}"));}
            Capture("01-parked.png");pilot.Enter();Capture("02-cockpit.png");
            var initial=pilot.Pose.Centre;
            for(int i=0;i<45;i++)pilot.Step(1,i<22?1:0);
            if(System.Numerics.Vector3.Distance(initial,pilot.Pose.Centre)<.1f||pilot.Blocked)throw new InvalidDataException("Pilot smoke did not move on known Jezero terrain.");
            Capture("03-cockpit-moving.png");pilot.ToggleView();Capture("04-chase.png");pilot.Exit();Capture("05-parked.png");return;
        }
        var clock=Stopwatch.StartNew();double previous=0,remainder=0;
        while(!window.ShouldClose&&clock.Elapsed.TotalSeconds<options.Seconds)
        {
            Glfw.PollEvents();if(window.ShouldClose)break;
            double now=clock.Elapsed.TotalSeconds;remainder+=Math.Min(.10,now-previous);previous=now;
            int throttle=Axis(forward,back),steer=Axis(right,left);
            while(remainder>=MonocyclePilot.StepSeconds){pilot.Step(throttle,steer,jumpRequested);if(jumpRequested&&pilot.JumpRefused)Console.WriteLine("MONOCYCLE JUMP REFUSED: speed, slope, known support or landing constraint.");jumpRequested=false;remainder-=MonocyclePilot.StepSeconds;}
            renderer.SetWeatherSceneSecond(now);
            if(!Draw())Thread.Sleep(20);
        }
        pilot.Exit();
    }
}
