using System.Numerics;
using PlanetaryExpeditions;

internal static class NaturalRockFlankCheck
{
    public static void Run(Action<string,bool,string> check, string? tile)
    {
        float? Slope(float e, float n) => .05f*e-.03f*n;
        Verify(Slope, "synthetic", check, "497E81A1B8360F2E4ECF71D759224E00B9CC9C248B142F62C47937CC3E79051B");
        if (tile is not null)
        {
            var pin = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(tile)));
            Verify(TerrainTile.Load(tile).GroundLevelStage().Ground ?? throw new InvalidDataException("native ground missing"),
                "native", check, pin == "9E0204827CEA7017C0D8BE1051B7B024687D7F2AADFA0F6D7E5933DDB7CCDEB2"
                ? "9F6E70D6840EC1D5CF00013F84D11BE849D1971A1D9EB11DC86A580097F6E65E" : null);
        }
    }

    private static void Verify(Func<float,float,float?> ground, string label, Action<string,bool,string> check, string? oldCommitHash)
    {
        (List<Vertex> Mesh,List<ClusteredRocks.RockPieceRange> Ids) Build(bool natural,bool facets=false)
        {
            List<Vertex> m = []; List<ClusteredRocks.RockPieceRange> ids = [];
            ClusteredRocks.AddTo(m, ground, sol4:true, pieceRanges:ids, naturalFlanks:natural,cobbleFacets:facets);
            return (m,ids);
        }
        var old = Build(false);
        if (oldCommitHash is not null)
        {
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(old.Mesh))));
            check(label+" old commit exact",hash == oldCommitHash,hash);
        } var newer = Build(true); var repeat = Build(true); var off = Build(false);
        check(label+" exact replay", newer.Mesh.SequenceEqual(repeat.Mesh) && newer.Ids.SequenceEqual(repeat.Ids),$"{newer.Mesh.Count/3} triangles");
        check(label+" OFF unchanged",old.Mesh.SequenceEqual(off.Mesh) && old.Ids.SequenceEqual(off.Ids),"same process exact");
        check(label+" fixed placements",old.Ids.Count==36 && newer.Ids.Select(r=>r.Id).SequenceEqual(old.Ids.Select(r=>r.Id)),"36 stable pieces");
        check(label+" gravel byte exact", old.Mesh.Skip(old.Ids[^1].FirstVertex+old.Ids[^1].VertexCount).SequenceEqual(newer.Mesh.Skip(newer.Ids[^1].FirstVertex+newer.Ids[^1].VertexCount)), "unlabelled suffix");
        var strict=0; var invalid=0; var supported=0; var finite=0;
        double prev=0, next=0, oldArea=0, newArea=0;
        foreach(var (a,b) in old.Ids.Zip(newer.Ids))
        {
            var before=old.Mesh.GetRange(a.FirstVertex,a.VertexCount);
            var after=newer.Mesh.GetRange(b.FirstVertex,b.VertexCount);
            var lo=before.Select(v=>v.Position).Aggregate(Vector3.Min);
            var hi=before.Select(v=>v.Position).Aggregate(Vector3.Max);
            var min=after.Select(v=>v.Position).Aggregate(Vector3.Min);
            var max=after.Select(v=>v.Position).Aggregate(Vector3.Max);
            if(lo.X==min.X && lo.Z==min.Z && hi.X==max.X && hi.Z==max.Z) strict++;
            if(after.Any(v=>!float.IsFinite(v.Position.X+v.Position.Y+v.Position.Z+v.Normal.X+v.Normal.Y+v.Normal.Z) || v.Normal.LengthSquared()<.99f))invalid++;
            if(after.Any(v=>v.Position.Y<ground(v.Position.X,-v.Position.Z)) && after.Any(v=>v.Position.Y>ground(v.Position.X,-v.Position.Z)))supported++;
            if(max.Y <= hi.Y+.04f && min.Y>=lo.Y-.00001f)finite++;
            var (steep0,area0)=Areas(before); var (steep1,area1)=Areas(after);
            prev+=steep0;next+=steep1;oldArea+=area0;newArea+=area1;
        }
        check(label+" exact horizontal bounds",strict==36,$"{strict}/36");
        check(label+" finite normals and geometry",invalid==0,$"{invalid} bad pieces");
        check(label+" all rendered rocks grounded",supported==36,$"{supported}/36");
        check(label+" bounded heights",finite==36,$"{finite}/36");
        check(label+" near-vertical exposed face area reduced",next<.6*prev,$"{prev:F6} -> {next:F6} m2; exposed totals {oldArea:F6} -> {newArea:F6}");
        var faceted = Build(true,true); var facetedReplay = Build(true,true);
        check(label+" faceted replay exact",faceted.Mesh.SequenceEqual(facetedReplay.Mesh),$"{faceted.Mesh.Count/3} triangles");
        check(label+" slabs unchanged by cobble facets",newer.Mesh.Take(newer.Ids[12].FirstVertex).SequenceEqual(faceted.Mesh.Take(faceted.Ids[12].FirstVertex)), "first twelve pieces");
        check(label+" gravel unchanged by cobble facets",newer.Mesh.Skip(newer.Ids[^1].FirstVertex+newer.Ids[^1].VertexCount).SequenceEqual(faceted.Mesh.Skip(faceted.Ids[^1].FirstVertex+faceted.Ids[^1].VertexCount)), "same suffix");
        var changed=0; var bounded=0; var good=0; double newSteep=0;
        foreach(var (a,b) in old.Ids.Zip(faceted.Ids))
        {
            var before=old.Mesh.GetRange(a.FirstVertex,a.VertexCount);
            var after=faceted.Mesh.GetRange(b.FirstVertex,b.VertexCount);
            if(a.Id>12 && !newer.Mesh.GetRange(newer.Ids[a.Id-1].FirstVertex,newer.Ids[a.Id-1].VertexCount).SequenceEqual(after)) changed++;
            var lo=before.Select(v=>v.Position).Aggregate(Vector3.Min);
            var hi=before.Select(v=>v.Position).Aggregate(Vector3.Max);
            var min=after.Select(v=>v.Position).Aggregate(Vector3.Min);
            var max=after.Select(v=>v.Position).Aggregate(Vector3.Max);
            if(lo.X==min.X && lo.Z==min.Z && hi.X==max.X && hi.Z==max.Z && max.Y<=hi.Y+.04f && min.Y>=lo.Y-.00001f) bounded++;
            if(after.All(v=>float.IsFinite(v.Position.X+v.Position.Y+v.Position.Z+v.Normal.X+v.Normal.Y+v.Normal.Z) && v.Normal.LengthSquared()>.99f)) good++;
            newSteep+=Areas(after).Steep;
        }
        check(label+" faceted all cobbles changed",changed==24,$"{changed}/24");
        check(label+" faceted exact footprint and bounded height",bounded==36,$"{bounded}/36");
        check(label+" faceted finite normals",good==36,$"{good}/36");
        check(label+" faceted less exposed wall than legacy",newSteep<.6*prev,$"{prev:F6} -> {newSteep:F6}");
        (double Steep,double Total) Areas(List<Vertex> m)
        {
            double steep=0,total=0;
            for(int i=0;i<m.Count;i+=3)
            {
                var p=new[]{m[i].Position,m[i+1].Position,m[i+2].Position};
                var h=p.Select(v=>v.Y-ground(v.X,-v.Z)!.Value).ToArray();
                // Clip triangle to the terrain-relative half-space (exact on a plane).
                List<Vector3> wet=[];
                for(int j=0;j<3;j++)
                {
                    int k=(j+1)%3;
                    if(h[j]>1e-6f) wet.Add(p[j]);
                    if((h[j]>1e-6f)!=(h[k]>1e-6f)) wet.Add(Vector3.Lerp(p[j],p[k],(1e-6f-h[j])/(h[k]-h[j])));
                }
                double area=0;
                for(int j=1;j+1<wet.Count;j++)area+=Vector3.Cross(wet[j]-wet[0],wet[j+1]-wet[0]).Length()/2;
                total+=area;
                if(Math.Abs(m[i].Normal.Y)<.26f)steep+=area;
            }
            return (steep,total);
        }
    }
}
