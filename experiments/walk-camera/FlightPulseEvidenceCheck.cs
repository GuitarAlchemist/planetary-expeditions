using System.Numerics;
using PlanetaryExpeditions;

internal static class FlightPulseEvidenceCheck
{
    internal static void Run(Action<string,bool,string> check,string terrain)
    {
        var ground=TerrainTile.Load(terrain).GroundLevelStage().Ground!;
        // Controlled recreation of the reported gate geometry, not a replay of live velocity or time.
        var rover=new Vector3(-2.2f,.038764264f,4.400002f);
        var near=Vector2.Normalize(new Vector2(-.4662705f-rover.X,3.6227102f-rover.Z))*1.90002f;
        var pos=new Vector3(rover.X+near.X,2.30f,rover.Z+near.Y);
        var flight=new DroneFlight(pos,rover,ground){RoverPositionAtLaunch=()=>rover};
        var control=new VirtualRobotControl(null,flight,()=>{},()=>{});
        check("virtual launch just outside original keepout",control.Command("drone-launch",true,true).Status=="APPLIED","native terrain");
        check("turn pulse",control.Command("drone-fly",true,false,turn:-1,ticks:61).Status=="APPLIED","yaw near -0.76");
        for(int i=0;i<61;i++)control.UpdateDrone(1f/120,default,true,false);
        check("controlled heading",Math.Abs(flight.Yaw-(-.7625f))<.001f,"no yaw injection");
        var before=flight.Position;
        control.Command("drone-fly",true,false,forward:1,ticks:120);
        for(int i=0;i<60;i++)control.UpdateDrone(1f/120,default,true,false);
        var active=control.Observe().Pulse!;
        check("halfway blocked impulse explicitly observable",active is {State:"RUNNING",Tick:60,Outcome:"NO_HORIZONTAL_MOTION"}&&active.Limits.GetValueOrDefault("RoverKeepOut")==60,"actual first low-altitude keepout branch");
        for(int i=0;i<60;i++)control.UpdateDrone(1f/120,default,true,false);
        var blocked=control.Observe().Pulse!;
        check("ticks completed is not flight travelled",blocked is {State:"COMPLETED",Tick:120,Outcome:"NO_HORIZONTAL_MOTION",HorizontalTravelM:<.001f}&&
            blocked.Limits.GetValueOrDefault("RoverKeepOut")==120&&Vector3.Distance(before,flight.Position)<.001f,"controlled guard recreation, 120/120 blocks");
        control.Command("drone-fly",true,false,side:1,ticks:120);
        for(int i=0;i<120;i++)control.UpdateDrone(1f/120,default,true,false);
        var moved=control.Observe().Pulse!;
        check("right impulse safely out of keepout",moved is {State:"COMPLETED",Tick:120,Outcome:"HORIZONTAL_MOTION",HorizontalTravelM:>.4f}&&
            moved.Limits.GetValueOrDefault("RoverKeepOut")==0,$"actual travelled {moved.HorizontalTravelM:F3}m");
        for(int i=0;i<240;i++)control.UpdateDrone(1f/120,default,true,false);
        var later=control.Observe();
        check("terminal commanded pose frozen across survey handover",later.Pulse!.LastCommandPositionM.SequenceEqual(moved.LastCommandPositionM)&&
            later.Pulse.HorizontalTravelM==moved.HorizontalTravelM&&!later.Ingenuity!.PositionM.SequenceEqual(moved.LastCommandPositionM),"current actor differs from pulse end");
        // Recreate the other reported live pose. Above the envelope, W must travel towards
        // the rover instead of meeting the old infinite vertical cylinder. No position writes.
        var liveRover=new Vector3(-2.2f,.03f,3.4f);
        var liveNear=Vector2.Normalize(new Vector2(-.3244f-liveRover.X,3.7035f-liveRover.Z))*1.90002f;
        var high=new DroneFlight(new(liveRover.X+liveNear.X,14.01f,liveRover.Z+liveNear.Y),liveRover,(_,_)=>0f);
        var highControl=new VirtualRobotControl(null,high,()=>{},()=>{});
        check("high reported pose launches",high.Launch(),"virtual fixture starts at the reported clearance");
        for(int i=0;i<65;i++)high.Update(1f/120,new DroneFlight.Stick(0,0,0,-1));
        var highBefore=high.Position;
        for(int i=0;i<90;i++)high.Update(1f/120,new DroneFlight.Stick(1,0,0,0));
        var delta=Vector2.Distance(new(highBefore.X,highBefore.Z),new(high.Position.X,high.Position.Z));
        check("W crosses old horizontal keepout at 14 m",delta>1.2f&&high.HorizontalSpeedMps>2f&&
            Vector2.Distance(new(high.Position.X,high.Position.Z),new(liveRover.X,liveRover.Z))<1.9f,
            FormattableString.Invariant($"actual travel {delta:F3}m; speed {high.HorizontalSpeedMps:F3}m/s"));
        check("local and remote landing refuse above rover",!high.Land()&&highControl.Command("drone-land",true,true).Status=="REFUSED"&&high.Mode!=DroneFlight.FlightMode.Landing,
            "pilot must clear rover footprint before landing");
        for(int i=0;i<1800;i++)high.Update(1f/120,new DroneFlight.Stick(0,0,-1,0));
        check("descending above rover clamps to envelope",high.Position.Y>=liveRover.Y+DroneFlight.MinimumRoverClearanceHeight-1e-5f&&
            high.Position.Y<liveRover.Y+DroneFlight.MinimumRoverClearanceHeight+.01f&&
            high.LastMotionLimit.HasFlag(DroneFlight.MotionLimit.RoverKeepOut)&&high.HorizontalSpeedMps==0,
            FormattableString.Invariant($"held y={high.Position.Y:F3}m; actual horizontal speed {high.HorizontalSpeedMps:F3}m/s"));
        for(int i=0;i<240;i++)high.Update(1f/120,new DroneFlight.Stick(-1,0,0,0));
        check("exit footprint then land",high.Land(),"existing landing resumes outside the virtual envelope");
        for(int i=0;i<900;i++)high.Update(1f/120,default);
        check("landed speed zero",high.Mode==DroneFlight.FlightMode.Parked&&high.HorizontalSpeedMps==0,"no synthetic speed after parking");
    }
}
