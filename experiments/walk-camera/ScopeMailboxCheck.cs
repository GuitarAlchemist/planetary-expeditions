using System.Numerics;
using PlanetaryExpeditions;

internal static class ScopeMailboxCheck
{
    internal static void Run(Action<string,bool,string> check,string folder,string terrain,string robotAssets)
    {
        var stage=TerrainTile.Load(terrain).GroundLevelStage();
        var robots=new RobotPilot(robotAssets,stage);
        stage=robots.View(stage,"pair");
        var camera=new WalkCamera(stage);
        var scope=new TelescopePilot();
        var control=new VirtualTelescopeControl(scope,()=>scope.Open(camera.Eye,camera.Target,stage.FieldOfView,camera.Ground),()=>{var old=scope.Close();camera.SetView(old.Eye,old.Target);},name=>VirtualTelescopeControl.ModelTarget(scope,name,robots.CinemaAnchor,robots.IngenuityAnchor));
        var dir=Directory.CreateDirectory(Path.Combine(folder,"scope-"+Guid.NewGuid().ToString("N"))).FullName;
        var box=SceneCommandMailbox.Start(dir);
        int id=1;
        SceneCommandMailbox.Receipt Send(string action,string fields="",bool allow=true,bool canOpen=true,bool consume=true)
        {
            File.WriteAllText(Path.Combine(dir,"command.json"),$"{{\"schema\":1,\"session\":\"{box.Session}\",\"id\":{id},\"action\":\"{action}\"{fields}}}");
            var r=box.Poll(camera,!scope.Active,"Mars",1,scopeControl:control,scopeAllowed:allow,canOpenScope:canOpen)!;
            if(consume)id++;
            return r;
        }
        var original=new ExploreView(camera.Eye,camera.Target);
        var r=Send("scope-power",",\"power\":1001",consume:false);
        check("bad magnification rejected",r.Status=="REJECTED"&&r.NextId==id&&!scope.Active,"strict 6..1000");
        r=Send("scope-aim",",\"heading_degrees\":90,\"pitch_degrees\":90",consume:false);
        check("vertical aim rejected",r.Status=="REJECTED"&&r.NextId==id,"bounded angles");
        r=Send("scope-open",allow:false);check("local input priority",r.Status=="REFUSED"&&!scope.Active,"no remote override");
        r=Send("scope-open",canOpen:false);check("context guard",r.Status=="REFUSED"&&!scope.Active,"no optical mode");
        r=Send("scope-open");check("native Jezero scope opens",r.Status=="APPLIED"&&scope.Active&&r.Scope is {Active:true,Power:12},"existing optics");
        var station=scope.StationEye;
        r=Send("scope-open");check("repeat open idempotent",r.Status=="APPLIED"&&scope.StationEye==station,"no toggling");
        r=Send("scope-aim",",\"heading_degrees\":90,\"pitch_degrees\":-10");
        check("absolute optical direction",r.Status=="APPLIED"&&scope.OpticalDirection.X>.98f&&scope.OpticalDirection.Y<-.17f&&scope.StationEye==station,"station stays fixed");
        r=Send("scope-power",",\"power\":1000");check("exact 1000x optical target not instantaneous",r.Status=="APPLIED"&&r.Scope is {Power:1000,EffectivePower:<1000},"existing zoom easing");
        for(int i=0;i<240;i++)scope.Update(1f/60);
        r=Send("status");check("effective magnification settled",r.Scope is {EffectivePower:1000,VerticalFovRad:>0}&&r.FrameStatus=="NOT_MEASURED","CPU optical observation");
        r=Send("scope-power",",\"power\":12");check("absolute zoom down",r.Status=="APPLIED"&&scope.Power==12,"not wheel-step approximation");
        r=Send("scope-target",",\"target\":\"rover\"");
        var expected=Vector3.Normalize(robots.CinemaAnchor!.Value+new Vector3(0,.95f,0)-scope.StationEye!.Value);
        check("actual staged rover aim direction",r.Status=="APPLIED"&&r.Scope?.RequestedTarget=="rover"&&Vector3.Distance(scope.OpticalDirection,expected)<1e-6f,"not claim visible");
        r=Send("scope-target",",\"target\":\"ingenuity\"");
        expected=Vector3.Normalize(robots.IngenuityAnchor!.Value+new Vector3(.045f*1.08f,.47964f*1.08f,.09f*1.08f)-scope.StationEye!.Value);
        check("actual staged solar aim",r.Status=="APPLIED"&&r.Scope?.RequestedTarget=="ingenuity"&&Vector3.Distance(scope.OpticalDirection,expected)<1e-6f,"existing replay offsets");
        r=Send("scope-target",",\"target\":\"phobos\"");check("missing sky fixture refuses aim",r.Status=="REFUSED"&&Vector3.Distance(scope.OpticalDirection,expected)<1e-6f,"no invented moon position");
        scope.Aim(10,2);r=Send("status");check("manual aim clears stale target hint",r.Scope?.RequestedTarget is null,"optical direction remains observed");
        r=Send("scope-close");check("scope closes to original walking view",r.Status=="APPLIED"&&!scope.Active&&camera.Eye==original.Eye&&camera.Target==original.Target&&r.Scope?.StationEyeM is null,"exact restore");
        r=Send("scope-close");check("close idempotent",r.Status=="APPLIED"&&!scope.Active,"not toggle");
        Console.WriteLine("SCOPE MAILBOX CPU evidence: "+dir);
    }
}
