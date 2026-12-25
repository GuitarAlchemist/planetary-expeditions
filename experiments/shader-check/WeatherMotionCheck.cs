using System.Numerics;
using PlanetaryExpeditions;

/// <summary>CPU-only weather clock, path and compiled shader witnesses (not a GPU or realism test).</summary>
internal static class WeatherMotionCheck
{
    public static void Run(string folder, Action<string,bool,string> check)
    {
        var live=WeatherMotion.Read("1",null,false)!;
        var fixedTime=WeatherMotion.Read("1","18.5",true)!;
        check("weather remains opt-in", WeatherMotion.Read(null,null,true) is null && WeatherMotion.Read("0","invalid",true) is null, "off is not animated");
        check("fixed scene second is independent of render cadence", fixedTime.CloudOffset(0)==fixedTime.CloudOffset(100) && fixedTime.DustAt(0)==fixedTime.DustAt(100), "18.5-second replay");
        bool refused=false; try { WeatherMotion.Read("1",null,true); } catch(InvalidDataException) {refused=true;}
        check("hidden moving weather cannot use wall time",refused,"explicit scene second required");
        var drift=live.CloudOffset(60);
        check("cloud advection is constant and nonzero", Vector2.Distance(live.CloudOffset(120),2*drift)<1e-6f && drift.Length()>.5f, $"one minute: {drift.Length():F3} km");
        check("dust has an empty interval before and after passage", live.DustAt(0) is null && live.DustAt(8) is null && live.DustAt(29) is null && live.DustAt(100) is null && live.DustAt(158) is null, "8–29 s each 150 s; empty boundaries");
        var a=live.DustAt(9)!.Value;var b=live.DustAt(10)!.Value;var c=live.DustAt(28)!.Value;
        check("dust fades in and out, and the repeated encounter replays", a.Opacity==.5f&&b.Opacity==1&&c.Opacity==.5f&&live.DustAt(159)==a, "1s/2s fade and 150s period");
        var foot1=DustDevil.FootAt(a.Seconds,(_,_)=>0)!.Value;var foot2=DustDevil.FootAt(b.Seconds,(_,_)=>0)!.Value;
        check("the moving dust remains on the existing validated path", Math.Abs(Vector3.Distance(foot1,foot2)-DustDevil.Speed)<1e-4f && DustDevil.FootAt(1,(_,_)=>null) is null,"5.3 m/s, absent ground suppresses draw");
        var moving=PilotShaderSources.Terrain(folder,false,false,atmosphere:true,cloudSky:PilotShaderSources.MovingCloudySky);
        var cloud=new SpirvInterface(moving);cloud.TerrainFragment("v");cloud.PushLayout();
        var dust=new SpirvInterface(PilotShaderSources.DustDevilVertex(folder,true));dust.DustDevilVertex();dust.PushLayout();
        check("moving sky and dust variants compile with unchanged push ABI",true,"SPIR-V interfaces checked");
        var shader=new SpirvMath(moving);
        float[] sun=[.9961947f,-.08715574f,0]; float[] shift=[drift.X,drift.Y];
        var changed=0;var sameAtZero=0;var horizon=0;float maxDelta=0;
        foreach(var elevation in new[]{-10,0,5,20,45,80})
        foreach(var azimuth in Enumerable.Range(0,24).Select(i=>i*15))
        {
            var e=double.DegreesToRadians(elevation);var z=double.DegreesToRadians(azimuth);
            float[] ray=[(float)(Math.Cos(e)*Math.Cos(z)),(float)Math.Sin(e),(float)(Math.Cos(e)*Math.Sin(z))];
            var old=shader.Call("cloudySky",ray,sun);
            var zero=shader.Call("cloudySkyDrift",ray,sun,new float[]{0,0});
            var advected=shader.Call("cloudySkyDrift",ray,sun,shift);
            if(old.SequenceEqual(zero)) sameAtZero++;
            var delta=old.Zip(advected,(x,y)=>Math.Abs(x-y)).Max();maxDelta=Math.Max(maxDelta,delta);
            if(delta>1e-6f) changed++;
            if(elevation<=0 && old.SequenceEqual(advected)) horizon++;
        }
        check("zero-second cloud motion preserves old sky",sameAtZero==144,$"{sameAtZero}/144 exact CPU SPIR-V evaluations");
        check("clouds drift but the horizon is unchanged",changed>0&&horizon==48&&maxDelta<.06f,$"{changed}/144 changed, {horizon}/48 horizon exact, max RGB linear {maxDelta:F5}");
        if (Environment.GetEnvironmentVariable("PLANETARY_WEATHER_BASELINE") is { } baseline)
        {
            var oldFolder=Directory.CreateTempSubdirectory("weather-baseline-");
            try {
                Directory.CreateDirectory(Path.Combine(oldFolder.FullName,"pilot"));
                foreach(var f in Directory.GetFiles(folder).Concat(Directory.GetFiles(Path.Combine(folder,"pilot"))))
                    File.Copy(f,Path.Combine(oldFolder.FullName,Path.GetRelativePath(folder,f)));
                foreach(var name in new[]{"mars-clouds.glsl","dust-devil.vert"})
                    File.Copy(Path.Combine(baseline,name),Path.Combine(oldFolder.FullName,"pilot",name),true);
                var same=0;
                foreach(var sky in new[]{PilotShaderSources.CloudySky,PilotShaderSources.CloudProbe})
                    if(PilotShaderSources.Terrain(folder,false,false,atmosphere:true,cloudSky:sky).SequenceEqual(
                        PilotShaderSources.Terrain(oldFolder.FullName,false,false,atmosphere:true,cloudSky:sky)))same++;
                if(PilotShaderSources.DustDevilVertex(folder,false).SequenceEqual(PilotShaderSources.DustDevilVertex(oldFolder.FullName,false)))same++;
                check("disabled weather preserves old static shader bytes",same==3,$"{same}/3 variants exact");
            } finally { oldFolder.Delete(recursive:true); }
        }
    }
}
