using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using PlanetaryExpeditions;
using PlanetaryExpeditions.SceneReload;

internal static class BeautyCheck
{
    public static void Run(Action<string,bool,string> check,string? folder,string? points,string? tilePath)
    {
        const int side=60;
        const float cell=.001f;
        var (surface,seen,domain)=(new List<Vertex>(),new List<bool>(),Enumerable.Repeat(true,side*side).ToArray());
        static float Base(float x,float y)=>.12f*MathF.Abs(x-y);
        static bool Hole(int x,int y)=>x is >=20 and <30 && y is >=20 and <30;
        for(var r=0;r<side;r++)for(var c=0;c<side;c++)
        {
            if(Hole(c,r))continue;
            static Vertex Corner(int x,int y)=>new(new(x*cell,y*cell,Base(x*cell,y*cell)+.001f*(side-y)),Vector3.UnitZ,Vector3.One);
            surface.AddRange([Corner(c,r+1),Corner(c+1,r+1),Corner(c+1,r),Corner(c,r+1),Corner(c+1,r),Corner(c,r)]);
            seen.AddRange([true,true]);
        }
        // An inferred overhang across the edge has no permission to be painted over either.
        surface.AddRange([new(new(-.024f,.025f,.04f),Vector3.UnitZ,Vector3.One),new(new(.001f,.025f,.04f),Vector3.UnitZ,Vector3.One),new(new(.001f,.033f,.04f),Vector3.UnitZ,Vector3.One)]);seen.Add(false);
        var sector=new MeasuredSector([..surface],[..seen],domain,new bool[side*side],side,side,Vector2.Zero,new(new(.03f,.03f),new(0,1)),(x,y)=>Base(x,y));
        var inside=Enumerable.Range(0,side*side).Select(i=>sector.ToScene(new((i%side+.5f)*cell,(i/side+.5f)*cell))).ToArray();
        var outside=new[]{new Vector2(-.15f,.03f),new(.015f,-.15f),new(.1f,.1f),new(.025f,.025f)};
        var probes=inside.Concat(outside).ToArray();
        var beforeContact=probes.Select(sector.At).ToArray();var walk=sector.Blocks(new(.015f,.025f),new(.025f,.025f));
        var before=sector.BuildMesh();var sourceHash=Fingerprint(sector);
        static IEnumerable<NativeBeautyTriangle> Planes(Vector2 _,Vector2 __) => [new(new(-1,-1),new(1,-1),new(1,1)),new(new(-1,-1),new(1,1),new(-1,1))];
        sector.AddBeauty(p=>p.X>=p.Y?0:1,Planes,true);
        var bm=sector.Beauty!;
        Check(check,sector,before,sourceHash,Base,"synthetic");
        check("beauty changes neither interior/exterior contacts nor swept UNKNOWN refusal",probes.Select(sector.At).SequenceEqual(beforeContact)&&walk==ContactBlock.Unknown&&sector.Blocks(new(.015f,.025f),new(.025f,.025f))==walk,$"{probes.Length} probes, unknown hole still refused");
        var unknown = new Vector2(.025f,.025f);
        // An intentionally forbidden face projected into the unknown interior triggers the same independent cell oracle.
        check("beauty projected-overlap mutant is forbidden",OverlapsCell(new(-.024f,.025f),new(.001f,.025f),new(.001f,.033f),new(-.02f,.02f),.01f)&&sector.At(unknown).Kind==ContactKind.Unknown,"inferred overhang + internal hole cannot be filled");
        // Synthetic CI witness: both source colours and UNKNOWN plate bypass invented local soil.
        var materialSynthetic = new MeasuredSector([..surface],[..seen],domain,new bool[side*side],side,side,Vector2.Zero,new(new(.03f,.03f),new(0,1)),(x,y)=>Base(x,y));
        materialSynthetic.AddBeauty(p=>p.X>=p.Y?0:1,Planes,false);
        var materialMesh = materialSynthetic.BuildMesh(true);
        var materialExterior = materialSynthetic.Beauty!.Mesh;
        Vertex[] syntheticOrdinary = [new(new(-1,0,-1),Vector3.UnitY,PebbleLayout.GroundColor),new(new(-2,0,-1),Vector3.UnitY,PebbleLayout.GroundColor),new(new(-1,0,-2),Vector3.UnitY,PebbleLayout.GroundColor)];
        var mixed = materialSynthetic.AddTo(syntheticOrdinary,3,materialMesh,[],paintExterior:true);
        var split = 3 + materialExterior.Length;
        check("synthetic hypothetical material faces join only the ordinary painted prefix",
            mixed.Painted == split
            && mixed.Vertices.AsSpan(0,3).SequenceEqual(syntheticOrdinary)
            && mixed.Vertices.AsSpan(3,materialExterior.Length).SequenceEqual(materialExterior)
            && materialExterior.All(v=>v.Color==PebbleLayout.GroundColor)
            && mixed.Vertices.AsSpan()[split..].SequenceEqual(materialMesh.AsSpan(0,materialMesh.Length-materialExterior.Length)),
            $"{materialExterior.Length/3} exterior and {(materialMesh.Length-materialExterior.Length)/3} protected faces");
        var purple = sector.BuildMesh(true);
        var provenanceMesh = sector.AddTo(syntheticOrdinary,3,purple,[]);
        var offStage = materialSynthetic.AddTo(syntheticOrdinary,3,materialSynthetic.BuildMesh(false),[]);
        check("synthetic provenance and OFF keep the original unpainted suffix",
            provenanceMesh.Painted==3 && provenanceMesh.Vertices.AsSpan()[3..].SequenceEqual(purple)
            && offStage.Painted==3 && offStage.Vertices.AsSpan()[3..].SequenceEqual(before)
            && materialExterior.Select(v=>(v.Position,v.Normal)).SequenceEqual(bm.Mesh.Select(v=>(v.Position,v.Normal))),
            "same positions and normals, only material RGB and pass differ");
        bool Refused(Action draw) { try { draw(); return false; } catch(InvalidDataException) { return true; } }
        check("synthetic wrong suffix and provenance paint requests fail closed",
            Refused(()=>materialSynthetic.AddTo(syntheticOrdinary,3,materialSynthetic.BuildMesh(false),[],paintExterior:true))
            && Refused(()=>sector.AddTo(syntheticOrdinary,3,purple,[],paintExterior:true)),
            "never let the wrong suffix enter local soil");
        if(folder is null||points is null||tilePath is null)return;
        var tile=TerrainTile.Load(tilePath);var stage=tile.GroundLevelStage();
        var (_,real)=Sol3Coupon.Load(folder,points).PlaceIn(stage,tile.GroundVertices,tile.DrawnHeight,CouponPaint.Provenance);
        var realBefore=real.BuildMesh();var realHash=Fingerprint(real);
        var first=real.SourceFirst;var size=real.Size;
        var realProbes=Enumerable.Range(0,20000).Select(i=>{var r=new Random(i+19);return real.ToScene(first+new Vector2(r.NextSingle()*size.X,r.NextSingle()*size.Y));}).ToArray();
        var realContacts=realProbes.Select(real.At).ToArray();
        real.AddBeauty(tile.DrawnPlane,tile.DrawnTriangles,true);
        Check(check,real,realBefore,realHash,(x,y)=>tile.DrawnHeight(x,y)!.Value,"real");
        check("real contact and UNKNOWN provenance unchanged in beauty",realProbes.Select(real.At).SequenceEqual(realContacts),$"{realProbes.Length} fixed probes");
        // Exercise the real PlaceIn -> StageMesh path with one ordinary triangle; the renderer uses Painted
        // as the exact split into local-soil and untouched passes.
        var groundColor = PebbleLayout.GroundColor;
        Vertex[] ordinary = [new(new(-100,0,-100),Vector3.UnitY,groundColor),new(new(-99,0,-100),Vector3.UnitY,groundColor),new(new(-100,0,-99),Vector3.UnitY,groundColor)];
        var fixture = stage with { BuildMesh = _ => ordinary };
        var labelWriter = Geometry.LabelWriter;
        Geometry.LabelWriter = (_,_,_) => { }; // app uses real text; CPU test has no font renderer
        try
        {
            var (materialStage, materialSector) = Sol3Coupon.Load(folder,points).PlaceIn(fixture,ordinary.Length,tile.DrawnHeight,CouponPaint.Material,tile.DrawnPlane,tile.DrawnTriangles);
            var material = materialStage.BuildMesh(new LandingMarker(0,0));
            var exterior = materialSector.Beauty!.Mesh;
            var complete = materialSector.BuildMesh(true);
            var expectedPainted = ordinary.Length + exterior.Length;
            check("real material exterior alone joins the ordinary local-soil pass",
                material.Painted == expectedPainted
                && material.Vertices.AsSpan(0,ordinary.Length).SequenceEqual(ordinary)
                && material.Vertices.AsSpan(ordinary.Length,exterior.Length).SequenceEqual(exterior)
                && exterior.All(v => v.Color == groundColor),
                $"painted {material.Painted}, expected {expectedPainted}; exterior colour {exterior[0].Color}, base {groundColor}");
            check("real material source, inferred closures and UNKNOWN plate stay outside local-soil",
                material.Vertices.AsSpan(expectedPainted,complete.Length-exterior.Length).SequenceEqual(complete.AsSpan(0,complete.Length-exterior.Length)),
                $"{(complete.Length-exterior.Length)/3} protected triangles");
            var (diagnosticStage, diagnosticSector) = Sol3Coupon.Load(folder,points).PlaceIn(fixture,ordinary.Length,tile.DrawnHeight,CouponPaint.Provenance,tile.DrawnPlane,tile.DrawnTriangles);
            var diagnostic = diagnosticStage.BuildMesh(new LandingMarker(0,0));
            var diagnosticComplete = diagnosticSector.BuildMesh(true);
            var diagnosticExterior = diagnosticSector.Beauty!.Mesh;
            check("real diagnostic purple exterior remains outside local-soil, with same positions and normals",
                diagnostic.Painted == ordinary.Length
                && diagnostic.Vertices.AsSpan(ordinary.Length,diagnosticComplete.Length).SequenceEqual(diagnosticComplete)
                && diagnosticExterior.All(v => v.Color == new Vector3(.35f,.18f,.66f))
                && diagnosticExterior.Select(v=>(v.Position,v.Normal)).SequenceEqual(exterior.Select(v=>(v.Position,v.Normal))),
                $"protected {diagnosticExterior.Length/3} violet faces");
        }
        finally
        {
            Geometry.LabelWriter = labelWriter;
        }
    }

    private static string Fingerprint(MeasuredSector sector)
    {
        using var h=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        h.AppendData(MemoryMarshal.AsBytes(sector.SourceSurface));h.AppendData(MemoryMarshal.AsBytes(sector.SourceSeen));h.AppendData(MemoryMarshal.AsBytes(sector.SourceDomain));
        return Convert.ToHexStringLower(h.GetHashAndReset());
    }
    private static string Hash(Vertex[] vertices)=>Convert.ToHexStringLower(SHA256.HashData(MemoryMarshal.AsBytes(vertices.AsSpan())));

    private static void Check(Action<string,bool,string> check,MeasuredSector sector,Vertex[] before,string fingerprint,Func<float,float,float> ground,string name)
    {
        var bm=sector.Beauty!;var mesh=bm.Mesh;var visual=sector.BuildMesh(true);
        var off=sector.BuildMesh();var removedSkirts=(before.Length+mesh.Length-visual.Length)/6;
        var cols=sector.SourceColumns;var priorDomain=sector.SourceDomain;var plate=0;
        for(var r=0;r<priorDomain.Length/cols;r+=4)for(var c=0;c<cols;c+=4)if(priorDomain[r*cols+c])plate++;
        var originalSkirts=(before.Length-sector.SourceSurface.Length-plate*6)/6;
        check($"{name} beauty has exterior support",mesh.Length>0&&bm.BorderSamples>0&&bm.FaceCount<=100000,$"rise {bm.Rise:F3}m, {bm.BorderSamples} observed edge vertices, {bm.AdmittedCells} cells, {bm.FaceCount} faces, {removedSkirts}/{originalSkirts} skirt quads omitted, rejected {bm.RejectedCells}");
        check($"{name} source geometry and provenance hash unchanged and OFF exact",Fingerprint(sector)==fingerprint&&Hash(off)==Hash(before)&&visual.AsSpan(0,sector.SourceSurface.Length).SequenceEqual(before.AsSpan(0,sector.SourceSurface.Length)),fingerprint);
        check($"{name} beauty deterministic toggle",Hash(sector.BuildMesh(true))==Hash(visual)&&Hash(sector.BuildMesh(false))==Hash(before),Hash(visual));
        var (outside,normalError,under,grade,maxOuter)=(0f,0f,0f,0f,0f);var exposedPositive=0;var outerPositive=0;var outerVertices=0;
        foreach(var patch in bm.Patches)
        {
            var lo=bm.Origin+new Vector2(patch.X*BeautyTransition.Step,patch.Y*BeautyTransition.Step);var hi=lo+new Vector2(BeautyTransition.Step);
            for(var i=patch.FirstVertex;i<patch.FirstVertex+patch.Count;i+=3)
            {
                var a=mesh[i].Position;var b=mesh[i+1].Position;var c=mesh[i+2].Position;
                var n=Vector3.Normalize(Vector3.Cross(b-a,c-a));normalError=Math.Max(normalError,1-Vector3.Dot(n,mesh[i].Normal));
                grade=Math.Max(grade,new Vector2(n.X,n.Z).Length()/Math.Abs(n.Y));
                foreach(var v in (Vector3[])[a,b,c])
                {
                    var p=sector.ToLocal(new(v.X,-v.Z));outside=Math.Max(outside,Math.Max(Math.Max(lo.X-p.X,p.X-hi.X),Math.Max(lo.Y-p.Y,p.Y-hi.Y)));
                    under=Math.Max(under,ground(v.X,-v.Z)-v.Y);
                    // Nodes with zero rise define an outer seam vertex; verify actual height there.
                    foreach(var (q,h) in ((Vector2,float)[])[(lo,patch.R0),(new(hi.X,lo.Y),patch.R1),(hi,patch.R2),(new(lo.X,hi.Y),patch.R3)])
                    if(h<=1e-7f&&Vector2.Distance(p,q)<3e-6f){outerVertices++;maxOuter=Math.Max(maxOuter,Math.Abs(v.Y-ground(v.X,-v.Z)));}
                }
            }
            // Diagnostic only: an exposed positive-rise edge toward an omitted cell can be an exterior
            // rejection or an intentional border against the source; no claim of watertight beauty.
            foreach(var (x,y,r0,r1) in ((int,int,float,float)[])[(patch.X-1,patch.Y,patch.R0,patch.R3),(patch.X+1,patch.Y,patch.R1,patch.R2),(patch.X,patch.Y-1,patch.R0,patch.R1),(patch.X,patch.Y+1,patch.R3,patch.R2)])
            if(!bm.Admitted(x,y)&&Math.Max(r0,r1)>1e-7f){exposedPositive++;if(!bm.Blocked(x,y))outerPositive++;}
        }
        check($"{name} exterior mesh stays in its admitted cells, geometric normals and grade",outside<2e-6f&&normalError<1e-5f&&grade<=.6001f&&under<2e-6f,$"cell overshoot {outside*1000:F6}mm, normal {normalError:G4}, grade {grade:F5}, under {under*1000:F4}mm");
        check($"{name} zero-rise outer vertices match native terrain",outerVertices>100&&maxOuter<2e-6f,$"{outerVertices} vertices, worst {maxOuter*1000:F6}mm, positive exposed edges {exposedPositive}, not against source {outerPositive}");
        // Cardinal cross-seam profile: use shared nodes along the middle of the near side.
        // This records the geometry's residual grades, not blended endpoint normals.
        var mid=(int)Math.Round((sector.ToLocal(sector.Middle).X-bm.Origin.X)/BeautyTransition.Step);
        var near=bm.Patches.Where(p=>p.X==mid&&bm.Origin.Y+p.Y*BeautyTransition.Step<sector.SourceFirst.Y).OrderBy(p=>p.Y).ToArray();
        var radial=near.Length==0?float.NaN:near.Max(p=>Math.Abs(p.R3-p.R0)/BeautyTransition.Step);
        check($"{name} near-side residual profile within radial fade envelope",near.Length>10&&radial<=1.5f*bm.Rise/BeautyTransition.Width*1.01f,$"{near.Length} nodes, residual grade {radial:F6}, cubic bound {1.5f*bm.Rise/BeautyTransition.Width:F6}");
        var overlap=AuditSource(sector,bm);
        check($"{name} no projected face support or domain overlaps an admitted beauty cell",overlap==0,$"{overlap} overlaps");
    }

    private static int AuditSource(MeasuredSector sector,BeautyTransition bm)
    {
        // Independently test each original triangle against the regular grid. An admitted cell in its bbox
        // must have zero exact polygon intersection; all projected faces, observed or inferred, are included.
        int Key(float p,float origin)=>(int)Math.Floor(((double)p-origin)/BeautyTransition.Step);
        var source=sector.SourceSurface;var overlaps=0;
        for(var i=0;i<source.Length;i+=3)
        {
            var a=source[i].Position;var b=source[i+1].Position;var c=source[i+2].Position;
            var lo=Vector3.Min(a,Vector3.Min(b,c));var hi=Vector3.Max(a,Vector3.Max(b,c));
            for(var y=Key(lo.Y,bm.Origin.Y);y<=Key(hi.Y,bm.Origin.Y);y++)for(var x=Key(lo.X,bm.Origin.X);x<=Key(hi.X,bm.Origin.X);x++)
            if(bm.Admitted(x,y)&&OverlapsCell(new(a.X,a.Y),new(b.X,b.Y),new(c.X,c.Y),bm.Origin+new Vector2(x*BeautyTransition.Step,y*BeautyTransition.Step),BeautyTransition.Step))overlaps++;
        }
        var domain=sector.SourceDomain;var first=sector.SourceFirst;var cols=sector.SourceColumns;
        for(var i=0;i<domain.Length;i++)if(domain[i])
        {
            var a=first+new Vector2(i%cols*.001f,i/cols*.001f);var b=a+new Vector2(.001f);
            for(var y=Key(a.Y,bm.Origin.Y);y<=Key(b.Y,bm.Origin.Y);y++)for(var x=Key(a.X,bm.Origin.X);x<=Key(b.X,bm.Origin.X);x++)if(bm.Admitted(x,y))
            {
                var cell=bm.Origin+new Vector2(x*BeautyTransition.Step,y*BeautyTransition.Step);var hi=cell+new Vector2(BeautyTransition.Step);
                if(Math.Min(b.X,hi.X)-Math.Max(a.X,cell.X)>2e-6&&Math.Min(b.Y,hi.Y)-Math.Max(a.Y,cell.Y)>2e-6)overlaps++;
            }
        }
        return overlaps;
    }

    private static bool OverlapsCell(Vector2 a,Vector2 b,Vector2 c,Vector2 lo,float step)
    {
        var p=new List<(double X,double Y)>{(a.X,a.Y),(b.X,b.Y),(c.X,c.Y)};
        foreach(var d in (Func<(double X,double Y),double>[])[v=>v.X-lo.X,v=>lo.X+step-v.X,v=>v.Y-lo.Y,v=>lo.Y+step-v.Y])
        {
            if(p.Count==0)return false;var old=p;p=[];var u=old[^1];var du=d(u);
            foreach(var v in old){var dv=d(v);if((du>=0)!=(dv>=0)){var t=du/(du-dv);p.Add((u.X+t*(v.X-u.X),u.Y+t*(v.Y-u.Y)));}if(dv>=0)p.Add(v);(u,du)=(v,dv);}
        }
        return Math.Abs(p.Select((v,i)=>v.X*p[(i+1)%p.Count].Y-p[(i+1)%p.Count].X*v.Y).Sum())/2>1e-12;
    }
}
