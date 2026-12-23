using System.Globalization;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

internal static partial class Program
{
    /// <summary>
    /// Fixed views at Jezero and on both moons, with the sun put in chosen places: in the open, moved, behind the eye,
    /// behind Mars and out again. Run it with the disc off and on; experiments/solar-disc/check.go compares the two.
    /// The suns are test positions, not the sky of a date.
    /// </summary>
    private static void RunSolarDiscSmoke(VulkanRenderer renderer,Stage stage,LandingMarker marker,string directory)
    {
        using var table=new StreamWriter(Path.Combine(directory,"solar-disc-expected.csv"));
        table.WriteLine("picture,seen,x,y,narrow,wide,sun_az,sun_el,look_az,look_el,eye_x,eye_y,eye_z,fov_radians,width,height,ground_witness_m");

        // Seen: yes, no, or open when only the edge of something decides and the picture has to be looked at.
        void Capture(Stage scene,string name,LightingSettings look,LightingSettings sun,string seen)
        {
            var camera=new WalkCamera(scene);
            camera.SetView(camera.Eye,camera.Eye+Geometry.SunDirection(look));
            // A local elevation below 0 is not necessarily below an irregular moon's horizon. Prove the
            // ray actually enters measured collision ground before treating this as a required hidden view.
            float witness=0;
            if (name.EndsWith("-below-ground",StringComparison.Ordinal))
            {
                var direction=Geometry.SunDirection(sun);
                witness=Enumerable.Range(1,200).Select(i=>i*.05f).FirstOrDefault(distance=>{
                    var point=camera.Eye+direction*distance;
                    return scene.Ground?.Invoke(point.X,-point.Z) is { } h && h-point.Y>.25f;
                });
                if (witness<=0) throw new InvalidDataException($"No independent near-ground sun occlusion at {name}.");
                Console.WriteLine(FormattableString.Invariant($"SOLAR GROUND-WITNESS {name}: center ray at {witness:F2} m at least 0.25 m inside collision ground."));
            }
            if(!renderer.DrawFrame(ViewProjection(scene,camera,renderer.Size),DistantViewProjection(scene,camera,renderer.Size),
                Geometry.SunView(sun,scene.ShadowCenter,scene.ShadowRadius),Path.Combine(directory,name+".png")))
                throw new InvalidOperationException($"Cannot capture solar disc view {name}.");
            var at=SolarDisc.Screen(sun,camera.Direction,scene.FieldOfView,renderer.Size.Width,renderer.Size.Height) ?? default;
            table.WriteLine(string.Create(CultureInfo.InvariantCulture,$"{name},{seen},{at.X:F3},{at.Y:F3},{at.Narrow:F3},{at.Wide:F3},{sun.Azimuth:R},{sun.Elevation:R},{look.Azimuth:R},{look.Elevation:R},{camera.Eye.X:R},{camera.Eye.Y:R},{camera.Eye.Z:R},{scene.FieldOfView:R},{renderer.Size.Width},{renderer.Size.Height},{witness:R}"));
        }

        var west=new LightingSettings(280,20);
        Capture(stage,"jezero-clear",west,west,"yes");
        Capture(stage,"jezero-moved",west,new(284,23),"yes");
        Capture(stage,"jezero-behind-eye",west,new(100,20),"no");
        Capture(stage,"jezero-low",new(280,3),new(280,2),"open"); // hills may reach this high
        Capture(stage,"jezero-set",new(280,0),new(280,-5),"no");

        foreach(var key in Enum.GetValues<MoonDestinationPilot.Destination>())
        {
            var scene=MoonDestinationPilot.Create(key);
            renderer.SelectMoonDestination(key,scene.BuildMesh(marker));
            var moon=key.ToString().ToLowerInvariant();

            // Mars stands due north, 22 degrees up. This azimuth at the same height is on its edge.
            const double marsHeight=22;
            var (sin,cos)=Math.SinCos(double.DegreesToRadians(marsHeight));
            var halfMars=double.DegreesToRadians(MoonDestinationPilot.AngularDiameterDegrees(key)/2);
            var edge=double.RadiansToDegrees(Math.Acos((Math.Cos(halfMars)-(sin*sin))/(cos*cos)));
            var look=new LightingSettings(edge,marsHeight);
            var open=new LightingSettings(edge+8,marsHeight);
            Capture(scene,moon+"-clear",look,open,"yes");
            Capture(scene,moon+"-mars-edge",look,look,"open");
            Capture(scene,moon+"-behind-mars",look,new(0,marsHeight),"no");
            Capture(scene,moon+"-returned",look,open,"yes");
            Capture(scene,moon+"-below-ground",new(60,-40),new(60,-40),"no");
        }

        renderer.SelectMoonDestination(null);
        Capture(stage,"jezero-returned",west,west,"yes");
        Console.WriteLine($"SOLAR DISC SMOKE done; expected places in {Path.Combine(directory,"solar-disc-expected.csv")}");
    }
}
