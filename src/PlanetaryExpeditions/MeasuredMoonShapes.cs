using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Indexed NAIF shape data; body axes are oriented for inspection, not solved against UTC.</summary>
internal static class MeasuredMoonShapes
{
    public static Vertex[] Build(string directory,MoonSky sky)
    {
        var mesh=new List<Vertex>();
        foreach(var body in sky.Moons.Where(m=>m.Elevation>0))
        {
            string key=body.Id==401?"phobos":"deimos";
            if(body.RangeKm is < 1000 or > 50000)throw new InvalidDataException($"Invalid range: {key}.");
            var shape=MoonShape.Load(directory,body.Id);
            var toward=body.Direction;
            var axis=MathF.Abs(toward.Y)>.99f?Vector3.UnitZ:Vector3.UnitY;
            var right=Vector3.Normalize(Vector3.Cross(toward,axis));
            var up=Vector3.Normalize(Vector3.Cross(right,toward));
            var angularScale=(float)(shape.RadiusKm/body.RangeKm);
            Vector3 World(Vector3 v)=>right*v.X+up*v.Y-toward*v.Z;
            for(int i=0;i<shape.Triangles.Length;i+=3)
            {
                var a=shape.Corners[shape.Triangles[i]];var b=shape.Corners[shape.Triangles[i+1]];var c=shape.Corners[shape.Triangles[i+2]];
                var n=Vector3.Cross(b-a,c-a);
                if(n.LengthSquared()<1e-22f) continue;
                var normal=Vector3.Normalize(World(n));
                Vertex Point(Vector3 v)=>new(toward+angularScale*World(v),normal,new Vector3(-v.Z,body.Id==401?.52f:.39f,0));
                mesh.Add(Point(a));mesh.Add(Point(b));mesh.Add(Point(c));
            }
            Console.WriteLine($"MOON SHAPE {key} {shape.Triangles.Length/3} measured facets; body orientation illustrative");
        }
        return [..mesh];
    }
}
