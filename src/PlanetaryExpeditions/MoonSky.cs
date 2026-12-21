using System.Numerics;
using System.Text.Json;

namespace PlanetaryExpeditions;

/// <summary>Two sampled local skies from NASA/JPL Horizons. No extrapolation or terrain irradiance.</summary>
internal sealed record MoonSky(DateTimeOffset Utc,int Target,double SunAzimuth,double SunElevation,MoonSky.Body[] Moons)
{
    private const float ArcsecondsPerDegree=3600;
    public sealed record Body(int Id,double Azimuth,double Elevation,double Arcseconds,double Phase,double LitFraction,double RangeKm=0)
    {
        public Vector3 Direction => Local(Azimuth,Elevation);
        public float AngularRadius => float.DegreesToRadians((float)Arcseconds/(2*ArcsecondsPerDegree));
    }

    public static MoonSky Load(string file)
    {
        var sky=JsonSerializer.Deserialize<MoonSky>(File.ReadAllText(file),new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidDataException("Missing MoonSky fixture.");
        if(sky.Utc.Offset!=TimeSpan.Zero || sky.Utc.Year!=2026 || sky.Moons is not { Length:2 }
            || !sky.Moons.Select(m=>m.Id).Order().SequenceEqual(new[]{401,402})
            || sky.Target is not (401 or 402) || !Angles(sky.SunAzimuth,sky.SunElevation))
            throw new InvalidDataException("Invalid local sky fixture.");
        foreach(var m in sky.Moons)
            if(!Angles(m.Azimuth,m.Elevation) || !(m.Arcseconds is >0 and <=3000) || !(m.Phase is >=0 and <=180)
                || Math.Abs(m.LitFraction-(1+Math.Cos(m.Phase*Math.PI/180))/2)>5e-5)
                throw new InvalidDataException("Inconsistent moon-body sample.");
        return sky;
    }

    private static bool Angles(double az,double el)=>az is >=0 and <360 && el is >=-90 and <=90;
    private static Vector3 Local(double az,double el)
    {
        var a=az*Math.PI/180;var e=el*Math.PI/180;
        return Vector3.Normalize(new((float)(Math.Sin(a)*Math.Cos(e)),(float)Math.Sin(e),-(float)(Math.Cos(a)*Math.Cos(e))));
    }

    public Vertex[] Geometry()
    {
        var sun=Local(SunAzimuth,SunElevation);
        var quads=new List<Vertex>(12);
        foreach(var body in Moons.Where(m=>m.Elevation>0))
        {
            var toward=body.Direction;
            var axis=Math.Abs(toward.Y)>.99f?Vector3.UnitZ:Vector3.UnitY;
            var right=Vector3.Normalize(Vector3.Cross(toward,axis));
            var up=Vector3.Normalize(Vector3.Cross(right,toward));
            var limb=sun-toward*Vector3.Dot(sun,toward);
            limb=limb.LengthSquared()>1e-9f?Vector3.Normalize(limb):right;
            var phase=float.DegreesToRadians((float)body.Phase);
            var light=new Vector3(Vector3.Dot(limb,right)*MathF.Sin(phase),
                                  Vector3.Dot(limb,up)*MathF.Sin(phase),MathF.Cos(phase));
            var radius=MathF.Tan(body.AngularRadius);
            Vertex Corner(float x,float y)=>new(toward+radius*(x*right+y*up),new Vector3(x,y,body.Id==401?0:1),light);
            // Quad includes AA support; the luminous radius in the fragment shader is exactly 1.
            const float Guard=2.6f;
            var a=Corner(-Guard,-Guard);var b=Corner(Guard,-Guard);var c=Corner(Guard,Guard);var d=Corner(-Guard,Guard);
            quads.AddRange([a,b,c,a,c,d]);
        }
        return [.. quads];
    }
}
