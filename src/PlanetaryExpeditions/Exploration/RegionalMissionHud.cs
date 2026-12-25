using System.Numerics;
using System.Globalization;

namespace PlanetaryExpeditions;

internal readonly record struct RegionalMissionSample(int Width,int Height,bool FromSol91,int RemainingMetres,bool Arrived,int TotalMetres=2730,RegionalMap? Map=null);
internal static class RegionalMissionHud
{
    internal static Vertex[] Build(RegionalMissionSample s)
    {
        if(RealText.Active is not {} font||s.Width<540||s.Height<200)return [];
        const int titleSize=22,detailSize=17;
        string title=s.Arrived?"Arrived - NASA waypoint Sol 434":s.FromSol91?"MISSION 02  /  SOL 91 > SOL 434":"MISSION 01  /  JEZERO > SOL 434";
        string detail=s.Arrived?"NASA waypoint reached  |  Survey complete":$"{s.RemainingMetres.ToString(CultureInfo.InvariantCulture)} m remaining  |  30 m/s (scenic)";
        var titleLayout=font.Layout(title,titleSize);var detailLayout=font.Layout(detail,detailSize);
        if(titleLayout.Missing!=0||detailLayout.Missing!=0)return [];
        var scale=Math.Min(s.Width/960f,s.Height/540f);if(scale<=0)return [];
        float width=Math.Max(titleLayout.Width,detailLayout.Width)+28;const float x=16,y=16,h=66;
        if(width*scale>s.Width-32*scale||h*scale>s.Height*.25f)return [];
        Vector3 dark=new(.018f,.023f,.026f),accent=new(.35f,.95f,.95f),text=new(.94f,.94f,.93f);
        var mesh=new List<Vertex>();font.AddWheelWord(mesh,title,new(x+width/2,y+17),accent,dark,titleSize);font.AddWheelWord(mesh,detail,new(x+width/2,y+43),text,dark,detailSize);
        float progress=s.TotalMetres>0?Math.Clamp(1f-s.RemainingMetres/(float)s.TotalMetres,0,1):0;
        Quad(x,y,width*progress,3,accent);Quad(x,y,width,h,dark);
        if(s.Map is {} map)DrawMap(map,progress);
        return [..mesh.Select(v=>v with{Position=v.Position*scale})];
        void DrawMap(RegionalMap map,float progress)
        {
            const float mw=215,mh=132,head=22,pad=8;
            float mx=s.Width/scale-mw-16,my=16;
            if(mx<x+width+16||s.Height/scale<my+mh+16)return;
            float iw=mw-2*pad,ih=mh-head-pad;
            Vector2 OnMap(Vector2 p)=>new(mx+pad+p.X*iw,my+head+p.Y*ih);
            var green=new Vector3(.9f,1f,.9f);var lineColor=new Vector3(.30f,.83f,.94f);
            // Points and route first, since this renderer writes zero label depth and uses LESS.
            var current=OnMap(map.At(progress));
            Quad(current.X-3,current.Y-3,6,6,green);
            var finish=OnMap(map.Route[^1]);Quad(finish.X-3,finish.Y-3,6,6,new(1f,.7f,.25f));
            for(int i=1;i<map.Route.Length;i++)Line(OnMap(map.Route[i-1]),OnMap(map.Route[i]),1.5f,lineColor);
            font.AddWheelWord(mesh,"N",new(mx+mw-14,my+11),accent,dark,13);
            font.AddWheelWord(mesh,"JEZERO  /  CTX",new(mx+mw/2,my+11),text,dark,14);
            for(int row=0;row<RegionalMap.Rows;row++)for(int col=0;col<RegionalMap.Columns;col++)
            {
                float tone=map.Topography[row*RegionalMap.Columns+col];
                if(!float.IsFinite(tone))continue;
                var rgb=Vector3.Lerp(new(.16f,.12f,.095f),new(.60f,.43f,.30f),tone);
                Quad(mx+pad+col*iw/RegionalMap.Columns,my+head+row*ih/RegionalMap.Rows,iw/RegionalMap.Columns+.1f,ih/RegionalMap.Rows+.1f,rgb);
            }
            Quad(mx,my,mw,2,accent);Quad(mx,my,mw,mh,dark);
        }
        void Line(Vector2 a,Vector2 b,float width0,Vector3 color)
        {
            var d=b-a;if(d.LengthSquared()<.0001f)return;
            var n=Vector2.Normalize(new Vector2(-d.Y,d.X))*width0*.5f;
            Vertex V(Vector2 p)=>new(new(p.X,p.Y,0),Vector3.Zero,color);
            Geometry.AddQuad(mesh,V(a+n),V(a-n),V(b-n),V(b+n));
        }
        void Quad(float l,float t,float w,float h0,Vector3 color)=>Geometry.AddQuad(mesh,new(new(l,t,0),Vector3.Zero,color),new(new(l+w,t,0),Vector3.Zero,color),new(new(l+w,t+h0,0),Vector3.Zero,color),new(new(l,t+h0,0),Vector3.Zero,color));
    }
}
