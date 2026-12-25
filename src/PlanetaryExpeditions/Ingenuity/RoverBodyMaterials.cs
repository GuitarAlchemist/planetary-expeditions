using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace PlanetaryExpeditions;

/// <summary>Only the six opaque, dielectric materials of the named original Body mesh.</summary>
internal sealed record RoverBodyMaterials(string Folder,Vertex[] Geometry)
{
    public const string Variable="PLANETARY_ROVER_BODY_PBR_DIR";
    public const int Size=1024,DataSize=2,Layers=6,FirstVertex=39945,BodyVertices=8355;
    public static readonly string[] Names=["mars_2020_03","paint_white_base","mars_2020_02","mars_2020_01","mars_2020_04","mars_2020_04_aluminum_r"];
    private static readonly int[] Counts=[295,40,411,947,336,756];
    private sealed record Manifest(int Size,int DataSize,int Layers,string[] Names,string SourceSha256,
        Dictionary<string,string> Files,string LegacyBodySha256,string GeometrySha256,int FirstVertex,int Vertices,int[] TriangleCounts);

    public static RoverBodyMaterials Load(string folder,string originalAssets)
    {
        var manifest=JsonSerializer.Deserialize<Manifest>(File.ReadAllText(Path.Combine(folder,"perseverance-body-materials.json")),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))??throw new InvalidDataException("Missing Body material manifest.");
        if(manifest.Size!=Size||manifest.DataSize!=DataSize||manifest.Layers!=Layers||manifest.Names is null||
            !manifest.Names.SequenceEqual(Names)||manifest.SourceSha256!=RoverWheelMaterials.SourceSha256||
            manifest.FirstVertex!=FirstVertex||manifest.Vertices!=BodyVertices||manifest.TriangleCounts is null||
            !manifest.TriangleCounts.SequenceEqual(Counts)||manifest.Files is null)
            throw new InvalidDataException("Unexpected source Body span or materials.");
        if(!Matches(File.ReadAllBytes(Path.Combine(originalAssets,"perseverance.glb")),RoverWheelMaterials.SourceSha256))
            throw new InvalidDataException("Body source GLB differs from the pinned NASA model.");
        var old=File.ReadAllBytes(Path.Combine(originalAssets,"perseverance-body.f32"));
        var bytes=File.ReadAllBytes(Path.Combine(folder,"perseverance-pbr-body.f32"));
        if(!Matches(old,manifest.LegacyBodySha256)||!Matches(bytes,manifest.GeometrySha256)||
            old.Length!=131505*3*VertexLayout.Size||bytes.Length!=BodyVertices*VertexLayout.Size)
            throw new InvalidDataException("Body stream differs from its bake receipt.");
        foreach(var (channel,size) in new[]{("base",33554424),("mr",120),("normal",120)})
        {
            var name=$"perseverance-body-{channel}.rgba";var data=File.ReadAllBytes(Path.Combine(folder,name));
            if(data.Length!=size||!manifest.Files.TryGetValue(name,out var hash)||!Matches(data,hash))
                throw new InvalidDataException($"Invalid Body material payload: {name}");
        }
        var before=MemoryMarshal.Cast<byte,uint>(old);var after=MemoryMarshal.Cast<byte,uint>(bytes);
        var geometry=MemoryMarshal.Cast<byte,Vertex>(bytes).ToArray();
        var counts=new int[Layers];
        for(int i=0;i<geometry.Length;i++)
        {
            if(!before.Slice((FirstVertex+i)*9,6).SequenceEqual(after.Slice(i*9,6)))
                throw new InvalidDataException("Body positions, normals or order changed.");
            var uvId=geometry[i].Color;
            if(!float.IsFinite(uvId.X)||!float.IsFinite(uvId.Y)||!float.IsFinite(uvId.Z)||uvId.Z<0||uvId.Z>=Layers||uvId.Z!=(int)uvId.Z)
                throw new InvalidDataException("Invalid Body UV or material layer.");
            if(i%3==0)counts[(int)uvId.Z]++;
            else if(uvId.Z!=geometry[i-i%3].Color.Z)throw new InvalidDataException("Body material must be flat per triangle.");
        }
        if(!counts.SequenceEqual(Counts))throw new InvalidDataException("Wrong Body material triangle counts.");
        return new(folder,geometry);
    }

    private static bool Matches(byte[] bytes,string hash)=>
        string.Equals(Convert.ToHexStringLower(SHA256.HashData(bytes)),hash,StringComparison.OrdinalIgnoreCase);
}
