using System.Numerics;

namespace PlanetaryExpeditions;

internal readonly record struct MonocycleHudSample(int W,int H,bool Active,bool Cockpit,int Speed10,int Heading,bool Blocked,MonocycleTerrainPanel? Terrain=null,int Distance10=0,int Pitch10=0,int SpeedLimit10=40,bool ForwardHud=false,bool Offroad=false,bool Airborne=false,int Vertical10=0,bool JumpRefused=false);
internal static class MonocycleHud
{
    internal static readonly Vector3 BezelColor=new(.023f,.033f,.041f);
    internal static float Scale(int w,int h)=>Math.Min(w/960f,h/540f);
    internal static void Quad(List<Vertex> mesh,float x,float y,float width,float height,Vector3 color)
    {
        if(width<=0||height<=0)throw new ArgumentOutOfRangeException(nameof(width));
        Vertex V(float a,float b)=>new(new(a,b,0),Vector3.Zero,color);
        // Geometry.AddQuad consumes cyclic perimeter order, not a triangle-strip
        // TL,TR,BL,BR order. Both emitted triangles cover disjoint halves.
        Geometry.AddQuad(mesh,V(x,y),V(x+width,y),V(x+width,y+height),V(x,y+height));
    }
    public static Vertex[] Build(MonocycleHudSample s)
    {
        if(RealText.Active is not {} font||s.W<640||s.H<360)return [];
        float scale=Scale(s.W,s.H),w=s.W/scale,h=s.H/scale;
        var mesh=new List<Vertex>();Vector3 bezel=BezelColor,inner=new(.09f,.16f,.18f),cyan=new(.32f,.91f,.91f),white=new(.91f,.95f,.95f),amber=new(1f,.65f,.24f);
        void Panel(float x,float y,float width,float height,Vector3 color)=>Quad(mesh,x,y,width,height,color);
        void Word(string value,float x,float y,int px,Vector3 c)=>font.AddWheelWord(mesh,value,new(x,y),c,bezel,px);
        if(s.Cockpit)
        {
            MonocycleInstruments.Build(mesh,s,w,h,font);
            MonocycleInterior.Build(mesh,w,h);
        }
        else
        {
            Word(s.Active?"MONOCYCLE  /  EXTERIOR":"MONOCYCLE  /  PARKED",w/2,18,20,cyan);
            Word(s.Active?$"{s.Speed10/10f:0.0} m/s   |   {s.Heading:000} DEG   |   V COCKPIT   |   M EXIT":"M ENTER   |   ESC CLOSE",w/2,43,16,white);
            Panel(w/2-220,0,440,58,bezel);
        }
        return [..mesh.Select(v=>v with { Position=v.Position*scale })];
    }
}
