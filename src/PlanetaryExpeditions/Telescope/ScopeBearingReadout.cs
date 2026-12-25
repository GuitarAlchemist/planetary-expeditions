using System.Globalization;
using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Local east/north/up bearing of the virtual telescope optical axis; not a celestial or GPS fix.</summary>
internal readonly record struct ScopeBearingSample(int Width,int Height,int? AzimuthTenths,int? ElevationTenths,bool French)
{
    internal const string Variable="PLANETARY_TELESCOPE_BEARING";
    internal static bool Enabled(string? flag)=>flag=="1";
    public static ScopeBearingSample Create(int width,int height,Vector3 opticalDirection,bool? french=null)
    {
        var fr=french??string.Equals(Environment.GetEnvironmentVariable(RealText.LanguageVariable),"fr",StringComparison.OrdinalIgnoreCase);
        // Normalize in double to avoid overflow/underflow on a nonunit finite input.
        var x=(double)opticalDirection.X;var y=(double)opticalDirection.Y;var z=(double)opticalDirection.Z;
        var horizontal=Math.Sqrt(x*x+z*z);var length=Math.Sqrt(horizontal*horizontal+y*y);
        if(!(length>0)||!double.IsFinite(length))return new(width,height,null,null,fr);
        var elev=(int)Math.Round(Math.Atan2(y,horizontal)*1800/Math.PI,MidpointRounding.AwayFromZero);
        // Heading is ill-conditioned within 0.1 degrees of vertical. No invented north.
        if(horizontal/length<Math.Sin(Math.PI/1800))return new(width,height,null,elev,fr);
        // World axes: x east, y up, z south. True local north is negative z; clockwise from N.
        var az=Math.Atan2(x,-z)*1800/Math.PI;
        var tenths=((int)Math.Round(az,MidpointRounding.AwayFromZero)%3600+3600)%3600;
        return new(width,height,tenths,elev,fr);
    }
    public string Heading=>AzimuthTenths is { } az
        ? (French?new[]{"N","NE","E","SE","S","SO","O","NO"}:new[]{"N","NE","E","SE","S","SW","W","NW"})[((az+225)/450)%8]
        : "--";
    public string Text
    {
        get
        {
            var culture=French?CultureInfo.GetCultureInfo("fr-CA"):CultureInfo.InvariantCulture;
            var az=AzimuthTenths is { } a ? (a/10d).ToString("000.0",culture)+"°":"--";
            var el=ElevationTenths is { } e ? (e/10d).ToString("+00.0;-00.0;+00.0",culture)+"°":"--";
            return $"AZ {Heading} {az}   {(French?"ÉL":"EL")} {el}";
        }
    }
}

internal static class ScopeBearingReadout
{
    private static readonly Vector3 Panel=new(.032f,.027f,.021f);
    private static readonly Vector3 Amber=new(.86f,.60f,.29f);

    public static Vertex[] Build(ScopeBearingSample sample)
    {
        if(RealText.Active is not { } font)return [];
        var radius=TelescopeEyepiece.RadiusFraction*Math.Min(sample.Width,sample.Height);
        var size=Math.Clamp((int)MathF.Round(radius*.052f),10,18);
        var text=font.Layout(sample.Text,size);
        if(text.Missing!=0)return [];
        var w=text.Width+20;var h=size+12;
        var center=new Vector2(sample.Width*.5f,sample.Height*.5f);
        var x=center.X-w*.5f;var y=center.Y-radius*.74f;
        // Entire small panel inside upper aperture, away from central reticle and lower range panel.
        // Tiny windows omit rather than mask the scene or overlap the bezel.
        if(y+h>=center.Y-radius*.38f ||
            MathF.Sqrt(w*w*.25f+MathF.Pow(center.Y-y,2))>=radius*.94f)return [];
        var v=new List<Vertex>();
        font.AddWheelWord(v,sample.Text,new Vector2(center.X,y+h*.5f),Amber,Panel,size);
        Quad(x,y,w,1.2f,Amber);
        Quad(x,y,w,h,Panel);
        return [..v];
        void Quad(float px,float py,float a,float b,Vector3 color)=>
            Geometry.AddQuad(v,new(new(px,py,0),Vector3.Zero,color),new(new(px+a,py,0),Vector3.Zero,color),
                new(new(px+a,py+b,0),Vector3.Zero,color),new(new(px,py+b,0),Vector3.Zero,color));
    }

    internal static void Check()
    {
        static void Pass(bool value,string name){if(!value)throw new InvalidDataException(name);Console.WriteLine($"PASS: {name}");}
        static ScopeBearingSample Value(Vector3 d,bool fr=false)=>ScopeBearingSample.Create(1280,720,d,fr);
        Pass(Value(-Vector3.UnitZ).AzimuthTenths==0&&Value(-Vector3.UnitZ).Heading=="N","north = world -Z");
        Pass(Value(Vector3.UnitX).AzimuthTenths==900&&Value(Vector3.UnitX).Heading=="E","east = world +X");
        Pass(Value(Vector3.UnitZ).AzimuthTenths==1800&&Value(Vector3.UnitZ).Heading=="S","south = world +Z");
        Pass(Value(-Vector3.UnitX).AzimuthTenths==2700&&Value(-Vector3.UnitX).Heading=="W","west = world -X");
        Pass(Value(-Vector3.UnitX,true).Heading=="O"&&Value(new(-1,0,1),true).Heading=="SO","French west and southwest");
        Pass(Value(new(1,0,-1)).AzimuthTenths==450&&Value(new(1,0,-1)).Heading=="NE","intercardinal bearing");
        Pass(Value(new(0,1,-1)).ElevationTenths==450&&Value(new(0,-1,-1)).ElevationTenths==-450,"signed elevation from local horizontal");
        Pass(Value(new(-.0001f,0,-1)).AzimuthTenths==0&&Value(new(-.001f,0,-1)).AzimuthTenths==3599,"360 wrap rounds back to zero");
        Pass(Value(Vector3.UnitY).AzimuthTenths is null&&Value(Vector3.UnitY).ElevationTenths==900&&
            Value(-Vector3.UnitY).AzimuthTenths is null&&Value(-Vector3.UnitY).ElevationTenths==-900,"vertical heading undefined");
        Pass(Value(new(.001f,1,0)).AzimuthTenths is null,"near vertical heading is undefined");
        Pass(Value(Vector3.Zero).AzimuthTenths is null&&Value(Vector3.Zero).ElevationTenths is null&&
            Value(new(float.NaN,0,1)).ElevationTenths is null,"invalid direction has no invented numbers");
        Pass(Value(new(0,1,-1),true).Text.Contains("+45,0°")&&Value(new(0,-1,-1)).Text.Contains("-45.0°"),"locale and signed numeric display");
        Pass(!ScopeBearingSample.Enabled(null)&&!ScopeBearingSample.Enabled("0")&&ScopeBearingSample.Enabled("1"),"explicit opt-in");
        var sample=Value(new(-1,.2f,-1));
        Pass(Build(sample).Length==0,"no font no fallback");
        using var font=RealText.Open(RealText.DefaultFont,french:false);
        foreach(var size in new[]{(1280,720),(1920,1080),(1648,1200),(720,1280)})
        {
            var d=ScopeBearingSample.Create(size.Item1,size.Item2,new(-1,.2f,-1),true);
            var vertices=Build(d);var range=ScopeRangeReadout.Build(ScopeRangeSample.Create(size.Item1,size.Item2,
                new TelescopeRangefinder.Reading(TelescopeRangefinder.Source.VirtualRover,8,8),true));
            var radius=TelescopeEyepiece.RadiusFraction*Math.Min(size.Item1,size.Item2);
            var center=new Vector2(size.Item1*.5f,size.Item2*.5f);
            Pass(vertices.Length>0&&vertices.Length<32768&&vertices.All(v=>v.Normal==Vector3.Zero&&
                Vector2.Distance(new(v.Position.X,v.Position.Y),center)<radius&&v.Position.Y<center.Y-radius*.38f),
                $"real-font upper aperture bound {size.Item1}x{size.Item2}");
            Pass((range.Length==0||vertices.Max(v=>v.Position.Y)<range.Min(v=>v.Position.Y))&&vertices.Length+range.Length<32768,"bearing never covers range panel and shares bounded HUD buffer");
        }
        Pass(Build(ScopeBearingSample.Create(540,200,Vector3.UnitX)).Length==0,"tiny viewport omitted");
        var pilot=new TelescopePilot();float? ground(float x,float n)=>0;
        pilot.Open(new(0,2,0),new(1,3,-1),MathF.PI/4,ground);
        var aim=pilot.OpticalDirection;var before=Value(aim);
        pilot.AdjustPower(20);for(int i=0;i<240;i++)pilot.Update(1/60f);
        Pass(Value(pilot.OpticalDirection)==before,"optical zoom never changes bearing");
    }
}
