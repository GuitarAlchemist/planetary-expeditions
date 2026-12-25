using System;
using System.Collections.Generic;
using System.Numerics;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

/// <summary>
/// Optional illustrative places on the moons, on their measured shape; not surveyed landing sites. Mars is shown where it
/// can be seen, at its real apparent size but not in its real direction.
/// </summary>
internal static class MoonDestinationPilot
{
    internal enum Destination { Phobos, Deimos }

    private const float MarsRadiusKm = 3389.5f;
    private const float DisplayDistance = 40_000f; // behind the whole moon
    private static readonly Vector3 Eye = new(0, WalkCamera.EyeHeight, 0);

    internal static double AngularDiameterDegrees(Destination moon)
    {
        // Mean orbital semimajor axis; approximate observer as moon-center.
        double rangeKm = moon switch { Destination.Phobos => 9375, Destination.Deimos => 23457,
            _ => throw new ArgumentOutOfRangeException(nameof(moon)) };
        return 2 * Math.Asin(MarsRadiusKm / rangeKm) * 180 / Math.PI;
    }

    /// <summary>Mean surface gravity in m/s2: GM / mean radius squared, as if the moon were a sphere.</summary>
    internal static float Gravity(Destination moon) => moon == Destination.Phobos ? 0.005773f : 0.002503f;

    /// <summary>High from the south-east, or with PLANETARY_MOON_LOW_SUN=1 grazing from the east, to judge relief by its shadows.</summary>
    internal static readonly LightingSettings Sun =
        Environment.GetEnvironmentVariable("PLANETARY_MOON_LOW_SUN") == "1" ? new(100, 12) : new(138, 38);

    internal static MoonGround Ground(Destination moon, string shapes, MoonRegolith? regolith = null) =>
        new(MoonShape.Load(shapes, moon == Destination.Phobos ? 401 : 402), Seed(moon), regolith,
            smoothMeasuredNormals: MoonGround.SelectSmoothNormals(moon == Destination.Deimos, Environment.GetEnvironmentVariable(MoonGround.SmoothNormalsVariable)),
            surveyShading: MoonGround.SelectSurveyShading(moon == Destination.Deimos, Environment.GetEnvironmentVariable(MoonGround.SurveyShadingVariable)), surfaceStyle:MoonSurfaceStyle.Enabled);

    private static uint Seed(Destination moon) => moon == Destination.Phobos ? 401u : 402u;

    /// <summary>The made-up craters and blocks, only when asked for with PLANETARY_MOON_REGOLITH=1.</summary>
    private static MoonRegolith? Regolith(Destination moon) => Environment.GetEnvironmentVariable("PLANETARY_MOON_REGOLITH") == "1"
        ? new(moon == Destination.Phobos ? RegolithStyle.Phobos : RegolithStyle.Deimos, Seed(moon), MoonSurfaceStyle.Enabled) : null;

    /// <summary>Fails if the measured shape is missing or not the expected one: there is no made-up ground to fall back to.</summary>
    internal static Stage Create(Destination moon)
    {
        var shapes = Environment.GetEnvironmentVariable("PLANETARY_MOON_SHAPES");
        if (string.IsNullOrWhiteSpace(shapes)) throw new InvalidDataException("set PLANETARY_MOON_SHAPES to the measured moon shapes");
        var regolith = Regolith(moon);
        var ground = Ground(moon, shapes, regolith);
        var eye = Eye with { Y = (ground.Height(0, 0) ?? throw new InvalidDataException("no ground at the chosen place")) + WalkCamera.EyeHeight };
        var (sin, cos) = MathF.SinCos(22 * MathF.PI / 180);
        var direction = new Vector3(0, sin, -cos);
        var (rise, level) = MathF.SinCos(12 * MathF.PI / 180); // looks lower than Mars, to open on the ground too
        var image=MarsGlobeTexture.FromEnvironment();
        if(SpaceSky.MarsEnabled && image is null)throw new InvalidDataException("PLANETARY_MARS_DISC=1 requires the pinned PLANETARY_MARS_TEXTURE cache");
        return new Stage($"Planetary Expeditions - {moon} viewpoint (illustrative)",
            eye, eye + new Vector3(0, rise, -level), 60_000, Vector3.Zero, 150, _ => Build(moon, direction,image,ground,regolith),
            Ground: ground.Height, FieldOfView: MathF.PI / 3, Gravity: Gravity(moon));
    }

    private static StageMesh Build(Destination moon, Vector3 direction,MarsGlobeTexture? image,MoonGround ground,MoonRegolith? regolith)
    {
        var mesh = new List<Vertex>();
        ground.AddTo(mesh);
        if (regolith is not null)
        {
            var before = mesh.Count;
            var blocks = regolith.AddBlocks(mesh, ground.Height);
            Console.WriteLine($"MOON REGOLITH {moon}: {regolith.Craters.Count} made-up craters in the ground, {blocks.Count} made-up blocks; {before / 3} + {(mesh.Count - before) / 3} triangles");
        }
        var surfaceCount=mesh.Count;
        if(SpaceSky.MarsEnabled)return new([..mesh],painted:surfaceCount); // The analytic disk has its own sky pass.
        var center = Eye + DisplayDistance * direction;
        var radius = DisplayDistance * MathF.Sin((float)(AngularDiameterDegrees(moon) * Math.PI / 360));
        int bands=image is null?40:140,sectors=image is null?80:280;
        Vertex Sample(int i,int j)
        {
            float lat = MathF.PI * (i/(float)bands - .5f), lon=2*MathF.PI*(j%sectors)/(float)sectors;
            var n = new Vector3(MathF.Cos(lat)*MathF.Cos(lon),MathF.Sin(lat),MathF.Cos(lat)*MathF.Sin(lon));
            var baseColor = new Vector3(.63f,.26f,.14f);
            float pattern = .82f + .12f*MathF.Sin(9*n.X+3*MathF.Sin(7*n.Z))*MathF.Sin(6*n.Y-4*n.Z);
            var color = Vector3.Lerp(baseColor*pattern, new Vector3(.8f,.70f,.60f), .55f*MathF.Pow(MathF.Abs(n.Y),16));
            return new(center+radius*n,n,image?.Sample(n) ?? color);
        }
        for(int i=0;i<bands;i++)
        for(int j=0;j<sectors;j++)
        {
            var a=Sample(i,j); var b=Sample(i,j+1); var c=Sample(i+1,j); var d=Sample(i+1,j+1);
            if(i>0){mesh.Add(a);mesh.Add(c);mesh.Add(b);}
            if(i<bands-1){mesh.Add(b);mesh.Add(c);mesh.Add(d);}
        }
        return new([..mesh],painted:surfaceCount); // Never apply the regolith material to the legacy Mars globe.
    }
}
