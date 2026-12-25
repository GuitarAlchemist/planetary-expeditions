using System.Numerics;
using PlanetaryExpeditions;

internal static class RotorExposureCheck
{
    public static void Run(Action<string,bool,string> check)
    {
        var pattern = RotorExposure.PatternHz(2537);
        check("two-blade pattern is 84.57 Hz",Math.Abs(pattern-84.5666666667)<1e-8,$"{pattern:F6}");
        var a=RotorExposure.AliasHz(2537,60);
        var b=RotorExposure.AliasHz(2537,90);
        var cast=RotorExposure.AliasHz(2537,30);
        check("30 Hz Cast samples reverse alias instead of true rotation",cast < -5 && cast > -6,$"{cast:F3} Hz");
        var x=Math.PI*pattern*RotorExposure.ShutterSeconds;
        var response=Math.Sin(x)/x;
        check("centered shutter attenuates the aliased fundamental",response > .7 && response < .85,$"{response:F6} amplitude ratio");
        check("sharp blade reverse alias at 90 and forward alias at 60",a>24 && a<25 && b < -5 && b > -6,$"{a:F3} / {b:F3}");
        Vertex V(float x,float z) => new(new(x,.4f,z),Vector3.UnitY,new(.3f));
        Vertex[] mesh=[V(.2f,-.04f),V(.6f,-.04f),V(.6f,.04f),
            V(.2f,-.04f),V(.6f,.04f),V(.2f,.04f),
            V(-.2f,-.04f),V(-.6f,-.04f),V(-.6f,.04f),
            V(-.2f,-.04f),V(-.6f,.04f),V(-.2f,.04f),
            V(0,0),V(.04f,0),V(0,.04f)];
        var baked=RotorExposure.Bake(mesh,2537);
        var duplicated=RotorExposure.Bake([..mesh,..mesh[..12]],2537);
        check("sharp hub survives while sweep covers blades",baked.Hub.SequenceEqual(mesh[12..]) && baked.Exposure.Any(v=>v.Normal.X>.01f),"hub preserved");
        check("textured hub selection retains exact material vertices",RotorExposure.HubOnly(mesh).SequenceEqual(baked.Hub),"same hub rule and untouched words");
        check("repeated triangles cannot inflate coverage",baked.Exposure.SequenceEqual(duplicated.Exposure),"union coverage");
        check("finite shutter is nominal 1/240s and 63.425 degrees",
            Math.Abs(RotorExposure.ShutterSeconds-1.0/240)<1e-12 &&
            Math.Abs(RotorExposure.ExposureDegrees(2537)-63.425)<1e-8,"centered exposure");
        check("sweep coverage stays bounded and finite",baked.Exposure.All(v=>v.Normal.X>=0 && v.Normal.X<=1 &&
            float.IsFinite(v.Position.X) && float.IsFinite(v.Color.X)),"all vertices");

        // Exact angular overlap of a rectangular, symmetric two-blade silhouette with a shutter interval.
        // Only radii strictly within the rectangular blade span are used; no production sampler here.
        var ring=baked.Exposure.GroupBy(v=>MathF.Round(new Vector2(v.Position.X,v.Position.Z).Length(),4))
            .MinBy(g=>Math.Abs(g.Key-.4f))!.DistinctBy(v=>v.Position).ToArray();
        var r=ring.Average(v=>new Vector2(v.Position.X,v.Position.Z).Length());
        const double shutterDegrees=63.425;
        var width=Math.Asin(.04/r)*180/Math.PI;
        double Angle(Vertex v)=>Math.Atan2(v.Position.Z,v.Position.X)*180/Math.PI;
        double Expected(double t)
        {
            var overlap=0.0;
            for(int i=-3;i<=3;i++)
                overlap+=Math.Max(0,Math.Min(t+shutterDegrees/2,180*i+width)-
                    Math.Max(t-shutterDegrees/2,180*i-width));
            return overlap/shutterDegrees;
        }
        var error=ring.Max(v=>Math.Abs(v.Normal.X-Expected(Angle(v))));
        check("finite rectangular blade convolution matches independent angular-overlap witness",
            ring.Length==360 && error<.025,$"worst absolute coverage error {error:F6}");
        var average=ring.Average(v=>v.Normal.X);
        var analytic=2*width/180;
        check("angular exposure preserves mean occupied silhouette without artificial gain",
            Math.Abs(average-analytic)<.006,$"actual {average:F6}, analytic {analytic:F6}");
        var center=ring.MinBy(v=>Math.Abs(Angle(v)));
        var gap=ring.MinBy(v=>Math.Abs(Angle(v)-90));
        check("centered finite shutter retains blade arcs and empty quadrature gap",
            center.Normal.X>gap.Normal.X && gap.Normal.X==0,$"center {center.Normal.X:F6}, gap {gap.Normal.X:F6}");
        // One sample step at 60 and 90 Hz. A centered exposure must remain phase-sensitive,
        // yet its angular mean is unchanged by rotation. This is not a rendered alias measurement.
        foreach(var hz in new[]{30,60,90})
        {
            var phase=2537*360.0/60/hz;
            var expected=Expected(-phase);
            var witness=ring.MinBy(v=>Math.Abs(Math.IEEERemainder(Angle(v)+phase,360)));
            check($"centered arc tracks phase at {hz} Hz",Math.Abs(witness.Normal.X-expected)<.025,
                $"expected {expected:F6}, actual {witness.Normal.X:F6}");
        }
        // Real assets are optional; the ordinary CI test has no downloaded-data dependency.
        if(Environment.GetEnvironmentVariable("PLANETARY_ROTOR_CHECK_ASSETS") is {} assets)
        {
            for(int i=1;i<=2;i++)
            {
                var path=Path.Combine(assets,$"ingenuity-rotors_{i:00}.f32");
                using var f=new BinaryReader(File.OpenRead(path));
                var vertices=new List<Vertex>();
                Vector3 Read()=>new(f.ReadSingle(),f.ReadSingle(),f.ReadSingle());
                while(f.BaseStream.Position<f.BaseStream.Length)
                    vertices.Add(new(Read()*1.08f,Read(),Read()));
                var timer=System.Diagnostics.Stopwatch.StartNew();
                var actual=RotorExposure.Bake(vertices.ToArray(),2537);
                timer.Stop();
                check($"actual NASA rotor {i}: finite nonempty hub/veil, bounded opacity",
                    actual.Hub.Length>0 && actual.Exposure.Any(v=>v.Normal.X>.01f) &&
                    actual.Exposure.All(v=>v.Normal.X>=0 && v.Normal.X<=1),
                    $"{actual.Hub.Length} hub verts, {actual.Exposure.Length} veil verts, peak {actual.Exposure.Max(v=>v.Normal.X):F3}, CPU bake {timer.ElapsedMilliseconds} ms");
            }
        }
    }
}
