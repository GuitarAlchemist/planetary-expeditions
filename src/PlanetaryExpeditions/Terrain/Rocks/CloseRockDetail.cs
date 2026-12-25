using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Close-only geometry for *illustrative* fixed Sol4 proxies, not measured stereo meshes.
/// Split each original triangle at shared edge midpoints. Only smooth, supported interior edges
/// receive shallow inward recesses. Major creases, original corners and buried footprint,
/// material colors and the original coarse mesh remain. No contact/collision changes.</summary>
internal static class CloseRockDetail
{
    public const string Variable="PLANETARY_CLOSE_ROCK_EDGES";
    public const int MaxExtraPerStone=1300;
    public const int MaxStoredTriangles=24000;
    public static bool Enabled => Environment.GetEnvironmentVariable(Variable)=="1"
        && Environment.GetEnvironmentVariable("PLANETARY_FOREGROUND_ROCKS")=="1"
        && Environment.GetEnvironmentVariable("PLANETARY_ROCK_PATCH")=="sol4"
        && Environment.GetEnvironmentVariable("PLANETARY_NATURAL_ROCK_FLANKS")=="1"
        && Environment.GetEnvironmentVariable("PLANETARY_NATURAL_COBBLE_FACETS")=="1"
        && Environment.GetEnvironmentVariable("PLANETARY_ROCK_LOOK")!="ids" && PebbleLod.FixedLevel==0
        && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLANETARY_ROCK_RAY_EXPORT"));

    public static void Add(List<Vertex> coarse,IEnumerable<ClusteredRocks.RockPieceRange> pieces,
        Func<float,float,float?> ground,(List<Vertex> Mesh,List<LodStone> Stones) finer)
    {
        foreach(var range in pieces)
        {
            var source=coarse.GetRange(range.FirstVertex,range.VertexCount);
            // Four child triangles replace each source triangle, so source vertex count equals extra triangle count.
            if(source.Count>MaxExtraPerStone) continue;
            if(!TryRefine(source,range.Id,ground,out var fine))continue;
            if((finer.Mesh.Count+fine.Count)/3>MaxStoredTriangles)break;
            var lo=source.Select(v=>v.Position).Aggregate(Vector3.Min);
            var hi=source.Select(v=>v.Position).Aggregate(Vector3.Max);
            var first=finer.Mesh.Count;
            finer.Mesh.AddRange(fine);
            var detail=new VertexRange(first,fine.Count);
            // This fixed proxy has one fine level; entries alias its same range.
            // The selector chooses it only for a large projected footprint, never as pebble LOD.
            finer.Stones.Add(new((lo+hi)*.5f,MathF.Max(hi.X-lo.X,hi.Z-lo.Z),
                new(range.FirstVertex,range.VertexCount),[detail,detail,detail],true));
        }
    }

    // V1 moved major crease edges by up to 19.7 mm and turned tiny facets by nearly 90 degrees.
    // In v2 the large face morphology is a contract, not only a bound on the rock's box.
    private const float MaxInsetMeters=.004f;
    private static readonly float SmoothThreshold=MathF.Cos(float.DegreesToRadians(20));
    private static readonly float NormalThreshold=MathF.Cos(float.DegreesToRadians(10));

    internal static bool TryRefine(List<Vertex> source,int id,Func<float,float,float?> ground,out List<Vertex> detail)
    {
        detail=[];
        if(source.Count==0 || source.Count%3!=0 || source.Count>MaxExtraPerStone)return false;
        var lo=source.Select(v=>v.Position).Aggregate(Vector3.Min);
        var hi=source.Select(v=>v.Position).Aggregate(Vector3.Max);
        var center=(lo+hi)*.5f;
        var incident=new Dictionary<(Vector3,Vector3),List<(Vector3 Normal,float Altitude)>>();
        for(var i=0;i<source.Count;i+=3)
        {
            var a=source[i].Position; var b=source[i+1].Position;var c=source[i+2].Position;
            var twiceArea=Vector3.Cross(b-a,c-a).Length();
            if(!float.IsFinite(twiceArea)||twiceArea<1e-9f||!Finite(source[i].Normal))return false;
            Record(a,b);Record(b,c);Record(c,a);
            void Record(Vector3 x,Vector3 y)
            {
                var key=Key(x,y);
                if(!incident.TryGetValue(key,out var entries))incident[key]=entries=[];
                entries.Add((source[i].Normal,twiceArea/Vector3.Distance(x,y)));
            }
        }

        // Even with local altitude limits, verify every actual child normal and shape.
        // If necessary back off uniformly instead of letting one edge become a spike.
        foreach(var strength in new[]{1f,.5f,.25f,.125f})
        {
            var candidate=new List<Vertex>(source.Count*4);
            var edges=new Dictionary<(Vector3,Vector3),Vector3>();
            bool valid=true;
            for(var i=0;i<source.Count;i+=3)
            {
                var a=source[i];var b=source[i+1];var c=source[i+2];
                var cross=Vector3.Cross(b.Position-a.Position,c.Position-a.Position);
                var minAngle=MinAngle(a.Position,b.Position,c.Position);
                var quality=Quality(a.Position,b.Position,c.Position);
                var ab=Mid(a.Position,b.Position);var bc=Mid(b.Position,c.Position);var ca=Mid(c.Position,a.Position);
                Add(a.Position,ab,ca);Add(ab,b.Position,bc);Add(ca,bc,c.Position);Add(ab,bc,ca);
                if(!valid)break;

                void Add(Vector3 x,Vector3 y,Vector3 z)
                {
                    var n=Vector3.Cross(y-x,z-x);
                    if(!Finite(n)||n.LengthSquared()<1e-18f||Vector3.Dot(n,cross)<=0)
                    {valid=false;return;}
                    n=Vector3.Normalize(n);
                    if(Vector3.Dot(n,a.Normal)<0)n=-n;
                    if(Vector3.Dot(n,a.Normal)<NormalThreshold || MinAngle(x,y,z)<minAngle*.8 ||
                        Quality(x,y,z)<quality*.85)
                    {valid=false;return;}
                    candidate.Add(new(x,n,a.Color));candidate.Add(new(y,n,a.Color));candidate.Add(new(z,n,a.Color));
                }
            }
            if(valid&&candidate.Count==source.Count*4 && edges.Any(kv=>kv.Value!=(kv.Key.Item1+kv.Key.Item2)*.5f))
            {detail=candidate;return true;}

            Vector3 Mid(Vector3 a,Vector3 b)
            {
                var key=Key(a,b);
                if(edges.TryGetValue(key,out var cached))return cached;
                var m=(key.Item1+key.Item2)*.5f;
                var neighbors=incident[key];
                // Preserve sharp silhouette, major face borders, open edges and contact.
                if(neighbors.Count==2 && Vector3.Dot(neighbors[0].Normal,neighbors[1].Normal)>=SmoothThreshold)
                {
                    var ga=ground(a.X,-a.Z);var gb=ground(b.X,-b.Z);var gm=ground(m.X,-m.Z);
                    if(ga is float ah&&gb is float bh&&gm is float mh&&float.IsFinite(ah)&&float.IsFinite(bh)&&float.IsFinite(mh)
                        && a.Y>ah+.001f&&b.Y>bh+.001f&&m.Y>mh+.002f)
                    {
                        var inward=-(neighbors[0].Normal+neighbors[1].Normal);
                        inward.Y=MathF.Min(0,inward.Y); // do not lift any ledge above its original parent.
                        if(inward.LengthSquared()>.00001f)
                        {
                            inward=Vector3.Normalize(inward);
                            if(Vector3.Dot(inward,center-m)>0)
                            {
                                var bound=MathF.Min(MaxInsetMeters,MathF.Min(.025f*Vector3.Distance(a,b),
                                    .04f*MathF.Min(neighbors[0].Altitude,neighbors[1].Altitude)));
                                var noise=(Hash(key.Item1,key.Item2,id)&1023)/1023f;
                                // Low mm-scale relief, coherent across each stratum; no per-vertex high spikes.
                                var band=.5f+.5f*MathF.Sin(22*m.Y+3.1f*m.X+2.3f*m.Z+id);
                                var point=m+strength*bound*(.45f+.55f*band)*(.55f+.45f*noise)*inward;
                                if(point.X>=lo.X && point.X<=hi.X && point.Z>=lo.Z && point.Z<=hi.Z &&
                                    point.Y>=lo.Y && point.Y<=m.Y&& ground(point.X,-point.Z) is float floor &&
                                    float.IsFinite(floor)&&point.Y>floor+.001f)
                                    m=point;
                            }
                        }
                    }
                }
                edges[key]=m;return m;
            }
        }
        return false;
    }

    private static (Vector3,Vector3) Key(Vector3 a,Vector3 b)=>Compare(a,b)<=0?(a,b):(b,a);

    private static double MinAngle(Vector3 a,Vector3 b,Vector3 c)
    {
        static double Angle(Vector3 x,Vector3 y)=>Math.Atan2(Vector3.Cross(x,y).Length(),Vector3.Dot(x,y));
        return Math.Min(Angle(b-a,c-a),Math.Min(Angle(a-b,c-b),Angle(a-c,b-c)));
    }
    private static double Quality(Vector3 a,Vector3 b,Vector3 c)=>
        2*Math.Sqrt(3)*Vector3.Cross(b-a,c-a).Length()/((b-a).LengthSquared()+(c-b).LengthSquared()+(a-c).LengthSquared());
    private static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    private static int Compare(Vector3 a,Vector3 b)=>a.X!=b.X?a.X.CompareTo(b.X):a.Y!=b.Y?a.Y.CompareTo(b.Y):a.Z.CompareTo(b.Z);
    private static uint Hash(Vector3 a,Vector3 b,int id)
    {
        uint h=unchecked((uint)id*16777619);
        foreach(var f in new[]{a.X,a.Y,a.Z,b.X,b.Y,b.Z})
            h=unchecked((h^(uint)BitConverter.SingleToInt32Bits(f))*16777619);
        return h;
    }
}
