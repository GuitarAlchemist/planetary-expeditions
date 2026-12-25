using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Instrument geometry derived from actual pilot state and native terrain.
/// V2 is still a projected display on the live camera, not RTT or sensor emulation.</summary>
internal static class MonocycleInstruments
{
    internal readonly record struct TerrainSurface(Vector2?[] Points,int[] Faces,float Relief);
    internal static float SpeedFraction(int speed10,int limit10=40)=>limit10>0?Math.Clamp(Math.Abs((float)speed10)/limit10,0,1):throw new ArgumentOutOfRangeException(nameof(limit10));
    internal static int HeadingDelta(int heading,int tick)=>((tick-heading+540)%360)-180;
    internal static int PitchTenth(ExploreView view)
    {
        var d=view.Target-view.Eye;
        return (int)MathF.Round(float.RadiansToDegrees(MathF.Atan2(d.Y,MathF.Sqrt(d.X*d.X+d.Z*d.Z)))*10);
    }
    // Oblique perspective mesh, north up; only whole cells with four finite
    // samples are triangulated. Elevation display is relative, bounded for fit.
    internal static TerrainSurface Terrain(MonocycleTerrainPanel data,float w,float h)
    {
        const int cols=MonocycleTerrainPanel.Columns,rows=MonocycleTerrainPanel.Rows;
        if(data.Heights.Length!=cols*rows)throw new InvalidDataException("Local DTM dimensions.");
        var points=new Vector2?[cols*rows];var faces=new List<int>();
        var valid=data.Heights.Where(float.IsFinite).ToArray();
        if(valid.Length==0)return new(points,[],0);
        var low=valid.Min();var high=valid.Max();var mid=(low+high)*.5f;
        float zScale=Math.Min(w*.014f,h*.032f/Math.Max(.001f,high-low));
        for(int y=0;y<rows;y++)for(int x=0;x<cols;x++)
        {
            var z=data.Heights[y*cols+x];if(!float.IsFinite(z))continue;
            float t=y/(float)(rows-1),perspective=float.Lerp(.74f,1,t);
            points[y*cols+x]=new(w*.5f+(x/(float)(cols-1)-.5f)*w*.255f*perspective,
                h*(.770f+t*.100f)-(z-mid)*zScale);
        }
        // Near to far for this HUD's LESS depth convention.
        for(int y=rows-2;y>=0;y--)for(int x=0;x<cols-1;x++)
        {
            int a=y*cols+x,b=a+1,c=a+cols+1,d=a+cols;
            if(points[a] is null||points[b] is null||points[c] is null||points[d] is null)continue;
            faces.AddRange([a,b,c,a,c,d]);
        }
        return new(points,[..faces],high-low);
    }

    internal static void Build(List<Vertex> mesh,MonocycleHudSample s,float w,float h,RealText font)
    {
        Vector3 screen=new(.014f,.023f,.026f),edge=new(.13f,.145f,.145f),graphite=new(.035f,.045f,.046f);
        Vector3 text=new(.88f,.91f,.90f),cyan=new(.36f,.80f,.80f),muted=new(.22f,.36f,.36f),amber=new(.92f,.53f,.22f);
        bool fr=font.IsFrench;
        string T(string english,string french)=>fr?french:english;
        void Word(string value,float x,float y,int px,Vector3 c)=>font.AddWheelWord(mesh,value,new(x,y),c,screen,px);
        Vertex V(Vector2 p,Vector3 color)=>new(new(p,0),Vector3.Zero,color);
        void Tri(Vector2 a,Vector2 b,Vector2 c,Vector3 color)
        {
            var cross=(b.X-a.X)*(c.Y-a.Y)-(b.Y-a.Y)*(c.X-a.X);
            if(MathF.Abs(cross)<1e-6f)return;
            if(cross>0)mesh.AddRange([V(a,color),V(b,color),V(c,color)]);
            else mesh.AddRange([V(a,color),V(c,color),V(b,color)]);
        }
        void Poly(Vector3 color,params Vector2[] p){for(int i=1;i<p.Length-1;i++)Tri(p[0],p[i],p[i+1],color);}
        void Line(Vector2 a,Vector2 b,float thickness,Vector3 color)
        {
            if(Vector2.DistanceSquared(a,b)<.0001f)return;
            var d=b-a;var n=Vector2.Normalize(new(-d.Y,d.X))*thickness*.5f;
            Poly(color,a+n,a-n,b-n,b+n);
        }
        Vector2 P(float x,float y)=>new(x*w,y*h);
        void Chamfer(float x,float y,float width,float height,float cut,Vector3 color)
            =>Poly(color,new(x+cut,y),new(x+width-cut,y),new(x+width,y+cut),new(x+width,y+height-cut),
                new(x+width-cut,y+height),new(x+cut,y+height),new(x,y+height-cut),new(x,y+cut));
        float unit=h/540;
        // Small, instrument-style captions and real measured values.
        Word(T("FORWARD SENSOR / LIVE","CAPTEUR AVANT / DIRECT"),w*.5f,h*.056f,12,cyan);
        Word(T("SPEED","VITESSE"),w*.232f,h*.733f,12,cyan);
        Word(FormattableString.Invariant($"{s.Speed10/10f:0.0}"),w*.232f,h*.801f,29,text);
        Word(T("m/s","m/s"),w*.232f,h*.838f,12,cyan);
        Word(s.Speed10<0?T("REV","RECUL"):s.Speed10>0?T("FWD","AVANT"):T("STOP","ARRÊT"),w*.232f,h*.866f,11,amber);
        Word(T("LOCAL DTM   /   N","RELIEF LOCAL   /   N"),w*.5f,h*.733f,12,cyan);
        Word(T("HEADING","CAP"),w*.768f,h*.733f,12,cyan);
        Word(FormattableString.Invariant($"{s.Heading:000}°"),w*.768f,h*.777f,24,text);
        Word(FormattableString.Invariant($"{s.Distance10/10.0:0.0} m"),w*.768f,h*.862f,14,text);
        Word(T("TRAVEL","PARCOURS"),w*.718f,h*.862f,10,cyan);
        Word(T("CAM PITCH","PENTE CAM"),w*.855f,h*.849f,9,cyan);
        Word(FormattableString.Invariant($"{s.Pitch10/10f:+0.0;-0.0;0.0}°"),w*.855f,h*.876f,11,text);
        Word(s.Blocked?T("TERRAIN LIMIT","LIMITE TERRAIN"):T("WASD / ZQSD / ARROWS","WASD / ZQSD / FLÈCHES"),w*.5f,h*.949f,12,s.Blocked?amber:muted);
        Word(T("V VIEW   M EXIT","V VUE   M SORTIR"),w*.5f,h*.976f,11,text);
        Word(T("KINEMATIC  /  g 3.71","CINÉMATIQUE  /  g 3.71"),w*.758f,h*.951f,10,muted);
        // Speed arc: actual signed reading with magnitude on bounded 0-4m/s scale.
        var center=P(.232f,.803f);float radius=Math.Min(w*.082f,h*.093f);
        Vector2 Rad(float angle,float r)=>center+r*new Vector2(MathF.Cos(float.DegreesToRadians(angle)),MathF.Sin(float.DegreesToRadians(angle)));
        float selected=150+240*SpeedFraction(s.Speed10,s.SpeedLimit10);
        for(int i=0;i<33;i++)
        {
            float a=150+i*7.5f;
            var c=a<=selected?cyan:muted*.48f;
            Line(Rad(a,radius-2*unit),Rad(a,radius-(i%8==0?8:5)*unit),1.35f*unit,c);
        }
        Line(Rad(selected,radius+1*unit),Rad(selected,radius-12*unit),2*unit,amber);
        for(int i=0;i<4;i++)
        {
            float a=150+i*60;
            Line(Rad(a,radius+4*unit),Rad(a,radius+6*unit),.8f*unit,muted);
        }
        Word("0",center.X-radius*.89f,center.Y+radius*.76f,10,muted);
        Word(FormattableString.Invariant($"{s.SpeedLimit10/10f:0.#}"),center.X+radius*.89f,center.Y+radius*.76f,10,muted);
        // Heading tape uses the real (north-referenced) heading, wrapping at 360.
        float tapeX=w*.768f,tapeY=h*.817f,tapeW=w*.19f;
        for(int tick=0;tick<360;tick+=5)
        {
            int delta=HeadingDelta(s.Heading,tick);if(Math.Abs(delta)>55)continue;
            float x=tapeX+tapeW*delta/110;
            Line(new(x,tapeY-2*unit),new(x,tapeY+(tick%15==0?6:3)*unit),.75f*unit,tick%15==0?cyan:muted);
            if(tick%45==0)Word(tick%90==0?new[]{"N","E","S",fr?"O":"W"}[tick/90]:tick.ToString(),x,tapeY-8*unit,9,muted);
        }
        Line(new(tapeX,tapeY-4*unit),new(tapeX,tapeY+8*unit),1.6f*unit,amber);
        // A small attitude witness from actual camera elevation. Roll is not
        // fabricated: the world-up view has no roll control.
        var attitude=P(.855f,.832f);float ar=w*.018f;
        float dy=Math.Clamp(s.Pitch10/10f/45f,-.8f,.8f)*h*.012f;
        Line(new(attitude.X-ar,attitude.Y+dy),new(attitude.X+ar,attitude.Y+dy),1.0f*unit,cyan);
        Line(attitude+new Vector2(-ar*.45f,0),attitude+new Vector2(ar*.45f,0),1.2f*unit,amber);

        if(s.Terrain is {} data)
        {
            var map=Terrain(data,w,h);
            if(map.Faces.Length>0)
            {
                Word(FormattableString.Invariant($"Δh {map.Relief:0.0} m"),w*.5f,h*.886f,10,muted);
                // One wire per known complete cell edge; triangle strip order not used.
                int centre=(MonocycleTerrainPanel.Rows/2)*MonocycleTerrainPanel.Columns+MonocycleTerrainPanel.Columns/2;
                if(map.Points[centre] is {} mark){Line(mark-new Vector2(4,0)*unit,mark+new Vector2(4,0)*unit,1.6f*unit,amber);Line(mark-new Vector2(0,4)*unit,mark+new Vector2(0,4)*unit,1.6f*unit,amber);}
                var edges=new HashSet<(int,int)>();
                for(int i=0;i<map.Faces.Length;i+=3)
                {
                    int a=map.Faces[i],b=map.Faces[i+1],c=map.Faces[i+2];
                    foreach(var (u,v) in new[]{(a,b),(b,c),(c,a)})
                    {
                        if(Math.Abs(u-v)!=1&&Math.Abs(u-v)!=MonocycleTerrainPanel.Columns)continue;
                        if(edges.Add((Math.Min(u,v),Math.Max(u,v))))Line(map.Points[u]!.Value,map.Points[v]!.Value,.65f*unit,muted);
                    }
                }
                for(int i=0;i<map.Faces.Length;i+=3)
                {
                    int a=map.Faces[i],b=map.Faces[i+1],c=map.Faces[i+2];
                    float grade=Math.Clamp(Math.Abs(data.Heights[a]-data.Heights[c])*.3f,0,.5f);
                    Tri(map.Points[a]!.Value,map.Points[b]!.Value,map.Points[c]!.Value,Vector3.Lerp(new(.045f,.061f,.060f),new(.16f,.22f,.19f),grade));
                }
            }
            else Word(T("NO DATA","NON OBSERVÉ"),w*.5f,h*.809f,12,muted);
        }
        else Word(T("NO DATA","NON OBSERVÉ"),w*.5f,h*.809f,12,muted);
        // Integrated lens shapes: chamfered instrument recesses, dark glass,
        // slim metallic rims and a sweeping structural coaming. Near-first.
        foreach(var (cx,width) in new[]{(.232f,.218f),(.5f,.307f),(.768f,.218f)})
        {
            float l=w*(cx-width/2),tw=w*width,t=h*.713f,th=h*.189f,cut=6*unit;
            Chamfer(l+2*unit,t+2*unit,tw-4*unit,th-4*unit,cut,screen);
            Chamfer(l,t,tw,th,cut+1*unit,edge);
        }
        // A single curved console silhouette around the three instruments,
        // rather than three floating cards. The trim's 3D aperture is untouched.
        Poly(graphite,P(.10f,.723f),P(.132f,.704f),P(.868f,.704f),P(.90f,.723f),P(.87f,.905f),P(.13f,.905f));
        Line(P(.135f,.701f),P(.865f,.701f),1.4f*unit,edge);
        Line(P(.115f,.908f),P(.34f,.908f),1.4f*unit,amber*.55f);
        Line(P(.66f,.908f),P(.885f,.908f),1.4f*unit,amber*.55f);
    }
}
