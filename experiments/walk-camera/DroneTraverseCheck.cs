using System.Numerics;
using PlanetaryExpeditions;
internal static class DroneTraverseCheck
{
    internal static void Run(Action<string,bool,string> check,string terrain,string assets)
    {
        var stage=TerrainTile.Load(terrain).GroundLevelStage();
        var robots=new RobotPilot(assets,stage);
        (DroneFlight,VirtualRobotControl) Setup()
        {
            var drone=robots.CreateDrone(stage)!;
            var control=new VirtualRobotControl(null,drone,()=>{},()=>{});
            if(!drone.Launch())throw new InvalidOperationException("native virtual launch");
            check("refuse ground-level route",drone.PlanTraverse(90,20) is null,"takeoff not yet complete");
            for(int i=0;i<420;i++)drone.Update(1f/120,default);
            return(drone,control);
        }
        var (flight,controller)=Setup();var (again,other)=Setup();
        var chosen=Enumerable.Range(0,12).Select(x=>flight.PlanTraverse(x*30,500)).Where(p=>p is not null).OrderByDescending(p=>p!.PlannedDistanceM).First()!;
        check("requested mountain distance safely capped",chosen.RequestedDistanceM==500&&chosen.PlannedDistanceM is >=10 and <=25, $"heading {chosen.HeadingDegrees}°, planned {chosen.PlannedDistanceM}m, {chosen.Limit}");
        var start=flight.Position;
        var command=controller.Command("drone-traverse",true,true,heading:chosen.HeadingDegrees,distance:500);
        check("continuous scenic traversal arms",command.Status=="APPLIED"&&controller.ActivePulse,"one pulse owner");
        _=other.Command("drone-traverse",true,true,heading:chosen.HeadingDegrees,distance:500);
        check("overlapping movement refused",controller.Command("drone-fly",true,true,forward:1,ticks:120).Status=="REFUSED","one owner retained");
        bool identity=true;var longest=0f;var last=flight.Position;int ticks=0;
        while(controller.ActivePulse&&ticks<1900)
        {
            controller.UpdateDrone(1f/120,default,true,false);other.UpdateDrone(1f/120,default,true,false);ticks++;
            identity &= flight.Position==again.Position&&flight.Yaw==again.Yaw&&flight.Mode==again.Mode;
            longest=Math.Max(longest,Vector3.Distance(last,flight.Position));last=flight.Position;
        }
        var receipt=controller.Observe();var t=receipt.Traverse!;var pulse=receipt.Pulse!;
        check("actual native goal reached, not mere command ack",t.State=="COMPLETED"&&t.RemainingDistanceM<.30f&&pulse.HorizontalDeltaM>chosen.PlannedDistanceM-.30f,
            $"actual motion {pulse.HorizontalDeltaM:F3}m; remaining {t.RemainingDistanceM:F3}m/{chosen.PlannedDistanceM}m; {t.State}; ticks {ticks}; max step {longest:F4}m");
        check("actual trajectory deterministic",identity,"same native source/inputs across two simulations");
        check("still inside original radius",Vector2.Distance(new(flight.Position.X,flight.Position.Z),new(1.7f,3.4f))<DroneFlight.Radius,"no radius expansion");
        var settled=flight.Position;
        for(int i=0;i<600;i++)controller.UpdateDrone(1f/120,default,true,false);
        t=controller.Observe().Traverse!;
        check("bounded stationary manual hold instead of automatic circle",flight.Mode==DroneFlight.FlightMode.Manual&&Vector3.Distance(settled,flight.Position)<.25f&&t.HoldSecondsRemaining is >14 and <16,
            $"5s hold displacement {Vector3.Distance(settled,flight.Position):F4}m");
        controller.UpdateDrone(1f/120,new DroneFlight.Stick(0,0,1,0),true,true);
        check("local controls cancel hold",controller.Observe().Traverse!.HoldSecondsRemaining==0,"existing control priority");
        controller.Command("drone-land",true,true);
        check("existing landing retained",flight.Mode==DroneFlight.FlightMode.Landing,"same virtual landing action");
        var (blocked,blockControl)=Setup();
        _=blockControl.Command("drone-traverse",true,true,heading:chosen.HeadingDegrees,distance:20);
        blocked.Ground=(_,_)=>null;
        blockControl.UpdateDrone(1f/60,default,true,false);
        check("unsupported ground stops route",blockControl.Observe().Traverse!.State.StartsWith("BLOCKED")&&!blockControl.ActivePulse,"guard preserved, no extrapolation");
        var (expired,expireControl)=Setup();
        _=expireControl.Command("drone-traverse",true,true,heading:chosen.HeadingDegrees,distance:5);
        for(int i=0;i<1900&&expireControl.ActivePulse;i++)expireControl.UpdateDrone(1f/120,default,true,false);
        for(int i=0;i<2450;i++)expireControl.UpdateDrone(1f/120,default,true,false);
        check("hold expiry requests existing virtual landing",expired.Mode is DroneFlight.FlightMode.Landing or DroneFlight.FlightMode.Parked&&expireControl.Observe().Traverse!.State=="HOLD_EXPIRED_LANDING","no indefinite remote hold");
    }
}
