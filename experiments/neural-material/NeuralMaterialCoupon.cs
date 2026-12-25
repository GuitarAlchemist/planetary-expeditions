using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using Brutal.ShaderCApi;

namespace PlanetaryExpeditions;

/// <summary>A tiny fitted material field, not an image generator or a production PBR model.
/// A fixed ReLU feature layer and ridge-regressed output layer: UV -> base RGB + roughness.
/// The weight file is the sole inference input; training is an offline CPU experiment.</summary>
internal sealed class NeuralMaterialCoupon
{
    private const int Hidden = 24;
    private const int Features = Hidden + 1;
    private const int Channels = 4;
    private readonly float[,] hidden = new float[Hidden, 3];
    private readonly float[,] output = new float[Features, Channels];

    // Independent target: a smooth synthetic mineral/dust mixture. No NASA or
    // ComfyUI assets, no learned normals, illumination, or reflectance claim.
    internal static Vector4 Target(double u, double v)
    {
        var dust = .50 + .20 * Math.Sin(5*u + 2*v) + .18 * Math.Cos(4*v - 2*u);
        var mineral = .50 + .24 * Math.Cos(4*u - 3*v);
        return new((float)(.24 + .30*dust + .10*mineral),
            (float)(.12 + .22*dust + .05*mineral),
            (float)(.07 + .15*dust + .03*mineral),
            (float)(.60 + .20*dust - .15*mineral));
    }

    private const string Header = "# neural-coupon-v1; UV [0,1]^2; 24 fixed ReLU; 4 linear outputs; 17x17 train grid; ridge=1e-6";
    internal static NeuralMaterialCoupon Fit()
    {
        var model = new NeuralMaterialCoupon();
        // Four directional families, six breakpoints each. Normals/breakpoints
        // fixed before fitting; only the output layer learns. No random state.
        for (int i=0; i<Hidden; i++)
        {
            (float x,float y) = (i/6) switch { 0 => (1f,0f), 1 => (0f,1f), 2 => (1f,1f), _ => (1f,-1f) };
            var t=(i%6)/5f;
            float lo=Math.Min(0,x)+Math.Min(0,y), hi=Math.Max(0,x)+Math.Max(0,y);
            model.hidden[i,0]=x; model.hidden[i,1]=y; model.hidden[i,2]=-(lo+t*(hi-lo));
        }
        var normal=new double[Features,Features+Channels];
        for(int j=0;j<=16;j++) for(int i=0;i<=16;i++)
        {
            double u=i/16.0,v=j/16.0;
            var h=model.FeaturesAt(u,v); var y=Target(u,v);
            for(int a=0;a<Features;a++)
            {
                for(int b=0;b<Features;b++)normal[a,b]+=h[a]*h[b];
                for(int c=0;c<Channels;c++)normal[a,Features+c]+=h[a]*y[c];
            }
        }
        for(int i=0;i<Features;i++)normal[i,i]+=1e-6;
        // Small dense pivoted Gauss-Jordan solve of all four output channels.
        for(int p=0;p<Features;p++)
        {
            int pivot=p;
            for(int i=p+1;i<Features;i++)if(Math.Abs(normal[i,p])>Math.Abs(normal[pivot,p]))pivot=i;
            for(int c=p;c<Features+Channels;c++)(normal[p,c],normal[pivot,c])=(normal[pivot,c],normal[p,c]);
            var d=normal[p,p];
            for(int c=p;c<Features+Channels;c++)normal[p,c]/=d;
            for(int r=0;r<Features;r++)if(r!=p)
            {
                var factor=normal[r,p];
                for(int c=p;c<Features+Channels;c++)normal[r,c]-=factor*normal[p,c];
            }
        }
        for(int i=0;i<Features;i++)for(int c=0;c<Channels;c++)model.output[i,c]=(float)normal[i,Features+c];
        return model;
    }

    private double[] FeaturesAt(double u,double v)
    {
        var h=new double[Features];h[0]=1;
        for(int i=0;i<Hidden;i++)h[i+1]=Math.Max(0,hidden[i,0]*u+hidden[i,1]*v+hidden[i,2]);
        return h;
    }

    internal Vector4 Evaluate(float u,float v)
    {
        var result=ReadOutput(0);
        for(int i=0;i<Hidden;i++)result+=ReadOutput(i+1)*MathF.Max(0,hidden[i,0]*u+hidden[i,1]*v+hidden[i,2]);
        return result;
        Vector4 ReadOutput(int i)=>new(output[i,0],output[i,1],output[i,2],output[i,3]);
    }

    private static string Number(float f)=>f.ToString("G9",CultureInfo.InvariantCulture);
    private static string Glsl(float f)
    {
        var s=Number(f);
        return s.Contains('.')||s.Contains('E')?s:s+".0";
    }
    internal string Serialize()
    {
        var lines=new List<string>{Header};
        for(int i=0;i<Hidden;i++)lines.Add(string.Join(",",Enumerable.Range(0,3).Select(c=>Number(hidden[i,c]))));
        for(int i=0;i<Features;i++)lines.Add(string.Join(",",Enumerable.Range(0,Channels).Select(c=>Number(output[i,c]))));
        return string.Join("\n",lines)+"\n";
    }
    internal static NeuralMaterialCoupon Load(string folder)
    {
        var lines=File.ReadAllLines(Path.Combine(folder,"weights.csv"));
        if(lines.Length!=1+Hidden+Features || lines[0]!=Header)throw new InvalidDataException("Unexpected neural coupon version/shape.");
        var model=new NeuralMaterialCoupon();
        for(int i=0;i<Hidden+Features;i++)
        {
            var values=lines[i+1].Split(',').Select(s=>float.Parse(s,CultureInfo.InvariantCulture)).ToArray();
            var target=i<Hidden?model.hidden:model.output;
            if(values.Length!=target.GetLength(1)||!values.All(float.IsFinite))throw new InvalidDataException("Invalid neural coupon weights.");
            for(int c=0;c<values.Length;c++)target[i<Hidden?i:i-Hidden,c]=values[c];
        }
        return model;
    }
    internal static string Hash(string folder)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(folder,"weights.csv"))));
    internal string Shader(bool neural)
    {
        if(!neural)return """
            vec4 material(vec2 uv) {
                float d=.50+.20*sin(5.*uv.x+2.*uv.y)+.18*cos(4.*uv.y-2.*uv.x);
                float m=.50+.24*cos(4.*uv.x-3.*uv.y);
                return vec4(.24+.30*d+.10*m,.12+.22*d+.05*m,.07+.15*d+.03*m,.60+.20*d-.15*m);
            }
            """;
        string Vec(int i)=>"vec4("+string.Join(",",Enumerable.Range(0,Channels).Select(c=>Glsl(output[i,c])))+")";
        var lines=new List<string>{"vec4 material(vec2 uv) {","vec4 y = "+Vec(0)+";"};
        for(int i=0;i<Hidden;i++)lines.Add("y += "+Vec(i+1)+" * max(0.0, dot(vec2("+Glsl(hidden[i,0])+","+Glsl(hidden[i,1])+"), uv) + "+Glsl(hidden[i,2])+");");
        lines.Add("return y; }");
        return string.Join("\n",lines);
    }

    internal byte[] CompileFragment(string temporalFolder,bool neural) =>
        ShaderSources.Compile(Path.Combine(temporalFolder,"near-input.frag"),ShaderKind.FragmentShader,s=>
        {
            const string main="void main()", ground="vec4(1, 0, 0, 1)";
            if(s.Split(main).Length!=2||s.Split(ground).Length!=2)
                throw new InvalidDataException("The near-input coupon injection seam has changed.");
            return s.Replace(main, "layout(location = 3) in vec2 materialUv;\n"+Shader(neural)+"\n"+main)
                    .Replace(ground, "material(materialUv)");
        });

    // The ground quad is z=-10, x in [-2,+2], y in [-1.5,+1.5].
    // Independent pinhole coordinates, including raster jitter; no mesh UV math.
    internal static Vector2 OracleUv(int x,int y,Vector2 jitter,float eye)
        =>new((float)((eye+(x+.5-jitter.X-320)*10/800)/4+.5),
            (float)(-(y+.5-jitter.Y-240)*10/800/3+.5));

    internal static void Check(string folder,string temporalFolder,Action<bool,string> check)
    {
        var model=Load(folder);
        // Frozen inference artifact has a stable identity. Re-fitting on a different
        // CPU/JIT may round least-squares weights differently; compare predictions.
        const string expectedHash = "DEBFF655D11D22570786118A52978BA4DCCACED71ECAFD56A8F40F346B2A8A93";
        check(Hash(folder)==expectedHash,"committed v1 weight artifact SHA256 matches");
        var refit=Fit();
        float refitError=0;
        for(int y=0;y<41;y++)for(int x=0;x<43;x++)
        {
            float u=(x+.37f)/43,v=(y+.61f)/41;
            var delta=Vector4.Abs(model.Evaluate(u,v)-refit.Evaluate(u,v));
            refitError=Math.Max(refitError,Math.Max(Math.Max(delta.X,delta.Y),Math.Max(delta.Z,delta.W)));
        }
        check(refitError<=2e-5,$"refit held-out prediction agreement max={refitError:G6}");
        Console.WriteLine("REFIT exact bytes="+(model.Serialize()==refit.Serialize()));
        var samples=Measure(model);
        check(samples.InRange&&samples.Rmse<.018&&samples.Max<.075,
            $"held-out 1763 UV points, {samples.Count} channels: RMSE={samples.Rmse:F6}, max={samples.Max:F6}");
        var mutant=Load(folder);
        Array.Clear(mutant.output); // test real inference with a broken learned layer
        var broken=Measure(mutant);
        check(broken.Rmse>.018,$"zeroed learned layer rejected, RMSE={broken.Rmse:F6}");
        var vertex=ShaderSources.Compile(Path.Combine(temporalFolder,"motion.vert"),ShaderKind.VertexShader,s=>
            s.Replace("#version 450","#version 450\n#define NEAR_WITNESS\n#define MOVING_PART\n#define NEURAL_COUPON"));
        check(vertex.Length>20,"coupon local UV varying compiles");
        var off=model.CompileFragment(temporalFolder,false);var on=model.CompileFragment(temporalFolder,true);
        check(off.Length>20&&on.Length>20&&!off.SequenceEqual(on),"OFF analytic and ON fitted fragment both compile to distinct SPIR-V");
        Console.WriteLine("NEURAL COUPON weights SHA256="+Hash(folder));
        Console.WriteLine("GPU NOT_MEASURED: no Tensor/core claim, no Jezero/NASA realism claim.");
    }
    private static (double Rmse,double Max,bool InRange,int Count) Measure(NeuralMaterialCoupon model)
    {
        double squared=0,max=0;int count=0;bool inRange=true;
        // Disjoint held-out offset lattice: intentionally excludes train grid.
        for(int y=0;y<41;y++)for(int x=0;x<43;x++)
        {
            float u=(x+.37f)/43,v=(y+.61f)/41;
            var truth=Target(u,v);var got=model.Evaluate(u,v);
            for(int c=0;c<Channels;c++)
            {
                double d=got[c]-truth[c];squared+=d*d;max=Math.Max(max,Math.Abs(d));count++;
                inRange &= got[c]>=0&&got[c]<=1&&float.IsFinite(got[c]);
            }
        }
        return (Math.Sqrt(squared/count),max,inRange,count);
    }

    /// <summary>Independent error ledger for actual Vulkan color/roughness readbacks.
    /// The renderer still verifies IDs, depth and motion against the temporal oracle.</summary>
    internal sealed class Readback(NeuralMaterialCoupon model,bool neural)
    {
        private int count;
        private double squared,max,agreement;
        internal void Observe(Vector4 actual,int x,int y,Vector2 jitter,float eye)
        {
            var uv=OracleUv(x,y,jitter,eye);
            var truth=Target(uv.X,uv.Y);
            var expected=neural?model.Evaluate(uv.X,uv.Y):truth;
            for(int c=0;c<Channels;c++)
            {
                var got=actual[c];
                if(!float.IsFinite(got)||got<0||got>1)throw new InvalidOperationException("Out-of-range material channel.");
                var error=(double)got-truth[c];
                squared+=error*error;max=Math.Max(max,Math.Abs(error));
                agreement=Math.Max(agreement,Math.Abs((double)got-expected[c]));count++;
            }
        }
        internal void Report(string name)
        {
            if(count==0)throw new InvalidOperationException("No material samples.");
            var rms=Math.Sqrt(squared/count);
            if(agreement>2e-5||rms>(neural?.018:2e-5)||max>(neural?.075:2e-5))
                throw new InvalidOperationException($"Material disagreement {agreement:G6}, target RMSE {rms:G6}, max {max:G6}");
            Console.WriteLine($"GPU MATERIAL {(neural?"ON":"OFF")} {name}: {count/4} pixels, RMSE={rms:F6}, max={max:F6}, CPU agreement max={agreement:G6}");
        }
    }
}
