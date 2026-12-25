using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using PlanetaryExpeditions;
using PlanetaryExpeditions.SceneReload;

internal static class MarginCheck
{
    public static void Run(Action<string,bool,string> check,string? folder,string? points,string? tilePath)
    {
        // A diagonal-only exit is not a valid exterior connection.
        var D=Enumerable.Repeat(true,25).ToArray();var B=Enumerable.Repeat(true,25).ToArray();
        D[0]=false;B[0]=false;B[6]=false;
        var d=BeautyMargin.Distances(D,B,5,5);
        check("margin refuses diagonal-only exterior connection",d[0]==0&&d[6]<0,"8-neighbour flood would connect the enclosed cell");

        const int side=72;const float cell=.001f;
        var verts=new List<Vertex>();var seen=new List<bool>();
        static float Base(float x,float y)=>.12f*MathF.Abs(x-y);
        static bool Hole(int x,int y)=>y<14||x<5||x is >=35 and <45&&y is >=35 and <45;
        for(var y=0;y<side;y++)for(var x=0;x<side;x++)
        {
            if(Hole(x,y))continue;
            static Vertex V(int x,int y)=>new(new(x*cell,y*cell,Base(x*cell,y*cell)+.05f),Vector3.UnitZ,Vector3.One);
            verts.AddRange([V(x,y+1),V(x+1,y+1),V(x+1,y),V(x,y+1),V(x+1,y),V(x,y)]);seen.AddRange([true,true]);
        }
        // Inferred overhang lies in the free edge ribbon and must itself exclude projected fill.
        verts.AddRange([new(new(-.012f,.025f,.05f),Vector3.UnitZ,Vector3.One),new(new(.012f,.025f,.05f),Vector3.UnitZ,Vector3.One),new(new(.012f,.033f,.05f),Vector3.UnitZ,Vector3.One)]);seen.Add(false);
        MeasuredSector Make()=>new([..verts],[..seen],Enumerable.Repeat(true,side*side).ToArray(),new bool[side*side],side,side,Vector2.Zero,new(new(.036f,.036f),new(0,1)),(x,y)=>Base(x,y));
        static IEnumerable<NativeBeautyTriangle> Planes(Vector2 _,Vector2 __)=>[new(new(-1,-1),new(1,-1),new(1,1)),new(new(-1,-1),new(1,1),new(-1,1))];
        static long? Plane(Vector2 v)=>v.X>=v.Y?0:1;
        var synthetic=Make();
        Validate(check,synthetic,Plane,Planes,(x,y)=>Base(x,y),"synthetic",true);
        var ms=synthetic.Beauty!.Margin!;
        check("margin keeps isolated UNKNOWN hole and inferred overhang empty",
            !ms.Admitted(BeautyMargin.Pad+39,BeautyMargin.Pad+39)
            && !ms.Admitted(BeautyMargin.Pad+8,BeautyMargin.Pad+27)
            && synthetic.At(new(.0395f,.0395f)).Kind==ContactKind.Unknown,
            "enclosed hole and a face across the edge");
        var material=Make();material.AddBeauty(Plane,Planes,false,margin:true);
        var matMargin=material.Beauty!.Margin!;
        var pale=matMargin.Mesh;var purple=ms.Mesh;
        Vertex[] ordinary=[new(new(-1,0,-1),Vector3.UnitY,PebbleLayout.GroundColor),new(new(-2,0,-1),Vector3.UnitY,PebbleLayout.GroundColor),new(new(-1,0,-2),Vector3.UnitY,PebbleLayout.GroundColor)];
        var complete=material.BuildMesh(true);var mixed=material.AddTo(ordinary,3,complete,[],paintExterior:true);var beauty=material.Beauty.Mesh;
        check("margin material prefix includes only exterior/margin and protects measured and diagnostic suffix",
            pale.All(v=>v.Color==PebbleLayout.GroundColor)&&purple.All(v=>v.Color==new Vector3(.35f,.18f,.66f))
            && pale.Select(v=>(v.Position,v.Normal)).SequenceEqual(purple.Select(v=>(v.Position,v.Normal)))
            && mixed.Painted==3+beauty.Length&&mixed.Vertices.AsSpan(3,beauty.Length).SequenceEqual(beauty)
            && mixed.Vertices.AsSpan()[(3+beauty.Length)..].SequenceEqual(complete.AsSpan(0,complete.Length-beauty.Length)),
            $"{pale.Length/3} margin faces, same geometry in violet and ordinary soil");
        if(folder is null||points is null||tilePath is null)return;
        var tile=TerrainTile.Load(tilePath);var (_,real)=Sol3Coupon.Load(folder,points).PlaceIn(tile.GroundLevelStage(),tile.GroundVertices,tile.DrawnHeight,CouponPaint.Provenance);
        Validate(check,real,tile.DrawnPlane,tile.DrawnTriangles,(x,y)=>tile.DrawnHeight(x,y)!.Value,"real",true);
        var rm=real.Beauty!.Margin!;
        check("real margin reaches substantial eligible border without widening",
            rm.DomainCells>=25000&&rm.DomainCells>=.9*rm.EligibleDomainCells&&rm.FaceCount<=BeautyMargin.FaceLimit,
            $"{rm.DomainCells}/{rm.EligibleDomainCells} domain, {rm.ExteriorCells} bridge, {rm.FaceCount} faces");
        CheckCompactLabels(check,folder,points,tile);
    }

    private static void CheckCompactLabels(Action<string,bool,string> check,string folder,string points,TerrainTile tile)
    {
        // The real PlaceIn path with a trivial ordinary ground prefix. The
        // witness captures old label strings, plus deterministic label triangles,
        // independent of font rasterisation (tested by RealTextCheck).
        Vertex[] ordinary=[new(new(-100,0,-100),Vector3.UnitY,Vector3.One),new(new(-99,0,-100),Vector3.UnitY,Vector3.One),new(new(-100,0,-99),Vector3.UnitY,Vector3.One)];
        var fixture=tile.GroundLevelStage() with{BuildMesh=_=>ordinary};
        var writer=Geometry.LabelWriter;
        var labels=new List<string>();
        Geometry.LabelWriter=(mesh,line,row)=>
        {
            labels.Add($"{row}:{line}");
            for(var i=0;i<3;i++)mesh.Add(new(new(i,row,0),Vector3.Zero,Vector3.One));
        };
        try
        {
            (StageMesh Mesh,string[] Labels,MeasuredSector Sector) Build(CouponPaint paint,bool compact)
            {
                labels.Clear();
                var (stage,sector)=Sol3Coupon.Load(folder,points).PlaceIn(fixture,ordinary.Length,tile.DrawnHeight,paint,
                    tile.DrawnPlane,tile.DrawnTriangles,margin:true,compactHud:compact);
                var mesh=stage.BuildMesh(new LandingMarker(0,0));
                return(mesh,labels.ToArray(),sector);
            }
            var old=Build(CouponPaint.Material,false);
            var compact=Build(CouponPaint.Material,true);
            var expected=new[]{
                "5:SOL 3 SECTOR: PLACE IS ILLUSTRATIVE, NOT MAPPED",
                "6:BLACK: NOT SEEN BY THE ROVER. COLOURS ASSUMED",
                "7:HYPOTHETICAL EXTERIOR: VISUAL ONLY, CONTACT UNCHANGED",
                "8:HYPOTHETICAL MARGIN: CONTACT STILL UNKNOWN"};
            var contacts=Enumerable.Range(0,1024).Select(i=>
                old.Sector.ToScene(old.Sector.SourceFirst+new Vector2((i%32+.5f)/32,(i/32+.5f)/32)*old.Sector.Size)).ToArray();
            check("compact preview removes only old text suffix; all rendered ground and contacts remain exact",
                old.Labels.SequenceEqual(expected)&&compact.Labels.Length==0&&
                old.Mesh.Painted==compact.Mesh.Painted&&old.Mesh.Vertices.AsSpan(0,old.Mesh.Vertices.Length-12).SequenceEqual(compact.Mesh.Vertices.AsSpan())&&
                Fingerprint(old.Sector)==Fingerprint(compact.Sector)&&contacts.Select(old.Sector.At).SequenceEqual(contacts.Select(compact.Sector.At)),
                $"{compact.Mesh.Vertices.Length} exact non-label vertices, {contacts.Length} contact samples, source hash {Fingerprint(compact.Sector)}");
            var diagnostic=Build(CouponPaint.Provenance,false);
            var requested=Build(CouponPaint.Provenance,true);
            expected[3]="8:VIOLET: HYPOTHETICAL; MARGIN CONTACT UNKNOWN";
            check("provenance mode keeps exact old labels and all packed vertices even when compact requested",
                diagnostic.Labels.SequenceEqual(expected)&&requested.Labels.SequenceEqual(expected)&&
                diagnostic.Mesh.Painted==requested.Mesh.Painted&&diagnostic.Mesh.Vertices.SequenceEqual(requested.Mesh.Vertices),
                $"{diagnostic.Mesh.Vertices.Length} vertices");
        }
        finally{Geometry.LabelWriter=writer;}
    }

    private static string Fingerprint(MeasuredSector s)
    {
        using var h=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        h.AppendData(MemoryMarshal.AsBytes(s.SourceSurface));h.AppendData(MemoryMarshal.AsBytes(s.SourceSeen));h.AppendData(MemoryMarshal.AsBytes(s.SourceDomain));
        return Convert.ToHexStringLower(h.GetHashAndReset());
    }
    private static string Hash(Vertex[] v)=>Convert.ToHexStringLower(SHA256.HashData(MemoryMarshal.AsBytes(v.AsSpan())));
    private static void Validate(Action<string,bool,string> check,MeasuredSector s,Func<Vector2,long?> plane,Func<Vector2,Vector2,IEnumerable<NativeBeautyTriangle>> planes,Func<float,float,float> ground,string name,bool provenance)
    {
        var sourceHash=Fingerprint(s);var off=s.BuildMesh();var first=s.SourceFirst;var size=s.Size;
        var probes=Enumerable.Range(0,20000).Select(i=>{var r=new Random(i+19);return s.ToScene(first-new Vector2(.03f)+new Vector2(r.NextSingle()*(size.X+.06f),r.NextSingle()*(size.Y+.06f)));}).ToArray();
        var contacts=probes.Select(s.At).ToArray();
        s.AddBeauty(plane,planes,provenance);var prior=s.BuildMesh(true);var bm=s.Beauty!;var priorMesh=bm.Mesh;
        s.AddMargin(plane,planes);var m=bm.Margin!;var after=s.BuildMesh(true);var added=m.Mesh;
        check($"{name} margin only appends to immutable beauty, original OFF and source/contact hashes exact",
            Hash(s.BuildMesh(false))==Hash(off)&&Fingerprint(s)==sourceHash&&after.AsSpan(0,prior.Length).SequenceEqual(prior)
            && after.AsSpan(prior.Length).SequenceEqual(added)&&bm.Mesh.AsSpan(0,priorMesh.Length).SequenceEqual(priorMesh)&&probes.Select(s.At).SequenceEqual(contacts),
            $"{sourceHash}, {probes.Length} contacts, {added.Length/3} new faces, margin mesh {Hash(added)}");
        check($"{name} margin has real bounded support",m.DomainCells>0&&m.ExteriorCells>0&&m.FaceCount>0&&m.FaceCount<=BeautyMargin.FaceLimit,
            $"{m.DomainCells}/{m.EligibleDomainCells} UNKNOWN rim, {m.ExteriorCells} bridge, {m.EnclosedCells} enclosed untouched; {m.RejectedCells} refused");

        // Independent rectangle/triangle test: vertices in box, triangle contains a box corner, or a
        // segment crossing the box using slab clipping. No reuse of production SAT edge halfspans.
        var (w,h)=(m.Columns,m.Rows);var D=new bool[w*h];var blocked=new bool[w*h];var original=s.SourceDomain;var cols=s.SourceColumns;
        for(var i=0;i<original.Length;i++)D[(i/cols+BeautyMargin.Pad)*w+i%cols+BeautyMargin.Pad]=original[i];
        const float slack=.000002f;
        int Key(float p,float origin)=>(int)Math.Floor(((double)p-origin)/BeautyMargin.Cell);
        Vector2 P(int x,int y)=>m.Origin+new Vector2(x*BeautyMargin.Cell,y*BeautyMargin.Cell);
        var surface=s.SourceSurface;
        for(var i=0;i<surface.Length;i+=3)
        {
            var p=surface[i].Position;var q=surface[i+1].Position;var r=surface[i+2].Position;
            var a=new Vector2(p.X,p.Y);var b=new Vector2(q.X,q.Y);var c=new Vector2(r.X,r.Y);
            var lo=Vector2.Min(a,Vector2.Min(b,c))-new Vector2(slack);var hi=Vector2.Max(a,Vector2.Max(b,c))+new Vector2(slack);
            for(var y=Math.Max(0,Key(lo.Y,m.Origin.Y));y<=Math.Min(h-1,Key(hi.Y,m.Origin.Y));y++)
                for(var x=Math.Max(0,Key(lo.X,m.Origin.X));x<=Math.Min(w-1,Key(hi.X,m.Origin.X));x++)
                    if(!blocked[y*w+x]&&Intersects(a,b,c,P(x,y)-new Vector2(slack),P(x,y)+new Vector2(BeautyMargin.Cell+slack)))blocked[y*w+x]=true;
        }
        int[] dist=Enumerable.Repeat(-1,w*h).ToArray();var queue=new int[w*h];var head=0;var end=0;
        for(var y=0;y<h;y++)for(var x=0;x<w;x++)if((x==0||y==0||x==w-1||y==h-1)&&!D[y*w+x]&&!blocked[y*w+x]){dist[y*w+x]=0;queue[end++]=y*w+x;}
        void Expand(bool outside)
        {
            while(head<end)
            {
                var k=queue[head++];var (x,y)=(k%w,k/w);
                foreach(var (dx,dy) in ((int,int)[])[(1,0),(0,1),(-1,0),(0,-1)])
                {
                    var (u,v)=(x+dx,y+dy);if(u<0||v<0||u>=w||v>=h)continue;var n=v*w+u;
                    if(blocked[n]||dist[n]>=0||outside&&D[n])continue;dist[n]=outside?0:dist[k]+1;queue[end++]=n;
                }
            }
        }
        Expand(true);head=0;Expand(false);
        var (overlap,enclosed,forbidden,inside,bridge,tooDeep,ordinaryOverlap)= (0,0,0,0,0,0,0);
        for(var y=0;y<h;y++)for(var x=0;x<w;x++)
        {
            var k=y*w+x;if(D[k]&&!blocked[k]&&dist[k]<0)enclosed++;
            if(!m.Admitted(x,y))continue;
            if(blocked[k])overlap++;
            if(dist[k]<0||!D[k]&&dist[k]!=0)forbidden++;
            if(D[k]){inside++;if(dist[k]>BeautyMargin.Reach)tooDeep++;}else bridge++;
            var mid=P(x,y)+new Vector2(.0005f);
            var u=(int)Math.Floor((mid.X-bm.Origin.X)/BeautyTransition.Step);var v=(int)Math.Floor((mid.Y-bm.Origin.Y)/BeautyTransition.Step);
            if(bm.Admitted(u,v)||!bm.Blocked(u,v))ordinaryOverlap++;
        }
        // Independent shortest path on admitted cells only: no outside connector is an isolated island
        // or more than the allowed 20mm cardinal extension away from an admitted D cell.
        var bridgeDist=Enumerable.Repeat(-1,w*h).ToArray();head=0;end=0;
        for(var y=0;y<h;y++)for(var x=0;x<w;x++)
            if(D[y*w+x]&&m.Admitted(x,y)){bridgeDist[y*w+x]=0;queue[end++]=y*w+x;}
        while(head<end)
        {
            var k=queue[head++];var (x,y)=(k%w,k/w);
            foreach(var (dx,dy) in ((int,int)[])[(-1,0),(0,-1),(1,0),(0,1)])
            {
                var (u,v)=(x+dx,y+dy);if(u<0||v<0||u>=w||v>=h)continue;var n=v*w+u;
                if(bridgeDist[n]>=0||D[n]||!m.Admitted(u,v))continue;
                bridgeDist[n]=bridgeDist[k]+1;queue[end++]=n;
            }
        }
        var bridgeBad=0;var maxBridge=0;
        for(var y=0;y<h;y++)for(var x=0;x<w;x++)if(!D[y*w+x]&&m.Admitted(x,y))
        {
            var depth=bridgeDist[y*w+x];if(depth<0||depth>20)bridgeBad++;maxBridge=Math.Max(maxBridge,depth);
        }
        check($"{name} margin connector is actually connected and bounded by 20mm",bridgeBad==0&&maxBridge>0,$"max {maxBridge}mm, bad {bridgeBad}");
        check($"{name} margin independent source projection, connectivity, 50mm bound and no coarse berm overlap",
            overlap==0&&forbidden==0&&tooDeep==0&&ordinaryOverlap==0&&inside==m.DomainCells&&bridge==m.ExteriorCells&&enclosed>0,
            $"source overlaps {overlap}, forbidden {forbidden}, too deep {tooDeep}, coarse overlap {ordinaryOverlap}, enclosed {enclosed}");
        var normalError=0f;var grade=0f;var overshoot=0f;var levelError=0f;var joins=0;var joinError=0f;var covered=new HashSet<int>();var coarsePatches=bm.Patches.ToDictionary(p=>(p.X,p.Y));var duplicate=0;
        foreach(var p in m.Patches)
        {
            for(var j=0;j<p.Side;j++)for(var i=0;i<p.Side;i++)
                if(!m.Admitted(p.X+i,p.Y+j)||!covered.Add((p.Y+j)*w+p.X+i))duplicate++;
            var lo=P(p.X,p.Y);var hi=P(p.X+p.Side,p.Y+p.Side);var midpoint=(hi+lo)/2;
            var u=(int)Math.Floor((midpoint.X-bm.Origin.X)/BeautyTransition.Step);var v=(int)Math.Floor((midpoint.Y-bm.Origin.Y)/BeautyTransition.Step);
            var cellLo=bm.Origin+new Vector2(u*BeautyTransition.Step,v*BeautyTransition.Step);
            var cellHi=bm.Origin+new Vector2((u+1)*BeautyTransition.Step,(v+1)*BeautyTransition.Step);
            for(var i=p.FirstVertex;i<p.FirstVertex+p.Count;i+=3)
            {
                var n=Vector3.Normalize(Vector3.Cross(added[i+1].Position-added[i].Position,added[i+2].Position-added[i].Position));
                grade=Math.Max(grade,new Vector2(n.X,n.Z).Length()/n.Y);
                for(var j=0;j<3;j++)
                {
                    var a=added[i+j];var q=s.ToLocal(new(a.Position.X,-a.Position.Z));normalError=Math.Max(normalError,1-Vector3.Dot(a.Normal,n));
                    overshoot=Math.Max(overshoot,Math.Max(Math.Max(lo.X-q.X,q.X-hi.X),Math.Max(lo.Y-q.Y,q.Y-hi.Y)));
                    levelError=Math.Max(levelError,Math.Abs((a.Position.Y-ground(a.Position.X,-a.Position.Z))-bm.Rise));
                    void Join(bool onEdge,int x,int y,Func<BeautyTransition.CellPatch,(float A,float B)> ends)
                    {
                        if(!onEdge||!coarsePatches.TryGetValue((x,y),out var adjacent))return;
                        var (r0,r1)=ends(adjacent);joins++;
                        // Actual adjacent coarse patch has a constant-rise side. Both endpoints must match,
                        // not just the independently evaluated native height of the fine point.
                        joinError=Math.Max(joinError,Math.Max(Math.Abs(r0-bm.Rise),Math.Abs(r1-bm.Rise)));
                        joinError=Math.Max(joinError,Math.Abs(a.Position.Y-ground(a.Position.X,-a.Position.Z)-bm.Rise));
                    }
                    Join(Math.Abs(q.X-cellLo.X)<3e-6,u-1,v,p=>(p.R1,p.R2));
                    Join(Math.Abs(q.X-cellHi.X)<3e-6,u+1,v,p=>(p.R0,p.R3));
                    Join(Math.Abs(q.Y-cellLo.Y)<3e-6,u,v-1,p=>(p.R3,p.R2));
                    Join(Math.Abs(q.Y-cellHi.Y)<3e-6,u,v+1,p=>(p.R0,p.R1));
                }
            }
        }
        check($"{name} margin actual face normals, grade, cap and join height to native/berm",
            normalError<1e-5&&grade<=.6001f&&overshoot<2e-6&&levelError<2e-6&&joins>0&&joinError<2e-6&&duplicate==0&&covered.Count==m.DomainCells+m.ExteriorCells,
            $"grade {grade:F5}, normal {normalError:G4}, cell overshoot {overshoot*1000:F6}mm, height delta {levelError*1000:F6}mm, {joins} actual joining vertex incidences, worst {joinError*1000:F6}mm, duplicate {duplicate}");
    }

    private static bool Intersects(Vector2 a,Vector2 b,Vector2 c,Vector2 lo,Vector2 hi)
    {
        bool Inside(Vector2 p)=>p.X>=lo.X&&p.X<=hi.X&&p.Y>=lo.Y&&p.Y<=hi.Y;
        if(Inside(a)||Inside(b)||Inside(c))return true;
        bool Segment(Vector2 p,Vector2 q)
        {
            double t0=0,t1=1;
            bool Axis(double p,double d,double low,double high)
            {
                if(d==0)return p>=low&&p<=high;
                var x=(low-p)/d;var y=(high-p)/d;if(x>y)(x,y)=(y,x);
                t0=Math.Max(t0,x);t1=Math.Min(t1,y);return t0<=t1;
            }
            return Axis(p.X,(double)q.X-p.X,lo.X,hi.X)&&Axis(p.Y,(double)q.Y-p.Y,lo.Y,hi.Y);
        }
        if(Segment(a,b)||Segment(b,c)||Segment(c,a))return true;
        static double Side(Vector2 p,Vector2 q,Vector2 r)=>((double)q.X-p.X)*(r.Y-p.Y)-((double)q.Y-p.Y)*(r.X-p.X);
        var area=Side(a,b,c);if(area==0)return false;
        var sign=Math.Sign(area);
        bool InsideTriangle(Vector2 p)=>sign*Side(a,b,p)>=0&&sign*Side(b,c,p)>=0&&sign*Side(c,a,p)>=0;
        return InsideTriangle(lo)||InsideTriangle(hi)||InsideTriangle(new(lo.X,hi.Y))||InsideTriangle(new(hi.X,lo.Y));
    }
}
