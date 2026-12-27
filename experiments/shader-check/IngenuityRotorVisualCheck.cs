using System.Numerics;
namespace PlanetaryExpeditions;

internal static class IngenuityRotorVisualCheck
{
    internal static int Run()
    {
        int n=0;
        void C(bool pass,string label){if(!pass)throw new InvalidDataException("rotor visual FAIL "+label);n++;Console.WriteLine("PASS rotor visual "+label);}
        double rate=FlightPresentation.VisualRpm*Math.Tau/60;
        C(Math.Abs(rate-265.6740187)<.001,"NASA early flight nominal render rate");
        C(FlightPresentation.LegacySpin(.25f,false)==1.25f,"legacy fallback exact");
        C(Math.Abs(FlightPresentation.LegacySpin(.001f,true)-rate*.001)<1e-5,"legacy opt-in nominal angular increment");
        foreach(float t in new[]{0,.001f,.125f,10f,3650f})
        {
            var pose=new FlightPresentation(Vector3.One,.3f,t);
            var spin=FlightPresentation.LegacySpin(t,true);
            var body=pose.Part(0);
            double Err(float actual,float expected)=>Math.Abs(Math.IEEERemainder(actual-expected,Math.Tau));
            C(Err(pose.Part(1).W,body.W+spin)<1e-6&&Err(pose.Part(2).W,body.W-spin)<1e-6,"same bounded normal/instanced counterrotation at "+t);
        }
        C(Math.Abs(RotorExposure.PatternHz(2537)-84.5666666667)<1e-8&&Math.Abs(RotorExposure.AliasHz(2537,60)-24.5666666667)<1e-8&&
            Math.Abs(RotorExposure.AliasHz(2537,30)+5.4333333333)<1e-8,"sample alias independent from physical rate");
        Vertex V(float x,float z)=>new(new(x,.4f,z),Vector3.UnitY,new(.3f));
        Vertex[] mesh=[V(.2f,-.04f),V(.6f,-.04f),V(.6f,.04f),
            V(.2f,-.04f),V(.6f,.04f),V(.2f,.04f),
            V(-.2f,-.04f),V(-.6f,-.04f),V(-.6f,.04f),
            V(-.2f,-.04f),V(-.6f,.04f),V(-.2f,.04f),
            V(0,0),V(.04f,0),V(0,.04f)];
        var sharp=RotorExposure.Bake(mesh,2537);
        var mean=RotorExposure.Bake(mesh,2537,true);
        var duplicate=RotorExposure.Bake([..mesh,..mesh[..12]],2537,true);
        C(mean.Hub.SequenceEqual(sharp.Hub)&&mean.Hub.SequenceEqual(mesh[12..]),"hub exact; no hub blur");
        C(mean.Exposure.SequenceEqual(duplicate.Exposure),"duplicate triangle cannot inflate mean");
        var rings=mean.Exposure.GroupBy(v=>MathF.Round(new Vector2(v.Position.X,v.Position.Z).Length(),4)).ToArray();
        C(rings.All(r=>r.Select(v=>v.Normal.X).Distinct().Count()==1)&&mean.Exposure.Any(v=>v.Normal.X>.01f),"full-turn constant azimuth per ring nonzero, no phase modulation");
        var ring=rings.MinBy(g=>Math.Abs(g.Key-.4f))!.DistinctBy(v=>v.Position).ToArray();
        var radius=ring.Average(v=>new Vector2(v.Position.X,v.Position.Z).Length());var exact=2*Math.Asin(.04/radius)*180/Math.PI/180;
        C(ring.Length==360&&Math.Abs(ring.Average(v=>v.Normal.X)-exact)<.006,"independent rectangle angular mean conserved");
        var shortRing=sharp.Exposure.Where(v=>MathF.Round(new Vector2(v.Position.X,v.Position.Z).Length(),4)==MathF.Round(radius,4)).DistinctBy(v=>v.Position).ToArray();
        C(shortRing.Length==360&&shortRing.Any(v=>v.Normal.X==0)&&shortRing.Any(v=>v.Normal.X>0),"old short shutter still phase sensitive");
        C(mean.Exposure.All(v=>v.Normal.X>=0&&v.Normal.X<=1&&float.IsFinite(v.Color.X))&&
          mean.Exposure.Length==sharp.Exposure.Length,"bounded coverage and unchanged mesh budget");
        Console.WriteLine("INGENUITY ROTOR VISUAL "+n+" CPU controls; no original video, physical camera, native image, shadow or GPU performance measured.");
        return 0;
    }
}
