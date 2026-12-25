using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Conceptual camera-local interior, projected from 3D metre-space onto the
/// existing screen overlay; not a second camera texture or photometric cabin model.
/// The aperture remains the actual live scene. Facets are baked with an illustrative
/// booth light; geometry is static with respect to the forward sensor.</summary>
internal static class MonocycleInterior
{
    internal readonly record struct P(float X,float Y,float Depth);
    internal const float VerticalFovDegrees=58;
    internal const float Top=.13f, Bottom=.65f,TopInset=.14f,BottomInset=.05f;
    internal static bool IsFrame(float x,float y,float w,float h)
    {
        var f=y/h;
        if(f<Top||f>Bottom)return true;
        var edge=float.Lerp(TopInset,BottomInset,(f-Top)/(Bottom-Top))*w;
        return x<edge||x>w-edge;
    }
    internal static void Build(List<Vertex> mesh,float w,float h)
    {
        var graphite=new Vector3(.048f,.052f,.055f);
        var titanium=new Vector3(.11f,.115f,.112f);
        var dark=new Vector3(.022f,.025f,.027f);
        var leather=new Vector3(.11f,.088f,.07f);
        var copper=new Vector3(.34f,.14f,.052f);
        var ambient=new Vector3(.64f,.37f,.16f);
        // An explicit 58-degree perspective, same as the actual feed; depth is
        // seat-camera relative metres. These are illustrative cabin trim sizes.
        float tan=MathF.Tan(float.DegreesToRadians(VerticalFovDegrees)/2),aspect=w/h;
        Vector3 Local(P p)=>new((p.X*2-1)*aspect*tan*p.Depth,(1-2*p.Y)*tan*p.Depth,p.Depth);
        Vector2 Project(Vector3 p)=>new(w*(.5f+p.X/(2*p.Z*tan*aspect)),h*(.5f-p.Y/(2*p.Z*tan)));
        void Face(P a,P b,P c,P d,Vector3 material,bool unlit=false)
        {
            if(new[]{a,b,c,d}.Any(p=>!float.IsFinite(p.Depth)||p.Depth<.15f))throw new InvalidDataException("Interior trim is behind seat lens.");
            var va=Local(a);var vb=Local(b);var vc=Local(c);var vd=Local(d);
            var n=Vector3.Normalize(Vector3.Cross(vb-va,vc-va));
            float illumination=unlit?1f:.68f+.32f*MathF.Abs(Vector3.Dot(n,Vector3.Normalize(new Vector3(.3f,.8f,-.5f))));
            var color=material*illumination;
            Vertex V(Vector3 p){var q=Project(p);return new(new(q,0),Vector3.Zero,color);}
            var p0=V(va);var p1=V(vb);var p2=V(vc);var p3=V(vd);
            // AddQuad is perimeter order. Ensure both faces are consistently
            // clockwise in pixel coordinates, irrespective of cabin side.
            float area=(p1.Position.X-p0.Position.X)*(p2.Position.Y-p0.Position.Y)-(p1.Position.Y-p0.Position.Y)*(p2.Position.X-p0.Position.X);
            if(area>0)Geometry.AddQuad(mesh,p0,p1,p2,p3);else Geometry.AddQuad(mesh,p0,p3,p2,p1);
        }
        P Pt(float x,float y,float z)=>new(x,y,z);
        P Mirror(P p)=>p with{X=1-p.X};
        void Bilateral(P a,P b,P c,P d,Vector3 material,bool lit=true)
        {Face(a,b,c,d,material,!lit);Face(Mirror(d),Mirror(c),Mirror(b),Mirror(a),material,!lit);}

        // Near-first details (HUD depth is LESS and has one overlay plane).
        // Armrest/seat shoulders protrude into lower corners only, never the feed.
        Bilateral(Pt(0,.79f,.22f),Pt(.072f,.84f,.27f),Pt(.13f,1,.19f),Pt(0,1,.18f),leather);
        Bilateral(Pt(0,.79f,.22f),Pt(.027f,.785f,.26f),Pt(.102f,.92f,.27f),Pt(.072f,.94f,.19f),titanium);
        // Angular A-pillar bevels, mechanically layered with two dark facets and a warm pinstripe.
        Bilateral(Pt(.105f,Top,.55f),Pt(TopInset,Top,.61f),Pt(BottomInset,Bottom,.89f),Pt(.020f,Bottom,.74f),graphite);
        Bilateral(Pt(.095f,Top,.53f),Pt(.105f,Top,.55f),Pt(.020f,Bottom,.74f),Pt(.012f,Bottom,.72f),titanium);
        Bilateral(Pt(.078f,Top,.51f),Pt(.085f,Top,.52f),Pt(.010f,Bottom,.70f),Pt(0,Bottom,.69f),copper);
        // Roof ceiling facets and integrated warm, thin ambient lights.
        Bilateral(Pt(.104f,.024f,.30f),Pt(.116f,.026f,.33f),Pt(.184f,.092f,.53f),Pt(.174f,.092f,.51f),ambient,false);
        Face(Pt(.20f,.10f,.50f),Pt(.80f,.10f,.50f),Pt(.86f,Top,.61f),Pt(.14f,Top,.61f),titanium);
        Face(Pt(.18f,.026f,.30f),Pt(.82f,.026f,.30f),Pt(.80f,.098f,.50f),Pt(.20f,.098f,.50f),graphite);
        // Dashboard coaming and top shelf with shallow sloping faces.
        Face(Pt(0,Bottom,.81f),Pt(1,Bottom,.81f),Pt(.94f,.695f,.60f),Pt(.06f,.695f,.60f),titanium);
        Face(Pt(.06f,.695f,.60f),Pt(.94f,.695f,.60f),Pt(.90f,.713f,.53f),Pt(.10f,.713f,.53f),dark);
        Bilateral(Pt(.15f,.914f,.43f),Pt(.34f,.914f,.43f),Pt(.335f,.918f,.41f),Pt(.155f,.918f,.41f),ambient,false);
        Face(Pt(.10f,.90f,.55f),Pt(.90f,.90f,.55f),Pt(.87f,1,.30f),Pt(.13f,1,.30f),graphite);

        // Last 24 vertices are the exact four non-overlapping silhouette
        // facets. Independent CPU coverage tests inspect the emitted mesh.
        // Top and bottom span full width; side wedges join the exact opening.
        Face(Pt(0,0,.28f),Pt(1,0,.28f),Pt(1,Top,.61f),Pt(0,Top,.61f),dark);
        Face(Pt(0,Bottom,.81f),Pt(1,Bottom,.81f),Pt(1,1,.28f),Pt(0,1,.28f),dark);
        Face(Pt(0,Top,.32f),Pt(TopInset,Top,.61f),Pt(BottomInset,Bottom,.89f),Pt(0,Bottom,.36f),dark);
        Face(Pt(1-TopInset,Top,.61f),Pt(1,Top,.32f),Pt(1,Bottom,.36f),Pt(1-BottomInset,Bottom,.89f),dark);
    }
}

/// <summary>North-up terrain witness sampled only from the native Ground function.</summary>
internal sealed record MonocycleTerrainPanel(float[] Heights)
{
    public const int Columns=13,Rows=9;
    public static MonocycleTerrainPanel Sample(Func<float,float,float?> ground,Vector3 centre)
    {
        var cells=new float[Columns*Rows];
        for(int y=0;y<Rows;y++)for(int x=0;x<Columns;x++)
        {
            var v=ground(centre.X+(x-Columns/2)*2,-centre.Z+(Rows/2-y)*2);
            cells[y*Columns+x]=v is {} h&&float.IsFinite(h)?h:float.NaN;
        }
        return new(cells);
    }
}
