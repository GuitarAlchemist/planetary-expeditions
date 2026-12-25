using System.Numerics;
using System.Security.Cryptography;
using PlanetaryExpeditions;

internal static class RoverMetalSkyCheck
{
    private static readonly Vector3 Luminance=new(.2126f,.7152f,.0722f);
    public static void Run(string folder,Action<string,bool,string> check)
    {
        foreach(var foil in new[]{false,true})
        {
            foreach(string? probe in new string?[]{null,"ids","values"})
            {
                var off=PilotShaderSources.RoverMetalFragment(folder,probe,foil,false);
                var old=PilotShaderSources.IngenuityFragment(folder,null,probe is null,true,materialProbe:probe=="values",bodyMaterials:true,metalIds:probe=="ids",foilMaterials:foil);
                var name=$"metal-live-sky-off-{foil}-{probe??"beauty"}";
                Console.WriteLine($"SHA256 {name} {Convert.ToHexString(SHA256.HashData(off))}");
                check($"{name} exact old shader",off.SequenceEqual(old),"opt-out source unchanged");
                var on=PilotShaderSources.RoverMetalFragment(folder,probe,foil,true);
                if(probe is not null){check($"{name} probe unchanged with opt-in",off.SequenceEqual(on),"ID and value evidence unaffected");continue;}
                check($"{name} opted-in beauty differs",!off.SequenceEqual(on),"feature must not be a no-op");
                if(off.SequenceEqual(on))continue;
                var iface=new SpirvInterface(on);iface.RobotMaterial(false);iface.PushLayout();
                check($"{name} binding and normal-map scope preserved",iface.ReadsSampler("baseColorMap")&&iface.ReadsSampler("roughMetalMap")&&iface.ReadsSampler("environmentMap")&&iface.ReadsSampler("shadowMap")&&iface.ReadsSampler("normalMap")==foil,"all source maps, same push ABI");
                var math=new SpirvMath(on);
                var atlas=new Vector3(.17f,.095f,.064f);
                var worstY=0f;var worstGround=0f;var worstDielectric=0f;var finite=true;var maxColorError=0f;var count=0;
                foreach(float elevation in new[]{-30f,-12f,-6f,0f,14f,30f,60f})
                foreach(float reflectY in new[]{-1f,-.5f,0f,.03f,.1f,.22f,.6f,1f})
                foreach(float azimuth in new[]{0f,45f,90f,180f})
                foreach(float rough in new[]{.08f,.277f,.5f,.945f,1f})
                {
                    var angle=float.DegreesToRadians(elevation);
                    var sun=new Vector3(MathF.Cos(angle),MathF.Sin(angle),0);
                    var az=float.DegreesToRadians(azimuth);
                    var horizontal=MathF.Sqrt(MathF.Max(0,1-reflectY*reflectY));
                    var ray=new Vector3(horizontal*MathF.Cos(az),reflectY,horizontal*MathF.Sin(az));
                    static float[] V(Vector3 x)=>[x.X,x.Y,x.Z];
                    static Vector3 V3(float[] x)=>new(x[0],x[1],x[2]);
                    var actual=V3(math.Call("sceneMetalSkyFill",V(atlas),V(ray),V(sun),[rough],[1f]));
                    var dielectric=V3(math.Call("sceneMetalSkyFill",V(atlas),V(ray),V(sun),[rough],[0f]));
                    worstDielectric=MathF.Max(worstDielectric,Vector3.Distance(dielectric,atlas));
                    finite &= float.IsFinite(actual.X)&&float.IsFinite(actual.Y)&&float.IsFinite(actual.Z)&&actual.X>=0&&actual.Y>=0&&actual.Z>=0;
                    worstY=MathF.Max(worstY,MathF.Abs(Vector3.Dot(actual-atlas,Luminance)));
                    if(reflectY<=0)worstGround=MathF.Max(worstGround,Vector3.Distance(actual,atlas));
                    // Oracle consumes the shader's existing sky result, not copied palette literals. The independently coded contract
                    // is luminance-preserving chromatic adaptation, using one roughness-smoothed sky direction and zenith.
                    var sky=V3(math.Call("dustySky",V(ray),V(sun)));
                    var upper=V3(math.Call("dustySky",[0f,1f,0f],V(sun)));
                    var target=Vector3.Lerp(sky,upper,rough*rough);
                    var b=Vector3.Dot(target,Luminance);var t=Math.Clamp(reflectY/.22f,0f,1f);t=t*t*(3-2*t);
                    var expected=b>1e-6f?Vector3.Lerp(atlas,target*(Vector3.Dot(atlas,Luminance)/b),t):atlas;
                    maxColorError=MathF.Max(maxColorError,Vector3.Distance(expected,actual));count++;
                }
                check($"{name} luminance conserved across {count} real GLSL samples",finite&&worstY<3e-6,$"max Y drift={worstY:G6}");
                check($"{name} ground reflection exact",worstGround==0,$"max below-horizon drift={worstGround:G6}");
                check($"{name} dielectric reflection exact",worstDielectric==0,$"max krinkle dielectric drift={worstDielectric:G6}");
                check($"{name} shared sky chromaticity and smooth roughness contract",maxColorError<3e-5,$"max vector error={maxColorError:G6}");
                var daytime=math.Call("sceneMetalSkyFill",[.17f,.095f,.064f],[0f,1f,0f],[.9f,.4358899f,0f],[.277f],[1f]);
                var nighttime=math.Call("sceneMetalSkyFill",[.17f,.095f,.064f],[0f,1f,0f],[.8660254f,-.5f,0f],[.277f],[1f]);
                check($"{name} reflects current warm day and cold night palette",daytime[0]>daytime[2]&&nighttime[2]>nighttime[0]&&nighttime[0]/nighttime[2]<daytime[0]/daytime[2],$"day R/B={daytime[0]/daytime[2]:F3}; night R/B={nighttime[0]/nighttime[2]:F3}");
            }
        }
    }
}
