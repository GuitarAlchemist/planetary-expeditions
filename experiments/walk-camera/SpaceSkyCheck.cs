using System.Numerics;
using PlanetaryExpeditions;
using PlanetaryExpeditions.SceneReload;

internal static class SpaceSkyCheck
{
    internal static void Run(Action<string,bool,string> check,string shapes,string mars,string stars)
    {
        Environment.SetEnvironmentVariable("PLANETARY_MOON_SHAPES",shapes);
        Environment.SetEnvironmentVariable("PLANETARY_MARS_TEXTURE",mars);
        Environment.SetEnvironmentVariable("PLANETARY_MOON_REGOLITH",null);
        var marker=new LandingMarker(0,0);
        foreach(var moon in new[]{MoonDestinationPilot.Destination.Phobos,MoonDestinationPilot.Destination.Deimos})
        {
            Environment.SetEnvironmentVariable(SpaceSky.MarsVariable,null);
            var a=MoonDestinationPilot.Create(moon);
            var oldMesh=a.BuildMesh(marker);var old=oldMesh.Vertices;
            Environment.SetEnvironmentVariable(SpaceSky.MarsVariable,"1");
            var b=MoonDestinationPilot.Create(moon);
            var candidateMesh=b.BuildMesh(marker);var candidate=candidateMesh.Vertices;
            check($"{moon} surface material excludes both planet disk forms",oldMesh.Painted==candidate.Length && candidateMesh.Painted==candidate.Length && old.Length>candidate.Length,"bounded material range is identical with disk OFF and ON");
            check($"{moon} analytic Mars replaces only globe suffix",old.Length-candidate.Length==2*280*(140-1)*3&&old.Take(candidate.Length).SequenceEqual(candidate),$"{old.Length/3} -> {candidate.Length/3} triangles; ground exact");
            check($"{moon} viewpoint and collision preserved",a.Eye==b.Eye&&a.Target==b.Target&&a.Gravity==b.Gravity&&a.Ground!(0,0)==b.Ground!(0,0),"same native body and eye");
            var radius=SpaceSky.Radius(moon);var center=SpaceSky.MarsDirection;
            var exact=moon==MoonDestinationPilot.Destination.Phobos?3389.5/9375:3389.5/23457;
            check($"{moon} analytic angular radius matches real mean orbit",Math.Abs(radius-exact)<1e-7,$"diameter={2*Math.Asin(radius)*180/Math.PI:F3} deg");
            double maxError=0;
            for(int i=0;i<1000;i++)
            {
                var angle=Math.Asin(radius)*i/1000;
                var r=Vector3.Normalize(center*(float)Math.Cos(angle)+Vector3.UnitX*(float)Math.Sin(angle));
                var impact=Vector3.Cross(r,center).Length();
                var t=Vector3.Dot(r,center)-MathF.Sqrt(Math.Max(0,radius*radius-impact*impact));
                var hit=t*r-center;
                maxError=Math.Max(maxError,Math.Abs(hit.Length()-radius));
                if(Vector3.Dot(hit,r)>1e-4)throw new InvalidOperationException("back-face solution was chosen");
            }
            check($"{moon} analytic nearest sphere intersection",maxError<2e-6,$"1000 rays, max radius residual {maxError:E2}");
        }
        var quad=SpaceSky.Vertices();
        check("space sky is two triangles per moon",quad.Length==12&&quad.Take(6).All(v=>v.Normal.X==SpaceSky.Radius(MoonDestinationPilot.Destination.Phobos))&&quad.Skip(6).All(v=>v.Normal.X==SpaceSky.Radius(MoonDestinationPilot.Destination.Deimos)),"12 vertices, no planet geometry in shadow pass");
        Environment.SetEnvironmentVariable("PLANETARY_MARS_TEXTURE",null);
        try { MoonDestinationPilot.Create(MoonDestinationPilot.Destination.Deimos); throw new Exception("missing texture accepted"); }
        catch(InvalidDataException e) when(e.Message.Contains("pinned PLANETARY_MARS_TEXTURE")){check("analytic Mars refuses omitted source",true,"no synthetic fallback");}
        Environment.SetEnvironmentVariable("PLANETARY_MARS_TEXTURE",mars);
        var source=File.ReadAllBytes(mars);var mips=MarsGlobeTexture.FromEnvironment()!.DisplayMips();
        check("Mars real pinned level zero is exact",source.AsSpan().SequenceEqual(mips.AsSpan(0,source.Length))&&mips.Length==2796204,$"{mips.Length} bytes rectangular 11 levels");
        var bw=SpaceTexture.MipRgba([0,0,0,255,255,255,255,255],2,1);
        check("sky mip averages linear light, not sRGB bytes",bw.Length==12&&bw[8]==188&&bw[9]==188&&bw[10]==188&&bw[11]==255,"linear 50% -> sRGB 188");
        var starRgb=File.ReadAllBytes(stars);var starMips=SpaceTexture.StarMips(stars);
        var rng=new Random(20261225);
        bool intact=true;
        for(int i=0;i<1024;i++)
        {
            var p=rng.Next(SpaceTexture.StarWidth*SpaceTexture.StarHeight);
            intact&=starRgb.AsSpan(p*3,3).SequenceEqual(starMips.AsSpan(p*4,3))&&starMips[p*4+3]==255;
        }
        check("Deep Star Maps source pixels preserved at level zero",intact&&starMips.Length==44739244,$"{starMips.Length} bytes; 1024 exact source RGB samples, no synthetic stars");
        Environment.SetEnvironmentVariable(SpaceSky.MarsVariable,null);
    }
}
