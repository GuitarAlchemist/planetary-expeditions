using System.Numerics;
using System.Text.Json;
using PlanetaryExpeditions;

internal static class Sol91Check
{
    internal static void Run(Action<string,bool,string> check,string terrain,string assets,string viewPath)
    {
        var tile=TerrainTile.Load(terrain);var stage=tile.GroundLevelStage();
        var robots=new RobotPilot(assets,stage);
        using var json=JsonDocument.Parse(File.ReadAllBytes(viewPath));
        Vector3 Enu(string name){var v=json.RootElement.GetProperty(name).EnumerateArray().Select(a=>a.GetSingle()).ToArray();return Geometry.World(v[0],v[1],v[2]);}
        var eye=Enu("candidate_camera_enu_m");var camera=new WalkCamera(stage with { Eye=eye,Target=eye+Vector3.Normalize(Enu("candidate_unit_axis_enu")) });
        var start=camera.Eye; var originalTarget=camera.Target;
        var route=LiveCameraCinema.PrepareSol91(camera,tile.GeographicAnchor,robots.CinemaAnchor,robots.IngenuityAnchor);
        check("historical Sol 91 waypoint route",route is not null,"geographic anchor and native ground verified");
        if(route is null) return;
        check("no teleport", route.At(0)==new ExploreView(start,originalTarget),"exact start pose");
        var previous=start; float distance=0,maxStep=0;
        for(int i=1;i<=route.DurationTicks;i++){route.Advance(camera,1f/60,true); var step=Vector3.Distance(previous,camera.Eye);distance+=step;maxStep=Math.Max(maxStep,step);previous=camera.Eye;}
        var loc=tile.GeographicAnchor.Offset(camera.Eye.X,-camera.Eye.Z);
        var goal=LiveCameraCinema.Sol91;
        check("route completes at NASA waypoint",route.State=="COMPLETED"&&Math.Abs(loc.Latitude-goal.Latitude)<1e-6&&Math.Abs(loc.Longitude-goal.Longitude)<1e-6,$"{loc.Latitude:F8} N {loc.Longitude:F8} E; distance {distance:F2}m, max step {maxStep:F3}m; {route.DurationTicks/60f:F1}s");
        check("meaningful continuous movement",distance>20&&maxStep<.12,"no jumps");
        check("wrong local reference refused",LiveCameraCinema.PrepareSol91(new WalkCamera(stage),new(0,0),null,null) is null,"no route to falsely named location");
        var unknown=new WalkCamera(stage with{Eye=start,Target=originalTarget});unknown.Ground=(_,_)=>null;
        check("missing ground refused",LiveCameraCinema.PrepareSol91(unknown,tile.GeographicAnchor,null,null) is null,"no fabricated route");
    }
}