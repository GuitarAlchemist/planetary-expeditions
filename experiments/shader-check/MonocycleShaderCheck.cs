using Brutal.ShaderCApi;
using PlanetaryExpeditions;

internal static class MonocycleShaderCheck
{
    public static void Run(string folder,Action<string,bool,string> check)
    {
        var hologram=ShaderSources.Compile(PilotShaderSources.PathOf(folder,"monocycle-forward-hud.frag"),ShaderKind.FragmentShader);
        new SpirvInterface(hologram).MonocycleForwardHudFragment();
        var blendMath=new SpirvMath(hologram);double alphaError=0;
        foreach(float a in new[]{-.2f,0,.2f,.5f,.88f,1.2f})
        {
            var v=blendMath.Call("forwardHudVeil",[.4f,.8f,1f],[a]);float expected=Math.Clamp(a,0,.88f);
            alphaError=Math.Max(alphaError,Math.Abs(v[3]-expected));
            alphaError=Math.Max(alphaError,Math.Abs(v[0]-.4f*expected));
            alphaError=Math.Max(alphaError,Math.Abs(v[1]-.8f*expected));
            alphaError=Math.Max(alphaError,Math.Abs(v[2]-expected));
        }
        check("compiled transparent cockpit premultiplied alpha and ABI",alphaError<1e-6,$"6 compiled alpha vectors, max error {alphaError:E4}, existing position/color locations");
        var vertex=ShaderSources.Compile(PilotShaderSources.PathOf(folder,"ingenuity.vert"),ShaderKind.VertexShader);
        new SpirvInterface(vertex).RobotMaterial(true);new SpirvInterface(vertex).PushLayout();
        var fragment=PilotShaderSources.MonocycleFragment(folder);var shader=new SpirvInterface(fragment);
        shader.ProceduralMonocycleFragment();
        check("procedural monocycle uses real shared vertex/push/shadow ABI",shader.ReadsSampler("shadowMap"),"one depth descriptor only, flat material id and no new texture assets");
        var premium=PilotShaderSources.MonocycleFragment(folder,true);new SpirvInterface(premium).ProceduralMonocycleFragment();
        check("Blender premium palette is explicit opt-in shader variant",!premium.SequenceEqual(fragment)&&fragment.SequenceEqual(PilotShaderSources.MonocycleFragment(folder,false)),"same push/material/shadow ABI, ordinary prototype unchanged");
        var character=PilotShaderSources.MonocycleFragment(folder,true,true);
        new SpirvInterface(character).ProceduralMonocycleFragment();
        check("character material variant has independent shader palette and preserves old paths",!character.SequenceEqual(premium)&&premium.SequenceEqual(PilotShaderSources.MonocycleFragment(folder,true,false))&&fragment.SequenceEqual(PilotShaderSources.MonocycleFragment(folder,false,false)),"same push/descriptor ABI, character-only local world-up and grain");
        var characterMath=new SpirvMath(character);
        var envGround=characterMath.Call("monoEnvironment",[-1],[0]);
        var envSky=characterMath.Call("monoEnvironment",[1],[0]);
        var roughGround=characterMath.Call("monoEnvironment",[-1],[1]);
        var roughSky=characterMath.Call("monoEnvironment",[1],[1]);
        bool finite=envGround.Concat(envSky).Concat(roughGround).Concat(roughSky).All(x=>float.IsFinite(x)&&x>=0&&x<=.33f);
        check("compiled directional material radiance is bounded with roughness convergence",finite&&envSky.Zip(envGround).All(p=>p.First>p.Second)&&roughGround.SequenceEqual(roughSky),"actual SPIR-V sky/ground sample and diffuse roughness limit");
        double maximumDust=0;bool dielectricClean=true;
        for(int i=0;i<=100;i++)
        {
            float mask=i/100f;
            maximumDust=Math.Max(maximumDust,characterMath.Call("monoDustCoverage",[mask],[1])[0]);
            dielectricClean&=characterMath.Call("monoDustCoverage",[mask],[0])[0]==0;
        }
        check("compiled conductor dust coverage is bounded and dielectric roles are preserved",maximumDust<=.075001&&maximumDust>.07&&dielectricClean,$"202 SPIR-V samples, max fraction {maximumDust:F4}");
        if(Environment.GetEnvironmentVariable("PLANETARY_MONOCYCLE_LEGACY_SHADER") is {Length:>0} oldPath)
        {
            byte[] Legacy(bool d)=>ShaderSources.Compile(oldPath,ShaderKind.FragmentShader,source=>source.Replace("// @MONOCYCLE_MATERIAL_PALETTE@",MonocyclePrototype.Palette(d),StringComparison.Ordinal));
            check("ordinary and premium SPIR-V exactly match pre-character source",fragment.SequenceEqual(Legacy(false))&&premium.SequenceEqual(Legacy(true)),"two legacy modules compared with archived shader source");
        }
        var math=new SpirvMath(fragment);double error=0;
        foreach(float f0 in new[]{.04f,.59f,.7f})for(int i=0;i<=100;i++)
        {
            float cosine=i/100f;
            var actual=math.Call("monoSchlick",[f0,f0,f0],[cosine]);
            double expected=f0+(1-f0)*Math.Pow(1-cosine,5);
            error=Math.Max(error,actual.Max(x=>Math.Abs(x-expected)));
        }
        check("compiled procedural material Fresnel numerical contract",error<1e-6,$"303 vectors, max error {error:E4}");
    }
}
