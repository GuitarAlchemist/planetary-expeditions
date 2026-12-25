using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using PlanetaryExpeditions;

internal static class ScopeRegolithCheck
{
    static double Smooth(double l,double h,double v){var t=Math.Clamp((v-l)/(h-l),0,1);return t*t*(3-2*t);}
    static double Keep(double coverage)=>1-Smooth(.20,.63,coverage);
    static Vector3 Kernel(Vector2 q)
    {
        var t=Math.Max(0,1-Vector2.Dot(q,q));
        return new(t*t*t,-6*q.X*t*t,-6*q.Y*t*t);
    }
    public static void Run(string folder,Action<string,bool,string> check)
    {
        var source=File.ReadAllText(PilotShaderSources.PathOf(folder,"scope-regolith.glsl"));
        var pattern=@"regolithGrains\(p,dpdx,dpdy,([-.\d]+),([-.\d]+),([-.\d]+),0x([a-f0-9]+)u,density\)";
        double D(Match m,int i)=>double.Parse(m.Groups[i].Value,CultureInfo.InvariantCulture);
        var bands=Regex.Matches(source,pattern).ToArray();
        check("regolith uses three independently seeded physical grain populations",bands.Length==3&&bands.Select(m=>m.Groups[4].Value).Distinct().Count()==3&&bands.All(m=>D(m,1) is >=.0003 and <=.0025&&D(m,2)/D(m,1)<.026),
            $"{bands.Length} cell scales, hash seeds and height ratios");
        check("compact grain kernel is zero outside its support",Kernel(new(1,0))==Vector3.Zero && Kernel(new(2,2))==Vector3.Zero,"value and tangent gradient");
        // Numerical slope oracle independent of analytic derivative.
        double maxDerivativeError=0;
        var rng=new Random(20261224);
        for(var n=0;n<256;n++)
        {
            var q=new Vector2((float)(rng.NextDouble()*2-1),(float)(rng.NextDouble()*2-1));
            const float e=.0002f;
            var analytic=Kernel(q);
            var x=(Kernel(q+new Vector2(e,0)).X-Kernel(q-new Vector2(e,0)).X)/(2*e);
            var y=(Kernel(q+new Vector2(0,e)).X-Kernel(q-new Vector2(0,e)).X)/(2*e);
            maxDerivativeError=Math.Max(maxDerivativeError,Math.Max(Math.Abs(x-analytic.Y),Math.Abs(y-analytic.Z)));
        }
        check("compact support slope equals finite-difference height derivative",maxDerivativeError<.002,$"max error {maxDerivativeError:E3}");
        // Compare shader's 2x2 Gaussian quadrature against an independent 48x48
        // midpoint box integration of the same kernel, including clipped edges.
        double maxError=0;
        for(var n=0;n<256;n++)
        {
            var q=new Vector2((float)(rng.NextDouble()*2-1),(float)(rng.NextDouble()*2-1));
            var dx=new Vector2((float)(rng.NextDouble()-.5),(float)(rng.NextDouble()-.5));
            var dy=new Vector2((float)(rng.NextDouble()-.5),(float)(rng.NextDouble()-.5));
            var coverage=.5*(dx.Length()+dy.Length());var attenuation=Keep(coverage);
            var sx=dx*.288675134594813f;var sy=dy*.288675134594813f;
            var mid=Kernel(q);var box=.25f*(Kernel(q+sx+sy)+Kernel(q+sx-sy)+Kernel(q-sx+sy)+Kernel(q-sx-sy));
            var candidate=(float)attenuation*Vector3.Lerp(mid,box,(float)Smooth(.06,.18,coverage));
            Vector3 reference=default;
            for(var i=0;i<48;i++)
            for(var j=0;j<48;j++)
                reference+=Kernel(q+dx*((i+.5f)/48-.5f)+dy*((j+.5f)/48-.5f));
            reference*=((float)attenuation/(48*48));
            maxError=Math.Max(maxError,Vector3.Distance(reference,candidate));
        }
        check("projected quadrature agrees with independent high-sample pixel integration",maxError<.06,$"max normalized vector error {maxError:E3}");
        check("unresolved compact kernels fade exactly and monotonically",Keep(.63)==0&&Keep(1.0)==0&&Enumerable.Range(0,1000).All(i=>Keep(i*.001)>=Keep((i+1)*.001)),"1000 coverage steps");
        check("coarse granules remain visible at actual 71.5x footprint but finer grains vanish conservatively",
            Keep(.5*(.059852675/720)* (1+1/.39195126)/(.29*.0024))>.9 &&
            Keep(.5*(.059852675/720)*(1+1/.39195126)/(.29*.00032))==0,"actual scope receipt geometry");
        check("at 1000x sub-millimetre granules are resolved",Keep(.5*(.004280997/720)*(1+1/.39195126)/(.29*.00032))>.9,"actual extreme receipt geometry");
        const string scope="PLANETARY_SCOPE_FOOTPRINT",look="PLANETARY_ROCK_LOOK";
        var flag=PilotShaderSources.ScopeRegolithVariable;
        var saved=Environment.GetEnvironmentVariable(flag);var savedLook=Environment.GetEnvironmentVariable(look);
        var savedScope=Environment.GetEnvironmentVariable(scope);
        try
        {
            // Optional exact pre-change shader folder: prove OFF without depending on a stale executable.
            var baseline=Environment.GetEnvironmentVariable("PLANETARY_SCOPE_REGOLITH_BASELINE");
            if(baseline is not null)
            {
                Environment.SetEnvironmentVariable(flag,null);
                foreach(var oldScope in new string?[]{null,"1"})
                foreach(var mode in new string?[]{null,"1","mask","ids"})
                foreach(var soil in new[]{false,true})
                {
                    Environment.SetEnvironmentVariable(scope,oldScope);
                    Environment.SetEnvironmentVariable(look,mode);
                    var old=PilotShaderSources.Terrain(baseline,false,true,soil:soil,relief:soil,atmosphere:true);
                    var current=PilotShaderSources.Terrain(folder,false,true,soil:soil,relief:soil,atmosphere:true);
                    check($"regolith OFF exact pre-change SPIR-V (scope={oldScope??"off"}, look={mode??"off"}, soil={soil})",
                        old.AsSpan().SequenceEqual(current),$"{old.Length}/{current.Length} bytes");
                }
            }
            Environment.SetEnvironmentVariable(scope,"1");
            foreach(var mode in new string?[]{null,"1","mask","ids"})
            foreach(var soil in new[]{false,true})
            {
                Environment.SetEnvironmentVariable(look,mode);
                Environment.SetEnvironmentVariable(flag,null);
                var off=PilotShaderSources.Terrain(folder,false,true,soil:soil,relief:soil,atmosphere:true);
                Environment.SetEnvironmentVariable(flag,"1");
                var on=PilotShaderSources.Terrain(folder,false,true,soil:soil,relief:soil,atmosphere:true);
                new SpirvInterface(on).PushLayout();
                var change=soil&&mode is not ("mask" or "ids");
                check($"metric regolith {(change?"changes local soil":"preserves non-local and diagnostic path")} ({mode??"off"}, soil={soil})",
                    off.AsSpan().SequenceEqual(on)!=change,$"{off.Length}/{on.Length} bytes");
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(flag,saved);Environment.SetEnvironmentVariable(look,savedLook);
            Environment.SetEnvironmentVariable(scope,savedScope);
        }
    }
}
