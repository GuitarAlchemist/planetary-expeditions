using System.Numerics;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

internal static partial class Program
{
    private static readonly LightingSettings DestinationSun=MoonDestinationPilot.Sun;

    private static void RunMoonDestinationSmoke(VulkanRenderer renderer,Stage stage,LightingSettings sun,
        LandingMarker marker,string directory)
    {
        void Capture(Stage scene,LightingSettings light,string name,WalkCamera? at=null)
        {
            var camera=at ?? new WalkCamera(scene);
            if(!renderer.DrawFrame(ViewProjection(scene,camera,renderer.Size),DistantViewProjection(scene,camera,renderer.Size),
                Geometry.SunView(light,scene.ShadowCenter,scene.ShadowRadius),Path.Combine(directory,name+".png")))
                throw new InvalidOperationException($"Cannot capture destination {name}.");
        }
        var bench = Environment.GetEnvironmentVariable("PLANETARY_MOON_BENCH") == "1";
        Capture(stage,sun,"jezero-before");
        foreach(var key in Enum.GetValues<MoonDestinationPilot.Destination>())
        {
            var load = System.Diagnostics.Stopwatch.StartNew();
            var dest=MoonDestinationPilot.Create(key);
            renderer.SelectMoonDestination(key,dest.BuildMesh(marker));
            var moon=key.ToString().ToLowerInvariant();
            if (bench) Console.WriteLine(FormattableString.Invariant($"MOON BENCH {moon} initial_load_ms={load.Elapsed.TotalMilliseconds:F3}"));
            if (bench)
            {
                var fixedCamera = new WalkCamera(dest);
                fixedCamera.Look(0,-.45f);
                int start = renderer.RenderedFrames;
                for (int i=0;i<240;i++)
                    if (!renderer.DrawFrame(ViewProjection(dest,fixedCamera,renderer.Size),DistantViewProjection(dest,fixedCamera,renderer.Size),Geometry.SunView(DestinationSun,dest.ShadowCenter,dest.ShadowRadius),null))
                        throw new InvalidOperationException("Moon benchmark frame failed.");
                Console.WriteLine($"MOON BENCH {moon} frame_begin={start+60} frame_end_exclusive={renderer.RenderedFrames}");
            }
            Capture(dest,DestinationSun,moon);
            // Look down and around, then walk: the same ground must be under the feet and on screen.
            var walker=new WalkCamera(dest);
            walker.Look(0,-.45f);
            Capture(dest,DestinationSun,moon+"-ground",walker);
            for(int turn=1;turn<4;turn++)
            {
                walker.Look(MathF.PI/2,turn==1?.42f:0);
                Capture(dest,DestinationSun,$"{moon}-turn{turn}",walker);
            }
            walker.Reset();
            walker.Look(0,-.28f);
            for(int i=0;i<300;i++)walker.Walk(1,0,1/30f);
            Capture(dest,DestinationSun,moon+"-walked",walker);
            for(int i=0;i<3000;i++)walker.Walk(1,0,1/30f);
            Capture(dest,DestinationSun,moon+"-edge",walker);
            // From above, across the join between the grid and the measured facets.
            walker.SetView(new(60,90,-60),new(150,-10,-150));
            Capture(dest,DestinationSun,moon+"-join",walker);
            Console.WriteLine(FormattableString.Invariant($"DESTINATION {key} Mars_diameter={MoonDestinationPilot.AngularDiameterDegrees(key):F6} deg"));
        }
        renderer.SelectMoonDestination(null);
        Capture(stage,sun,"jezero-returned");
    }

    private static void RunMoonSkySmoke(VulkanRenderer renderer, Stage stage, LightingSettings sun,
        MoonSky sample, string directory)
    {
        var body=sample.Moons.Single(m=>m.Id==sample.Target);
        if(body.Elevation<=0)throw new InvalidDataException("Selected moon is below Jezero's geometric horizon.");
        foreach(float power in new[]{1f,12f,100f,TelescopePilot.MaximumPower})
        {
            bool scope=power!=1;
            renderer.ShowTelescopeEyepiece(scope);
            float field=TelescopePilot.FieldAtPower(stage.FieldOfView,power);
            var view=stage with { FieldOfView=field,Target=stage.Eye+body.Direction };
            var camera=new WalkCamera(view);
            var viewProjection=ViewProjection(view,camera,renderer.Size,body.Direction);
            var distant=DistantViewProjection(view,camera,renderer.Size,body.Direction);
            var expected=renderer.Size.Height*MathF.Tan(body.AngularRadius)/MathF.Tan(field/2);
            var capture=Path.Combine(directory,FormattableString.Invariant($"moon-{power:0}x.png"));
            if(!renderer.DrawFrame(viewProjection,distant,Geometry.SunView(sun,stage.ShadowCenter,stage.ShadowRadius),capture))
                throw new InvalidOperationException("Lunar capture did not draw.");
            Console.WriteLine(FormattableString.Invariant($"MOON {body.Id} UTC={sample.Utc:O} zoom={power:R} predicted_diameter_px={expected:F4} field={float.RadiansToDegrees(field):F6}"));
        }
    }
}
