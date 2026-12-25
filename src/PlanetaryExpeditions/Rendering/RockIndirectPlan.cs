using System.Numerics;
using System.Runtime.InteropServices;

namespace PlanetaryExpeditions;

/// <summary>Only selects/culls the actual rock ranges already chosen by PebbleLod. Everything else is unconditional.</summary>
internal sealed class RockIndirectPlan
{
    public const string Variable="PLANETARY_ROCK_INDIRECT";
    public const int MaxGroups=4096;
    public const float MarginMetres=.05f;
    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct Entry(Vector4 Low,Vector4 High,uint First,uint Count,uint Cullable,uint Pad=0);
    // Exact VkDrawIndirectCommand (nonindexed, existing renderer triangle soup).
    [StructLayout(LayoutKind.Sequential)]
    internal struct Command {public uint VertexCount,InstanceCount,FirstVertex,FirstInstance;}
    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct Push(Vector4 Left,Vector4 Right,Vector4 Top,Vector4 Bottom,Vector4 Near,Vector4 Far,uint Count,uint Pad0=0,uint Pad1=0,uint Pad2=0);

    private readonly Entry[][] stones;
    private readonly int coarseCount;
    private RockIndirectPlan(Entry[][] stones,int coarseCount)=>(this.stones,this.coarseCount)=(stones,coarseCount);
    public int MaximumGroups=>stones.Length*2+1;
    // Vulkan declares maxDrawIndirectCount as uint32_t; the binding exposes the bits
    // through an Int32. The capped local count is always safely representable.
    internal static int Capacity(int rawLimit)=>(int)Math.Min((uint)MaxGroups,unchecked((uint)rawLimit));

    internal enum Mode { Off, On, Verify }
    internal static Mode Parse(string? value)=>value switch
    {
        null or "" or "0" or "off"=>Mode.Off,"1"=>Mode.On,"verify"=>Mode.Verify,
        _=>throw new InvalidDataException($"{Variable}: use 0/off, 1 or verify"),
    };

    internal static RockIndirectPlan? Create(StageMesh stage,int capacity)
    {
        if(stage.Lod is not {} lod||lod.Stones.IsEmpty||stage.Painted is not null||lod.Stones.Length>(capacity-1)/2)return null;
        var stones=new Entry[lod.Stones.Length][];
        for(int i=0;i<stones.Length;i++)
        {
            var s=lod.Stones[i];var levels=new Entry[s.Finer.Length+1];
            if(!Bound(s.Coarse,out levels[0]))return null;
            for(int j=0;j<s.Finer.Length;j++)if(!Bound(s.Finer[j],out levels[j+1]))return null;
            stones[i]=levels;
        }
        return new(stones,lod.CoarseCount);
        bool Bound(VertexRange range,out Entry result)
        {
            var low=new Vector3(float.PositiveInfinity);var high=new Vector3(float.NegativeInfinity);
            foreach(var v in stage.Vertices.AsSpan(range.First,range.Count))
            {
                var p=v.Position;
                // Screen-space labels cannot be treated as world-space casters/rocks.
                if(v.Normal==Vector3.Zero||!float.IsFinite(p.X)||!float.IsFinite(p.Y)||!float.IsFinite(p.Z))
                {result=default;return false;}
                low=Vector3.Min(low,p);high=Vector3.Max(high,p);
            }
            result=new(new(low,0),new(high,0),(uint)range.First,(uint)range.Count,1);return true;
        }
    }

    // Split the original ordinary ranges into gaps and selected coarse rocks, then append
    // the very same selected fine ranges in the original order. No sorting/reselection.
    internal int Fill(IReadOnlyList<int> chosen,Span<Entry> output)
    {
        if(chosen.Count!=stones.Length||output.Length<MaximumGroups)return 0;
        int count=0;uint next=0;
        for(int i=0;i<stones.Length;i++)
        {
            var s=stones[i];int level=chosen[i];if(level<0||level>=s.Length)return 0;
            var coarse=s[0];
            if(next<coarse.First)output[count++]=Always(next,coarse.First-next);
            if(level==0)output[count++]=coarse;
            next=coarse.First+coarse.Count;
        }
        if(next<coarseCount)output[count++]=Always(next,(uint)coarseCount-next);
        for(int i=0;i<stones.Length;i++)if(chosen[i]>0)output[count++]=stones[i][chosen[i]];
        return count;
        static Entry Always(uint first,uint count)=>new(Vector4.Zero,Vector4.Zero,first,count,0);
    }

    internal static bool TryPush(Matrix4x4 m,int count,out Push push)
    {
        Vector4 x=new(m.M11,m.M21,m.M31,m.M41),y=new(m.M12,m.M22,m.M32,m.M42),z=new(m.M13,m.M23,m.M33,m.M43),w=new(m.M14,m.M24,m.M34,m.M44);
        Span<Vector4> p=stackalloc Vector4[]{w+x,w-x,w+y,w-y,z,w-z}; // Vulkan depth [0,w]
        for(int i=0;i<6;i++)
        {
            float len=new Vector3(p[i].X,p[i].Y,p[i].Z).Length();
            if(!float.IsFinite(len)||len<1e-9f||!float.IsFinite(p[i].W)){push=default;return false;}
            p[i]/=len;
        }
        push=new(p[0],p[1],p[2],p[3],p[4],p[5],(uint)count);return true;
    }

    internal static bool Visible(Entry e,Push p)
    {
        if(e.Cullable==0)return true;
        Span<Vector4> planes=stackalloc Vector4[]{p.Left,p.Right,p.Top,p.Bottom,p.Near,p.Far};
        foreach(var q in planes)
        {
            var corner=new Vector4(q.X>=0?e.High.X:e.Low.X,q.Y>=0?e.High.Y:e.Low.Y,q.Z>=0?e.High.Z:e.Low.Z,1);
            if(Vector4.Dot(q,corner)< -MarginMetres)return false;
        }
        return true;
    }
    internal static Command Draw(Entry e,bool visible)=>new(){VertexCount=e.Count,InstanceCount=visible?1u:0u,FirstVertex=e.First,FirstInstance=0};
}
