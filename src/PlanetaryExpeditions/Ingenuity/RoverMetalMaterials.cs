using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text;

namespace PlanetaryExpeditions;

internal sealed record RoverMetalSpan(int FirstVertex,int Vertices,int MaterialOffset,int Layer,string Group);

/// <summary>Opaque source material factors and optional shared foil/krinkle normal map.</summary>
internal sealed record RoverMetalMaterials(string Folder,Vertex[] Geometry,RoverMetalSpan[] MaterialSpans,string[] MaterialNames)
{
    public const string Variable="PLANETARY_ROVER_METAL_PBR_DIR";
    public const int Size=2,Layers=12,Vertices=149004,LegacyVertices=131505*3;
    public static readonly string[] Names=["bronze","aluminum","gunmetal","aluminum_black","grey_brushed","gunmetal_dark","aluminum_black.001","Material","copper","array gold trim","gold","brass"];
    public static readonly RoverMetalSpan[] Spans=[
        new(99111,17580,0,5,"suspension"),
        new(116691,44814,17580,2,"suspension"),
        new(161505,2154,62394,1,"suspension"),
        new(195945,3450,64548,1,"turret_obj"),
        new(199677,14406,67998,2,"turret_obj"),
        new(214083,11031,82404,5,"turret_obj"),
        new(225114,438,93435,0,"turret_obj"),
        new(227259,15786,93873,7,"turret_obj"),
        new(282393,2088,109659,8,"rtg"),
        new(284481,1932,111747,2,"rtg"),
        new(291297,3282,113679,9,"rtg"),
        new(294579,696,116961,10,"rtg"),
        new(295275,456,117657,3,"rtg"),
        new(295731,13578,118113,1,"rtg"),
        new(312825,2496,131691,5,"rtg"),
        new(365634,4698,134187,1,"Body_Parts"),
        new(370332,3867,138885,5,"Body_Parts"),
        new(376335,24,142752,11,"Body_Parts"),
        new(376359,360,142776,4,"Body_Parts"),
        new(378099,1836,143136,2,"Body_Parts"),
        new(379935,492,144972,3,"Body_Parts"),
        new(381723,3540,145464,6,"Body_Parts"),
    ];
    private static readonly int[] Ids=[2,3,9,12,13,17,24,34,38,39,40,43];
    private static readonly int[] Counts=[146,7960,20996,316,120,11658,1180,5262,696,1094,232,8];
    private static readonly string[] ExtendedNames=[..Names,"aluminum.003","aluminum.001","iron"];
    private static readonly int[] ExtendedIds=[..Ids,6,18,30];
    private static readonly int[] ExtendedCounts=[2914,20014,31352,3754,718,16268,1486,5262,696,1094,232,1922,86,48,336];
    // Pin the independently checked source-order expanded span table, not mutable manifest assertions.
    private const string ExtendedSpanSha256="bdcd237b181c543a6209d747988ec3dc0840f0e644b26b42822af1cfff14207e";
    internal const int FoilStart=15,FoilNormalSize=512;
    private static readonly string[] FoilNames=[..ExtendedNames,"foil_orange","gray_krinkle","black_krinkle"];
    private static readonly int[] FoilIds=[..ExtendedIds,33,28,42];
    private static readonly int[] FoilCounts=[..ExtendedCounts,141,1464,690];
    private const string FoilSpanSha256="c89b602ccd391b48da55bb258a7f58fbb057a779975c030a2c3d07b19b75edaa";
    // UV-bearing geometry and packed map are pinned in addition to their source GLB and span table.
    private const string FoilGeometrySha256="9d6aa67255283e30f02dbf29031413972470f2055f63914bcd4d1c34e0e25bbc";
    private const string FoilNormalSha256="364476b1874662d34d92a08c5b50a24eed295f47ea994b8fe99304a196fd7410";
    private const string FoilEncodedSourceSha256="74ea208d3d49600e918776910e0688dd6530bcb8a2b1fbeb0397e25fbafe54a5";
    internal bool HasFoil=>MaterialNames.Length==FoilNames.Length;
    private static string SpanHash(IEnumerable<RoverMetalSpan> spans)=>Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(
        spans.Select(s=>FormattableString.Invariant($"{s.FirstVertex}:{s.Vertices}:{s.MaterialOffset}:{s.Layer}:{s.Group}\n"))))));

    internal readonly record struct Draw(int FirstVertex,int Vertices,int? MaterialOffset);
    // Partition the exact original vertex stream; the same routine serves both panel splits and full draws.
    // Adjacent metal spans need one draw even when their flat material layers differ.
    internal static Draw[] BuildDrawPlan(IReadOnlyList<RoverMetalSpan> spans,int first,int end)
    {
        if(first<0||end<first)throw new InvalidDataException("Invalid metal draw interval.");
        var draws=new List<Draw>();var cursor=first;
        for(var i=0;i<spans.Count;)
        {
            var span=spans[i++];var spanEnd=checked(span.FirstVertex+span.Vertices);
            if(spanEnd<=first)continue;
            if(span.FirstVertex>=end)break;
            if(span.FirstVertex<cursor||spanEnd>end)throw new InvalidDataException("Metal span crosses or overlaps a draw boundary.");
            while(i<spans.Count&&spans[i].FirstVertex==spanEnd&&spanEnd<end)
            {
                var next=spans[i++];
                if(next.MaterialOffset!=span.MaterialOffset+spanEnd-span.FirstVertex)throw new InvalidDataException("Metal material stream is not contiguous.");
                spanEnd=checked(spanEnd+next.Vertices);
                if(spanEnd>end)throw new InvalidDataException("Merged metal span crosses a draw boundary.");
            }
            if(cursor<span.FirstVertex)draws.Add(new(cursor,span.FirstVertex-cursor,null));
            draws.Add(new(span.FirstVertex,spanEnd-span.FirstVertex,span.MaterialOffset));cursor=spanEnd;
        }
        if(cursor<end)draws.Add(new(cursor,end-cursor,null));
        return [..draws];
    }
    private sealed record Manifest(int Size,int Layers,string[] Names,string SourceSha256,string LegacyBodySha256,string GeometrySha256,Dictionary<string,string> Files,RoverMetalSpan[] Spans,int[] TriangleCounts,int NormalSize=0,int NormalLayers=0);

    public static RoverMetalMaterials Load(string folder,string originalAssets)
    {
        var manifest=JsonSerializer.Deserialize<Manifest>(File.ReadAllText(Path.Combine(folder,"perseverance-metal-materials.json")),new JsonSerializerOptions(JsonSerializerDefaults.Web))??throw new InvalidDataException("Missing rover metal manifest.");
        var foil=manifest.Layers==FoilNames.Length;
        var expanded=foil||manifest.Layers==ExtendedNames.Length;
        var names=foil?FoilNames:expanded?ExtendedNames:Names;
        var ids=foil?FoilIds:expanded?ExtendedIds:Ids;
        var counts=foil?FoilCounts:expanded?ExtendedCounts:Counts;
        if(manifest.Size!=Size||manifest.Layers!=names.Length||manifest.Names is null||!manifest.Names.SequenceEqual(names)||manifest.SourceSha256!=RoverWheelMaterials.SourceSha256||manifest.Spans is null||
            !(foil?manifest.Spans.Length==120&&SpanHash(manifest.Spans)==FoilSpanSha256:expanded?manifest.Spans.Length==115&&SpanHash(manifest.Spans)==ExtendedSpanSha256:manifest.Spans.SequenceEqual(Spans))||
            manifest.TriangleCounts is null||!manifest.TriangleCounts.SequenceEqual(counts)||manifest.Files is null||
            (foil?(manifest.NormalSize!=FoilNormalSize||manifest.NormalLayers!=1):(manifest.NormalSize!=0||manifest.NormalLayers!=0)))
            throw new InvalidDataException("Wrong pinned metal spans or source layers.");
        var source=File.ReadAllBytes(Path.Combine(originalAssets,"perseverance.glb"));
        if(!Matches(source,RoverWheelMaterials.SourceSha256))throw new InvalidDataException("Wrong pinned NASA source.");
        var old=File.ReadAllBytes(Path.Combine(originalAssets,"perseverance-body.f32"));
        var bytes=File.ReadAllBytes(Path.Combine(folder,"perseverance-metal.f32"));
        if(!Matches(old,manifest.LegacyBodySha256)||!Matches(bytes,manifest.GeometrySha256)||(foil&&!Matches(bytes,FoilGeometrySha256))||old.Length!=LegacyVertices*VertexLayout.Size||bytes.Length!=counts.Sum()*3*VertexLayout.Size)
            throw new InvalidDataException("Metal geometry/legacy hash differs.");
        // Independently read constant factors from the pinned source GLB, not from manifest claims.
        using var doc=JsonDocument.Parse(source.AsMemory(20,BitConverter.ToInt32(source,12)));
        var materials=doc.RootElement.GetProperty("materials"u8);
        byte Quantize(double x)=>(byte)Math.Clamp(Math.Round(x*255),0,255);
        double Srgb(double x)=>x<=.0031308?12.92*x:1.055*Math.Pow(x,1/2.4)-.055;
        byte[][][] expected=[new byte[names.Length][],new byte[names.Length][],new byte[names.Length][]];
        for(int i=0;i<names.Length;i++)
        {
            var m=materials[ids[i]];var p=m.GetProperty("pbrMetallicRoughness"u8);
            var textured=foil&&i>=FoilStart;
            var metallic=p.TryGetProperty("metallicFactor"u8,out var metal)?metal.GetDouble():1d;
            if(m.GetProperty("name"u8).GetString()!=names[i]||m.TryGetProperty("extensions"u8,out _)||p.TryGetProperty("baseColorTexture"u8,out _)||p.TryGetProperty("metallicRoughnessTexture"u8,out _)||(m.TryGetProperty("alphaMode"u8,out var alpha)&&alpha.GetString()!="OPAQUE")||metallic!=(textured&&i>FoilStart?0d:1d)||m.TryGetProperty("normalTexture"u8,out var normal)!=textured)
                throw new InvalidDataException("Source is not the pinned opaque constant material.");
            if(textured)
            {
                if(normal.GetProperty("scale"u8).GetDouble()!=2||(normal.TryGetProperty("texCoord"u8,out var coord)&&coord.GetInt32()!=0)||normal.TryGetProperty("extensions"u8,out _))throw new InvalidDataException("Wrong source normal scale or UV channel.");
                var tex=doc.RootElement.GetProperty("textures"u8)[normal.GetProperty("index"u8).GetInt32()];
                var image=doc.RootElement.GetProperty("images"u8)[tex.GetProperty("extensions"u8).GetProperty("EXT_texture_webp"u8).GetProperty("source"u8).GetInt32()];
                var view=doc.RootElement.GetProperty("bufferViews"u8)[image.GetProperty("bufferView"u8).GetInt32()];
                var offset=28+BitConverter.ToInt32(source,12)+(view.TryGetProperty("byteOffset"u8,out var off)?off.GetInt32():0);
                var encoded=source.AsSpan(offset,view.GetProperty("byteLength"u8).GetInt32());
                if(!Matches(encoded,FoilEncodedSourceSha256))throw new InvalidDataException("Wrong shared NASA foil normal image.");
            }
            var c=p.GetProperty("baseColorFactor"u8);var r=p.TryGetProperty("roughnessFactor"u8,out var rough)?rough.GetDouble():1;
            expected[0][i]=[Quantize(Srgb(c[0].GetDouble())),Quantize(Srgb(c[1].GetDouble())),Quantize(Srgb(c[2].GetDouble())),255];
            expected[1][i]=[255,Quantize(r),Quantize(metallic),255];expected[2][i]=[128,128,255,255];
        }
        foreach(var (channel,k) in new[]{("base",0),("mr",1),("normal",2)})
        {
            var name=$"perseverance-metal-{channel}.rgba";var data=File.ReadAllBytes(Path.Combine(folder,name));
            if(foil&&channel=="normal")
            {
                if(data.Length!=1398100||!manifest.Files.TryGetValue(name,out var normalHash)||!Matches(data,normalHash)||!Matches(data,FoilNormalSha256))throw new InvalidDataException("Wrong pinned foil normal-mip atlas.");
                continue;
            }
            var texels=expected[k];var wanted=texels.SelectMany(pixel=>Enumerable.Range(0,4).SelectMany(_=>pixel)).Concat(texels.SelectMany(pixel=>pixel));
            if(data.Length!=names.Length*20||!manifest.Files.TryGetValue(name,out var hash)||!Matches(data,hash)||!data.SequenceEqual(wanted))throw new InvalidDataException($"Metal source factor mismatch: {channel}");
        }
        var before=MemoryMarshal.Cast<byte,uint>(old);var after=MemoryMarshal.Cast<byte,uint>(bytes);
        var geometry=MemoryMarshal.Cast<byte,Vertex>(bytes).ToArray();
        foreach(var span in manifest.Spans)
            for(int i=0;i<span.Vertices;i++)
            {
                var n=span.MaterialOffset+i;
                if(!before.Slice((span.FirstVertex+i)*9,6).SequenceEqual(after.Slice(n*9,6)))throw new InvalidDataException("Metal positions/normals/order changed.");
                var uv=geometry[n].Color;if(!float.IsFinite(uv.X)||!float.IsFinite(uv.Y)||uv.Z!=span.Layer||(!(foil&&span.Layer>=FoilStart)&&(uv.X!=0||uv.Y!=0)))throw new InvalidDataException("Metal flat layer or constant UV changed.");
            }
        return new(folder,geometry,manifest.Spans,names);
    }
    private static bool Matches(ReadOnlySpan<byte> bytes,string hash)=>string.Equals(Convert.ToHexStringLower(SHA256.HashData(bytes)),hash,StringComparison.OrdinalIgnoreCase);
}
