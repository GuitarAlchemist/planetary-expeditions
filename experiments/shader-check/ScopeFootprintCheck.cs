using System.Numerics;
using PlanetaryExpeditions;

/// <summary>Screen-space footprint checks. Pure CPU maths and ShaderC; no Vulkan device.</summary>
internal static class ScopeFootprintCheck
{
    private static double Footprint(Vector3 dx,Vector3 dy)
    {
        double a=Vector3.Dot(dx,dx),b=Vector3.Dot(dy,dy),c=Vector3.Dot(dx,dy);
        return Math.Sqrt(Math.Max(0,.5*(a+b+Math.Sqrt(Math.Max(0,(a-b)*(a-b)+4*c*c)))));
    }

    private static double Smooth(double start,double end,double x)
    {
        var t=Math.Clamp((x-start)/(end-start),0,1);
        return t*t*(3-2*t);
    }

    private static double MetresPerPixel(double depth,double zoom,double screenHeight) =>
        2*depth*Math.Tan(43*Math.PI/360)/zoom/screenHeight;

    public static void Run(string folder,Action<string,bool,string> check)
    {
        var near=MetresPerPixel(2,1,720);
        var scope=MetresPerPixel(200,100,720);
        var oldNear=Smooth(4,11,2);
        var oldFar=Smooth(4,11,200);
        check("same projected rock at 2m wide and 200m/100x has the same material visibility",
            Math.Abs(near-scope)<1e-12 && Smooth(.0044,.012,near)==0 &&
            Smooth(.0044,.012,scope)==0 && oldNear==0 && oldFar==1,
            $"footprints {near:E4}/{scope:E4}m; legacy fade {oldNear}/{oldFar}");
        check("unresolved distant rocks still reduce to terrain tone",
            Smooth(.0044,.012,MetresPerPixel(30,1,720))==1, "wide 30m");
        check("resolved ground grain does not disappear due to camera depth",
            Smooth(.026,.099,MetresPerPixel(200,100,720))==0 &&
            Smooth(24,90,200)==1 && Smooth(.026,.099,MetresPerPixel(200,1,720))==1,
            "200m scope=resolved; wide=unresolved");
        // Compare the closed-form maximum Jacobian stretch against an independent dense directional search.
        var rng=new Random(20261224);
        double maxRelative=0;
        for(var i=0;i<160;i++)
        {
            Vector3 Sample()=>new((float)rng.NextDouble()-.5f,(float)rng.NextDouble()-.5f,(float)rng.NextDouble()-.5f);
            var dx=Sample(); var dy=Sample();
            var exact=Footprint(dx,dy);
            double sampled=0;
            for(var k=0;k<4096;k++)
            {
                var theta=2*Math.PI*k/4096;
                sampled=Math.Max(sampled,(dx*(float)Math.Cos(theta)+dy*(float)Math.Sin(theta)).Length());
            }
            maxRelative=Math.Max(maxRelative,Math.Abs(exact-sampled)/exact);
        }
        check("projected footprint equals independent grazing/sheared directional maximum",
            maxRelative<2e-6,$"max relative error {maxRelative:E3}");
        var same=new Vector3(.003f,0,0);
        var skew=Footprint(same,same);
        check("grazing pixel shear is not underestimated by a max-axis footprint",
            Math.Abs(skew-.003*Math.Sqrt(2))<1e-8 && skew>same.Length(),"parallel gradients have sqrt(2) stretch");
        var p=new Vector3(0,.003f,0);
        check("rock grain stretch scales the vertical derivative conservatively",
            Footprint(p*new Vector3(1,1.6f,1),Vector3.Zero)>Footprint(p,Vector3.Zero),"1.6x vertical");
        // Monotonic unresolved bands guarantee no reappearance as resolution falls.
        bool monotone=true;
        double prevRock=0,prevSoil=0;
        for(var i=0;i<=256;i++)
        {
            var fp=i*.0005;
            var r=Smooth(.0044,.012,fp);var s=Smooth(.026,.099,fp);
            monotone &= r>=prevRock && s>=prevSoil;
            prevRock=r; prevSoil=s;
        }
        check("footprint fades stay bounded and monotone over zoom",monotone && prevRock==1 && prevSoil==1,"257 footprints");

        var flag=PilotShaderSources.ScopeFootprintVariable;
        const string look="PLANETARY_ROCK_LOOK";
        var saved=Environment.GetEnvironmentVariable(flag);
        var savedLook=Environment.GetEnvironmentVariable(look);
        try
        {
            foreach(var mode in new string?[]{null,"1","mask","ids"})
            {
                Environment.SetEnvironmentVariable(look,mode);
                foreach(var soil in new[]{false,true})
                {
                    Environment.SetEnvironmentVariable(flag,null);
                    var off=PilotShaderSources.Terrain(folder,dust:false,grain:true,soil:soil,relief:soil,atmosphere:true);
                    Environment.SetEnvironmentVariable(flag,"1");
                    var on=PilotShaderSources.Terrain(folder,dust:false,grain:true,soil:soil,relief:soil,atmosphere:true);
                    new SpirvInterface(on).PushLayout();
                    var change=soil && mode is not ("mask" or "ids");
                    check($"scope footprint {(change?"changes local material":"preserves non-local/diagnostic material")} ({mode??"off"}, soil={soil})",
                        off.AsSpan().SequenceEqual(on)!=change,$"{off.Length}/{on.Length} bytes");
                }
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(flag,saved);
            Environment.SetEnvironmentVariable(look,savedLook);
        }
    }
}
