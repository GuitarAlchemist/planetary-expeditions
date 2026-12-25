using System.Numerics;
using PlanetaryExpeditions;
using PlanetaryExpeditions.SceneReload;
internal static class CastMissionCheck
{
    // Explicit disposable CPU runtime, not a renderer or active TV scene.
    internal static void Listen(string mailboxPath,string terrain,string assets,string scenePath)
    {
        var stage=TerrainTile.Load(terrain).GroundLevelStage();
        var robots=new RobotPilot(assets,stage);
        var camera=new WalkCamera(stage);
        camera.SetView(new(-129.27336f,6.6295214f,-20.685272f),new(-131.20404f,6.5597224f,-21.202583f));
        if(camera.Ground!(camera.Eye.X,-camera.Eye.Z) is null)throw new InvalidOperationException("Recorded dunes view outside actual terrain");
        var drone=robots.CreateDrone(stage)!;var rover=robots.CreateRoverDrive(stage,drone)!;
        drone.RoverPositionAtLaunch=()=>rover.Position;
        var control=new VirtualRobotControl(rover,drone,()=>rover.Enter(new(camera.Eye,camera.Target)),()=>{var pose=rover.Leave();camera.SetView(pose.Eye,pose.Target);});
        var reloader=new SceneReloader(scenePath);
        reloader.CheckForChangesAsync().GetAwaiter().GetResult();
        var mailbox=SceneCommandMailbox.Start(mailboxPath,scenePath);
        var timer=System.Diagnostics.Stopwatch.StartNew();double previous=0;
        while(timer.Elapsed.TotalSeconds<40&&!mailbox.Disabled)
        {
            var now=timer.Elapsed.TotalSeconds;var dt=(float)(now-previous);previous=now;
            reloader.CheckForChangesAsync().GetAwaiter().GetResult();
            var sun=reloader.ActiveScene!.Sun;
            if(mailbox.Poll(camera,!rover.Active&&!drone.Active,"Mars",reloader.Revision,rover.Position,drone.Position,control,true,!rover.Active&&!drone.Active,
                sceneContext:new(sun.Azimuth,sun.Elevation,ClusteredRocks.FractalSeed,ClusteredRocks.GravelLayoutSeed)) is {} receipt)
                Console.WriteLine($"{receipt.Id} {receipt.Status} scene={receipt.SceneRevision} {receipt.Robots?.Pulse?.State}");
            if(rover.Active)control.UpdateRover(dt,default,true,false);
            if(drone.Active)control.UpdateDrone(dt,default,true,false);
            Thread.Sleep(20);
        }
    }
}
