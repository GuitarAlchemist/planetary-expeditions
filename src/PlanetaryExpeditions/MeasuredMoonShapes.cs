using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;

namespace PlanetaryExpeditions;

/// <summary>Indexed NAIF shape data; body axes are oriented for inspection, not solved against UTC.</summary>
internal static class MeasuredMoonShapes
{
    private sealed record Payload(string Path,int Bytes,string Sha256);
    private sealed record Model(int NaifBody,int VertexCount,int TriangleCount,double VolumeEquivalentRadiusKm,
        Payload Positions,Payload Triangles);
    private sealed record ShapeManifest(string Schema,Dictionary<string,Model> Bodies);

    public static Vertex[] Build(string directory,MoonSky sky)
    {
        var manifest=JsonSerializer.Deserialize<ShapeManifest>(File.ReadAllText(Path.Combine(directory,"measured-moon-shapes.json")),
            new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? throw new InvalidDataException("Missing measured shape manifest.");
        if(manifest.Schema!="jezero.measured-moon-shapes.v1")throw new InvalidDataException("Unsupported measured shape data.");
        var mesh=new List<Vertex>();
        foreach(var body in sky.Moons.Where(m=>m.Elevation>0))
        {
            string key=body.Id==401?"phobos":"deimos";
            if(!manifest.Bodies.TryGetValue(key,out var model) || model.NaifBody!=body.Id ||
                model.VertexCount is < 100 or > 150_000 || model.TriangleCount is < 100 or > 300_000 ||
                model.VolumeEquivalentRadiusKm is < 4 or > 15 ||
                body.RangeKm is < 1000 or > 50000)
                throw new InvalidDataException($"Invalid measured model or range: {key}.");
            using var xyz=Reader(directory,model.Positions,model.VertexCount*12);
            using var faces=Reader(directory,model.Triangles,model.TriangleCount*12);
            var local=new Vector3[model.VertexCount];
            for(int i=0;i<local.Length;i++)
            {
                Vector3 v=new(xyz.ReadSingle(),xyz.ReadSingle(),xyz.ReadSingle());
                if(!float.IsFinite(v.LengthSquared()) || v.LengthSquared()>4)throw new InvalidDataException($"Invalid measured vertex: {key}.");
                local[i]=v;
            }
            var toward=body.Direction;
            var axis=MathF.Abs(toward.Y)>.99f?Vector3.UnitZ:Vector3.UnitY;
            var right=Vector3.Normalize(Vector3.Cross(toward,axis));
            var up=Vector3.Normalize(Vector3.Cross(right,toward));
            var angularScale=(float)(model.VolumeEquivalentRadiusKm/body.RangeKm);
            uint At()=>faces.ReadUInt32();
            Vector3 World(Vector3 v)=>right*v.X+up*v.Y-toward*v.Z;
            for(int i=0;i<model.TriangleCount;i++)
            {
                uint ia=At(),ib=At(),ic=At();
                if(ia>=local.Length || ib>=local.Length || ic>=local.Length)throw new InvalidDataException($"Bad measured facet index: {key}.");
                var a=local[ia];var b=local[ib];var c=local[ic];
                var n=Vector3.Cross(b-a,c-a);
                if(n.LengthSquared()<1e-22f) continue;
                var normal=Vector3.Normalize(World(n));
                Vertex Point(Vector3 v)=>new(toward+angularScale*World(v),normal,new Vector3(-v.Z,body.Id==401?.52f:.39f,0));
                mesh.Add(Point(a));mesh.Add(Point(b));mesh.Add(Point(c));
            }
            Console.WriteLine($"MOON SHAPE {key} {model.TriangleCount} measured facets; body orientation illustrative");
        }
        return [..mesh];
    }

    private static BinaryReader Reader(string root,Payload data,int size)
    {
        if(Path.GetFileName(data.Path)!=data.Path || data.Bytes!=size)throw new InvalidDataException("Invalid shape payload path or length.");
        var file=Path.Combine(root,data.Path);
        if(new FileInfo(file).Length!=size)throw new InvalidDataException("Shape payload length mismatch.");
        byte[] bytes=File.ReadAllBytes(file);
        if(!Convert.ToHexString(SHA256.HashData(bytes)).Equals(data.Sha256,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Shape payload hash mismatch.");
        return new BinaryReader(new MemoryStream(bytes,writable:false));
    }
}
