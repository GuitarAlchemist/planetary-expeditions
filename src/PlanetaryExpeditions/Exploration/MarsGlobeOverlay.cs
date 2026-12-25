using System.Numerics;
using System.Globalization;

namespace PlanetaryExpeditions;

/// <summary>Unlit HUD: schematic globe rather than an uncalibrated decorative texture.</summary>
internal static class MarsGlobeOverlay
{
    public static Vertex[] Build(MarsHudSample sample)
    {
        if (RealText.Active is not { } font) return [];
        var mesh = new List<Vertex>();
        var center = new Vector2(sample.Width - 120, 83);
        const float radius = 45;
        var panel = new Vector3(.035f,.030f,.028f);
        var ink = new Vector3(.96f,.88f,.74f);
        var land = new Vector3(.43f,.21f,.14f);
        var grid = new Vector3(.70f,.43f,.27f);
        var marker = new Vector3(.98f,.88f,.32f);
        var loc = sample.Location;
        string Format(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
        font.AddWheelWord(mesh, "MARS / 90° E", center + new Vector2(0,-66), ink, panel, 15);
        font.AddWheelWord(mesh, Format($"{Math.Abs(loc.Latitude):F5}°{(loc.Latitude>=0?"N":"S")}  {loc.Longitude:F5}°E"), center + new Vector2(0,59), ink, panel, 13);
        font.AddWheelWord(mesh, Format($"E {sample.East:+0;-0;0}m  N {sample.North:+0;-0;0}m"), center + new Vector2(0,77), ink, panel, 13);
        font.AddWheelWord(mesh, Format($"{(sample.Flight ? "INGENUITY" : font.Translate("VIEW"))}  {sample.Heading:D3}°"), center + new Vector2(0,95), ink, panel, 13);
        if (loc.Project() is { } point)
        {
            Disc(center+point*radius,3.5f,marker);
            Disc(center+point*radius,5f,panel);
        }
        // Curves are drawn in front of the disk at equal depth. Graticule is purely geographic.
        for (int lat=-60;lat<=60;lat+=30)
            Curve(t => new MarsLocation(lat,t));
        for (int lon=0;lon<=180;lon+=30)
            Curve(t => new MarsLocation(t-90,lon));
        Disc(center,radius,land);
        Disc(center,radius+1.5f,grid);
        Box(center+new Vector2(-111,-76),222,187,panel);
        return [..mesh];

        void Curve(Func<int,MarsLocation> at)
        {
            for(int t=0;t<180;t+=3)
            {
                if(at(t).Project() is not { } a || at(t+3).Project() is not { } b) continue;
                var p=center+a*radius; var q=center+b*radius;
                var d=q-p;
                if(d.LengthSquared()<1e-6f) continue;
                var n=Vector2.Normalize(new Vector2(-d.Y,d.X))*.45f;
                Quad(p+n,q+n,q-n,p-n,grid);
            }
        }
        void Disc(Vector2 p,float r,Vector3 color)
        {
            for(int i=0;i<48;i++)
            {
                float a=MathF.Tau*i/48,b=MathF.Tau*(i+1)/48;
                mesh.AddRange([V(p,color),V(p+r*new Vector2(MathF.Cos(a),MathF.Sin(a)),color),
                    V(p+r*new Vector2(MathF.Cos(b),MathF.Sin(b)),color)]);
            }
        }
        void Box(Vector2 p,float w,float h,Vector3 c) => Quad(p,p+new Vector2(w,0),p+new Vector2(w,h),p+new Vector2(0,h),c);
        void Quad(Vector2 p,Vector2 q,Vector2 r,Vector2 s,Vector3 c) => Geometry.AddQuad(mesh,V(p,c),V(q,c),V(r,c),V(s,c));
        static Vertex V(Vector2 p,Vector3 c) => new(new Vector3(p,0),Vector3.Zero,c);
    }
}
