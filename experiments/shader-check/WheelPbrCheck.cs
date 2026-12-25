using Brutal.ShaderCApi;
using PlanetaryExpeditions;

internal static class WheelPbrCheck
{
    public static void Run(string folder,Action<string,bool,string> check)
    {
        byte[] Beauty(string root)=>PilotShaderSources.IngenuityFragment(root,null,false,true,wheelMaterials:true);
        var on=Beauty(folder);
        var probe=PilotShaderSources.IngenuityFragment(folder,null,false,true,materialProbe:true,wheelMaterials:true);
        var ids=PilotShaderSources.IngenuityFragment(folder,null,false,true,wheelMaterials:true,wheelIds:true);
        if(Environment.GetEnvironmentVariable("PLANETARY_SHADER_DIGESTS")=="1")
            foreach(var (name,binary) in new[]{("wheel-beauty",on),("wheel-values",probe),("wheel-ids",ids)})
                Console.WriteLine($"SHA256 {name} {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(binary))}");
        var reflected=PilotShaderSources.WheelFragment(folder,null,prefilteredReflection:true);
        check("wheel reflection opt-out preserves the original compiled wheel beauty",on.SequenceEqual(PilotShaderSources.WheelFragment(folder,null,false)),"SPIR-V byte comparison");
        check("wheel reflection never alters the old ID or numeric probe",ids.SequenceEqual(PilotShaderSources.WheelFragment(folder,"ids",true)) && probe.SequenceEqual(PilotShaderSources.WheelFragment(folder,"values",true)),"two exact SPIR-V comparisons");
        var env=new SpirvInterface(reflected);env.RobotMaterial(false);env.PushLayout();
        check("wheel reflection selects the existing scene-lit prefiltered shader with its original bindings",!on.SequenceEqual(reflected) && reflected.SequenceEqual(PilotShaderSources.IngenuityFragment(folder,null,true,true,wheelMaterials:true)),"compiled shader differs from legacy, matches explicit six-layer environment path");
        var ordinary=PilotShaderSources.IngenuityFragment(folder,null,false,true);
        check("opaque wheel beauty and actual-layer numeric probe compile separately from the old actor",
            !on.SequenceEqual(probe)&&!on.SequenceEqual(ordinary)&&!ids.SequenceEqual(on)&&!ids.SequenceEqual(probe),"four separate compiled modules");
        var vert=new SpirvInterface(ShaderSources.Compile(PilotShaderSources.PathOf(folder,"ingenuity.vert"),ShaderKind.VertexShader));
        var frag=new SpirvInterface(on);
        vert.RobotMaterial(true);vert.PushLayout();frag.RobotMaterial(false);frag.PushLayout();
        check("wheel PBR retains the 36-byte UV/material vertex, flat ID, texture arrays and push contract",true,"compiled SPIR-V");
        var fault=Compare(new SpirvMath(on));
        check("actual wheel shader Fresnel and hub-only tangent-normal gate agree with independent values",
            fault is null,fault??"three asset layers; 300 Fresnel vectors");
        Mutant("aluminum erroneously uses a normal map","if (layer < 2.0)","if (layer < 1.0)");
        Mutant("hub normal map is omitted","if (layer >= 3.0)","if (layer >= 2.0)");
        Mutant("Fresnel exponent changes","pow(1.0-cosine,5.0)","pow(1.0-cosine,3.0)");
        void Mutant(string name,string before,string after)
        {
            var copy=Directory.CreateTempSubdirectory("planetary-wheel-materials-");
            try
            {
                Directory.CreateDirectory(Path.Combine(copy.FullName,"pilot"));
                foreach(var file in Directory.GetFiles(folder).Concat(Directory.GetFiles(Path.Combine(folder,"pilot"))))
                    File.Copy(file,Path.Combine(copy.FullName,Path.GetRelativePath(folder,file)));
                var path=PilotShaderSources.PathOf(copy.FullName,"ingenuity.frag");
                var source=File.ReadAllText(path);
                if(!source.Contains(before,StringComparison.Ordinal))throw new InvalidOperationException("Missing mutation.");
                File.WriteAllText(path,source.Replace(before,after,StringComparison.Ordinal));
                var error=Compare(new SpirvMath(Beauty(copy.FullName)));
                check($"wheel material mutant {name} is detected",error is not null,error??"accepted");
            }
            finally{copy.Delete(recursive:true);}
        }
    }
    private static string? Compare(SpirvMath shader)
    {
        for(int layer=0;layer<4;layer++)
        {
            var actual=shader.Call("sourceWheelNormalWeight",[(float)layer]).Single();
            if(actual!=(layer==2?1f:0f))return $"normal layer {layer}: {actual}";
        }
        // Include the actual high and low metallic reflectance factors,
        // and a representative dielectric value for the common BRDF.
        foreach(var f0 in new float[][]{[.9646862f,.9646864f,.96468645f],[.07773852f,.0738377f,.0738377f],[.04f,.04f,.04f]})
        for(var i=0;i<100;i++)
        {
            var cosine=i/99f;
            var actual=shader.Call("schlick",f0,[cosine]);
            for(int c=0;c<3;c++)
            {
                var expected=f0[c]+(1.0-f0[c])*Math.Pow(1.0-cosine,5);
                if(!float.IsFinite(actual[c])||Math.Abs(actual[c]-expected)>2e-6)return $"Fresnel cosine {cosine}: {actual[c]} vs {expected}";
            }
        }
        return null;
    }
}
