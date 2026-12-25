using System.Numerics;
using System.Text.Json;
using PlanetaryExpeditions;

internal static class LiveCinemaCheck
{
    internal static void Run(Action<string,bool,string> check,string folder,string terrain,string assets,string viewPath)
    {
        var tile=TerrainTile.Load(terrain);
        var stage=tile.GroundLevelStage();
        var robots=new RobotPilot(assets,stage);
        var anchor=robots.CinemaAnchor??throw new Exception("rover anchor absent");
        var heli=robots.IngenuityAnchor;
        using var viewJson=JsonDocument.Parse(File.ReadAllBytes(viewPath));
        Vector3 Enu(string key){var a=viewJson.RootElement.GetProperty(key).EnumerateArray().Select(v=>v.GetSingle()).ToArray();return Geometry.World(a[0],a[1],a[2]);}
        var eye=Enu("candidate_camera_enu_m");var dir=Vector3.Normalize(Enu("candidate_unit_axis_enu"));
        var initial=stage with {Eye=eye,Target=eye+dir};
        var camera=new WalkCamera(initial);
        var timer=System.Diagnostics.Stopwatch.StartNew();
        var plan=LiveCameraCinema.Prepare(camera,anchor,heli);timer.Stop();
        check("real Jezero live-art-direction sweep",plan is not null,"native terrain + original robot placements + exact foreground camera");
        var replay=plan!;
        check("world pose route starts without jump",replay.At(0)==new ExploreView(camera.Eye,camera.Target),"camera current view unchanged");
        var second=LiveCameraCinema.Prepare(camera,anchor,heli)!;
        check("same input deterministic route hash",second.RouteSha256==replay.RouteSha256&&second.RouteSha256.Length==64,"exact pose stream");
        var views=new List<object>();
        float maxStep=0,maxAngle=0,maxPitch=0,minClearance=float.PositiveInfinity;
        var previous=replay.At(0);
        for(int i=0;i<720;i++)
        {
            replay.Advance(camera,1f/60,true);
            var current=new ExploreView(camera.Eye,camera.Target);
            var d=Vector3.Normalize(current.Target-current.Eye);var old=Vector3.Normalize(previous.Target-previous.Eye);
            maxStep=Math.Max(maxStep,Vector3.Distance(previous.Eye,current.Eye));
            maxAngle=Math.Max(maxAngle,float.RadiansToDegrees(MathF.Acos(Math.Clamp(Vector3.Dot(d,old),-1,1))));
            maxPitch=Math.Max(maxPitch,Math.Abs(float.RadiansToDegrees(MathF.Asin(d.Y))));
            minClearance=Math.Min(minClearance,current.Eye.Y-stage.Ground!(current.Eye.X,-current.Eye.Z)!.Value);previous=current;
            if((i+1)%120==0)views.Add(new {tick=replay.Tick,eye_m=new[]{camera.Eye.X,camera.Eye.Y,camera.Eye.Z},target_m=new[]{camera.Target.X,camera.Target.Y,camera.Target.Z},frame_status="NOT_MEASURED"});
        }
        check("bounded twelve-second route complete",replay.Tick==720&&replay.State=="COMPLETED"&&camera.Eye==replay.At(720).Eye,"720 fixed ticks, no reset");
        check("bounded actual rail speed, angular rate and terrain clearance",maxStep<=.12f&&maxAngle<=.65f&&maxPitch<=75&&minClearance>=.65f,$"max step {maxStep:F4}m, max turn {maxAngle:F3}deg/tick, pitch {maxPitch:F2}deg, min clearance {minClearance:F3}m, prepare {timer.Elapsed.TotalMilliseconds:F1}ms");
        check("ends at standing height",Math.Abs(camera.Eye.Y-stage.Ground!(camera.Eye.X,-camera.Eye.Z)!.Value-WalkCamera.EyeHeight)<1e-5,"no abrupt return");
        var before=camera.Eye;replay.Advance(camera,1,true);check("completed route stays put",camera.Eye==before,"bounded");
        var stopped=new WalkCamera(initial);
        var interrupt=LiveCameraCinema.Prepare(stopped,anchor,heli)!;
        interrupt.Advance(stopped,.1f,true);var last=stopped.Eye;
        interrupt.Advance(stopped,.1f,false);
        check("local control interrupts rail at last pose",interrupt.State=="LOCAL_STOP"&&stopped.Eye==last,"no teleport");
        stopped=new WalkCamera(initial);interrupt=LiveCameraCinema.Prepare(stopped,anchor,heli)!;
        stopped.Ground=(_,_)=>null;
        interrupt.Advance(stopped,.1f,true);
        check("terrain removed mid-route stops exact",interrupt.State=="BLOCKED"&&stopped.Eye==initial.Eye,"no unknown traversal");
        var unknown=new WalkCamera(initial){Ground=(_,_)=>null};
        check("unknown route preparation refused",LiveCameraCinema.Prepare(unknown,anchor,heli) is null,"no hypothetical support");
        var distant=new WalkCamera(initial with {Eye=initial.Eye+Vector3.UnitX*30,Target=initial.Target+Vector3.UnitX*30});
        check("long move from remote view refused",LiveCameraCinema.Prepare(distant,anchor,heli) is null,"no teleport");
        var mailboxDir=Directory.CreateDirectory(Path.Combine(folder,"cinema-"+Guid.NewGuid().ToString("N"))).FullName;
        var box=SceneCommandMailbox.Start(mailboxDir);
        var operated=new WalkCamera(initial);
        SceneCommandMailbox.Receipt Command(int id,string name,string more="")
        {
            File.WriteAllText(Path.Combine(mailboxDir,"command.json"),$"{{\"schema\":1,\"session\":\"{box.Session}\",\"id\":{id},\"action\":\"{name}\"{more}}}");
            return box.Poll(operated,true,"Mars",1,anchor,heli)!;
        }
        var started=Command(1,"cinema",",\"preset\":\"rover-sweep-v1\"");
        check("mailbox arms verified route without moving camera",started.Status=="APPLIED"&&started.Cinema is {State:"RUNNING",Tick:0}&&started.BeforePoseSha256==started.AfterPoseSha256,"explicit route");
        box.AdvanceCinema(operated,.1f,true);
        var status=Command(2,"status");
        check("mailbox progress receipt",status.Cinema is {State:"RUNNING",Tick:6,TotalTicks:720}&&!status.CanMove&&status.FrameStatus=="NOT_MEASURED","real CPU progress and no image claim");
        var rejected=Command(3,"walk",",\"forward\":1,\"right\":0,\"ticks\":60");
        check("walk does not interrupt active rail",rejected.Status=="REFUSED"&&rejected.BeforePoseSha256==rejected.AfterPoseSha256,"explicit stop or local input required");
        var stop=Command(4,"stop");
        box.AdvanceCinema(operated,.1f,true);
        check("mailbox stop preserves pose",stop.Status=="APPLIED"&&stop.Cinema is {State:"STOPPED",Tick:6}&&stop.BeforePoseSha256==stop.AfterPoseSha256,"bounded remote stop");
        var file=Path.Combine(mailboxDir,"planned-poses.json");
        File.WriteAllText(file,JsonSerializer.Serialize(new {preset=LiveCameraCinema.Preset,source="native Jezero, illustrative robot staging and artist camera",route_sha256=replay.RouteSha256,frame_status="NOT_MEASURED",max_step_m=maxStep,max_angle_deg=maxAngle,max_pitch_deg=maxPitch,min_clearance_m=minClearance,views}));
        Console.WriteLine("LIVE CINEMA CPU route evidence: "+file);
    }
}
