using PlanetaryExpeditions;

internal static class BodyPbrCheck
{
    public static void Run(string folder,Action<string,bool,string> check)
    {
        byte[] Beauty(string root)=>PilotShaderSources.IngenuityFragment(root,null,false,true,bodyMaterials:true);
        var beauty=Beauty(folder);
        var id=PilotShaderSources.IngenuityFragment(folder,null,false,true,bodyMaterials:true,bodyIds:true);
        var probe=PilotShaderSources.IngenuityFragment(folder,null,false,true,bodyMaterials:true,materialProbe:true);
        var wheel=PilotShaderSources.IngenuityFragment(folder,null,false,true,wheelMaterials:true);
        check("Body beauty, source ID and value probes compile independently of the wheel shader",
            !beauty.SequenceEqual(id)&&!beauty.SequenceEqual(probe)&&!beauty.SequenceEqual(wheel)&&!id.SequenceEqual(probe),"four compiled modules");
        var compiled=new SpirvInterface(beauty);
        compiled.RobotMaterial(false);compiled.PushLayout();
        check("Body shader reads the source albedo, roughness and shadow but no normal map",
            compiled.ReadsSampler("baseColorMap")&&compiled.ReadsSampler("roughMetalMap")&&compiled.ReadsSampler("shadowMap")
            &&!compiled.ReadsSampler("normalMap"),"SPIR-V sampler loads, preserving original geometric normals");
        var shader=new SpirvMath(beauty);
        var max=0.0;
        for(int i=0;i<=100;i++)
        {
            float cosine=i/100f;
            var actual=shader.Call("schlick",[.04f,.04f,.04f],[cosine]);
            var expected=.04+.96*Math.Pow(1-cosine,5);
            max=Math.Max(max,actual.Max(x=>Math.Abs(x-expected)));
        }
        check("Body dielectric Fresnel uses the existing numerical BRDF",max<2e-6,$"101 cosine samples, max error {max:E4}");

        // An actual source mutation introducing a neutral or fabricated normal map is rejected.
        var copy=Directory.CreateTempSubdirectory("planetary-body-materials-");
        try
        {
            Directory.CreateDirectory(Path.Combine(copy.FullName,"pilot"));
            foreach(var file in Directory.GetFiles(folder).Concat(Directory.GetFiles(Path.Combine(folder,"pilot"))))
                File.Copy(file,Path.Combine(copy.FullName,Path.GetRelativePath(folder,file)));
            var path=PilotShaderSources.PathOf(copy.FullName,"ingenuity.frag");
            var source=File.ReadAllText(path);
            const string original="vec3 n = geometric;";
            if(!source.Contains(original,StringComparison.Ordinal))throw new InvalidOperationException("Missing geometric-normal rule.");
            File.WriteAllText(path,source.Replace(original,"vec3 n = detailNormal(geometric, texture(normalMap,lookup).rgb*2-1);",StringComparison.Ordinal));
            check("Body normal-map contamination mutant is detected",
                new SpirvInterface(Beauty(copy.FullName)).ReadsSampler("normalMap"),"compiled mutated shader accesses an unsupported normal map");
        }
        finally{copy.Delete(recursive:true);}
    }
}
