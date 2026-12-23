using System.Numerics;

namespace PlanetaryExpeditions;

// Disposable QA exporter for the separate GPU ray query and raster comparisons.
internal static class RockRayExport
{
    public static void Write(string folder,List<Vertex> mesh,int rockStart,Func<float,float,float?> ground)
    {
        using (var data = new BinaryWriter(File.Create(Path.Combine(folder,"rock-triangles.f32"))))
            for (int i=rockStart;i<mesh.Count;i++)
            {
                var position=mesh[i].Position;
                data.Write(position.X);data.Write(position.Y);data.Write(position.Z);
            }
        var origin=new Vector2(4.990911f,-5.155246f);
        var forward=Vector2.Normalize(new(-.7453494f,-.6664091f));
        var sideways=new Vector2(forward.Y,-forward.X);
        const int distanceCount=192,sideCount=160;
        const float nearest=5.5f,nearStep=.10f,sideStart=-8f,sideStep=.10f;
        using var samples=new BinaryWriter(File.Create(Path.Combine(folder,"ground-points.f32")));
        for(int j=0;j<distanceCount;j++)
        for(int i=0;i<sideCount;i++)
        {
            var point=origin+(nearest+j*nearStep)*forward+(sideStart+i*sideStep)*sideways;
            var height=ground(point.X,point.Y)??throw new InvalidDataException("Shadow sample outside HiRISE");
            var world=Geometry.World(point.X,point.Y,height);
            samples.Write(world.X);samples.Write(world.Y);samples.Write(world.Z);samples.Write(0f);
        }
    }
}