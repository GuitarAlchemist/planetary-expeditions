using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Shared arc-length Catmull-Rom rail, extracted unchanged from the film implementation.</summary>
internal sealed class CameraRailCurve
{
    private readonly Vector3[] points;
    private readonly float[] distances;
    internal float Length => distances[^1];

    internal CameraRailCurve(params Vector3[] keys)
    {
        if(keys.Length is < 2 or > 8 || keys.Any(v=>!CameraRailClearance.Finite(v)))
            throw new InvalidDataException("Rail requires 2–8 finite points.");
        const int divisions=32;
        points=new Vector3[(keys.Length-1)*divisions+1];
        distances=new float[points.Length];
        for(var segment=0;segment<keys.Length-1;segment++)
        {
            var a=keys[segment];var b=keys[segment+1];
            var pre=segment>0?keys[segment-1]:2*a-b;
            var post=segment+2<keys.Length?keys[segment+2]:2*b-a;
            for(var step=0;step<divisions;step++)
            {
                var t=step/(float)divisions;
                points[segment*divisions+step]=.5f*(2*a+(b-pre)*t+
                    (2*pre-5*a+4*b-post)*t*t+(-pre+3*a-3*b+post)*t*t*t);
            }
        }
        points[^1]=keys[^1];
        for(var i=1;i<points.Length;i++)
            distances[i]=distances[i-1]+Vector3.Distance(points[i-1],points[i]);
        if(!float.IsFinite(Length)) throw new InvalidDataException("Non-finite rail length.");
    }

    internal Vector3 At(float u)
    {
        if(u<=0 || Length==0) return points[0];
        if(u>=1) return points[^1];
        var distance=u*Length;
        var index=Array.BinarySearch(distances,distance);
        if(index>=0) return points[index];
        var hi=~index;var lo=hi-1;
        return Vector3.Lerp(points[lo],points[hi],(distance-distances[lo])/(distances[hi]-distances[lo]));
    }
}

internal static class CameraRailClearance
{
    internal static bool Clear(Vector3 eye,Vector3 target,Func<float,float,float?> ground)
    {
        // Existing film rail terrain-only witness; no claim about all mesh objects.
        var direction=target-eye;
        if(!Finite(eye)||!Finite(target)||direction.LengthSquared()<.25f) return false;
        for(var i=0;i<=32;i++)
        {
            var p=Vector3.Lerp(eye,target,i/32f);
            if(ground(p.X,-p.Z) is not float h || !float.IsFinite(h) || p.Y<h+.2f) return false;
        }
        return true;
    }
    internal static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
}
