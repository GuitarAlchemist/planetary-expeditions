using System.Numerics;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

internal static partial class Program
{
    private static readonly LightingSettings DestinationSun=new(138,38);

    private static void RunMoonDestinationSmoke(VulkanRenderer renderer,Stage stage,LightingSettings sun,
        LandingMarker marker,string directory)
    {
        void Capture(Stage scene,LightingSettings light,string name)
        {
            var camera=new WalkCamera(scene);
            if(!renderer.DrawFrame(ViewProjection(scene,camera,renderer.Size),DistantViewProjection(scene,camera,renderer.Size),
                Geometry.SunView(light,scene.ShadowCenter,scene.ShadowRadius),Path.Combine(directory,name+".png")))
                throw new InvalidOperationException($"Cannot capture destination {name}.");
        }
        Capture(stage,sun,"jezero-before");
        foreach(var key in Enum.GetValues<MoonDestinationPilot.Destination>())
        {
            var dest=MoonDestinationPilot.Create(key);
            renderer.SelectMoonDestination(key,dest.BuildMesh(marker));
            Capture(dest,DestinationSun,key.ToString().ToLowerInvariant());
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
