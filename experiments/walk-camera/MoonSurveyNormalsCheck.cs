using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using PlanetaryExpeditions;

/// <summary>Real source shapes and arrival camera, CPU-only: normal field versus exact unchanged positions.</summary>
internal static class MoonSurveyNormalsCheck
{
    public static void Run(string shapes,Action<string,bool,string> check)
    {
        const string shapeVariable="PLANETARY_MOON_SHAPES",regolithVariable="PLANETARY_MOON_REGOLITH",marsTexture="PLANETARY_MARS_TEXTURE";
        string[] variables=[shapeVariable,regolithVariable,MoonGround.SmoothNormalsVariable,MoonGround.SurveyShadingVariable,marsTexture];
        var original=variables.Select(Environment.GetEnvironmentVariable).ToArray();
        try
        {
            Environment.SetEnvironmentVariable(shapeVariable,shapes);
            Environment.SetEnvironmentVariable(MoonGround.SmoothNormalsVariable,"0");
            Environment.SetEnvironmentVariable(marsTexture,null); // same illustrative Mars in both candidate cameras
            check("Survey shading is strictly opt-in for both moons",new string?[]{null,"", "0","true"}.All(v=>
                MoonGround.SelectSurveyShading(false,v)==MoonSurveyShading.None&&MoonGround.SelectSurveyShading(true,v)==MoonSurveyShading.None)&&
                MoonGround.SelectSurveyShading(false,"1")==MoonSurveyShading.Phobos&&MoonGround.SelectSurveyShading(true,"1")==MoonSurveyShading.Deimos,"only literal 1 enables");
            var steep=Vector3.Normalize(new Vector3(MathF.Sin(float.DegreesToRadians(55)),MathF.Cos(float.DegreesToRadians(55)),0));
            var slight=Vector3.Normalize(new Vector3(MathF.Sin(float.DegreesToRadians(10)),MathF.Cos(float.DegreesToRadians(10)),0));
            check("Phobos keeps sharp creases, Deimos permits gentler lighting",MoonGround.CreaseBlend(Vector3.UnitY,steep,MoonSurveyShading.Phobos)==Vector3.UnitY&&
                Vector3.Dot(MoonGround.CreaseBlend(Vector3.UnitY,steep,MoonSurveyShading.Deimos),Vector3.UnitY)<.99f&&
                Vector3.Distance(MoonGround.CreaseBlend(Vector3.UnitY,slight,MoonSurveyShading.Phobos),slight)<1e-6f,"synthetic 55-degree crease, 10-degree gentle seam");
            foreach(var (moon,id,style,hash) in new[]{
                (MoonDestinationPilot.Destination.Phobos,401,RegolithStyle.Phobos,"D52EA97562052D9C42CDAECBB9A2D820A667005CA65B00A5E5A63C7EF376F4A0"),
                (MoonDestinationPilot.Destination.Deimos,402,RegolithStyle.Deimos,"DAF21CE2CEC4CA40A6A1966EA166119BB8838306AF395B1EBD77AB32A613B172")})
            {
                Environment.SetEnvironmentVariable(regolithVariable,"0");Environment.SetEnvironmentVariable(MoonGround.SurveyShadingVariable,"0");
                var bare=MoonGroundCheck.Mesh(MoonDestinationPilot.Ground(moon,shapes));
                var actualHash=Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(bare))));
                check($"{moon} disabled ground bit-identical to pinned baseline",actualHash==hash,actualHash[..16]);
                // Use the same actual optional regolith, seed, arrival camera and complete scene for both variants.
                Environment.SetEnvironmentVariable(regolithVariable,"1");
                var before=MoonDestinationPilot.Create(moon);var a=before.BuildMesh(new(0,0)).Vertices;
                Environment.SetEnvironmentVariable(MoonGround.SurveyShadingVariable,"1");
                var after=MoonDestinationPilot.Create(moon);var b=after.BuildMesh(new(0,0)).Vertices;
                var changed=0;var exact=true;var unit=true;var positive=true;
                for(var i=0;i<a.Length&&i<b.Length;i++)
                {
                    exact&=a[i].Position==b[i].Position&&a[i].Color==b[i].Color;
                    unit&=MathF.Abs(b[i].Normal.LengthSquared()-1)<.0002f;
                    positive&=Vector3.Dot(a[i].Normal,b[i].Normal)>0;
                    if(a[i].Normal!=b[i].Normal)changed++;
                }
                check($"{moon} native silhouette, blocks, Mars, colour and triangle order unchanged",a.Length==b.Length&&exact&&unit&&positive&&changed>1000,$"{a.Length/3} scene triangles; {changed} corners normals only; no flipped normals");
                check($"{moon} actual arrival camera and projection unchanged",before.Eye==after.Eye&&before.Target==after.Target&&before.FieldOfView==after.FieldOfView&&before.Gravity==after.Gravity,$"eye {before.Eye}; target {before.Target}; FOV {before.FieldOfView:R}");
                var equal=true;int count=0;
                for(var e=-96;e<96;e+=3)for(var n=-96;n<96;n+=3){equal&=before.Ground!(e+.125f,n+.375f)==after.Ground!(e+.125f,n+.375f);count++;}
                check($"{moon} exact subcell ground collision",equal,$"{count} samples; craters and grain retained");
                // Repeated normal discontinuities among identical native vertices, inside the real arrival camera frustum.
                // This is a geometric lighting proxy, not a framebuffer or a visibility/occlusion claim.
                var forward=Vector3.Normalize(before.Target-before.Eye);var right=Vector3.Normalize(Vector3.Cross(forward,Vector3.UnitY));var up=Vector3.Cross(right,forward);
                var half=MathF.Tan(before.FieldOfView/2);
                foreach(var arrivalOnly in new[]{true,false})
                {
                    var groups=new Dictionary<Vector3,List<int>>();
                    for(var i=0;i<a.Length;i++)
                    {
                        var p=a[i].Position;
                        if(MathF.Max(MathF.Abs(p.X),MathF.Abs(p.Z))<=MoonGround.Half+1||p.LengthSquared()>20_000f*20_000f)continue;
                        var ray=p-before.Eye;var depth=Vector3.Dot(ray,forward);
                        if(arrivalOnly&&(depth<=0||MathF.Abs(Vector3.Dot(ray,right))>depth*half*16/9||MathF.Abs(Vector3.Dot(ray,up))>depth*half))continue;
                        if(!groups.TryGetValue(p,out var indices))groups.Add(p,indices=[]);
                        indices.Add(i);
                    }
                    var jumps=new List<(double Before,double After)>();
                    foreach(var ix in groups.Values.Where(v=>v.Count>1))
                    {
                        double oldGap=0,newGap=0;
                        for(var j=0;j<ix.Count;j++)for(var k=j+1;k<ix.Count;k++)
                        {
                            oldGap=Math.Max(oldGap,Angle(a[ix[j]].Normal,a[ix[k]].Normal));
                            newGap=Math.Max(newGap,Angle(b[ix[j]].Normal,b[ix[k]].Normal));
                        }
                        if(oldGap>.05)jumps.Add((oldGap,newGap));
                    }
                    var rmsOld=Math.Sqrt(jumps.Select(x=>x.Before*x.Before).DefaultIfEmpty().Average());
                    var rmsNew=Math.Sqrt(jumps.Select(x=>x.After*x.After).DefaultIfEmpty().Average());
                    check($"{moon} native faceting reduced in {(arrivalOnly?"arrival camera frustum":"full exported panorama")}",jumps.Count>=(arrivalOnly&&moon==MoonDestinationPilot.Destination.Deimos?4:15)&&rmsNew<.85*rmsOld,
                        $"{jumps.Count} shared measured corners with seams, RMS normal-angle gap {rmsOld:F3} -> {rmsNew:F3} degrees");
                }
                var repeat=after.BuildMesh(new(0,0)).Vertices;
                check($"{moon} deterministic shading replay",b.SequenceEqual(repeat),"same camera, seed, source and all vertex words");
            }
        }
        finally{for(var i=0;i<variables.Length;i++)Environment.SetEnvironmentVariable(variables[i],original[i]);}
    }
    private static double Angle(Vector3 a,Vector3 b)=>Math.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a),Vector3.Normalize(b)),-1f,1f))*180/Math.PI;
}