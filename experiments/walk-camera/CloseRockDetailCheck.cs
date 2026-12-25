using PlanetaryExpeditions;
using System.Numerics;
using PlanetaryExpeditions.SceneReload;

internal static class CloseRockDetailCheck
{
    public static void Run(Action<string,bool,string> check,string? tile)
    {
        Verify("synthetic slope",(x,z)=>.05f*x-.03f*z,check);
        if(tile is not null)
        {
            var terrain=TerrainTile.Load(tile);
            Verify("native",terrain.GroundLevelStage().Ground!,check);
            if(CloseRockDetail.Enabled && !PebbleLod.Enabled)
            {
                var marker=new LandingMarker(0,0);
                var stock=terrain.GroundLevelStage(allowCloseRockDetail:false).BuildMesh(marker);
                var enhanced=terrain.GroundLevelStage().BuildMesh(marker);
                check("native full terrain opt-in and measured-sector suppression",
                    stock.Lod is null && enhanced.Lod is { } lod && lod.Stones.Length>0 &&
                    lod.CoarseCount==stock.Vertices.Length && enhanced.Vertices.Take(lod.CoarseCount).SequenceEqual(stock.Vertices),
                    "complete native coarse vertices unchanged; measured stage has no close detail");
            }
        }
    }
    private static void Verify(string label,Func<float,float,float?> ground,Action<string,bool,string> check)
    {
        List<Vertex> coarse=[];List<ClusteredRocks.RockPieceRange> ids=[];
        ClusteredRocks.AddTo(coarse,ground,sol4:true,pieceRanges:ids,naturalFlanks:true,cobbleFacets:true);
        var old=coarse.ToArray();
        Console.WriteLine("SLAB SOURCE: "+string.Join(",",ids.Take(12).Select(r=>$"{r.Id}:{r.VertexCount/3}")));
        (List<Vertex> Mesh,List<LodStone> Stones) finer=([],[]);
        CloseRockDetail.Add(coarse,ids,ground,finer);
        check(label+" coarse (all proxy, gravel, other vertices) exact",coarse.SequenceEqual(old),$"{coarse.Count/3} triangles");
        (List<Vertex> Mesh,List<LodStone> Stones) repeat=([],[]);
        CloseRockDetail.Add(coarse,ids,ground,repeat);
        check(label+" fine repeated exact",finer.Mesh.SequenceEqual(repeat.Mesh)&&finer.Stones.Count==repeat.Stones.Count
            && finer.Stones.Zip(repeat.Stones).All(p=>p.First.Coarse==p.Second.Coarse&&p.First.Finer.SequenceEqual(p.Second.Finer)),
            $"{finer.Stones.Count} pieces");
        check(label+" stored cost",finer.Mesh.Count/3<=CloseRockDetail.MaxStoredTriangles && finer.Stones.Count>0,$"{finer.Mesh.Count/3} triangles");

        double maxDip=0,maxCreaseDip=0,maxAngle=0,minAngleRatio=1,minQualityRatio=1;int needles=0,raised=0;
        var topology=0;var bounds=0;var normals=0;var trueGeometry=0;var maxExtra=0;var slabCount=0;
        foreach(var stone in finer.Stones)
        {
            var source=coarse.GetRange(stone.Coarse.First,stone.Coarse.Count);
            var fine=finer.Mesh.GetRange(stone.Finer[0].First,stone.Finer[0].Count);
            var id=ids.Single(r=>r.FirstVertex==stone.Coarse.First).Id;
            if(id<=12)slabCount++;
            maxExtra=Math.Max(maxExtra,(fine.Count-source.Count)/3);
            var min=source.Select(x=>x.Position).Aggregate(Vector3.Min);
            var max=source.Select(x=>x.Position).Aggregate(Vector3.Max);
            var min2=fine.Select(x=>x.Position).Aggregate(Vector3.Min);
            var max2=fine.Select(x=>x.Position).Aggregate(Vector3.Max);
            var positions=fine.Select(x=>x.Position).ToHashSet();
            if(min==min2&&max==max2&&source.All(x=>positions.Contains(x.Position))) bounds++;
            bool good=true,dented=false;
            for(var i=0;i<source.Count;i+=3)
            {
                var a=source[i]; var b=source[i+1];var c=source[i+2];
                var simple=new[]{a.Position,b.Position,c.Position,(a.Position+b.Position)*.5f,(a.Position+c.Position)*.5f,(b.Position+c.Position)*.5f};
                var cross=Vector3.Cross(b.Position-a.Position,c.Position-a.Position);
                for(var j=4*i;j<4*i+12;j+=3)
                {
                    var x=fine[j];var y=fine[j+1];var z=fine[j+2];
                    var n=Vector3.Cross(y.Position-x.Position,z.Position-x.Position);
                    good &= n.LengthSquared()>1e-18f && Vector3.Dot(cross,n)>0 &&
                        x.Normal.LengthSquared()>.999f&&x.Normal.LengthSquared()<1.001f &&
                        MathF.Abs(Vector3.Dot(Vector3.Normalize(n),x.Normal))>.999f &&
                        x.Normal==y.Normal&&x.Normal==z.Normal&&x.Color==a.Color&&y.Color==a.Color&&z.Color==a.Color;
                    dented |= !simple.Contains(x.Position)||!simple.Contains(y.Position)||!simple.Contains(z.Position);
                }
            }
            if(good)normals++;
            if(dented)trueGeometry++;
                        var edgeNormals=new Dictionary<(Vector3,Vector3),List<Vector3>>();
            for(var i=0;i<source.Count;i+=3)for(var j=0;j<3;j++)
            {
                var key=Key(source[i+j].Position,source[i+(j+1)%3].Position);
                if(!edgeNormals.TryGetValue(key,out var list))edgeNormals[key]=list=[];
                list.Add(source[i].Normal);
            }
            for(var i=0;i<source.Count;i+=3)
            {
                var a=source[i].Position;var b=source[i+1].Position;var c=source[i+2].Position;
                var ab=fine[4*i+1].Position;var ca=fine[4*i+2].Position;var bc=fine[4*i+5].Position;
                foreach(var (x,y,m) in new[]{(a,b,ab),(b,c,bc),(c,a,ca)})
                {
                    var midpoint=(x+y)*.5f;var dip=1000*Vector3.Distance(midpoint,m);
                    maxDip=Math.Max(maxDip,dip);if(m.Y>midpoint.Y+.000001f)raised++;
                    var incident=edgeNormals[Key(x,y)];
                    if(incident.Count!=2||Vector3.Dot(incident[0],incident[1])<MathF.Cos(float.DegreesToRadians(20)))
                        maxCreaseDip=Math.Max(maxCreaseDip,dip);
                }
                for(var j=4*i;j<4*i+12;j+=3)
                {
                    var x=fine[j].Position;var y=fine[j+1].Position;var z=fine[j+2].Position;
                    var deg=Math.Acos(Math.Clamp(Vector3.Dot(fine[j].Normal,source[i].Normal),-1,1))*180/Math.PI;
                    maxAngle=Math.Max(maxAngle,deg);
                    var angleRatio=MinAngle(x,y,z)/MinAngle(a,b,c);
                    var qualityRatio=Quality(x,y,z)/Quality(a,b,c);
                    minAngleRatio=Math.Min(minAngleRatio,angleRatio);minQualityRatio=Math.Min(minQualityRatio,qualityRatio);
                    if(angleRatio<.8||qualityRatio<.85)needles++;
                }
            }
            var original=Edges(source);var refined=Edges(fine);
            var oldBoundary=original.Where(kv=>kv.Value==1).Select(kv=>kv.Key).ToArray();
            var wanted=new HashSet<(Vector3,Vector3)>();
            foreach(var edge in oldBoundary)
            {
                var midpoint=(edge.Item1+edge.Item2)*.5f;
                wanted.Add(Key(edge.Item1,midpoint));wanted.Add(Key(midpoint,edge.Item2));
            }
            // Buried open boundary stays exact; every other edge is shared, no cracks/T-junctions.
            if(refined.All(kv=>kv.Value is 1 or 2)&&refined.Where(kv=>kv.Value==1).Select(kv=>kv.Key).ToHashSet().SetEquals(wanted))
                topology++;
        }
        if(CloseRockDetail.Enabled)
        {
            List<Vertex> live=[];(List<Vertex> Mesh,List<LodStone> Stones) store=([],[]);
            ForegroundRocks.AddTo(live,ground,store);
            check(label+" actual foreground opt-in wiring",live.SequenceEqual(old)&&store.Mesh.SequenceEqual(finer.Mesh)&&store.Stones.Count==finer.Stones.Count,"no coarse changes, same detail store");
        }
        Console.WriteLine($"SHAPE METRICS {label}: max midpoint displacement={maxDip:F3}mm, crease={maxCreaseDip:F3}mm, normal turn={maxAngle:F2}°, min angle ratio={minAngleRatio:F4}, min quality ratio={minQualityRatio:F4}, needle regressions={needles}, raised={raised}");
        check(label+" shallow relief below 4mm",maxDip<=4.001,$"{maxDip:F3}mm");
        check(label+" protected major creases exactly pinned",maxCreaseDip==0,$"{maxCreaseDip:F3}mm");
        check(label+" no needle or normal-turn regressions",needles==0&&maxAngle<=10.01,$"min angle ratio {minAngleRatio:F4}, min quality ratio {minQualityRatio:F4}, max turn {maxAngle:F2}deg, needles {needles}");
        check(label+" no new raised ledges",raised==0,$"{raised} elevated midpoints");
        var count=finer.Stones.Count;
        check(label+" stable footprint extrema and original vertices",bounds==count,$"{bounds}/{count}");
        check(label+" finite unfolded geometric normals and same parent colors",normals==count,$"{normals}/{count}");
        check(label+" actual dents (not only extra flat triangles)",trueGeometry==count,$"{trueGeometry}/{count}; {slabCount} fractured slabs");
        check(label+" same open buried boundary, watertight internal edges",topology==count,$"{topology}/{count}");
        check(label+" bounded per-rock extra triangles",maxExtra<=CloseRockDetail.MaxExtraPerStone,$"max {maxExtra}");
        check(label+" slab coverage",slabCount>0,$"{slabCount}/12");
        var stage=StageMesh.WithFiner(coarse,finer.Mesh,finer.Stones);
        var lod=PebbleLod.For(stage)!;
        var firstStone=finer.Stones[0];
        check(label+" refuses unknown support",!CloseRockDetail.TryRefine(coarse.GetRange(firstStone.Coarse.First,firstStone.Coarse.Count),1,static (_,_)=>null,out var absent)&&absent.Count==0,"no invented surface");
        var first=firstStone.Place;
        lod.Update(first+new Vector3(0,0,100),100000f);
        check(label+" coarse even for magnified far view",lod.Chosen.All(v=>v==0)&&lod.Draws.SequenceEqual([new VertexRange(0,coarse.Count)]),"single original range");
        lod.Update(first+new Vector3(0,0,20),10000f);
        check(label+" projected large local telescope selects fine",lod.Chosen.Any(v=>v>0),$"{lod.Chosen.Count(x=>x>0)} selected");
        var target=first;
        var eye=target+new Vector3(0,1,20);
        var vp=Matrix4x4.CreateLookAt(eye,target,Vector3.UnitY)*Matrix4x4.CreatePerspectiveFieldOfView(.03f,16f/9,.1f,100f);
        lod.Update(vp,1080);
        check(label+" telescope centered on chosen slab",lod.Chosen[0]>0,"target receives budget");
        var away=Matrix4x4.CreateLookAt(eye,eye+(eye-target),Vector3.UnitY)*Matrix4x4.CreatePerspectiveFieldOfView(.03f,16f/9,.1f,100f);
        lod.Update(away,1080);
        check(label+" opposite telescope omits the target",lod.Chosen[0]==0,"no behind-camera detail");
        lod.Update(vp,1080);
        var extra=stage.Lod!.Stones.Select((stone,i)=>PebbleLod.Extra(stone,lod.Chosen[i])).Sum();
        check(label+" telescope per-frame triangle and draw budget",extra<=PebbleLod.TriangleBudget && lod.Draws.Count<=PebbleLod.MostDraws,$"{extra} extra triangles; {lod.Draws.Count} draws");
        lod.Update(first+new Vector3(0,0,100),100000f);
        check(label+" far returns original range",lod.Chosen.All(x=>x==0)&&lod.Draws.SequenceEqual([new VertexRange(0,coarse.Count)]),"no residual fine mesh");
    }
    static double MinAngle(Vector3 a,Vector3 b,Vector3 c)
    {
        static double Angle(Vector3 x,Vector3 y)=>Math.Atan2(Vector3.Cross(x,y).Length(),Vector3.Dot(x,y));
        return Math.Min(Angle(b-a,c-a),Math.Min(Angle(a-b,c-b),Angle(a-c,b-c)));
    }
    static double Quality(Vector3 a,Vector3 b,Vector3 c)=>
        2*Math.Sqrt(3)*Vector3.Cross(b-a,c-a).Length()/((b-a).LengthSquared()+(c-b).LengthSquared()+(a-c).LengthSquared());
    static Dictionary<(Vector3,Vector3),int> Edges(List<Vertex> mesh)
    {
        Dictionary<(Vector3,Vector3),int> output=[];
        for(var i=0;i<mesh.Count;i+=3)for(var j=0;j<3;j++)
        {
            var k=Key(mesh[i+j].Position,mesh[i+(j+1)%3].Position);
            output[k]=output.GetValueOrDefault(k)+1;
        }
        return output;
    }
    static (Vector3,Vector3) Key(Vector3 a,Vector3 b)
    {
        var k=a.X.CompareTo(b.X);if(k==0)k=a.Y.CompareTo(b.Y);if(k==0)k=a.Z.CompareTo(b.Z);
        return k<=0?(a,b):(b,a);
    }
}
