using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;

namespace PlanetaryExpeditions;

/// <summary>
/// A measured moon shape as NAIF publishes it: corners divided by the mean radius, in the moon's own IAU axes, and
/// triangles wound outwards. Reading checks sizes and hashes; nothing is filled in.
/// </summary>
internal sealed record MoonShape(double RadiusKm, Vector3[] Corners, int[] Triangles)
{
    private sealed record Payload(string Path,int Bytes,string Sha256);
    private sealed record Model(int NaifBody,int VertexCount,int TriangleCount,double VolumeEquivalentRadiusKm,
        Payload Positions,Payload Triangles);
    private sealed record ShapeManifest(string Schema,Dictionary<string,Model> Bodies);

    /// <summary>Reads Phobos (401) or Deimos (402) from the folder Get-MoonShapes.ps1 fills.</summary>
    public static MoonShape Load(string directory,int naifBody)
    {
        var manifest=JsonSerializer.Deserialize<ShapeManifest>(File.ReadAllText(Path.Combine(directory,"measured-moon-shapes.json")),
            new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? throw new InvalidDataException("Missing measured shape manifest.");
        if(manifest.Schema!="jezero.measured-moon-shapes.v1")throw new InvalidDataException("Unsupported measured shape data.");
        string key=naifBody==401?"phobos":"deimos";
        if(!manifest.Bodies.TryGetValue(key,out var model) || model.NaifBody!=naifBody ||
            model.VertexCount is < 100 or > 150_000 || model.TriangleCount is < 100 or > 300_000 ||
            model.VolumeEquivalentRadiusKm is < 4 or > 15)
            throw new InvalidDataException($"Invalid measured model: {key}.");
        using var xyz=Reader(directory,model.Positions,model.VertexCount*12);
        using var faces=Reader(directory,model.Triangles,model.TriangleCount*12);
        var corners=new Vector3[model.VertexCount];
        for(int i=0;i<corners.Length;i++)
        {
            Vector3 v=new(xyz.ReadSingle(),xyz.ReadSingle(),xyz.ReadSingle());
            if(!float.IsFinite(v.LengthSquared()) || v.LengthSquared()>4)throw new InvalidDataException($"Invalid measured vertex: {key}.");
            corners[i]=v;
        }
        var triangles=new int[model.TriangleCount*3];
        for(int i=0;i<triangles.Length;i++)
        {
            uint at=faces.ReadUInt32();
            if(at>=corners.Length)throw new InvalidDataException($"Bad measured facet index: {key}.");
            triangles[i]=(int)at;
        }
        return new(model.VolumeEquivalentRadiusKm,corners,triangles);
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
