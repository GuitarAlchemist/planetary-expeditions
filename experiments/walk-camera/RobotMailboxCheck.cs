using System.Numerics;
using PlanetaryExpeditions;

internal static class RobotMailboxCheck
{
    // Bounded CPU counterpart for the actual file writer, no Vulkan or devices.
    internal static void Listen(string directory,string terrain,string assets)
    {
        var stage=TerrainTile.Load(terrain).GroundLevelStage();var robots=new RobotPilot(assets,stage);
        var camera=new WalkCamera(stage);var drone=robots.CreateDrone(stage)!;var rover=robots.CreateRoverDrive(stage,drone)!;
        drone.RoverPositionAtLaunch=()=>rover.Position;
        var control=new VirtualRobotControl(rover,drone,()=>rover.Enter(new(camera.Eye,camera.Target)),()=>{var old=rover.Leave();camera.SetView(old.Eye,old.Target);});
        var mailbox=SceneCommandMailbox.Start(directory);
        var stopwatch=System.Diagnostics.Stopwatch.StartNew();double last=0;
        while(stopwatch.Elapsed.TotalSeconds<20&&!mailbox.Disabled)
        {
            double now=stopwatch.Elapsed.TotalSeconds;float dt=(float)(now-last);last=now;
            if(mailbox.Poll(camera,!rover.Active&&!drone.Active,"Mars",1,rover.Position,drone.Position,control,true,!rover.Active&&!drone.Active) is {} r)
                Console.WriteLine($"{r.Id} {r.Status}, {r.Robots?.Pulse?.State}, {r.RobotsAfterSha256}");
            if(rover.Active)control.UpdateRover(dt,default,true,false);
            if(drone.Active)control.UpdateDrone(dt,default,true,false);
            Thread.Sleep(20);
        }
    }
    internal static void Run(Action<string,bool,string> check,string folder,string terrain,string robotAssets)
    {
        var stage=TerrainTile.Load(terrain).GroundLevelStage();
        var robots=new RobotPilot(robotAssets,stage);
        var camera=new WalkCamera(robots.View(stage,"pair"));
        var drone=robots.CreateDrone(stage)!;
        var rover=robots.CreateRoverDrive(stage,drone)!;
        drone.RoverPositionAtLaunch=()=>rover.Position;
        int entered=0,left=0;
        var remote=new VirtualRobotControl(rover,drone,()=>{entered++;rover.Enter(new(camera.Eye,camera.Target));},()=>{left++;var pose=rover.Leave();camera.SetView(pose.Eye,pose.Target);});
        var dir=Directory.CreateDirectory(Path.Combine(folder,"robots-"+Guid.NewGuid().ToString("N"))).FullName;
        var box=SceneCommandMailbox.Start(dir);
        int id=1;
        SceneCommandMailbox.Receipt Send(string name,string more="",bool allow=true,bool enter=true,bool consume=true)
        {
            File.WriteAllText(Path.Combine(dir,"command.json"),$"{{\"schema\":1,\"session\":\"{box.Session}\",\"id\":{id},\"action\":\"{name}\"{more}}}");
            var r=box.Poll(camera,!rover.Active&&!drone.Active,"Mars",1,rover.Position,drone.Position,remote,allow,enter)!;
            if(consume)id++;
            return r;
        }
        var r=Send("rover-drive",",\"forward\":1,\"turn\":0,\"ticks\":121",consume:false);
        check("rover one pulse bounds strict",r.Status=="REJECTED"&&r.NextId==1&&!rover.Active,"no actor movement");
        r=Send("rover-enter",allow:false);
        check("local user beats vehicle enter",r.Status=="REFUSED"&&entered==0,"no mode switch");
        r=Send("rover-enter");check("existing rover entry callback",r.Status=="APPLIED"&&entered==1&&rover.Active&&r.Robots?.Rover?.Mode=="DRIVING","virtual mode only");
        r=Send("drone-launch",enter:false);
        check("rover and drone exclusive",r.Status=="REFUSED"&&!drone.Active,"no concurrent vehicle");
        var start=rover.Position;
        r=Send("rover-drive",",\"forward\":1,\"turn\":0,\"ticks\":60");
        check("arm rover pulse without teleport",r.Status=="APPLIED"&&r.Robots?.Pulse is {Kind:"rover",State:"RUNNING",Tick:0,TotalTicks:60}&&rover.Position==start,"latched finite virtual control");
        r=Send("rover-drive",",\"forward\":-1,\"turn\":0,\"ticks\":60");
        check("reject overlapping rover pulse",r.Status=="REFUSED","single owner");
        long ticksBefore=rover.Ticks;
        for(int i=0;i<60;i++)remote.UpdateRover(1f/60,default,true,false);
        r=Send("status");float travel=Vector3.Distance(start,rover.Position);
        check("real Jezero rover bounded control",r.Robots?.Pulse is {State:"COMPLETED",Tick:60,TotalTicks:60}&&rover.Ticks-ticksBefore==60&&travel is >.49f and <.51f,$"actual mesh contact, distance {travel:F3} m");
        var parked=rover.Position;remote.UpdateRover(.1f,default,true,false);
        check("expired rover pulse releases sticks",rover.Position==parked,"no lingering drive");
        r=Send("rover-drive",",\"forward\":1,\"turn\":0,\"ticks\":60");
        var ground=rover.Ground;rover.Ground=(_,_)=>null;
        remote.UpdateRover(.1f,default,true,false);rover.Ground=ground;
        r=Send("status");
        check("rover unknown-ground blocks remote pulse",r.Robots?.Pulse is {State:"BLOCKED_UnknownGround",Tick:1}&&rover.Position==parked,"existing six-wheel/ground gate");
        r=Send("rover-drive",",\"forward\":1,\"turn\":0,\"ticks\":60");
        remote.UpdateRover(.1f,default,false,true);
        r=Send("status");check("local input cancels rover pulse",r.Robots?.Pulse is {State:"LOCAL_STOP",Tick:0}&&rover.Position==parked,"no remote override");
        r=Send("rover-leave");check("existing rover exit callback",r.Status=="APPLIED"&&left==1&&!rover.Active&&camera.Eye==robots.View(stage,"pair").Eye,"walk restored");
        var droneStart=drone.Position;
        r=Send("drone-launch");check("existing Ingenuity launch",r.Status=="APPLIED"&&drone.Active&&drone.Mode==DroneFlight.FlightMode.Survey,"virtual takeoff");
        r=Send("rover-enter",enter:false);check("active drone refuses rover",r.Status=="REFUSED"&&!rover.Active,"mutual exclusion");
        for(int i=0;i<360;i++)remote.UpdateDrone(1f/120,default,true,false);
        check("real native support virtual liftoff",drone.Position.Y>droneStart.Y+.5f,"existing vertical clearance");
        r=Send("drone-fly",",\"forward\":1,\"side\":0,\"up\":0,\"turn\":0,\"ticks\":241",consume:false);
        check("drone pulse bounds",r.Status=="REJECTED"&&r.NextId==id,"no long stick");
        var droneBefore=drone.Position;
        r=Send("drone-fly",",\"forward\":1,\"side\":0,\"up\":0,\"turn\":0,\"ticks\":120");
        check("arm virtual flight pulse",r.Status=="APPLIED"&&r.Robots?.Pulse is {Kind:"drone",Tick:0,State:"RUNNING"}&&r.RobotsBeforeSha256!=r.RobotsAfterSha256,"actual state hash, no frame claim");
        for(int i=0;i<60;i++)remote.UpdateDrone(1f/60,default,true,false);
        r=Send("status");
        float flown=Vector3.Distance(droneBefore,drone.Position);
        check("bounded actual Jezero virtual flight",r.Robots?.Pulse is {State:"COMPLETED",Tick:120,TotalTicks:120}&&flown is >.1f and <4&&drone.Mode==DroneFlight.FlightMode.Manual,$"real simulated position delta {flown:F3}m, no boost");
        r=Send("drone-view",",\"view\":\"onboard\"");check("onboard actual view",r.Status=="APPLIED"&&drone.Onboard,"existing camera");
        r=Send("drone-view",",\"view\":\"onboard\"");check("view is idempotent",r.Status=="APPLIED"&&drone.Onboard,"not toggle on replay");
        r=Send("drone-fly",",\"forward\":0,\"side\":1,\"up\":0,\"turn\":0,\"ticks\":120");
        remote.UpdateDrone(.05f,default,false,true);
        r=Send("status");check("local input cancels drone pulse",r.Robots?.Pulse is {State:"LOCAL_STOP",Tick:0},"no persistent remote stick");
        r=Send("drone-land");
        check("over-rover landing refused by real-geometry envelope",r.Status=="REFUSED"&&drone.Mode!=DroneFlight.FlightMode.Landing,"move clear first; no vertical landing through rover");
        var away=new Vector2(drone.Position.X-rover.Position.X,drone.Position.Z-rover.Position.Z);
        var bearing=(float.RadiansToDegrees(MathF.Atan2(away.X,-away.Y))+360f)%360f;
        r=Send("drone-traverse",FormattableString.Invariant($",\"heading_degrees\":{bearing},\"distance_m\":5"));
        check("bounded virtual escape armed from real rover envelope",r.Status=="APPLIED","move horizontally before landing");
        for(int i=0;i<1800&&remote.ActivePulse;i++)remote.UpdateDrone(1f/120,default,true,false);
        r=Send("status");check("bounded escape actually completed",r.Robots?.Traverse is {State:"COMPLETED"},"not mere command acknowledgement");
        r=Send("drone-land");check("landing command existing state",r.Status=="APPLIED"&&drone.Mode==DroneFlight.FlightMode.Landing,"virtual land after clearing rover footprint");
        for(int i=0;i<1200&&drone.Active;i++)remote.UpdateDrone(1f/120,default,true,false);
        r=Send("status");
        check("actual simulated landing completed",!drone.Active&&r.Robots?.Ingenuity?.Mode=="PARKED"&&r.FrameStatus=="NOT_MEASURED","no physical vehicle, CPU evidence only");
        Console.WriteLine("VIRTUAL ROBOT MAILBOX evidence: "+dir);
    }
}
