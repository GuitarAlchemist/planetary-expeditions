using System.Globalization;
using System.Numerics;
using System.Text.Json;


namespace PlanetaryExpeditions;

/// <summary>Original Blender Principled node inputs. Base RGB is a unique, lossless vertex palette key.</summary>
internal static class FictionalRobotMaterials
{
    internal readonly record struct Material(string Name,Vector3 Base,float Metal,float Rough,int Finish,float Grain,float RoughVariation,float DustMax,float Emission);
    private static readonly Lazy<Material[]> Data=new(Load);
    internal static IReadOnlyList<Material> Palette=>Data.Value;

    private static Material[] Load()
    {
        using var stream=typeof(FictionalRobotMaterials).Assembly.GetManifestResourceStream("FictionalMaterialPalette")
            ??throw new InvalidDataException("Missing fictional Blender material palette.");
        using var document=JsonDocument.Parse(stream);
        var materials=document.RootElement.EnumerateArray().Select(e=>
        {
            var rgb=e.GetProperty("base"u8).EnumerateArray().Select(v=>v.GetSingle()).ToArray();
            if(rgb.Length!=3)throw new InvalidDataException("Invalid material RGB.");
            return new Material(e.GetProperty("name"u8).GetString()??"",new(rgb[0],rgb[1],rgb[2]),
                e.GetProperty("metallic"u8).GetSingle(),e.GetProperty("roughness"u8).GetSingle(),e.GetProperty("finish"u8).GetInt32(),
                e.GetProperty("grain"u8).GetSingle(),e.GetProperty("roughVariation"u8).GetSingle(),e.GetProperty("dustMax"u8).GetSingle(),e.GetProperty("emission"u8).GetSingle());
        }).ToArray();
        static bool Unit(float x)=>float.IsFinite(x)&&x>=0&&x<=1;
        if(materials.Length!=12||materials.Select(m=>m.Name).Distinct().Count()!=12||
            materials.Any(m=>string.IsNullOrWhiteSpace(m.Name)||!Unit(m.Base.X)||!Unit(m.Base.Y)||!Unit(m.Base.Z)||!Unit(m.Metal)||!Unit(m.Rough)||m.Finish is <0 or >4||!Unit(m.Grain)||m.Grain>.15f||
                !Unit(m.RoughVariation)||m.RoughVariation>.12f||!Unit(m.DustMax)||m.DustMax>.10f||!Unit(m.Emission))||
            materials.Select(m=>m.Base).Distinct().Count()!=12)
            throw new InvalidDataException("Blender materials require twelve unique finite RGB keys and normalized PBR values.");
        return materials;
    }

    internal static bool IsKnown(Vector3 color)=>Palette.Any(m=>m.Base==color);

    internal static string Glsl
    {
        get
        {
            var values=Palette;
            static string F(float x)=>x.ToString("0.0########",CultureInfo.InvariantCulture);
            return $"const int MaterialCount={values.Count};\n"+
                "const vec4 BaseRough[MaterialCount]=vec4[]("+string.Join(",",values.Select(m=>
                    $"vec4({F(m.Base.X)},{F(m.Base.Y)},{F(m.Base.Z)},{F(m.Rough)})"))+");\n"+
                "const float Metal[MaterialCount]=float[]("+string.Join(",",values.Select(m=>F(m.Metal)))+");\n"+
                "const vec4 Finish[MaterialCount]=vec4[]("+string.Join(",",values.Select(m=>$"vec4({m.Finish}.0,{F(m.Grain)},{F(m.RoughVariation)},{F(m.DustMax)})"))+");\n"+
                "const float Emission[MaterialCount]=float[]("+string.Join(",",values.Select(m=>F(m.Emission)))+");";
        }
    }

}