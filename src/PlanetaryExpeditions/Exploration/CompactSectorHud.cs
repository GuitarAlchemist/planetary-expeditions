using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>The beauty preview's explicit uncertainty legend, with true text and a bounded screen-space panel.</summary>
internal static class CompactSectorHud
{
    public const string Variable="PLANETARY_COMPACT_SECTOR_HUD";
    public static bool Enabled(string? flag,bool beauty,bool margin,bool provenance)=>
        flag=="1"&&beauty&&margin&&!provenance;

    internal static readonly (string Text,int Size)[] Lines=
    [
        ("SOL 3 \u2022 illustrative placement",16),
        ("Measured geometry / assumed color",14),
        ("Black = unknown / unseen by rover",14),
        ("Hypothetical margin \u2022 contact unknown",14),
        ("Exterior visual only \u2022 contact unchanged",14),
    ];
    private static readonly Vector3 Panel=new(.035f,.030f,.028f);
    private static readonly Vector3 Accent=new(.86f,.70f,.42f);
    private static readonly Vector3 Ink=new(.97f,.94f,.87f);
    private const int Margin=10,Padding=10,Height=86;

    public static Vertex[] Build(int width,int height)
    {
        if(RealText.Active is not { } font)throw new InvalidOperationException("Compact sector legend needs the installed real font.");
        var layouts=Lines.Select(line=>font.Layout(line.Text,line.Size)).ToArray();
        if(layouts.Any(l=>l.Missing!=0))throw new InvalidOperationException("Compact sector legend has missing glyphs.");
        var panelWidth=layouts.Max(l=>l.Width)+2*Padding+3;
        if(width<panelWidth+2*Margin||height<Height+2*Margin)
            throw new InvalidOperationException("Viewport cannot hold the uncertainty legend.");
        var x=width-Margin-panelWidth;var y=height-Margin-Height;
        var mesh=new List<Vertex>();
        // Less depth comparison: text then gilt stripe then opaque background.
        for(var i=0;i<Lines.Length;i++)
        {
            var (line,size)=Lines[i];
            font.AddWheelWord(mesh,line,new Vector2(x+Padding+3+layouts[i].Width*.5f,y+12+16*i),
                i==0?Accent:Ink,Panel,size);
        }
        Box(x,y,3,Height,Accent);
        Box(x,y,panelWidth,Height,Panel);
        return [..mesh];
        void Box(int left,int top,int w,int h,Vector3 color)=>
            Geometry.AddQuad(mesh,V(left,top,color),V(left+w,top,color),V(left+w,top+h,color),V(left,top+h,color));
        static Vertex V(int px,int py,Vector3 color)=>new(new Vector3(px,py,0),Vector3.Zero,color);
    }
}
