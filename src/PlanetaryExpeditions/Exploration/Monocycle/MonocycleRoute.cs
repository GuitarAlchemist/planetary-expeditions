using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Bounded deterministic illustrative rolling path. This does not solve traction, torque, stability or gravity.</summary>
internal sealed class MonocycleRoute
{
    public const int TicksPerSecond=60;
    public const int LoopTicks=720;
    public const int CaptureTick=180;
    public const float LoopRadius=2.5f;
    public const float MaximumContactLift=.055f;
    public const float KeepOut=3.0f;
    public readonly record struct Pose(Vector3 Centre,float Yaw,float WheelAngle,Matrix4x4 Cabin,Matrix4x4 Wheel,Matrix4x4? Dust,double Distance);
    private readonly record struct Sample(Vector3 Centre,float Yaw,Vector3? DustGround,double Distance);
    private readonly Sample[] samples;
    public double LoopDistance=>samples[^1].Distance;
    private MonocycleRoute(Sample[] samples)=>this.samples=samples;

    /// <summary>Try deterministic locations in front of the view and keep the whole demonstration on known ground.</summary>
    public static MonocycleRoute? TryCreate(Stage stage,Vector3? rover=null,Vector3? heli=null)
    {
        if(stage.Ground is not {} ground)return null;
        var eye=new Vector2(stage.Eye.X,stage.Eye.Z);
        var direction=new Vector2(stage.Target.X-stage.Eye.X,stage.Target.Z-stage.Eye.Z);
        if(direction.LengthSquared()<.01f)return null;
        var forward=Vector2.Normalize(direction);var right=new Vector2(forward.Y,-forward.X);
        foreach(float distance in new[]{8f,11f,14f})foreach(float offset in new[]{4f,-4f,0f})
        {
            var center=eye+forward*distance+right*offset;
            var begin=MathF.Atan2(-forward.Y,-forward.X);
            var route=TryCircle(ground,center,begin,rover,heli);
            if(route is not null)return route;
        }
        return null;
    }
    internal static MonocycleRoute? TryCircle(Func<float,float,float?> ground,Vector2 center,float startAngle,Vector3? rover=null,Vector3? heli=null)
    {
        if(!float.IsFinite(center.X)||!float.IsFinite(center.Y)||!float.IsFinite(startAngle))return null;
        var samples=new Sample[LoopTicks+1];double distance=0;
        for(int tick=0;tick<=LoopTicks;tick++)
        {
            // Reuse exact initial coordinates at the loop boundary; the rolling phase continues across it.
            float phase=startAngle+MathF.Tau*(tick%LoopTicks)/LoopTicks;
            var horizontal=center+LoopRadius*new Vector2(MathF.Cos(phase),MathF.Sin(phase));
            var forward=new Vector2(-MathF.Sin(phase),MathF.Cos(phase));var right=new Vector2(forward.Y,-forward.X);
            if(Near(rover,horizontal)||Near(heli,horizontal))return null;
            if(Contact(ground,horizontal,forward,right) is not {} height)return null;
            var point=new Vector3(horizontal.X,height,horizontal.Y);
            if(tick>0)distance+=Vector3.Distance(point,samples[tick-1].Centre);
            var dust=DustSupport(ground,horizontal,forward,right);
            samples[tick]=new(point,MathF.Atan2(forward.X,forward.Y),dust,distance);
        }
        return new(samples);
        static bool Near(Vector3? actor,Vector2 p)=>actor is {} a&&Vector2.DistanceSquared(p,new(a.X,a.Z))<KeepOut*KeepOut;
    }
    // Conservative center height from the elliptical tire's cross-section at a finite set of contact witnesses.
    // Unknown ground rejects the whole loop. Large lift/slope is refused instead of pretending physical suspension.
    internal static float? Contact(Func<float,float,float?> ground,Vector2 at,Vector2 forward,Vector2 right,float maxContactLift=MaximumContactLift,float maxRelief=.30f)
    {
        if(Height(ground,at) is not {} center)return null;
        float support=float.NegativeInfinity,min=float.PositiveInfinity,max=float.NegativeInfinity;
        foreach(float width in new[]{-MonocyclePrototype.TireHalfWidth,-.135f,0f,.135f,MonocyclePrototype.TireHalfWidth})
        {
            float a=width/MonocyclePrototype.TireHalfWidth;
            float radius=MonocyclePrototype.TireMajorRadius+MonocyclePrototype.TireRadialRadius*MathF.Sqrt(MathF.Max(0,1-a*a));
            for(int i=-6;i<=6;i++)
            {
                float z=radius*i/6f;
                if(Height(ground,at+right*width+forward*z) is not {} h)return null;
                min=MathF.Min(min,h);max=MathF.Max(max,h);
                support=MathF.Max(support,h+MathF.Sqrt(MathF.Max(0,radius*radius-z*z)));
            }
        }
        // Keep the illustrative gyro display on gentle ground. No invented suspension travel.
        return support-center-MonocyclePrototype.OuterRadius>maxContactLift||max-min>maxRelief?null:support;
    }
    internal static Vector3? DustSupport(Func<float,float,float?> ground,Vector2 at,Vector2 forward,Vector2 right)
    {
        // Each grain is a visual witness around the same short wake, not a simulated particle trajectory.
        if(Height(ground,at) is not {} center)return null;
        float highest=center;
        foreach(float z in new[]{-.9f,-.5f,-.1f})foreach(float x in new[]{-.32f,0f,.32f})
        {
            if(Height(ground,at+right*x+forward*z) is not {} h||MathF.Abs(h-center)>.045f)return null;
            highest=MathF.Max(highest,h);
        }
        return new(at.X,highest,at.Y);
    }
    private static float? Height(Func<float,float,float?> ground,Vector2 xz)=>ground(xz.X,-xz.Y) is float y&&float.IsFinite(y)?y:null;
    public Pose AtTick(long tick)
    {
        if(tick<0)throw new ArgumentOutOfRangeException(nameof(tick));
        long cycles=tick/LoopTicks;var p=samples[tick%LoopTicks];
        var distance=cycles*LoopDistance+p.Distance;
        var turn=(float)Math.IEEERemainder(distance/MonocyclePrototype.OuterRadius,Math.Tau);
        var yaw=Matrix4x4.CreateRotationY(p.Yaw);var body=yaw*Matrix4x4.CreateTranslation(p.Centre);
        var wheel=Matrix4x4.CreateRotationX(turn)*body;
        Matrix4x4? dust=p.DustGround is {} at?yaw*Matrix4x4.CreateTranslation(at):null;
        return new(p.Centre,p.Yaw,turn,body,wheel,dust,distance);
    }
    // Deterministic three-quarter view on the procedural vehicle; independent of wall clock.
    // Camera offsets are illustrative local metres and therefore follow the recorded pose.
    public Stage CaptureView(Stage stage)
    {
        var pose=AtTick(CaptureTick);
        var offset=Vector3.TransformNormal(new Vector3(5.5f,1.16f,3.8f),pose.Cabin);
        return stage with{Eye=pose.Centre+offset,Target=pose.Centre+Vector3.UnitY*.10f,FieldOfView=MathF.PI/4};
    }
    public Pose AtSeconds(double second)
    {
        if(!double.IsFinite(second)||second<0||second>1e9)throw new ArgumentOutOfRangeException(nameof(second));
        return AtTick((long)Math.Floor(second*TicksPerSecond));
    }
}
