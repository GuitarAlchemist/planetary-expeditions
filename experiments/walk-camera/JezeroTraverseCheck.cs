using System.Numerics;
using System.Text.Json;
using PlanetaryExpeditions;

internal static class JezeroTraverseCheck
{
    internal static void Run(Action<string,bool,string> check,string folder,string terrain,string assets,string viewPath)
    {
        var tile=TerrainTile.Load(terrain);var stage=tile.GroundLevelStage();
        var robots=new RobotPilot(assets,stage);
        var rover=robots.CinemaAnchor!.Value;var heli=robots.IngenuityAnchor;
        using var json=JsonDocument.Parse(File.ReadAllBytes(viewPath));
        Vector3 Enu(string name){var v=json.RootElement.GetProperty(name).EnumerateArray().Select(a=>a.GetSingle()).ToArray();return Geometry.World(v[0],v[1],v[2]);}
        var eye=Enu("candidate_camera_enu_m");var initial=stage with {Eye=eye,Target=eye+Vector3.Normalize(Enu("candidate_unit_axis_enu"))};
        var camera=new WalkCamera(initial);
        var oldSweep=LiveCameraCinema.Prepare(camera,rover,heli)!;
        check("existing rover sweep exact pose digest",oldSweep.RouteSha256=="db421a93c8af3a07f37f34a463c51b0e0369d19ef25378373e03210b92b3f53d","same art-direction fixture, no regression");
        var timer=System.Diagnostics.Stopwatch.StartNew();
        var route=LiveCameraCinema.PrepareTraverse(camera,rover,heli);timer.Stop();
        check("native Jezero tour from current foreground view",route is not null&&route.DurationTicks==2520&&route.PresetName==LiveCameraCinema.TraversePreset,"42 seconds, real native terrain/robot placements");
        var traversal=route!;
        check("replay exact route hash",LiveCameraCinema.PrepareTraverse(camera,rover,heli)?.RouteSha256==traversal.RouteSha256,"non-random repeat");
        check("no camera reset at start",traversal.At(0)==new ExploreView(initial.Eye,initial.Target),"zero jump");
        var previous=traversal.At(0);
        float travel=0,minClear=float.PositiveInfinity,maxClear=float.NegativeInfinity,minGround=float.PositiveInfinity,maxGround=float.NegativeInfinity,maxStep=0,maxTurn=0,minPitch=90,maxPitch=-90;
        var slots=new List<object>();
        void Observe(int tick,ExploreView view)
        {
            var h=stage.Ground!(view.Eye.X,-view.Eye.Z)!.Value;var clearance=view.Eye.Y-h;
            minGround=Math.Min(minGround,h);maxGround=Math.Max(maxGround,h);minClear=Math.Min(minClear,clearance);maxClear=Math.Max(maxClear,clearance);
            var dir=Vector3.Normalize(view.Target-view.Eye);var old=Vector3.Normalize(previous.Target-previous.Eye);
            float step=Vector3.Distance(view.Eye,previous.Eye);maxStep=Math.Max(maxStep,step);travel+=step;
            maxTurn=Math.Max(maxTurn,float.RadiansToDegrees(MathF.Acos(Math.Clamp(Vector3.Dot(dir,old),-1,1))));
            float pitch=float.RadiansToDegrees(MathF.Asin(dir.Y));minPitch=Math.Min(minPitch,pitch);maxPitch=Math.Max(maxPitch,pitch);
            if(tick%360==0||tick==traversal.DurationTicks){var location=tile.GeographicAnchor.Offset(view.Eye.X,-view.Eye.Z);slots.Add(new{tick,latitude_deg=location.Latitude,longitude_east_deg=location.Longitude,eye_m=new[]{view.Eye.X,view.Eye.Y,view.Eye.Z},target_m=new[]{view.Target.X,view.Target.Y,view.Target.Z},ground_m=h,clearance_m=clearance,pitch_deg=pitch,frame_status="NOT_MEASURED"});}
            previous=view;
        }
        Observe(0,previous);
        for(int i=1;i<=traversal.DurationTicks;i++)
        {
            traversal.Advance(camera,1f/60,true);Observe(i,new(camera.Eye,camera.Target));
        }
        check("actual tour complete",traversal.State=="COMPLETED"&&traversal.Tick==2520,"no repetitions or premature stop");
        check("real traverse spans terrain rather than orbit",travel is >60 and <100&&Vector3.Distance(initial.Eye,camera.Eye)>60,$"actual path {travel:F2} m; straight displacement {Vector3.Distance(initial.Eye,camera.Eye):F2}m");
        check("ground and viewpoint change",minClear>.65f&&maxClear>4.5f&&maxGround-minGround>.03f&&minPitch<-8&&maxPitch>2,$"native terrain range {minGround:F3}..{maxGround:F3}m, clearance {minClear:F3}..{maxClear:F3}m, pitch {minPitch:F2}..{maxPitch:F2}deg");
        check("bounded motion",maxStep<.12&&maxTurn<.65f,$"max step {maxStep:F3}m, max turn {maxTurn:F3}deg, preflight {timer.Elapsed.TotalMilliseconds:F1}ms");
        check("finishes at standing height",Math.Abs(camera.Eye.Y-stage.Ground!(camera.Eye.X,-camera.Eye.Z)!.Value-WalkCamera.EyeHeight)<1e-5,"no forced return");
        var postSweep=new WalkCamera(initial with {Eye=oldSweep.At(720).Eye,Target=oldSweep.At(720).Target});
        check("route also starts from previous rover sweep endpoint",LiveCameraCinema.PrepareTraverse(postSweep,rover,heli) is not null,"no reset to opening camera");
        var interrupted=new WalkCamera(initial);
        var stopped=LiveCameraCinema.PrepareTraverse(interrupted,rover,heli)!;stopped.Advance(interrupted,.1f,true);
        var last=interrupted.Eye;interrupted.Ground=(_,_)=>null;stopped.Advance(interrupted,.1f,true);
        check("terrain invalidation during long tour stops",stopped.State=="BLOCKED"&&interrupted.Eye==last,"last valid pose exact");
        var dir=Directory.CreateDirectory(Path.Combine(folder,"traverse-"+Guid.NewGuid().ToString("N"))).FullName;
        var box=SceneCommandMailbox.Start(dir);camera=new WalkCamera(initial);
        SceneCommandMailbox.Receipt Send(int id,string action,string extra="",bool allowed=true)
        {
            File.WriteAllText(Path.Combine(dir,"command.json"),$"{{\"schema\":1,\"session\":\"{box.Session}\",\"id\":{id},\"action\":\"{action}\"{extra}}}");
            return box.Poll(camera,true,"Mars",1,rover,heli,terrainCinemaAllowed:allowed)!;
        }
        var r=Send(1,"cinema",",\"preset\":\"jezero-traverse-v1\"",false);
        check("unregistered native terrain mode refused",r.Status=="REFUSED"&&r.BeforePoseSha256==r.AfterPoseSha256,"no fake route");
        r=Send(2,"cinema",",\"preset\":\"jezero-traverse-v1\"");
        check("long tour arms via actual mailbox",r.Status=="APPLIED"&&r.Cinema is {Preset:"jezero-traverse-v1",State:"RUNNING",TotalTicks:2520,Tick:0},"typed preset");
        box.AdvanceCinema(camera,.1f,true);r=Send(3,"status");
        check("status has long tour progress",r.Cinema is {Preset:"jezero-traverse-v1",Tick:6,TotalTicks:2520},"no renderer claim");
        r=Send(4,"stop");check("long tour explicit stop",r.Status=="APPLIED"&&r.Cinema is {State:"STOPPED",Tick:6},"same control");
        var path=Path.Combine(dir,"planned-tour.json");
        File.WriteAllText(path,JsonSerializer.Serialize(new{preset=LiveCameraCinema.TraversePreset,route_sha256=traversal.RouteSha256,travel_m=travel,displacement_m=Vector3.Distance(initial.Eye,traversal.At(2520).Eye),min_ground_m=minGround,max_ground_m=maxGround,min_clearance_m=minClear,max_clearance_m=maxClear,min_pitch_deg=minPitch,max_pitch_deg=maxPitch,max_step_m=maxStep,max_turn_deg=maxTurn,frame_status="NOT_MEASURED",slots}));
        Console.WriteLine("JEZERO TRAVERSE CPU evidence: "+path);
    }
}
