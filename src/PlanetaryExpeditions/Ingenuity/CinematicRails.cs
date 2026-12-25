using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Film-only, finite rails in metres relative to the simulated subject.
/// Each curve is sampled in arc length; the film tick (not the render delta) drives its progress.
/// No flight control, interpolation state, or randomness. Based on Delta's independent eye and look rails.</summary>
internal sealed class CinematicRails
{
    internal const string Variable="PLANETARY_DRONE_VIDEO_SHOTS";
    internal const string Preset="orbit-v1";

    internal sealed record Shot(int Ticks,CameraRailCurve Eye,CameraRailCurve Look,float FovStart,float FovEnd)
    {
        internal DroneFlight.View At(int tick,Vector3 subject)
        {
            var u=Math.Clamp(tick/(float)Ticks,0,1);
            // Ease gently at both ends; the two rails share time but not spatial parameterization.
            var s=u*u*(3-2*u);
            return new(subject+Eye.At(s),subject+Look.At(s),float.Lerp(FovStart,FovEnd,s));
        }
    }

    private static readonly Vector3 JoinEye=new(2.5f,1.6f,3.5f);
    private static readonly Vector3 JoinLook=new(.08f,.45f,0);
    private readonly Shot[] shots=
    [
        new(5*DroneRecipe.TicksPerSecond,new(new(-4,2,2),new(-2,1.5f,4),JoinEye),
            new(new(0,.45f,0),new(-.08f,.5f,.05f),JoinLook),49,43),
        new(5*DroneRecipe.TicksPerSecond,new(JoinEye,new(3.9f,1.9f,1.9f),new(4,2.5f,-2)),
            new(JoinLook,new(.08f,.5f,-.08f),new(0,.45f,0)),43,49),
    ];

    internal IReadOnlyList<Shot> Shots=>Array.AsReadOnly(shots);
    internal DroneFlight.View At(int tick,Vector3 subject)
    {
        if(tick<0 || !CameraRailClearance.Finite(subject)) throw new InvalidDataException("Invalid film tick or subject.");
        foreach(var shot in shots)
        {
            if(tick<=shot.Ticks) return shot.At(tick,subject);
            tick-=shot.Ticks;
        }
        return shots[^1].At(shots[^1].Ticks,subject); // hold final relative framing after the rails
    }

    internal static bool Clear(DroneFlight.View view,Func<float,float,float?> ground)=>CameraRailClearance.Clear(view.Eye,view.Target,ground);
}
