using System.Numerics;
namespace PlanetaryExpeditions;

/// <summary>Small amber readout using existing Segoe UI/FreeType and bounded screen-space HUD.</summary>
internal readonly record struct ScopeRangeSample(int Width,int Height,string Text,string Detail,bool Pulse)
{
    public static ScopeRangeSample Create(int width,int height,TelescopeRangefinder.Reading reading,bool pulse)
    {
        var french=string.Equals(Environment.GetEnvironmentVariable(RealText.LanguageVariable),"fr",StringComparison.OrdinalIgnoreCase);
        if(!french)return new(width,height,reading.Text,reading.Detail,pulse&&reading.Hit);
        var text=reading.Kind switch {
            TelescopeRangefinder.Source.NoReturn=>"Aucun retour",
            TelescopeRangefinder.Source.OutOfRange=>"Hors portée",
            _=>reading.Text
        };
        var detail=reading.Kind switch {
            TelescopeRangefinder.Source.LocalTerrain=>"Est. terrain local",
            TelescopeRangefinder.Source.DistantTerrain=>"Est. terrain orbital",
            TelescopeRangefinder.Source.VirtualRover=>"Surface rover virtuel",
            TelescopeRangefinder.Source.VirtualIngenuity=>"Surface Ingenuity virtuelle",
            TelescopeRangefinder.Source.OutOfRange=>"Limite virtuelle",
            _=>"Inconnu / ciel"
        };
        return new(width,height,text,detail,pulse&&reading.Hit);
    }
}
internal static class ScopeRangeReadout
{
    private static readonly Vector3 Panel=new(.032f,.027f,.021f);
    private static readonly Vector3 Amber=new(.86f,.60f,.29f);
    private static readonly Vector3 Bright=new(1f,.78f,.42f);
    private static readonly Vector3 Muted=new(.64f,.51f,.34f);
    public static Vertex[] Build(ScopeRangeSample sample)
    {
        if(RealText.Active is not { } font)return []; // never substitute hand-drawn text
        var radius=TelescopeEyepiece.RadiusFraction*Math.Min(sample.Width,sample.Height);
        var size=Math.Clamp((int)MathF.Round(radius*.052f),10,18);
        var name=font.Layout(sample.Text,size);var detail=font.Layout(sample.Detail,Math.Max(9,size-3));
        if(name.Missing!=0||detail.Missing!=0)return [];
        var w=Math.Max(name.Width,detail.Width)+18;var h=2*size+12;
        var x=sample.Width*.5f+radius*.20f;var y=sample.Height*.5f+radius*.22f;
        // Keep entirely within aperture. Omit on tiny viewports rather than obscuring the center.
        if(MathF.Sqrt(MathF.Pow(x+w-sample.Width*.5f,2)+MathF.Pow(y+h-sample.Height*.5f,2))>=radius*.95f)return [];
        var v=new List<Vertex>();
        font.AddWheelWord(v,sample.Text,new Vector2(x+w*.5f,y+size*.6f),sample.Pulse?Bright:Amber,Panel,size);
        font.AddWheelWord(v,sample.Detail,new Vector2(x+w*.5f,y+size*1.55f),Muted,Panel,Math.Max(9,size-3));
        Quad(x,y,2,h,sample.Pulse?Bright:Amber);
        Quad(x,y,w,h,Panel);
        return [..v];
        void Quad(float x,float y,float w,float h,Vector3 color)=>
            Geometry.AddQuad(v,new(new(x,y,0),Vector3.Zero,color),new(new(x+w,y,0),Vector3.Zero,color),
                new(new(x+w,y+h,0),Vector3.Zero,color),new(new(x,y+h,0),Vector3.Zero,color));
    }
}
