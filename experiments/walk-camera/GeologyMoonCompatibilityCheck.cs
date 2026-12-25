using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using PlanetaryExpeditions;
using PlanetaryExpeditions.SceneReload;

internal static class GeologyMoonCompatibilityCheck
{
    internal static void Run(Action<string,bool,string> check,string fixture,string shapes)
    {
        var previous=Environment.GetEnvironmentVariable(GeologyPockets.Variable);
        var previousShape=Environment.GetEnvironmentVariable("PLANETARY_MOON_SHAPES");
        try
        {
            Environment.SetEnvironmentVariable("PLANETARY_MOON_SHAPES",shapes);
            Environment.SetEnvironmentVariable(GeologyPockets.Variable,null);
            var sky=MoonSky.Load(fixture);
            var skyOff=MeasuredMoonShapes.Build(shapes,sky);var billboardOff=sky.Geometry();
            Environment.SetEnvironmentVariable(GeologyPockets.Variable,"1");
            var skyOn=MoonSky.Load(fixture);
            check("geology sky co-existence, actual cached two-moon sample",sky.Moons.All(m=>m.Elevation>0)&&sky.Utc==skyOn.Utc&&sky.Moons.SequenceEqual(skyOn.Moons)&&skyOff.Length>100&&skyOff.SequenceEqual(MeasuredMoonShapes.Build(shapes,skyOn))&&billboardOff.SequenceEqual(skyOn.Geometry()),$"{skyOff.Length} measured sky vertices; {sky.Utc:O}; exact geometry and directions");
            var marker=new LandingMarker(0,0);
            foreach(var world in Enum.GetValues<MoonDestinationPilot.Destination>())
            {
                Environment.SetEnvironmentVariable(GeologyPockets.Variable,null);
                var off=MoonDestinationPilot.Create(world);var g0=off.BuildMesh(marker);
                var contacts0=new[]{Vector2.Zero,new Vector2(10,15),new Vector2(-8,25)}.Select(p=>off.Ground!(p.X,p.Y)).ToArray();
                Environment.SetEnvironmentVariable(GeologyPockets.Variable,"1");
                var on=MoonDestinationPilot.Create(world);var g1=on.BuildMesh(marker);
                var contacts1=new[]{Vector2.Zero,new Vector2(10,15),new Vector2(-8,25)}.Select(p=>on.Ground!(p.X,p.Y)).ToArray();
                check("geology does not modify native moon destination "+world,g0.Vertices.Length>100&&g0.Vertices.SequenceEqual(g1.Vertices)&&g0.Painted==g1.Painted&&off.Eye==on.Eye&&off.Target==on.Target&&contacts0.SequenceEqual(contacts1),$"{g0.Vertices.Length} vertices, all mesh/material ranges, camera and sampled contacts exact");
                Console.WriteLine($"MOON_MESH_SHA256 {world} {Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(g0.Vertices.AsSpan())))}");
            }
        }
        finally{Environment.SetEnvironmentVariable(GeologyPockets.Variable,previous);Environment.SetEnvironmentVariable("PLANETARY_MOON_SHAPES",previousShape);}
    }
}
