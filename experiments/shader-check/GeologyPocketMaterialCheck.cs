using PlanetaryExpeditions;
using Brutal.ShaderCApi;

internal static class GeologyPocketMaterialCheck
{
    public static void Run(string folder,Action<string,bool,string> check)
    {
        var prev=Environment.GetEnvironmentVariable(PilotShaderSources.ScopeFootprintVariable);
        byte[] Compile(string dir,bool pockets,bool scope)
        {
            Environment.SetEnvironmentVariable(PilotShaderSources.ScopeFootprintVariable,scope?"1":null);
            return PilotShaderSources.Terrain(dir,false,false,soil:true,relief:true,geologyPocketMaterial:pockets);
        }
        float Error(SpirvMath shader)
        {
            var worst=0f;
            foreach(var r in new[]{0f,8f,31.99f,32f,38f,79.999f,80f,80.01f,150f})
            foreach(var fade in new[]{0f,.05f,.25f,.5f,.75f,.95f,1f,0.12345f})
            {
                var expected=r>=32&&r<=80?0:fade;
                var actual=shader.Call("geologyPocketFade",[r],[fade])[0];
                worst=Math.Max(worst,Math.Abs(expected-actual));
            }
            return worst;
        }
        try
        {
            foreach(bool scope in new[]{false,true})
            {
                var off=Compile(folder,false,scope);var on=Compile(folder,true,scope);new SpirvInterface(on).PushLayout();
                check("geology fade distinct opt-in shader, existing ABI, scope="+scope,!off.SequenceEqual(on),"legacy contracts retained");
                var error=Error(new SpirvMath(on));
                check("geology compiled fade preserves legacy blend outside render annulus, scope="+scope,error<2e-6f,$"72 radius/blend pairs; max error {error:E4}");
                Console.WriteLine($"GEOLOGY_SHADER_OFF_SHA256 scope={scope} {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(off))}");
            }
            var oldGeology=Environment.GetEnvironmentVariable(GeologyPocketMaterial.Variable);
            try
            {
                byte[][] SkyModules(bool geology)
                {
                    Environment.SetEnvironmentVariable(GeologyPocketMaterial.Variable,geology?"1":null);
                    // DrawMoonSky uses these independent modules, DrawMoonDestination uses the separate surface module.
                    return [PilotShaderSources.Terrain(folder,false,false,soil:false,relief:false,atmosphere:true,cloudSky:PilotShaderSources.CloudySky,geologyPocketMaterial:geology),
                        PilotShaderSources.MoonSurfaceFragment(folder),
                        .. new[]{"moon.vert","moon.frag","moon-shape.vert","moon-shape.frag"}.Select(name=>ShaderSources.Compile(PilotShaderSources.PathOf(folder,name),name.EndsWith(".vert")?ShaderKind.VertexShader:ShaderKind.FragmentShader))];
                }
                var skyOff=SkyModules(false);var skyOn=SkyModules(true);
                check("geology sampled sky/airless surface shader separation",skyOff.Zip(skyOn).All(pair=>pair.First.SequenceEqual(pair.Second)),"6 exact SPIR-V modules: untextured cloudy sky, MoonSurfaceFragment, moon and measured shape vertex/frag");
            }
            finally{Environment.SetEnvironmentVariable(GeologyPocketMaterial.Variable,oldGeology);}
            var copy=Directory.CreateTempSubdirectory("planetary-geology-fade-");
            try
            {
                Directory.CreateDirectory(Path.Combine(copy.FullName,"pilot"));
                foreach(var file in Directory.GetFiles(folder).Concat(Directory.GetFiles(Path.Combine(folder,"pilot"))))
                    File.Copy(file,Path.Combine(copy.FullName,Path.GetRelativePath(folder,file)));
                var path=PilotShaderSources.PathOf(copy.FullName,"local-soil.glsl");var source=File.ReadAllText(path);
                var start=source.IndexOf("float geologyPocketFade(",StringComparison.Ordinal);var end=source.IndexOf("#endif",start,StringComparison.Ordinal);
                var function=source[start..end];var replacement=function.Replace("return 0.0;","return 1.0;",StringComparison.Ordinal);
                if(function==replacement)throw new InvalidDataException("Fade mutation site missing.");
                File.WriteAllText(path,source[..start]+replacement+source[end..]);
                var mutant=Error(new SpirvMath(Compile(copy.FullName,true,true)));
                check("geology fade mutant detected in scope mode",mutant>.9f,$"max error {mutant:F1}");
            }
            finally{copy.Delete(recursive:true);}
        }
        finally{Environment.SetEnvironmentVariable(PilotShaderSources.ScopeFootprintVariable,prev);}
    }
}
