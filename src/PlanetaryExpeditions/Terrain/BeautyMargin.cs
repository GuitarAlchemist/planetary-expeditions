using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// Hypothetical visual rim only. It may cross the diagnostic domain boundary but never a projected stereo
/// face (observed or inferred), an enclosed hole, or the actual walking/contact geometry.
/// </summary>
internal sealed class BeautyMargin
{
    internal const float Cell=.001f;
    internal const int Reach=50; // mm of cardinal penetration into the UNKNOWN rim
    internal const int Pad=60; // exterior flood frame, aligned to the coarse 10mm berm
    internal const int FaceLimit=65000;
    private const float ProjectionSlack=2e-6f;
    private const float MaxGrade=.6f;
    private const int Bridge=20; // bounded connector to the old exterior berm, outside D
    private readonly bool[] _admitted;
    private readonly List<Vertex> _mesh=[];
    private readonly List<Patch> _patches=[];
    internal readonly record struct Patch(int X,int Y,int Side,int FirstVertex,int Count);
    public IReadOnlyList<Patch> Patches=>_patches;
    public Vertex[] Mesh=>[.._mesh];
    public int FaceCount=>_mesh.Count/3;
    public int Columns{get;}
    public int Rows{get;}
    public Vector2 Origin{get;}
    public int DomainCells{get;private set;}
    public int ExteriorCells{get;private set;}
    public int RejectedCells{get;private set;}
    public int EligibleDomainCells{get;private set;}
    public int EnclosedCells{get;private set;}
    public float Grade{get;private set;}
    public bool Admitted(int x,int y)=>x>=0&&y>=0&&x<Columns&&y<Rows&&_admitted[y*Columns+x];

    private BeautyMargin(int columns,int rows,Vector2 origin)
    {
        (Columns,Rows,Origin)=(columns,rows,origin);_admitted=new bool[columns*rows];
    }

    // All four axis neighbours, no corner bridges. The initial flood stays outside D; a second wave counts
    // the cardinal distance from TRUE exterior into empty cells. This excludes exterior-looking pockets
    // separated by projected overhangs and all enclosed UNKNOWN components.
    internal static int[] Distances(bool[] domain,bool[] blocked,int columns,int rows)
    {
        var distance=Enumerable.Repeat(-1,blocked.Length).ToArray();
        var q=new Queue<int>();
        for(var i=0;i<distance.Length;i++)
            if((i%columns==0||i%columns==columns-1||i<columns||i>=columns*(rows-1))&&!domain[i]&&!blocked[i])
            {distance[i]=0;q.Enqueue(i);}
        void Neighbors(int k,Action<int> visit)
        {
            if(k%columns>0)visit(k-1);
            if(k%columns<columns-1)visit(k+1);
            if(k>=columns)visit(k-columns);
            if(k<columns*(rows-1))visit(k+columns);
        }
        while(q.TryDequeue(out var k))
            Neighbors(k,n=>{if(distance[n]<0&&!domain[n]&&!blocked[n]){distance[n]=0;q.Enqueue(n);}});
        for(var i=0;i<distance.Length;i++)if(distance[i]==0)q.Enqueue(i);
        while(q.TryDequeue(out var k))
            Neighbors(k,n=>{if(distance[n]<0&&!blocked[n]){distance[n]=distance[k]+1;q.Enqueue(n);}});
        return distance;
    }

    // SAT triangle versus the expanded projected mm square. Degenerate projected faces conservatively
    // block their expanded bbox; never infer that a vertical edge is harmless.
    private static bool Touches(Vector2 a,Vector2 b,Vector2 c,Vector2 lo)
    {
        static double Cross(Vector2 p,Vector2 q)=>(double)p.X*q.Y-(double)p.Y*q.X;
        var sign=Math.Sign(Cross(b-a,c-a));if(sign==0)return true;
        var centre=lo+new Vector2(Cell/2);
        bool Edge(Vector2 p,Vector2 q)
        {
            var d=q-p;var side=sign*Cross(d,centre-p);
            return side>=-(Cell/2+ProjectionSlack)*(Math.Abs(d.X)+Math.Abs(d.Y));
        }
        return Edge(a,b)&&Edge(b,c)&&Edge(c,a);
    }

    public static BeautyMargin Build(BeautyTransition berm,Vertex[] source,bool[] domain,int columns,int rows,Vector2 first,
        Func<Vector2,Vector2> scene,Func<Vector2,Vector2> local,Func<float,float,float?> coarse,
        Func<Vector2,long?> nativePlane,Func<Vector2,Vector2,IEnumerable<NativeBeautyTriangle>> nativeTriangles)
    {
        // Same integer-mm origin as D. The coarse berm's grid starts exactly 600mm outside it;
        // snapping fine coordinates to its 10mm boundaries avoids a second floating-point seam.
        var margin=new BeautyMargin(columns+Pad*2,rows+Pad*2,first-new Vector2(Pad*Cell));
        var (w,h)=(margin.Columns,margin.Rows);
        var blocked=new bool[w*h];var D=new bool[w*h];var eligible=new bool[w*h];
        if(berm.Rise<=0)return margin;
        for(var y=0;y<rows;y++)for(var x=0;x<columns;x++)D[(y+Pad)*w+x+Pad]=domain[y*columns+x];
        int Key(float p,float origin)=>(int)Math.Floor(((double)p-origin)/Cell);
        Vector2 Fine(int x,int y)=>margin.Origin+new Vector2(x*Cell,y*Cell);
        // Source positions outside the flood frame could connect behind it. Fail closed.
        foreach(var v in source)
        {
            var p=v.Position;
            if(p.X<=margin.Origin.X+Cell||p.Y<=margin.Origin.Y+Cell||p.X>=margin.Origin.X+(w-1)*Cell||p.Y>=margin.Origin.Y+(h-1)*Cell)
                throw new InvalidDataException("hypothetical margin source reaches the flood-frame border");
        }
        for(var i=0;i<source.Length;i+=3)
        {
            var p=source[i].Position;var q=source[i+1].Position;var r=source[i+2].Position;
            var a=new Vector2(p.X,p.Y);var b=new Vector2(q.X,q.Y);var c=new Vector2(r.X,r.Y);
            var lo=Vector2.Min(a,Vector2.Min(b,c))-new Vector2(ProjectionSlack);
            var hi=Vector2.Max(a,Vector2.Max(b,c))+new Vector2(ProjectionSlack);
            for(var y=Math.Max(0,Key(lo.Y,margin.Origin.Y));y<=Math.Min(h-1,Key(hi.Y,margin.Origin.Y));y++)
                for(var x=Math.Max(0,Key(lo.X,margin.Origin.X));x<=Math.Min(w-1,Key(hi.X,margin.Origin.X));x++)
                    if(!blocked[y*w+x]&&Touches(a,b,c,Fine(x,y)))blocked[y*w+x]=true;
        }
        var distance=Distances(D,blocked,w,h);
        (int X,int Y) Coarse(int x,int y)
        {
            var at=Fine(x,y)+new Vector2(Cell/2);
            return ((int)Math.Floor((at.X-berm.Origin.X)/BeautyTransition.Step),(int)Math.Floor((at.Y-berm.Origin.Y)/BeautyTransition.Step));
        }
        bool CanBridge(int x,int y)
        {
            var (u,v)=Coarse(x,y);return berm.Blocked(u,v);
        }
        var bridge=Enumerable.Repeat(-1,w*h).ToArray();var next=new Queue<int>();
        for(var i=0;i<D.Length;i++)
        {
            if(!D[i]||blocked[i])continue;
            if(distance[i]<0){margin.EnclosedCells++;continue;}
            if(distance[i]>Reach||!CanBridge(i%w,i/w))continue;
            eligible[i]=true;margin.EligibleDomainCells++;bridge[i]=0;next.Enqueue(i);
        }
        // Across the sub-centimetre supercover gap only: no extension of the coarse berm itself.
        while(next.TryDequeue(out var k))
        {
            if(bridge[k]>=Bridge)continue;
            void Visit(int i)
            {
                if(bridge[i]>=0||D[i]||blocked[i]||distance[i]!=0||!CanBridge(i%w,i/w))return;
                eligible[i]=true;bridge[i]=bridge[k]+1;next.Enqueue(i);
            }
            if(k%w>0)Visit(k-1);if(k%w<w-1)Visit(k+1);if(k>=w)Visit(k-w);if(k<w*(h-1))Visit(k+w);
        }

        // Fine cells aligned to the actual coarse grid. All candidate nodes on its boundaries have exactly
        // the coordinates used by the berm. The coarse blocked cell's ring-adjacent corner rise is Rise.
        Vector2 Node(int x,int y,int coarseX,int coarseY)
        {
            var p=Fine(x,y);
            var lo=berm.Origin+new Vector2(coarseX*BeautyTransition.Step,coarseY*BeautyTransition.Step);
            var hi=berm.Origin+new Vector2((coarseX+1)*BeautyTransition.Step,(coarseY+1)*BeautyTransition.Step);
            static float Snap(float p,float lo,float hi)=>Math.Abs(p-lo)<ProjectionSlack?lo:Math.Abs(p-hi)<ProjectionSlack?hi:p;
            return new(Snap(p.X,lo.X,hi.X),Snap(p.Y,lo.Y,hi.Y));
        }
        var corners=new[]{scene(Fine(0,0)),scene(Fine(w,0)),scene(Fine(w,h)),scene(Fine(0,h))};
        var planes=nativeTriangles(corners.Aggregate(Vector2.Min),corners.Aggregate(Vector2.Max))
            .Select(t=>new NativeBeautyTriangle(local(t.A),local(t.B),local(t.C))).ToArray();
        var colour=berm.Provenance?new Vector3(.35f,.18f,.66f):PebbleLayout.GroundColor;
        bool Ready(int x,int y)=>x>=0&&y>=0&&x<w&&y<h&&eligible[y*w+x]&&!margin._admitted[y*w+x];
        for(var y=0;y<h;y++)for(var x=0;x<w;x++)
        {
            if(!Ready(x,y))continue;
            var (u,v)=Coarse(x,y);
            // 2x2 blocks preserve exactly the same constant-rise plane, reducing triangles while keeping
            // the 1mm mask. Never cross a coarse cell, a denied fine cell or the 50mm depth bound.
            var size=Ready(x+1,y)&&Ready(x,y+1)&&Ready(x+1,y+1)&&Coarse(x+1,y+1)==(u,v)?2:1;
            var a=Node(x,y,u,v);var b=Node(x+size,y,u,v);var c=Node(x+size,y+size,u,v);var d=Node(x,y+size,u,v);
            var plane=nativePlane(scene(a));var split=plane is null||nativePlane(scene(b))!=plane||nativePlane(scene(c))!=plane||nativePlane(scene(d))!=plane;
            var faces=new List<Vertex>(6);var valid=true;var area=0d;var grade=0f;
            Vector3 Point(Vector2 q)
            {
                var at=scene(q);if(coarse(at.X,at.Y) is not { } z){valid=false;return default;}
                // Snapping and conversion to scene floats must not consume the entire 2um
                // projection margin. Reject the whole rectangle if its actual support escapes it.
                var own=local(at);var lo=Fine(x,y);var hi=Fine(x+size,y+size);
                const float coordinateBudget=ProjectionSlack*.75f;
                if(own.X<lo.X-coordinateBudget||own.Y<lo.Y-coordinateBudget||own.X>hi.X+coordinateBudget||own.Y>hi.Y+coordinateBudget)
                    valid=false;
                return Geometry.World(at.X,at.Y,z+berm.Rise);
            }
            void Face(Vector2 p,Vector2 q,Vector2 r)
            {
                var part=Math.Abs((double)(q.X-p.X)*(r.Y-p.Y)-(double)(q.Y-p.Y)*(r.X-p.X))/2;
                if(part<1e-12)return;area+=part;
                var P=Point(p);var Q=Point(q);var R=Point(r);
                var n=Vector3.Cross(Q-P,R-P);if(n.Y<0){n=-n;(Q,R)=(R,Q);}
                var longest=Math.Max(new Vector2(Q.X-P.X,Q.Z-P.Z).Length(),Math.Max(new Vector2(R.X-P.X,R.Z-P.Z).Length(),new Vector2(R.X-Q.X,R.Z-Q.Z).Length()));
                if(!(n.Y>0)||!(longest>0)||n.Y/longest<4e-6f){valid=false;return;}
                var g=new Vector2(n.X,n.Z).Length()/n.Y;if(!float.IsFinite(g)||g>MaxGrade){valid=false;return;}
                grade=Math.Max(grade,g);n=Vector3.Normalize(n);
                faces.AddRange([new(P,n,colour),new(Q,n,colour),new(R,n,colour)]);
            }
            void Triangle(Vector2 p,Vector2 q,Vector2 r)
            {
                if(!split){Face(p,q,r);return;}
                foreach(var native in planes)
                {
                    var lo=Vector2.Min(native.A,Vector2.Min(native.B,native.C));var hi=Vector2.Max(native.A,Vector2.Max(native.B,native.C));
                    if(hi.X<a.X||lo.X>c.X||hi.Y<a.Y||lo.Y>c.Y)continue;
                    var poly=BeautyTransition.Clip([p,q,r],native);
                    for(var i=1;i+1<poly.Count;i++)Face(poly[0],poly[i],poly[i+1]);
                }
            }
            Triangle(a,b,c);Triangle(a,c,d);
            var expected=(double)(c.X-a.X)*(c.Y-a.Y);
            if(!valid||Math.Abs(area-expected)>expected*.003||faces.Count==0)
            {margin.RejectedCells+=size*size;for(var j=0;j<size;j++)for(var i=0;i<size;i++)eligible[(y+j)*w+x+i]=false;continue;}
            if(margin.FaceCount+faces.Count/3>FaceLimit)throw new InvalidDataException("hypothetical margin exceeds bounded diagnostic geometry budget");
            for(var j=0;j<size;j++)for(var i=0;i<size;i++)
            {
                var k=(y+j)*w+x+i;margin._admitted[k]=true;
                if(D[k])margin.DomainCells++;else margin.ExteriorCells++;
            }
            margin._patches.Add(new(x,y,size,margin._mesh.Count,faces.Count));margin._mesh.AddRange(faces);margin.Grade=Math.Max(margin.Grade,grade);
        }
        return margin;
    }
}
