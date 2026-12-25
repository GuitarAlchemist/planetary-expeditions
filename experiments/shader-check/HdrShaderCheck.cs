using Brutal.ShaderCApi;
using PlanetaryExpeditions;
internal static class HdrShaderCheck
{
    public static void Run(string folder,Action<string,bool,string> check)
    {
        var vs=ShaderSources.Compile(Path.Combine(folder,"hdr-composite.vert"),ShaderKind.VertexShader);
        var fs=ShaderSources.Compile(Path.Combine(folder,"hdr-composite.frag"),ShaderKind.FragmentShader);
        new SpirvInterface(vs).HdrComposite(true);new SpirvInterface(fs).HdrComposite(false);
        check("native HDR composite shader ABI",vs.Length>20&&fs.Length>20,"vertexless triangle uv, one sampled float scene, no extra texture");
        var math=new SpirvMath(fs);double error=0;float previous=-1;
        double Oracle(double c){double x=Math.Clamp(c,0,64);return Math.Clamp(x*(2.51*x+.03)/(x*(2.43*x+.59)+.14),0,1);}
        foreach(float x in new[]{-.1f,0f,.01f,.05f,.18f,.5f,1f,2f,4f,16f,64f,100f})
        {
            var result=math.Call("hdrAces",[x,x,x]);
            error=Math.Max(error,result.Max(v=>Math.Abs(v-Oracle(x))));
            if(!result.All(float.IsFinite)||result[0]<previous||result.Distinct().Count()!=1)throw new InvalidOperationException("HDR neutral monotonic tone curve.");
            previous=result[0];
        }
        check("compiled ACES-fit neutral monotonic and bounded",error<1e-6,$"12 levels, double oracle max {error:E4}");
        foreach(var color in new[]{new[]{0f,0f,0f},new[]{.9f,.3f,.1f},new[]{1f,.8f,.5f}})
            if(math.Call("hdrBright",color).Any(x=>x!=0))throw new InvalidOperationException("SDR bloom leak.");
        var highlight=math.Call("hdrBright",[4f,2f,1f]);
        check("compiled HDR-only bright extraction, no SDR bloom",highlight.Zip(new[]{3f,1.5f,.75f}).All(x=>Math.Abs(x.First-x.Second)<1e-6),"3 below-threshold colors rejected, true radiance excess preserved");
        // Discriminating mutant: threshold moved to zero, so SDR sample leaks.
        var mutant=ShaderSources.Compile(Path.Combine(folder,"hdr-composite.frag"),ShaderKind.FragmentShader,s=>s.Replace("peak-1.0","peak-0.0",StringComparison.Ordinal));
        check("HDR threshold mutant is caught",new SpirvMath(mutant).Call("hdrBright",[.9f,.3f,.1f]).Any(x=>x>0),"same compiled bright function, valid SDR sample would incorrectly bloom");
    }
}
