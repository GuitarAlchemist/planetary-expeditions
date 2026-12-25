using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace PlanetaryExpeditions;

/// <summary>Validated, local-only material bake of the three opaque wheel materials from the pinned NASA GLB.</summary>
internal sealed record RoverWheelMaterials(string Folder,Vertex[] Geometry)
{
    public const string Variable="PLANETARY_ROVER_WHEEL_PBR_DIR";
    public const int Size=256,Layers=4,WheelVertices=204048;
    public const string SourceSha256="10db7c03a5e63a5a3b3e7baa6243aa4918ba045fa8ff0a731d0217491adc727f";
    public static readonly string[] Names=["aluminum","aluminum_black","hub","test swatch"];
    private static readonly int[] Counts=[23616,43200,1200];
    private sealed record Manifest(int Size,int Layers,string[] Names,string SourceSha256,
        Dictionary<string,string> Files,string LegacyWheelSha256,string GeometrySha256,int Vertices,int[] TriangleCounts);

    public static RoverWheelMaterials Load(string folder,string originalAssets)
    {
        var manifest=JsonSerializer.Deserialize<Manifest>(File.ReadAllText(Path.Combine(folder,"perseverance-wheel-materials.json")),
            new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? throw new InvalidDataException("Missing wheel material manifest.");
        if(manifest.Size!=Size||manifest.Layers!=Layers||manifest.Names is null||!manifest.Names.SequenceEqual(Names)||
            manifest.SourceSha256!=SourceSha256||manifest.Vertices!=WheelVertices||manifest.TriangleCounts is null||
            !manifest.TriangleCounts.SequenceEqual(Counts)||manifest.Files is null)
            throw new InvalidDataException("Unexpected wheel source/material layout.");
        if(!Matches(File.ReadAllBytes(Path.Combine(originalAssets,"perseverance.glb")),SourceSha256))
            throw new InvalidDataException("Wheel source GLB differs from the pinned NASA model.");
        var old=File.ReadAllBytes(Path.Combine(originalAssets,"perseverance-wheels.f32"));
        var bytes=File.ReadAllBytes(Path.Combine(folder,"perseverance-pbr-wheels.f32"));
        if(!Matches(old,manifest.LegacyWheelSha256)||!Matches(bytes,manifest.GeometrySha256)||
            old.Length!=WheelVertices*VertexLayout.Size||bytes.Length!=old.Length)
            throw new InvalidDataException("Wheel streams do not match the local bake receipt.");
        foreach(var channel in new[]{"base","mr","normal"})
        {
            var name=$"perseverance-wheel-{channel}.rgba";
            var data=File.ReadAllBytes(Path.Combine(folder,name));
            const int MipBytes=1398096; // 4 layers * RGBA8 * (256² + 128² + ... + 1)
            if(data.Length!=MipBytes||!manifest.Files.TryGetValue(name,out var hash)||!Matches(data,hash))
                throw new InvalidDataException($"Invalid wheel material payload: {name}");
        }
        var before=MemoryMarshal.Cast<byte,uint>(old);var after=MemoryMarshal.Cast<byte,uint>(bytes);
        var geometry=MemoryMarshal.Cast<byte,Vertex>(bytes).ToArray();
        var triangles=new int[3];
        for(var i=0;i<geometry.Length;i++)
        {
            if(!before.Slice(i*9,6).SequenceEqual(after.Slice(i*9,6)))
                throw new InvalidDataException("Wheel positions, normals or order changed.");
            var uvId=geometry[i].Color;
            if(!float.IsFinite(uvId.X)||!float.IsFinite(uvId.Y)||uvId.Z is <0 or >2||uvId.Z!=(int)uvId.Z)
                throw new InvalidDataException("Invalid wheel UV or material layer.");
            if(i%3==0) triangles[(int)uvId.Z]++;
            else if(uvId.Z!=geometry[i-i%3].Color.Z)
                throw new InvalidDataException("Wheel material layer must be flat per triangle.");
        }
        if(!triangles.SequenceEqual(Counts))throw new InvalidDataException("Wrong wheel material triangle counts.");
        return new(folder,geometry);
    }

    private static bool Matches(byte[] bytes,string hash)=>
        string.Equals(Convert.ToHexStringLower(SHA256.HashData(bytes)),hash,StringComparison.OrdinalIgnoreCase);
}
