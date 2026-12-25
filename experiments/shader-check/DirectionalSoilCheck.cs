using System.Numerics;
using System.Security.Cryptography;
using PlanetaryExpeditions;

internal static class DirectionalSoilCheck
{
    private const int Edge = 512;
    private const int Taps = 4;
    private const string AssetVariable = "PLANETARY_DIRECTIONAL_SOIL_ASSETS";
    private const string BaselineVariable = "PLANETARY_DIRECTIONAL_SOIL_BASELINE";

    private readonly record struct Filter(Vector2 Major, double Lod, double Blend);

    // Mirror the mathematical contract in texel units, deliberately using doubles for the eigenvalues.
    private static Filter Plan(Vector2 dx, Vector2 dy)
    {
        double a=(double)dx.X*dx.X+(double)dy.X*dy.X, b=(double)dx.Y*dx.Y+(double)dy.Y*dy.Y;
        double c=(double)dx.X*dx.Y+(double)dy.X*dy.Y;
        double lambda=.5*(a+b+Math.Sqrt((a-b)*(a-b)+4*c*c));
        var major=Math.Sqrt(lambda);
        if (major<=1) return new(Vector2.Zero,0,0);
        var minor=Math.Abs((double)dx.X*dy.Y-(double)dx.Y*dy.X)/major;
        var t=Math.Clamp(major/Math.Max(1,minor)-1.5,0,1);
        var blend=t*t*(3-2*t);
        if (blend<=0) return new(Vector2.Zero,0,0);
        var axis=Vector2.Normalize(a>=b ? new((float)(lambda-b),(float)c) : new((float)c,(float)(lambda-a)));
        return new(axis*(float)major,Math.Clamp(Math.Log2(Math.Max(1,Math.Max(minor,major/Taps))),0,9),blend);
    }

    private static double IsotropicLod(Vector2 dx,Vector2 dy)=>Math.Clamp(Math.Log2(Math.Max(1,Math.Max(dx.Length(),dy.Length()))),0,9);

    private static double Directional(Func<Vector2,double,double> sample,Vector2 point,Vector2 dx,Vector2 dy)
    {
        var plan=Plan(dx,dy);
        if(plan.Blend==0) return sample(point,IsotropicLod(dx,dy));
        double sum=0;
        for(int k=0;k<Taps;k++) sum+=sample(point+plan.Major*((k+.5f)/Taps-.5f),plan.Lod);
        if(plan.Blend==1) return sum/Taps;
        return sample(point,IsotropicLod(dx,dy))*(1-plan.Blend)+sum/Taps*plan.Blend;
    }

    internal static void Run(string folder,Action<string,bool,string> check)
    {
        var glsl=File.ReadAllText(PilotShaderSources.PathOf(folder,"soil-footprint-filter.glsl"));
        check("directional soil GLSL uses the bounded symmetric sample contract",new[]{"uv-0.375*", "uv-0.125*", "uv+0.125*", "uv+0.375*"}.All(glsl.Contains)
            &&glsl.Contains("major*0.25")&&glsl.Contains("smoothstep(1.5,2.5,ratio)")&&glsl.Split("textureLod(").Length==5,"four taps and explicit cap, continuous transition");
        check("directional soil leaves magnification and isotropic footprints on original sampler",
            Plan(new(.5f,0),new(0,.8f)).Blend==0 && Plan(new(20,0),new(0,20)).Blend==0,"no sample-budget increase");
        var test=Plan(new(32,0),new(0,2));
        check("directional soil has a four-tap anisotropy cap",test.Blend==1 && Math.Abs(test.Lod-3)<1e-10 && Math.Abs(test.Major.Length()-32)<1e-6,"32x2 texels -> 4 taps at mip 3");
        var threshold=Plan(new(2,0),new(0,1));
        check("directional soil blends at the anisotropy threshold",Math.Abs(threshold.Blend-.5)<1e-10,"continuous transition at ratio 2");
        // A planar sinusoid has a closed-form exact rectangular average, independent of the filter implementation.
        // One varies across the short axis (resolved); the other along the major (unresolved at an integer number of periods).
        double Sinc(double t)=>Math.Abs(t)<1e-12?1:Math.Sin(t)/t;
        const double frequency=1.0/16;
        double Wave(Vector2 p,double lod,bool cross)=>.5+.5*Math.Cos(2*Math.PI*frequency*(cross?p.Y:p.X))*Sinc(Math.PI*frequency*Math.Pow(2,lod));
        double exactCross=.5+.5*Sinc(Math.PI*frequency*2);
        double exactAlong=.5+.5*Sinc(Math.PI*frequency*32);
        var longAxis=new Vector2(32,0); var shortAxis=new Vector2(0,2);
        var cross=Directional((p,l)=>Wave(p,l,true),Vector2.Zero,longAxis,shortAxis);
        var along=Directional((p,l)=>Wave(p,l,false),Vector2.Zero,longAxis,shortAxis);
        var old=Wave(Vector2.Zero,IsotropicLod(longAxis,shortAxis),true);
        check("directional soil retains more resolved cross-axis contrast than isotropic mip",Math.Abs(cross-exactCross)<Math.Abs(old-exactCross),$"exact={exactCross:F4}, old={old:F4}, candidate={cross:F4}");
        check("directional soil does not resurrect the unresolved major-axis sinusoid",Math.Abs(along-exactAlong)<1e-5,$"exact={exactAlong:F4}, candidate={along:F4}");
        var rotated=Plan(new(0,32),new(-2,0));
        check("directional soil handles rotated and rank-deficient footprints without NaN",Math.Abs(rotated.Major.Y)==32&&rotated.Lod==test.Lod&&Plan(new(32,10),new(0,0)).Lod>0,"rotated and degenerate Jacobians");
        var rng=new Random(230724);
        double eigenResidual=0,flipResidual=0;
        for(int k=0;k<256;k++)
        {
            var u=new Vector2((float)(rng.NextDouble()*60-30),(float)(rng.NextDouble()*60-30));
            var v=new Vector2((float)(rng.NextDouble()*10-5),(float)(rng.NextDouble()*10-5));
            var p=Plan(u,v);var q=Plan(-v,u);
            if(p.Blend==0)continue;
            var unit=Vector2.Normalize(p.Major);
            var m=Vector2.Dot(u,unit)*u+Vector2.Dot(v,unit)*v;
            eigenResidual=Math.Max(eigenResidual,(m-p.Major.LengthSquared()*unit).Length()/p.Major.LengthSquared());
            flipResidual=Math.Max(flipResidual,Math.Max(Math.Abs(p.Lod-q.Lod),Math.Min(Vector2.Distance(p.Major,q.Major),Vector2.Distance(p.Major,-q.Major))));
        }
        check("directional soil major axis satisfies independent matrix residual and derivative-axis swap",eigenResidual<2e-6&&flipResidual<2e-6,$"residual={eigenResidual:E2}, swapped={flipResidual:E2}");

        var flag=PilotShaderSources.DirectionalSoilVariable;
        const string look="PLANETARY_ROCK_LOOK", scope="PLANETARY_SCOPE_FOOTPRINT", regolith="PLANETARY_SCOPE_REGOLITH";
        string[] variables=[flag,look,scope,regolith];
        var saved=variables.Select(Environment.GetEnvironmentVariable).ToArray();
        try
        {
            var baseline=Environment.GetEnvironmentVariable(BaselineVariable);
            foreach(string? rock in new string?[]{null,"1","mask","ids"})
            foreach(bool soil in new[]{false,true})
            foreach(bool probe in new[]{false,true})
            {
                Environment.SetEnvironmentVariable(look,rock);
                Environment.SetEnvironmentVariable(scope,"1");
                Environment.SetEnvironmentVariable(regolith,"1");
                Environment.SetEnvironmentVariable(flag,null);
                var off=PilotShaderSources.Terrain(folder,false,true,soil:soil,relief:soil,atmosphere:true,probe:probe);
                if(baseline is not null)
                {
                    var prior=PilotShaderSources.Terrain(baseline,false,true,soil:soil,relief:soil,atmosphere:true,probe:probe);
                    check($"directional soil OFF SPIR-V exact (rock={rock??"off"}, soil={soil}, probe={probe})",off.SequenceEqual(prior),$"{off.Length}/{prior.Length}");
                }
                Environment.SetEnvironmentVariable(flag,"1");
                var on=PilotShaderSources.Terrain(folder,false,true,soil:soil,relief:soil,atmosphere:true,probe:probe);
                var expected=soil&&!probe&&rock is not ("mask" or "ids");
                new SpirvInterface(on).PushLayout();
                check($"directional soil confined to beauty soil path (rock={rock??"off"}, soil={soil}, probe={probe})",!off.SequenceEqual(on)==expected,$"{off.Length}/{on.Length}");
            }
        }
        finally { for(int i=0;i<variables.Length;i++)Environment.SetEnvironmentVariable(variables[i],saved[i]); }

        if(Environment.GetEnvironmentVariable(AssetVariable) is {} assets) RealTextureWitness(assets,check);
        else Console.WriteLine("NOT_MEASURED directional soil asset comparison: no explicit local asset path");
    }

    private static void RealTextureWitness(string assets,Action<string,bool,string> check)
    {
        // Real authored Blender textures (not NASA reflectance measurements). Independent oracle integrates level-0
        // periodically wrapped bilinear texels over the full projected parallelogram, not the four-tap line or mip chain.
        // Fixed seed/size/threshold: candidate must beat the old estimate on both material layers and both payloads.
        foreach(var (name,srgb) in new[]{("jezero-soil-albedo.rgba",true),("jezero-soil-data.rgba",false)})
        {
            var bytes=File.ReadAllBytes(Path.Combine(assets,name));
            check($"directional soil texture is the renderer's complete 512px / 2 layer / 10 mip layout ({name})",bytes.Length==2796200,Convert.ToHexString(SHA256.HashData(bytes)));
            for(int layer=0;layer<2;layer++)
            {
                var texture=new Tile(bytes,layer,srgb);
                var rng=new Random(230812+layer);
                double old=0, candidate=0, convergence=0;
                const int count=256, samples=48;
                for(int k=0;k<count;k++)
                {
                    var p=new Vector2((float)(rng.NextDouble()*Edge),(float)(rng.NextDouble()*Edge));
                    var az=(float)(rng.NextDouble()*Math.Tau);
                    var e=new Vector2(MathF.Cos(az),MathF.Sin(az));
                    var n=new Vector2(-e.Y,e.X);
                    var r=(float)(rng.NextDouble()*Math.Tau);
                    var major=(float)(8+40*rng.NextDouble());var minor=(float)(1+2*rng.NextDouble());
                    var dx=e*(major*MathF.Cos(r))+n*(minor*MathF.Sin(r));
                    var dy=e*(-major*MathF.Sin(r))+n*(minor*MathF.Cos(r));
                    var truth=Box(texture,p,dx,dy,samples);
                    if(k<8)convergence=Math.Max(convergence,Math.Abs(truth-Box(texture,p,dx,dy,2*samples)));
                    var iso=texture.Sample(p,IsotropicLod(dx,dy));
                    var dir=Directional(texture.Sample,p,dx,dy);
                    old+=(iso-truth)*(iso-truth);candidate+=(dir-truth)*(dir-truth);
                }
                var before=Math.Sqrt(old/count);var after=Math.Sqrt(candidate/count);
                check($"directional soil held-out sampled authored texture ({name} layer {layer})",after<before*.95 && convergence<.005,
                    $"{count} fixed random footprints, RMSE {before:F6} -> {after:F6} ({(1-after/before)*100:F1}%), max 48/96 convergence {convergence:F6}");
                // Translation-only phase trajectories isolate filter-induced temporal error from legitimate surface detail.
                // Compare consecutive samples to independent box integrals, not to an arbitrary low-variance target.
                rng=new Random(230913+layer);
                double isoStepError=0,dirStepError=0;
                const int tracks=16, frames=17;
                for(int k=0;k<tracks;k++)
                {
                    var p=new Vector2((float)(rng.NextDouble()*Edge),(float)(rng.NextDouble()*Edge));
                    var az=(float)(rng.NextDouble()*Math.Tau);
                    var e=new Vector2(MathF.Cos(az),MathF.Sin(az));var n=new Vector2(-e.Y,e.X);
                    var dx=e*(float)(8+40*rng.NextDouble());var dy=n*(float)(1+2*rng.NextDouble());
                    var step=(e+n)*.17f;
                    double oldIso=0,oldDir=0,oldTruth=0;
                    for(int f=0;f<frames;f++)
                    {
                        var point=p+step*f;
                        var truth=Box(texture,point,dx,dy,samples);
                        var iso=texture.Sample(point,IsotropicLod(dx,dy));
                        var dir=Directional(texture.Sample,point,dx,dy);
                        if(f>0)
                        {
                            var isoError=(iso-oldIso)-(truth-oldTruth);var dirError=(dir-oldDir)-(truth-oldTruth);
                            isoStepError+=isoError*isoError;dirStepError+=dirError*dirError;
                        }
                        oldIso=iso;oldDir=dir;oldTruth=truth;
                    }
                }
                var isoRms=Math.Sqrt(isoStepError/(tracks*(frames-1)));var dirRms=Math.Sqrt(dirStepError/(tracks*(frames-1)));
                check($"directional soil phase translation oracle ({name} layer {layer})",dirRms<isoRms,
                    $"{tracks}x{frames-1} phase steps, temporal-delta RMSE {isoRms:F6} -> {dirRms:F6} ({(1-dirRms/isoRms)*100:F1}%)");
            }
        }
    }

    private static double Box(Tile tile,Vector2 point,Vector2 dx,Vector2 dy,int n)
    {
        double sum=0;
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)sum+=tile.Sample(point+dx*((x+.5f)/n-.5f)+dy*((y+.5f)/n-.5f),0);
        return sum/(n*n);
    }

    private sealed class Tile
    {
        private readonly float[][] mips=new float[10][];
        public Tile(byte[] payload,int layer,bool srgb)
        {
            int offset=0;
            var decode=new float[256];
            for(int i=0;i<256;i++){var x=i/255f;decode[i]=srgb?(x<=.04045f?x/12.92f:MathF.Pow((x+.055f)/1.055f,2.4f)):x;}
            for(int k=0;k<mips.Length;k++)
            {
                int size=Edge>>k,pixels=size*size,start=offset+layer*pixels*4;
                mips[k]=new float[pixels];
                for(int i=0;i<pixels;i++)
                {
                    int pixel=start+i*4;
                    mips[k][i]=srgb?.2126f*decode[payload[pixel]]+.7152f*decode[payload[pixel+1]]+.0722f*decode[payload[pixel+2]]:decode[payload[pixel]];
                }
                offset+=pixels*4*2;
            }
        }
        public double Sample(Vector2 p,double lod)
        {
            int lo=(int)lod,hi=Math.Min(9,lo+1);
            var a=Bilinear(p,lo);
            if(lod==lo)return a;
            return a+(Bilinear(p,hi)-a)*(lod-lo);
        }
        private double Bilinear(Vector2 p,int level)
        {
            int size=Edge>>level,mask=size-1;
            var x=p.X/(1<<level)-.5f;var y=p.Y/(1<<level)-.5f;
            int i=(int)MathF.Floor(x),j=(int)MathF.Floor(y);
            float wx=x-i,wy=y-j;
            var v=mips[level];
            var a=v[(j&mask)*size+(i&mask)]*(1-wx)+v[(j&mask)*size+((i+1)&mask)]*wx;
            var b=v[((j+1)&mask)*size+(i&mask)]*(1-wx)+v[((j+1)&mask)*size+((i+1)&mask)]*wx;
            return a*(1-wy)+b*wy;
        }
    }
}
