using System.Numerics;

namespace PlanetaryExpeditions;

internal readonly record struct NativeBeautyTriangle(Vector2 A,Vector2 B,Vector2 C);

/// <summary>
/// Optional VISUAL ONLY exterior berm: a clearly hypothetical height field on base terrain, outside the sector's
/// domain and every projected source triangle (including small inferred closures). It neither fills internal
/// holes nor changes walking, flight, placement, source geometry or its diagnostic provenance.
/// </summary>
internal sealed class BeautyTransition
{
    internal const float Step = .01f;
    internal const float Width = .5f;
    private const float SourceCell = .001f;
    private const float PadMargin = .6f;
    private const float ProjectionSlack = 2e-6f;
    private const float MaxGrade = .6f;
    private const int FaceLimit = 100_000;
    private readonly bool[] _blocked;
    private readonly bool[] _admitted;
    private readonly int _nx, _ny;
    private readonly Vector2 _first;
    private readonly List<Vertex> _mesh = [];
    private readonly Vector3 _paint;
    internal readonly record struct CellPatch(int X,int Y,int FirstVertex,int Count,float R0,float R1,float R2,float R3);
    private readonly List<CellPatch> _patches = [];
    internal IReadOnlyList<CellPatch> Patches => _patches;

    private BeautyTransition(int nx,int ny,Vector2 first,bool provenance)
    {
        (_nx,_ny,_first)=(nx,ny,first);
        _blocked=new bool[nx*ny]; _admitted=new bool[nx*ny];
        Provenance=provenance; _paint=provenance ? new(.35f,.18f,.66f) : PebbleLayout.GroundColor;
    }

    public bool Provenance { get; }
    public BeautyMargin? Margin { get; internal set; }
    public Vertex[] Mesh => Margin is { } m ? [.. _mesh, .. m.Mesh] : [.. _mesh];
    public float Rise { get; private set; }
    public int BorderSamples { get; private set; }
    public int BlockedCells { get; private set; }
    public int AdmittedCells { get; private set; }
    public int RejectedCells { get; private set; }
    public float Grade { get; private set; }
    public int FaceCount => _mesh.Count / 3;
    public Vector2 Origin => _first;
    public int Columns => _nx;
    public int Rows => _ny;
    public bool Admitted(int x,int y) => Valid(x,y) && _admitted[y*_nx+x];
    private bool Valid(int x,int y) => x>=0&&y>=0&&x<_nx&&y<_ny;
    internal bool Blocked(int x,int y) => Valid(x,y)&&_blocked[y*_nx+x];
    private (int X,int Y) Index(Vector2 p) => ((int)MathF.Floor((p.X-_first.X)/Step),(int)MathF.Floor((p.Y-_first.Y)/Step));
    private Vector2 Position(int x,int y) => _first + new Vector2(x*Step,y*Step);

    public static BeautyTransition Build(Vertex[] source,bool[] seen,bool[] domain,int columns,int rows,Vector2 first,float lift,
        Func<Vector2,Vector2> scene,Func<Vector2,Vector2> local,Func<float,float,float?> coarse,
        Func<Vector2,long?> nativePlane,Func<Vector2,Vector2,IEnumerable<NativeBeautyTriangle>> nativeTriangles,bool provenance)
    {
        var pad=(int)Math.Ceiling(PadMargin/Step);
        var nx=(columns+9)/10+pad*2;
        var ny=(rows+9)/10+pad*2;
        var beauty=new BeautyTransition(nx,ny,first-new Vector2(pad*Step),provenance);
        void BlockBox(Vector2 lo,Vector2 hi)
        {
            // Conservative supercover: a bounding box may reject unoccupied cells but cannot admit a source overlap.
            var (x0,y0)=beauty.Index(lo-new Vector2(ProjectionSlack));
            var (x1,y1)=beauty.Index(hi+new Vector2(ProjectionSlack));
            for(var y=Math.Max(0,y0);y<=Math.Min(ny-1,y1);y++)for(var x=Math.Max(0,x0);x<=Math.Min(nx-1,x1);x++)
                beauty._blocked[y*nx+x]=true;
        }
        for(var r=0;r<rows;r++)for(var c=0;c<columns;c++)if(domain[r*columns+c])
        {
            var a=first+new Vector2(c*SourceCell,r*SourceCell);
            BlockBox(a,a+new Vector2(SourceCell));
        }
        for(var i=0;i<source.Length;i+=3)
        {
            var a=source[i].Position;var b=source[i+1].Position;var c=source[i+2].Position;
            var lo=Vector3.Min(a,Vector3.Min(b,c));var hi=Vector3.Max(a,Vector3.Max(b,c));
            BlockBox(new(lo.X,lo.Y),new(hi.X,hi.Y));
        }
        beauty.BlockedCells=beauty._blocked.Count(b=>b);
        // Vertex-weighted (not independent samples) histogram of observed heights in cells bordering the exterior.
        // A rounded P80 amplitude is an illustrative prior, not a measured edge reconstruction.
        var histogram=new int[121];
        for(var i=0;i<source.Length;i++)
        {
            if(!seen[i/3])continue;
            var p=source[i].Position;var (x,y)=beauty.Index(new(p.X,p.Y));
            if(!beauty.Blocked(x,y)||beauty.Blocked(x-1,y)&&beauty.Blocked(x+1,y)&&beauty.Blocked(x,y-1)&&beauty.Blocked(x,y+1))continue;
            var at=scene(new(p.X,p.Y));
            if(coarse(at.X,at.Y) is not { } b)continue;
            var residual=p.Z+lift-b;
            if(!float.IsFinite(residual)||residual<0)continue;
            histogram[Math.Clamp((int)MathF.Round(residual*1000),0,120)]++;
            beauty.BorderSamples++;
        }
        if(beauty.BorderSamples==0)return beauty;
        var threshold=Math.Max(1,(int)Math.Ceiling(beauty.BorderSamples*.8));var sum=0;
        for(var mm=0;mm<histogram.Length;mm++)if((sum+=histogram[mm])>=threshold){beauty.Rise=mm/1000f;break;}
        if(beauty.Rise<=0)return beauty;

        // Chamfer distance from corners of blocked cells. Stable grid-node field so adjacent cells share geometry.
        // It is an exterior illustrative fade, not a geologic distance estimate.
        var stride=nx+1;var dist=Enumerable.Repeat(float.PositiveInfinity,stride*(ny+1)).ToArray();
        for(var y=0;y<ny;y++)for(var x=0;x<nx;x++)if(beauty.Blocked(x,y))
        {
            var k=y*stride+x;dist[k]=dist[k+1]=dist[k+stride]=dist[k+stride+1]=0;
        }
        const float diagonal=1.41421356f;
        void Relax(int x,int y,int xx,int yy,float d)
        {
            if(xx<0||yy<0||xx>nx||yy>ny)return;
            var k=y*stride+x;dist[k]=Math.Min(dist[k],dist[yy*stride+xx]+d);
        }
        for(var y=0;y<=ny;y++)for(var x=0;x<=nx;x++)
        {Relax(x,y,x-1,y,1);Relax(x,y,x,y-1,1);Relax(x,y,x-1,y-1,diagonal);Relax(x,y,x+1,y-1,diagonal);}
        for(var y=ny;y>=0;y--)for(var x=nx;x>=0;x--)
        {Relax(x,y,x+1,y,1);Relax(x,y,x,y+1,1);Relax(x,y,x-1,y+1,diagonal);Relax(x,y,x+1,y+1,diagonal);}
        float Raise(int x,int y)
        {
            var t=Math.Clamp(dist[y*stride+x]*Step/Width,0,1);
            return beauty.Rise*(1-t*t*(3-2*t));
        }
        // Native triangle candidates for the bounded rectangle once, then skip by AABB in each cell.
        var corners=new[]{scene(beauty.Position(0,0)),scene(beauty.Position(nx,0)),scene(beauty.Position(nx,ny)),scene(beauty.Position(0,ny))};
        var low=corners.Aggregate(Vector2.Min);var high=corners.Aggregate(Vector2.Max);
        var planes=nativeTriangles(low,high).Select(t=>new NativeBeautyTriangle(local(t.A),local(t.B),local(t.C))).ToArray();
        for(var y=0;y<ny;y++)for(var x=0;x<nx;x++)
        {
            if(beauty.Blocked(x,y))continue;
            var r0=Raise(x,y);var r1=Raise(x+1,y);var r2=Raise(x+1,y+1);var r3=Raise(x,y+1);
            if(Math.Max(Math.Max(r0,r1),Math.Max(r2,r3))<=0)continue;
            var a=beauty.Position(x,y);var b=beauty.Position(x+1,y);var c=beauty.Position(x+1,y+1);var d=beauty.Position(x,y+1);
            var candidate=new List<Vertex>(6);var grade=0f;var valid=true;var area=0d;
            var pa=scene(a);var plane=nativePlane(pa);
            var split=plane is null||nativePlane(scene(b))!=plane||nativePlane(scene(c))!=plane||nativePlane(scene(d))!=plane;
            Vector3 Point(Vector2 p,float raise)
            {
                var at=scene(p);
                if(coarse(at.X,at.Y) is not { } h){valid=false;return default;}
                return Geometry.World(at.X,at.Y,h+raise);
            }
            void Face(Vector2 x0,Vector2 x1,Vector2 x2,float h0,float h1,float h2)
            {
                var part=Math.Abs(Cross(x1-x0,x2-x0))/2;
                if(part<1e-12)return;
                area+=part;
                var p=Point(x0,h0);var q=Point(x1,h1);var s=Point(x2,h2);
                var n=Vector3.Cross(q-p,s-p);if(n.Y<0){n=-n;(q,s)=(s,q);}
                var longest=Math.Max(new Vector2(q.X-p.X,q.Z-p.Z).Length(),Math.Max(new Vector2(s.X-p.X,s.Z-p.Z).Length(),new Vector2(s.X-q.X,s.Z-q.Z).Length()));
                if(!(n.Y>0)||!(longest>0)||n.Y/longest<4e-6f){valid=false;return;}
                var g=new Vector2(n.X,n.Z).Length()/n.Y;
                if(!float.IsFinite(g)||g>MaxGrade){valid=false;return;}
                grade=Math.Max(grade,g);
                // A fully zero-height face would coincide with the ordinary mesh; don't draw it.
                if(Math.Max(h0,Math.Max(h1,h2))<=1e-7f)return;
                n=Vector3.Normalize(n);
                candidate.AddRange([new(p,n,beauty._paint),new(q,n,beauty._paint),new(s,n,beauty._paint)]);
            }
            void Triangle(Vector2 p,Vector2 q,Vector2 s,float hp,float hq,float hs)
            {
                if(!split){Face(p,q,s,hp,hq,hs);return;}
                var ab=q-p;var ac=s-p;var det=Cross(ab,ac);
                float H(Vector2 v){var delta=v-p;var u=Cross(delta,ac)/det;var t=Cross(ab,delta)/det;return Math.Max(0,(float)(hp+u*(hq-hp)+t*(hs-hp)));}
                foreach(var native in planes)
                {
                    var nlo=Vector2.Min(native.A,Vector2.Min(native.B,native.C));var nhi=Vector2.Max(native.A,Vector2.Max(native.B,native.C));
                    if(nhi.X<a.X||nlo.X>c.X||nhi.Y<a.Y||nlo.Y>c.Y)continue;
                    var polygon=Clip([p,q,s],native);
                    for(var k=1;k+1<polygon.Count;k++)Face(polygon[0],polygon[k],polygon[k+1],H(polygon[0]),H(polygon[k]),H(polygon[k+1]));
                }
            }
            Triangle(a,b,c,r0,r1,r2);Triangle(a,c,d,r0,r2,r3);
            if(!valid||Math.Abs(area-Step*Step)>Step*Step*.003||candidate.Count==0){beauty.RejectedCells++;continue;}
            if(beauty._mesh.Count/3+candidate.Count/3>FaceLimit)throw new InvalidDataException("beauty exterior exceeds bounded diagnostic geometry budget");
            beauty._admitted[y*nx+x]=true;beauty.AdmittedCells++;beauty.Grade=Math.Max(beauty.Grade,grade);
            beauty._patches.Add(new(x,y,beauty._mesh.Count,candidate.Count,r0,r1,r2,r3));beauty._mesh.AddRange(candidate);
        }
        return beauty;
    }

    // Suppress only an exterior diagnostic wall with nearby visual support. Internal holes retain their plate.
    public bool SupportsSkirt(Vector2 midpoint,Vector2 outward)
    {
        for(var i=1;i<=3;i++)
        {
            var (x,y)=Index(midpoint+outward*(i*Step*.75f));
            if(Admitted(x,y))return true;
        }
        return false;
    }

    private static double Cross(Vector2 a,Vector2 b)=>(double)a.X*b.Y-(double)a.Y*b.X;
    internal static List<Vector2> Clip(IEnumerable<Vector2> source,NativeBeautyTriangle triangle)
    {
        var poly=source.ToList();var sign=Math.Sign(Cross(triangle.B-triangle.A,triangle.C-triangle.A));
        if(sign==0)return [];
        foreach(var (u,v) in ((Vector2,Vector2)[])[(triangle.A,triangle.B),(triangle.B,triangle.C),(triangle.C,triangle.A)])
        {
            if(poly.Count==0)break;
            var old=poly;poly=[];
            double Side(Vector2 p)=>sign*Cross(v-u,p-u);
            var a=old[^1];var da=Side(a);
            foreach(var b in old)
            {
                var db=Side(b);
                if((da>=0)!=(db>=0))poly.Add(Vector2.Lerp(a,b,(float)(da/(da-db))));
                if(db>=0)poly.Add(b);
                (a,da)=(b,db);
            }
        }
        return poly;
    }
}
