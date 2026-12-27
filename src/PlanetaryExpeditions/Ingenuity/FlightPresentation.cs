using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>One sampled display pose, independent of the virtual flight controller. Radians, metres.</summary>
internal readonly record struct FlightPresentation(Vector3 Position, float Yaw, float RotorSeconds,Quaternion Tilt=default)
{
    // Nominal demonstrated early-flight spin, for visualization only. No aerodynamics are inferred.
    public const float VisualRpm = 2537f;
    public const int PartCount = 3;
    public static bool Enabled => Environment.GetEnvironmentVariable("PLANETARY_FLIGHT_INSTANCED") == "1";
    internal const string NominalLegacyFlag="PLANETARY_INGENUITY_NOMINAL_ROTOR";
    internal static bool NominalLegacyEnabled=>Environment.GetEnvironmentVariable(NominalLegacyFlag)=="1";
    // Only render phase. Keep old uninstanced path as explicit A/B fallback.
    internal static double RotorPhase(float seconds,float angularRate=VisualRpm*MathF.Tau/60f)
        =>Math.IEEERemainder((double)seconds*angularRate,Math.Tau);
    internal static float LegacySpin(float seconds,bool nominal)
        =>nominal?(float)RotorPhase(seconds):seconds*5f;

    public const string LeanVariable="PLANETARY_INGENUITY_LEAN";
    public static bool LeanEnabled=>UseLean(Environment.GetEnvironmentVariable(LeanVariable),Enabled);
    internal static bool UseLean(string? flag,bool instanced)=>flag=="1"&&instanced;
    public Quaternion LeanQuaternion=>Tilt==default?Quaternion.Identity:Tilt;
    public static bool MaterialsEnabled => Environment.GetEnvironmentVariable("PLANETARY_INGENUITY_FLIGHT_PBR") == "1";

    public static bool UseMaterials(bool requested, bool instanced, string view, string? materials) =>
        requested && instanced && view == "drone" && materials == "scene-env";

    public static FlightPresentation From(DroneFlight flight) => new(flight.Position, flight.Yaw, flight.RotorTime);

    // Each part has the same origin; the two rotor arrays rotate in opposite directions around their local Y axis.
    // Range reduction in double keeps the angle bounded before conversion to float. Display aliasing is independent.
    public Vector4 Part(int index, float angularRate = VisualRpm * MathF.Tau / 60f)
    {
        var direction = index switch { 0 => 0, 1 => 1, 2 => -1, _ => throw new ArgumentOutOfRangeException(nameof(index)) };
        var spin = RotorPhase(RotorSeconds,angularRate);
        var angle = (float)Math.IEEERemainder(Math.PI - Yaw + direction * spin, Math.Tau);
        return new Vector4(Position, angle);
    }
}

/// <summary>Render-only attitude from actual sampled virtual translation. No force, pose, yaw, or collision writes.
/// Uses damped apparent acceleration and a small velocity/drag term; not a Mars aerodynamic model.</summary>
internal sealed class FlightLeanTracker
{
    internal const float MaximumDegrees=9;
    private Vector2 lean,velocity;
    private Vector3 previous;
    private float? time;
    private static readonly float Limit=MathF.Tan(float.DegreesToRadians(MaximumDegrees));

    public Quaternion Sample(Vector3 position,float rotorTime,bool active)
    {
        if(!active||!float.IsFinite(rotorTime)||!float.IsFinite(position.X)||!float.IsFinite(position.Z))
        {Reset();return Quaternion.Identity;}
        if(time is not {} prior)
        {previous=position;time=rotorTime;return Quaternion.Identity;}
        var dt=rotorTime-prior;
        if(dt<0||dt>.25f){Reset();previous=position;time=rotorTime;return Quaternion.Identity;}
        if(dt==0)return Rotation();
        var displacement=position-previous;
        var next=new Vector2(displacement.X/dt,displacement.Z/dt);
        var acceleration=(next-velocity)/dt;
        if(!float.IsFinite(next.X)||!float.IsFinite(next.Y)||!float.IsFinite(acceleration.X)||!float.IsFinite(acceleration.Y)){Reset();return Quaternion.Identity;}
        previous=position;time=rotorTime;velocity=next;
        // Actual rendered motion (including the simulation's existing limits), not requested joystick.
        var target=next*.015f+acceleration*.018f;
        if(target.LengthSquared()>Limit*Limit)target=Vector2.Normalize(target)*Limit;
        lean=Vector2.Lerp(lean,target,1-MathF.Exp(-5*dt));
        if(next.LengthSquared()<.0001f&&acceleration.LengthSquared()<.0001f&&lean.LengthSquared()<1e-8f)lean=Vector2.Zero;
        return Rotation();
    }
    private Quaternion Rotation()
    {
        if(lean==Vector2.Zero)return Quaternion.Identity;
        var up=Vector3.Normalize(new(lean.X,1,lean.Y));
        return Quaternion.Normalize(new(Vector3.Cross(Vector3.UnitY,up),1+up.Y));
    }
    private void Reset(){time=null;lean=velocity=Vector2.Zero;previous=Vector3.Zero;}
}
