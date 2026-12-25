using System.Numerics;
using PlanetaryExpeditions;

internal static class FlightCameraEaseCheck
{
    private static float Angle(Vector3 a,Vector3 b)
    {
        a=Vector3.Normalize(a);b=Vector3.Normalize(b);
        return float.RadiansToDegrees(MathF.Atan2(Vector3.Cross(a,b).Length(),Vector3.Dot(a,b)));
    }
    private static Vector3 Direction(DroneFlight.View x)=>x.Target-x.Eye;
    internal static void Run(Action<string,bool,string> check,string terrain,string assets)
    {
        var center=new Vector3(0,4,0);
        var chase=new DroneFlight.View(new(0,5.5f,3.5f),new(0,4.23f,0));
        var nose=new DroneFlight.View(new(0,4.22f,-.35f),new(0,3.17f,-6.35f));
        DroneFlight.View[] StaticReplay(int hz)
        {
            var rig=new FlightCameraEase();_=rig.Sample(chase,false,center,0,(_,_)=>0,0);
            var shots=new List<DroneFlight.View>();
            for(int i=1;i<=hz*2;i++)
                shots.Add(rig.Sample(nose,true,center,0,(_,_)=>0,1f/hz));
            return [..shots];
        }
        var a=StaticReplay(60);var b=StaticReplay(60);var c=StaticReplay(30);var d=StaticReplay(120);
        check("same input deterministic",a.SequenceEqual(b),"120 fixed display frames");
        check("FOV transitions rather than cuts",a[0].FieldOfViewDegrees is >49 and <50&&a[74].FieldOfViewDegrees>56.99f&&a[^1].FieldOfViewDegrees==57f,"49→57 over 1.25 s");
        var maxArc=0f;var last=chase;
        foreach(var view in a){maxArc=Math.Max(maxArc,Angle(Direction(last),Direction(view)));last=view;}
        check("bounded display angular change",maxArc<FlightCameraEase.MaximumTurnDegreesPerSecond/60+.001f,$"max {maxArc:F4}°/60Hz");
        check("arc does not pass through centre",a.All(x=>Vector3.Distance(x.Eye,center)>=.34f)&&a.Take(60).Any(x=>MathF.Abs(x.Eye.X)>.5f),"lateral orbit, not linear cut");
        var maxFrameEye=0f;var maxFrameFov=0f;var maxFrameAim=0f;
        for(int i=0;i<c.Length;i++)
        {
            maxFrameEye=Math.Max(maxFrameEye,Math.Max(Vector3.Distance(a[i*2+1].Eye,c[i].Eye),Vector3.Distance(d[i*4+3].Eye,c[i].Eye)));
            maxFrameFov=Math.Max(maxFrameFov,MathF.Abs(a[i*2+1].FieldOfViewDegrees!.Value-c[i].FieldOfViewDegrees!.Value));
            maxFrameAim=Math.Max(maxFrameAim,Angle(Direction(a[i*2+1]),Direction(c[i])));
        }
        check("common times 30/60/120Hz static",maxFrameEye<.01f&&maxFrameFov<.0001f&&maxFrameAim<.001f,$"eye {maxFrameEye:E3} m FOV {maxFrameFov:E3}° aim {maxFrameAim:E3}°");
        var occluded=new FlightCameraEase();_=occluded.Sample(chase,false,center,0,(_,_)=>0,0);
        var blocked=occluded.Sample(nose,true,center,0,(x,z)=>MathF.Abs(x)<.0001f?0:null,.1f);
        check("unsupported transition holds previous eye",blocked.Eye==chase.Eye,"no missing ground traversed");
        var turn=FlightCameraEase.Turn(-Vector3.UnitZ,Vector3.UnitZ,1f/60);
        check("antipodal cut remains finite and bounded",float.IsFinite(turn.X)&&Angle(-Vector3.UnitZ,turn)<1.834f,"180° request cannot snap");
        var stage=TerrainTile.Load(terrain).GroundLevelStage();
        var model=new RobotPilot(assets,stage);
        var direct=model.CreateDrone(stage)!;var eased=model.CreateDrone(stage)!;
        if(!direct.Launch()||!eased.Launch())throw new InvalidOperationException("native takeoff");
        var camera=new FlightCameraEase();
        bool identity=true,grounded=true;float maxNative=0,maxNativeEye=0;DroneFlight.View? old=null;
        for(int tick=0;tick<1800;tick++)
        {
            if(tick is 360 or 660 or 940 or 1150){direct.ToggleView();eased.ToggleView();}
            var stick=tick is >=380 and <620?new DroneFlight.Stick(0,1,0,1):tick is >=990 and <1110?new DroneFlight.Stick(0,0,1,-1):default;
            direct.Update(1f/120,stick);eased.Update(1f/120,stick);
            if(tick%2==1)
            {
                _=direct.Camera(1f/60);
                var pose=camera.Sample(eased,1f/60);
                if(old is {} prior){maxNative=Math.Max(maxNative,Angle(Direction(prior),Direction(pose)));maxNativeEye=Math.Max(maxNativeEye,Vector3.Distance(prior.Eye,pose.Eye));}
                old=pose;grounded &= eased.Ground(pose.Eye.X,-pose.Eye.Z) is {} floor&&pose.Eye.Y>=floor+.17f;
            }
            identity&=direct.Position==eased.Position&&direct.Yaw==eased.Yaw&&direct.RotorTime==eased.RotorTime&&direct.Mode==eased.Mode&&direct.LastMotionLimit==eased.LastMotionLimit;
        }
        check("native flight unchanged at all 1800 ticks",identity,"same guarded flight, survey/turn/pulse outcomes; camera only");
        check("native camera angular bound",maxNative<1.84f&&maxNativeEye<=.1501f,$"max {maxNative:F4}° at 60Hz; eye step {maxNativeEye:F4}m");
        check("native camera remains over supported ground",grounded,"same real Jezero terrain");
        camera.Reset();var restart=camera.Sample(eased,1f/60);
        check("reset removes prior flight blend",restart.FieldOfViewDegrees==(eased.Onboard?57:49),"no stale camera across flights");
    }
}
