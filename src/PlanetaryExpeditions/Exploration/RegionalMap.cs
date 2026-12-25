using System.Numerics;
namespace PlanetaryExpeditions;

/// <summary>North-up map of the real route; optional coarse native CTX visual sample bins.
/// The map never supplies terrain/collision and unknown bins remain unknown.</summary>
internal sealed class RegionalMap
{
    public const int Columns=26, Rows=16;
    public Vector2[] Route {get;}
    public float[] Topography {get;}
    private readonly double[] cumulative;
    private RegionalMap(Vector2[] route,float[] topography,double[] distances)
    {
        Route=route;Topography=topography;cumulative=distances;
    }
    public static RegionalMap Create(IReadOnlyList<Vector2> route,Vertex[] context,IReadOnlyList<double>? sampleDistances=null)
    {
        if(route.Count is <2 or >512 || route.Any(p=>!float.IsFinite(p.X)||!float.IsFinite(p.Y)))throw new InvalidDataException("Invalid map route");
        float minX=route.Min(p=>p.X),maxX=route.Max(p=>p.X),minY=route.Min(p=>p.Y),maxY=route.Max(p=>p.Y);
        var center=new Vector2((minX+maxX)/2,(minY+maxY)/2);
        // Map content aspect 199:102, one map scale on both axes, with margin.
        float width=Math.Max(1,Math.Max(maxX-minX,(maxY-minY)*199f/102f))*1.18f,height=width*102f/199f;
        Vector2 Project(Vector2 p)=>new(.5f+(p.X-center.X)/width,.5f-(p.Y-center.Y)/height);
        var sum=new double[Columns*Rows];var counts=new int[Columns*Rows];
        foreach(var v in context)
        {
            if(!float.IsFinite(v.Position.Y))continue;
            var q=Project(new(v.Position.X,-v.Position.Z));
            if(q.X<0||q.X>=1||q.Y<0||q.Y>=1)continue;
            int i=(int)(q.Y*Rows)*Columns+(int)(q.X*Columns);sum[i]+=v.Position.Y;counts[i]++;
        }
        var bins=new float[sum.Length];for(int i=0;i<bins.Length;i++)bins[i]=counts[i]>0?(float)(sum[i]/counts[i]):float.NaN;
        var known=bins.Where(float.IsFinite).ToArray();if(known.Length>1){float low=known.Min(),high=known.Max();for(int i=0;i<bins.Length;i++)if(float.IsFinite(bins[i]))bins[i]=high-low>.01f?(bins[i]-low)/(high-low):.5f;}
        else if(known.Length==1){for(int i=0;i<bins.Length;i++)if(float.IsFinite(bins[i]))bins[i]=.5f;}
        var distances=new double[route.Count];
        if(sampleDistances is not null){if(sampleDistances.Count!=route.Count||sampleDistances[0]!=0||!double.IsFinite(sampleDistances[^1]))throw new InvalidDataException("Invalid map distances");for(int i=0;i<route.Count;i++){if(i>0&&sampleDistances[i]<=sampleDistances[i-1])throw new InvalidDataException("Unordered map distances");distances[i]=sampleDistances[i];}}
        else for(int i=1;i<route.Count;i++)distances[i]=distances[i-1]+Vector2.Distance(route[i-1],route[i]);
        return new RegionalMap(route.Select(Project).ToArray(),bins,distances);
    }
    public Vector2 At(float progress)
    {
        var d=Math.Clamp(progress,0,1)*cumulative[^1];var i=Array.BinarySearch(cumulative,d);
        if(i>=0)return Route[i];i=~i;if(i==0)return Route[0];if(i>=Route.Length)return Route[^1];
        return Vector2.Lerp(Route[i-1],Route[i],(float)((d-cumulative[i-1])/(cumulative[i]-cumulative[i-1])));
    }
}