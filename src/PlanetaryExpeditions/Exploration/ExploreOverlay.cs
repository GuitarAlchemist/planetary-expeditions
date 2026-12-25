using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Opaque screen-space counterpart of Observatory's lacquer-and-gilt annular curio wheel.
/// No additional shader or texture pipeline; the existing overlay uses an unlit zero normal.</summary>
internal static class ExploreOverlay
{
    public static Vertex[] Build(int width, int height, IReadOnlyList<ExploreAction> actions, int selected, IReadOnlyDictionary<ExploreAction,ExploreThumbnail>? portraits=null)
    {
        if (width <= 0 || height <= 0 || actions.Count == 0) return [];
        var mesh = new List<Vertex>();
        var center = new Vector2(width * .5f, height * .5f);
        var ring = ExploreRing.For(width,height);
        var lacquer = new Vector3(.035f, .030f, .028f);
        var centerPanel = new Vector3(.020f, .018f, .016f);
        var gilt = new Vector3(.86f, .70f, .42f);
        var gold = gilt * .65f;
        var ink = new Vector3(.97f, .94f, .87f);
        var fontSize = Math.Clamp((int)MathF.Round(ring.Outer * .075f), 8, 18);
        // Screen-depth comparison is Less; first vertices win. Words precede the borders and fill beneath them.
        for (int i = 0; i < actions.Count; i++)
        {
            var pos = center + ring.LabelRadius * ExploreWheel.Spoke(i, actions.Count);
            var label = ExploreLabels.Name(actions[i]);
            if(portraits?.TryGetValue(actions[i],out var portrait)==true)
            {
                float iconWidth=Math.Clamp(ring.Outer*.24f,18,68);
                var iconHeight=iconWidth*ExploreThumbnail.Height/ExploreThumbnail.Width;
                // Thumbnail and caption are a group centred on the same selectable spoke.
                portrait.Add(mesh,pos-new Vector2(0,fontSize*.54f+2),iconWidth);
                pos.Y+=iconHeight*.5f+2;
            }
            Word(pos, label, i == selected ? lacquer : ink, i == selected ? gold : lacquer);
        }
        var title = selected >= 0 && selected < actions.Count ? ExploreLabels.Name(actions[selected]) : "SELECT";
        Word(center, title, ink, centerPanel);

        for (int i = 0; i < actions.Count; i++)
        {
            var (a0,a1) = ExploreRing.Sector(i,actions.Count);
            var border = i == selected ? gilt : gilt * .55f;
            var stroke = MathF.Max(1, ring.Outer * (i == selected ? .012f : .006f));
            var pad = stroke / MathF.Max(1,ring.LabelRadius);
            // Render the narrow outline by filling the inset and then the full sector, at the same depth.
            Arc(a0 + pad, a1 - pad, ring.Inner + stroke, ring.Outer - stroke, i == selected ? gold : lacquer);
            Arc(a0,a1,ring.Inner,ring.Outer,border);
        }
        // Filled centre, separate from the active sectors: a release here has no selection.
        Arc(0,MathF.Tau,0,ring.Inner*.96f,centerPanel,48);
        return [..mesh];

        void Arc(float a0,float a1,float inner,float outer,Vector3 color,int segments=ExploreRing.ArcSegments)
        {
            if (a0>=a1 || inner>=outer) return;
            for (int i=0;i<segments;i++)
            {
                var a = a0 + (a1-a0)*i/segments;
                var b = a0 + (a1-a0)*(i+1)/segments;
                var p = center + ExploreRing.At(a,inner);
                var q = center + ExploreRing.At(a,outer);
                var r = center + ExploreRing.At(b,outer);
                var s = center + ExploreRing.At(b,inner);
                if (inner == 0) mesh.AddRange([V(p,color),V(q,color),V(r,color)]);
                else Geometry.AddQuad(mesh,V(p,color),V(q,color),V(r,color),V(s,color));
            }
        }

        static Vertex V(Vector2 p,Vector3 color) => new(new Vector3(p,0),Vector3.Zero,color);
        void Box(Vector2 p, float w, float h, Vector3 color) =>
            Geometry.AddQuad(mesh,V(p,color),V(p+new Vector2(w,0),color),
                V(p+new Vector2(w,h),color),V(p+new Vector2(0,h),color));

        void Word(Vector2 p, string text, Vector3 color, Vector3 behind)
        {
            if (RealText.Active is { } real)
            {
                var size=fontSize;
                var maxWidth=ring.Outer*.50f;
                while(size>7 && real.WheelWord(text,size).Width>maxWidth)size--;
                real.AddWheelWord(mesh,text,p,color,behind,size);
                return;
            }
            text=text.ToUpperInvariant();
            float pixel = MathF.Min(fontSize >= 13 ? 2 : 1,ring.Outer*.50f/MathF.Max(1,text.Length*6-1));
            p -= new Vector2((text.Length * 6 - 1) * pixel / 2f, 2.5f*pixel);
            for (int i = 0; i < text.Length; i++)
            for (int dot = 0; dot < 25; dot++)
                if (Glyph(text[i])[dot] == '1')
                    Box(p + new Vector2((i*6+dot%5)*pixel,dot/5*pixel),pixel,pixel,color);
        }
    }

    private static string Glyph(char c) => c switch
    {
        'B' => "1111010001111101000111110",
        'F' => "1111110000111101000010000",
        'W' => "1000110001101011101110001",
        'V' => "1000110001100010101000100",
        _ => Geometry.Glyph(c),
    };
}